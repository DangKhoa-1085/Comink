// Fake trong bộ nhớ cho các cổng của tầng Application, dùng trong unit test.
using Comink.Application.Identity.Abstractions;

namespace Comink.Application.Tests.Fakes;

/// <summary>
/// Bản giả của <see cref="IIdentityService"/>: lưu người dùng trong bộ nhớ,
/// cho phép dựng sẵn các tình huống (trùng email, tài khoản bị khóa, mật khẩu sai).
/// </summary>
public class FakeIdentityService : IIdentityService
{
    private readonly Dictionary<Guid, (string UserName, string Email, string Password, IdentityUserData Data)> _users = [];

    /// <summary>Mã lỗi mà <see cref="CreateUserAsync"/> sẽ trả về; mặc định là thành công.</summary>
    public IdentityFailure NextCreateFailure { get; set; } = IdentityFailure.None;

    /// <summary>Số lần <see cref="CreateUserAsync"/> được gọi.</summary>
    public int CreateCallCount { get; private set; }

    /// <summary>Thêm sẵn một người dùng với mật khẩu cho trước.</summary>
    public IdentityUserData AddUser(
        string userName,
        string email,
        string password,
        string displayName = "Người dùng thử",
        string accountStatus = "Active",
        IReadOnlyList<string>? roles = null)
    {
        var id = Guid.CreateVersion7();
        var data = new IdentityUserData(
            id,
            userName,
            email,
            displayName,
            Bio: string.Empty,
            AvatarUrl: null,
            CoverUrl: null,
            Location: null,
            DateOfBirth: null,
            FollowerCount: 0,
            FollowingCount: 0,
            FriendCount: 0,
            Language: "vi",
            AccountStatus: accountStatus,
            LockedReason: null,
            LockedAt: null,
            CreatedAt: new DateTimeOffset(2026, 10, 15, 10, 0, 0, TimeSpan.Zero));

        _users[id] = (userName, email, password, data);
        Roles[id] = roles ?? ["User"];
        return data;
    }

    /// <summary>Role gán cho từng người dùng.</summary>
    public Dictionary<Guid, IReadOnlyList<string>> Roles { get; } = [];

    /// <summary>Đổi trạng thái tài khoản (mô phỏng admin khóa/mở khóa tài khoản).</summary>
    public void SetAccountStatus(Guid userId, string accountStatus)
    {
        if (!_users.TryGetValue(userId, out var user))
        {
            throw new InvalidOperationException($"Không tìm thấy người dùng {userId} trong fake.");
        }

        _users[userId] = (user.UserName, user.Email, user.Password, user.Data with { AccountStatus = accountStatus });
    }

