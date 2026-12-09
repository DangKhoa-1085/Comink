// Chống spam nội dung lặp và quản lý cooldown thao tác nhạy cảm trên Redis.
using System.Security.Cryptography;
using System.Text;
using Comink.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Comink.Infrastructure.Security;

/// <summary>
/// Cài đặt <see cref="ISpamProtectionService"/> bằng Redis.
/// Nếu Redis tạm thời gián đoạn thì fail-open để không chặn nhầm người dùng hợp lệ.
/// </summary>
public class RedisSpamProtectionService : ISpamProtectionService
{
    private const int DuplicateThreshold = 3;
    private static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(15);

    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisSpamProtectionService> _logger;

    public RedisSpamProtectionService(
        IConnectionMultiplexer redis,
        ILogger<RedisSpamProtectionService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<bool> IsDuplicateSpamAsync(
        Guid userId,
        string scope,
        string? content,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return false;
        }

        var normalized = content.Trim();
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        var key = $"spam:dup:{scope}:{userId}:{hash}";

        try
        {
            var db = _redis.GetDatabase();
            var count = await db.StringIncrementAsync(key);
            if (count == 1)
            {
                await db.KeyExpireAsync(key, DuplicateWindow);
            }

            return count >= DuplicateThreshold;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không kiểm tra được spam trên Redis cho {UserId} ({Scope})", userId, scope);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> TryAcquireCooldownAsync(
        string key,
        TimeSpan cooldown,
        CancellationToken cancellationToken = default)
    {
        if (cooldown <= TimeSpan.Zero)
        {
            return true;
        }

        try
        {
            var db = _redis.GetDatabase();
            return await db.StringSetAsync($"cooldown:{key}", "1", cooldown, When.NotExists);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không kiểm tra được cooldown trên Redis cho khóa {Key}", key);
            return true;
        }
    }
}
