/**
 * Kiểu dữ liệu của API, khớp `docs/05_api_contract.md`.
 * Không dùng `any` — mọi phản hồi đều có kiểu tường minh.
 */

/** Phản hồi ProblemDetails có thêm mã lỗi (RFC 7807 + `code`). */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  code?: string
  traceId?: string
  errors?: Record<string, string[]>
}

/** Người dùng trả kèm kết quả xác thực. */
export interface AuthUser {
  id: string
  userName: string
  email: string
  displayName: string
  avatarUrl?: string | null
  roles: string[]
  emailConfirmed?: boolean
}

export type ProfileVisibility = 'Everyone' | 'Friends'
export type AudienceScope = 'Everyone' | 'Friends' | 'Nobody'

/** Kết quả đăng ký / đăng nhập / làm mới token. */
export interface AuthResponse {
  accessToken: string
  accessTokenExpiresAt: string
  refreshToken: string
  refreshTokenExpiresAt: string
  user: AuthUser
}

/** Thông tin một phiên đăng nhập đang hoạt động. */
export interface UserSession {
  sessionId: string
  deviceName: string | null
  ipAddress: string | null
  userAgent: string | null
  createdAt: string
  expiresAt: string
  isCurrent: boolean
}

/** Hồ sơ đầy đủ của chính người dùng đang đăng nhập. */
export interface MyProfile {
  id: string
  userName: string
  email: string
  displayName: string
  bio: string | null
  avatarUrl: string | null
  coverUrl: string | null
  location: string | null
  dateOfBirth: string | null
  followerCount: number
  followingCount: number
  friendCount: number
  language: 'vi' | 'en'
  roles: string[]
  createdAt: string
  emailConfirmed?: boolean
  profileVisibility?: ProfileVisibility
  defaultPostVisibility?: Visibility
  whoCanMessage?: AudienceScope
  whoCanCall?: AudienceScope
  showOnlineStatus?: boolean
  showReadReceipts?: boolean
}

/** Một dòng trong danh sách tài khoản của trang quản trị. */
export interface AdminUserSummary {
  id: string
  userName: string
  email: string
  displayName: string
  accountStatus: 'Active' | 'Locked' | 'Deleted'
  /** Lý do khóa — chỉ admin thấy (null khi tài khoản đang hoạt động). */
  lockedReason: string | null
  lockedAt: string | null
  createdAt: string
}

/** Kết quả phân trang theo con trỏ. */
export interface PagedResult<T> {
  items: T[]
  nextCursor: string | null
  hasMore: boolean
}

// --- Yêu cầu gửi lên ---

export interface RegisterPayload {
  userName: string
  email: string
  password: string
  displayName: string
  confirmPassword?: string
}

export interface ResetPasswordPayload {
  email: string
  token: string
  newPassword: string
}

export interface ChangePasswordPayload {
  currentPassword: string
  newPassword: string
  revokeOtherSessions?: boolean
}

export interface LoginPayload {
  emailOrUserName: string
  password: string
  deviceName?: string
}

export interface UpdateProfilePayload {
  displayName?: string
  bio?: string
  location?: string
  dateOfBirth?: string
  avatarUrl?: string | null
  coverUrl?: string | null
}

export interface UpdateSettingsPayload {
  language?: 'vi' | 'en'
  profileVisibility?: ProfileVisibility
  defaultPostVisibility?: Visibility
  whoCanMessage?: AudienceScope
  whoCanCall?: AudienceScope
  showOnlineStatus?: boolean
  showReadReceipts?: boolean
}

// --- Giai đoạn 2: mạng xã hội (docs/05_api_contract.md mục 7) ---

/** Quan hệ giữa người xem và một người dùng khác. */
export interface Relationship {
  friendship: 'None' | 'OutgoingPending' | 'IncomingPending' | 'Friends'
  following: boolean
  followedBy: boolean
  isBlockedByMe?: boolean
  isBlockingMe?: boolean
}

/** Tài khoản nằm trong danh sách đã chặn của người dùng. */
export interface BlockedUser {
  id: string
  userName: string
  displayName: string
  avatarUrl: string | null
  blockedAt: string
}

/** Thông tin rút gọn của một người dùng. */
export interface UserSummary {
  id: string
  userName: string
  displayName: string
  avatarUrl: string | null
  bio: string | null
  relationship: Relationship
}

/** Hồ sơ công khai của một người dùng. */
export interface PublicProfile {
  id: string
  userName: string
  displayName: string
  bio: string | null
  avatarUrl: string | null
  coverUrl: string | null
  location: string | null
  followerCount: number
  followingCount: number
  friendCount: number
  createdAt: string
  relationship: Relationship
  isPrivateRestricted?: boolean
}

