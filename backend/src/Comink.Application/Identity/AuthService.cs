// Nghiệp vụ xác thực: đăng ký, đăng nhập, làm mới token, đăng xuất, xác minh email,
// đặt lại/đổi mật khẩu và quản lý phiên đăng nhập.
using System.Net;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Identity.Abstractions;
using Comink.Application.Identity.Dtos;
using Microsoft.Extensions.Logging;

namespace Comink.Application.Identity;

/// <summary>
/// Dịch vụ xác thực. Được đăng ký ở DI và gọi từ endpoint trong tầng Api.
/// </summary>
public class AuthService
{
    private readonly IIdentityService _identityService;
    private readonly ITokenService _tokenService;
    private readonly IEmailSender? _emailSender;
    private readonly AuthSecurityOptions _securityOptions;
    private readonly ISpamProtectionService? _spamProtection;
    private readonly ILogger<AuthService>? _logger;

    public AuthService(
        IIdentityService identityService,
        ITokenService tokenService,
        IEmailSender? emailSender = null,
        AuthSecurityOptions? securityOptions = null,
        ISpamProtectionService? spamProtection = null,
        ILogger<AuthService>? logger = null)
    {
        _identityService = identityService;
        _tokenService = tokenService;
        _emailSender = emailSender;
        _securityOptions = securityOptions ?? new AuthSecurityOptions();
        _spamProtection = spamProtection;
        _logger = logger;
    }

