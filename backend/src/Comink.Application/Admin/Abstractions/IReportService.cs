// Giao diện gửi báo cáo vi phạm dành cho người dùng đã đăng nhập.
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;

namespace Comink.Application.Admin.Abstractions;

/// <summary>Cho phép người dùng báo cáo bài viết, bình luận, tin nhắn hoặc tài khoản vi phạm.</summary>
public interface IReportService
{
    Task<OperationResult<AdminReportItemDto>> CreateReportAsync(
        Guid reporterId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default);
}
