// Endpoint nhóm Xác thực — /api/auth (docs/05_api_contract.md mục 2).
using Comink.Api.Common;
using Comink.Application.Common;
using Comink.Application.Identity;
using Comink.Application.Identity.Dtos;
using FluentValidation;

namespace Comink.Api.Endpoints;

/// <summary>Đăng ký nhóm endpoint xác thực.</summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("Register")
            .Produces<AuthResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("Login")
            .Produces<AuthResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("RefreshToken")
            .Produces<AuthResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/logout", LogoutAsync)
            .RequireAuthorization("Authenticated")
            .WithName("Logout")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/verify-email", VerifyEmailAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("VerifyEmail")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/resend-verification", ResendVerificationAsync)
            .RequireAuthorization("Authenticated")
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("ResendVerificationEmail")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/forgot-password", ForgotPasswordAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("ForgotPassword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/reset-password", ResetPasswordAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("ResetPassword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization("Authenticated")
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy)
            .WithName("ChangePassword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/sessions", ListSessionsAsync)
            .RequireAuthorization("Authenticated")
            .WithName("ListSessions")
            .Produces<IReadOnlyList<UserSessionDto>>();

        group.MapDelete("/sessions/{familyId:guid}", RevokeSessionAsync)
            .RequireAuthorization("Authenticated")
            .WithName("RevokeSession")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/sessions/revoke-others", RevokeOtherSessionsAsync)
            .RequireAuthorization("Authenticated")
            .WithName("RevokeOtherSessions")
            .Produces<RevokeOtherSessionsResponse>();

        return app;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        IValidator<RegisterRequest> validator,
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await authService.RegisterAsync(request, BuildContext(null, httpContext), cancellationToken);
        return ApiResults.FromResult(result, value => Results.Created("/api/users/me", value));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        IValidator<LoginRequest> validator,
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await authService.LoginAsync(request, BuildContext(request.DeviceName, httpContext), cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> RefreshAsync(
        RefreshTokenRequest request,
        IValidator<RefreshTokenRequest> validator,
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await authService.RefreshAsync(request, BuildContext(null, httpContext), cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> LogoutAsync(
        RefreshTokenRequest request,
        IValidator<RefreshTokenRequest> validator,
        AuthService authService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        await authService.LogoutAsync(request.RefreshToken, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> VerifyEmailAsync(
        VerifyEmailRequest request,
        IValidator<VerifyEmailRequest> validator,
        AuthService authService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await authService.VerifyEmailAsync(request, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ResendVerificationAsync(
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await authService.ResendVerificationEmailAsync(userId.Value, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        IValidator<ForgotPasswordRequest> validator,
        AuthService authService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await authService.ForgotPasswordAsync(request, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest request,
        IValidator<ResetPasswordRequest> validator,
        AuthService authService,
        CancellationToken cancellationToken)
    {
        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var result = await authService.ResetPasswordAsync(request, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        IValidator<ChangePasswordRequest> validator,
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var (isValid, errorResult, _) = await ApiResults.ValidateAsync(validator, request, cancellationToken);
        if (!isValid)
        {
            return errorResult!;
        }

        var sessionFamilyId = CurrentUser.GetSessionFamilyId(httpContext.User);
        var result = await authService.ChangePasswordAsync(userId.Value, request, sessionFamilyId, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> ListSessionsAsync(
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var sessionFamilyId = CurrentUser.GetSessionFamilyId(httpContext.User);
        var result = await authService.ListSessionsAsync(userId.Value, sessionFamilyId, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static async Task<IResult> RevokeSessionAsync(
        Guid familyId,
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var result = await authService.RevokeSessionAsync(userId.Value, familyId, cancellationToken);
        return ApiResults.FromResult(result, _ => Results.NoContent());
    }

    private static async Task<IResult> RevokeOtherSessionsAsync(
        AuthService authService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUser.GetUserId(httpContext.User);
        if (userId is null)
        {
            return ApiResults.Problem(ErrorCodes.Unauthorized);
        }

        var sessionFamilyId = CurrentUser.GetSessionFamilyId(httpContext.User);
        var result = await authService.RevokeOtherSessionsAsync(userId.Value, sessionFamilyId, cancellationToken);
        return ApiResults.FromResult(result, Results.Ok);
    }

    private static RefreshTokenContext BuildContext(string? deviceName, HttpContext httpContext) =>
        new(deviceName, CurrentUser.GetIpAddress(httpContext), CurrentUser.GetUserAgent(httpContext));
}
