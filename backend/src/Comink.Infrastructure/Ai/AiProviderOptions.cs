// Cấu hình nhà cung cấp AI (đọc từ mục `Ai` trong appsettings / biến môi trường).
using Comink.Domain.Ai;

namespace Comink.Infrastructure.Ai;

/// <summary>Tùy chọn kết nối nhà cung cấp AI (mặc định Google Gemini).</summary>
public class AiProviderOptions
{
    public const string SectionName = "Ai";

    public string Provider { get; set; } = "Gemini";

    /// <summary>API Key bí mật của Gemini (chỉ lưu ở backend).</summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "gemini-2.5-flash";

    /// <summary>URL gốc tùy chọn; bỏ trống sẽ dùng <c>https://generativelanguage.googleapis.com</c>.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Số lượt gọi AI thành công tối đa mỗi người dùng trong một ngày UTC.</summary>
    public int DailyQuotaPerUser { get; set; } = AiRules.DefaultDailyQuota;

    /// <summary>
    /// Ngân sách token suy nghĩ ẩn cho dòng <c>gemini-2.5-flash*</c> (mặc định <c>0</c> để tắt thinking, giúp phản hồi nhanh và tránh timeout).
    /// </summary>
    public int? ThinkingBudget { get; set; } = 0;

    /// <summary><c>true</c> khi đã có khóa API thật (không rỗng và không phải placeholder mẫu).</summary>
    public bool IsConfigured
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ApiKey))
            {
                return false;
            }

            var trimmed = ApiKey.Trim();
            return !string.Equals(trimmed, "your_gemini_api_key", StringComparison.OrdinalIgnoreCase) &&
                   !trimmed.StartsWith("change_me", StringComparison.OrdinalIgnoreCase);
        }
    }
}
