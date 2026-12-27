import 'dart:async';
import 'dart:ui' as ui;

import 'package:cached_network_image/cached_network_image.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';

import '../services/api_service.dart';
import '../services/image_cache_manager.dart';
import 'school_scope.dart';

/// 图片地址有三种：私有附件 `/v2/s/…`、旧的相对地址 `/uploads/…`、绝对地址。
/// 返回 null 表示当前学校无权显示。
ImageProvider? schoolImageProvider(String url) {
  final base = ApiService.baseUrl;
  final value = url.startsWith('$base/v2/') ? url.substring(base.length) : url;
  if (value.startsWith('/v2/')) {
    final match = RegExp(
      r'^/v2/s/([a-z0-9-]+)/File/[A-Za-z0-9-]+(\?variant=thumbnail)?$',
    ).firstMatch(value);
    return match?.group(1) == SchoolScope.instance.slug
        ? PrivateSchoolImage(value, SchoolScope.instance.generation)
        : null;
  }
  if (value.startsWith('/uploads/')) {
    return CachedNetworkImageProvider(
      '$base$value',
      cacheManager: AppImageCacheManager(),
    );
  }
  if (!value.startsWith('https://') && !value.startsWith('http://')) {
    return null;
  }
  return CachedNetworkImageProvider(
    value,
    cacheManager: AppImageCacheManager(),
  );
}

bool isPrivateSchoolImage(String url) =>
    url.startsWith('/v2/') || url.startsWith('${ApiService.baseUrl}/v2/');

/// 页面的默认头像会以成员 ID 请求第三方；改为显示姓名缩写，不向外发送成员标识。
bool isMemberSeededAvatar(String url) =>
    RegExp(r'^https://api\.dicebear\.com/.*[?&]seed=[^&]{16,}').hasMatch(url);

/// 凭授权读取的附件。只在内存中解码显示，从不写入磁盘；
/// 键含会话代次，切校、换号或登出后旧图片不能再被取用。
@immutable
class PrivateSchoolImage extends ImageProvider<PrivateSchoolImage> {
  const PrivateSchoolImage(this.path, this.generation);

  final String path;
  final int generation;

  @override
  Future<PrivateSchoolImage> obtainKey(ImageConfiguration configuration) =>
      SynchronousFuture(this);

  @override
  ImageStreamCompleter loadImage(
    PrivateSchoolImage key,
    ImageDecoderCallback decode,
  ) => MultiFrameImageStreamCompleter(codec: _load(decode), scale: 1);

  Future<ui.Codec> _load(ImageDecoderCallback decode) async {
    if (generation != SchoolScope.instance.generation) {
      throw StateError('School or account changed');
    }
    final bytes = await ApiService().fetchPrivateBytes(path);
    return decode(await ui.ImmutableBuffer.fromUint8List(bytes));
  }

  @override
  bool operator ==(Object other) =>
      other is PrivateSchoolImage &&
      other.path == path &&
      other.generation == generation;

  @override
  int get hashCode => Object.hash(path, generation);
}
