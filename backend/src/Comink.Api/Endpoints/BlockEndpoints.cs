// Endpoint chặn / bỏ chặn người dùng — /api/blocks (NC Bảo mật).
using Comink.Api.Common;
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;

namespace Comink.Api.Endpoints;

/// <summary>Chặn, bỏ chặn và lấy danh sách người dùng đã chặn.</summary>
public static class BlockEndpoints
{
    public static IEndpointRouteBuilder MapBlockEndpoints(this IEndpointRouteBuilder app)
    {
        var blocks = app.MapGroup("/api/blocks")
            .WithTags("Blocks")
            .RequireAuthorization("Authenticated");

        blocks.MapPost("/{userId:guid}", BlockUserAsync)
            .WithName("BlockUser")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        blocks.MapDelete("/{userId:guid}", UnblockUserAsync)
            .WithName("UnblockUser")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        blocks.MapGet("/", GetBlockedUsersAsync)
            .WithName("GetBlockedUsers")
            .Produces<PagedList<BlockedUserDto>>();

        return app;
    }

    private static async Task<IResult> BlockUserAsync(
        Guid userId,
        IBlockService blockService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await blockService.BlockAsync(currentUserId.Value, userId, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> UnblockUserAsync(
        Guid userId,
        IBlockService blockService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await blockService.UnblockAsync(currentUserId.Value, userId, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> GetBlockedUsersAsync(
        IBlockService blockService,
        HttpContext httpContext,
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = SocialPaging.DefaultLimit)
    {
        var currentUserId = CurrentUser.GetUserId(httpContext.User);
        if (currentUserId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await blockService.GetBlockedAsync(
            currentUserId.Value,
            cursor,
            limit,
            cancellationToken);

        return ApiResults.FromResult(result, page => Results.Ok(page));
    }
}
