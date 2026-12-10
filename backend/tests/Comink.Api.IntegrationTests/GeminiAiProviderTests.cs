// Unit test cho GeminiAiProvider và AiProviderOptions (mock HttpMessageHandler, không gọi Internet).
using System.Net;
using System.Text.Json;
using Comink.Application.Common.Interfaces;
using Comink.Infrastructure.Ai;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class GeminiAiProviderTests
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
    public async Task ChatWithUsageAsync_Gui_x_goog_api_key_header_va_doc_text_token()
    {
        const string geminiResponseJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [{ "text": "Xin chào từ Gemini!" }]
              }
            }
          ],
          "usageMetadata": {
            "promptTokenCount": 24,
            "candidatesTokenCount": 12
          }
        }
        """;

        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(geminiResponseJson) });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AIzaTestFakeKey123",
                Model = "gemini-2.5-flash"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        var result = await provider.ChatWithUsageAsync(
            [
                new AiChatMessage(AiRole.System, "Hãy trả lời ngắn gọn."),
                new AiChatMessage(AiRole.User, "Xin chào"),
                new AiChatMessage(AiRole.Assistant, "Chào bạn"),
                new AiChatMessage(AiRole.User, "Hôm nay thế nào?")
            ],
            new AiOptions(MaxTokens: 300, Temperature: 0.5f));

        Assert.Equal("Xin chào từ Gemini!", result.Content);
        Assert.Equal(24, result.InputTokens);
        Assert.Equal(12, result.OutputTokens);

        var req = Assert.Single(handler.Requests);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent", req.RequestUri?.ToString());
        Assert.True(req.Headers.TryGetValues("x-goog-api-key", out var keys));
        Assert.Equal("AIzaTestFakeKey123", Assert.Single(keys));
        Assert.DoesNotContain("AIzaTestFakeKey123", req.RequestUri!.ToString());

        using var doc = JsonDocument.Parse(handler.RequestBodies[0]!);
        Assert.Equal("Hãy trả lời ngắn gọn.", doc.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        var contents = doc.RootElement.GetProperty("contents");
        Assert.Equal(3, contents.GetArrayLength());
        Assert.Equal("user", contents[0].GetProperty("role").GetString());
        Assert.Equal("model", contents[1].GetProperty("role").GetString());
    }

    [Fact]
    public async Task ChatWithUsageAsync_Nem_InvalidOperationException_khi_thieu_ApiKey()
    {
        var handler = new RecordingHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions { ApiKey = "your_gemini_api_key" }),
            NullLogger<GeminiAiProvider>.Instance);

        Assert.False(provider.IsConfigured);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Hi")]));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ChatWithUsageAsync_Nem_HttpRequestException_khi_Gemini_tra_loi_HTTP()
    {
        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("{\"error\":{\"message\":\"quota exceeded\"}}")
            });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions { ApiKey = "AIzaValidLookingKey" }),
            NullLogger<GeminiAiProvider>.Instance);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Hi")]));

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
    }

    [Fact]
    public async Task ChatWithUsageAsync_Dung_generativelanguage_cho_key_AQ_va_bo_thought_part_va_tien_to_models()
    {
        const string geminiResponseJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [
                  { "thought": true, "text": "Suy nghĩ nội bộ không nên trả về" },
                  { "text": "Phản hồi chính thức từ Gemini!" }
                ]
              }
            }
          ],
          "usageMetadata": {
            "promptTokenCount": 15,
            "candidatesTokenCount": 9
          }
        }
        """;

        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(geminiResponseJson) });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AQ.FakeAiStudioKey123",
                Model = "models/gemini-2.5-flash"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        var result = await provider.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Chào Gemini")]);

        Assert.Equal("Phản hồi chính thức từ Gemini!", result.Content);
        Assert.Equal(15, result.InputTokens);
        Assert.Equal(9, result.OutputTokens);

        var req = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent",
            req.RequestUri?.ToString());
        Assert.True(req.Headers.TryGetValues("x-goog-api-key", out var keys));
        Assert.Equal("AQ.FakeAiStudioKey123", Assert.Single(keys));
    }

    [Fact]
    public async Task ChatWithUsageAsync_Dung_Vertex_Express_khi_cau_hinh_BaseUrl_aiplatform()
    {
        const string vertexResponseJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [{ "text": "Vertex response" }]
              }
            }
          ]
        }
        """;

        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vertexResponseJson) });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AQ.VertexKey123",
                BaseUrl = "https://aiplatform.googleapis.com",
                Model = "gemini-2.5-flash"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        var result = await provider.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Hi")]);

        Assert.Equal("Vertex response", result.Content);
        var req = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://aiplatform.googleapis.com/v1/publishers/google/models/gemini-2.5-flash:generateContent",
            req.RequestUri?.ToString());
    }

    [Fact]
    public async Task ChatWithUsageAsync_Tu_dong_tim_model_kha_dung_khi_model_mac_dinh_tra_404()
    {
        const string modelsListJson = """
        {
          "models": [
            { "name": "models/gemini-2.5-flash-tts", "supportedGenerationMethods": ["generateContent"] },
            { "name": "models/gemini-2.0-flash", "supportedGenerationMethods": ["generateContent"] },
            { "name": "models/gemini-3.5-flash", "supportedGenerationMethods": ["generateContent"] }
          ]
        }
        """;

        const string successJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [{ "text": "Trả lời từ model dự phòng!" }]
              }
            }
          ]
        }
        """;

        var handler = new RecordingHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("/v1beta/models", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(modelsListJson) };
            }

            if (url.Contains("/models/gemini-2.5-flash:", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    Content = new StringContent("{\"error\":{\"message\":\"models/gemini-2.5-flash is not found\"}}")
                };
            }

            if (url.Contains("/models/gemini-3.5-flash:", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(successJson) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AQ.FallbackTestUniqueKey",
                Model = "gemini-2.5-flash"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        var result = await provider.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Xin chào")]);

        Assert.Equal("Trả lời từ model dự phòng!", result.Content);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains("/models/gemini-2.5-flash:generateContent", handler.Requests[0].RequestUri!.ToString());
        Assert.EndsWith("/v1beta/models", handler.Requests[1].RequestUri!.ToString());
        Assert.Contains("/models/gemini-3.5-flash:generateContent", handler.Requests[2].RequestUri!.ToString());
    }

    [Fact]
    public async Task ChatWithUsageAsync_Serialize_inlineData_cho_tep_anh_hoac_PDF()
    {
        const string okJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [{ "text": "Đã đọc xong tệp ảnh." }]
              }
            }
          ]
        }
        """;

        var handler = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(okJson) });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions { ApiKey = "AQ.AttachmentTestKey" }),
            NullLogger<GeminiAiProvider>.Instance);

        var sampleBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        var result = await provider.ChatWithUsageAsync([
            new AiChatMessage(
                AiRole.User,
                "Phân tích ảnh này",
                [new AiInlineAttachment("image/png", sampleBytes)])
        ]);

        Assert.Equal("Đã đọc xong tệp ảnh.", result.Content);
        using var doc = JsonDocument.Parse(handler.RequestBodies[0]!);
        var parts = doc.RootElement.GetProperty("contents")[0].GetProperty("parts");
        Assert.Equal(2, parts.GetArrayLength());
        Assert.Equal("Phân tích ảnh này", parts[0].GetProperty("text").GetString());
        Assert.Equal("image/png", parts[1].GetProperty("inlineData").GetProperty("mimeType").GetString());
        Assert.Equal(Convert.ToBase64String(sampleBytes), parts[1].GetProperty("inlineData").GetProperty("data").GetString());
    }

    [Fact]
    public async Task ChatWithUsageAsync_Tu_dong_thu_lai_va_fallback_khi_model_qua_tai_503()
    {
        const string modelsListJson = """
        {
          "models": [
            { "name": "models/gemini-2.5-flash-lite", "supportedGenerationMethods": ["generateContent"] },
            { "name": "models/gemini-2.5-flash", "supportedGenerationMethods": ["generateContent"] }
          ]
        }
        """;

        const string okJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [{ "text": "Phản hồi từ model dự phòng khi 503!" }]
              }
            }
          ]
        }
        """;

        var handler = new RecordingHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("/v1beta/models", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(modelsListJson) };
            }

            if (url.Contains("/models/gemini-2.5-flash-lite:", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("{\"error\":{\"message\":\"This model is currently experiencing high demand.\"}}")
                };
            }

            if (url.Contains("/models/gemini-2.5-flash:", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(okJson) };
            }

            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        using var httpClient = new HttpClient(handler);

        var provider = new GeminiAiProvider(
            new StubHttpClientFactory(httpClient),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AQ.Overload503TestKey",
                Model = "gemini-2.5-flash-lite"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        var result = await provider.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Xin chào")]);

        Assert.Equal("Phản hồi từ model dự phòng khi 503!", result.Content);
        Assert.Equal(4, handler.Requests.Count);
        Assert.Contains("/models/gemini-2.5-flash-lite:generateContent", handler.Requests[0].RequestUri!.ToString());
        Assert.Contains("/models/gemini-2.5-flash-lite:generateContent", handler.Requests[1].RequestUri!.ToString());
        Assert.EndsWith("/v1beta/models", handler.Requests[2].RequestUri!.ToString());
        Assert.Contains("/models/gemini-2.5-flash:generateContent", handler.Requests[3].RequestUri!.ToString());
    }

    [Fact]
    public async Task ChatWithUsageAsync_Tat_thinkingBudget_cho_gemini_2_5_flash_va_bo_qua_voi_2_0_flash()
    {
        const string okJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [{ "text": "OK" }]
              }
            }
          ]
        }
        """;

        var handler25 = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(okJson) });
        using var client25 = new HttpClient(handler25);

        var provider25 = new GeminiAiProvider(
            new StubHttpClientFactory(client25),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AQ.ThinkingTest25",
                Model = "gemini-2.5-flash"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        await provider25.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Hi")]);

        using var doc25 = JsonDocument.Parse(handler25.RequestBodies[0]!);
        Assert.Equal(
            0,
            doc25.RootElement.GetProperty("generationConfig").GetProperty("thinkingConfig").GetProperty("thinkingBudget").GetInt32());

        var handler20 = new RecordingHttpHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(okJson) });
        using var client20 = new HttpClient(handler20);

        var provider20 = new GeminiAiProvider(
            new StubHttpClientFactory(client20),
            Options.Create(new AiProviderOptions
            {
                ApiKey = "AQ.ThinkingTest20",
                Model = "gemini-2.0-flash"
            }),
            NullLogger<GeminiAiProvider>.Instance);

        await provider20.ChatWithUsageAsync([new AiChatMessage(AiRole.User, "Hi")]);

        using var doc20 = JsonDocument.Parse(handler20.RequestBodies[0]!);
        Assert.False(doc20.RootElement.TryGetProperty("generationConfig", out _));
    }
}
