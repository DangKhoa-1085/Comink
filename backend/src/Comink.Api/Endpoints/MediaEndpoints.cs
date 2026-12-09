// Endpoint media — /api/media (docs/05_api_contract.md mục 7.6).
using Comink.Api.Common;
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Comink.Api.Endpoints;

/// <summary>Cấp thông tin upload, nhận tệp (dev), đăng ký và quản lý tài sản media.</summary>
public static class MediaEndpoints
{
    private const long LocalUploadMaxBodyBytes = 270L * 1024 * 1024;

    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/media")
            .WithTags("Media")
            .RequireAuthorization("Authenticated");

        group.MapPost("/signature", GetSignatureAsync)
            .RequireRateLimiting(RateLimitingExtensions.MediaSignPolicy)
            .WithName("GetMediaSignature")
            .Produces<MediaSignatureDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        // Chỉ có tác dụng khi cấu hình lưu cục bộ (dev); mở giới hạn form 270 MB để nhận video tối đa 250 MB.
        group.MapPost("/local-upload", LocalUploadAsync)
            .WithName("UploadMediaLocal")
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(LocalUploadMaxBodyBytes))
            .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = LocalUploadMaxBodyBytes })
            .Produces<LocalUploadResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/", RegisterAsync)
            .WithName("RegisterMedia")
            .Produces<MediaAssetDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/me", GetMyMediaAsync)
            .WithName("GetMyMedia")
            .Produces<PagedList<MyMediaItemDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/me/usage", GetMyMediaUsageAsync)
            .WithName("GetMyMediaUsage")
            .Produces<MediaUsageDto>();

        group.MapDelete("/{id:guid}", DeleteMyMediaAsync)
            .WithName("DeleteMyMedia")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetSignatureAsync(
        MediaSignatureRequest request,
        IMediaService mediaService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await mediaService.GetSignatureAsync(userId.Value, request, cancellationToken);
        return ApiResults.FromResult(result, value => Results.Ok(value));
    }

    private static async Task<IResult> LocalUploadAsync(
        IFormFile? file,
        IMediaService mediaService,
        HttpContext httpContext,
        CancellationToken cancellationToken,
        string context = "Post")
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        if (file is null || file.Length == 0)
        {
            return ApiResults.Problem(ErrorCodes.ValidationFailed);
        }

        await using var stream = file.OpenReadStream();
        var result = await mediaService.SaveLocalAsync(
            userId.Value,
            context,
            file.FileName,
            file.ContentType,
            file.Length,
            stream,
            cancellationToken);

        return ApiResults.FromResult(result, value => Results.Ok(value));
    }

    private static async Task<IResult> RegisterAsync(
        RegisterMediaRequest request,
        IMediaService mediaService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await mediaService.RegisterAsync(userId.Value, request, cancellationToken);
        return ApiResults.FromResult(result, value => Results.Created($"/api/media/{value.Id}", value));
    }

    private static async Task<IResult> GetMyMediaAsync(
        IMediaService mediaService,
        HttpContext httpContext,
        CancellationToken cancellationToken,
        string? type = null,
        string? context = null,
        string? search = null,
        string? cursor = null,
        int limit = 24)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await mediaService.GetMyMediaAsync(
            userId.Value,
            type,
            context,
            search,
            cursor,
            limit,
            cancellationToken);

        return ApiResults.FromResult(result, page => Results.Ok(page));
    }

    private static async Task<IResult> GetMyMediaUsageAsync(
        IMediaService mediaService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await mediaService.GetUsageAsync(userId.Value, cancellationToken);
        return ApiResults.FromResult(result, usage => Results.Ok(usage));
    }

    private static async Task<IResult> DeleteMyMediaAsync(
        Guid id,
        IMediaService mediaService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await mediaService.DeleteAsync(userId.Value, id, cancellationToken);
        return result.Succeeded
            ? Results.NoContent()
            : ApiResults.Problem(result.ErrorCode ?? ErrorCodes.InternalError);
    }
}
