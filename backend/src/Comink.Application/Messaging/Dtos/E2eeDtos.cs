// DTOs cho module Mã hóa đầu cuối (E2EE): khóa định danh cá nhân và phong bì khóa phòng.
namespace Comink.Application.Messaging.Dtos;

/// <summary>Thông tin khóa E2EE của người dùng (khóa công khai + bản sao lưu khóa riêng tư đã mã hóa bởi PIN).</summary>
public record UserE2eeKeyDto(
    Guid UserId,
    string PublicKeyJwk,
    string EncryptedPrivateKey,
    string KeySalt,
    string KeyIv,
    int KdfIterations,
    string KeyFingerprint,
    DateTimeOffset UpdatedAt);

/// <summary>Tạo mới hoặc cập nhật cặp khóa định danh E2EE của người dùng.</summary>
public record UpsertUserE2eeKeyRequest(
    string PublicKeyJwk,
    string EncryptedPrivateKey,
    string KeySalt,
    string KeyIv,
    int KdfIterations,
    string KeyFingerprint);

/// <summary>Phong bì chứa khóa AES-256 của một phiên bản hội thoại đã bọc riêng cho người gọi.</summary>
public record ConversationE2eeEnvelopeDto(
    int KeyVersion,
    string WrappedKey,
    string WrapIv,
    string SenderPublicKeyJwk,
    Guid CreatedBy,
    DateTimeOffset CreatedAt);

/// <summary>Thông tin khóa công khai của một thành viên trong hội thoại để client bọc khóa phòng.</summary>
public record ConversationE2eeMemberKeyDto(
    Guid UserId,
    string DisplayName,
    string? PublicKeyJwk,
    string? KeyFingerprint,
    bool HasCurrentKeyEnvelope);

/// <summary>Trạng thái toàn bộ khóa E2EE của một hội thoại đối với thành viên hiện tại.</summary>
public record ConversationE2eeKeysDto(
    Guid ConversationId,
    int CurrentKeyVersion,
    bool NeedsKeyRotation,
    IReadOnlyList<ConversationE2eeEnvelopeDto> MyEnvelopes,
    IReadOnlyList<ConversationE2eeMemberKeyDto> Members);

/// <summary>Phong bì khóa phòng do client bọc riêng cho một thành viên.</summary>
public record ConversationE2eeEnvelopeInput(
    Guid UserId,
    string WrappedKey,
    string WrapIv);

/// <summary>Công bố khóa phòng mới (xoay khóa) hoặc bổ sung phong bì cho thành viên chưa có khóa hiện tại.</summary>
public record PublishConversationE2eeKeysRequest(
    int KeyVersion,
    string SenderPublicKeyJwk,
    IReadOnlyList<ConversationE2eeEnvelopeInput> Envelopes,
    bool DistributeOnly = false);

/// <summary>Payload sự kiện SignalR <c>ConversationKeyUpdated</c> báo các thành viên đồng bộ lại khóa phòng.</summary>
public record ConversationKeyUpdatedDto(
    Guid ConversationId,
    int KeyVersion,
    bool NeedsRotation);
