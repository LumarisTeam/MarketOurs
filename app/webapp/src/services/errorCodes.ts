/**
 * 后端业务错误码 → 用户可读消息映射。
 * 与后端 ErrorCode.cs 保持同步。客户端应基于 errorCode（而非 message）做程序化错误处理。
 *
 * 错误码分段：
 *   0           成功
 *   1000-1099   通用/参数错误
 *   1100-1199   通用业务错误
 *   2000-2099   认证错误
 *   2100-2199   权限错误
 *   3000-3099   用户错误
 *   4000-4099   帖子错误
 *   4100-4199   评论错误
 *   5000-5099   关注/屏蔽错误
 *   6000-6099   文件错误
 *   7000-7099   点赞错误
 *   8000-8099   系统/基础设施错误
 *   8100-8199   外部服务错误
 *   9000-9099   平台/限流错误
 */
const errorCodeMessages: Record<number, string> = {
  // 成功
  0: '操作成功',

  // 通用/参数错误 (1000-1099)
  1000: '参数不能为空',
  1001: '参数格式不正确',
  1002: '参数超出允许范围',
  1003: '参数验证失败',
  1004: '请求体缺失',
  1005: '不支持的 Content-Type',

  // 通用业务错误 (1100-1199)
  1100: '资源已存在',
  1101: '操作失败',
  1102: '数据处理失败',
  1103: '当前状态不允许执行此操作',
  1104: '操作过于频繁，请稍后重试',
  1105: '资源已过期',

  // 认证错误 (2000-2099)
  2000: '请先登录',
  2001: '令牌无效',
  2002: '令牌已过期',
  2003: '登录已过期，请重新登录',
  2004: '刷新令牌无效或已过期',
  2005: '用户名或密码错误',
  2006: 'OAuth 授权码无效',
  2007: '不支持的第三方登录方式',
  2008: '验证码无效或已过期',
  2009: '注册会话已过期，请重新开始',
  2010: '第三方账号未绑定本地账户',
  2011: '该第三方账号已被其他账户绑定',
  2012: '未找到关联账户，请先登录并绑定',
  2013: '该邮箱或手机号属于尚未验证的原有账号。请用原密码登录，或通过“忘记密码”认领；仍无法处理时请联系平台',

  // 权限错误 (2100-2199)
  2100: '权限不足',
  2101: '无权修改他人的帖子',
  2102: '无权删除他人的帖子',
  2103: '无权修改他人的评论',
  2104: '无权删除他人的评论',
  2105: '账号已被禁用',
  2106: '账号尚未激活',

  // 用户错误 (3000-3099)
  3000: '用户不存在',
  3001: '用户未绑定邮箱',
  3002: '用户未绑定手机号',
  3003: '该账号已存在',
  3004: '邮箱已被注册',
  3005: '旧密码错误',
  3006: '密码验证失败',
  3007: '不能操作自己的账号',
  3008: '该账号未绑定邮箱或手机号，无法接收重置验证码',
  3009: '不支持的验证方式',
  3010: '不支持的第三方平台',
  3011: '该第三方账号尚未绑定',

  // 帖子错误 (4000-4099)
  4000: '帖子不存在',
  4001: '帖子创建失败',
  4002: '帖子更新失败',

  // 评论错误 (4100-4199)
  4100: '评论不存在',
  4101: '要回复的评论不存在',
  4102: '评论创建失败',
  4103: '评论更新失败',

  // 举报错误 (4200-4299)
  4200: '举报记录不存在',
  4201: '你已举报过该内容，请勿重复提交',
  4202: '该内容不支持举报',

  // 通知错误 (4300-4399)
  4300: '通知不存在',

  // 关注/屏蔽错误 (5000-5099)
  5000: '不能关注自己',
  5001: '不能屏蔽自己',
  5002: '无法关注已屏蔽或屏蔽您的用户',
  5003: '关注操作过于频繁，请稍后重试',
  5004: '屏蔽操作过于频繁，请稍后重试',

  // 学校与成员错误 (5100-5199)
  5100: '学校不存在或尚未开放',
  5101: '学校已暂停服务',
  5102: '需要本校成员身份',
  5103: '你的成员身份已被冻结',
  5104: '该账号已加入其他学校',
  5105: '不满足该校的加入条件',
  5106: '邀请无效、已过期或已用完',
  5107: '数据已被他人更新或请求重复，请刷新后重试',
  5108: '当前状态不允许执行此操作',
  5109: '不能移除最后一位管理员，请先移交管理权',
  5110: '前提条件尚未满足',
  5111: '该学校未开启此功能',

  // 文件错误 (6000-6099)
  6000: '文件未找到',
  6001: '不支持的文件类型',
  6002: '文件上传失败',
  6003: '文件大小超出限制',

  // 点赞错误 (7000-7099)
  7000: '点赞操作过于频繁，请稍后重试',
  7001: '已点过赞',
  7002: '未点过赞，无法取消',

  // 系统/基础设施错误 (8000-8099)
  8000: '服务器内部错误，请稍后重试',
  8001: '数据库操作失败',
  8002: '缓存服务不可用',
  8003: '缓存操作失败',
  8004: '网络连接异常，请检查网络',

  // 外部服务错误 (8100-8199)
  8100: '外部服务调用失败',
  8101: '外部服务响应超时',
  8102: '外部服务返回错误',
  8103: '外部服务未配置',
  8104: '邮件发送失败',
  8105: '短信发送失败',

  // 平台/限流错误 (9000-9099)
  9000: '请求频率过高，请稍后重试',
  9001: 'IP 已被加入黑名单',
};

