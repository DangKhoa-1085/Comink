// Quy tắc nghiệp vụ cho tin nhắn (docs/05_api_contract.md mục 8.6).
namespace Comink.Domain.Messaging;

/// <summary>Giới hạn và quy tắc nội dung một tin nhắn.</summary>
public static class MessageRules
{
    /// <summary>Độ dài tối đa của nội dung — khớp CHECK constraint `char_length(content) <= 4000`.</summary>
    public const int MaxContentLength = 4000;

    /// <summary>Độ dài tối đa của phong bì JSON mã hóa đầu cuối (AES-GCM base64 + danh sách metadata tệp).</summary>
    public const int MaxEncryptedContentLength = 24_000;

    /// <summary>Số tệp đính kèm tối đa trong một tin.</summary>
    public const int MaxAttachments = 10;

    /// <summary>Tin phải có nội dung, hoặc có ít nhất một tệp đính kèm.</summary>
    public static bool HasPayload(string? content, int attachmentCount) =>
        !string.IsNullOrWhiteSpace(content) || attachmentCount > 0;

    /// <summary>Nội dung (nếu có) không được vượt quá <see cref="MaxContentLength"/>.</summary>
    public static bool IsContentLengthValid(string? content) =>
        IsContentLengthValid(content, isEncrypted: false);

    /// <summary>Kiểm tra độ dài nội dung theo chế độ thường hoặc mã hóa đầu cuối.</summary>
    public static bool IsContentLengthValid(string? content, bool isEncrypted) =>
        string.IsNullOrEmpty(content) ||
        content.Length <= (isEncrypted ? MaxEncryptedContentLength : MaxContentLength);

    /// <summary>Loại tin suy ra từ tệp đính kèm (CB chỉ có Text và Image; video/tệp là [NC]).</summary>
    public static Enums.MessageType ResolveType(int attachmentCount) =>
        attachmentCount > 0 ? Enums.MessageType.Image : Enums.MessageType.Text;

    /// <summary>Loại tin suy ra từ danh sách loại tài nguyên của tệp đính kèm (hỗ trợ Video và File).</summary>
    public static Enums.MessageType ResolveType(IReadOnlyCollection<Enums.MediaResourceType> attachmentTypes)
    {
        if (attachmentTypes.Count == 0)
        {
            return Enums.MessageType.Text;
        }

        if (attachmentTypes.Contains(Enums.MediaResourceType.Video))
        {
            return Enums.MessageType.Video;
        }

        if (attachmentTypes.Contains(Enums.MediaResourceType.File))
        {
            return Enums.MessageType.File;
        }

        return Enums.MessageType.Image;
    }
}
