// Các loại cảm xúc bài viết (docs/03_database_design.md mục 3.2 — bảng `post_likes`).
namespace Comink.Domain.Enums;

/// <summary>Loại cảm xúc người dùng thả trên bài viết (lưu chuỗi trong DB).</summary>
public enum PostReactionType
{
    Like = 0,
    Love = 1,
    Haha = 2,
    Wow = 3,
    Sad = 4,
    Angry = 5
}
