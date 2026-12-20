// Quy tắc parse và kiểm tra loại cảm xúc bài viết.
using Comink.Domain.Enums;

namespace Comink.Domain.Social;

/// <summary>Kiểm tra và chuẩn hóa chuỗi <see cref="PostReactionType"/> từ API.</summary>
public static class PostReactionRules
{
    /// <summary>Danh sách giá trị cảm xúc hợp lệ theo thứ tự hiển thị chuẩn.</summary>
    public static readonly string[] AllowedTypes = ["Like", "Love", "Haha", "Wow", "Sad", "Angry"];

    /// <summary>
    /// Parse nghiêm ngặt chuỗi cảm xúc (không chấp nhận rỗng, số nguyên hoặc giá trị ngoài danh sách).
    /// </summary>
    public static bool TryParseStrict(string? raw, out PostReactionType type)
    {
        type = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        // Khớp trực tiếp danh sách AllowedTypes để tránh Enum.TryParse chấp nhận chuỗi dạng "Like,Love" hoặc số.
        if (!AllowedTypes.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out type) && Enum.IsDefined(type);
    }

    /// <summary>
    /// Parse loại cảm xúc; nếu bỏ trống/null thì mặc định là <see cref="PostReactionType.Like"/>
    /// để tương thích ngược với client cũ gọi <c>POST /api/posts/{id}/likes</c> không kèm body.
    /// </summary>
    public static bool TryParseOrDefault(string? raw, out PostReactionType type)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            type = PostReactionType.Like;
            return true;
        }

        return TryParseStrict(raw, out type);
    }
}