/** Một dòng quan hệ bạn bè. */
export interface Friendship {
  id: string
  user: UserSummary
  status: 'Pending' | 'Accepted'
  createdAt: string
  respondedAt: string | null
}

/** Phạm vi hiển thị của bài viết. */
export type Visibility = 'Public' | 'Friends' | 'OnlyMe'

/** Loại tài nguyên media (khớp MediaResourceType ở backend). */
export type MediaResourceType = 'Image' | 'Video' | 'File'

/** Ảnh hoặc video đính kèm của bài viết. */
export interface MediaItem {
  id: string
  url: string
  thumbnailUrl: string | null
  width: number | null
  height: number | null
  resourceType?: MediaResourceType
  mimeType?: string | null
  originalFilename?: string | null
  sizeBytes?: number
  durationSeconds?: number | null
}

/** Loại cảm xúc thả trên bài viết. */
export type PostReactionType = 'Like' | 'Love' | 'Haha' | 'Wow' | 'Sad' | 'Angry'

/** Tổng số lượt theo từng loại cảm xúc. */
export interface PostReactionCount {
  type: PostReactionType
  count: number
}

/** Một dòng người dùng trong danh sách cảm xúc bài viết. */
export interface PostReactionItem {
  user: UserSummary
  reactionType: PostReactionType
  createdAt: string
}

/** Phản hồi phân trang người thả cảm xúc bài viết. */
export interface PostReactionsResponse {
  totalCount: number
  counts: PostReactionCount[]
  items: PostReactionItem[]
  nextCursor: string | null
  hasMore: boolean
}

/** Bài viết. */
export interface Post {
  id: string
  author: UserSummary
  content: string | null
  visibility: Visibility
  media: MediaItem[]
  sharedPost: Post | null
  likeCount: number
  commentCount: number
  shareCount: number
  likedByMe: boolean
  myReaction?: PostReactionType | null
  reactionSummary?: PostReactionCount[]
  isMine: boolean
  createdAt: string
  updatedAt: string | null
}

/** Bình luận. */
export interface Comment {
  id: string
  postId: string
  parentCommentId: string | null
  author: UserSummary
  content: string
  replyCount: number
  createdAt: string
  updatedAt: string | null
}

export interface CreatePostPayload {
  content?: string | null
  visibility?: Visibility
  mediaIds?: string[]
  sharedPostId?: string | null
}

export interface UpdatePostPayload {
  content?: string | null
  visibility?: Visibility
}

/** Thông tin upload do backend cấp. */
export interface MediaSignature {
  provider: 'Cloudinary' | 'Local'
  uploadUrl: string
  signature: string
  apiKey: string
  cloudName: string
  timestamp: number
  uploadPreset: string
  folder: string
}

/** Kết quả tải tệp lên backend (khi dev dùng đĩa cục bộ) hoặc Cloudinary. */
export interface LocalUploadResult {
  provider: string
  providerPublicId: string
  url: string
  mimeType: string
  sizeBytes: number
  thumbnailUrl?: string | null
  originalFilename?: string | null
  resourceType?: MediaResourceType
  width?: number | null
  height?: number | null
  durationSeconds?: number | null
}

/** Tài sản media đã đăng ký. */
export interface MediaAsset {
  id: string
  url: string
  thumbnailUrl: string | null
  width: number | null
  height: number | null
  resourceType?: MediaResourceType
  mimeType?: string | null
  originalFilename?: string | null
  sizeBytes?: number
  durationSeconds?: number | null
  isEncrypted?: boolean
}

export interface RegisterMediaPayload {
  providerPublicId: string
  url: string
  thumbnailUrl?: string | null
  mimeType: string
  sizeBytes: number
  width?: number | null
  height?: number | null
  context: 'Post' | 'Message' | 'Avatar' | 'Cover' | 'Album' | 'Locket'
  originalFilename?: string | null
  durationSeconds?: number | null
  isEncrypted?: boolean
  resourceType?: MediaResourceType
}

/** Một tệp trong kho tệp đã gửi cá nhân (`GET /api/media/me`). */
export interface MyMediaItem {
  id: string
  url: string
  thumbnailUrl: string | null
  resourceType: MediaResourceType
  mimeType: string
  originalFilename: string | null
  sizeBytes: number
  width: number | null
  height: number | null
  durationSeconds: number | null
  context: string
  createdAt: string
  isEncrypted?: boolean
}

/** Thống kê dung lượng sử dụng (`GET /api/media/me/usage`). */
export interface MediaUsage {
  totalBytes: number
  maxBytes: number
  imageBytes: number
  videoBytes: number
  fileBytes: number
  totalCount: number
}

