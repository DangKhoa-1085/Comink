// Hợp đồng nghiệp vụ Album ảnh/video ([NC] mục 3.4).
using Comink.Application.Common;
using Comink.Application.Social.Dtos;

namespace Comink.Application.Social.Abstractions;

/// <summary>Quản lý album ảnh/video và kiểm tra quyền xem theo quan hệ bạn bè.</summary>
public interface IAlbumService
{
    /// <summary>Danh sách album của một người dùng, tự động lọc theo quyền xem.</summary>
    Task<OperationResult<IReadOnlyList<AlbumSummaryDto>>> GetUserAlbumsAsync(
        Guid viewerId,
        Guid targetUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Chi tiết một album kèm các ảnh/video; không đủ quyền xem trả <c>ALBUM_NOT_FOUND</c>.</summary>
    Task<OperationResult<AlbumDetailDto>> GetByIdAsync(
        Guid viewerId,
        Guid albumId,
        CancellationToken cancellationToken = default);

    /// <summary>Tạo album mới thuộc sở hữu người gọi.</summary>
    Task<OperationResult<AlbumSummaryDto>> CreateAsync(
        Guid currentUserId,
        CreateAlbumRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Cập nhật tiêu đề, mô tả, quyền xem hoặc ảnh bìa của album.</summary>
    Task<OperationResult<AlbumSummaryDto>> UpdateAsync(
        Guid currentUserId,
        Guid albumId,
        UpdateAlbumRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Xóa album của chính người gọi.</summary>
    Task<OperationResult<bool>> DeleteAsync(
        Guid currentUserId,
        Guid albumId,
        CancellationToken cancellationToken = default);

    /// <summary>Thêm một hoặc nhiều ảnh/video thuộc sở hữu người dùng vào album.</summary>
    Task<OperationResult<AlbumDetailDto>> AddItemsAsync(
        Guid currentUserId,
        Guid albumId,
        AddAlbumItemsRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Xóa một mục khỏi album (chỉ chủ album).</summary>
    Task<OperationResult<bool>> RemoveItemAsync(
        Guid currentUserId,
        Guid albumId,
        Guid mediaId,
        CancellationToken cancellationToken = default);
}
