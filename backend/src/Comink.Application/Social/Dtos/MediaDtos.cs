// DTO và giới hạn của nhóm media (docs/05_api_contract.md mục 7.6).
namespace Comink.Application.Social.Dtos;

/// <summary>Yêu cầu lấy thông tin upload.</summary>
public record MediaSignatureRequest(string Context, string? ResourceType);

/// <summary>Thông tin client cần để tải tệp lên (Cloudinary: chữ ký; Local: endpoint backend).</summary>
public record MediaSignatureDto(
    string Provider,
    string UploadUrl,
    string Signature,
    string ApiKey,
    string CloudName,
    long Timestamp,
    string UploadPreset,
    string Folder);

/// <summary>Kết quả tải tệp lên đĩa cục bộ (chỉ khi dev).</summary>
public record LocalUploadResultDto(
    string Provider,
    string ProviderPublicId,
    string Url,
    string MimeType,
    long SizeBytes,
    string? ThumbnailUrl = null,
    string? OriginalFilename = null,
    string ResourceType = "Image");

/// <summary>Đăng ký tài sản media sau khi đã tải lên nơi lưu trữ.</summary>
public record RegisterMediaRequest(
    string ProviderPublicId,
    string Url,
    string? ThumbnailUrl,
    string MimeType,
    long SizeBytes,
    int? Width,
    int? Height,
    string Context,
    string? OriginalFilename = null,
    decimal? DurationSeconds = null,
    bool IsEncrypted = false,
    string? ResourceType = null);

/// <summary>Tài sản media trả về cho client.</summary>
public record MediaAssetDto(
    Guid Id,
    string Url,
    string? ThumbnailUrl,
    int? Width,
    int? Height,
    string ResourceType = "Image",
    string? MimeType = null,
    string? OriginalFilename = null,
    long SizeBytes = 0,
    decimal? DurationSeconds = null,
    bool IsEncrypted = false);

/// <summary>Một tệp trong kho tệp cá nhân của người dùng (NC 3.4).</summary>
public record MyMediaItemDto(
    Guid Id,
    string Url,
    string? ThumbnailUrl,
    string ResourceType,
    string MimeType,
    string? OriginalFilename,
    long SizeBytes,
    int? Width,
    int? Height,
    decimal? DurationSeconds,
    string Context,
    DateTimeOffset CreatedAt,
    bool IsEncrypted = false);

/// <summary>Thống kê dung lượng lưu trữ media của người dùng (hạn mức 2 GB).</summary>
public record MediaUsageDto(
    long TotalBytes,
    long MaxBytes,
    long ImageBytes,
    long VideoBytes,
    long FileBytes,
    int TotalCount);

/// <summary>Giới hạn media (kiểm tra ở cả client và server — AGENTS.md mục 8.5).</summary>
public static class MediaLimits
{
    /// <summary>Dung lượng tối đa của một ảnh (5 MB).</summary>
    public const long MaxImageBytes = 5L * 1024 * 1024;

    /// <summary>Dung lượng tối đa của một video (250 MB).</summary>
    public const long MaxVideoBytes = 250L * 1024 * 1024;

    /// <summary>Dung lượng tối đa của một tệp tài liệu (100 MB).</summary>
    public const long MaxFileBytes = 100L * 1024 * 1024;

    /// <summary>Tổng hạn mức lưu trữ cho mỗi người dùng (2 GB).</summary>
    public const long MaxUserStorageBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>Đuôi tệp và MIME cho tệp đính kèm đã mã hóa đầu cuối trong tin nhắn.</summary>
    public const string EncryptedBlobExtension = ".cenc";
    public const string EncryptedBlobMimeType = "application/octet-stream";

