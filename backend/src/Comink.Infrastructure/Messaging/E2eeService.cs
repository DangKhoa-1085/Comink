// Nghiệp vụ lưu trữ và phân phối khóa E2EE (server không giữ khóa bí mật thô của người dùng hay hội thoại).
using Comink.Application.Common;
using Comink.Application.Messaging.Abstractions;
using Comink.Application.Messaging.Dtos;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Messaging;

/// <summary>Cung cấp thao tác đọc/lưu khóa định danh và phân phối phong bì khóa phòng giữa các thành viên.</summary>
public class E2eeService : IE2eeService
{
    private readonly ApplicationDbContext _db;
    private readonly IChatNotifier _notifier;

    public E2eeService(ApplicationDbContext db, IChatNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    public async Task<OperationResult<UserE2eeKeyDto>> GetMyKeyAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var key = await _db.UserE2eeKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.UserId == currentUserId, cancellationToken);

        if (key is null)
        {
            return OperationResult<UserE2eeKeyDto>.Failure(ErrorCodes.E2eeKeyNotFound);
        }

        return OperationResult<UserE2eeKeyDto>.Success(ToUserKeyDto(key));
    }

    public async Task<OperationResult<UserE2eeKeyDto>> UpsertMyKeyAsync(
        Guid currentUserId,
        UpsertUserE2eeKeyRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var entity = await _db.UserE2eeKeys.FirstOrDefaultAsync(k => k.UserId == currentUserId, cancellationToken);
        if (entity is null)
        {
            entity = new UserE2eeKey
            {
                UserId = currentUserId,
                PublicKeyJwk = request.PublicKeyJwk.Trim(),
                EncryptedPrivateKey = request.EncryptedPrivateKey.Trim(),
                KeySalt = request.KeySalt.Trim(),
                KeyIv = request.KeyIv.Trim(),
                KdfIterations = request.KdfIterations,
                KeyFingerprint = request.KeyFingerprint.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.UserE2eeKeys.Add(entity);
        }
        else
        {
            entity.PublicKeyJwk = request.PublicKeyJwk.Trim();
            entity.EncryptedPrivateKey = request.EncryptedPrivateKey.Trim();
            entity.KeySalt = request.KeySalt.Trim();
            entity.KeyIv = request.KeyIv.Trim();
            entity.KdfIterations = request.KdfIterations;
            entity.KeyFingerprint = request.KeyFingerprint.Trim();
            entity.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<UserE2eeKeyDto>.Success(ToUserKeyDto(entity));
    }

    public async Task<OperationResult<ConversationE2eeKeysDto>> GetConversationKeysAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var activeMembers = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.LeftAt == null)
            .Select(m => new
            {
                m.UserId,
                DisplayName = m.User.Profile != null
                    ? m.User.Profile.DisplayName
                    : (m.User.UserName ?? string.Empty)
            })
            .ToListAsync(cancellationToken);

        if (activeMembers.All(m => m.UserId != currentUserId))
        {
            return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        var activeIds = activeMembers.Select(m => m.UserId).ToHashSet();

        var myEnvelopes = await _db.ConversationE2eeKeys
            .AsNoTracking()
            .Where(k => k.ConversationId == conversationId && k.UserId == currentUserId)
            .OrderBy(k => k.KeyVersion)
            .Select(k => new ConversationE2eeEnvelopeDto(
                k.KeyVersion,
                k.WrappedKey,
                k.WrapIv,
                k.SenderPublicKeyJwk,
                k.CreatedBy,
                k.CreatedAt))
            .ToListAsync(cancellationToken);

        var currentKeyVersion = await _db.ConversationE2eeKeys
            .AsNoTracking()
            .Where(k => k.ConversationId == conversationId)
            .Select(k => (int?)k.KeyVersion)
            .MaxAsync(cancellationToken) ?? 0;

        var currentRecipientIds = currentKeyVersion == 0
            ? new HashSet<Guid>()
            : (await _db.ConversationE2eeKeys
                .AsNoTracking()
                .Where(k => k.ConversationId == conversationId && k.KeyVersion == currentKeyVersion)
                .Select(k => k.UserId)
                .ToListAsync(cancellationToken))
                .ToHashSet();

        // Cần xoay khóa ngay nếu có thành viên từng giữ phiên bản khóa hiện tại nhưng nay đã rời/bị xóa khỏi nhóm.
        var needsRotation = currentKeyVersion > 0 && currentRecipientIds.Any(id => !activeIds.Contains(id));

        var memberKeys = await _db.UserE2eeKeys
            .AsNoTracking()
            .Where(k => activeIds.Contains(k.UserId))
            .Select(k => new { k.UserId, k.PublicKeyJwk, k.KeyFingerprint })
            .ToDictionaryAsync(k => k.UserId, cancellationToken);

        var memberDtos = activeMembers
            .Select(m =>
            {
                memberKeys.TryGetValue(m.UserId, out var keyInfo);
                return new ConversationE2eeMemberKeyDto(
                    m.UserId,
                    m.DisplayName,
                    keyInfo?.PublicKeyJwk,
                    keyInfo?.KeyFingerprint,
                    currentRecipientIds.Contains(m.UserId));
            })
            .ToList();

        return OperationResult<ConversationE2eeKeysDto>.Success(new ConversationE2eeKeysDto(
            conversationId,
            currentKeyVersion,
            needsRotation,
            myEnvelopes,
            memberDtos));
    }

    public async Task<OperationResult<ConversationE2eeKeysDto>> PublishConversationKeysAsync(
        Guid currentUserId,
        Guid conversationId,
        PublishConversationE2eeKeysRequest request,
        CancellationToken cancellationToken = default)
    {
        var activeIds = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.LeftAt == null)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);

        var activeSet = activeIds.ToHashSet();
        if (!activeSet.Contains(currentUserId))
        {
            return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        // Bảo đảm mọi phong bì gửi lên đều chỉ dành cho thành viên đang hoạt động trong hội thoại.
        var deduplicatedEnvelopes = new Dictionary<Guid, ConversationE2eeEnvelopeInput>();
        foreach (var envelope in request.Envelopes)
        {
            if (!activeSet.Contains(envelope.UserId))
            {
                return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.E2eeInvalidEnvelope);
            }

            deduplicatedEnvelopes[envelope.UserId] = envelope;
        }

        if (deduplicatedEnvelopes.Count == 0)
        {
            return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.E2eeInvalidEnvelope);
        }

        var currentKeyVersion = await _db.ConversationE2eeKeys
            .AsNoTracking()
            .Where(k => k.ConversationId == conversationId)
            .Select(k => (int?)k.KeyVersion)
            .MaxAsync(cancellationToken) ?? 0;

        var now = DateTimeOffset.UtcNow;
        var senderJwk = request.SenderPublicKeyJwk.Trim();

        if (request.DistributeOnly)
        {
            if (currentKeyVersion == 0 || request.KeyVersion != currentKeyVersion)
            {
                return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.E2eeKeyVersionConflict);
            }

            var existingRecipients = (await _db.ConversationE2eeKeys
                .AsNoTracking()
                .Where(k => k.ConversationId == conversationId && k.KeyVersion == currentKeyVersion)
                .Select(k => k.UserId)
                .ToListAsync(cancellationToken))
                .ToHashSet();

            var toAdd = deduplicatedEnvelopes.Values
                .Where(e => !existingRecipients.Contains(e.UserId))
                .Select(e => new ConversationE2eeKey
                {
                    ConversationId = conversationId,
                    KeyVersion = currentKeyVersion,
                    UserId = e.UserId,
                    WrappedKey = e.WrappedKey.Trim(),
                    WrapIv = e.WrapIv.Trim(),
                    SenderPublicKeyJwk = senderJwk,
                    CreatedBy = currentUserId,
                    CreatedAt = now
                })
                .ToList();

            if (toAdd.Count > 0)
            {
                _db.ConversationE2eeKeys.AddRange(toAdd);
                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex) when (IsUniqueViolation(ex))
                {
                    _db.ChangeTracker.Clear();
                }

                await _notifier.ConversationKeyUpdatedAsync(
                    conversationId,
                    activeIds,
                    new ConversationKeyUpdatedDto(conversationId, currentKeyVersion, NeedsRotation: false),
                    cancellationToken);
            }

            return await GetConversationKeysAsync(currentUserId, conversationId, cancellationToken);
        }

        // Xoay khóa mới: bắt buộc tăng tuần tự đúng +1 và phải có phong bì cho chính người tạo.
        if (request.KeyVersion != currentKeyVersion + 1 || !deduplicatedEnvelopes.ContainsKey(currentUserId))
        {
            return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.E2eeKeyVersionConflict);
        }

        var rows = deduplicatedEnvelopes.Values
            .Select(e => new ConversationE2eeKey
            {
                ConversationId = conversationId,
                KeyVersion = request.KeyVersion,
                UserId = e.UserId,
                WrappedKey = e.WrappedKey.Trim(),
                WrapIv = e.WrapIv.Trim(),
                SenderPublicKeyJwk = senderJwk,
                CreatedBy = currentUserId,
                CreatedAt = now
            })
            .ToList();

        _db.ConversationE2eeKeys.AddRange(rows);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return OperationResult<ConversationE2eeKeysDto>.Failure(ErrorCodes.E2eeKeyVersionConflict);
        }

        await _notifier.ConversationKeyUpdatedAsync(
            conversationId,
            activeIds,
            new ConversationKeyUpdatedDto(conversationId, request.KeyVersion, NeedsRotation: false),
            cancellationToken);

        return await GetConversationKeysAsync(currentUserId, conversationId, cancellationToken);
    }

    private static UserE2eeKeyDto ToUserKeyDto(UserE2eeKey entity) =>
        new(
            entity.UserId,
            entity.PublicKeyJwk,
            entity.EncryptedPrivateKey,
            entity.KeySalt,
            entity.KeyIv,
            entity.KdfIterations,
            entity.KeyFingerprint,
            entity.UpdatedAt);

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: "23505" };
}
