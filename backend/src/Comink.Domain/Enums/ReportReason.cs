// Enum ReportReason — lý do báo cáo vi phạm (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Lý do người dùng báo cáo vi phạm (<c>reports.reason</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReportReason
{
    Spam,
    Harassment,
    Inappropriate,
    Misinformation,
    Other
}
