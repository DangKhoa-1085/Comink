// Cấu hình bảo mật tài khoản cho luồng xác minh email và liên kết đặt lại mật khẩu.
namespace Comink.Application.Identity;

/// <summary>Tùy chọn bảo mật tài khoản, đọc từ mục <c>Auth</c>.</summary>
public class AuthSecurityOptions
{
    public const string SectionName = "Auth";

    /// <summary>
    /// Nếu <c>true</c>, tài khoản chưa xác minh email không đăng nhập được (trả 403 AUTH_EMAIL_NOT_CONFIRMED).
    /// Mặc định <c>false</c> (soft verification — nhắc xác minh trong ứng dụng).
    /// </summary>
    public bool RequireConfirmedEmail { get; set; }

    /// <summary>URL gốc của web client để tạo link xác minh email / đặt lại mật khẩu.</summary>
    public string FrontendBaseUrl { get; set; } = "http://localhost:5173";

    /// <summary>Thời gian chờ tối thiểu (giây) giữa các lần gửi lại email xác minh.</summary>
    public int ResendVerificationCooldownSeconds { get; set; } = 60;
}
