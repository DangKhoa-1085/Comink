// Enum AiMessageRole — vai trò tin nhắn trong hội thoại chatbot AI (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Vai trò người gửi trong bảng <c>ai_messages</c>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiMessageRole
{
    User,
    Assistant
}
