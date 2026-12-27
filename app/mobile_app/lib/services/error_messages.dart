import 'dart:convert';
import 'dart:ui' show PlatformDispatcher;

import 'package:dio/dio.dart';

import 'api_service.dart';

/// Backend business ErrorCode constants, kept in sync with backend ErrorCode.cs.
/// Callers can use [extractErrorCode] to branch on specific error types without
/// parsing raw server message strings.
abstract final class AppErrorCodes {
  static const int success = 0;

  // General / parameter errors (1000-1099)
  static const int parameterEmpty = 1000;
  static const int parameterFormatError = 1001;
  static const int parameterOutOfRange = 1002;
  static const int parameterValidationFailed = 1003;
  static const int requestBodyMissing = 1004;
  static const int unsupportedContentType = 1005;

  // General business errors (1100-1199)
  static const int resourceAlreadyExists = 1100;
  static const int operationFailed = 1101;
  static const int dataProcessingFailed = 1102;
  static const int invalidStatusForOperation = 1103;
  static const int operationTooFrequent = 1104;
  static const int resourceExpired = 1105;

  // Authentication errors (2000-2099)
  static const int unauthorized = 2000;
  static const int invalidToken = 2001;
  static const int tokenExpired = 2002;
  static const int loginExpired = 2003;
  static const int refreshTokenInvalid = 2004;
  static const int invalidCredentials = 2005;
  static const int oauthCodeInvalid = 2006;
  static const int oauthProviderNotSupported = 2007;
  static const int verificationCodeInvalid = 2008;
  static const int registrationSessionExpired = 2009;
  static const int oauthAccountNotLinked = 2010;
  static const int oauthAccountAlreadyLinked = 2011;
  static const int linkedAccountNotFound = 2012;
  static const int contactUnclaimed = 2013;

  // Authorization errors (2100-2199)
  static const int insufficientPermission = 2100;
  static const int postEditDenied = 2101;
  static const int postDeleteDenied = 2102;
  static const int commentEditDenied = 2103;
  static const int commentDeleteDenied = 2104;
  static const int accountDisabled = 2105;
  static const int accountNotActive = 2106;

  // User errors (3000-3099)
  static const int userNotFound = 3000;
  static const int userEmailNotBound = 3001;
  static const int userPhoneNotBound = 3002;
  static const int accountAlreadyExists = 3003;
  static const int emailAlreadyRegistered = 3004;
  static const int oldPasswordMismatch = 3005;
  static const int passwordMismatch = 3006;
  static const int cannotOperateSelf = 3007;
  static const int noRecoveryChannelAvailable = 3008;
  static const int unsupportedVerificationMethod = 3009;
  static const int unsupportedOAuthPlatform = 3010;
  static const int oauthNotBound = 3011;

  // Post errors (4000-4099)
  static const int postNotFound = 4000;
  static const int postCreateFailed = 4001;
  static const int postUpdateFailed = 4002;

  // Comment errors (4100-4199)
  static const int commentNotFound = 4100;
  static const int parentCommentNotFound = 4101;
  static const int commentCreateFailed = 4102;
  static const int commentUpdateFailed = 4103;

  // Report errors (4200-4299)
  static const int reportNotFound = 4200;
  static const int reportAlreadySubmitted = 4201;
  static const int reportTargetNotAllowed = 4202;

  // Follow / block errors (5000-5099)
  static const int cannotFollowSelf = 5000;
  static const int cannotBlockSelf = 5001;
  static const int cannotFollowBlockedUser = 5002;
  static const int followTooFrequent = 5003;
  static const int blockTooFrequent = 5004;

  // School errors (5100-5199)
  static const int schoolNotFound = 5100;
  static const int schoolSuspended = 5101;
  static const int schoolMembershipRequired = 5102;
  static const int memberSuspended = 5103;
  static const int boundToOtherSchool = 5104;
  static const int admissionNotMet = 5105;
  static const int invitationInvalid = 5106;
  static const int versionConflict = 5107;
  static const int stateNotAllowed = 5108;
  static const int lastAdministrator = 5109;
  static const int prerequisiteNotMet = 5110;
  static const int featureDisabled = 5111;

  // File errors (6000-6099)
  static const int fileNotFound = 6000;
  static const int unsupportedFileType = 6001;
  static const int fileUploadFailed = 6002;
  static const int fileSizeExceeded = 6003;

