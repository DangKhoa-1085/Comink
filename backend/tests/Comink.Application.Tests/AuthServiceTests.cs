// Test nghiệp vụ xác thực: đăng ký, đăng nhập, phân quyền và xoay vòng refresh token.
// Đây là phần nghiệp vụ lõi được yêu cầu kiểm thử ở AGENTS.md mục 10.
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Identity;
using Comink.Application.Identity.Dtos;
using Comink.Application.Identity.Validators;
using Comink.Application.Tests.Fakes;

namespace Comink.Application.Tests;

public class AuthServiceTests
{
    private const string ValidPassword = "MatKhau@123";

    private readonly FakeIdentityService _identity = new();
    private readonly FakeTokenService _tokens = new();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(_identity, _tokens);
    }

    private static RefreshTokenContext Context() => new("Test device", "127.0.0.1", "xunit");

    // ---------------------------------------------------------------
    // Đăng ký
    // ---------------------------------------------------------------

    [Fact]
    public async Task Register_voi_du_lieu_hop_le_tra_ve_token_va_ho_so()
    {
        var result = await _sut.RegisterAsync(
            new RegisterRequest("khoa.nguyen", "khoa@example.com", ValidPassword, "Nguyễn Khoa"),
            Context());

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.Equal("khoa@example.com", result.Value!.User.Email);
        Assert.Equal("khoa.nguyen", result.Value.User.UserName);
        Assert.Contains("User", result.Value.User.Roles);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.Value.RefreshToken));
    }

    [Fact]
    public async Task Register_trung_email_tra_ma_loi_AUTH_EMAIL_ALREADY_EXISTS()
    {
        _identity.AddUser("nguoidung1", "trung@example.com", ValidPassword);
        _identity.NextCreateFailure = Application.Identity.Abstractions.IdentityFailure.DuplicateEmail;

        var result = await _sut.RegisterAsync(
            new RegisterRequest("nguoidung2", "trung@example.com", ValidPassword, "Người dùng 2"),
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthEmailAlreadyExists, result.ErrorCode);
    }

    [Fact]
    public async Task Register_trung_ten_dang_nhap_tra_ma_loi_AUTH_USERNAME_ALREADY_EXISTS()
    {
        _identity.NextCreateFailure = Application.Identity.Abstractions.IdentityFailure.DuplicateUserName;

        var result = await _sut.RegisterAsync(
            new RegisterRequest("datten", "moi@example.com", ValidPassword, "Người dùng mới"),
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthUserNameAlreadyExists, result.ErrorCode);
    }

    // ---------------------------------------------------------------
    // Đăng nhập
    // ---------------------------------------------------------------

    [Fact]
    public async Task Login_bang_email_dung_mat_khau_thanh_cong()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);

        var result = await _sut.LoginAsync(
            new LoginRequest("khoa@example.com", ValidPassword, "Chrome"),
            Context());

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.Equal("khoa@example.com", result.Value!.User.Email);
    }

    [Fact]
    public async Task Login_bang_ten_dang_nhap_thanh_cong()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);

        var result = await _sut.LoginAsync(
            new LoginRequest("khoa.nguyen", ValidPassword, null),
            Context());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Login_sai_mat_khau_tra_AUTH_INVALID_CREDENTIALS()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);

        var result = await _sut.LoginAsync(
            new LoginRequest("khoa@example.com", "SaiMatKhau@999", null),
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthInvalidCredentials, result.ErrorCode);
    }

    [Fact]
    public async Task Login_tai_khoan_khong_ton_tai_tra_cung_ma_loi_nhu_sai_mat_khau()
    {
        // Không tiết lộ tài khoản có tồn tại hay không (chống dò tài khoản).
        var result = await _sut.LoginAsync(
            new LoginRequest("khong.ton.tai@example.com", ValidPassword, null),
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthInvalidCredentials, result.ErrorCode);
    }

    [Fact]
    public async Task Login_tai_khoan_bi_khoa_tra_AUTH_ACCOUNT_LOCKED()
    {
        // Đã chốt 2026-10-24: đúng mật khẩu nhưng tài khoản bị khóa → 403 AUTH_ACCOUNT_LOCKED
        // (đúng hợp đồng docs/05_api_contract.md mục 2). Sai mật khẩu vẫn AUTH_INVALID_CREDENTIALS,
        // nên người dò tài khoản không nhận được thông tin gì thêm.
        _identity.AddUser("bikhoa", "bikhoa@example.com", ValidPassword, accountStatus: "Locked");

        var result = await _sut.LoginAsync(
            new LoginRequest("bikhoa@example.com", ValidPassword, null),
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthAccountLocked, result.ErrorCode);
    }

    [Fact]
    public async Task Login_tai_khoan_bi_khoa_sai_mat_khau_van_tra_AUTH_INVALID_CREDENTIALS()
    {
        _identity.AddUser("bikhoa2", "bikhoa2@example.com", ValidPassword, accountStatus: "Locked");

        var result = await _sut.LoginAsync(
            new LoginRequest("bikhoa2@example.com", "SaiMatKhau@999", null),
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthInvalidCredentials, result.ErrorCode);
    }

    [Fact]
    public async Task Login_phat_refresh_token_thuoc_ho_moi()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);

        var first = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());
        var second = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        // Hai lần đăng nhập là hai họ token khác nhau (mỗi phiên độc lập).
        Assert.NotEqual(first.Value!.RefreshToken, second.Value!.RefreshToken);
    }

    // ---------------------------------------------------------------
    // Làm mới token
    // ---------------------------------------------------------------

    [Fact]
    public async Task Refresh_xoay_vong_thanh_cong_va_tra_token_moi()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);
        var login = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());
        var originalRefreshToken = login.Value!.RefreshToken;

        var refreshed = await _sut.RefreshAsync(new RefreshTokenRequest(originalRefreshToken), Context());

        Assert.True(refreshed.Succeeded);
        Assert.NotNull(refreshed.Value);
        Assert.NotEqual(originalRefreshToken, refreshed.Value!.RefreshToken);
        Assert.Contains(originalRefreshToken, _tokens.RevokedTokens);
    }

    [Fact]
    public async Task Refresh_token_khong_hop_le_tra_AUTH_REFRESH_TOKEN_INVALID()
    {
        var result = await _sut.RefreshAsync(new RefreshTokenRequest("token-khong-ton-tai"), Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthRefreshTokenInvalid, result.ErrorCode);
    }

    [Fact]
    public async Task Refresh_token_het_han_tra_AUTH_REFRESH_TOKEN_INVALID()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);
        var login = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());

        // Đẩy đồng hồ qua thời hạn 30 ngày của refresh token.
        _tokens.Now = _tokens.Now.AddDays(31);

        var result = await _sut.RefreshAsync(new RefreshTokenRequest(login.Value!.RefreshToken), Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthRefreshTokenInvalid, result.ErrorCode);
    }

    [Fact]
    public async Task Dung_lai_refresh_token_cu_tra_AUTH_REFRESH_TOKEN_REUSED_va_thu_hoi_ca_ho()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);
        var login = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());
        var oldToken = login.Value!.RefreshToken;

        // Lần 1: xoay vòng bình thường → token cũ bị thu hồi, có token mới.
        var first = await _sut.RefreshAsync(new RefreshTokenRequest(oldToken), Context());
        Assert.True(first.Succeeded);
        var newToken = first.Value!.RefreshToken;

        // Lần 2: kẻ tấn công dùng lại token cũ ⇒ phải bị phát hiện.
        var reused = await _sut.RefreshAsync(new RefreshTokenRequest(oldToken), Context());

        Assert.False(reused.Succeeded);
        Assert.Equal(ErrorCodes.AuthRefreshTokenReused, reused.ErrorCode);
        Assert.Equal(1, _tokens.FamilyRevocations);

        // Toàn bộ họ bị thu hồi, kể cả token mới nhất → phiên hợp lệ cũng phải đăng nhập lại.
        Assert.Contains(newToken, _tokens.RevokedTokens);
        var afterRevocation = await _sut.RefreshAsync(new RefreshTokenRequest(newToken), Context());
        Assert.False(afterRevocation.Succeeded);
        Assert.Equal(ErrorCodes.AuthRefreshTokenReused, afterRevocation.ErrorCode);
    }

    [Fact]
    public async Task Refresh_tai_khoan_bi_khoa_sau_khi_dang_nhap_bi_chan()
    {
        var user = _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);
        var login = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());
        Assert.True(login.Succeeded);

        // Admin khóa tài khoản sau khi người dùng đã đăng nhập.
        _identity.SetAccountStatus(user.Id, "Locked");

        var result = await _sut.RefreshAsync(new RefreshTokenRequest(login.Value!.RefreshToken), Context());

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AuthAccountLocked, result.ErrorCode);
    }

    // ---------------------------------------------------------------
    // Thu hồi khi đăng xuất
    // ---------------------------------------------------------------

    [Fact]
    public async Task Logout_thu_hoi_refresh_token_va_goi_lai_van_thanh_cong()
    {
        _identity.AddUser("khoa.nguyen", "khoa@example.com", ValidPassword);
        var login = await _sut.LoginAsync(new LoginRequest("khoa@example.com", ValidPassword, null), Context());
        var refreshToken = login.Value!.RefreshToken;

        await _sut.LogoutAsync(refreshToken);
        Assert.Contains(refreshToken, _tokens.RevokedTokens);

        // Idempotent: gọi lại không được ném lỗi.
        await _sut.LogoutAsync(refreshToken);

        // Token đã thu hồi thì không dùng để làm mới được nữa.
        var result = await _sut.RefreshAsync(new RefreshTokenRequest(refreshToken), Context());
        Assert.False(result.Succeeded);
    }

    // ---------------------------------------------------------------
    // Đợt 1: Xác nhận mật khẩu, Xác minh email, Đặt lại/Đổi mật khẩu, Phiên
    // ---------------------------------------------------------------

    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryCooldownSpamService : ISpamProtectionService
    {
        private readonly HashSet<string> _keys = [];

        public Task<bool> IsDuplicateSpamAsync(Guid userId, string scope, string? content, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> TryAcquireCooldownAsync(string key, TimeSpan cooldown, CancellationToken cancellationToken = default) =>
            Task.FromResult(_keys.Add(key));
    }

    [Fact]
    public async Task RegisterValidator_Kiem_tra_xac_nhan_mat_khau()
    {
        var validator = new RegisterRequestValidator();

        var mismatch = await validator.ValidateAsync(
            new RegisterRequest("khoa.nguyen", "khoa@example.com", ValidPassword, "Nguyễn Khoa", "Khac@123"));
        Assert.False(mismatch.IsValid);

        var matched = await validator.ValidateAsync(
            new RegisterRequest("khoa.nguyen", "khoa@example.com", ValidPassword, "Nguyễn Khoa", ValidPassword));
        Assert.True(matched.IsValid);

        // Client cũ chưa gửi ConfirmPassword vẫn hợp lệ (tương thích ngược).
        var omitted = await validator.ValidateAsync(
            new RegisterRequest("khoa.nguyen", "khoa@example.com", ValidPassword, "Nguyễn Khoa"));
        Assert.True(omitted.IsValid);
    }

    [Fact]
    public async Task Register_va_VerifyEmail_va_RequireConfirmedEmail()
    {
        var emailSender = new RecordingEmailSender();
        var strictSut = new AuthService(
            _identity,
            _tokens,
            emailSender,
            new AuthSecurityOptions { RequireConfirmedEmail = true, FrontendBaseUrl = "https://comink.app" },
            new InMemoryCooldownSpamService());

        var reg = await strictSut.RegisterAsync(
            new RegisterRequest("an.nguyen", "an@example.com", ValidPassword, "An", ValidPassword),
            Context());

        // Chế độ siết chặt: đăng ký xong gửi mail nhưng chưa cho login tới khi xác minh.
        Assert.False(reg.Succeeded);
        Assert.Equal(ErrorCodes.AuthEmailNotConfirmed, reg.ErrorCode);
        Assert.Single(emailSender.Sent);

        var user = await _identity.FindByEmailAsync("an@example.com");
        Assert.NotNull(user);
        Assert.False(user!.EmailConfirmed);

        var verified = await strictSut.VerifyEmailAsync(new VerifyEmailRequest(user.Id, $"verify-{user.Id}"));
        Assert.True(verified.Succeeded);

        var loginAfter = await strictSut.LoginAsync(new LoginRequest("an@example.com", ValidPassword, null), Context());
        Assert.True(loginAfter.Succeeded);
        Assert.True(loginAfter.Value!.User.EmailConfirmed);
    }

    [Fact]
    public async Task ResendVerification_chan_khi_chua_het_cooldown_hoac_da_xac_minh()
    {
        var emailSender = new RecordingEmailSender();
        var cooldown = new InMemoryCooldownSpamService();
        var sut = new AuthService(_identity, _tokens, emailSender, new AuthSecurityOptions(), cooldown);
        var user = _identity.AddUser("minh.tran", "minh@example.com", ValidPassword);

        var first = await sut.ResendVerificationEmailAsync(user.Id);
        Assert.True(first.Succeeded);
        Assert.Single(emailSender.Sent);

        // Lần thứ 2 ngay lập tức → AUTH_RESEND_COOLDOWN
        var second = await sut.ResendVerificationEmailAsync(user.Id);
        Assert.False(second.Succeeded);
        Assert.Equal(ErrorCodes.AuthResendCooldown, second.ErrorCode);

        // Sau khi xác minh → AUTH_EMAIL_ALREADY_CONFIRMED
        await sut.VerifyEmailAsync(new VerifyEmailRequest(user.Id, $"verify-{user.Id}"));
        var afterVerify = await sut.ResendVerificationEmailAsync(user.Id);
        Assert.False(afterVerify.Succeeded);
        Assert.Equal(ErrorCodes.AuthEmailAlreadyConfirmed, afterVerify.ErrorCode);
    }

    [Fact]
    public async Task ForgotPassword_va_ResetPassword_thu_hoi_toan_bo_phien()
    {
        var emailSender = new RecordingEmailSender();
        var sut = new AuthService(_identity, _tokens, emailSender, new AuthSecurityOptions());
        var user = _identity.AddUser("lan.le", "lan@example.com", ValidPassword);

        var login = await sut.LoginAsync(new LoginRequest("lan@example.com", ValidPassword, null), Context());
        Assert.True(login.Succeeded);

        // Email không tồn tại vẫn trả thành công để không lộ thông tin tài khoản.
        var unknown = await sut.ForgotPasswordAsync(new ForgotPasswordRequest("nobody@example.com"));
        Assert.True(unknown.Succeeded);
        Assert.Empty(emailSender.Sent);

        var forgot = await sut.ForgotPasswordAsync(new ForgotPasswordRequest("lan@example.com"));
        Assert.True(forgot.Succeeded);
        Assert.Single(emailSender.Sent);

        const string newPassword = "MatKhauMoi@456";
        var reset = await sut.ResetPasswordAsync(new ResetPasswordRequest("lan@example.com", $"reset-{user.Id}", newPassword));
        Assert.True(reset.Succeeded);

        // Refresh token cũ phải bị thu hồi; mật khẩu mới đăng nhập được.
        var refreshAfter = await sut.RefreshAsync(new RefreshTokenRequest(login.Value!.RefreshToken), Context());
        Assert.False(refreshAfter.Succeeded);

        var loginWithNew = await sut.LoginAsync(new LoginRequest("lan@example.com", newPassword, null), Context());
        Assert.True(loginWithNew.Succeeded);
    }

    [Fact]
    public async Task ChangePassword_va_quan_ly_phien_dang_nhap()
    {
        var user = _identity.AddUser("hoa.pham", "hoa@example.com", ValidPassword);

        var s1 = await _sut.LoginAsync(new LoginRequest("hoa@example.com", ValidPassword, "Chrome"), Context());
        var s2 = await _sut.LoginAsync(new LoginRequest("hoa@example.com", ValidPassword, "Android"), Context());
        Assert.True(s1.Succeeded && s2.Succeeded);

        var sessionsBefore = await _sut.ListSessionsAsync(user.Id, null);
        Assert.True(sessionsBefore.Succeeded);
        Assert.Equal(2, sessionsBefore.Value!.Count);

        var currentFamilyId = sessionsBefore.Value.First().SessionId;

        // Sai mật khẩu hiện tại → AUTH_INVALID_CURRENT_PASSWORD
        var wrongCurrent = await _sut.ChangePasswordAsync(
            user.Id,
            new ChangePasswordRequest("SaiMatKhau@1", "MatKhauMoi@789"),
            currentFamilyId);
        Assert.False(wrongCurrent.Succeeded);
        Assert.Equal(ErrorCodes.AuthInvalidCurrentPassword, wrongCurrent.ErrorCode);

        // Đổi mật khẩu thành công kèm thu hồi phiên khác → chỉ còn đúng 1 phiên hiện tại.
        var changed = await _sut.ChangePasswordAsync(
            user.Id,
            new ChangePasswordRequest(ValidPassword, "MatKhauMoi@789", RevokeOtherSessions: true),
            currentFamilyId);
        Assert.True(changed.Succeeded);

        var sessionsAfter = await _sut.ListSessionsAsync(user.Id, currentFamilyId);
        Assert.Single(sessionsAfter.Value!);
        Assert.True(sessionsAfter.Value![0].IsCurrent);

        // Thu hồi chính phiên còn lại
        var revoked = await _sut.RevokeSessionAsync(user.Id, currentFamilyId);
        Assert.True(revoked.Succeeded);
        var sessionsEmpty = await _sut.ListSessionsAsync(user.Id, currentFamilyId);
        Assert.Empty(sessionsEmpty.Value!);
    }
}
