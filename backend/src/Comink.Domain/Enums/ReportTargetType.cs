// Enum ReportTargetType — loại đối tượng bị báo cáo vi phạm (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Loại đối tượng có thể bị người dùng báo cáo (<c>reports.target_type</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReportTargetType
{
    Post,
    Comment,
    Message,
    User
}