  // Like errors (7000-7099)
  static const int likeTooFrequent = 7000;
  static const int alreadyLiked = 7001;
  static const int notLikedYet = 7002;

  // System / infrastructure errors (8000-8099)
  static const int internalServerError = 8000;
  static const int databaseOperationFailed = 8001;
  static const int cacheUnavailable = 8002;
  static const int cacheOperationFailed = 8003;
  static const int networkError = 8004;

  // External service errors (8100-8199)
  static const int externalServiceFailed = 8100;
  static const int externalServiceTimeout = 8101;
  static const int externalServiceReturnError = 8102;
  static const int externalServiceNotConfigured = 8103;
  static const int emailSendFailed = 8104;
  static const int smsSendFailed = 8105;

  // Platform / rate-limit errors (9000-9099)
  static const int tooManyRequests = 9000;
  static const int ipBlacklisted = 9001;
}

const Map<int, String> _zhErrorCodeMessages = {
  // 成功
  AppErrorCodes.success: '操作成功',

  // 通用/参数错误 (1000-1099)
  AppErrorCodes.parameterEmpty: '参数不能为空',
  AppErrorCodes.parameterFormatError: '参数格式不正确',
  AppErrorCodes.parameterOutOfRange: '参数超出允许范围',
  AppErrorCodes.parameterValidationFailed: '输入内容格式不正确，请检查后重试',
  AppErrorCodes.requestBodyMissing: '请求内容缺失',
  AppErrorCodes.unsupportedContentType: '不支持的请求格式',

  // 通用业务错误 (1100-1199)
  AppErrorCodes.resourceAlreadyExists: '资源已存在',
  AppErrorCodes.operationFailed: '操作失败，请稍后重试',
  AppErrorCodes.dataProcessingFailed: '数据处理失败，请稍后重试',
  AppErrorCodes.invalidStatusForOperation: '当前状态不允许执行此操作',
  AppErrorCodes.operationTooFrequent: '操作过于频繁，请稍后重试',
  AppErrorCodes.resourceExpired: '内容已过期，请重试',

  // 认证错误 (2000-2099)
  AppErrorCodes.unauthorized: '请先登录',
  AppErrorCodes.invalidToken: '验证码或令牌无效，请重试',
  AppErrorCodes.tokenExpired: '令牌已过期，请重试',
  AppErrorCodes.loginExpired: '登录已过期，请重新登录',
  AppErrorCodes.refreshTokenInvalid: '登录状态已失效，请重新登录',
  AppErrorCodes.invalidCredentials: '账号或密码错误',
  AppErrorCodes.oauthCodeInvalid: '第三方授权已失效，请重试',
  AppErrorCodes.oauthProviderNotSupported: '暂不支持该第三方登录方式',
  AppErrorCodes.verificationCodeInvalid: '验证码无效或已过期，请重新获取',
  AppErrorCodes.registrationSessionExpired: '注册会话已过期，请重新开始',
  AppErrorCodes.oauthAccountNotLinked: '该第三方账号尚未绑定本地账号',
  AppErrorCodes.oauthAccountAlreadyLinked: '该第三方账号已被其他账号绑定',
  AppErrorCodes.linkedAccountNotFound: '未找到关联账号，请先登录后绑定',
  AppErrorCodes.contactUnclaimed:
      '该邮箱或手机号属于尚未验证的原有账号。请用原密码登录，或通过“忘记密码”认领；仍无法处理时请联系平台',

  // 权限错误 (2100-2199)
  AppErrorCodes.insufficientPermission: '权限不足',
  AppErrorCodes.postEditDenied: '无权修改他人的帖子',
  AppErrorCodes.postDeleteDenied: '无权删除他人的帖子',
  AppErrorCodes.commentEditDenied: '无权修改他人的评论',
  AppErrorCodes.commentDeleteDenied: '无权删除他人的评论',
  AppErrorCodes.accountDisabled: '账号已被禁用',
  AppErrorCodes.accountNotActive: '账号尚未激活或已被禁用',

  // 用户错误 (3000-3099)
  AppErrorCodes.userNotFound: '用户不存在',
  AppErrorCodes.userEmailNotBound: '尚未绑定邮箱',
  AppErrorCodes.userPhoneNotBound: '尚未绑定手机号',
  AppErrorCodes.accountAlreadyExists: '该账号已存在',
  AppErrorCodes.emailAlreadyRegistered: '该邮箱已被注册',
  AppErrorCodes.oldPasswordMismatch: '当前密码错误',
  AppErrorCodes.passwordMismatch: '密码验证失败',
  AppErrorCodes.cannotOperateSelf: '不能对自己的账号执行此操作',
  AppErrorCodes.noRecoveryChannelAvailable: '该账号未绑定邮箱或手机号，无法接收重置验证码',
  AppErrorCodes.unsupportedVerificationMethod: '不支持的验证方式',
  AppErrorCodes.unsupportedOAuthPlatform: '不支持的第三方平台',
  AppErrorCodes.oauthNotBound: '该第三方账号尚未绑定',

  // 帖子错误 (4000-4099)
  AppErrorCodes.postNotFound: '帖子不存在',
  AppErrorCodes.postCreateFailed: '帖子发布失败',
  AppErrorCodes.postUpdateFailed: '帖子更新失败',

  // 评论错误 (4100-4199)
  AppErrorCodes.commentNotFound: '评论不存在',
  AppErrorCodes.parentCommentNotFound: '要回复的评论不存在',
  AppErrorCodes.commentCreateFailed: '评论发送失败',
  AppErrorCodes.commentUpdateFailed: '评论更新失败',

  // 举报错误 (4200-4299)
  AppErrorCodes.reportNotFound: '举报记录不存在',
  AppErrorCodes.reportAlreadySubmitted: '你已举报过该内容，请勿重复提交',
  AppErrorCodes.reportTargetNotAllowed: '该内容不支持举报',

  // 关注/屏蔽错误 (5000-5099)
  AppErrorCodes.cannotFollowSelf: '不能关注自己',
  AppErrorCodes.cannotBlockSelf: '不能屏蔽自己',
  AppErrorCodes.cannotFollowBlockedUser: '无法关注已屏蔽或屏蔽你的用户',
  AppErrorCodes.followTooFrequent: '关注操作过于频繁，请稍后重试',
  AppErrorCodes.blockTooFrequent: '屏蔽操作过于频繁，请稍后重试',

  // 学校与成员错误 (5100-5199)
  AppErrorCodes.schoolNotFound: '学校不存在或尚未开放',
  AppErrorCodes.schoolSuspended: '学校已暂停服务',
  AppErrorCodes.schoolMembershipRequired: '需要本校成员身份',
  AppErrorCodes.memberSuspended: '你的成员身份已被冻结',
  AppErrorCodes.boundToOtherSchool: '该账号已加入其他学校',
  AppErrorCodes.admissionNotMet: '不满足该校的加入条件',
  AppErrorCodes.invitationInvalid: '邀请无效、已过期或已用完',
  AppErrorCodes.versionConflict: '数据已更新或请求重复，请刷新后重试',
  AppErrorCodes.stateNotAllowed: '当前状态不允许执行此操作',
  AppErrorCodes.lastAdministrator: '不能移除最后一位管理员',
  AppErrorCodes.prerequisiteNotMet: '前提条件尚未满足',
  AppErrorCodes.featureDisabled: '该学校未开启此功能',

  // 文件错误 (6000-6099)
  AppErrorCodes.fileNotFound: '文件不存在',
  AppErrorCodes.unsupportedFileType: '不支持的文件类型',
  AppErrorCodes.fileUploadFailed: '文件上传失败，请重试',
  AppErrorCodes.fileSizeExceeded: '文件大小超出限制',

  // 点赞错误 (7000-7099)
  AppErrorCodes.likeTooFrequent: '点赞过于频繁，请稍后重试',
  AppErrorCodes.alreadyLiked: '已经点过赞了',
  AppErrorCodes.notLikedYet: '尚未点赞，无法取消',

  // 系统/基础设施错误 (8000-8099)
  AppErrorCodes.internalServerError: '服务器开小差了，请稍后重试',
  AppErrorCodes.databaseOperationFailed: '服务暂时不可用，请稍后重试',
  AppErrorCodes.cacheUnavailable: '服务暂时不可用，请稍后重试',
  AppErrorCodes.cacheOperationFailed: '服务暂时不可用，请稍后重试',
  AppErrorCodes.networkError: '网络连接失败，请检查网络后重试',

  // 外部服务错误 (8100-8199)
  AppErrorCodes.externalServiceFailed: '外部服务暂时不可用，请稍后重试',
  AppErrorCodes.externalServiceTimeout: '请求超时，请稍后重试',
  AppErrorCodes.externalServiceReturnError: '外部服务异常，请稍后重试',
  AppErrorCodes.externalServiceNotConfigured: '该服务暂未配置',
  AppErrorCodes.emailSendFailed: '邮件发送失败，请稍后重试',
  AppErrorCodes.smsSendFailed: '短信发送失败，请稍后重试',

  // 平台/限流错误 (9000-9099)
  AppErrorCodes.tooManyRequests: '请求过于频繁，请稍后再试',
  AppErrorCodes.ipBlacklisted: '当前网络访问受限，请稍后再试',
};

