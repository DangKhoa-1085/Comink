// Enum KeywordAction — hành động kiểm duyệt khi khớp từ khóa cấm (docs/03_database_design.md mục 4).
using System.Text.Json.Serialization;

namespace Comink.Domain.Enums;

/// <summary>Hành động áp dụng khi nội dung khớp từ khóa kiểm duyệt (<c>banned_keywords.action</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum KeywordAction
{
    Flag,
    Block
}
