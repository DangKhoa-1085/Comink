// Hợp đồng nghiệp vụ chặn người dùng (NC Bảo mật — docs/03_database_design.md mục 3.2).
using Comink.Application.Common;
using Comink.Application.Social.Dtos;

namespace Comink.Application.Social.Abstractions;

/// <summary>Chặn, bỏ chặn và xem danh sách tài khoản đã chặn.</summary>
public interface IBlockService
{
    /// <summary>
    /// Chặn <paramref name="targetUserId"/>; trong cùng transaction sẽ xóa quan hệ kết bạn và theo dõi 2 chiều.
    /// Tự chặn → <c>SOCIAL_CANNOT_BLOCK_SELF</c>; tài khoản không tồn tại hoặc là Admin → <c>NOT_FOUND</c>.
    /// </summary>
    Task<OperationResult<bool>> BlockAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Bỏ chặn một tài khoản (idempotent; không tự động kết bạn hay theo dõi lại).</summary>
    Task<OperationResult<bool>> UnblockAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Danh sách tài khoản hiện đang bị tôi chặn, phân trang con trỏ mới nhất trước.</summary>
    Task<OperationResult<PagedList<BlockedUserDto>>> GetBlockedAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);
}