const Map<int, String> _enErrorCodeMessages = {
  // Success
  AppErrorCodes.success: 'Operation succeeded',

  // General / parameter errors (1000-1099)
  AppErrorCodes.parameterEmpty: 'Required input cannot be empty',
  AppErrorCodes.parameterFormatError: 'Input format is incorrect',
  AppErrorCodes.parameterOutOfRange: 'Input is out of allowed range',
  AppErrorCodes.parameterValidationFailed: 'Invalid input, please check and try again',
  AppErrorCodes.requestBodyMissing: 'Request body is missing',
  AppErrorCodes.unsupportedContentType: 'Unsupported request format',

  // General business errors (1100-1199)
  AppErrorCodes.resourceAlreadyExists: 'Resource already exists',
  AppErrorCodes.operationFailed: 'Operation failed, please try again later',
  AppErrorCodes.dataProcessingFailed: 'Data processing failed, please try again later',
  AppErrorCodes.invalidStatusForOperation: 'This operation is not allowed in the current state',
  AppErrorCodes.operationTooFrequent: 'Too many requests, please try again later',
  AppErrorCodes.resourceExpired: 'Resource has expired',

  // Authentication errors (2000-2099)
  AppErrorCodes.unauthorized: 'Please sign in first',
  AppErrorCodes.invalidToken: 'Code or token is invalid',
  AppErrorCodes.tokenExpired: 'Token has expired',
  AppErrorCodes.loginExpired: 'Session expired, please sign in again',
  AppErrorCodes.refreshTokenInvalid: 'Session expired, please sign in again',
  AppErrorCodes.invalidCredentials: 'Incorrect username or password',
  AppErrorCodes.oauthCodeInvalid: 'Invalid OAuth authorization code',
  AppErrorCodes.oauthProviderNotSupported: 'Unsupported third-party login method',
  AppErrorCodes.verificationCodeInvalid: 'Verification code is invalid or has expired',
  AppErrorCodes.registrationSessionExpired: 'Registration session expired, please start over',
  AppErrorCodes.oauthAccountNotLinked: 'Third-party account is not linked to a local account',
  AppErrorCodes.oauthAccountAlreadyLinked: 'This third-party account is already linked to another account',
  AppErrorCodes.linkedAccountNotFound: 'No linked account found, please sign in and link first',
  AppErrorCodes.contactUnclaimed:
      'This email or phone belongs to an existing unverified account. Sign in with its password or claim it through “Forgot password”; contact support if neither works',

  // Authorization errors (2100-2199)
  AppErrorCodes.insufficientPermission: 'Insufficient permissions',
  AppErrorCodes.postEditDenied: 'Not authorized to modify another user\'s post',
  AppErrorCodes.postDeleteDenied: 'Not authorized to delete another user\'s post',
  AppErrorCodes.commentEditDenied: 'Not authorized to modify another user\'s comment',
  AppErrorCodes.commentDeleteDenied: 'Not authorized to delete another user\'s comment',
  AppErrorCodes.accountDisabled: 'Account has been disabled',
  AppErrorCodes.accountNotActive: 'Account is not yet activated or has been disabled',

  // User errors (3000-3099)
  AppErrorCodes.userNotFound: 'User not found',
  AppErrorCodes.userEmailNotBound: 'User has no linked email address',
  AppErrorCodes.userPhoneNotBound: 'User has no linked phone number',
  AppErrorCodes.accountAlreadyExists: 'This account already exists',
  AppErrorCodes.emailAlreadyRegistered: 'Email address is already registered',
  AppErrorCodes.oldPasswordMismatch: 'Current password is incorrect',
  AppErrorCodes.passwordMismatch: 'Password verification failed',
  AppErrorCodes.cannotOperateSelf: 'Cannot operate on your own account',
  AppErrorCodes.noRecoveryChannelAvailable: 'Account has no linked email or phone; cannot send reset code',
  AppErrorCodes.unsupportedVerificationMethod: 'Unsupported verification method',
  AppErrorCodes.unsupportedOAuthPlatform: 'Unsupported third-party platform',
  AppErrorCodes.oauthNotBound: 'This third-party account is not yet linked',

  // Post errors (4000-4099)
  AppErrorCodes.postNotFound: 'Post not found',
  AppErrorCodes.postCreateFailed: 'Failed to create post',
  AppErrorCodes.postUpdateFailed: 'Failed to update post',

  // Comment errors (4100-4199)
  AppErrorCodes.commentNotFound: 'Comment not found',
  AppErrorCodes.parentCommentNotFound: 'The comment being replied to does not exist',
  AppErrorCodes.commentCreateFailed: 'Failed to create comment',
  AppErrorCodes.commentUpdateFailed: 'Failed to update comment',

  // Report errors (4200-4299)
  AppErrorCodes.reportNotFound: 'Report not found',
  AppErrorCodes.reportAlreadySubmitted: 'You have already reported this content',
  AppErrorCodes.reportTargetNotAllowed: 'This content cannot be reported',

  // Follow / block errors (5000-5099)
  AppErrorCodes.cannotFollowSelf: 'Cannot follow yourself',
  AppErrorCodes.cannotBlockSelf: 'Cannot block yourself',
  AppErrorCodes.cannotFollowBlockedUser: 'Cannot follow a user who has blocked or been blocked by you',
  AppErrorCodes.followTooFrequent: 'Follow rate limit exceeded, please try again later',
  AppErrorCodes.blockTooFrequent: 'Block rate limit exceeded, please try again later',

  // School errors (5100-5199)
  AppErrorCodes.schoolNotFound: 'School not found or not open yet',
  AppErrorCodes.schoolSuspended: 'This school is suspended',
  AppErrorCodes.schoolMembershipRequired: 'You must be a member of this school',
  AppErrorCodes.memberSuspended: 'Your membership is suspended',
  AppErrorCodes.boundToOtherSchool: 'This account already belongs to another school',
  AppErrorCodes.admissionNotMet: 'You do not meet the requirements to join',
  AppErrorCodes.invitationInvalid: 'The invitation is invalid, expired or used up',
  AppErrorCodes.versionConflict: 'The data has changed, please refresh and try again',
  AppErrorCodes.stateNotAllowed: 'This is not allowed in the current state',
  AppErrorCodes.lastAdministrator: 'The last administrator cannot be removed',
  AppErrorCodes.prerequisiteNotMet: 'Some requirements are not met yet',
  AppErrorCodes.featureDisabled: 'This feature is not available at this school',

  // File errors (6000-6099)
  AppErrorCodes.fileNotFound: 'File not found',
  AppErrorCodes.unsupportedFileType: 'Unsupported file type',
  AppErrorCodes.fileUploadFailed: 'File upload failed',
  AppErrorCodes.fileSizeExceeded: 'File size exceeds the limit',

  // Like errors (7000-7099)
  AppErrorCodes.likeTooFrequent: 'Like rate limit exceeded, please try again later',
  AppErrorCodes.alreadyLiked: 'Already liked',
  AppErrorCodes.notLikedYet: 'Not liked yet, cannot unlike',

  // System / infrastructure errors (8000-8099)
  AppErrorCodes.internalServerError: 'Internal server error, please try again later',
  AppErrorCodes.databaseOperationFailed: 'Service temporarily unavailable, please try again later',
  AppErrorCodes.cacheUnavailable: 'Service temporarily unavailable, please try again later',
  AppErrorCodes.cacheOperationFailed: 'Service temporarily unavailable, please try again later',
  AppErrorCodes.networkError: 'Network connection error, please check your connection',

  // External service errors (8100-8199)
  AppErrorCodes.externalServiceFailed: 'External service is temporarily unavailable, please try again later',
  AppErrorCodes.externalServiceTimeout: 'Request timed out, please try again later',
  AppErrorCodes.externalServiceReturnError: 'External service error, please try again later',
  AppErrorCodes.externalServiceNotConfigured: 'External service is not configured',
  AppErrorCodes.emailSendFailed: 'Failed to send email, please try again later',
  AppErrorCodes.smsSendFailed: 'Failed to send SMS, please try again later',

  // Platform / rate-limit errors (9000-9099)
  AppErrorCodes.tooManyRequests: 'Too many requests, please try again later',
  AppErrorCodes.ipBlacklisted: 'Access is temporarily restricted, please try again later',
};

