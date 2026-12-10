// Cài đặt IEmailSender qua Google Apps Script Web App (HTTPS cổng 443, gửi bằng Gmail của chủ script).
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Comink.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Comink.Infrastructure.Email;

/// <summary>
/// Gửi email thông qua Google Apps Script Web App (<c>POST .../exec</c>).
/// Phù hợp để gửi tới mọi email người dùng mà chưa cần cấu hình tên miền riêng.
/// </summary>
public class AppsScriptEmailSender : IEmailSender
{
    public const string HttpClientName = "AppsScriptEmail";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly EmailOptions _options;
    private readonly ILogger<AppsScriptEmailSender> _logger;

    public AppsScriptEmailSender(
        IHttpClientFactory httpClientFactory,
        IOptions<EmailOptions> options,
        ILogger<AppsScriptEmailSender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var normalizedTo = message.To.Trim().ToLowerInvariant();
        var url = _options.AppsScriptUrl?.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            _logger.LogWarning(
                "Chưa cấu hình Email:AppsScriptUrl — bỏ qua gửi email tới {Recipient} ({Subject})",
                normalizedTo,
                message.Subject);
            return;
        }

        var fromName = string.IsNullOrWhiteSpace(_options.FromName)
            ? "Comink"
            : _options.FromName.Trim();

        var payload = new AppsScriptEmailRequest(
            _options.AppsScriptSecret?.Trim() ?? string.Empty,
            normalizedTo,
            message.Subject,
            message.HtmlBody,
            string.IsNullOrWhiteSpace(message.PlainTextBody) ? null : message.PlainTextBody,
            fromName);

        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.PostAsJsonAsync(url, payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Google Apps Script trả lỗi HTTP {StatusCode} khi gửi '{Subject}' tới {Recipient}",
                (int)response.StatusCode,
                message.Subject,
                normalizedTo);
            throw new HttpRequestException(
                $"Google Apps Script email request failed with status code {(int)response.StatusCode}.",
                inner: null,
                statusCode: response.StatusCode);
        }

        // Google Apps Script khi cấu hình sai quyền truy cập (không chọn Anyone) sẽ redirect sang trang HTML đăng nhập Google.
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("ok", out var okProp) ||
                okProp.ValueKind != JsonValueKind.True)
            {
                var errorDetail = root.ValueKind == JsonValueKind.Object &&
                                  root.TryGetProperty("error", out var errProp) &&
                                  errProp.ValueKind == JsonValueKind.String
                    ? errProp.GetString()
                    : "unknown_error";

                _logger.LogWarning(
                    "Google Apps Script từ chối gửi '{Subject}' tới {Recipient}: {Error}",
                    message.Subject,
                    normalizedTo,
                    errorDetail);

                throw new HttpRequestException(
                    $"Google Apps Script returned error: {errorDetail}",
                    inner: null,
                    statusCode: response.StatusCode);
            }
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(
                ex,
                "Phản hồi từ Google Apps Script không phải JSON hợp lệ khi gửi '{Subject}' tới {Recipient} (kiểm tra lại quyền Deploy Web App = Anyone)",
                message.Subject,
                normalizedTo);
            throw new HttpRequestException(
                "Google Apps Script returned a non-JSON response. Verify Web App deployment access is set to Anyone.",
                ex,
                response.StatusCode);
        }

        _logger.LogInformation(
            "Đã gửi email qua Google Apps Script '{Subject}' tới {Recipient}",
            message.Subject,
            normalizedTo);
    }

    private sealed record AppsScriptEmailRequest(
        [property: JsonPropertyName("secret")] string Secret,
        [property: JsonPropertyName("to")] string To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("html")] string Html,
        [property: JsonPropertyName("text"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Text,
        [property: JsonPropertyName("fromName")] string FromName);
}
