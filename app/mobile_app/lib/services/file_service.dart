import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:image_picker/image_picker.dart';

import '../models/api_response.dart';
import 'api_service.dart';

class SmartUploadResult {
  const SmartUploadResult({required this.urls, this.uploadKey});

  final List<String> urls;
  final String? uploadKey;
}

class FileService {
  final _api = ApiService().dio;

  // 独立 Dio 实例用于直传 S3，不附带应用 Authorization 头或拦截器
  static final Dio _directDio = Dio(
    BaseOptions(
      connectTimeout: const Duration(seconds: 30),
      sendTimeout: const Duration(minutes: 3),
      receiveTimeout: const Duration(seconds: 30),
    ),
  );

  Future<ApiResponse<Map<String, dynamic>>> getUploadKey() async {
    final response = await _api.post('/File/upload/key');
    return ApiResponse<Map<String, dynamic>>.fromJson(
      response.data,
      (json) => json as Map<String, dynamic>,
    );
  }

  Future<ApiResponse<String>> uploadImage(XFile file, {String? key}) async {
    final formData = FormData.fromMap({
      'file': await MultipartFile.fromFile(file.path, filename: file.name),
    });

    final queryParams = key != null ? {'key': key} : null;
    final response = await _api.post(
      '/File/upload/image',
      data: formData,
      queryParameters: queryParams,
      options: ApiService.uploadOptions(),
    );
    return ApiResponse<String>.fromJson(
      response.data,
      (json) => json as String,
    );
  }

  Future<ApiResponse<List<String>>> uploadStream(
    List<XFile> files, {
    String? key,
    void Function(double fraction)? onProgress,
  }) async {
    final payload = await Future.wait(
      files.map((f) => MultipartFile.fromFile(f.path, filename: f.name)),
    );

    final formData = FormData.fromMap({'file': payload});

    final queryParams = key != null ? {'key': key} : null;
    final response = await _api.post(
      '/File/upload/stream',
      data: formData,
      queryParameters: queryParams,
      options: ApiService.uploadOptions(),
      onSendProgress: onProgress != null
          ? (count, total) => onProgress(total > 0 ? count / total : 0)
          : null,
    );
    return ApiResponse<List<String>>.fromJson(
      response.data,
      (json) => (json as List<Object?>).cast<String>(),
    );
  }

  Future<ApiResponse<Map<String, dynamic>>> presignUpload(
    List<Map<String, dynamic>> files, {
    String? key,
  }) async {
    final queryParams = key != null ? {'key': key} : null;
    final response = await _api.post(
      '/File/upload/presign',
      data: {'files': files},
      queryParameters: queryParams,
    );
    return ApiResponse<Map<String, dynamic>>.fromJson(
      response.data,
      (json) => json as Map<String, dynamic>,
    );
  }

  Future<ApiResponse<List<String>>> confirmPresignedUpload(
    String confirmToken,
  ) async {
    final response = await _api.post(
      '/File/upload/confirm',
      data: {'confirmToken': confirmToken},
      options: ApiService.uploadOptions(),
    );
    return ApiResponse<List<String>>.fromJson(
      response.data,
      (json) => (json as List<Object?>).cast<String>(),
    );
  }

  /// 优先走 S3 预签名客户端并发直传；不支持或失败时自动回退到服务端流式上传。
  Future<SmartUploadResult> uploadImagesSmart(
    List<XFile> files, {
    String? key,
    void Function(double fraction)? onProgress,
  }) async {
    if (files.isEmpty) return SmartUploadResult(urls: const [], uploadKey: key);

    var activeKey = key;
    final hasGif = files.any((f) => f.path.toLowerCase().endsWith('.gif'));

    if (!hasGif) {
      var ticketConsumed = false;
      try {
        if (activeKey == null || activeKey.isEmpty) {
          activeKey = (await getUploadKey()).data?['key'] as String?;
        }

        final sizes = await Future.wait(files.map((f) => File(f.path).length()));
        final presignRes = await presignUpload(
          [
            for (var i = 0; i < files.length; i++)
              {
                'fileName': files[i].name,
                'contentType': _contentTypeFor(files[i].path),
                'size': sizes[i],
              },
          ],
          key: activeKey,
        );
        final data = presignRes.data;
        final supported = data?['supported'] == true;
        final confirmToken = data?['confirmToken'] as String?;
        final items = (data?['items'] as List<Object?>?)
            ?.cast<Map<String, dynamic>>();

        if (supported &&
            confirmToken != null &&
            confirmToken.isNotEmpty &&
            items != null &&
            items.length == files.length) {
          ticketConsumed = true;
          final totalBytes = sizes.fold<int>(0, (a, b) => a + b);
          final loadedBytes = List<int>.filled(files.length, 0);

          await _runWithConcurrency(files.length, 4, (index) async {
            final item = items[index];
            final uploadUrl = item['uploadUrl'] as String;
            final contentType = item['contentType'] as String;
            final file = File(files[index].path);
            final fileLen = sizes[index];

            await _directDio.put<void>(
              uploadUrl,
              data: file.openRead(),
              options: Options(
                headers: {
                  Headers.contentTypeHeader: contentType,
                  Headers.contentLengthHeader: fileLen,
                },
              ),
              onSendProgress: (sent, _) {
                loadedBytes[index] = sent;
                if (onProgress != null && totalBytes > 0) {
                  final sum = loadedBytes.fold<int>(0, (a, b) => a + b);
                  onProgress((sum / totalBytes * 0.9).clamp(0.0, 0.9));
                }
              },
            );
            loadedBytes[index] = fileLen;
          });

          onProgress?.call(0.92);
          final confirmed = await confirmPresignedUpload(confirmToken);
          onProgress?.call(1.0);
          return SmartUploadResult(
            urls: confirmed.data ?? const [],
            uploadKey: activeKey,
          );
        }
      } catch (e) {
        debugPrint(
          '[FileService] S3 direct upload unavailable, falling back to stream: $e',
        );
        if (ticketConsumed) {
          activeKey = (await getUploadKey()).data?['key'] as String?;
        }
      }
    }

    final fallback = await uploadStream(
      files,
      key: activeKey,
      onProgress: onProgress,
    );
    return SmartUploadResult(
      urls: fallback.data ?? const [],
      uploadKey: activeKey,
    );
  }

  static Future<void> _runWithConcurrency(
    int count,
    int limit,
    Future<void> Function(int index) worker,
  ) async {
    var next = 0;
    final runners = List.generate(count < limit ? count : limit, (_) async {
      while (next < count) {
        final current = next++;
        await worker(current);
      }
    });
    await Future.wait(runners);
  }

  static String _contentTypeFor(String path) {
    final lower = path.toLowerCase();
    if (lower.endsWith('.png')) return 'image/png';
    if (lower.endsWith('.webp')) return 'image/webp';
    if (lower.endsWith('.gif')) return 'image/gif';
    return 'image/jpeg';
  }
}