bool _isChineseLocale() {
  final code =
      (ApiService.currentLocale ?? PlatformDispatcher.instance.locale.languageCode)
          .toLowerCase();
  return code.startsWith('zh');
}

String _defaultErrorMessage() =>
    _isChineseLocale() ? '操作失败，请稍后重试' : 'Operation failed, please try again later';

Map<String, dynamic>? _asJsonMap(Object? data) {
  if (data is Map<String, dynamic>) return data;
  if (data is Map) {
    return data.map((key, value) => MapEntry(key.toString(), value));
  }
  if (data is String && data.trim().startsWith('{')) {
    try {
      final decoded = jsonDecode(data);
      if (decoded is Map<String, dynamic>) return decoded;
    } catch (_) {
      return null;
    }
  }
  return null;
}

/// Extracts the backend business errorCode from [error], inferring one from
/// HTTP status code or transport error type when the server did not include an
/// explicit `errorCode`.
int? extractErrorCode(Object error) {
  if (error is! DioException) return null;

  final data = _asJsonMap(error.response?.data);
  if (data != null) {
    final rawCode = data['errorCode'];
    if (rawCode is int && rawCode != 0) {
      return rawCode;
    }
    if (rawCode is num && rawCode.toInt() != 0) {
      return rawCode.toInt();
    }
    if (data.containsKey('errors')) {
      return AppErrorCodes.parameterValidationFailed;
    }
  }

  switch (error.type) {
    case DioExceptionType.connectionTimeout:
    case DioExceptionType.sendTimeout:
    case DioExceptionType.receiveTimeout:
      return AppErrorCodes.externalServiceTimeout;
    case DioExceptionType.connectionError:
    case DioExceptionType.badCertificate:
      return AppErrorCodes.networkError;
    case DioExceptionType.cancel:
      return null;
    case DioExceptionType.badResponse:
    case DioExceptionType.unknown:
      break;
  }

  final statusCode = error.response?.statusCode;
  return switch (statusCode) {
    400 => AppErrorCodes.parameterValidationFailed,
    401 => AppErrorCodes.unauthorized,
    403 => AppErrorCodes.insufficientPermission,
    404 => AppErrorCodes.operationFailed,
    409 => AppErrorCodes.resourceAlreadyExists,
    413 => AppErrorCodes.fileSizeExceeded,
    415 => AppErrorCodes.unsupportedContentType,
    429 => AppErrorCodes.tooManyRequests,
    502 || 503 || 504 => AppErrorCodes.externalServiceFailed,
    != null when statusCode >= 500 => AppErrorCodes.internalServerError,
    _ => null,
  };
}

