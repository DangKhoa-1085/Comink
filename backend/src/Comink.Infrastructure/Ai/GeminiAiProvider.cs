// Cài đặt IAiProvider kết nối tới Google Gemini REST API (generativelanguage.googleapis.com).
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Comink.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Comink.Infrastructure.Ai;

/// <summary>
/// Gọi Google Gemini API (<c>/v1beta/models/{model}:generateContent</c>) bằng <c>x-goog-api-key</c>.
/// Tự động tìm model Flash khả dụng thay thế nếu model cấu hình trả 404. Không gắn API key lên URL hay log.
/// </summary>
public partial class GeminiAiProvider : IAiProvider
{
    public const string HttpClientName = "GeminiAi";
    private const string DefaultBaseUrl = "https://generativelanguage.googleapis.com";
    private const int MaxFallbackAttempts = 4;
    private const int MaxOverloadFallbackAttempts = 3;
    private const int PerAttemptTimeoutSeconds = 25;

    private static readonly string[] DefaultFallbackAliases =
    [
        "gemini-2.5-flash-lite",
        "gemini-flash-latest",
        "gemini-2.5-flash",
        "gemini-2.0-flash"
    ];

    private static readonly string[] ExcludedModelKeywords =
    [
        "tts",
        "image",
        "audio",
        "embedding",
        "live",
        "robotics",
        "computer-use",
        "customtools"
    ];

    private static readonly ConcurrentDictionary<string, string> ResolvedModelCache = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiProviderOptions _options;
    private readonly ILogger<GeminiAiProvider> _logger;

    public GeminiAiProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<AiProviderOptions> options,
        ILogger<GeminiAiProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public string ProviderName => string.IsNullOrWhiteSpace(_options.Provider) ? "Gemini" : _options.Provider.Trim();

    public string ModelName => string.IsNullOrWhiteSpace(_options.Model) ? "gemini-2.5-flash" : _options.Model.Trim();

    public bool IsConfigured => _options.IsConfigured;

    public async Task<string> ChatAsync(
        IEnumerable<AiChatMessage> messages,
        AiOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var result = await ChatWithUsageAsync(messages, options, cancellationToken);
        return result.Content;
    }

    public async Task<AiChatResult> ChatWithUsageAsync(
        IEnumerable<AiChatMessage> messages,
        AiOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("Gemini API key is not configured.");
        }

        var messageList = messages.ToList();
        var systemParts = messageList
            .Where(m => m.Role == AiRole.System && !string.IsNullOrWhiteSpace(m.Content))
            .Select(m => new GeminiPart(m.Content))
            .ToList();

        var contents = new List<GeminiContent>();
        foreach (var msg in messageList.Where(m => m.Role != AiRole.System))
        {
            var msgParts = new List<GeminiPart>();
            if (!string.IsNullOrWhiteSpace(msg.Content))
            {
                msgParts.Add(new GeminiPart(Text: msg.Content));
            }

            if (msg.Attachments is { Count: > 0 })
            {
                foreach (var att in msg.Attachments)
                {
                    msgParts.Add(new GeminiPart(
                        InlineData: new GeminiInlineData(att.MimeType, Convert.ToBase64String(att.Data))));
                }
            }

            if (msgParts.Count > 0)
            {
                contents.Add(new GeminiContent(
                    msg.Role == AiRole.Assistant ? "model" : "user",
                    msgParts));
            }
        }

        if (contents.Count == 0)
        {
            throw new ArgumentException("At least one user or assistant message is required.", nameof(messages));
        }

        var apiKey = _options.ApiKey!.Trim();
        var configuredModel = NormalizeModelName(ModelName);

        var useVertexExpress = !string.IsNullOrWhiteSpace(_options.BaseUrl) &&
            _options.BaseUrl.Contains("aiplatform.googleapis.com", StringComparison.OrdinalIgnoreCase);

        var baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? DefaultBaseUrl
            : _options.BaseUrl.Trim().TrimEnd('/');

        var cacheKey = BuildCacheKey(baseUrl, configuredModel, apiKey);
        var activeModel = !useVertexExpress && ResolvedModelCache.TryGetValue(cacheKey, out var cachedModel)
            ? cachedModel
            : configuredModel;

