// Entity ánh xạ bảng `conversation_members` (docs/03_database_design.md mục 3.3).
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>
/// Thành viên hội thoại. Rời nhóm thì **giữ dòng** và đặt <see cref="LeftAt"/> để còn lịch sử
/// — nhưng rời nhóm là [NC], GĐ 3 chỉ có chat 1–1 nên không dùng.
/// </summary>
public class ConversationMember
{
    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public MemberRole Role { get; set; } = MemberRole.Member;

    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>null = còn trong hội thoại. GĐ 3 luôn null.</summary>
    public DateTimeOffset? LeftAt { get; set; }

    /// <summary>
    /// Mốc **đã đọc**: tin cuối cùng mà người này đã xem trong hội thoại
    /// (docs/03_database_design.md mục 3.3). Chỉ **tiến**, không lùi.
    /// </summary>
    public Guid? LastReadMessageId { get; set; }
    public Message? LastReadMessage { get; set; }

    /// <summary>Thời điểm ghi mốc đọc; cùng bộ với <see cref="LastReadMessageId"/>.</summary>
    public DateTimeOffset? LastReadAt { get; set; }

    /// <summary>
    /// Tắt thông báo tới mốc này (NC Ưu tiên 2, M7): null = bật; tương lai = đang tắt;
    /// <c>MuteRules.ForeverUntil</c> = tắt vĩnh viễn. Chỉ chặn push, không đổi số chưa đọc.
    /// </summary>
    public DateTimeOffset? MutedUntil { get; set; }

    /// <summary>Thời điểm người dùng ghim hội thoại; <c>null</c> nếu chưa ghim.</summary>
    public DateTimeOffset? PinnedAt { get; set; }

    /// <summary>Thẻ phân loại hội thoại riêng của người dùng (<c>CloseFriends</c>, <c>Work</c>, ...).</summary>
    public string? Category { get; set; }

    /// <summary>Cờ đánh dấu chưa đọc thủ công cho riêng người dùng.</summary>
    public bool IsMarkedUnread { get; set; }

    /// <summary>Cờ ẩn hội thoại khỏi danh sách chính (mở bằng mã PIN 4 số).</summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// Mốc xóa lịch sử phía người dùng: các tin tạo trước hoặc bằng mốc này bị ẩn khỏi phía họ.
    /// </summary>
    public DateTimeOffset? ClearedAt { get; set; }
}
