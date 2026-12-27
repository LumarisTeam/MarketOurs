/**
 * Auth Models
 */
export interface LoginRequest {
  account: string;
  password: string;
  deviceType?: string;
}

export interface UserCreateDto {
  account: string;
  password: string;
  name: string;
  avatar?: string;
  role?: string;
}

export interface RefreshRequest {
  refreshToken: string;
  deviceType?: string;
}

export interface TokenDto {
  accessToken: string;
  refreshToken: string;
}

export interface ForgotPasswordRequest {
  account: string;
  captchaToken?: string;
}

export interface ResetPasswordRequest {
  account: string;
  token: string;
  newPassword: string;
}

export interface VerifyRegistrationRequest {
  registrationToken: string;
  code: string;
}

export interface VerifyCodeRequest {
  code: string;
}

export interface UnbindThirdPartyRequest {
  provider: string;
  channel: string;
  code: string;
}

export interface SendCodeRequest {
  account: string;
  captchaToken?: string;
}

export interface LoginByCodeRequest {
  account: string;
  code: string;
  deviceType?: string;
}

/**
 * User Models
 */
export interface UserDto {
  id: string;
  email: string;
  phone: string;
  name: string;
  role: string;
  avatar: string;
  info: string;
  createdAt: string;
  lastLoginAt: string;
  isActive: boolean;
  isEmailVerified: boolean;
  isPhoneVerified: boolean;
  oursId?: string;
  githubId?: string;
  googleId?: string;
  weixinId?: string;
}

export interface PublicUserProfileDto {
  id: string;
  name: string;
  role: string;
  avatar: string;
  info: string;
  createdAt: string;
  followerCount: number;
  followingCount: number;
  relationshipStatus?: FollowStatsDto | null;
}

export interface FollowToggleResult {
  isFollowing: boolean;
  followerCount: number;
  followingCount: number;
}

export interface FollowStatsDto {
  followerCount: number;
  followingCount: number;
  isFollowing: boolean;
  isFollowedBy: boolean;
  isBlocked: boolean;
  isBlockedBy: boolean;
}

export interface UserUpdateDto {
  name?: string;
  avatar?: string;
  info?: string;
  email?: string;
  phone?: string;
  oursId?: string;
  githubId?: string;
  googleId?: string;
  weixinId?: string;
}

export interface UserSimpleDto {
  id: string;
  name: string;
  avatar: string;
}

export interface ChangePasswordRequest {
  oldPassword: string;
  newPassword: string;
}

export interface AdminResetPasswordRequest {
  newPassword: string;
}

/**
 * Post Models
 */
