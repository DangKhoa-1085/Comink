# Phase 7D — Bảo mật & Quyền riêng tư nâng cao (Đợt 1)

> Tài liệu phân rã công việc cho **Đợt 1** của Giai đoạn 7 (Ưu tiên 4 trong `docs/04_roadmap.md`), kết hợp bổ sung **xác nhận mật khẩu khi đăng ký tài khoản** trên Web.
> Tuân thủ `docs/01_COMINK_SPEC.md` (§3.6 NC), `docs/03_database_design.md` (§3.1) và `AGENTS.md`.

---

## Mục tiêu

Hoàn thiện toàn bộ các hạng mục **Bảo mật & Quyền riêng tư nâng cao** trên Backend + Web trước khi chuyển sang Quản trị nâng cao (Đợt 2) và Gemini AI (Đợt 3):

1. Gửi email thật qua SMTP (Mailpit local / Resend production), xác minh email, đặt lại mật khẩu và đổi mật khẩu.
2. Xác nhận mật khẩu khi đăng ký tài khoản trên Web.
3. Quản lý phiên đăng nhập theo thiết bị (`GET/DELETE /api/auth/sessions`, thu hồi phiên khác).
4. Kích hoạt đầy đủ 6 cài đặt quyền riêng tư trong `user_settings` và rà soát kiểm tra quyền truy cập từng hội thoại.
5. Giới hạn tần suất (`429 RATE_LIMIT_EXCEEDED`), chống spam nội dung trùng lặp trên Redis (`429 SPAM_DETECTED`) và các header bảo mật HTTP nâng cao.

---

## Danh sách công việc chi tiết

### Nhóm 1 — Tài liệu, Mã lỗi & Hợp đồng DTO
- [x] Tạo `docs/tasks/phase7d_security_privacy.md`.
- [x] Bổ sung mã lỗi vào `ErrorCodes.cs` và ánh xạ HTTP status / title trong `ApiResults.cs`.
- [x] Mở rộng DTOs trong `AuthDtos.cs`, `ProfileDtos.cs`, `SocialDtos.cs`, `IIdentityService.cs`, `ITokenService.cs` theo hướng tương thích ngược.
- [x] Đồng bộ mặc định `UserSettings.WhoCanMessage = "Friends"` trong `ApplicationUser.cs` khớp quy tắc GĐ 3.

### Nhóm 2 — Email, Xác minh Email, Đặt lại/Đổi mật khẩu & Phiên đăng nhập
- [x] Cài đặt `EmailOptions` & `SmtpEmailSender` (`IEmailSender`) hỗ trợ Mailpit & Resend SMTP.
- [x] Cài đặt `AuthSecurityOptions` (cờ `RequireConfirmedEmail`, `FrontendBaseUrl`, cooldown gửi lại mail).
- [x] Bổ sung claim `sid` (`FamilyId`) vào JWT access token và các API quản lý phiên trong `JwtTokenService`.
- [x] Bổ sung `VerifyEmail`, `ResendVerification`, `ForgotPassword`, `ResetPassword`, `ChangePassword`, `Sessions` trong `IdentityService`, `AuthService`, `AuthValidators`, `AuthEndpoints`.

### Nhóm 3 — Quyền riêng tư & Rà soát quyền truy cập từng hội thoại
- [x] Mở rộng `ProfileService.UpdateMySettingsAsync` và `UpdateSettingsRequestValidator` cho 6 cài đặt quyền riêng tư.
- [x] Áp dụng thực tế `ProfileVisibility` (hồ sơ công khai, bài viết theo user, album theo user), `WhoCanMessage`, `WhoCanCall`, `ShowOnlineStatus`, `ShowReadReceipts`.
- [x] Rà soát & bổ sung kiểm tra quyền truy cập hội thoại (đặc biệt thành viên đã rời nhóm `left_at != null`) trên REST và SignalR `ChatHub`.

### Nhóm 4 — Giới hạn tần suất, Chống spam & Bảo vệ nâng cao
- [x] Tạo `RateLimitingExtensions` (`auth-strict`, `messaging-send`, `social-write`, `media-sign`) trả RFC 7807 `429 RATE_LIMIT_EXCEEDED` + `Retry-After`.
- [x] Tạo `ISpamProtectionService` & `RedisSpamProtectionService` chống gửi lặp nội dung và kiểm soát cooldown resend email.
- [x] Tạo `SecurityHeadersMiddleware` (nosniff, X-Frame-Options, Referrer-Policy, Permissions-Policy, HSTS).

### Nhóm 5 — Giao diện Web & Đa ngôn ngữ (`vi` / `en`)
- [x] Thêm ô **Xác nhận mật khẩu** khi đăng ký (`validation.ts`, `RegisterPage.tsx`).
- [x] Thêm trang `VerifyEmailPage`, `ForgotPasswordPage`, `ResetPasswordPage`, link *"Quên mật khẩu?"* và banner nhắc xác minh email.
- [x] Tạo `PrivacySettingsSection` và `SecuritySessionsSection` trong `ProfilePage.tsx`; áp dụng `defaultPostVisibility` trong `PostComposer` và trạng thái ẩn hồ sơ trong `UserProfilePage`.
- [x] Dịch đầy đủ mã lỗi mới và chuỗi UI qua `vi.json` / `en.json`.

### Nhóm 6 — Kiểm thử & Cập nhật tài liệu
- [x] Bổ sung unit tests (`AuthServiceTests`) và integration tests (`SecurityAndPrivacyTests`) — xác minh `dotnet build -c Release` + `dotnet test -c Release` pass 454/454.
- [x] Kiểm tra `npm run lint` (0 warnings/0 errors) và `npm run build` trên `web/`.
- [x] Cập nhật `docs/05_api_contract.md` và đánh dấu hoàn thành các checkbox trong tài liệu này.
