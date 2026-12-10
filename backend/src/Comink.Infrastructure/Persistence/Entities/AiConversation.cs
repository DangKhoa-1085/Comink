// Entity ánh xạ bảng `ai_conversations` (docs/03_database_design.md mục 3.8).
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Phiên hội thoại riêng giữa một người dùng và trợ lý chatbot AI.</summary>
public class AiConversation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string Title { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<AiMessage> Messages { get; set; } = new List<AiMessage>();
}
