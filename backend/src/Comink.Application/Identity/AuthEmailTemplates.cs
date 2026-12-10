// Mẫu email HTML (Phong cách Sáng & Hiện đại, phông Tahoma) cho các luồng xác thực.
using System.Net;

namespace Comink.Application.Identity;

/// <summary>
/// Tạo tiêu đề, nội dung HTML (bảng + inline CSS chuẩn Gmail/Outlook) và văn bản thuần
/// cho email xác minh tài khoản và email đặt lại mật khẩu.
/// </summary>
public static class AuthEmailTemplates
{
    private const string FontFamily = "Tahoma, Verdana, Arial, sans-serif";

    /// <summary>Tạo email xác minh địa chỉ email.</summary>
    public static (string Subject, string HtmlBody, string PlainTextBody) BuildVerificationEmail(
        string displayName,
        string verifyUrl,
        string? language)
    {
        var isVi = IsVietnamese(language);
        var subject = isVi ? "Comink — Xác minh địa chỉ email" : "Comink — Verify your email address";
        var copy = isVi
            ? new EmailCopy(
                Preheader: "Xác minh email để hoàn tất bảo mật tài khoản Comink của bạn.",
                Badge: "XÁC MINH EMAIL",
                Heading: "Xác minh địa chỉ email của bạn",
                Greeting: $"Xin chào {NormalizeName(displayName, isVi)},",
                Intro: "Chào mừng bạn đến với Comink! Vui lòng nhấn nút bên dưới để xác nhận địa chỉ email này thuộc về bạn và mở khóa đầy đủ tính năng bảo vệ tài khoản.",
                CtaLabel: "Xác minh địa chỉ email",
                SecurityNoteTitle: "Lưu ý bảo mật",
                SecurityNote: "Liên kết xác minh chỉ có hiệu lực một lần. Nếu bạn không tạo tài khoản Comink bằng email này, bạn có thể yên tâm bỏ qua thư này.",
                FallbackLabel: "Nếu nút bấm không hoạt động, hãy sao chép và dán liên kết sau vào trình duyệt:",
                FooterLine: "Comink · Mạng xã hội thời gian thực cho sinh viên & cộng đồng nhỏ",
                AutoNote: "Đây là email hệ thống tự động, vui lòng không trả lời trực tiếp thư này.")
            : new EmailCopy(
                Preheader: "Verify your email address to secure your Comink account.",
                Badge: "EMAIL VERIFICATION",
                Heading: "Verify your email address",
                Greeting: $"Hi {NormalizeName(displayName, isVi)},",
                Intro: "Welcome to Comink! Please click the button below to confirm this email address belongs to you and help protect your account.",
                CtaLabel: "Verify email address",
                SecurityNoteTitle: "Security notice",
                SecurityNote: "This verification link works once. If you did not create a Comink account with this email, you can safely ignore this message.",
                FallbackLabel: "If the button does not work, copy and paste this link into your browser:",
                FooterLine: "Comink · Real-time social space for students & small communities",
                AutoNote: "This is an automated message, please do not reply directly.");

        return (subject, BuildHtml(copy, verifyUrl, isVi), BuildPlainText(copy, verifyUrl));
    }

