// DTO của nhóm tính năng Xác thực — hợp đồng với web/app (docs/05_api_contract.md mục 2).
namespace Comink.Application.Identity.Dtos;

/// <summary>Yêu cầu đăng ký tài khoản.</summary>
public record RegisterRequest(
    string UserName,
    string Email,
    string Password,
    string DisplayName,
    string? ConfirmPassword = null);

/// <summary>Yêu cầu đăng nhập bằng email hoặc tên đăng nhập.</summary>
public record LoginRequest(
    string EmailOrUserName,
    string Password,
    string? DeviceName);

/// <summary>Yêu cầu làm mới hoặc thu hồi refresh token.</summary>
public record RefreshTokenRequest(string RefreshToken);

/// <summary>Yêu cầu xác minh email bằng token gửi qua hộp thư.</summary>
public record VerifyEmailRequest(Guid UserId, string Token);

/// <summary>Yêu cầu gửi email đặt lại mật khẩu.</summary>
public record ForgotPasswordRequest(string Email);

/// <summary>Yêu cầu đặt lại mật khẩu bằng token từ email.</summary>
public record ResetPasswordRequest(string Email, string Token, string NewPassword);

/// <summary>Yêu cầu đổi mật khẩu khi đang đăng nhập.</summary>
public record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    bool RevokeOtherSessions = true);

/// <summary>Thông tin người dùng trả kèm kết quả xác thực.</summary>
public record AuthUserDto(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool EmailConfirmed = false);

/// <summary>Kết quả của đăng ký / đăng nhập / làm mới token.</summary>
public record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    AuthUserDto User);

/// <summary>Thông tin một phiên đăng nhập đang hoạt động.</summary>
public record UserSessionDto(
    Guid SessionId,
    string? DeviceName,
    string? IpAddress,
    string? UserAgent,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    bool IsCurrent);

/// <summary>Kết quả thu hồi tất cả phiên đăng nhập khác.</summary>
public record RevokeOtherSessionsResponse(int RevokedCount);
