// Endpoint quản trị — /api/admin (docs/05_api_contract.md mục 4).
// Giai đoạn 1 & 5: tài khoản. Giai đoạn 7 (Đợt 2): Dashboard, nội dung, báo cáo, nhật ký, kiểm duyệt.
using System.Security.Claims;
using System.Text.Json;
using Comink.Api.Common;
using Comink.Application.Admin.Abstractions;
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;
using Comink.Application.Identity.Abstractions;
using Comink.Domain.Enums;
using FluentValidation;

namespace Comink.Api.Endpoints;

/// <summary>Một dòng trong danh sách tài khoản của trang quản trị.</summary>
public record AdminUserSummary(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    string AccountStatus,
    string? LockedReason,
    DateTimeOffset? LockedAt,
    DateTimeOffset CreatedAt);

/// <summary>Đăng ký nhóm endpoint quản trị (chỉ role Admin).</summary>
public static class AdminEndpoints
{
    private const int DefaultLimit = 20;
    private const int MaxLimit = 50;

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin")
            .WithTags("Admin")
            .RequireAuthorization("AdminOnly");

        // --- Tài khoản (GĐ 1 & GĐ 5) ---
        group.MapGet("/users", ListUsersAsync)
            .WithName("ListUsers")
            .Produces<PagedList<AdminUserSummary>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/users/{id:guid}/lock", LockUserAsync)
            .WithName("LockUser")
            .Produces<AdminUserSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/users/{id:guid}/unlock", UnlockUserAsync)
            .WithName("UnlockUser")
            .Produces<AdminUserSummary>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // --- Dashboard & Thống kê (Đợt 2) ---
        group.MapGet("/dashboard", GetDashboardAsync)
            .WithName("GetAdminDashboard")
            .Produces<AdminDashboardDto>();

        group.MapPost("/stats/rebuild", RebuildStatsAsync)
            .WithName("RebuildAdminStats")
            .Produces<object>();

        // --- Quản lý bài viết ---
        group.MapGet("/posts", ListPostsAsync)
            .WithName("ListAdminPosts")
            .Produces<PagedList<AdminPostItemDto>>();

        group.MapPost("/posts/{id:guid}/hide", HidePostAsync)
            .WithName("HideAdminPost")
            .Produces<AdminPostItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/posts/{id:guid}/restore", RestorePostAsync)
            .WithName("RestoreAdminPost")
            .Produces<AdminPostItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/posts/{id:guid}", DeletePostAsync)
            .WithName("DeleteAdminPost")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // --- Quản lý bình luận ---
        group.MapGet("/comments", ListCommentsAsync)
            .WithName("ListAdminComments")
            .Produces<PagedList<AdminCommentItemDto>>();

        group.MapPost("/comments/{id:guid}/hide", HideCommentAsync)
            .WithName("HideAdminComment")
            .Produces<AdminCommentItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/comments/{id:guid}/restore", RestoreCommentAsync)
            .WithName("RestoreAdminComment")
            .Produces<AdminCommentItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/comments/{id:guid}", DeleteCommentAsync)
            .WithName("DeleteAdminComment")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // --- Báo cáo vi phạm ---
        group.MapGet("/reports", ListReportsAsync)
            .WithName("ListAdminReports")
            .Produces<PagedList<AdminReportItemDto>>();

        group.MapPost("/reports/{id:guid}/handle", HandleReportAsync)
            .WithName("HandleAdminReport")
            .Produces<AdminReportItemDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // --- Nhật ký quản trị ---
        group.MapGet("/audit-logs", ListAuditLogsAsync)
            .WithName("ListAdminAuditLogs")
            .Produces<PagedList<AdminAuditLogDto>>();

        // --- Từ khóa kiểm duyệt nâng cao ---
        group.MapGet("/keywords", ListKeywordsAsync)
            .WithName("ListBannedKeywords")
            .Produces<IReadOnlyList<BannedKeywordDto>>();

        group.MapPost("/keywords", CreateKeywordAsync)
            .WithName("CreateBannedKeyword")
            .Produces<BannedKeywordDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/keywords/{id:guid}", DeleteKeywordAsync)
            .WithName("DeleteBannedKeyword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ListUsersAsync(
        IIdentityService identityService,
        CancellationToken cancellationToken,
        string? cursor = null,
        int? limit = null,
        string? search = null)
    {
        var pageSize = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

        // Lấy dư một bản ghi để biết còn dữ liệu phía sau hay không.
        var decoded = CursorCodec.TryDecode(cursor);
        var users = await identityService.ListUsersAsync(
            search,
            decoded?.CreatedAt,
            decoded?.Id,
            pageSize + 1,
            cancellationToken);

        var hasMore = users.Count > pageSize;
        var page = hasMore ? users.Take(pageSize).ToList() : users.ToList();

        var items = page.Select(ToSummary).ToList();

        var nextCursor = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id)
            : null;

