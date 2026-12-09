// Cài đặt IEmailSender qua SMTP chuẩn .NET (Mailpit dev / Resend SMTP production).
using System.Net;
using System.Net.Mail;
using Comink.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Comink.Infrastructure.Email;

/// <summary>
/// Gửi email thông qua SMTP. Nếu chưa cấu hình <c>Email:Host</c> thì ghi log cảnh báo và bỏ qua an toàn.
/// </summary>
public class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Host))
        {
            _logger.LogWarning("Chưa cấu hình Email:Host — bỏ qua gửi email tới {Recipient} ({Subject})", message.To, message.Subject);
            return;
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.From, _options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true
        };
        mail.To.Add(message.To);

        if (!string.IsNullOrWhiteSpace(message.PlainTextBody))
        {
            mail.AlternateViews.Add(
                AlternateView.CreateAlternateViewFromString(message.PlainTextBody, null, "text/plain"));
        }

        // Bật SSL tự động nếu dùng cổng 587/465 hoặc có username/password mà chưa khai báo tường minh.
        var useSsl = _options.EnableSsl || _options.Port is 587 or 465;

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = useSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 15_000
        };

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            client.UseDefaultCredentials = false;
            client.Credentials = new NetworkCredential(_options.Username, _options.Password ?? string.Empty);
        }

        await client.SendMailAsync(mail, cancellationToken);
        _logger.LogInformation("Đã gửi email '{Subject}' tới {Recipient}", message.Subject, message.To);
    }
}
