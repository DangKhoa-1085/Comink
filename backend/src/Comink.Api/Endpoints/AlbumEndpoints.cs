// Endpoint Album ảnh/video — /api/albums và /api/users/{userId}/albums ([NC] mục 3.4).
using Comink.Api.Common;
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using FluentValidation;

namespace Comink.Api.Endpoints;

/// <summary>Tạo, sửa, xóa, xem album ảnh/video và thêm/gỡ tệp trong album.</summary>
public static class AlbumEndpoints
{
    public static IEndpointRouteBuilder MapAlbumEndpoints(this IEndpointRouteBuilder app)
    {
        var albums = app.MapGroup("/api/albums")
            .WithTags("Albums")
            .RequireAuthorization("Authenticated");

        albums.MapPost("/", CreateAlbumAsync)
            .WithName("CreateAlbum")
            .Produces<AlbumSummaryDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        albums.MapGet("/{id:guid}", GetAlbumByIdAsync)
            .WithName("GetAlbumById")
            .Produces<AlbumDetailDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        albums.MapPatch("/{id:guid}", UpdateAlbumAsync)
            .WithName("UpdateAlbum")
            .Produces<AlbumSummaryDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        albums.MapDelete("/{id:guid}", DeleteAlbumAsync)
            .WithName("DeleteAlbum")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        albums.MapPost("/{id:guid}/items", AddAlbumItemsAsync)
            .WithName("AddAlbumItems")
            .Produces<AlbumDetailDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        albums.MapDelete("/{id:guid}/items/{mediaId:guid}", RemoveAlbumItemAsync)
            .WithName("RemoveAlbumItem")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapGet("/api/users/{userId:guid}/albums", GetUserAlbumsAsync)
            .WithTags("Albums")
            .RequireAuthorization("Authenticated")
            .WithName("GetUserAlbums")
            .Produces<IReadOnlyList<AlbumSummaryDto>>();

        return app;
    }

    private static async Task<IResult> GetUserAlbumsAsync(
        Guid userId,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await albumService.GetUserAlbumsAsync(currentUserId.Value, userId, cancellationToken);
        return ApiResults.FromResult(result, list => Results.Ok(list));
    }

    private static async Task<IResult> GetAlbumByIdAsync(
        Guid id,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await albumService.GetByIdAsync(currentUserId.Value, id, cancellationToken);
        return ApiResults.FromResult(result, album => Results.Ok(album));
    }

    private static async Task<IResult> CreateAlbumAsync(
        CreateAlbumRequest request,
        IValidator<CreateAlbumRequest> validator,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await albumService.CreateAsync(currentUserId.Value, request, cancellationToken);
        return ApiResults.FromResult(result, album => Results.Created($"/api/albums/{album.Id}", album));
    }

    private static async Task<IResult> UpdateAlbumAsync(
        Guid id,
        UpdateAlbumRequest request,
        IValidator<UpdateAlbumRequest> validator,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await albumService.UpdateAsync(currentUserId.Value, id, request, cancellationToken);
        return ApiResults.FromResult(result, album => Results.Ok(album));
    }

    private static async Task<IResult> DeleteAlbumAsync(
        Guid id,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await albumService.DeleteAsync(currentUserId.Value, id, cancellationToken);
        return result.Succeeded
            ? Results.NoContent()
            : ApiResults.Problem(result.ErrorCode ?? ErrorCodes.InternalError);
    }

    private static async Task<IResult> AddAlbumItemsAsync(
        Guid id,
        AddAlbumItemsRequest request,
        IValidator<AddAlbumItemsRequest> validator,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await albumService.AddItemsAsync(currentUserId.Value, id, request, cancellationToken);
        return ApiResults.FromResult(result, album => Results.Ok(album));
    }

    private static async Task<IResult> RemoveAlbumItemAsync(
        Guid id,
        Guid mediaId,
        IAlbumService albumService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await albumService.RemoveItemAsync(currentUserId.Value, id, mediaId, cancellationToken);
        return result.Succeeded
            ? Results.NoContent()
            : ApiResults.Problem(result.ErrorCode ?? ErrorCodes.InternalError);
    }
}