    public static bool IsEncryptedBlob(string? mimeType, string? fileName)
    {
        var ext = string.IsNullOrWhiteSpace(fileName) ? string.Empty : Path.GetExtension(fileName.Trim());
        var normalized = mimeType?.Split(';', 2)[0].Trim().ToLowerInvariant() ?? string.Empty;
        return string.Equals(ext, EncryptedBlobExtension, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(normalized, "application/x-comink-encrypted", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Định dạng ảnh được phép.</summary>
    public static readonly string[] AllowedImageMimeTypes =
        ["image/jpeg", "image/png", "image/webp", "image/gif"];

    /// <summary>Định dạng video được phép (bảng tin, tin nhắn, album).</summary>
    public static readonly string[] AllowedVideoMimeTypes =
        ["video/mp4", "video/webm", "video/quicktime"];

    /// <summary>Định dạng tài liệu được phép (chỉ dùng trong tin nhắn).</summary>
    public static readonly string[] AllowedFileMimeTypes =
    [
        "application/pdf",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.ms-powerpoint",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "text/plain",
        "application/zip",
        "application/x-zip-compressed"
    ];

    /// <summary>Ngữ cảnh tải lên hợp lệ.</summary>
    public static readonly string[] AllowedContexts = ["Post", "Message", "Avatar", "Cover", "Album", "Locket"];

    private static readonly Dictionary<string, string> ExtensionMimeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".mp4"] = "video/mp4",
        [".webm"] = "video/webm",
        [".mov"] = "video/quicktime",
        [".pdf"] = "application/pdf",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".ppt"] = "application/vnd.ms-powerpoint",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".txt"] = "text/plain",
        [".zip"] = "application/zip"
    };

    /// <summary>Tệp có phải ảnh được phép không.</summary>
    public static bool IsAllowedImage(string? mimeType) =>
        mimeType is not null && AllowedImageMimeTypes.Contains(mimeType, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Chuẩn hóa MIME type (cắt tham số sau <c>;</c>, ánh xạ alias Windows/trình duyệt và
    /// suy luận từ phần mở rộng khi trình duyệt gửi <c>application/octet-stream</c> hoặc để rỗng).
    /// </summary>
    public static string NormalizeMimeType(string? mimeType, string? fileName = null)
    {
        var raw = mimeType?.Split(';', 2)[0].Trim().ToLowerInvariant() ?? string.Empty;
        var canonical = raw switch
        {
            "application/x-pdf" => "application/pdf",
            "application/x-zip" or "application/x-zip-compressed" => "application/zip",
            "image/jpg" => "image/jpeg",
            "video/mp4v-es" => "video/mp4",
            _ => raw
        };

        if (IsDirectAllowedMime(canonical))
        {
            return canonical;
        }

        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var ext = Path.GetExtension(fileName.Trim());
            if (!string.IsNullOrEmpty(ext) && ExtensionMimeMap.TryGetValue(ext, out var mapped) &&
                ShouldFallbackToExtension(canonical))
            {
                return mapped;
            }
        }

        return canonical;
    }

    /// <summary>Xác định loại tài nguyên (<c>Image</c>, <c>Video</c>, <c>File</c>) từ MIME type (có fallback tên tệp).</summary>
    public static string? ResolveResourceType(string? mimeType, string? fileName = null)
    {
        var normalized = NormalizeMimeType(mimeType, fileName);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        if (AllowedImageMimeTypes.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return "Image";
        }

        if (AllowedVideoMimeTypes.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return "Video";
        }

        if (AllowedFileMimeTypes.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return "File";
        }

        return null;
    }

    private static bool IsDirectAllowedMime(string mime) =>
        !string.IsNullOrEmpty(mime) &&
        (AllowedImageMimeTypes.Contains(mime, StringComparer.OrdinalIgnoreCase) ||
         AllowedVideoMimeTypes.Contains(mime, StringComparer.OrdinalIgnoreCase) ||
         AllowedFileMimeTypes.Contains(mime, StringComparer.OrdinalIgnoreCase));

    private static bool ShouldFallbackToExtension(string mime) =>
        string.IsNullOrEmpty(mime) ||
        mime == "application/octet-stream" ||
        mime.Contains("wps", StringComparison.Ordinal) ||
        mime.Contains("word", StringComparison.Ordinal) ||
        mime.Contains("excel", StringComparison.Ordinal) ||
        mime.Contains("powerpoint", StringComparison.Ordinal) ||
        mime.Contains("pdf", StringComparison.Ordinal) ||
        mime.Contains("zip", StringComparison.Ordinal);

    /// <summary>
    /// Kiểm tra loại tài nguyên có được phép trong ngữ cảnh hay không:
    /// Bảng tin &amp; Album chỉ nhận Ảnh/Video; Tin nhắn nhận Ảnh/Video/Tệp; Avatar/Cover/Locket chỉ nhận Ảnh.
    /// </summary>
    public static bool IsAllowedForContext(string? context, string? resourceType) => context switch
    {
        "Message" => resourceType is "Image" or "Video" or "File",
        "Post" or "Album" => resourceType is "Image" or "Video",
        "Avatar" or "Cover" or "Locket" => resourceType == "Image",
        _ => false
    };

    /// <summary>Dung lượng tối đa cho phép theo từng loại tài nguyên.</summary>
    public static long MaxBytesForResourceType(string? resourceType) => resourceType switch
    {
        "Image" => MaxImageBytes,
        "Video" => MaxVideoBytes,
        "File" => MaxFileBytes,
        _ => MaxImageBytes
    };
}