    public Task<IdentityOperationResult> CreateUserAsync(
        string userName,
        string email,
        string password,
        string displayName,
        CancellationToken cancellationToken = default)
    {
        CreateCallCount++;

        if (NextCreateFailure != IdentityFailure.None)
        {
            return Task.FromResult(IdentityOperationResult.Fail(NextCreateFailure));
        }

        // Kiểm tra trùng giống hành vi của Identity để test luồng thất bại.
        if (_users.Values.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.DuplicateEmail));
        }

        if (_users.Values.Any(u => string.Equals(u.UserName, userName, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.DuplicateUserName));
        }

        AddUser(userName, email, password, displayName);
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<IdentityUserData?> FindByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var match = _users.Values.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult<IdentityUserData?>(match.Data);
    }

    public Task<string?> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.ContainsKey(userId) ? $"verify-{userId}" : null);

    public Task<IdentityOperationResult> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default)
    {
        if (!_users.TryGetValue(userId, out var user) || token != $"verify-{userId}")
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.InvalidToken));
        }

        _users[userId] = (user.UserName, user.Email, user.Password, user.Data with { EmailConfirmed = true });
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<string?> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.ContainsKey(userId) ? $"reset-{userId}" : null);

    public Task<IdentityOperationResult> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        var match = _users.FirstOrDefault(u => string.Equals(u.Value.Email, email, StringComparison.OrdinalIgnoreCase));
        if (match.Value.Data is null || token != $"reset-{match.Key}")
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.InvalidToken));
        }

        _users[match.Key] = (match.Value.UserName, match.Value.Email, newPassword, match.Value.Data);
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<IdentityOperationResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (!_users.TryGetValue(userId, out var user))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.NotFound));
        }

        if (user.Password != currentPassword)
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.InvalidCurrentPassword));
        }

        _users[userId] = (user.UserName, user.Email, newPassword, user.Data);
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<IdentityOperationResult> UpdatePrivacySettingsAsync(
        Guid userId,
        PrivacySettingsUpdate update,
        CancellationToken cancellationToken = default)
    {
        if (!_users.TryGetValue(userId, out var user))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.NotFound));
        }

        var updated = user.Data with
        {
            Language = update.Language ?? user.Data.Language,
            ProfileVisibility = update.ProfileVisibility ?? user.Data.ProfileVisibility,
            DefaultPostVisibility = update.DefaultPostVisibility ?? user.Data.DefaultPostVisibility,
            WhoCanMessage = update.WhoCanMessage ?? user.Data.WhoCanMessage,
            WhoCanCall = update.WhoCanCall ?? user.Data.WhoCanCall,
            ShowOnlineStatus = update.ShowOnlineStatus ?? user.Data.ShowOnlineStatus,
            ShowReadReceipts = update.ShowReadReceipts ?? user.Data.ShowReadReceipts
        };

        _users[userId] = (user.UserName, user.Email, user.Password, updated);
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<IdentityUserData?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.TryGetValue(userId, out var user) ? user.Data : null);

    public Task<Guid?> ValidateCredentialsAsync(
        string emailOrUserName,
        string password,
        CancellationToken cancellationToken = default)
    {
        var match = _users.FirstOrDefault(u =>
            string.Equals(u.Value.Email, emailOrUserName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(u.Value.UserName, emailOrUserName, StringComparison.OrdinalIgnoreCase));

        // Không tiết lộ tài khoản có tồn tại: sai tài khoản và sai mật khẩu đều trả null.
        // Tài khoản bị khóa mà mật khẩu đúng vẫn trả id — AuthService tự quyết định mã lỗi
        // AUTH_ACCOUNT_LOCKED (giống IdentityService thật).
        if (match.Value.Data is null || match.Value.Password != password)
        {
            return Task.FromResult<Guid?>(null);
        }

        return Task.FromResult<Guid?>(match.Key);
    }

    public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Roles.TryGetValue(userId, out var roles) ? roles : (IReadOnlyList<string>)[]);

    public Task<IdentityOperationResult> UpdateProfileAsync(
        Guid userId,
        string? displayName,
        string? bio,
        string? location,
        DateOnly? dateOfBirth,
        string? avatarUrl = null,
        string? coverUrl = null,
        CancellationToken cancellationToken = default)
    {
        if (!_users.TryGetValue(userId, out var user))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.NotFound));
        }

        var updated = user.Data with
        {
            DisplayName = displayName ?? user.Data.DisplayName,
            Bio = bio ?? user.Data.Bio,
            Location = location ?? user.Data.Location,
            DateOfBirth = dateOfBirth ?? user.Data.DateOfBirth,
            AvatarUrl = avatarUrl is not null
                ? (string.IsNullOrWhiteSpace(avatarUrl) ? null : avatarUrl.Trim())
                : user.Data.AvatarUrl,
            CoverUrl = coverUrl is not null
                ? (string.IsNullOrWhiteSpace(coverUrl) ? null : coverUrl.Trim())
                : user.Data.CoverUrl
        };

        _users[userId] = (user.UserName, user.Email, user.Password, updated);
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<IdentityOperationResult> UpdateLanguageAsync(
        Guid userId,
        string language,
        CancellationToken cancellationToken = default)
    {
        if (!_users.TryGetValue(userId, out var user))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.NotFound));
        }

        _users[userId] = (user.UserName, user.Email, user.Password, user.Data with { Language = language });
        return Task.FromResult(IdentityOperationResult.Ok());
    }

    public Task<IReadOnlyList<AdminUserData>> ListUsersAsync(
        string? search,
        DateTimeOffset? cursorCreatedAt,
        Guid? cursorId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = _users.Values.Select(u => u.Data).AsEnumerable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.Email.ToLowerInvariant().Contains(term) ||
                u.UserName.ToLowerInvariant().Contains(term) ||
                u.DisplayName.ToLowerInvariant().Contains(term));
        }

        var result = query
            .OrderByDescending(u => u.CreatedAt)
            .ThenByDescending(u => u.Id)
            .Take(limit)
            .Select(u => new AdminUserData(
                u.Id,
                u.UserName,
                u.Email,
                u.DisplayName,
                u.AccountStatus,
                u.LockedReason,
                u.LockedAt,
                u.CreatedAt))
            .ToArray();

        return Task.FromResult<IReadOnlyList<AdminUserData>>(result);
    }

    public Task<string?> GetAccountStatusAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.TryGetValue(userId, out var user) ? user.Data.AccountStatus : null);

    public Task<IdentityOperationResult> SetAccountStatusAsync(
        Guid userId,
        string accountStatus,
        string? reason,
        Guid? changedBy,
        CancellationToken cancellationToken = default)
    {
        if (!_users.TryGetValue(userId, out var user))
        {
            return Task.FromResult(IdentityOperationResult.Fail(IdentityFailure.NotFound));
        }

        var updated = user.Data with
        {
            AccountStatus = accountStatus,
            LockedReason = string.Equals(accountStatus, "Locked", StringComparison.Ordinal) ? reason : null,
            LockedAt = string.Equals(accountStatus, "Locked", StringComparison.Ordinal)
                ? new DateTimeOffset(2026, 10, 24, 6, 0, 0, TimeSpan.Zero)
                : null
        };

        _users[userId] = (user.UserName, user.Email, user.Password, updated);
        return Task.FromResult(IdentityOperationResult.Ok());
    }
}
