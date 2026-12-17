// Mã lỗi dùng chung giữa backend, web và app.
// Backend trả mã lỗi (tiếng Anh); client tự dịch sang vi/en — xem docs/05_api_contract.md mục 5.
namespace Comink.Application.Common;

/// <summary>
/// Hằng số mã lỗi. Là hợp đồng chung, không đổi giá trị chuỗi khi đã phát hành.
/// </summary>
public static class ErrorCodes
{
    // --- Chung ---
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string InternalError = "INTERNAL_ERROR";

    // --- Xác thực & Bảo mật ---
    public const string AuthInvalidCredentials = "AUTH_INVALID_CREDENTIALS";
    public const string AuthAccountLocked = "AUTH_ACCOUNT_LOCKED";
    public const string AuthRefreshTokenInvalid = "AUTH_REFRESH_TOKEN_INVALID";
    public const string AuthRefreshTokenReused = "AUTH_REFRESH_TOKEN_REUSED";
    public const string AuthEmailAlreadyExists = "AUTH_EMAIL_ALREADY_EXISTS";
    public const string AuthUserNameAlreadyExists = "AUTH_USERNAME_ALREADY_EXISTS";
    public const string AuthEmailNotConfirmed = "AUTH_EMAIL_NOT_CONFIRMED";
    public const string AuthInvalidToken = "AUTH_INVALID_TOKEN";
    public const string AuthEmailAlreadyConfirmed = "AUTH_EMAIL_ALREADY_CONFIRMED";
    public const string AuthResendCooldown = "AUTH_RESEND_COOLDOWN";
    public const string AuthInvalidCurrentPassword = "AUTH_INVALID_CURRENT_PASSWORD";
    public const string AuthSessionNotFound = "AUTH_SESSION_NOT_FOUND";

    // --- Quyền riêng tư & Chống lạm dụng ---
    public const string PrivacyMessageRestricted = "PRIVACY_MESSAGE_RESTRICTED";
    public const string PrivacyCallRestricted = "PRIVACY_CALL_RESTRICTED";
    public const string RateLimitExceeded = "RATE_LIMIT_EXCEEDED";
    public const string SpamDetected = "SPAM_DETECTED";

    // --- Mạng xã hội: bạn bè và theo dõi (Giai đoạn 2) ---
    public const string SocialCannotFriendSelf = "SOCIAL_CANNOT_FRIEND_SELF";
    public const string SocialCannotFollowSelf = "SOCIAL_CANNOT_FOLLOW_SELF";
    public const string SocialAlreadyFriends = "SOCIAL_ALREADY_FRIENDS";
    public const string SocialFriendRequestNotFound = "SOCIAL_FRIEND_REQUEST_NOT_FOUND";
    public const string SocialNotRequestAddressee = "SOCIAL_NOT_REQUEST_ADDRESSEE";
    public const string SocialCannotBlockSelf = "SOCIAL_CANNOT_BLOCK_SELF";
    public const string SocialUserBlocked = "SOCIAL_USER_BLOCKED";

    // --- Mạng xã hội: bài viết và bình luận (Giai đoạn 2) ---
    public const string PostNotFound = "POST_NOT_FOUND";
    public const string PostContentRequired = "POST_CONTENT_REQUIRED";
    public const string PostTooManyMedia = "POST_TOO_MANY_MEDIA";
    public const string PostMediaNotOwned = "POST_MEDIA_NOT_OWNED";
    public const string CommentNotFound = "COMMENT_NOT_FOUND";
    public const string CommentReplyDepthExceeded = "COMMENT_REPLY_DEPTH_EXCEEDED";

    // --- Media (Giai đoạn 2 & [NC]) ---
    public const string MediaUnsupportedType = "MEDIA_UNSUPPORTED_TYPE";
    public const string MediaTooLarge = "MEDIA_TOO_LARGE";
    public const string MediaQuotaExceeded = "MEDIA_QUOTA_EXCEEDED";
    public const string MediaNotFound = "MEDIA_NOT_FOUND";

    /// <summary>Tệp không thuộc người gửi hoặc sai ngữ cảnh sử dụng (dùng cho tin nhắn).</summary>
    public const string MediaNotOwned = "MEDIA_NOT_OWNED";

    // --- Album ảnh / video ([NC]) ---
    public const string AlbumNotFound = "ALBUM_NOT_FOUND";
    public const string AlbumItemInvalidType = "ALBUM_ITEM_INVALID_TYPE";

    // --- Nhắn tin (Giai đoạn 3) — docs/05_api_contract.md mục 8.8 ---
    public const string ConversationNotFound = "CONVERSATION_NOT_FOUND";
    public const string MessagingCannotMessageSelf = "MESSAGING_CANNOT_MESSAGE_SELF";
    public const string MessagingNotFriends = "MESSAGING_NOT_FRIENDS";
    public const string MessageContentRequired = "MESSAGE_CONTENT_REQUIRED";
    public const string MessageTooManyAttachments = "MESSAGE_TOO_MANY_ATTACHMENTS";
    public const string MessageClientIdRequired = "MESSAGE_CLIENT_ID_REQUIRED";
    public const string MessageInvalidCursor = "MESSAGE_INVALID_CURSOR";
    public const string MessagingGroupTooFew = "MESSAGING_GROUP_TOO_FEW";
    public const string MessagingGroupTooMany = "MESSAGING_GROUP_TOO_MANY";
    public const string MessagingUserBlocked = "MESSAGING_USER_BLOCKED";

    // --- Nhắn tin: NC đã gửi/đã đọc (Giai đoạn 7) ---
    public const string MessageNotFound = "MESSAGE_NOT_FOUND";

