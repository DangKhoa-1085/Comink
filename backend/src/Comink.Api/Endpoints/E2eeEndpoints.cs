// Endpoint quản lý khóa E2EE — /api/e2ee (khóa định danh cá nhân & phong bì khóa hội thoại).
using System.Security.Claims;
using Comink.Api.Common;
using Comink.Application.Common;
using Comink.Application.Messaging.Abstractions;
using Comink.Application.Messaging.Dtos;
using FluentValidation;

namespace Comink.Api.Endpoints;

/// <summary>Đăng ký các endpoint E2EE (bắt buộc đăng nhập).</summary>
public static class E2eeEndpoints
{
    public static IEndpointRouteBuilder MapE2eeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/e2ee")
            .WithTags("E2EE")
            .RequireAuthorization("Authenticated");

        group.MapGet("/keys/me", GetMyKeyAsync)
            .WithName("GetMyE2eeKey")
            .Produces<UserE2eeKeyDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/keys", UpsertMyKeyAsync)
            .WithName("UpsertMyE2eeKey")
            .Produces<UserE2eeKeyDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/conversations/{conversationId:guid}/keys", GetConversationKeysAsync)
            .WithName("GetConversationE2eeKeys")
            .Produces<ConversationE2eeKeysDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/conversations/{conversationId:guid}/keys", PublishConversationKeysAsync)
            .WithName("PublishConversationE2eeKeys")
            .Produces<ConversationE2eeKeysDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> GetMyKeyAsync(
        ClaimsPrincipal user,
        IE2eeService e2eeService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await e2eeService.GetMyKeyAsync(userId.Value, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> UpsertMyKeyAsync(
        UpsertUserE2eeKeyRequest request,
        ClaimsPrincipal user,
        IValidator<UpsertUserE2eeKeyRequest> validator,
        IE2eeService e2eeService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid) return errorResult!;

        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await e2eeService.UpsertMyKeyAsync(userId.Value, request, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> GetConversationKeysAsync(
        Guid conversationId,
        ClaimsPrincipal user,
        IE2eeService e2eeService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await e2eeService.GetConversationKeysAsync(userId.Value, conversationId, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> PublishConversationKeysAsync(
        Guid conversationId,
        PublishConversationE2eeKeysRequest request,
        ClaimsPrincipal user,
        IValidator<PublishConversationE2eeKeysRequest> validator,
        IE2eeService e2eeService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid) return errorResult!;

        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await e2eeService.PublishConversationKeysAsync(
            userId.Value,
            conversationId,
            request,
            cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }
}