export interface PostTagDto {
  id: string;
  name: string;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface PostTagCreateDto {
  name: string;
}

export interface PostTagUpdateDto {
  name: string;
  isActive: boolean;
}

export interface PostDto {
  id: string;
  title: string;
  content: string;
  images: string[];
  createdAt: string;
  updatedAt: string;
  userId: string;
  author?: UserSimpleDto | null;
  tagId?: string | null;
  tag?: PostTagDto | null;
  likes: number;
  dislikes: number;
  isLiked?: boolean;
  isDisliked?: boolean;
  watch: number;
  heat?: number | null;
  ipLocation?: string | null;
  isReview: boolean;
  aiReason?: string | null;
  aiReviewedOn?: string | null;
  reviewedOn?: string | null;
  reviewedBy?: string | null;
}

export interface PostCreateDto {
  title: string;
  content: string;
  images?: string[];
  userId: string;
  uploadKey?: string;
  tagId?: string | null;
}

export interface PostUpdateDto {
  title: string;
  content: string;
  images?: string[];
  isReview?: boolean;
  uploadKey?: string;
  tagId?: string | null;
}

/**
 * Comment Models
 */
export interface CommentDto {
  id: string;
  content: string;
  images: string[];
  likes: number;
  dislikes: number;
  isLiked?: boolean;
  isDisliked?: boolean;
  ipLocation?: string | null;
  isReview: boolean;
  createdAt: string;
  updatedAt: string;
  userId: string;
  author?: UserSimpleDto | null;
  postId: string;
  parentCommentId: string | null;
  repliedComments?: CommentDto[];
  aiReason?: string | null;
  aiReviewedOn?: string | null;
  reviewedOn?: string | null;
  reviewedBy?: string | null;
}

export interface CommentCreateDto {
  content: string;
  images?: string[];
  userId: string;
  postId: string;
  parentCommentId?: string | null;
  uploadKey?: string;
}

export interface CommentUpdateDto {
  content: string;
  images?: string[];
  uploadKey?: string;
}

/**
 * Admin Models
 */
export interface LogEntry {
  timestamp: string;
  level: string;
  exception: string | null;
  properties: unknown | null;
  message: string | null;
}

export interface LogStatistics {
  totalCount: number;
  levelCounts: Record<string, number>;
}

export interface LogDistribution {
  timePoint: string;
  totalCount: number;
  errorCount: number;
  infoCount: number;
  warningCount: number;
}

export interface BlacklistStats {
  totalIps: number;
  totalCidrRanges: number;
  cacheHits: number;
  cacheMisses: number;
  blacklistHits: number;
  lastRefreshTime: string;
}

export interface AddIpRequest {
  ip: string;
  reason?: string | null;
}

export interface RemoveIpRequest {
  ip: string;
  reason?: string | null;
}

export interface IpCheckResult {
  ip: string;
  isBlacklisted: boolean;
  checkTime: string;
}

export interface AdminTrendPointDto {
  date: string;
  posts: number;
  users: number;
}

export interface AdminRecentActivityDto {
  id: string;
  type: string;
  title: string;
  description: string;
  timestamp: string;
}

export interface AdminOverviewDto {
  totalUsers: number;
  activeUsers: number;
  totalPosts: number;
  postsCreatedInLast7Days: number;
  totalLogs: number;
  errorLogs: number;
  blacklistHits: number;
  cacheHits: number;
  postTrend: AdminTrendPointDto[];
  recentActivities: AdminRecentActivityDto[];
}

export interface UpdateUserStatusRequest {
  isActive: boolean;
}

export interface UpdatePostReviewRequest {
  isReview: boolean;
}

export interface UpdateCommentReviewRequest {
  isReview: boolean;
}

export interface CreateTeacherCommentRequest {
  teacherName: string;
  courseName: string;
  comment?: string | null;
  star: number;
}

export interface UpdateTeacherCommentRequest {
  teacherName: string;
  courseName: string;
  comment?: string | null;
  star: number;
}

export interface ReviewTeacherCommentRequest {
  isReview: boolean;
  reviewNote?: string | null;
}

export interface TeacherCommentQueryRequest {
  teacherName?: string;
  courseName?: string;
  isReview?: boolean;
  minStar?: number;
  page?: number;
  pageSize?: number;
}

export interface TeacherCommentItem {
  key: string;
  teacherName: string;
  courseName: string;
  userId: string;
  author?: UserSimpleDto | null;
  comment?: string | null;
  star: number;
  isReview: boolean;
  aiReason?: string | null;
  aiReviewedOn?: string | null;
  reviewedOn?: string | null;
  reviewedBy?: string | null;
  createdOn: string;
}

export interface TeacherCommentSummary {
  teacherName: string;
  totalCount: number;
  averageStar: number;
  courses: string[];
}

export const ReportTargetType = { Post: 0, Comment: 1, User: 2 } as const;
export const ReportStatus = { Pending: 0, Resolved: 1, Rejected: 2 } as const;
export const ReportReason = { SpamOrAdvertising: 0, FraudOrTransactionRisk: 1, SexualOrInappropriate: 2, HateOrHarassment: 3, Other: 4 } as const;
export interface ReportDto { id: string; targetType: number; targetId: string; targetSummary: string; reporterUserId: string; reporterName: string; reason: number; description?: string | null; status: number; reviewedByUserId?: string | null; resolutionNote?: string | null; reviewedAt?: string | null; createdAt: string; }

/**
 * Notification Models
 */
export const NotificationType = {
  CommentReply: 0,
  PostReply: 1,
  HotList: 2,
  System: 3,
  Review: 4,
} as const;

export type NotificationType = typeof NotificationType[keyof typeof NotificationType];

export type NotificationParams =
  | { $type: "commentReply"; commenterName: string; bodySnippet: string }
  | { $type: "postReply"; commenterName: string; bodySnippet: string }
  | { $type: "hotList"; header: string; posts: Array<{ id: string; title: string }> }
  | { $type: "review"; entityType: "post" | "comment" | "teacherComment"; name: string; approved: boolean; reason?: string | null }
  | { $type: "system"; message: string }

export interface NotificationDto {
  id: string;
  userId: string;
  title: string;
  content: string;
  type: NotificationType;
  targetId: string | null;
  isRead: boolean;
  createdAt: string;
  params?: NotificationParams;
}

export interface PushSettingsDto {
  enableEmailNotifications: boolean;
  enableHotListPush: boolean;
  enableCommentReplyPush: boolean;
}

/**
 * Like/Dislike toggle result returned by backend
 */
export interface LikeToggleResult {
  isLiked: boolean;
  isDisliked: boolean;
  likeCount: number;
  dislikeCount: number;
}

export interface CourseCommentSummary {
  courseName: string;
  totalCount: number;
  averageStar: number;
  latestCommentOn: string | null;
  starDistribution: { star: number; count: number }[];
}
