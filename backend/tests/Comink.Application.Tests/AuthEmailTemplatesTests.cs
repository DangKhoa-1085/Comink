// Unit test cho AuthEmailTemplates (kiểm tra song ngữ vi/en, phông Tahoma, liên kết CTA và chống XSS).
using System.Net;
using Comink.Application.Identity;
using Xunit;

namespace Comink.Application.Tests;

public class AuthEmailTemplatesTests
{
    [Theory]
    [InlineData("vi", "Comink — Xác minh địa chỉ email", "Xác minh địa chỉ email", "XÁC MINH EMAIL")]
    [InlineData("en", "Comink — Verify your email address", "Verify email address", "EMAIL VERIFICATION")]
    public void BuildVerificationEmail_Chua_mau_sang_Tahoma_va_CTA(
        string lang,
        string expectedSubject,
        string expectedCta,
        string expectedBadge)
    {
        const string verifyUrl = "https://comink-mu.vercel.app/verify-email?userId=1&token=abc%2B123";

        var (subject, html, plainText) = AuthEmailTemplates.BuildVerificationEmail("Krozn", verifyUrl, lang);
        var decodedHtml = WebUtility.HtmlDecode(html);

        Assert.Equal(expectedSubject, subject);
        Assert.Contains($"<html lang=\"{lang}\">", html);
        Assert.Contains("Tahoma, Verdana, Arial, sans-serif", html);
        Assert.Contains("background-color:#F1F5F9", html);
        Assert.Contains("background-color:#FFFFFF", html);
        Assert.Contains(expectedBadge, decodedHtml);
        Assert.Contains(expectedCta, decodedHtml);
        Assert.Contains(WebUtility.HtmlEncode(verifyUrl), html);
        Assert.Contains(verifyUrl, decodedHtml);
        Assert.Contains("mso-hide:all", html);
        Assert.Contains(verifyUrl, plainText);
    }

    [Theory]
    [InlineData("vi", "Comink — Đặt lại mật khẩu", "Đặt lại mật khẩu", "KHÔI PHỤC MẬT KHẨU")]
    [InlineData("en", "Comink — Reset your password", "Reset password", "PASSWORD RESET")]
    public void BuildPasswordResetEmail_Chua_mau_sang_Tahoma_va_CTA(
        string lang,
        string expectedSubject,
        string expectedCta,
        string expectedBadge)
    {
        const string resetUrl = "https://comink-mu.vercel.app/reset-password?email=u%40test.com&token=xyz";

        var (subject, html, plainText) = AuthEmailTemplates.BuildPasswordResetEmail("Krozn", resetUrl, lang);
        var decodedHtml = WebUtility.HtmlDecode(html);

        Assert.Equal(expectedSubject, subject);
        Assert.Contains($"<html lang=\"{lang}\">", html);
        Assert.Contains("Tahoma, Verdana, Arial, sans-serif", html);
        Assert.Contains(expectedBadge, decodedHtml);
        Assert.Contains(expectedCta, decodedHtml);
        Assert.Contains(WebUtility.HtmlEncode(resetUrl), html);
        Assert.Contains(resetUrl, decodedHtml);
        Assert.Contains(resetUrl, plainText);
    }

    [Fact]
    public void EmailTemplates_Ma_hoa_HTML_tranh_XSS_tu_displayName_va_URL()
    {
        const string xssName = "<script>alert(\"xss\")</script>";
        const string url = "https://comink-mu.vercel.app/verify-email?userId=1&token=t\"o";

        var (_, html, _) = AuthEmailTemplates.BuildVerificationEmail(xssName, url, "vi");

        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;alert(&quot;xss&quot;)&lt;/script&gt;", html);
        Assert.Contains("token=t&quot;o", html);
    }
}
