import { apiClient, BASE_URL } from './apiClient';
import type { AuthOutcome } from './schoolService';
import type { TokenDto } from '../types';
import { schoolSlug } from '../multischool/runtime';
import { beginOAuth, takeOAuthVerifier } from '../multischool/oauth';

export type CaptchaScene = 'register' | 'login' | 'password_reset';

export interface CaptchaChallenge {
  token: string;
  backgroundImage: string;
  puzzleImage: string;
  puzzleWidth: number;
  puzzleHeight: number;
  puzzleY: number;
  width?: number;
  height?: number;
}

type Flow = { flowId: string };
type CodeProof = { flowId: string; account: string; code: string };
const deviceType = 'Web';

export const authService = {
  login: (data: { account: string; password: string }) => apiClient.post<AuthOutcome>('/Auth/login', { ...data, deviceType }),

  sendLoginCode: (data: { account: string; captchaToken: string }) => apiClient.post<Flow>('/Auth/send-login-code', data),

  loginByCode: (data: CodeProof) => apiClient.post<AuthOutcome>('/Auth/login-by-code', { ...data, deviceType }),

  register: (data: { account: string; password: string; name: string; captchaToken: string }) => apiClient.post<Flow>('/Auth/register', data),

  verifyRegistration: (data: CodeProof) => apiClient.post<AuthOutcome>('/Auth/register/verify', { ...data, deviceType }),

  /** 第三方登录回跳只带一次性兑换码。 */
  exchange: async (code: string) => {
    // 只有发起登录的这个标签页持有校验值；没有时不发出兑换请求。
    const codeVerifier = takeOAuthVerifier(schoolSlug!);
    if (!codeVerifier) throw new Error('missing OAuth verifier');
    return apiClient.post<AuthOutcome>('/Auth/exchange', { code, codeVerifier, deviceType });
  },

  getExternalProviders: () => apiClient.get<string[]>('/v2/auth/external-providers', { auth: false }),

  getExternalLoginUrl: async (provider: string, returnUrl: string) =>
    `${BASE_URL}/v2/s/${schoolSlug}/Auth/external-login?${new URLSearchParams({ provider, returnUrl, deviceType, codeChallenge: await beginOAuth(schoolSlug!) })}`,

  // 平台账号：学校停用或成员被冻结时仍可使用
  accountLogin: (data: { account: string; password: string }) => apiClient.post<TokenDto>('/v2/account/login', { ...data, deviceType }, { auth: false }),

  platformLogin: (data: { account: string; password: string }) => apiClient.post<TokenDto>('/v2/platform/auth/login', { ...data, deviceType }, { auth: false }),

  forgotPassword: (data: { account: string; captchaToken: string }) => apiClient.post<Flow>('/v2/account/password/forgot', data, { auth: false }),

  resetPassword: (data: CodeProof & { newPassword: string }) => apiClient.post<void>('/v2/account/password/reset', data, { auth: false }),

  getCaptchaChallenge: (scene: CaptchaScene, channel: 'email' | 'sms', signal?: AbortSignal) =>
    apiClient.get<CaptchaChallenge>(`/v2/auth/captcha-challenge?${new URLSearchParams({ scene, channel })}`, { signal, auth: false }),

  verifyCaptcha: (data: { token: string; x: number; scene: CaptchaScene; channel: 'email' | 'sms' }) =>
    apiClient.post<string>('/v2/auth/verify-captcha', data, { auth: false }),
};