const DEFAULT_ERROR_MESSAGE = '操作失败，请稍后重试';

/**
 * 当响应未携带 errorCode 时，根据 HTTP 状态码推断业务错误码。
 */
export function inferErrorCodeFromStatus(status?: number | null, hasValidationErrors = false): number | null {
  if (hasValidationErrors) return 1003;
  switch (status) {
    case 400:
      return 1003;
    case 401:
      return 2000;
    case 403:
      return 2100;
    case 404:
      return 1101;
    case 409:
      return 1100;
    case 413:
      return 6003;
    case 415:
      return 1005;
    case 429:
      return 9000;
    case 502:
    case 503:
    case 504:
      return 8100;
    default:
      if (status != null && status >= 500) return 8000;
      return null;
  }
}

/**
 * 严格根据后端返回的 errorCode 推断用户可读消息（不直接回显服务端原始 message）。
 */
export function getErrorMessage(errorCode?: number | null, fallback?: string | null): string {
  if (errorCode != null && errorCode !== 0 && errorCodeMessages[errorCode]) {
    return errorCodeMessages[errorCode];
  }
  if (fallback && fallback.trim()) {
    return fallback.trim();
  }
  return DEFAULT_ERROR_MESSAGE;
}

/**
 * 从任意 catch 到的 error 中提取基于 errorCode 推断的用户可读消息。
 */
export function extractUserMessage(err: unknown, fallback?: string): string {
  if (err && typeof err === 'object' && 'errorCode' in err) {
    const code = (err as { errorCode?: number | null }).errorCode;
    return getErrorMessage(code, fallback);
  }
  if (err && typeof err === 'object' && 'userMessage' in err) {
    return (err as { userMessage: string }).userMessage || fallback || DEFAULT_ERROR_MESSAGE;
  }
  return fallback || DEFAULT_ERROR_MESSAGE;
}

/** 取出业务错误码；无法识别时返回 0。 */
export function errorCodeOf(err: unknown): number {
  const code = err && typeof err === 'object' && 'errorCode' in err ? (err as { errorCode?: unknown }).errorCode : 0;
  return typeof code === 'number' ? code : 0;
}

export { errorCodeMessages, DEFAULT_ERROR_MESSAGE };
