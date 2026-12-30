import { apiClient } from './apiClient';
import type {
  AddIpRequest,
  BlacklistStats,
  CommentDto,
  IpCheckResult,
  LogDistribution,
  LogEntry,
  LogStatistics,
  PaginatedResponse,
  PagedResult,
  PostDto,
  PostTagCreateDto,
  PostTagDto,
  PostTagUpdateDto,
  RemoveIpRequest,
  TeacherCommentItem,
  ReportDto,
} from '../types';

export const adminService = {
  getReports: (pageIndex = 1, pageSize = 10, status?: number, targetType?: number) => {
    const params = new URLSearchParams({ PageIndex: String(pageIndex), PageSize: String(pageSize) });
    if (status !== undefined) params.append('status', String(status));
    if (targetType !== undefined) params.append('targetType', String(targetType));
    return apiClient.get<PagedResult<ReportDto>>(`/Report?${params}`);
  },
  updateReportStatus: (id: string, data: { status: number; resolutionNote?: string }) => apiClient.put<ReportDto>(`/Report/${id}/status`, data),
  getLogs: (
    pageIndex: number = 1,
    pageSize: number = 10,
    searchTerm?: string,
    levelFilter?: string,
    timeRange?: string
  ) => {
    const params = new URLSearchParams({
      pageIndex: pageIndex.toString(),
      pageSize: pageSize.toString(),
    });
    if (searchTerm) params.append('searchTerm', searchTerm);
    if (levelFilter) params.append('levelFilter', levelFilter);
    if (timeRange) params.append('timeRange', timeRange);
    return apiClient.get<PaginatedResponse<LogEntry>>(`/v2/platform/logs?${params.toString()}`);
  },

  getLogStatistics: () =>
    apiClient.get<LogStatistics>('/v2/platform/logs/statistics'),

  cleanupLogs: (days: number = 7) =>
    apiClient.post<unknown>(`/v2/platform/logs/cleanup?days=${days}`),

  getLogDistribution: (timeRange: string = 'today') =>
    apiClient.get<LogDistribution[]>(`/v2/platform/logs/distribution?timeRange=${timeRange}`),

  getBlacklistStats: () =>
    apiClient.get<BlacklistStats>('/v2/platform/ip-blacklist/stats'),

  addIpToBlacklist: (data: AddIpRequest) =>
    apiClient.post<string>('/v2/platform/ip-blacklist/add', data),

  removeIpFromBlacklist: (data: RemoveIpRequest) =>
    apiClient.post<string>('/v2/platform/ip-blacklist/remove', data),

  refreshBlacklist: () =>
    apiClient.post<string>('/v2/platform/ip-blacklist/refresh'),

  checkIp: (ip: string) =>
    apiClient.get<IpCheckResult>(`/v2/platform/ip-blacklist/check/${ip}`),

  cleanCache: () =>
    apiClient.get<string>('/v2/platform/cache/clean'),

  /** 待审队列；合同不提供已通过评论与评价的全量管理列表。 */
  getPosts: (page: number, pageSize: number, pending: boolean, keyword = '') => {
    const params = new URLSearchParams({ PageIndex: String(page), PageSize: String(pageSize) });
    if (pending) params.set('Pending', 'true');
    else if (keyword) params.set('Keyword', keyword);
    return apiClient.get<PagedResult<PostDto>>(`/Post?${params}`);
  },

  getPendingComments: (page: number, pageSize: number) =>
    apiClient.get<PagedResult<CommentDto>>(`/Comment?${new URLSearchParams({ PageIndex: String(page), PageSize: String(pageSize) })}`),

  getPendingTeacherComments: (page: number, pageSize: number) =>
    apiClient.get<PagedResult<TeacherCommentItem>>(`/TeacherComment/admin/list?${new URLSearchParams({ Page: String(page), PageSize: String(pageSize) })}`),

  review: (kind: 'Post' | 'Comment' | 'TeacherComment', id: string, isReview: boolean, reviewNote?: string) =>
    apiClient.put<unknown>(kind === 'TeacherComment' ? `/TeacherComment/admin/review/${id}` : `/${kind}/${id}/review`, { isReview, reviewNote }),

  deleteTeacherComment: (id: string) =>
    apiClient.delete<void>(`/TeacherComment/${id}`),

  updatePostTag: (id: string, data: { tagId: string | null }) =>
    apiClient.post<PostDto>(`/Post/${id}/tag`, data),

  getPostTags: () =>
    apiClient.get<PostTagDto[]>('/PostTag/admin'),

  createPostTag: (data: PostTagCreateDto) =>
    apiClient.post<PostTagDto>('/PostTag', data),

  updatePostTagDefinition: (id: string, data: PostTagUpdateDto) =>
    apiClient.put<PostTagDto>(`/PostTag/${id}`, data),

  deletePost: (id: string) =>
    apiClient.delete<void>(`/Post/${id}`),

  deleteComment: (id: string) =>
    apiClient.delete<void>(`/Comment/${id}`),
};
