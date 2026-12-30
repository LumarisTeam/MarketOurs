import { apiClient } from './apiClient';

export interface SchoolSummary {
  slug: string; name: string; description: string | null; region: string | null; logoUrl: string | null;
  joinPolicy: JoinPolicy; readPolicy: ReadPolicy;
}
export type JoinPolicy = 'Closed' | 'Open' | 'InviteOrReview' | 'Invite' | 'VerifiedDomain' | 'CampusSSO';
export type ReadPolicy = 'Public' | 'MembersOnly';
export interface SchoolInfo extends SchoolSummary {
  status: string;
  features: { teacherReviews: boolean; postReviewRequired: boolean; hotList: boolean };
}
export interface AuthOutcome {
  status: 'Authenticated' | 'EnrollmentRequired' | 'BoundElsewhere' | 'ReviewPending' | 'ReviewRejected';
  tokens?: { accessToken: string; refreshToken: string } | null;
  memberId?: string | null;
  ticket?: string | null;
  joinPolicy?: JoinPolicy | null;
  currentSchool?: { slug: string; name: string } | null;
}
export interface SchoolMember {
  id: string; name: string; avatar: string; role: SchoolRole; status: 'Active' | 'Suspended' | 'Left'; joinSource: string;
  joinedAt: string; verifiedAt: string | null; suspendedAt: string | null; suspensionReason: string | null; version: number;
}
export type SchoolRole = 'Member' | 'Moderator' | 'SchoolAdmin';
export interface SchoolStatistics {
  activeMembers: number; suspendedMembers: number; posts: number; pendingPosts: number; pendingComments: number; pendingReports: number;
}
export interface Invitation {
  id: string; purpose: string; hasRecipient: boolean; maxUses: number; usedCount: number; createdAt: string; expiresAt: string; revokedAt: string | null;
}

export const schoolService = {
  directory: () => apiClient.get<SchoolSummary[]>('/v2/schools', { auth: false }),
  info: () => apiClient.get<SchoolInfo>('/info'),
  confirmMembership: (ticket: string, inviteCode?: string, reason?: string) =>
    apiClient.post<AuthOutcome>('/memberships/confirm', { ticket, reason, inviteCode: inviteCode || undefined, deviceType: 'Web' }),
  sendAdminInviteCode: (data: { inviteCode: string; email: string }) => apiClient.post<{ flowId: string }>('/admin-invitations/send-code', data),
  acceptAdminInvite: (data: { flowId: string; inviteCode: string; email: string; code: string; name?: string; password?: string }) =>
    apiClient.post<{ memberId: string; role: SchoolRole; schoolStatus: string }>('/admin-invitations/accept', data),

  statistics: () => apiClient.get<SchoolStatistics>('/admin/statistics'),
  joinRequests: (page: number) => apiClient.get<{ id: string; name: string; reason?: string; createdAt: string }[]>(`/admin/join-requests?page=${page}`),
  reviewJoin: (id: string, approve: boolean) => apiClient.put<boolean>(`/admin/join-requests/${id}`, { approve }),
  members: (page: number, pageSize: number) => apiClient.get<SchoolMember[]>(`/admin/members?page=${page}&pageSize=${pageSize}`),
  setRole: (id: string, role: SchoolRole) => apiClient.put<SchoolMember>(`/admin/members/${id}/role`, { role }),
  setMemberStatus: (id: string, suspended: boolean, reason: string) => apiClient.put<SchoolMember>(`/admin/members/${id}/status`, { suspended, reason }),
  invitations: () => apiClient.get<Invitation[]>('/invitations'),
  createInvitation: (data: { recipient?: string; maxUses: number; validDays: number }) => apiClient.post<{ code: string; invitation: Invitation }>('/invitations', data),
  revokeInvitation: (id: string) => apiClient.delete<void>(`/invitations/${id}`),
  sensitiveWords: () => apiClient.get<{ id: string; word: string; isEnabled: boolean }[]>('/admin/sensitive-words'),
  addSensitiveWord: (word: string) => apiClient.post<{ id: string }>('/admin/sensitive-words', { word }),
  deleteSensitiveWord: (id: string) => apiClient.delete<void>(`/admin/sensitive-words/${id}`),
};
