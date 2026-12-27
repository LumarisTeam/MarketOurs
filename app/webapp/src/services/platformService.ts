import { apiClient } from './apiClient';
import type { AppealStatus, AppealView, TransferStatus, TransferView } from './accountService';
import type { JoinPolicy, ReadPolicy } from './schoolService';

export type SchoolStatus = 'Draft' | 'Pilot' | 'Active' | 'Suspended' | 'Archived';
export type ProvisioningStatus = 'Pending' | 'Running' | 'Ready' | 'Failed';
export interface PlatformSchool {
  id: string; slug: string; name: string; description: string; region: string; logoUrl: string | null; status: SchoolStatus;
  readPolicy: ReadPolicy; joinPolicy: JoinPolicy; verifiedDomains: string[]; campusNamespaces: string[]; memberLimit: number | null;
  features: { teacherReviews: boolean; postReviewRequired: boolean; hotList: boolean };
  provisioningStatus: ProvisioningStatus; provisioningStep: string | null; provisioningError: string | null;
  templateId: string | null; templateVersion: number; policyVersion: number; version: number;
  memberCount: number; postCount: number; adminCount: number; missingRequirements: string[]; deliveryPaused: boolean;
  requestLimitPerMinute: number | null; uploadLimitPerDay: number | null;
}
export interface Provisioning {
  operationId: string; schoolId: string; templateId: string; templateVersion: number; status: ProvisioningStatus;
  step: string | null; error: string | null; createdAt: string; updatedAt: string;
}
export interface PlatformAudit {
  id: string; operationId: string; schoolId: string | null; actorAccountId: string | null; actorMemberId: string | null; action: string;
  targetType: string; targetId: string; beforeState: string | null; afterState: string | null; result: 'Succeeded' | 'Rejected' | 'Failed';
  reason: string | null; requestId: string | null; createdAt: string;
}
export interface StatusReport {
  operations: {
    status: SchoolStatus; deliveryPaused: boolean; membersJoinedLastDay: number; postsLastDay: number; pendingReviews: number;
    events: Record<string, number>; oldestPendingEventAt: string | null; failedByType: Record<string, number>;
  };
  alerts: { kind: string; detail: string }[];
}
export type SchoolSettings = Partial<Pick<PlatformSchool, 'name' | 'description' | 'region' | 'logoUrl' | 'readPolicy' | 'joinPolicy'
  | 'verifiedDomains' | 'campusNamespaces' | 'memberLimit' | 'requestLimitPerMinute' | 'uploadLimitPerDay'>>
  & { teacherReviewEnabled?: boolean; postReviewRequired?: boolean; hotListEnabled?: boolean };
export type Transition = 'pilot' | 'activate' | 'suspend' | 'resume' | 'archive';
export const TEMPLATE = 'campus-v1';

const root = '/v2/platform';
/** 同一次用户操作重试时必须沿用同一个键，由调用方保存。 */
const command = (key: string) => ({ headers: { 'Idempotency-Key': key } });
const paged = (page: number, pageSize: number, status?: string) =>
  new URLSearchParams({ page: String(page), pageSize: String(pageSize), ...(status ? { status } : {}) });

export const platformService = {
  schools: (page = 1, pageSize = 20, status?: SchoolStatus) => apiClient.get<PlatformSchool[]>(`${root}/schools?${paged(page, pageSize, status)}`),
  school: (id: string) => apiClient.get<PlatformSchool>(`${root}/schools/${id}`),
  create: (key: string, data: { name: string; slug: string; readPolicy: ReadPolicy; joinPolicy: JoinPolicy }) =>
    apiClient.post<PlatformSchool>(`${root}/schools`, { ...data, template: TEMPLATE }, command(key)),
  update: (key: string, id: string, expectedVersion: number, data: SchoolSettings) =>
    apiClient.patch<PlatformSchool>(`${root}/schools/${id}`, { ...data, expectedVersion }, command(key)),
  initialize: (key: string, id: string, expectedVersion: number) =>
    apiClient.post<Provisioning>(`${root}/schools/${id}/initialize`, { template: TEMPLATE, expectedVersion }, command(key)),
  operation: (id: string, operationId: string) => apiClient.get<Provisioning>(`${root}/schools/${id}/operations/${operationId}`),
  inviteAdmin: (key: string, id: string, email: string, expiresAt: string) =>
    apiClient.post<{ id: string; expiresAt: string }>(`${root}/schools/${id}/admin-invitations`, { email, expiresAt }, command(key)),
  transition: (key: string, id: string, action: Transition, expectedVersion: number, reason: string) =>
    apiClient.post<PlatformSchool>(`${root}/schools/${id}/${action}`, { expectedVersion, reason }, command(key)),
  setDelivery: (key: string, id: string, paused: boolean, expectedVersion: number, reason: string) =>
    apiClient.post<PlatformSchool>(`${root}/schools/${id}/delivery/${paused ? 'pause' : 'resume'}`, { expectedVersion, reason }, command(key)),
  requeue: (key: string, id: string, reason: string) => apiClient.post<number>(`${root}/schools/${id}/events/requeue`, { reason }, command(key)),
  statusReport: (id: string) => apiClient.get<StatusReport>(`${root}/schools/${id}/status-report`),
  schoolAudit: (id: string, page = 1) => apiClient.get<PlatformAudit[]>(`${root}/schools/${id}/audit?${paged(page, 50)}`),
  audit: (page = 1, pageSize = 50) => apiClient.get<PlatformAudit[]>(`${root}/audit?${paged(page, pageSize)}`),
  transfers: (page: number, status?: TransferStatus) => apiClient.get<TransferView[]>(`${root}/transfers?${paged(page, 20, status)}`),
  approveTransfer: (id: string, data: { reason: string; reviewedSanction: boolean; reviewedSuspendedSchool: boolean }) =>
    apiClient.post<TransferView>(`${root}/transfers/${id}/approve`, data),
  rejectTransfer: (id: string, reason: string) => apiClient.post<TransferView>(`${root}/transfers/${id}/reject`, { reason }),
  appeals: (page: number, status?: AppealStatus) => apiClient.get<AppealView[]>(`${root}/appeals?${paged(page, 20, status)}`),
  decideAppeal: (id: string, approve: boolean, reason: string) => apiClient.post<AppealView>(`${root}/appeals/${id}/decide`, { approve, reason }),
  setAccountStatus: (id: string, data: { isActive: boolean; reason: string; acknowledgeLastAdmin: boolean }) =>
    apiClient.put<void>(`${root}/accounts/${id}/status`, data),
  resetPassword: (id: string, data: { newPassword: string; reason: string }) => apiClient.put<void>(`${root}/accounts/${id}/password`, data),
};
