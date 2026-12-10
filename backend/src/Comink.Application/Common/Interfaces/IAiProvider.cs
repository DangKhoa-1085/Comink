// Interface nhà cung cấp AI (Gemini, OpenAI, Claude, v.v.)
using System.Runtime.CompilerServices;

namespace Comink.Application.Common.Interfaces;

/// <summary>
/// Hợp đồng AI provider. Thiết kế để dễ switch giữa Gemini, OpenAI, Claude.
/// Khóa API chỉ nằm ở backend (Infrastructure), không bao giờ gửi xuống client.
/// </summary>
public interface IAiProvider
{
    /// <summary>Tên nhà cung cấp hiện tại (ví dụ: <c>Gemini</c>).</summary>
    string ProviderName => "Gemini";

    /// <summary>Tên mô hình đang cấu hình (ví dụ: <c>gemini-2.5-flash</c>).</summary>
    string ModelName => string.Empty;

    /// <summary><c>true</c> khi khóa API đã được cấu hình hợp lệ ở backend.</summary>
    bool IsConfigured => true;

    /// <summary>
    /// Gửi chat message và nhận phản hồi (non-streaming).
    /// </summary>
    Task<string> ChatAsync(
        IEnumerable<AiChatMessage> messages,
        AiOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gửi chat message và nhận phản hồi kèm thống kê token (nếu nhà cung cấp trả về).
    /// </summary>
    async Task<AiChatResult> ChatWithUsageAsync(
        IEnumerable<AiChatMessage> messages,
        AiOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var content = await ChatAsync(messages, options, cancellationToken);
        return new AiChatResult(content, null, null);
    }

    /// <summary>
    /// Gửi chat message và nhận phản hồi dạng streaming.
    /// </summary>
    IAsyncEnumerable<string> ChatStreamAsync(
        IEnumerable<AiChatMessage> messages,
        AiOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Kết quả phản hồi từ AI kèm số token đầu vào/đầu ra (tùy chọn).</summary>
public record AiChatResult(string Content, int? InputTokens, int? OutputTokens);

/// <summary>Tệp nhị phân đính kèm (ảnh hoặc PDF) gửi trực tiếp cho model đa phương thức.</summary>
public record AiInlineAttachment(string MimeType, byte[] Data);

/// <summary>
/// Một tin nhắn trong context AI.
/// </summary>
public record AiChatMessage(
    AiRole Role,
    string Content,
    IReadOnlyList<AiInlineAttachment>? Attachments = null);

/// <summary>
/// Vai trò trong hội thoại AI.
/// </summary>
public enum AiRole { User, Assistant, System }

/// <summary>
/// Tùy chọn cho AI request.
/// </summary>
public record AiOptions(
    int? MaxTokens = null,
    float? Temperature = null);