/** Tóm tắt một album ảnh/video. */
export interface AlbumSummary {
  id: string
  ownerId: string
  title: string
  description: string | null
  visibility: Visibility
  coverMediaId: string | null
  coverUrl: string | null
  itemCount: number
  isMine: boolean
  createdAt: string
  updatedAt: string
}

/** Một ảnh/video nằm trong album. */
export interface AlbumItem {
  mediaId: string
  url: string
  thumbnailUrl: string | null
  resourceType: MediaResourceType
  mimeType: string
  originalFilename: string | null
  sizeBytes: number
  width: number | null
  height: number | null
  durationSeconds: number | null
  sortOrder: number
  addedAt: string
}

/** Chi tiết một album kèm danh sách ảnh/video. */
export interface AlbumDetail {
  id: string
  ownerId: string
  title: string
  description: string | null
  visibility: Visibility
  coverMediaId: string | null
  coverUrl: string | null
  isMine: boolean
  createdAt: string
  updatedAt: string
  items: AlbumItem[]
}

/** Số liệu tổng quan trên Dashboard quản trị (Đợt 2). */
export interface AdminOverviewStats {
  totalUsers: number
  activeUsers: number
  lockedUsers: number
  totalPosts: number
  hiddenPosts: number
  totalComments: number
  hiddenComments: number
  pendingReports: number
  totalMessages: number
  totalCalls: number
  activeKeywords: number
}

export interface DailyStat {
  statDate: string
  newUsers: number
  activeUsers: number
  newPosts: number
  newComments: number
  newMessages: number
  callsCount: number
  reportsCount: number
}

export interface AdminDashboard {
  overview: AdminOverviewStats
  dailyStats: DailyStat[]
}

export interface AdminAuthor {
  id: string
  userName: string
  displayName: string
  accountStatus: string
}

export interface AdminPostItem {
  id: string
  author: AdminAuthor
  content: string | null
  visibility: Visibility
  status: 'Active' | 'Hidden'
  mediaCount: number
  likeCount: number
  commentCount: number
  reportCount: number
  createdAt: string
  updatedAt: string | null
}

export interface AdminCommentItem {
  id: string
  postId: string
  parentCommentId: string | null
  author: AdminAuthor
  content: string
  status: 'Active' | 'Hidden'
  replyCount: number
  reportCount: number
  createdAt: string
}

export type ReportTargetType = 'Post' | 'Comment' | 'Message' | 'User'
export type ReportReason = 'Spam' | 'Harassment' | 'Inappropriate' | 'Misinformation' | 'Other'
export type ReportStatus = 'Pending' | 'Resolved' | 'Dismissed'
export type ReportResolutionDecision = 'Resolve' | 'Dismiss'
export type ReportContentAction = 'None' | 'HideContent' | 'DeleteContent' | 'LockUser'
export type KeywordAction = 'Flag' | 'Block'

export interface AdminReportItem {
  id: string
  reporter: AdminAuthor
  targetType: ReportTargetType
  targetId: string
  targetOwner: AdminAuthor | null
  targetPreview: string | null
  targetStatus: string | null
  reason: ReportReason
  description: string | null
  status: ReportStatus
  handler: AdminAuthor | null
  handledAt: string | null
  resolutionNote: string | null
  createdAt: string
}

export interface AdminAuditLog {
  id: string
  admin: AdminAuthor
  action: string
  targetType: string | null
  targetId: string | null
  details: string | null
  ipAddress: string | null
  createdAt: string
}

export interface BannedKeyword {
  id: string
  keyword: string
  action: KeywordAction
  creator: AdminAuthor | null
  createdAt: string
}

/** Hạn mức lượt dùng AI trong ngày và trạng thái provider (Đợt 3). */
export interface AiQuota {
  isAvailable: boolean
  provider: string
  model: string
  usedToday: number
  dailyLimit: number
  remainingToday: number
}

export interface AiConversationSummary {
  id: string
  title: string
  createdAt: string
  updatedAt: string
}

export interface AiMessage {
  id: string
  role: 'User' | 'Assistant'
  content: string
  createdAt: string
}

export interface SendAiChatResponse {
  conversation: AiConversationSummary
  userMessage: AiMessage
  assistantMessage: AiMessage
  quota: AiQuota
}

export type AiWritingTone = 'Friendly' | 'Professional' | 'Funny' | 'Concise'

export interface WritingAssistResponse {
  suggestedContent: string
  quota: AiQuota
}

export interface SummarizeConversationResponse {
  conversationId: string
  summarizedMessageCount: number
  summary: string
  quota: AiQuota
}