/// Returns ONLY the client-inferred user-facing message for [code].
/// Never echoes raw backend `message` / `detail` strings.
String errorMessageFromCode(int? code, {String? fallback}) {
  final table = _isChineseLocale() ? _zhErrorCodeMessages : _enErrorCodeMessages;
  if (code != null && code != 0 && table.containsKey(code)) {
    return table[code]!;
  }
  if (fallback != null && fallback.trim().isNotEmpty) {
    return fallback.trim();
  }
  return _defaultErrorMessage();
}

/// Resolves [error] strictly via its backend `errorCode` (or inferred transport /
/// HTTP errorCode) and returns ONLY the client-inferred user-facing message.
String extractErrorFromException(Object error, {String? fallback}) {
  if (error is DioException) {
    final isZh = _isChineseLocale();
    switch (error.type) {
      case DioExceptionType.connectionTimeout:
        return isZh
            ? '连接超时，请检查网络后重试'
            : 'Connection timed out, please check your network and try again';
      case DioExceptionType.sendTimeout:
        return isZh
            ? '上传超时，请切换网络或减少图片数量后重试'
            : 'Upload timed out, please switch networks or reduce the number of images';
      case DioExceptionType.receiveTimeout:
        return isZh
            ? '服务器响应超时，请稍后重试'
            : 'Server is taking too long, please try again later';
      case DioExceptionType.connectionError:
      case DioExceptionType.badCertificate:
        return isZh
            ? '网络连接失败，请检查网络后重试'
            : 'Network connection failed, please check your network and try again';
      case DioExceptionType.cancel:
        return isZh ? '请求已取消' : 'Request was cancelled';
      case DioExceptionType.badResponse:
      case DioExceptionType.unknown:
        break;
    }

    final code = extractErrorCode(error);
    return errorMessageFromCode(code, fallback: fallback);
  }

  return errorMessageFromCode(null, fallback: fallback);
}
