// Hợp đồng nghiệp vụ nhắn tin (docs/05_api_contract.md mục 8).
using Comink.Application.Common;
using Comink.Application.Messaging.Dtos;

namespace Comink.Application.Messaging.Abstractions;

/// <summary>Nghiệp vụ hội thoại.</summary>
public interface IConversationService
{
    /// <summary>
    /// Mở hội thoại 1–1 với một người; đã có thì trả hội thoại cũ (idempotent).
    /// Chỉ bạn bè mới mở được (quyết định D1 ở docs/tasks/phase3_messaging.md).
    /// <c>WasCreated = false</c> nghĩa là hội thoại đã tồn tại (API trả 200 thay vì 201).
    /// </summary>
    Task<OperationResult<ConversationOpenResult>> OpenDirectAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Danh sách hội thoại của tôi, sắp theo ghim + tin mới nhất.</summary>
    Task<OperationResult<PagedList<ConversationSummaryDto>>> GetMyConversationsAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Danh sách hội thoại của tôi có lọc theo thẻ phân loại.</summary>
    Task<OperationResult<PagedList<ConversationSummaryDto>>> GetMyConversationsAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        string? category,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tạo nhóm chat (NC GĐ 3 — docs/tasks/phase3_messaging.md mục 7).
    /// Tổng thành viên 3–10, tất cả người được mời phải là bạn bè; người tạo là <c>Owner</c>.
    /// </summary>
    Task<OperationResult<ConversationDto>> CreateGroupAsync(
        Guid currentUserId,
        CreateGroupConversationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Cập nhật tên hoặc ảnh đại diện của nhóm chat.</summary>
    Task<OperationResult<ConversationDto>> UpdateGroupAsync(
        Guid currentUserId,
        Guid conversationId,
        UpdateGroupConversationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Thêm bạn bè vào nhóm chat đã tạo (tối đa 10 thành viên).</summary>
    Task<OperationResult<ConversationDto>> AddGroupMembersAsync(
        Guid currentUserId,
        Guid conversationId,
        AddGroupMembersRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Nhóm trưởng (<c>Owner</c>) xoá một thành viên khỏi nhóm.</summary>
    Task<OperationResult<ConversationDto>> RemoveGroupMemberAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid targetUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Thành viên tự rời nhóm; nếu nhóm trưởng rời thì tự chuyển quyền cho người tiếp theo.</summary>
    Task<OperationResult<bool>> LeaveGroupAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    /// <summary>Chi tiết một hội thoại; không phải thành viên thì trả CONVERSATION_NOT_FOUND.</summary>
    Task<OperationResult<ConversationDto>> GetByIdAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    /// <summary>Mã các hội thoại mà người dùng còn là thành viên — dùng khi kết nối SignalR.</summary>
    Task<IReadOnlyList<Guid>> GetActiveConversationIdsAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Người dùng có đang là thành viên còn hiệu lực của hội thoại không.
    /// Dùng cho tín hiệu "đang nhập": hub phải kiểm tra quyền chứ không tin id client gửi.
    /// </summary>
    Task<bool> IsMemberAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Những người **cùng ít nhất một hội thoại còn hiệu lực** với người này.
    /// Là phạm vi được phép thấy trạng thái online (quyết định D2, phase7 mục 2) — không phát toàn cục.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetCoMemberUserIdsAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Đánh dấu đã đọc tới <paramref name="messageId"/> (NC Giai đoạn 7). Mốc chỉ tiến, không lùi;
    /// khi tiến thật thì phát <c>MessagesRead</c> tới mọi thành viên còn hiệu lực.
    /// Không phải thành viên → <c>CONVERSATION_NOT_FOUND</c>; tin không thuộc hội thoại →
    /// <c>MESSAGE_NOT_FOUND</c>.
    /// </summary>
    Task<OperationResult<ReadReceiptDto>> MarkReadAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tắt/bật thông báo của chính mình trong hội thoại (NC Ưu tiên 2). Chỉ ảnh hưởng push;
    /// số tin chưa đọc và sự kiện real-time không đổi. Không phải thành viên → 404.
    /// </summary>
    Task<OperationResult<MuteStateDto>> MuteAsync(
        Guid currentUserId,
        Guid conversationId,
        MuteConversationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Ghim hoặc bỏ ghim hội thoại cho riêng mình (tối đa 5 hội thoại).</summary>
    Task<OperationResult<ConversationPreferenceDto>> SetPinAsync(
        Guid currentUserId,
        Guid conversationId,
        bool isPinned,
        CancellationToken cancellationToken = default);

    /// <summary>Gán hoặc bỏ thẻ phân loại cho riêng mình.</summary>
    Task<OperationResult<ConversationPreferenceDto>> SetCategoryAsync(
        Guid currentUserId,
        Guid conversationId,
        string? category,
        CancellationToken cancellationToken = default);

    /// <summary>Đánh dấu chưa đọc hoặc đã đọc thủ công cho riêng mình.</summary>
    Task<OperationResult<ConversationPreferenceDto>> SetUnreadAsync(
        Guid currentUserId,
        Guid conversationId,
        bool isUnread,
        CancellationToken cancellationToken = default);

    /// <summary>Ẩn hoặc bỏ ẩn hội thoại (yêu cầu mã PIN 4 số nếu là lần đầu ẩn).</summary>
    Task<OperationResult<ConversationPreferenceDto>> SetHiddenAsync(
        Guid currentUserId,
        Guid conversationId,
        bool isHidden,
        string? pin,
        CancellationToken cancellationToken = default);

    /// <summary>Trạng thái mã PIN và số lượng hội thoại đang ẩn của người dùng.</summary>
    Task<OperationResult<HiddenPinStatusDto>> GetHiddenStatusAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Xác thực mã PIN 4 chữ số và trả về danh sách hội thoại đang ẩn.</summary>
    Task<OperationResult<IReadOnlyList<ConversationSummaryDto>>> GetHiddenConversationsAsync(
        Guid currentUserId,
        string pin,
        CancellationToken cancellationToken = default);

    /// <summary>Đổi mã PIN 4 chữ số cho mục hội thoại ẩn.</summary>
    Task<OperationResult<bool>> ChangeHiddenPinAsync(
        Guid currentUserId,
        string currentPin,
        string newPin,
        CancellationToken cancellationToken = default);

    /// <summary>Xóa lịch sử hội thoại phía người dùng hiện tại (lưu mốc ClearedAt).</summary>
    Task<OperationResult<bool>> DeleteForMeAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default);
}

/// <summary>Nghiệp vụ tin nhắn.</summary>
public interface IMessageService
{
    /// <summary>
    /// Gửi tin nhắn. Trùng <c>ClientMessageId</c> thì trả tin đã lưu (không tạo bản ghi mới)
    /// và <c>WasCreated = false</c>. <c>ReplyToMessageId</c> (NC Giai đoạn 7) phải là tin thuộc
    /// cùng hội thoại và chưa bị thu hồi.
    /// </summary>
    Task<OperationResult<MessageSendResult>> SendAsync(
        Guid currentUserId,
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sửa nội dung tin (NC Giai đoạn 7): chỉ người gửi, trong 24 giờ, tin chưa bị thu hồi và
    /// không phải tin hệ thống/cuộc gọi. Khi sửa thật thì phát <c>MessageUpdated</c>.
    /// </summary>
    Task<OperationResult<MessageDto>> EditAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        EditMessageRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Thu hồi mềm tin (NC Giai đoạn 7): chỉ người gửi, trong 24 giờ. Xoá nội dung + tệp hiển thị,
    /// xoá cảm xúc và ghim liên quan, phát <c>MessageUpdated</c> (+ <c>PinnedMessagesChanged</c>
    /// nếu tin đang được ghim).
    /// </summary>
    Task<OperationResult<MessageDto>> RecallAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Thêm một cảm xúc lên tin (idempotent theo bộ ba tin/người/loại). Phát <c>MessageUpdated</c>.
    /// </summary>
    Task<OperationResult<MessageDto>> AddReactionAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        string reaction,
        CancellationToken cancellationToken = default);

    /// <summary>Bỏ một cảm xúc của chính mình (idempotent). Phát <c>MessageUpdated</c> khi có thay đổi.</summary>
    Task<OperationResult<MessageDto>> RemoveReactionAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        string reaction,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Chuyển tiếp một tin sang hội thoại đích (NC Ưu tiên 2): server sao chép nội dung + tệp,
    /// giữ <c>forwarded_from_message_id</c>. Người gọi phải là thành viên **cả** hội thoại nguồn
    /// và đích; tin nguồn phải còn hiệu lực. Trùng <c>ClientMessageId</c> thì trả tin đã tạo.
    /// </summary>
    Task<OperationResult<MessageSendResult>> ForwardAsync(
        Guid currentUserId,
        Guid targetConversationId,
        ForwardMessageRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tìm tin nhắn (NC Ưu tiên 2): <paramref name="conversationId"/> có giá trị thì chỉ tìm trong
    /// hội thoại đó; <c>null</c> thì tìm trong **mọi** hội thoại người dùng còn là thành viên.
    /// Khớp không dấu, một phần từ; bỏ qua tin đã thu hồi; sắp mới nhất trước.
    /// </summary>
    Task<OperationResult<PagedList<MessageSearchResultDto>>> SearchAsync(
        Guid currentUserId,
        Guid? conversationId,
        string query,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cửa sổ tin quanh một tin đích (dùng khi nhảy từ kết quả tìm kiếm), gồm tin đích và
    /// các tin lân cận theo thứ tự thời gian tăng dần.
    /// </summary>
    Task<OperationResult<MessageContextDto>> GetContextAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lịch sử tin nhắn theo con trỏ: <paramref name="before"/> để tải cũ hơn (mới nhất trước),
    /// <paramref name="after"/> để đồng bộ tin bị lỡ (cũ nhất trước). Không truyền thì lấy tin mới nhất.
    /// </summary>
    Task<OperationResult<PagedList<MessageDto>>> GetHistoryAsync(
        Guid currentUserId,
        Guid conversationId,
        string? before,
        string? after,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Danh sách ảnh, video hoặc tệp đã gửi trong hội thoại (mới nhất trước, phân trang theo con trỏ tin nhắn).
    /// Bỏ qua tin nhắn đã thu hồi và tệp đã xóa mềm; người ngoài hội thoại nhận <c>CONVERSATION_NOT_FOUND</c>.
    /// </summary>
    Task<OperationResult<PagedList<ConversationMediaItemDto>>> GetMediaAsync(
        Guid currentUserId,
        Guid conversationId,
        string? cursor,
        int limit,
        string? resourceType = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Kết quả gửi tin: có phải bản ghi mới hay trả lại tin đã tồn tại.</summary>
public record MessageSendResult(MessageDto Message, bool WasCreated);

/// <summary>Kết quả mở hội thoại: có phải vừa tạo mới hay đã tồn tại.</summary>
public record ConversationOpenResult(ConversationDto Conversation, bool WasCreated);

/// <summary>
/// Phát sự kiện thời gian thực. Định nghĩa ở Application để Infrastructure không phụ thuộc
/// SignalR/Api (AGENTS.md mục 8.1); cài đặt nằm ở tầng Api.
/// </summary>
public interface IChatNotifier
{
    /// <summary>
    /// Phát <c>MessageCreated</c> tới các thành viên của hội thoại.
    /// <para>
    /// Gửi tới <c>user:{id}</c> của **từng thành viên** (nhóm được tham gia ngay khi kết nối),
    /// không chỉ group <c>conversation:{id}</c>: hội thoại có thể được tạo **sau** khi client đã
    /// kết nối, khi đó client chưa nằm trong group hội thoại và sẽ không nhận được tin
    /// (lỗi thật đã gặp khi kiểm thử GĐ 3 — phải tải lại trang mới thấy tin).
    /// </para>
    /// </summary>
    Task MessageCreatedAsync(
        Guid conversationId,
        IReadOnlyList<Guid> memberUserIds,
        MessageDto message,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Phát <c>MessagesRead</c> tới các thành viên (qua <c>user:{id}</c> và group hội thoại)
    /// để người gửi thấy "Đã đọc" ngay.
    /// </summary>
    Task MessageReadAsync(
        Guid conversationId,
        IReadOnlyList<Guid> memberUserIds,
        ReadReceiptDto receipt,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Phát <c>PresenceChanged</c> cho **những người được phép thấy** trạng thái của người dùng
    /// (cùng hội thoại — quyết định D2). Gửi qua <c>user:{id}</c>.
    /// </summary>
    Task PresenceChangedAsync(
        IReadOnlyList<Guid> audienceUserIds,
        PresenceDto presence,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Phát <c>MessageUpdated</c> khi một tin vừa bị sửa/thu hồi/đổi cảm xúc (NC Giai đoạn 7).
    /// Cùng chiến lược với <c>MessageCreated</c>: group hội thoại + <c>user:{id}</c> từng thành viên.
    /// </summary>
    Task MessageUpdatedAsync(
        Guid conversationId,
        IReadOnlyList<Guid> memberUserIds,
        MessageDto message,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Phát <c>PinnedMessagesChanged</c> khi danh sách ghim của hội thoại thay đổi
    /// (ghim/bỏ ghim, hoặc thu hồi một tin đang ghim).
    /// </summary>
    Task PinnedMessagesChangedAsync(
        Guid conversationId,
        IReadOnlyList<Guid> memberUserIds,
        PinnedMessagesDto pinned,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Phát <c>ConversationKeyUpdated</c> tới từng thành viên active khi có khóa phòng E2EE mới hoặc cần xoay khóa.
    /// </summary>
    Task ConversationKeyUpdatedAsync(
        Guid conversationId,
        IReadOnlyList<Guid> memberUserIds,
        ConversationKeyUpdatedDto payload,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
