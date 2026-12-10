// Enum ReportStatus — trạng thái xử lý báo cáo vi phạm (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Trạng thái xử lý của một báo cáo (<c>reports.status</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReportStatus
{
    Pending,
    Resolved,
    Dismissed
}
