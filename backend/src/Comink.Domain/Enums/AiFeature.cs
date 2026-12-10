// Enum AiFeature — phân loại tính năng AI (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Tính năng AI được gọi (<c>ai_usage_logs.feature</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiFeature
{
    Chatbot,
    WritingAssist,
    Summarize
}