    /// <summary>Tạo email đặt lại mật khẩu.</summary>
    public static (string Subject, string HtmlBody, string PlainTextBody) BuildPasswordResetEmail(
        string displayName,
        string resetUrl,
        string? language)
    {
        var isVi = IsVietnamese(language);
        var subject = isVi ? "Comink — Đặt lại mật khẩu" : "Comink — Reset your password";
        var copy = isVi
            ? new EmailCopy(
                Preheader: "Nhận liên kết đặt lại mật khẩu cho tài khoản Comink của bạn.",
                Badge: "KHÔI PHỤC MẬT KHẨU",
                Heading: "Đặt lại mật khẩu tài khoản",
                Greeting: $"Xin chào {NormalizeName(displayName, isVi)},",
                Intro: "Chúng tôi nhận được yêu cầu đặt lại mật khẩu cho tài khoản Comink của bạn. Nhấn vào nút bên dưới để tạo mật khẩu mới.",
                CtaLabel: "Đặt lại mật khẩu",
                SecurityNoteTitle: "Không phải bạn yêu cầu?",
                SecurityNote: "Nếu bạn không thực hiện yêu cầu này, hãy bỏ qua email — mật khẩu hiện tại của bạn vẫn an toàn. Sau khi đặt lại, toàn bộ phiên đăng nhập cũ sẽ tự động đăng xuất.",
                FallbackLabel: "Nếu nút bấm không hoạt động, hãy sao chép và dán liên kết sau vào trình duyệt:",
                FooterLine: "Comink · Mạng xã hội thời gian thực cho sinh viên & cộng đồng nhỏ",
                AutoNote: "Đây là email hệ thống tự động, vui lòng không trả lời trực tiếp thư này.")
            : new EmailCopy(
                Preheader: "Use this secure link to choose a new password for your Comink account.",
                Badge: "PASSWORD RESET",
                Heading: "Reset your password",
                Greeting: $"Hi {NormalizeName(displayName, isVi)},",
                Intro: "We received a request to reset the password for your Comink account. Click the button below to set a new password.",
                CtaLabel: "Reset password",
                SecurityNoteTitle: "Didn't request this?",
                SecurityNote: "If you did not request a password reset, you can safely ignore this email — your current password remains unchanged. Resetting your password signs out all old sessions.",
                FallbackLabel: "If the button does not work, copy and paste this link into your browser:",
                FooterLine: "Comink · Real-time social space for students & small communities",
                AutoNote: "This is an automated message, please do not reply directly.");

        return (subject, BuildHtml(copy, resetUrl, isVi), BuildPlainText(copy, resetUrl));
    }

