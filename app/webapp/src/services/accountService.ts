import { apiClient } from './apiClient';
import { BIND_FLOW, beginOAuth, takeOAuthVerifier } from '../multischool/oauth';

export interface AccountOverview {
  currentSchool: { slug: string; name: string } | null;
  memberStatus: 'Active' | 'Suspended' | 'Left' | null;
  identities: string[];
  maskedEmail: string | null;
  maskedPhone: string | null;
}
export type TransferStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled' | 'Expired';
export interface TransferView {
  id: string; accountId: string; sourceSchoolId: string; sourceMemberId: string; sourceSuspended: boolean;
  targetSchoolId: string; targetMemberId: string | null; status: TransferStatus; reason: string; decisionReason: string | null;
  createdAt: string; expiresAt: string | null; decidedAt: string | null;
}
export type AppealKind = 'Suspension' | 'HistoricalContent';
export type AppealStatus = 'Pending' | 'Approved' | 'Rejected';
export interface AppealView {
  id: string; accountId: string; schoolId: string; memberId: string; kind: AppealKind; targetType: string | null; targetId: string | null;
  statement: string; status: AppealStatus; decisionReason: string | null; createdAt: string; decidedAt: string | null;
}

/** 本人平台账号；学校会话与账号会话均可使用。 */
export const accountService = {
  overview: () => apiClient.get<AccountOverview>('/v2/account'),
  sendContactCode: (contact: string) => apiClient.post<{ flowId: string }>('/v2/account/contact/send-code', { contact }),
  changeContact: (data: { contact: string; flowId: string; code: string }) => apiClient.post<void>('/v2/account/contact', data),
  changePassword: (data: { oldPassword: string; newPassword: string }) =>
    apiClient.put<void>('/v2/account/password', data),
  bind: async (provider: string, returnUrl: string) =>
    apiClient.post<string>('/v2/account/identities/bind', { provider, returnUrl, codeChallenge: await beginOAuth(BIND_FLOW) }),
  /** 授权完成后由发起的标签页确认；没有校验值时不发出请求，因此他人发来的授权地址不会产生绑定。 */
  confirmBinding: async (code: string) => {
    const codeVerifier = takeOAuthVerifier(BIND_FLOW);
    if (!codeVerifier) throw Object.assign(new Error('missing OAuth verifier'), { errorCode: 2006 });
    return apiClient.post<void>('/v2/account/identities/bind/confirm', { code, codeVerifier });
  },
  sendUnbindCode: () => apiClient.post<{ flowId: string }>('/v2/account/identities/unbind-code'),
  unbind: (data: { provider: string; flowId: string; code: string }) => apiClient.post<void>('/v2/account/identities/unbind', data),
  transfers: () => apiClient.get<TransferView[]>('/v2/account/transfers'),
  applyTransfer: (data: { targetSlug: string; inviteCode?: string; reason: string; confirmed: boolean }) =>
    apiClient.post<TransferView>('/v2/account/transfers', data),
  cancelTransfer: (id: string) => apiClient.post<TransferView>(`/v2/account/transfers/${id}/cancel`),
  leave: (data: { reason: string; confirmed: boolean }) => apiClient.post<void>('/v2/account/leave', data),
  appeals: () => apiClient.get<AppealView[]>('/v2/account/appeals'),
  appeal: (data: { kind: AppealKind; schoolSlug: string; targetType?: string; targetId?: string; statement: string }) =>
    apiClient.post<AppealView>('/v2/account/appeals', data),
};
