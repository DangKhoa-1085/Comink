// Cấu hình dịch vụ gửi email (Mailpit SMTP khi dev, Resend HTTPS API hoặc SMTP khi production).
namespace Comink.Infrastructure.Email;

/// <summary>Tùy chọn gửi email, đọc từ mục <c>Email</c>.</summary>
public class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Tùy chọn chọn kênh: <c>AppsScript</c>, <c>Resend</c> hoặc <c>Smtp</c>; bỏ trống sẽ tự chọn theo cấu hình.</summary>
    public string? Provider { get; set; }

    /// <summary>URL Web App của Google Apps Script (<c>https://script.google.com/macros/s/.../exec</c>).</summary>
    public string? AppsScriptUrl { get; set; }

    /// <summary>Mã bí mật chia sẻ giữa backend và Google Apps Script để chống spam công khai.</summary>
    public string? AppsScriptSecret { get; set; }

    /// <summary>API key của Resend để gửi qua HTTPS cổng 443 (khuyên dùng trên Railway).</summary>
    public string? ResendApiKey { get; set; }

    /// <summary>Base URL của Resend API.</summary>
    public string ResendApiBaseUrl { get; set; } = "https://api.resend.com";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 1025;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "noreply@comink.local";
    public string FromName { get; set; } = "Comink";
    public bool EnableSsl { get; set; }

    /// <summary>
    /// Lấy API key Resend hiệu lực: ưu tiên <see cref="ResendApiKey"/>; nếu đang cấu hình kiểu cũ
    /// (<c>smtp.resend.com</c> với mật khẩu <c>re_...</c>) cũng tự nhận để tránh bị Railway chặn cổng SMTP.
    /// </summary>
    public string? EffectiveResendApiKey
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ResendApiKey))
            {
                return ResendApiKey.Trim();
            }

            var isResendConfig =
                string.Equals(Provider?.Trim(), "Resend", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Host.Trim(), "smtp.resend.com", StringComparison.OrdinalIgnoreCase);

            if (isResendConfig &&
                !string.IsNullOrWhiteSpace(Password) &&
                Password.Trim().StartsWith("re_", StringComparison.Ordinal))
            {
                return Password.Trim();
            }

            return null;
        }
    }

    /// <summary><c>true</c> nếu nên gửi qua Google Apps Script Web App cổng 443 (ưu tiên cao nhất khi không ép kênh khác).</summary>
    public bool UseAppsScript =>
        !string.Equals(Provider?.Trim(), "Smtp", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(Provider?.Trim(), "Resend", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(AppsScriptUrl);

    /// <summary><c>true</c> nếu nên gửi qua Resend HTTPS API cổng 443 thay vì SMTP.</summary>
    public bool UseResendHttp =>
        !string.Equals(Provider?.Trim(), "Smtp", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(Provider?.Trim(), "AppsScript", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(EffectiveResendApiKey);
}
