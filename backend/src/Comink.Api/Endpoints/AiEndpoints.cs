// Endpoint AI — /api/ai (Chatbot, Hỗ trợ viết bài, Tóm tắt hội thoại, Hạn mức ngày).
using System.Security.Claims;
using Comink.Api.Common;
using Comink.Application.Ai.Abstractions;
using Comink.Application.Ai.Dtos;
using Comink.Application.Common;
using Comink.Domain.Ai;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace Comink.Api.Endpoints;

/// <summary>Đăng ký các endpoint trợ lý AI (chỉ dành cho người dùng đã đăng nhập).</summary>
public static class AiEndpoints
{
    private const long MaxMultipartRequestBytes = 12L * 1024 * 1024;

    public static IEndpointRouteBuilder MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/ai")
            .WithTags("AI")
            .RequireAuthorization("Authenticated");

        group.MapGet("/quota", GetQuotaAsync)
            .WithName("GetAiQuota")
            .Produces<AiQuotaDto>();

        group.MapGet("/conversations", ListConversationsAsync)
            .WithName("ListAiConversations")
            .Produces<IReadOnlyList<AiConversationSummaryDto>>();

        group.MapGet("/conversations/{id:guid}/messages", GetMessagesAsync)
            .WithName("GetAiConversationMessages")
            .Produces<IReadOnlyList<AiMessageDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/conversations/{id:guid}", DeleteConversationAsync)
            .WithName("DeleteAiConversation")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/chat", SendChatAsync)
            .RequireRateLimiting(RateLimitingExtensions.SocialWritePolicy)
            .WithName("SendAiChat")
            .Produces<SendAiChatResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/chat/with-file", SendChatWithFileAsync)
            .RequireRateLimiting(RateLimitingExtensions.SocialWritePolicy)
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxMultipartRequestBytes))
            .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxMultipartRequestBytes })
            .WithName("SendAiChatWithFile")
            .Produces<SendAiChatResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/writing-assist", WritingAssistAsync)
            .RequireRateLimiting(RateLimitingExtensions.SocialWritePolicy)
            .WithName("AiWritingAssist")
            .Produces<WritingAssistResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/summarize/{conversationId:guid}", SummarizeConversationAsync)
            .RequireRateLimiting(RateLimitingExtensions.SocialWritePolicy)
            .WithName("AiSummarizeConversation")
            .Produces<SummarizeConversationResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<IResult> GetQuotaAsync(
        ClaimsPrincipal user,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.GetQuotaAsync(userId.Value, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> ListConversationsAsync(
        ClaimsPrincipal user,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.ListConversationsAsync(userId.Value, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> GetMessagesAsync(
        Guid id,
        ClaimsPrincipal user,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.GetMessagesAsync(userId.Value, id, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> DeleteConversationAsync(
        Guid id,
        ClaimsPrincipal user,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.DeleteConversationAsync(userId.Value, id, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> SendChatAsync(
        SendAiChatRequest request,
        ClaimsPrincipal user,
        IValidator<SendAiChatRequest> validator,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid) return errorResult!;

        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.SendChatMessageAsync(userId.Value, request, null, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> SendChatWithFileAsync(
        HttpRequest httpRequest,
        ClaimsPrincipal user,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        if (!httpRequest.HasFormContentType)
        {
            return ApiResults.Problem(ErrorCodes.ValidationFailed);
        }

        IFormCollection form;
        try
        {
            form = await httpRequest.ReadFormAsync(cancellationToken);
        }
        catch (InvalidDataException)
        {
            return ApiResults.Problem(ErrorCodes.AiAttachmentTooLarge);
        }

        var file = form.Files.GetFile("file");
        if (file is null || file.Length <= 0)
        {
            return ApiResults.Problem(ErrorCodes.AiAttachmentUnsupported);
        }

        if (file.Length > AiRules.MaxAttachmentBytes)
        {
            return ApiResults.Problem(ErrorCodes.AiAttachmentTooLarge);
        }

        Guid? conversationId = null;
        var rawConversationId = form["conversationId"].ToString();
        if (!string.IsNullOrWhiteSpace(rawConversationId))
        {
            if (!Guid.TryParse(rawConversationId, out var parsedId))
            {
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
            conversationId = parsedId;
        }

        var message = form["message"].ToString();
        if (message.Length > AiRules.MaxPromptLength)
        {
            return ApiResults.Problem(ErrorCodes.ValidationFailed);
        }

        var language = form["language"].ToString();

        await using var ms = new MemoryStream((int)file.Length);
        await file.CopyToAsync(ms, cancellationToken);
        var attachment = new AiAttachmentInput(
            file.FileName,
            file.ContentType ?? string.Empty,
            ms.ToArray());

        var request = new SendAiChatRequest(
            conversationId,
            message,
            string.IsNullOrWhiteSpace(language) ? null : language);

        var result = await aiService.SendChatMessageAsync(userId.Value, request, attachment, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> WritingAssistAsync(
        WritingAssistRequest request,
        ClaimsPrincipal user,
        IValidator<WritingAssistRequest> validator,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid) return errorResult!;

        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.WritingAssistAsync(userId.Value, request, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> SummarizeConversationAsync(
        Guid conversationId,
        HttpRequest httpRequest,
        ClaimsPrincipal user,
        IValidator<SummarizeConversationRequest> validator,
        IAiService aiService,
        CancellationToken cancellationToken)
    {
        SummarizeConversationRequest? body = null;
        if (httpRequest.ContentLength is > 0)
        {
            try
            {
                body = await httpRequest.ReadFromJsonAsync<SummarizeConversationRequest>(cancellationToken);
            }
            catch
            {
                return ApiResults.Problem(ErrorCodes.ValidationFailed);
            }
        }

        var payload = body ?? new SummarizeConversationRequest();
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, payload, cancellationToken);
        if (!isValid) return errorResult!;

        var userId = CurrentUser.GetUserId(user);
        if (userId is null) return ApiResults.Problem(ErrorCodes.Unauthorized);

        var result = await aiService.SummarizeConversationAsync(userId.Value, conversationId, payload, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }
}
