import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/auth.dart';
import '../services/api_service.dart';
import '../services/auth_service.dart';
import 'school_models.dart';
import 'school_scope.dart';

final schoolServiceProvider = Provider<SchoolService>((ref) => SchoolService());

final schoolDirectoryProvider = FutureProvider.autoDispose<List<SchoolInfo>>(
  (ref) => ref.watch(schoolServiceProvider).directory(),
  retry: (_, _) => null,
);

/// 当前学校的说明与功能开关；菜单显隐以此为准。
final currentSchoolProvider = FutureProvider<SchoolInfo>(
  (ref) => ref.watch(schoolServiceProvider).info(SchoolScope.instance.slug),
  retry: (_, _) => null,
);

/// 学校目录与本人平台账号。账号接口接受学校会话；学校暂停或成员被冻结时，
/// 可用单独登录得到的账号令牌（[accountToken]），它只存在于调用页面的内存中。
class SchoolService {
  final Dio _dio = ApiService().dio;

  Future<Object?> _send(
    String method,
    String path, {
    Object? data,
    String? accountToken,
    bool anonymous = false,
  }) async {
    final options = anonymous || accountToken != null
        ? ApiService.anonymousOptions()
        : Options();
    options.method = method;
    if (accountToken != null) {
      options.headers = {'Authorization': 'Bearer $accountToken'};
    }
    final response = await _dio.request<Map<String, dynamic>>(
      path,
      data: data,
      options: options,
    );
    return response.data!['data'];
  }

  Future<List<SchoolInfo>> directory() async {
    final data = await _send('GET', '/v2/schools', anonymous: true);
    return [
      for (final item in data! as List)
        SchoolInfo.fromJson(item as Map<String, dynamic>),
    ];
  }

  Future<SchoolInfo> info(String slug) async => SchoolInfo.fromJson(
    await _send('GET', '/v2/s/$slug/info', anonymous: true)
        as Map<String, dynamic>,
  );

  Future<TokenDto> accountLogin(String account, String password) async =>
      TokenDto.fromJson(
        await _send(
          'POST',
          '/v2/account/login',
          anonymous: true,
          data: LoginRequest(
            account: account,
            password: password,
            deviceType: ApiService.resolveDeviceType(),
          ).toJson(),
        ) as Map<String, dynamic>,
      );

  Future<AccountOverview> overview({String? accountToken}) async =>
      AccountOverview.fromJson(
        await _send('GET', '/v2/account', accountToken: accountToken)
            as Map<String, dynamic>,
      );

  /// 向新的联系方式发送验证码，返回流程标识。
  Future<String> sendContactCode(String contact, {String? accountToken}) async =>
      (await _send(
            'POST',
            '/v2/account/contact/send-code',
            accountToken: accountToken,
            data: {'contact': contact},
          )
          as Map<String, dynamic>)['flowId']
          as String;

  Future<void> changeContact({
    required String flowId,
    required String contact,
    required String code,
    String? accountToken,
  }) => _send(
    'POST',
    '/v2/account/contact',
    accountToken: accountToken,
    data: {'flowId': flowId, 'contact': contact, 'code': code},
  );

  Future<List<TransferRequest>> transfers({String? accountToken}) async {
    final data = await _send(
      'GET',
      '/v2/account/transfers',
      accountToken: accountToken,
    );
    return [
      for (final item in data! as List)
        TransferRequest.fromJson(item as Map<String, dynamic>),
    ];
  }

  Future<void> applyTransfer({
    required String targetSlug,
    required String reason,
    String? inviteCode,
    String? accountToken,
  }) => _send(
    'POST',
    '/v2/account/transfers',
    accountToken: accountToken,
    data: {
      'targetSlug': targetSlug,
      'inviteCode': inviteCode,
      'reason': reason,
      'confirmed': true,
    },
  );

  Future<void> cancelTransfer(String id, {String? accountToken}) => _send(
    'POST',
    '/v2/account/transfers/$id/cancel',
    accountToken: accountToken,
  );

  Future<void> leave(String reason, {String? accountToken}) => _send(
    'POST',
    '/v2/account/leave',
    accountToken: accountToken,
    data: {'reason': reason, 'confirmed': true},
  );

  Future<void> appealSuspension({
    required String slug,
    required String statement,
    String? accountToken,
  }) => _send(
    'POST',
    '/v2/account/appeals',
    accountToken: accountToken,
    data: {'kind': 'Suspension', 'schoolSlug': slug, 'statement': statement},
  );

  /// 返回一次性授权地址；令牌与校验值都不进入地址。
  Future<String> bindIdentity(
    String provider,
    String returnUrl, {
    required String codeVerifier,
  }) async {
    final path = await _send(
      'POST',
      '/v2/account/identities/bind',
      data: {
        'provider': provider,
        'returnUrl': returnUrl,
        'codeChallenge': AuthService.oauthChallenge(codeVerifier),
      },
    ) as String;
    if (!path.startsWith('/v2/auth/')) throw const FormatException('bind url');
    return '${ApiService.baseUrl}$path';
  }

  /// 授权完成后由发起绑定的会话确认，服务端此时才写入。
  Future<void> confirmBinding(String code, {required String codeVerifier}) =>
      _send(
        'POST',
        '/v2/account/identities/bind/confirm',
        data: {'code': code, 'codeVerifier': codeVerifier},
      );

  Future<String> sendUnbindCode() async =>
      (await _send('POST', '/v2/account/identities/unbind-code')
              as Map<String, dynamic>)['flowId']
          as String;

  Future<void> unbindIdentity({
    required String provider,
    required String flowId,
    required String code,
  }) => _send(
    'POST',
    '/v2/account/identities/unbind',
    data: {'provider': provider, 'flowId': flowId, 'code': code},
  );
}