        var client = _httpClientFactory.CreateClient(HttpClientName);
        var result = await SendGenerateContentAsync(
            client,
            BuildGenerateEndpoint(baseUrl, activeModel, useVertexExpress),
            apiKey,
            BuildPayload(systemParts, contents, options, activeModel),
            cancellationToken);

        if (!result.IsSuccess && result.StatusCode == HttpStatusCode.NotFound && !useVertexExpress)
        {
            ResolvedModelCache.TryRemove(cacheKey, out _);
            var candidates = await DiscoverFallbackModelsAsync(
                client,
                baseUrl,
                apiKey,
                activeModel,
                configuredModel,
                cancellationToken);

            foreach (var candidate in candidates.Take(MaxFallbackAttempts))
            {
                var attempt = await SendGenerateContentAsync(
                    client,
                    BuildGenerateEndpoint(baseUrl, candidate, useVertexExpress: false),
                    apiKey,
                    BuildPayload(systemParts, contents, options, candidate),
                    cancellationToken);

                activeModel = candidate;
                result = attempt;

                if (attempt.IsSuccess)
                {
                    ResolvedModelCache[cacheKey] = candidate;
                    _logger.LogInformation(
                        "Model {ConfiguredModel} trả 404, đã tự động chuyển sang {ResolvedModel}",
                        configuredModel,
                        candidate);
                    break;
                }

                if (attempt.StatusCode != HttpStatusCode.NotFound)
                {
                    break;
                }
            }
        }

        if (!result.IsSuccess && result.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            await Task.Delay(400, cancellationToken);

            var primaryModel = activeModel;
            result = await SendGenerateContentAsync(
                client,
                BuildGenerateEndpoint(baseUrl, primaryModel, useVertexExpress),
                apiKey,
                BuildPayload(systemParts, contents, options, primaryModel),
                cancellationToken);

            if (!result.IsSuccess && result.StatusCode == HttpStatusCode.ServiceUnavailable && !useVertexExpress)
            {
                var candidates = await DiscoverFallbackModelsAsync(
                    client,
                    baseUrl,
                    apiKey,
                    primaryModel,
                    configuredModel,
                    cancellationToken);

                foreach (var candidate in candidates.Take(MaxOverloadFallbackAttempts))
                {
                    var attempt = await SendGenerateContentAsync(
                        client,
                        BuildGenerateEndpoint(baseUrl, candidate, useVertexExpress: false),
                        apiKey,
                        BuildPayload(systemParts, contents, options, candidate),
                        cancellationToken);

                    activeModel = candidate;
                    result = attempt;

                    if (attempt.IsSuccess)
                    {
                        _logger.LogInformation(
                            "Model {PrimaryModel} đang quá tải (503), đã tạm dùng {FallbackModel}",
                            primaryModel,
                            candidate);
                        break;
                    }

                    if (attempt.StatusCode != HttpStatusCode.ServiceUnavailable &&
                        attempt.StatusCode != HttpStatusCode.NotFound)
                    {
                        break;
                    }
                }
            }
        }

        if (!result.IsSuccess)
        {
            var snippet = result.Body.Length <= 400 ? result.Body : result.Body[..400];
            _logger.LogWarning(
                "Gemini API trả lỗi HTTP {StatusCode} cho model {Model}: {Body}",
                (int)result.StatusCode,
                activeModel,
                snippet);

            var detail = TryExtractErrorMessage(result.Body);
            var message = string.IsNullOrEmpty(detail)
                ? $"Gemini API request failed with status {(int)result.StatusCode} (model={activeModel})."
                : $"Gemini API request failed with status {(int)result.StatusCode} (model={activeModel}): {detail}";

            throw new HttpRequestException(
                message,
                inner: null,
                statusCode: result.StatusCode);
        }

        try
        {
            using var doc = JsonDocument.Parse(result.Body);
            var root = doc.RootElement;

            var text = ExtractResponseText(root);
            if (string.IsNullOrWhiteSpace(text))
            {
                _logger.LogWarning("Gemini API trả về nội dung rỗng cho model {Model}", activeModel);
                throw new HttpRequestException("Gemini API returned empty content.");
            }

            int? inputTokens = null;
            int? outputTokens = null;
            if (root.TryGetProperty("usageMetadata", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                if (usage.TryGetProperty("promptTokenCount", out var promptProp) && promptProp.TryGetInt32(out var p))
                {
                    inputTokens = p;
                }
                if (usage.TryGetProperty("candidatesTokenCount", out var candProp) && candProp.TryGetInt32(out var c))
                {
                    outputTokens = c;
                }
            }

            return new AiChatResult(text.Trim(), inputTokens, outputTokens);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Không phân tích được phản hồi JSON từ Gemini API");
            throw new HttpRequestException("Invalid JSON response from Gemini API.", ex);
        }
    }

