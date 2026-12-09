// Cài đặt IEmailSender qua Resend HTTPS API (cổng 443, không bị chặn bởi Railway/cloud).
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Comink.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Comink.Infrastructure.Email;

/// <summary>
/// Gửi email thông qua Resend REST API (<c>POST /emails</c>).
/// Phù hợp cho môi trường cloud như Railway nơi kết nối SMTP ra ngoài thường bị giới hạn.
/// </summary>
public class ResendHttpEmailSender : IEmailSender
{
    public const string HttpClientName = "ResendEmail";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly EmailOptions _options;
    private readonly ILogger<ResendHttpEmailSender> _logger;

    public ResendHttpEmailSender(
        IHttpClientFactory httpClientFactory,
        IOptions<EmailOptions> options,
        ILogger<ResendHttpEmailSender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        // Chuẩn hóa địa chỉ người nhận về chữ thường vì chế độ test của Resend (onboarding@resend.dev)
        // so khớp phân biệt chữ hoa/thường và từ chối 403 nếu khác chữ hoa so với email tài khoản Resend.
        var normalizedTo = message.To.Trim().ToLowerInvariant();

        var apiKey = _options.EffectiveResendApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogWarning(
                "Chưa cấu hình Email:ResendApiKey — bỏ qua gửi email tới {Recipient} ({Subject})",
                normalizedTo,
                message.Subject);
            return;
        }

        var baseUrl = string.IsNullOrWhiteSpace(_options.ResendApiBaseUrl)
            ? "https://api.resend.com"
            : _options.ResendApiBaseUrl.Trim().TrimEnd('/');

        var fromHeader = FormatFromAddress(_options.From, _options.FromName);
        var payload = new ResendEmailRequest(
            fromHeader,
            [normalizedTo],
            message.Subject,
            message.HtmlBody,
            string.IsNullOrWhiteSpace(message.PlainTextBody) ? null : message.PlainTextBody);

        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(payload);

        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var snippet = body.Length <= 500 ? body : body[..500];
            _logger.LogWarning(
                "Resend API trả lỗi {StatusCode} khi gửi '{Subject}' tới {Recipient}: {ErrorBody}",
                (int)response.StatusCode,
                message.Subject,
                normalizedTo,
                snippet);
            throw new HttpRequestException(
                $"Resend email request failed with status code {(int)response.StatusCode}.",
                inner: null,
                statusCode: response.StatusCode);
        }

        _logger.LogInformation("Đã gửi email qua Resend API '{Subject}' tới {Recipient}", message.Subject, normalizedTo);
    }

    internal static string FormatFromAddress(string from, string? fromName)
    {
        var trimmedFrom = string.IsNullOrWhiteSpace(from) ? "onboarding@resend.dev" : from.Trim();
        if (trimmedFrom.Contains('<', StringComparison.Ordinal))
        {
            return trimmedFrom;
        }

        return string.IsNullOrWhiteSpace(fromName)
            ? trimmedFrom
            : $"{fromName.Trim()} <{trimmedFrom}>";
    }

    private sealed record ResendEmailRequest(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] IReadOnlyList<string> To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("html")] string Html,
        [property: JsonPropertyName("text"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Text);
}