    // --- Nhắn tin: NC Ưu tiên 2 (Giai đoạn 7) — docs/05_api_contract.md mục 8.16 ---
    /// <summary>Không phải người gửi nên không sửa/thu hồi được.</summary>
    public const string MessageNotOwned = "MESSAGE_NOT_OWNED";

    /// <summary>Đã quá 24 giờ kể từ khi gửi nên không sửa được.</summary>
    public const string MessageEditWindowExpired = "MESSAGE_EDIT_WINDOW_EXPIRED";

    /// <summary>Đã quá 24 giờ kể từ khi gửi nên không thu hồi được.</summary>
    public const string MessageRecallWindowExpired = "MESSAGE_RECALL_WINDOW_EXPIRED";

    /// <summary>Tin đã bị thu hồi — không sửa/react/ghim/chuyển tiếp được.</summary>
    public const string MessageAlreadyDeleted = "MESSAGE_ALREADY_DELETED";

    /// <summary>Tin hệ thống/cuộc gọi không sửa/thu hồi được.</summary>
    public const string MessageNotEditable = "MESSAGE_NOT_EDITABLE";

    /// <summary>Hội thoại đã ghim đủ số tin tối đa.</summary>
    public const string MessagePinLimitReached = "MESSAGE_PIN_LIMIT_REACHED";

    /// <summary>Khoá cảm xúc không thuộc danh mục cho phép.</summary>
    public const string MessageReactionInvalid = "MESSAGE_REACTION_INVALID";

    // --- Tùy chọn hộp thoại chat (Ghim / Ẩn PIN) ---
    /// <summary>Đã ghim đủ số hội thoại tối đa.</summary>
    public const string ConversationPinLimitReached = "CONVERSATION_PIN_LIMIT_REACHED";

    /// <summary>Chưa nhập hoặc chưa thiết lập mã PIN 4 số cho hộp thoại ẩn.</summary>
    public const string HiddenChatPinRequired = "HIDDEN_CHAT_PIN_REQUIRED";

    /// <summary>Mã PIN mở hộp thoại ẩn không đúng.</summary>
    public const string HiddenChatPinInvalid = "HIDDEN_CHAT_PIN_INVALID";

    // --- Mã hóa đầu cuối E2EE ---
    public const string E2eeKeyNotFound = "E2EE_KEY_NOT_FOUND";
    public const string E2eeKeyVersionConflict = "E2EE_KEY_VERSION_CONFLICT";
    public const string E2eeInvalidEnvelope = "E2EE_INVALID_ENVELOPE";

    // --- Cuộc gọi (Giai đoạn 4) — docs/05_api_contract.md mục 9.7 ---
    public const string CallNotFound = "CALL_NOT_FOUND";
    public const string CallAlreadyActive = "CALL_ALREADY_ACTIVE";
    public const string CallAlreadyEnded = "CALL_ALREADY_ENDED";
    public const string CallNotRinging = "CALL_NOT_RINGING";
    public const string CallNotInProgress = "CALL_NOT_IN_PROGRESS";
    public const string CallRecordingAlreadyActive = "CALL_RECORDING_ALREADY_ACTIVE";
    public const string CallRecordingNotFound = "CALL_RECORDING_NOT_FOUND";
    public const string CallRecordingUnavailable = "CALL_RECORDING_UNAVAILABLE";
    public const string CallProviderUnavailable = "CALL_PROVIDER_UNAVAILABLE";

    // --- Comink Locket ---
    public const string LocketNotFound = "LOCKET_NOT_FOUND";
    public const string LocketNotOwned = "LOCKET_NOT_OWNED";
    public const string LocketExpired = "LOCKET_EXPIRED";
    public const string LocketReactionInvalid = "LOCKET_REACTION_INVALID";
    public const string LocketNotFriends = "LOCKET_NOT_FRIENDS";
    public const string LocketCannotReplySelf = "LOCKET_CANNOT_REPLY_SELF";

    // --- Quản trị (Giai đoạn 5 & GĐ 7 Đợt 2) — docs/05_api_contract.md mục 4 ---
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AdminCannotLockSelf = "ADMIN_CANNOT_LOCK_SELF";
    public const string ReportNotFound = "REPORT_NOT_FOUND";
    public const string ReportAlreadyExists = "REPORT_ALREADY_EXISTS";
    public const string ReportAlreadyHandled = "REPORT_ALREADY_HANDLED";
    public const string ReportCannotReportSelf = "REPORT_CANNOT_REPORT_SELF";
    public const string ReportTargetNotFound = "REPORT_TARGET_NOT_FOUND";
    public const string ModerationKeywordExists = "MODERATION_KEYWORD_EXISTS";
    public const string ModerationKeywordNotFound = "MODERATION_KEYWORD_NOT_FOUND";
    public const string ContentBlockedByModeration = "CONTENT_BLOCKED_BY_MODERATION";

    // --- Trợ lý AI (Giai đoạn 7 — Đợt 3) ---
    public const string AiProviderUnavailable = "AI_PROVIDER_UNAVAILABLE";
    public const string AiDailyQuotaExceeded = "AI_DAILY_QUOTA_EXCEEDED";
    public const string AiConversationNotFound = "AI_CONVERSATION_NOT_FOUND";
    public const string AiNoMessagesToSummarize = "AI_NO_MESSAGES_TO_SUMMARIZE";
    public const string AiAttachmentUnsupported = "AI_ATTACHMENT_UNSUPPORTED";
    public const string AiAttachmentTooLarge = "AI_ATTACHMENT_TOO_LARGE";
}
