// Unit test cho AppsScriptEmailSender và logic ưu tiên chọn kênh trong EmailOptions (không gọi mạng thật).
using System.Net;
using System.Text.Json;
using Comink.Application.Common.Interfaces;
using Comink.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class AppsScriptEmailSenderTests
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
    public async Task SendAsync_PostsNormalizedPayload_AndSucceedsOnOkJson()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"ok\":true}")
            });
        using var httpClient = new HttpClient(handler);
        var sender = new AppsScriptEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                AppsScriptUrl = "https://script.google.com/macros/s/test-deploy-id/exec",
                AppsScriptSecret = "super-secret-token",
                FromName = "Comink"
            }),
            NullLogger<AppsScriptEmailSender>.Instance);

        await sender.SendAsync(new EmailMessage(
            "  User@Example.COM ",
            "Comink — Xác minh email",
            "<p>Xin chào</p>",
            "Xin chào"));

        var req = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://script.google.com/macros/s/test-deploy-id/exec", req.RequestUri?.ToString());

        using var doc = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.Equal("super-secret-token", doc.RootElement.GetProperty("secret").GetString());
        Assert.Equal("user@example.com", doc.RootElement.GetProperty("to").GetString());
        Assert.Equal("Comink — Xác minh email", doc.RootElement.GetProperty("subject").GetString());
        Assert.Equal("<p>Xin chào</p>", doc.RootElement.GetProperty("html").GetString());
        Assert.Equal("Xin chào", doc.RootElement.GetProperty("text").GetString());
        Assert.Equal("Comink", doc.RootElement.GetProperty("fromName").GetString());
    }

    [Fact]
    public async Task SendAsync_ThrowsHttpRequestException_WhenScriptReturnsOkFalse()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"ok\":false,\"error\":\"unauthorized\"}")
            });
        using var httpClient = new HttpClient(handler);
        var sender = new AppsScriptEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                AppsScriptUrl = "https://script.google.com/macros/s/test-deploy-id/exec",
                AppsScriptSecret = "wrong-secret"
            }),
            NullLogger<AppsScriptEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>")));

        Assert.Contains("unauthorized", ex.Message);
    }

    [Fact]
    public async Task SendAsync_ThrowsHttpRequestException_WhenScriptReturnsHtmlInsteadOfJson()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body>Sign in to Google</body></html>")
            });
        using var httpClient = new HttpClient(handler);
        var sender = new AppsScriptEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                AppsScriptUrl = "https://script.google.com/macros/s/test-deploy-id/exec"
            }),
            NullLogger<AppsScriptEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>")));

        Assert.Contains("non-JSON", ex.Message);
    }

    [Fact]
    public async Task SendAsync_ThrowsHttpRequestException_WhenHttpStatusIsError()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var sender = new AppsScriptEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions
            {
                AppsScriptUrl = "https://script.google.com/macros/s/test-deploy-id/exec"
            }),
            NullLogger<AppsScriptEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>")));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
    }

    [Fact]
    public async Task SendAsync_SkipsHttpCall_WhenUrlMissing()
    {
        var handler = new RecordingHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);
        var sender = new AppsScriptEmailSender(
            new StubHttpClientFactory(httpClient),
            Options.Create(new EmailOptions { AppsScriptUrl = "" }),
            NullLogger<AppsScriptEmailSender>.Instance);

        await sender.SendAsync(new EmailMessage("u@example.com", "Test", "<p>Hi</p>"));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void EmailOptions_UseAppsScript_PriorityAndProviderOverrides()
    {
        var appsScriptConfigured = new EmailOptions
        {
            AppsScriptUrl = "https://script.google.com/macros/s/abc/exec",
            ResendApiKey = "re_abc"
        };
        Assert.True(appsScriptConfigured.UseAppsScript);

        var forcedResend = new EmailOptions
        {
            Provider = "Resend",
            AppsScriptUrl = "https://script.google.com/macros/s/abc/exec",
            ResendApiKey = "re_abc"
        };
        Assert.False(forcedResend.UseAppsScript);
        Assert.True(forcedResend.UseResendHttp);

        var forcedSmtp = new EmailOptions
        {
            Provider = "Smtp",
            AppsScriptUrl = "https://script.google.com/macros/s/abc/exec",
            ResendApiKey = "re_abc",
            Host = "localhost"
        };
        Assert.False(forcedSmtp.UseAppsScript);
        Assert.False(forcedSmtp.UseResendHttp);
    }
}