        return Results.Ok(new PagedList<AdminUserSummary>(items, nextCursor, hasMore));
    }

    /// <summary>Khóa tài khoản. Body tùy chọn: <c>{ "reason": "..." }</c> (lý do ≤ 500 ký tự).</summary>
    private static async Task<IResult> LockUserAsync(
        Guid id,
        HttpRequest httpRequest,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IAdminService adminService,
        IValidator<LockUserRequest> validator,
        CancellationToken cancellationToken)
    {
        // Đọc body thủ công để body **tùy chọn** thật sự: minimal API trả 415 khi client không gửi
        // Content-Type, kể cả với EmptyBodyBehavior.Allow. Không có body ⇒ khóa không kèm lý do.
        LockUserRequest? request = null;
        if (httpRequest.ContentLength is > 0)
        {
            try
            {
                request = await httpRequest.ReadFromJsonAsync<LockUserRequest>(cancellationToken);
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or BadHttpRequestException)
            {
                // Body không đọc được → 400 VALIDATION_FAILED (docs/05_api_contract.md mục 5).
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
        }

        var payload = request ?? new LockUserRequest(null);

        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, payload, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null)
        {
            // Không xảy ra khi policy AdminOnly đã chạy, nhưng vẫn phòng thủ (AGENTS.md mục 9.2).
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var ipAddress = CurrentUser.GetIpAddress(httpContext);
        var result = await adminService.LockUserAsync(adminId.Value, id, payload.Reason, cancellationToken, ipAddress);
        return ApiResults.FromResult(result, summary => Results.Ok(ToSummary(summary)));
    }

    /// <summary>Mở khóa tài khoản (idempotent khi tài khoản đang hoạt động).</summary>
    private static async Task<IResult> UnlockUserAsync(
        Guid id,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IAdminService adminService,
        CancellationToken cancellationToken)
    {
        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var ipAddress = CurrentUser.GetIpAddress(httpContext);
        var result = await adminService.UnlockUserAsync(adminId.Value, id, cancellationToken, ipAddress);
        return ApiResults.FromResult(result, summary => Results.Ok(ToSummary(summary)));
    }

    private static async Task<IResult> GetDashboardAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        int days = 14)
    {
        var result = await moderationService.GetDashboardAsync(days, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> RebuildStatsAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        int days = 30)
    {
        var result = await moderationService.RebuildDailyStatsAsync(days, cancellationToken);
        return ApiResults.FromResult(result, updatedDays => Results.Ok(new { updatedDays }));
    }

    private static async Task<IResult> ListPostsAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? search = null,
        string? status = null,
        string? cursor = null,
        int? limit = null)
    {
        ContentStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ContentStatus>(status.Trim(), ignoreCase: true, out var val))
            {
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
            parsedStatus = val;
        }

        var pageSize = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var result = await moderationService.ListPostsAsync(search, parsedStatus, cursor, pageSize, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> HidePostAsync(
        Guid id,
        HttpRequest httpRequest,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IValidator<ModerationActionRequest> validator,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var (ok, reason, errorResult) = await ReadOptionalModerationReasonAsync(httpRequest, validator, cancellationToken);
        if (!ok) return errorResult!;

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.HidePostAsync(adminId.Value, id, reason, CurrentUser.GetIpAddress(httpContext), cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> RestorePostAsync(
        Guid id,
        HttpRequest httpRequest,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IValidator<ModerationActionRequest> validator,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var (ok, reason, errorResult) = await ReadOptionalModerationReasonAsync(httpRequest, validator, cancellationToken);
        if (!ok) return errorResult!;

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.RestorePostAsync(adminId.Value, id, reason, CurrentUser.GetIpAddress(httpContext), cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> DeletePostAsync(
        Guid id,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.DeletePostAsync(adminId.Value, id, reason, CurrentUser.GetIpAddress(httpContext), cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ListCommentsAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? search = null,
        string? status = null,
        string? cursor = null,
        int? limit = null)
    {
        ContentStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ContentStatus>(status.Trim(), ignoreCase: true, out var val))
            {
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
            parsedStatus = val;
        }

        var pageSize = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var result = await moderationService.ListCommentsAsync(search, parsedStatus, cursor, pageSize, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> HideCommentAsync(
        Guid id,
        HttpRequest httpRequest,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IValidator<ModerationActionRequest> validator,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var (ok, reason, errorResult) = await ReadOptionalModerationReasonAsync(httpRequest, validator, cancellationToken);
        if (!ok) return errorResult!;

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.HideCommentAsync(adminId.Value, id, reason, CurrentUser.GetIpAddress(httpContext), cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> RestoreCommentAsync(
        Guid id,
        HttpRequest httpRequest,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IValidator<ModerationActionRequest> validator,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var (ok, reason, errorResult) = await ReadOptionalModerationReasonAsync(httpRequest, validator, cancellationToken);
        if (!ok) return errorResult!;

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.RestoreCommentAsync(adminId.Value, id, reason, CurrentUser.GetIpAddress(httpContext), cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> DeleteCommentAsync(
        Guid id,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.DeleteCommentAsync(adminId.Value, id, reason, CurrentUser.GetIpAddress(httpContext), cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ListReportsAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? status = null,
        string? targetType = null,
        string? cursor = null,
        int? limit = null)
    {
        ReportStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ReportStatus>(status.Trim(), ignoreCase: true, out var val))
            {
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
            parsedStatus = val;
        }

        ReportTargetType? parsedType = null;
        if (!string.IsNullOrWhiteSpace(targetType))
        {
            if (!Enum.TryParse<ReportTargetType>(targetType.Trim(), ignoreCase: true, out var val))
            {
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
            parsedType = val;
        }

        var pageSize = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var result = await moderationService.ListReportsAsync(parsedStatus, parsedType, cursor, pageSize, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> HandleReportAsync(
        Guid id,
        HandleReportRequest request,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IValidator<HandleReportRequest> validator,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid) return errorResult!;

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.HandleReportAsync(
            adminId.Value,
            id,
            request,
            CurrentUser.GetIpAddress(httpContext),
            cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> ListAuditLogsAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? action = null,
        Guid? adminId = null,
        string? cursor = null,
        int? limit = null)
    {
        var pageSize = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var result = await moderationService.ListAuditLogsAsync(action, adminId, cursor, pageSize, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> ListKeywordsAsync(
        IAdminModerationService moderationService,
        CancellationToken cancellationToken,
        string? search = null)
    {
        var result = await moderationService.ListKeywordsAsync(search, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> CreateKeywordAsync(
        CreateBannedKeywordRequest request,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IValidator<CreateBannedKeywordRequest> validator,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid) return errorResult!;

        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.CreateKeywordAsync(
            adminId.Value,
            request,
            CurrentUser.GetIpAddress(httpContext),
            cancellationToken);
        return ApiResults.FromResult(result, created => Results.Created($"/api/admin/keywords/{created.Id}", created));
    }

    private static async Task<IResult> DeleteKeywordAsync(
        Guid id,
        HttpContext httpContext,
        ClaimsPrincipal user,
        IAdminModerationService moderationService,
        CancellationToken cancellationToken)
    {
        var adminId = CurrentUser.GetUserId(user);
        if (adminId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await moderationService.DeleteKeywordAsync(
            adminId.Value,
            id,
            CurrentUser.GetIpAddress(httpContext),
            cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<(bool Ok, string? Reason, IResult? Error)> ReadOptionalModerationReasonAsync(
        HttpRequest httpRequest,
        IValidator<ModerationActionRequest> validator,
        CancellationToken cancellationToken)
    {
        ModerationActionRequest? body = null;
        if (httpRequest.ContentLength is > 0)
        {
            try
            {
                body = await httpRequest.ReadFromJsonAsync<ModerationActionRequest>(cancellationToken);
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or BadHttpRequestException)
            {
                return (false, null, ApiResults.Problem(ErrorCodes.ValidationFailed));
            }
        }

        var payload = body ?? new ModerationActionRequest(null);
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, payload, cancellationToken);
        return isValid
            ? (true, payload.Reason, null)
            : (false, null, errorResult);
    }

    private static AdminUserSummary ToSummary(AdminUserData user) =>
        new(user.Id,
            user.UserName,
            user.Email,
            user.DisplayName,
            user.AccountStatus,
            user.LockedReason,
            user.LockedAt,
            user.CreatedAt);
}
