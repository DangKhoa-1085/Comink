// Giao diện nghiệp vụ quản lý khóa mã hóa đầu cuối (E2EE).
using Comink.Application.Common;
using Comink.Application.Messaging.Dtos;

namespace Comink.Application.Messaging.Abstractions;

/// <summary>Quản lý khóa định danh cá nhân (được mã hóa bằng PIN ở client) và phong bì khóa phòng chat.</summary>
public interface IE2eeService
{
    Task<OperationResult<UserE2eeKeyDto>> GetMyKeyAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<UserE2eeKeyDto>> UpsertMyKeyAsync(
        Guid currentUserId,
        UpsertUserE2eeKeyRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<ConversationE2eeKeysDto>> GetConversationKeysAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<ConversationE2eeKeysDto>> PublishConversationKeysAsync(
        Guid currentUserId,
        Guid conversationId,
        PublishConversationE2eeKeysRequest request,
        CancellationToken cancellationToken = default);
}
