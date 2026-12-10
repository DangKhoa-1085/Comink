// Entity ánh xạ bảng `ai_messages` (docs/03_database_design.md mục 3.8).
using Comink.Domain.Enums;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Tin nhắn trong một phiên chatbot AI (`User` hoặc `Assistant`).</summary>
public class AiMessage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AiConversationId { get; set; }
    public AiConversation Conversation { get; set; } = null!;

    public AiMessageRole Role { get; set; }
    public string Content { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
