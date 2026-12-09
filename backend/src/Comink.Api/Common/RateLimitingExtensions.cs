// Giới hạn tần suất (Rate Limiting) theo IP và theo từng người dùng (ASP.NET Core RateLimiter).
using System.Threading.RateLimiting;
using Comink.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Comink.Api.Common;

/// <summary>Cấu hình và đăng ký các chính sách rate limiting cho API.</summary>
public static class RateLimitingExtensions
{
    public const string AuthStrictPolicy = "auth-strict";
    public const string MessagingSendPolicy = "messaging-send";
    public const string SocialWritePolicy = "social-write";
    public const string MediaSignPolicy = "media-sign";

    public static IServiceCollection AddCominkRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var enabled = configuration.GetValue("RateLimiting:Enabled", true);
        var authLimit = Math.Max(1, configuration.GetValue("RateLimiting:AuthPermitPerMinute", 10));
        var msgLimit = Math.Max(1, configuration.GetValue("RateLimiting:MessagingPermitPerMinute", 30));
        var socialLimit = Math.Max(1, configuration.GetValue("RateLimiting:SocialWritePermitPerMinute", 15));
        var mediaLimit = Math.Max(1, configuration.GetValue("RateLimiting:MediaSignPermitPerMinute", 20));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests",
                    Detail = "Rate limit exceeded. Please try again later.",
                    Extensions =
                    {
                        ["code"] = ErrorCodes.RateLimitExceeded
                    }
                };

                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.ContentType = "application/problem+json";
                await context.HttpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            };

            options.AddPolicy(AuthStrictPolicy, context =>
                CreateFixedWindow(
                    enabled,
                    partitionKey: $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
                    permitLimit: authLimit));

            options.AddPolicy(MessagingSendPolicy, context =>
                CreateFixedWindow(
                    enabled,
                    partitionKey: ResolveUserPartition(context, "msg"),
                    permitLimit: msgLimit));

            options.AddPolicy(SocialWritePolicy, context =>
                CreateFixedWindow(
                    enabled,
                    partitionKey: ResolveUserPartition(context, "social"),
                    permitLimit: socialLimit));

            options.AddPolicy(MediaSignPolicy, context =>
                CreateFixedWindow(
                    enabled,
                    partitionKey: ResolveUserPartition(context, "media"),
                    permitLimit: mediaLimit));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateFixedWindow(bool enabled, string partitionKey, int permitLimit)
    {
        if (!enabled)
        {
            return RateLimitPartition.GetNoLimiter(partitionKey);
        }

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    private static string ResolveUserPartition(HttpContext context, string scope)
    {
        var userId = CurrentUser.GetUserId(context.User);
        return userId is not null
            ? $"{scope}:user:{userId.Value}"
            : $"{scope}:ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }
}
