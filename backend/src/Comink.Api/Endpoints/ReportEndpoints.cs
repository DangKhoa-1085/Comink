// Endpoint gửi báo cáo vi phạm dành cho người dùng đã đăng nhập — /api/reports.
using System.Security.Claims;
using Comink.Api.Common;
using Comink.Application.Admin.Abstractions;
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;
using FluentValidation;

namespace Comink.Api.Endpoints;

/// <summary>Đăng ký endpoint báo cáo vi phạm cho thành viên cộng đồng.</summary>
public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports")
            .WithTags("Reports")
            .RequireAuthorization("Authenticated");

        group.MapPost("/", CreateReportAsync)
            .RequireRateLimiting(RateLimitingExtensions.SocialWritePolicy)
            .WithName("CreateReport")
            .Produces<AdminReportItemDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> CreateReportAsync(
        CreateReportRequest request,
        ClaimsPrincipal user,
        IValidator<CreateReportRequest> validator,
        IReportService reportService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var reporterId = CurrentUser.GetUserId(user);
        if (reporterId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await reportService.CreateReportAsync(reporterId.Value, request, cancellationToken);
        return ApiResults.FromResult(result, created => Results.Created($"/api/admin/reports/{created.Id}", created));
    }
}
