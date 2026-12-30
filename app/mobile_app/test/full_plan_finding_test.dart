import 'dart:convert';
import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';

import 'package:mobile_app/models/auth.dart';
import 'package:mobile_app/models/comment.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/services/api_service.dart';
import 'package:mobile_app/services/app_logger.dart';
import 'package:mobile_app/services/auth_service.dart';
import 'package:mobile_app/services/comment_service.dart';
import 'package:mobile_app/services/user_service.dart';

/// In-process transport: nothing leaves the test, every body is recorded.
class _FakeAdapter implements HttpClientAdapter {
  final requests = <RequestOptions>[];
  int status = 200;
  Object? data;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString(
      jsonEncode({'code': status, 'message': 'synthetic', 'data': data}),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  late _FakeAdapter adapter;
  late HttpClientAdapter originalAdapter;
  late DebugPrintCallback originalPrint;
  late StringBuffer logs;

  setUp(() {
    adapter = _FakeAdapter();
    originalAdapter = ApiService().dio.httpClientAdapter;
    ApiService().dio.httpClientAdapter = adapter;
    originalPrint = debugPrint;
    logs = StringBuffer();
    debugPrint = (message, {wrapWidth}) => logs.writeln(message);
  });

  tearDown(() {
    ApiService().dio.httpClientAdapter = originalAdapter;
    debugPrint = originalPrint;
  });

  group('FullPlanFinding05 credentials never reach the log', () {
    const secrets = [
      'SYNTH-LOGIN-PW',
      'SYNTH-OTP-1',
      'SYNTH-REFRESH-OLD',
      'SYNTH-ACCESS-NEW',
      'SYNTH-REFRESH-NEW',
      'SYNTH-RESET-TOKEN',
      'SYNTH-RESET-PW',
      'SYNTH-OLD-PW',
      'SYNTH-NEW-PW',
      'SYNTH-CAPTCHA',
      'SYNTH-VERIFY-TOKEN',
      'SYNTH-VERIFY-CODE',
    ];

    Future<void> exercise() async {
      Future<void> call(Future<Object?> Function() request) async {
        try {
          await request();
        } on DioException {
          // The failure path is logged too and is asserted below.
        }
      }

      final auth = AuthService();
      await call(
        () => auth.login(
          LoginRequest.fromJson({
            'account': 'synthetic-account',
            'password': 'SYNTH-LOGIN-PW',
            'deviceType': 'Mobile',
          }),
        ),
      );
      await call(
        () => auth.loginByCode(
          LoginByCodeRequest.fromJson({
            'account': 'synthetic-account',
            'code': 'SYNTH-OTP-1',
            'deviceType': 'Mobile',
          }),
        ),
      );
      await call(
        () => auth.refresh(RefreshRequest(refreshToken: 'SYNTH-REFRESH-OLD')),
      );
      await call(
        () => auth.resetPassword(
          ResetPasswordRequest(
            account: 'synthetic-account',
            token: 'SYNTH-RESET-TOKEN',
            newPassword: 'SYNTH-RESET-PW',
          ),
        ),
      );
      await call(
        () => UserService().changePassword(
          ChangePasswordRequest(
            oldPassword: 'SYNTH-OLD-PW',
            newPassword: 'SYNTH-NEW-PW',
          ),
        ),
      );
      await call(
        () => auth.forgotPassword(
          ForgotPasswordRequest(
            account: 'synthetic-account',
            captchaToken: 'SYNTH-CAPTCHA',
          ),
        ),
      );
      // Credentials carried by the query string.
      await call(
        () => ApiService().dio.get<dynamic>(
          '/v2/synthetic-query',
          queryParameters: {
            'token': 'SYNTH-VERIFY-TOKEN',
            'code': 'SYNTH-VERIFY-CODE',
          },
          options: ApiService.anonymousOptions(),
        ),
      );
    }

    void expectClean() {
      final text = logs.toString();
      expect(text, contains('/Auth/login'), reason: 'requests are still logged');
      expect(text, contains('synthetic-account'), reason: 'only fields are redacted');
      for (final secret in secrets) {
        expect(text.contains(secret), isFalse, reason: '$secret was logged');
      }
    }

    test('on success', () async {
      adapter.data = {
        'accessToken': 'SYNTH-ACCESS-NEW',
        'refreshToken': 'SYNTH-REFRESH-NEW',
      };
      await exercise();
      expect(adapter.requests, hasLength(7));
      expectClean();
      expect(
        adapter.requests.last.uri.queryParameters['token'],
        'SYNTH-VERIFY-TOKEN',
      );
    });

    test('on client and server errors, including echoed bodies', () async {
      adapter.data = {
        'accessToken': 'SYNTH-ACCESS-NEW',
        'nested': [
          {'refresh_token': 'SYNTH-REFRESH-NEW'},
        ],
      };
      for (final status in [400, 500]) {
        adapter.status = status;
        await exercise();
      }
      expectClean();
    });

    test('the request itself still carries the real values', () async {
      adapter.data = {'accessToken': 'a', 'refreshToken': 'b'};
      await exercise();
      final login = adapter.requests.first.data as Map<String, dynamic>;
      expect(login['password'], 'SYNTH-LOGIN-PW');
    });

    test('AppLogger redacts nested and JSON-encoded context by field', () {
      AppLogger.warn(
        'synthetic',
        'context',
        context: {
          'Authorization': 'Bearer SYNTH-ACCESS-NEW',
          'X-Refresh-Token': ['SYNTH-REFRESH-NEW'],
          'raw': '{"newPassword":"SYNTH-NEW-PW","title":"kept"}',
          'errorCode': 4004,
          'statusCode': 401,
        },
      );
      final text = logs.toString();
      expect(text, contains('kept'));
      expect(text, contains('4004'));
      expect(text, contains('401'));
      for (final secret in secrets) {
        expect(text.contains(secret), isFalse, reason: '$secret was logged');
      }
    });
  });

  group('FullPlanFinding01 comment upload key contract', () {
    final comment = {
      'id': 'c',
      'content': 'x',
      'userId': 'u',
      'postId': 'p',
      'createdAt': '2026-01-01T00:00:00Z',
      'updatedAt': '2026-01-01T00:00:00Z',
      'likes': 0,
      'dislikes': 0,
      'isReview': false,
    };

    test('create, reply and update send the same optional uploadKey', () async {
      adapter.data = comment;
      final service = CommentService();
      final create = CommentCreateDto.fromJson({
        'content': 'x',
        'images': ['/uploads/images/a.webp'],
        'userId': 'u',
        'postId': 'p',
        'uploadKey': 'synthetic-key',
      });
      await service.createComment(create);
      await service.replyToComment('c', create);
      await service.updateComment(
        'c',
        CommentUpdateDto.fromJson({
          'content': 'x',
          'images': ['/uploads/images/a.webp'],
          'uploadKey': 'synthetic-key',
        }),
      );
      expect(
        adapter.requests.map((r) => (r.data as Map)['uploadKey']),
        everyElement('synthetic-key'),
      );
      expect(adapter.requests, hasLength(3));
    });

    test('uploadKey is omitted when there is no upload', () {
      final create = CommentCreateDto(content: 'x', userId: 'u', postId: 'p');
      final update = CommentUpdateDto(content: 'x');
      expect(create.toJson().containsKey('uploadKey'), isFalse);
      expect(update.toJson().containsKey('uploadKey'), isFalse);
    });

    test('the post screen forwards the key at all three call sites', () {
      // The screen needs native pickers and codecs, so its wiring is checked
      // statically; the DTO and transport behaviour is covered above.
      final source = File(
        'lib/pages/post/post_detail_screen.dart',
      ).readAsStringSync();
      final calls = RegExp(
        r'Comment(?:Create|Update)Dto\((.*?)\n\s*\)[,;]',
        dotAll: true,
      ).allMatches(source).map((m) => m.group(1)!).toList();
      expect(calls, hasLength(3));
      expect(calls, everyElement(contains('uploadKey: ')));
    });
  });
}
