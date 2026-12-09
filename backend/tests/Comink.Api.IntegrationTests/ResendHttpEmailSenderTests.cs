// Unit test cho ResendHttpEmailSender và logic chọn kênh EmailOptions (không gọi mạng thật).
using System.Net;
using System.Text.Json;
using Comink.Application.Common.Interfaces;
using Comink.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class ResendHttpEmailSenderTests
{
    private sealed class RecordingHttpHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string?> RequestBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken));
            return responder(request, cancellationToken);
        }
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    [Fact]
    public async Task SendAsync_PostsJsonWithBearerKey_ToResendEmailsEndpoint()
    {
        var handler = new RecordingHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);
        var sender = new ResendHttpEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                ResendApiKey = "re_test_12345",
                From = "onboarding@resend.dev",
                FromName = "Comink"
            }),
            NullLogger<ResendHttpEmailSender>.Instance);

        await sender.SendAsync(new EmailMessage(
            "user@example.com",
            "Comink — Xác minh email",
            "<p>Xin chào</p>",
            "Xin chào"));

        var req = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://api.resend.com/emails", req.RequestUri?.ToString());
        Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
        Assert.Equal("re_test_12345", req.Headers.Authorization?.Parameter);

        using var doc = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.Equal("Comink <onboarding@resend.dev>", doc.RootElement.GetProperty("from").GetString());
        Assert.Equal("user@example.com", doc.RootElement.GetProperty("to")[0].GetString());
        Assert.Equal("Comink — Xác minh email", doc.RootElement.GetProperty("subject").GetString());
        Assert.Equal("<p>Xin chào</p>", doc.RootElement.GetProperty("html").GetString());
        Assert.Equal("Xin chào", doc.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task SendAsync_PreservesPreformattedFromHeader()
    {
        var handler = new RecordingHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);
        var sender = new ResendHttpEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                ResendApiKey = "re_test_12345",
                From = "Comink Team <hello@comink.app>",
                FromName = "Comink"
            }),
            NullLogger<ResendHttpEmailSender>.Instance);

        await sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>"));

        using var doc = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.Equal("Comink Team <hello@comink.app>", doc.RootElement.GetProperty("from").GetString());
        Assert.False(doc.RootElement.TryGetProperty("text", out _));
    }

    [Fact]
    public async Task SendAsync_ThrowsHttpRequestException_WhenResendReturnsError()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
            {
                Content = new StringContent("{\"message\":\"invalid domain\"}")
            });
        using var httpClient = new HttpClient(handler);
        var sender = new ResendHttpEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions { ResendApiKey = "re_test_12345" }),
            NullLogger<ResendHttpEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>")));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex.StatusCode);
    }

    [Fact]
    public async Task SendAsync_SkipsHttpCall_WhenApiKeyMissing()
    {
        var handler = new RecordingHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);
        var sender = new ResendHttpEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions { ResendApiKey = "" }),
            NullLogger<ResendHttpEmailSender>.Instance);

        await sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>"));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_NormalizesRecipientEmailToLowercase()
    {
        var handler = new RecordingHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);
        var sender = new ResendHttpEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                ResendApiKey = "re_test_12345",
                From = "onboarding@resend.dev",
                FromName = "Comink"
            }),
            NullLogger<ResendHttpEmailSender>.Instance);

        await sender.SendAsync(new EmailMessage(
            "  Tu0978156545@Gmail.COM  ",
            "Comink — Đặt lại mật khẩu",
            "<p>Test</p>"));

        using var doc = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.Equal("tu0978156545@gmail.com", doc.RootElement.GetProperty("to")[0].GetString());
    }

    [Fact]
    public void EmailOptions_UseResendHttp_DetectsDirectKeyAndLegacySmtpFallback()
    {
        var direct = new EmailOptions { ResendApiKey = "re_abc" };
        Assert.True(direct.UseResendHttp);
        Assert.Equal("re_abc", direct.EffectiveResendApiKey);

        var legacySmtp = new EmailOptions { Host = "smtp.resend.com", Password = "re_legacy_key" };
        Assert.True(legacySmtp.UseResendHttp);
        Assert.Equal("re_legacy_key", legacySmtp.EffectiveResendApiKey);

        var forcedSmtp = new EmailOptions { Provider = "Smtp", ResendApiKey = "re_abc", Host = "localhost" };
        Assert.False(forcedSmtp.UseResendHttp);

        var mailpit = new EmailOptions { Host = "localhost", Port = 1025 };
        Assert.False(mailpit.UseResendHttp);
    }
}
