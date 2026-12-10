// Enum AiUsageStatus — trạng thái ghi nhận mỗi lượt gọi AI (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Trạng thái lượt gọi AI trong <c>ai_usage_logs</c>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiUsageStatus
{
    Success,
    Failed,
    RateLimited
}
