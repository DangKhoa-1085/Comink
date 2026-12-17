// Webhook LiveKit — /api/webhooks/livekit (docs/05_api_contract.md mục 9.5).
using System.Text.Json;
using Comink.Api.Common;
using Comink.Application.Calls.Abstractions;
using Comink.Infrastructure.Calls;
using Microsoft.Extensions.Options;

namespace Comink.Api.Endpoints;

/// <summary>Nhận sự kiện room/participant từ LiveKit để đóng cuộc gọi và chống room treo.</summary>
public static class LiveKitWebhookEndpoints
{
    public static IEndpointRouteBuilder MapLiveKitWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/webhooks/livekit", HandleAsync)
            .WithTags("Calls")
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }

    private static async Task<IResult> HandleAsync(
        HttpRequest httpRequest,
        ICallService callService,
        IOptions<LiveKitOptions> liveKitOptions,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("LiveKitWebhook");

        using var reader = new StreamReader(httpRequest.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);

        var authorization = httpRequest.Headers.Authorization.ToString().Trim();
        if (string.IsNullOrWhiteSpace(authorization))
        {
            logger.LogWarning("Webhook LiveKit thiếu header Authorization");
            return Results.Json(new { error = "missing_authorization" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        // LiveKit gửi JWT trần trong header `Authorization` (không kèm `Bearer `), nhưng vẫn
        // chấp nhận cả hai dạng để không phụ thuộc phiên bản LiveKit.
        const string bearerPrefix = "Bearer ";
        var token = authorization.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? authorization[bearerPrefix.Length..].Trim()
            : authorization;

        if (!LiveKitWebhookVerifier.IsValid(token, body, liveKitOptions.Value.TrimmedApiSecret))
        {
            // Chữ ký sai → không xử lý; trả mã chẩn đoán (không lộ token/secret) để dễ điều tra.
            logger.LogWarning("Webhook LiveKit có chữ ký không hợp lệ (body {Length} ký tự)", body.Length);
            return Results.Json(new { error = "invalid_signature" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        CallProviderEvent? providerEvent;
        try
        {
            providerEvent = Parse(body);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Webhook LiveKit có body không phải JSON hợp lệ");
            return Results.BadRequest();
        }

        if (providerEvent is null)
        {
            // Sự kiện không quan tâm → trả 200 để LiveKit không gửi lại.
            return Results.Ok();
        }

        await callService.HandleProviderEventAsync(providerEvent, cancellationToken);
        return Results.Ok();
    }

    /// <summary>Chuyển payload LiveKit thành sự kiện đã chuẩn hoá; null nếu không quan tâm.</summary>
    private static CallProviderEvent? Parse(string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (!root.TryGetProperty("event", out var eventProperty))
        {
            return null;
        }

        var eventName = eventProperty.GetString();
        var type = eventName switch
        {
            "room_started" => CallProviderEventType.RoomStarted,
            "room_finished" => CallProviderEventType.RoomFinished,
            "participant_joined" => CallProviderEventType.ParticipantJoined,
            "participant_left" => CallProviderEventType.ParticipantLeft,
            "egress_ended" => CallProviderEventType.RecordingEnded,
            _ => (CallProviderEventType?)null
        };

        if (type is null)
        {
            return null;
        }

        if (type == CallProviderEventType.RecordingEnded)
        {
            if (!root.TryGetProperty("egressInfo", out var egressInfo) &&
                !root.TryGetProperty("egress_info", out egressInfo))
            {
                return null;
            }

            var egressId = ReadStringProp(egressInfo, "egressId", "egress_id");
            if (string.IsNullOrWhiteSpace(egressId))
            {
                return null;
            }

            var egressRoom = ReadStringProp(egressInfo, "roomName", "room_name") ?? string.Empty;
            var error = ReadStringProp(egressInfo, "error");
            string? location = null;
            long? durationNs = null;
            long? sizeBytes = null;

            JsonElement? fileEl = null;
            if ((egressInfo.TryGetProperty("fileResults", out var fileResults) ||
                 egressInfo.TryGetProperty("file_results", out fileResults)) &&
                fileResults.ValueKind == JsonValueKind.Array &&
                fileResults.GetArrayLength() > 0)
            {
                fileEl = fileResults[0];
            }
            else if (egressInfo.TryGetProperty("file", out var singleFile) &&
                     singleFile.ValueKind == JsonValueKind.Object)
            {
                fileEl = singleFile;
            }

            if (fileEl is { } file)
            {
                location = ReadStringProp(file, "location", "filename");
                durationNs = ReadLongProp(file, "duration");
                sizeBytes = ReadLongProp(file, "size");
            }

            return new CallProviderEvent(
                CallProviderEventType.RecordingEnded,
                egressRoom,
                EgressId: egressId,
                RecordingLocation: location,
                RecordingDurationNs: durationNs,
                RecordingSizeBytes: sizeBytes,
                RecordingError: string.IsNullOrWhiteSpace(error) ? null : error);
        }

        var roomName = root.TryGetProperty("room", out var room) &&
                       room.TryGetProperty("name", out var name)
            ? name.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(roomName))
        {
            return null;
        }

        var identity = root.TryGetProperty("participant", out var participant) &&
                       participant.TryGetProperty("identity", out var identityProperty)
            ? identityProperty.GetString()
            : null;

        return new CallProviderEvent(type.Value, roomName, identity);
    }

    private static string? ReadStringProp(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }
        }

        return null;
    }

    private static long? ReadLongProp(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!element.TryGetProperty(name, out var prop))
            {
                continue;
            }

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var val))
            {
                return val;
            }

            if (prop.ValueKind == JsonValueKind.String && long.TryParse(prop.GetString(), out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }
}