    private static bool IsVietnamese(string? language) =>
        string.IsNullOrWhiteSpace(language) || string.Equals(language.Trim(), "vi", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeName(string? displayName, bool isVi) =>
        string.IsNullOrWhiteSpace(displayName) ? (isVi ? "bạn" : "there") : displayName.Trim();

    private static string BuildPlainText(EmailCopy copy, string actionUrl) =>
        $"""
        {copy.Greeting}

        {copy.Intro}

        {copy.CtaLabel}: {actionUrl}

        {copy.SecurityNoteTitle}: {copy.SecurityNote}

        --
        {copy.FooterLine}
        """;

    private static string BuildHtml(EmailCopy copy, string actionUrl, bool isVi)
    {
        var htmlLang = isVi ? "vi" : "en";
        var preheader = WebUtility.HtmlEncode(copy.Preheader);
        var badge = WebUtility.HtmlEncode(copy.Badge);
        var heading = WebUtility.HtmlEncode(copy.Heading);
        var greeting = WebUtility.HtmlEncode(copy.Greeting);
        var intro = WebUtility.HtmlEncode(copy.Intro);
        var ctaLabel = WebUtility.HtmlEncode(copy.CtaLabel);
        var securityNoteTitle = WebUtility.HtmlEncode(copy.SecurityNoteTitle);
        var securityNote = WebUtility.HtmlEncode(copy.SecurityNote);
        var fallbackLabel = WebUtility.HtmlEncode(copy.FallbackLabel);
        var safeUrl = WebUtility.HtmlEncode(actionUrl);
        var footerLine = WebUtility.HtmlEncode(copy.FooterLine);
        var autoNote = WebUtility.HtmlEncode(copy.AutoNote);

        // Bố cục bảng + inline CSS (nền #F1F5F9, thẻ trắng #FFFFFF, chữ Tahoma chuẩn 400/700).
        return $"""
<!DOCTYPE html>
<html lang="{htmlLang}">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>{heading}</title>
</head>
<body style="margin:0;padding:0;background-color:#F1F5F9;font-family:{FontFamily};">
  <div style="display:none;max-height:0;overflow:hidden;opacity:0;mso-hide:all;">
    {preheader}&#847;&zwnj;&nbsp;&#847;&zwnj;&nbsp;&#847;&zwnj;&nbsp;
  </div>
  <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:#F1F5F9;padding:28px 14px;font-family:{FontFamily};">
    <tr>
      <td align="center" style="font-family:{FontFamily};">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:540px;background-color:#FFFFFF;border:1px solid #E2E8F0;border-radius:16px;overflow:hidden;font-family:{FontFamily};">
          <tr>
            <td style="height:4px;background-color:#0EA5E9;line-height:4px;font-size:0;">&nbsp;</td>
          </tr>
          <tr>
            <td style="padding:26px 28px 10px 28px;font-family:{FontFamily};">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                <tr>
                  <td valign="middle">
                    <table role="presentation" cellpadding="0" cellspacing="0" border="0">
                      <tr>
                        <td valign="middle" align="center" style="width:34px;height:34px;border-radius:10px;background-color:#0EA5E9;color:#FFFFFF;font-size:18px;font-weight:700;line-height:34px;font-family:{FontFamily};">
                          C
                        </td>
                        <td valign="middle" style="padding-left:10px;font-size:18px;font-weight:700;color:#0F172A;line-height:1.3;font-family:{FontFamily};">
                          Comink
                        </td>
                      </tr>
                    </table>
                  </td>
                  <td align="right" valign="middle">
                    <span style="display:inline-block;padding:5px 11px;border-radius:999px;background-color:#E0F2FE;color:#0369A1;font-size:12px;font-weight:700;line-height:1.2;letter-spacing:0.02em;font-family:{FontFamily};">
                      {badge}
                    </span>
                  </td>
                </tr>
              </table>
            </td>
          </tr>
          <tr>
            <td style="padding:14px 28px 8px 28px;font-family:{FontFamily};">
              <h1 style="margin:0 0 14px 0;font-size:21px;line-height:1.45;font-weight:700;color:#0F172A;font-family:{FontFamily};">
                {heading}
              </h1>
              <p style="margin:0 0 10px 0;font-size:15px;line-height:1.6;font-weight:700;color:#0F172A;font-family:{FontFamily};">
                {greeting}
              </p>
              <p style="margin:0 0 22px 0;font-size:14px;line-height:1.65;font-weight:400;color:#334155;font-family:{FontFamily};">
                {intro}
              </p>
              <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:0 0 22px 0;">
                <tr>
                  <td align="center" style="border-radius:10px;background-color:#0EA5E9;">
                    <a href="{safeUrl}" style="display:inline-block;padding:13px 24px;font-size:14px;line-height:1.4;font-weight:700;color:#FFFFFF;text-decoration:none;border-radius:10px;font-family:{FontFamily};">
                      {ctaLabel}
                    </a>
                  </td>
                </tr>
              </table>
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:0 0 20px 0;background-color:#F8FAFC;border:1px solid #E2E8F0;border-radius:12px;">
                <tr>
                  <td style="padding:14px 16px;font-family:{FontFamily};">
                    <div style="font-size:12px;line-height:1.5;font-weight:700;color:#0F172A;margin-bottom:4px;font-family:{FontFamily};">
                      {securityNoteTitle}
                    </div>
                    <div style="font-size:12px;line-height:1.6;font-weight:400;color:#475569;font-family:{FontFamily};">
                      {securityNote}
                    </div>
                  </td>
                </tr>
              </table>
              <div style="border-top:1px solid #E2E8F0;padding-top:16px;font-family:{FontFamily};">
                <p style="margin:0 0 6px 0;font-size:12px;line-height:1.55;font-weight:400;color:#64748B;font-family:{FontFamily};">
                  {fallbackLabel}
                </p>
                <p style="margin:0;font-size:12px;line-height:1.55;word-break:break-all;font-family:{FontFamily};">
                  <a href="{safeUrl}" style="color:#0284C7;text-decoration:underline;font-family:{FontFamily};">
                    {safeUrl}
                  </a>
                </p>
              </div>
            </td>
          </tr>
          <tr>
            <td style="padding:18px 28px 24px 28px;font-family:{FontFamily};">
              <p style="margin:0 0 4px 0;font-size:12px;line-height:1.55;font-weight:700;color:#64748B;font-family:{FontFamily};">
                {footerLine}
              </p>
              <p style="margin:0;font-size:12px;line-height:1.55;font-weight:400;color:#64748B;opacity:0.85;font-family:{FontFamily};">
                {autoNote}
              </p>
            </td>
          </tr>
        </table>
      </td>
    </tr>
  </table>
</body>
</html>
""";
    }

    private sealed record EmailCopy(
        string Preheader,
        string Badge,
        string Heading,
        string Greeting,
        string Intro,
        string CtaLabel,
        string SecurityNoteTitle,
        string SecurityNote,
        string FallbackLabel,
        string FooterLine,
        string AutoNote);
}