    /// <summary>Đăng ký tài khoản mới, gửi email xác minh (nếu bật SMTP) và trả về cặp token.</summary>
    public async Task<OperationResult<AuthResponse>> RegisterAsync(
        RegisterRequest request,
        RefreshTokenContext context,
        CancellationToken cancellationToken = default)
    {
        var created = await _identityService.CreateUserAsync(
            request.UserName,
            request.Email,
            request.Password,
            request.DisplayName,
            cancellationToken);

        if (!created.Succeeded)
        {
            return OperationResult<AuthResponse>.Failure(created.Error switch
            {
                IdentityFailure.DuplicateEmail => ErrorCodes.AuthEmailAlreadyExists,
                IdentityFailure.DuplicateUserName => ErrorCodes.AuthUserNameAlreadyExists,
                IdentityFailure.PasswordPolicyViolation => ErrorCodes.ValidationFailed,
                _ => ErrorCodes.InternalError
            });
        }

        // Gửi email xác minh ở chế độ tốt nhất (không làm hỏng đăng ký nếu SMTP local chưa chạy).
        var newUser = await _identityService.FindByEmailAsync(request.Email, cancellationToken);
        if (newUser is not null)
        {
            await TrySendVerificationEmailAsync(newUser, cancellationToken);
        }

        // Nếu cấu hình siết chặt RequireConfirmedEmail = true → trả lỗi nhắc xác minh thay vì đăng nhập tự động.
        if (_securityOptions.RequireConfirmedEmail)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthEmailNotConfirmed);
        }

        // Đăng ký xong đăng nhập luôn: dùng lại đúng luồng đăng nhập để tránh lệch hành vi.
        return await LoginAsync(
            new LoginRequest(request.Email, request.Password, context.DeviceName),
            context,
            cancellationToken);
    }

    /// <summary>Đăng nhập bằng email hoặc tên đăng nhập.</summary>
    public async Task<OperationResult<AuthResponse>> LoginAsync(
        LoginRequest request,
        RefreshTokenContext context,
        CancellationToken cancellationToken = default)
    {
        var userId = await _identityService.ValidateCredentialsAsync(
            request.EmailOrUserName,
            request.Password,
            cancellationToken);

        // Sai tài khoản và sai mật khẩu trả cùng một mã lỗi để không tiết lộ tài khoản có tồn tại.
        if (userId is null)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthInvalidCredentials);
        }

        var user = await _identityService.GetByIdAsync(userId.Value, cancellationToken);
        if (user is null)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthInvalidCredentials);
        }

        if (!string.Equals(user.AccountStatus, "Active", StringComparison.Ordinal))
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthAccountLocked);
        }

        if (_securityOptions.RequireConfirmedEmail && !user.EmailConfirmed)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthEmailNotConfirmed);
        }

        var response = await BuildAuthResponseAsync(user, context, issuedRefreshToken: null, cancellationToken);
        return OperationResult<AuthResponse>.Success(response);
    }

    /// <summary>Làm mới token theo cơ chế xoay vòng, phát hiện dùng lại token cũ.</summary>
    public async Task<OperationResult<AuthResponse>> RefreshAsync(
        RefreshTokenRequest request,
        RefreshTokenContext context,
        CancellationToken cancellationToken = default)
    {
        var rotation = await _tokenService.RotateRefreshTokenAsync(
            request.RefreshToken,
            context.DeviceName,
            context.IpAddress,
            context.UserAgent,
            cancellationToken);

        if (rotation.Outcome == RefreshOutcome.Reused)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthRefreshTokenReused);
        }

        if (rotation.Outcome == RefreshOutcome.Invalid || rotation.NewToken is null)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthRefreshTokenInvalid);
        }

        var user = await _identityService.GetByIdAsync(rotation.UserId, cancellationToken);
        if (user is null)
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthRefreshTokenInvalid);
        }

        // Tài khoản có thể bị khóa sau khi phát refresh token → chặn ngay ở đây.
        if (!string.Equals(user.AccountStatus, "Active", StringComparison.Ordinal))
        {
            return OperationResult<AuthResponse>.Failure(ErrorCodes.AuthAccountLocked);
        }

        var response = await BuildAuthResponseAsync(
            user,
            context,
            rotation.NewToken,
            cancellationToken);

        return OperationResult<AuthResponse>.Success(response);
    }

    /// <summary>Đăng xuất: thu hồi refresh token. Idempotent — gọi lại vẫn thành công.</summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        await _tokenService.RevokeRefreshTokenAsync(refreshToken, cancellationToken);
    }

    /// <summary>Xác minh email từ liên kết gửi trong hộp thư.</summary>
    public async Task<OperationResult<bool>> VerifyEmailAsync(
        VerifyEmailRequest request,
        CancellationToken cancellationToken = default)
    {
        var confirmed = await _identityService.ConfirmEmailAsync(request.UserId, request.Token, cancellationToken);
        if (!confirmed.Succeeded)
        {
            return OperationResult<bool>.Failure(ErrorCodes.AuthInvalidToken);
        }

        return OperationResult<bool>.Success(true);
    }

    /// <summary>Gửi lại email xác minh cho người dùng đang đăng nhập (có cooldown chống spam).</summary>
    public async Task<OperationResult<bool>> ResendVerificationEmailAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _identityService.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.NotFound);
        }

        if (user.EmailConfirmed)
        {
            return OperationResult<bool>.Failure(ErrorCodes.AuthEmailAlreadyConfirmed);
        }

        if (_spamProtection is not null)
        {
            var cooldown = TimeSpan.FromSeconds(Math.Max(1, _securityOptions.ResendVerificationCooldownSeconds));
            var allowed = await _spamProtection.TryAcquireCooldownAsync(
                $"resend-verify:{userId}",
                cooldown,
                cancellationToken);
            if (!allowed)
            {
                return OperationResult<bool>.Failure(ErrorCodes.AuthResendCooldown);
            }
        }

        await TrySendVerificationEmailAsync(user, cancellationToken, throwOnFailure: true);
        return OperationResult<bool>.Success(true);
    }

    /// <summary>
    /// Yêu cầu gửi email đặt lại mật khẩu.
    /// Luôn trả về thành công kể cả khi email không tồn tại để tránh lộ thông tin tài khoản.
    /// </summary>
    public async Task<OperationResult<bool>> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _identityService.FindByEmailAsync(request.Email, cancellationToken);
        if (user is not null && string.Equals(user.AccountStatus, "Active", StringComparison.Ordinal))
        {
            var token = await _identityService.GeneratePasswordResetTokenAsync(user.Id, cancellationToken);
            if (token is not null && _emailSender is not null)
            {
                var baseUrl = _securityOptions.FrontendBaseUrl.TrimEnd('/');
                var resetUrl =
                    $"{baseUrl}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(token)}";

                var safeName = WebUtility.HtmlEncode(user.DisplayName);
                var safeLink = WebUtility.HtmlEncode(resetUrl);
                var isVi = string.Equals(user.Language, "vi", StringComparison.OrdinalIgnoreCase);

                var subject = isVi ? "Comink — Đặt lại mật khẩu" : "Comink — Reset your password";
                var html = isVi
                    ? $"<p>Xin chào {safeName},</p><p>Bạn vừa yêu cầu đặt lại mật khẩu tài khoản Comink. Nhấn vào liên kết bên dưới để tạo mật khẩu mới:</p><p><a href=\"{safeLink}\">{safeLink}</a></p><p>Nếu bạn không thực hiện yêu cầu này, vui lòng bỏ qua email này.</p>"
                    : $"<p>Hi {safeName},</p><p>You requested a password reset for your Comink account. Click the link below to choose a new password:</p><p><a href=\"{safeLink}\">{safeLink}</a></p><p>If you did not request this, you can safely ignore this email.</p>";

                try
                {
                    await _emailSender.SendAsync(new EmailMessage(user.Email, subject, html, resetUrl), cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Không gửi được email đặt lại mật khẩu tới {UserId}", user.Id);
                }
            }
        }

        return OperationResult<bool>.Success(true);
    }

    /// <summary>Đặt lại mật khẩu bằng token và thu hồi toàn bộ phiên đăng nhập cũ.</summary>
    public async Task<OperationResult<bool>> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _identityService.FindByEmailAsync(request.Email, cancellationToken);
        var result = await _identityService.ResetPasswordAsync(
            request.Email,
            request.Token,
            request.NewPassword,
            cancellationToken);

        if (!result.Succeeded)
        {
            return OperationResult<bool>.Failure(result.Error switch
            {
                IdentityFailure.PasswordPolicyViolation => ErrorCodes.ValidationFailed,
                _ => ErrorCodes.AuthInvalidToken
            });
        }

        if (user is not null)
        {
            await _tokenService.RevokeAllForUserAsync(user.Id, cancellationToken);
        }

        return OperationResult<bool>.Success(true);
    }

    /// <summary>Đổi mật khẩu cho người dùng đang đăng nhập.</summary>
    public async Task<OperationResult<bool>> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        Guid? currentSessionFamilyId,
        CancellationToken cancellationToken = default)
    {
        var result = await _identityService.ChangePasswordAsync(
            userId,
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken);

        if (!result.Succeeded)
        {
            return OperationResult<bool>.Failure(result.Error switch
            {
                IdentityFailure.InvalidCurrentPassword => ErrorCodes.AuthInvalidCurrentPassword,
                IdentityFailure.PasswordPolicyViolation => ErrorCodes.ValidationFailed,
                IdentityFailure.NotFound => ErrorCodes.NotFound,
                _ => ErrorCodes.InternalError
            });
        }

        if (request.RevokeOtherSessions)
        {
            if (currentSessionFamilyId is not null)
            {
                await _tokenService.RevokeOtherSessionsAsync(userId, currentSessionFamilyId.Value, cancellationToken);
            }
            else
            {
                await _tokenService.RevokeAllForUserAsync(userId, cancellationToken);
            }
        }

        return OperationResult<bool>.Success(true);
    }

    /// <summary>Liệt kê các phiên đăng nhập đang hoạt động của người dùng.</summary>
    public async Task<OperationResult<IReadOnlyList<UserSessionDto>>> ListSessionsAsync(
        Guid userId,
        Guid? currentSessionFamilyId,
        CancellationToken cancellationToken = default)
    {
        var sessions = await _tokenService.ListActiveSessionsAsync(userId, cancellationToken);
        var dtos = sessions
            .Select(s => new UserSessionDto(
                s.FamilyId,
                s.DeviceName,
                s.IpAddress,
                s.UserAgent,
                s.CreatedAt,
                s.ExpiresAt,
                currentSessionFamilyId is not null && s.FamilyId == currentSessionFamilyId.Value))
            .ToList();

        return OperationResult<IReadOnlyList<UserSessionDto>>.Success(dtos);
    }

    /// <summary>Thu hồi một phiên đăng nhập theo mã phiên (<c>FamilyId</c>).</summary>
    public async Task<OperationResult<bool>> RevokeSessionAsync(
        Guid userId,
        Guid familyId,
        CancellationToken cancellationToken = default)
    {
        var revoked = await _tokenService.RevokeSessionFamilyAsync(userId, familyId, cancellationToken);
        return revoked
            ? OperationResult<bool>.Success(true)
            : OperationResult<bool>.Failure(ErrorCodes.AuthSessionNotFound);
    }

    /// <summary>Thu hồi tất cả các phiên đăng nhập khác ngoài phiên hiện tại.</summary>
    public async Task<OperationResult<RevokeOtherSessionsResponse>> RevokeOtherSessionsAsync(
        Guid userId,
        Guid? currentSessionFamilyId,
        CancellationToken cancellationToken = default)
    {
        if (currentSessionFamilyId is null)
        {
            var allCount = await _tokenService.RevokeAllForUserAsync(userId, cancellationToken);
            return OperationResult<RevokeOtherSessionsResponse>.Success(new RevokeOtherSessionsResponse(allCount));
        }

        var count = await _tokenService.RevokeOtherSessionsAsync(userId, currentSessionFamilyId.Value, cancellationToken);
        return OperationResult<RevokeOtherSessionsResponse>.Success(new RevokeOtherSessionsResponse(count));
    }

    private async Task TrySendVerificationEmailAsync(
        IdentityUserData user,
        CancellationToken cancellationToken,
        bool throwOnFailure = false)
    {
        if (_emailSender is null)
        {
            return;
        }

        var token = await _identityService.GenerateEmailConfirmationTokenAsync(user.Id, cancellationToken);
        if (token is null)
        {
            return;
        }

        var baseUrl = _securityOptions.FrontendBaseUrl.TrimEnd('/');
        var verifyUrl = $"{baseUrl}/verify-email?userId={user.Id}&token={Uri.EscapeDataString(token)}";
        var safeName = WebUtility.HtmlEncode(user.DisplayName);
        var safeLink = WebUtility.HtmlEncode(verifyUrl);
        var isVi = string.Equals(user.Language, "vi", StringComparison.OrdinalIgnoreCase);

        var subject = isVi ? "Comink — Xác minh địa chỉ email" : "Comink — Verify your email address";
        var html = isVi
            ? $"<p>Xin chào {safeName},</p><p>Chào mừng bạn đến với Comink! Nhấn vào liên kết dưới đây để xác minh email của bạn:</p><p><a href=\"{safeLink}\">{safeLink}</a></p>"
            : $"<p>Hi {safeName},</p><p>Welcome to Comink! Click the link below to verify your email address:</p><p><a href=\"{safeLink}\">{safeLink}</a></p>";

        try
        {
            await _emailSender.SendAsync(new EmailMessage(user.Email, subject, html, verifyUrl), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Không gửi được email xác minh tới {UserId}", user.Id);
            if (throwOnFailure)
            {
                throw;
            }
        }
    }

    /// <summary>
    /// Ghép access token + refresh token thành phản hồi cho client.
    /// Phát refresh token trước để gắn <c>FamilyId</c> vào claim <c>sid</c> của access token.
    /// </summary>
    private async Task<AuthResponse> BuildAuthResponseAsync(
        IdentityUserData user,
        RefreshTokenContext context,
        RefreshTokenResult? issuedRefreshToken,
        CancellationToken cancellationToken)
    {
        var roles = await _identityService.GetRolesAsync(user.Id, cancellationToken);
        var refreshToken = issuedRefreshToken ?? await _tokenService.IssueRefreshTokenAsync(
            user.Id,
            familyId: null,
            context.DeviceName,
            context.IpAddress,
            context.UserAgent,
            cancellationToken);

        var accessToken = _tokenService.CreateAccessToken(user.Id, user.UserName, roles, refreshToken.FamilyId);

        return new AuthResponse(
            accessToken.Token,
            accessToken.ExpiresAt,
            refreshToken.Token,
            refreshToken.ExpiresAt,
            new AuthUserDto(user.Id, user.UserName, user.Email, user.DisplayName, roles, user.EmailConfirmed));
    }
}

/// <summary>
/// Thông tin thiết bị/phiên đi kèm khi phát refresh token.
/// </summary>
public record RefreshTokenContext(string? DeviceName, string? IpAddress, string? UserAgent);