    public async IAsyncEnumerable<string> ChatStreamAsync(
        IEnumerable<AiChatMessage> messages,
        AiOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var result = await ChatWithUsageAsync(messages, options, cancellationToken);
        yield return result.Content;
    }

    private static string ExtractResponseText(JsonElement root)
    {
        if (!root.TryGetProperty("candidates", out var candidates) ||
            candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() == 0)
        {
            return string.Empty;
        }

        var first = candidates[0];
        if (!first.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var segments = new List<string>();
        foreach (var part in parts.EnumerateArray())
        {
            // Bỏ qua phần suy nghĩ nội bộ ("thought": true) của các model reasoning như Gemini 2.5.
            if (part.TryGetProperty("thought", out var thoughtProp) &&
                thoughtProp.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            if (part.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
            {
                var segment = textProp.GetString();
                if (!string.IsNullOrEmpty(segment))
                {
                    segments.Add(segment);
                }
            }
        }

        return string.Join(string.Empty, segments);
    }

    private GeminiRequest BuildPayload(
        IReadOnlyList<GeminiPart> systemParts,
        IReadOnlyList<GeminiContent> contents,
        AiOptions? options,
        string targetModel)
    {
        var thinkingConfig = SupportsThinkingBudget(targetModel) && _options.ThinkingBudget.HasValue
            ? new GeminiThinkingConfig(_options.ThinkingBudget.Value)
            : null;

        GeminiGenerationConfig? generationConfig = options is null && thinkingConfig is null
            ? null
            : new GeminiGenerationConfig(options?.MaxTokens, options?.Temperature, thinkingConfig);

        return new GeminiRequest(
            SystemInstruction: systemParts.Count > 0 ? new GeminiSystemInstruction(systemParts) : null,
            Contents: contents,
            GenerationConfig: generationConfig);
    }

    private static bool SupportsThinkingBudget(string modelName) =>
        NormalizeModelName(modelName).StartsWith("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase);

    private static async Task<(HttpStatusCode StatusCode, bool IsSuccess, string Body)> SendGenerateContentAsync(
        HttpClient client,
        string endpoint,
        string apiKey,
        GeminiRequest payload,
        CancellationToken cancellationToken)
    {
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attemptCts.CancelAfter(TimeSpan.FromSeconds(PerAttemptTimeoutSeconds));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Add("x-goog-api-key", apiKey);
            request.Content = JsonContent.Create(payload, options: JsonOptions);

            using var response = await client.SendAsync(request, attemptCts.Token);
            var body = await response.Content.ReadAsStringAsync(attemptCts.Token);
            return (response.StatusCode, response.IsSuccessStatusCode, body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (
                HttpStatusCode.ServiceUnavailable,
                false,
                "{\"error\":{\"message\":\"Upstream Gemini request timed out.\"}}");
        }
    }

    private async Task<IReadOnlyList<string>> DiscoverFallbackModelsAsync(
        HttpClient client,
        string baseUrl,
        string apiKey,
        string failedModel,
        string configuredModel,
        CancellationToken cancellationToken)
    {
        var discovered = new List<string>();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/v1beta/models");
            request.Headers.Add("x-goog-api-key", apiKey);

            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var listJson = await response.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(listJson);
                if (doc.RootElement.TryGetProperty("models", out var models) &&
                    models.ValueKind == JsonValueKind.Array)
                {
                    foreach (var modelElement in models.EnumerateArray())
                    {
                        if (!SupportsGenerateContent(modelElement))
                        {
                            continue;
                        }

                        if (!modelElement.TryGetProperty("name", out var nameProp) ||
                            nameProp.ValueKind != JsonValueKind.String)
                        {
                            continue;
                        }

                        var name = NormalizeModelName(nameProp.GetString() ?? string.Empty);
                        if (IsEligibleFlashModel(name))
                        {
                            discovered.Add(name);
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogDebug(ex, "Không thể lấy danh sách model dự phòng từ /v1beta/models");
        }

        var ordered = discovered
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(ScoreFlashModel)
            .Concat(DefaultFallbackAliases)
            .Where(m => !string.Equals(m, failedModel, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(m, configuredModel, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return ordered;
    }

    private static bool SupportsGenerateContent(JsonElement modelElement)
    {
        if (!modelElement.TryGetProperty("supportedGenerationMethods", out var methods) ||
            methods.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var method in methods.EnumerateArray())
        {
            if (method.ValueKind == JsonValueKind.String &&
                string.Equals(method.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsEligibleFlashModel(string modelName)
    {
        if (string.IsNullOrWhiteSpace(modelName) ||
            !modelName.Contains("flash", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var excluded in ExcludedModelKeywords)
        {
            if (modelName.Contains(excluded, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static double ScoreFlashModel(string modelName)
    {
        if (string.Equals(modelName, "gemini-flash-latest", StringComparison.OrdinalIgnoreCase))
        {
            return 1000d;
        }

        double score = 0d;
        var match = VersionRegex().Match(modelName);
        if (match.Success && double.TryParse(
                match.Groups[1].Value,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var version))
        {
            score += version * 100d;
        }

        if (!modelName.Contains("lite", StringComparison.OrdinalIgnoreCase))
        {
            score += 10d;
        }

        if (!modelName.Contains("preview", StringComparison.OrdinalIgnoreCase) &&
            !modelName.Contains("-exp", StringComparison.OrdinalIgnoreCase))
        {
            score += 5d;
        }

        return score;
    }

    private static string BuildGenerateEndpoint(string baseUrl, string modelName, bool useVertexExpress)
    {
        var escapedModel = Uri.EscapeDataString(NormalizeModelName(modelName));
        return useVertexExpress
            ? $"{baseUrl}/v1/publishers/google/models/{escapedModel}:generateContent"
            : $"{baseUrl}/v1beta/models/{escapedModel}:generateContent";
    }

    private static string NormalizeModelName(string modelName)
    {
        var trimmed = modelName.Trim();
        return trimmed.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
            ? trimmed["models/".Length..]
            : trimmed;
    }

    private static string BuildCacheKey(string baseUrl, string configuredModel, string apiKey)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));
        return $"{baseUrl}|{configuredModel}|{hash[..16]}";
    }

    private static string? TryExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var errorObj) &&
                errorObj.ValueKind == JsonValueKind.Object &&
                errorObj.TryGetProperty("message", out var msgProp) &&
                msgProp.ValueKind == JsonValueKind.String)
            {
                var text = msgProp.GetString()?.Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (string.IsNullOrEmpty(text))
                {
                    return null;
                }

                return text.Length <= 200 ? text : text[..200];
            }
        }
        catch (JsonException)
        {
            // Bỏ qua nếu body không phải JSON.
        }

        return null;
    }

    [GeneratedRegex(@"gemini-(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();

    private sealed record GeminiInlineData(
        [property: JsonPropertyName("mimeType")] string MimeType,
        [property: JsonPropertyName("data")] string Data);

    private sealed record GeminiPart(
        [property: JsonPropertyName("text")] string? Text = null,
        [property: JsonPropertyName("inlineData")] GeminiInlineData? InlineData = null);

    private sealed record GeminiSystemInstruction(
        [property: JsonPropertyName("parts")] IReadOnlyList<GeminiPart> Parts);

    private sealed record GeminiContent(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("parts")] IReadOnlyList<GeminiPart> Parts);

    private sealed record GeminiThinkingConfig(
        [property: JsonPropertyName("thinkingBudget")] int ThinkingBudget);

    private sealed record GeminiGenerationConfig(
        [property: JsonPropertyName("maxOutputTokens")] int? MaxOutputTokens,
        [property: JsonPropertyName("temperature")] float? Temperature,
        [property: JsonPropertyName("thinkingConfig")] GeminiThinkingConfig? ThinkingConfig = null);

    private sealed record GeminiRequest(
        [property: JsonPropertyName("systemInstruction")] GeminiSystemInstruction? SystemInstruction,
        [property: JsonPropertyName("contents")] IReadOnlyList<GeminiContent> Contents,
        [property: JsonPropertyName("generationConfig")] GeminiGenerationConfig? GenerationConfig);
}
