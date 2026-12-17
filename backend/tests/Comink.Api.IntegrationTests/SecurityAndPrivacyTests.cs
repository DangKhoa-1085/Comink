// Test tích hợp cho Đợt 1 — Bảo mật & Quyền riêng tư nâng cao:
// 1. 6 cài đặt quyền riêng tư (ProfileVisibility, DefaultPostVisibility, WhoCanMessage, WhoCanCall, ShowOnlineStatus, ShowReadReceipts)
// 2. Kiểm tra quyền truy cập từng hội thoại khi thành viên đã rời nhóm
// 3. Chống spam duplicate, SecurityHeadersMiddleware và RateLimiting (429 RATE_LIMIT_EXCEEDED)
using System.Net;
using System.Net.Http.Json;
using Comink.Api.Common;
using Comink.Application.Calls.Abstractions;
using Comink.Application.Calls.Dtos;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Messaging.Abstractions;
using Comink.Application.Messaging.Dtos;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Infrastructure.Calls;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Messaging;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class SecurityAndPrivacyTests : IntegrationTestBase
{
    public SecurityAndPrivacyTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private sealed class StubCallProvider : ICallProvider
    {
        public bool IsRecordingConfigured => false;
        public Task<string> CreateRoomAsync(string roomName, CancellationToken ct = default) => Task.FromResult(roomName);
        public Task<string> GenerateAccessTokenAsync(string roomName, string userId, string displayName, bool canPublish = true, CancellationToken ct = default) => Task.FromResult("tok");
        public Task EndRoomAsync(string roomName, CancellationToken ct = default) => Task.CompletedTask;
        public Task<CallRecordingStartResult> StartAudioRecordingAsync(string roomName, string filePath, CancellationToken ct = default) => Task.FromResult(new CallRecordingStartResult("egress-stub", filePath));
        public Task StopRecordingAsync(string egressId, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubCallNotifier : ICallNotifier
    {
        public Task CallIncomingAsync(IReadOnlyList<Guid> inviteeIds, CallDto call, CancellationToken ct = default) => Task.CompletedTask;
        public Task CallUpdatedAsync(IReadOnlyList<Guid> memberIds, CallDto call, CancellationToken ct = default) => Task.CompletedTask;
        public Task CallEndedAsync(IReadOnlyList<Guid> memberIds, CallEndedDto ended, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class ThresholdSpamProtection(int blockAfterCount = 3) : ISpamProtectionService
    {
        private readonly Dictionary<string, int> _counts = [];

        public Task<bool> IsDuplicateSpamAsync(Guid userId, string scope, string? content, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(content)) return Task.FromResult(false);
            var key = $"{scope}:{userId}:{content.Trim()}";
            _counts[key] = _counts.GetValueOrDefault(key) + 1;
            return Task.FromResult(_counts[key] >= blockAfterCount);
        }

        public Task<bool> TryAcquireCooldownAsync(string key, TimeSpan cooldown, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class FakeHostEnv(string envName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "Comink.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ApplicationUser NewUser(string userName, string displayName, UserSettings? settings = null) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = userName,
        NormalizedUserName = userName.ToUpperInvariant(),
        Email = $"{userName}@test.local",
        NormalizedEmail = $"{userName}@test.local".ToUpperInvariant(),
        EmailConfirmed = true,
        CreatedAt = DateTimeOffset.UtcNow,
        Profile = new UserProfile { DisplayName = displayName, Bio = "Bio riêng tư", Location = "TP.HCM" },
        Settings = settings ?? new UserSettings()
    };

    [Fact]
    public async Task ProfileVisibility_Friends_An_chi_tiet_bai_viet_va_album_voi_nguoi_la()
    {
        await using var db = await CreateDbContextAsync();
        var owner = NewUser("priv-owner", "Chủ tài khoản", new UserSettings { ProfileVisibility = "Friends" });
        var stranger = NewUser("priv-stranger", "Người lạ");
        var friend = NewUser("priv-friend", "Bạn thân");
        db.Users.AddRange(owner, stranger, friend);
        db.Friendships.Add(new Friendship
        {
            RequesterId = owner.Id,
            AddresseeId = friend.Id,
            Status = FriendshipStatus.Accepted,
            RespondedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var posts = new PostService(db);
        var albums = new AlbumService(db);
        var directory = new UserDirectoryService(db);

        await posts.CreateAsync(owner.Id, new CreatePostRequest("Bài công khai", "Public", null, null));
        await albums.CreateAsync(owner.Id, new CreateAlbumRequest("Album công khai", null, "Public"));

        // Người lạ chỉ thấy hồ sơ tối thiểu, bị đánh dấu IsPrivateRestricted, bài viết & album rỗng.
        var strangerProfile = await directory.GetPublicProfileAsync(stranger.Id, owner.Id);
        Assert.True(strangerProfile.Succeeded);
        Assert.True(strangerProfile.Value!.IsPrivateRestricted);
        Assert.Null(strangerProfile.Value.Bio);
        Assert.Null(strangerProfile.Value.Location);

        var strangerPosts = await posts.GetUserPostsAsync(stranger.Id, owner.Id, null, 20);
        Assert.Empty(strangerPosts.Value!.Items);

        var strangerAlbums = await albums.GetUserAlbumsAsync(stranger.Id, owner.Id);
        Assert.Empty(strangerAlbums.Value!);

        // Bạn bè xem đầy đủ hồ sơ, bài viết và album.
        var friendProfile = await directory.GetPublicProfileAsync(friend.Id, owner.Id);
        Assert.False(friendProfile.Value!.IsPrivateRestricted);
        Assert.Equal("Bio riêng tư", friendProfile.Value.Bio);

        var friendPosts = await posts.GetUserPostsAsync(friend.Id, owner.Id, null, 20);
        Assert.Single(friendPosts.Value!.Items);

        var friendAlbums = await albums.GetUserAlbumsAsync(friend.Id, owner.Id);
        Assert.Single(friendAlbums.Value!);
    }

    [Fact]
    public async Task WhoCanMessage_va_WhoCanCall_ap_dung_dung_che_do_Everyone_Friends_Nobody()
    {
        await using var db = await CreateDbContextAsync();
        var nobodyTarget = NewUser("msg-nobody", "Không nhận tin", new UserSettings { WhoCanMessage = "Nobody", WhoCanCall = "Nobody" });
        var everyoneTarget = NewUser("msg-all", "Nhận mọi người", new UserSettings { WhoCanMessage = "Everyone", WhoCanCall = "Everyone" });
        var friendsOnlyTarget = NewUser("msg-friends", "Chỉ bạn bè", new UserSettings { WhoCanMessage = "Friends", WhoCanCall = "Friends" });
        var caller = NewUser("msg-caller", "Người gọi");
        db.Users.AddRange(nobodyTarget, everyoneTarget, friendsOnlyTarget, caller);
        await db.SaveChangesAsync();

        var conversations = new ConversationService(db, new FakePresenceService(), new NullChatNotifier());
        var callService = new CallService(
            db,
            new StubCallProvider(),
            new StubCallNotifier(),
            Options.Create(new LiveKitOptions { ApiKey = "k", ApiSecret = "s" }),
            NullLogger<CallService>.Instance);

        // Nobody → 403 PRIVACY_MESSAGE_RESTRICTED
        var openNobody = await conversations.OpenDirectAsync(caller.Id, nobodyTarget.Id);
        Assert.False(openNobody.Succeeded);
        Assert.Equal(ErrorCodes.PrivacyMessageRestricted, openNobody.ErrorCode);

        // Friends → người lạ bị từ chối MESSAGING_NOT_FRIENDS
        var openFriends = await conversations.OpenDirectAsync(caller.Id, friendsOnlyTarget.Id);
        Assert.False(openFriends.Succeeded);
        Assert.Equal(ErrorCodes.MessagingNotFriends, openFriends.ErrorCode);

        // Everyone → người lạ vẫn mở chat & gọi 1-1 được
        var openAll = await conversations.OpenDirectAsync(caller.Id, everyoneTarget.Id);
        Assert.True(openAll.Succeeded);

        var convId = openAll.Value!.Conversation.Id;
        var callAllowed = await callService.StartAsync(caller.Id, new StartCallRequest(convId, "Audio"));
        Assert.True(callAllowed.Succeeded);

        // Nếu đối phương đổi sang Nobody → cuộc gọi mới bị chặn PRIVACY_CALL_RESTRICTED
        var settings = await db.UserSettings.FirstAsync(s => s.UserId == everyoneTarget.Id);
        settings.WhoCanCall = "Nobody";
        await db.SaveChangesAsync();

        // Kết thúc cuộc gọi đang active trước khi thử cuộc gọi mới
        await callService.EndAsync(caller.Id, callAllowed.Value!.Id);

        var callBlocked = await callService.StartAsync(caller.Id, new StartCallRequest(convId, "Audio"));
        Assert.False(callBlocked.Succeeded);
        Assert.Equal(ErrorCodes.PrivacyCallRestricted, callBlocked.ErrorCode);
    }

    [Fact]
    public async Task ShowOnlineStatus_va_ShowReadReceipts_an_trang_thai_voi_nguoi_khac()
    {
        await using var db = await CreateDbContextAsync();
        var alice = NewUser("pres-alice", "Alice", new UserSettings { ShowOnlineStatus = false, ShowReadReceipts = false });
        var bob = NewUser("pres-bob", "Bob", new UserSettings { ShowOnlineStatus = true, ShowReadReceipts = true });
        db.Users.AddRange(alice, bob);
        db.Friendships.Add(new Friendship
        {
            RequesterId = alice.Id,
            AddresseeId = bob.Id,
            Status = FriendshipStatus.Accepted,
            RespondedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var notifier = new RecordingChatNotifier();
        var presence = new FakePresenceService();
        presence.SetStatus(alice.Id, true);
        presence.SetStatus(bob.Id, true);
        var conversations = new ConversationService(db, presence, notifier);
        var messages = new MessageService(db, notifier);

        var conv = await conversations.OpenDirectAsync(alice.Id, bob.Id);
        Assert.True(conv.Succeeded);
        var convId = conv.Value!.Conversation.Id;

        // Bob xem chi tiết hội thoại: Alice tắt ShowOnlineStatus nên IsOnline phải là false;
        // còn Bob bật ShowOnlineStatus nên khi Alice xem, Bob vẫn IsOnline = true.
        var byBob = await conversations.GetByIdAsync(bob.Id, convId);
        Assert.False(byBob.Value!.Members.First(m => m.UserId == alice.Id).IsOnline);

        var byAlice = await conversations.GetByIdAsync(alice.Id, convId);
        Assert.True(byAlice.Value!.Members.First(m => m.UserId == bob.Id).IsOnline);

        // Bob gửi tin, Alice đọc: do Alice tắt ShowReadReceipts nên MessageReadAsync chỉ phát về [alice.Id].
        var sent = await messages.SendAsync(bob.Id, convId, new SendMessageRequest(Guid.NewGuid(), "Chào Alice", null));
        Assert.True(sent.Succeeded);

        var mark = await conversations.MarkReadAsync(alice.Id, convId, sent.Value!.Message.Id);
        Assert.True(mark.Succeeded);
        Assert.Single(notifier.Reads);
        Assert.Equal([alice.Id], notifier.Reads[0].Members);
    }

    [Fact]
    public async Task LeftMember_bi_chan_moi_thao_tac_hoi_thoai()
    {
        await using var db = await CreateDbContextAsync();
        var owner = NewUser("grp-owner", "Trưởng nhóm");
        var member = NewUser("grp-mem", "Thành viên");
        var third = NewUser("grp-3", "Bạn 3");
        db.Users.AddRange(owner, member, third);
        db.Friendships.AddRange(
            new Friendship { RequesterId = owner.Id, AddresseeId = member.Id, Status = FriendshipStatus.Accepted, RespondedAt = DateTimeOffset.UtcNow },
            new Friendship { RequesterId = owner.Id, AddresseeId = third.Id, Status = FriendshipStatus.Accepted, RespondedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var notifier = new NullChatNotifier();
        var conversations = new ConversationService(db, new FakePresenceService(), notifier);
        var messages = new MessageService(db, notifier);
        var pins = new PinnedMessageService(db, notifier);

        var group = await conversations.CreateGroupAsync(owner.Id, new CreateGroupConversationRequest("Nhóm K22", [member.Id, third.Id]));
        Assert.True(group.Succeeded);
        var convId = group.Value!.Id;

        var msg = await messages.SendAsync(owner.Id, convId, new SendMessageRequest(Guid.NewGuid(), "Chào nhóm", null));
        Assert.True(msg.Succeeded);

        // Thành viên rời nhóm
        var left = await conversations.LeaveGroupAsync(member.Id, convId);
        Assert.True(left.Succeeded);

        // Sau khi rời nhóm: gửi tin, đọc tin, ghim tin đều trả CONVERSATION_NOT_FOUND
        var sendAfter = await messages.SendAsync(member.Id, convId, new SendMessageRequest(Guid.NewGuid(), "Cố gửi", null));
        Assert.Equal(ErrorCodes.ConversationNotFound, sendAfter.ErrorCode);

        var listAfter = await messages.GetHistoryAsync(member.Id, convId, null, null, 20);
        Assert.Equal(ErrorCodes.ConversationNotFound, listAfter.ErrorCode);

        var pinAfter = await pins.PinAsync(member.Id, convId, msg.Value!.Message.Id);
        Assert.Equal(ErrorCodes.ConversationNotFound, pinAfter.ErrorCode);
    }

    [Fact]
    public async Task SpamProtection_chan_gui_lap_noi_dung_lien_tiep()
    {
        await using var db = await CreateDbContextAsync();
        var user = NewUser("spam-user", "User Spam");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var posts = new PostService(db, new ThresholdSpamProtection(blockAfterCount: 3));

        var p1 = await posts.CreateAsync(user.Id, new CreatePostRequest("Mua bán giá rẻ", "Public", null, null));
        var p2 = await posts.CreateAsync(user.Id, new CreatePostRequest("Mua bán giá rẻ", "Public", null, null));
        var p3 = await posts.CreateAsync(user.Id, new CreatePostRequest("Mua bán giá rẻ", "Public", null, null));

        Assert.True(p1.Succeeded);
        Assert.True(p2.Succeeded);
        Assert.False(p3.Succeeded);
        Assert.Equal(ErrorCodes.SpamDetected, p3.ErrorCode);
    }

    [Fact]
    public async Task RateLimiting_va_SecurityHeaders_hoat_dong_qua_HTTP()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:Enabled"] = "true",
                ["RateLimiting:AuthPermitPerMinute"] = "2"
            })
            .Build();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IHostEnvironment>(new FakeHostEnv(Environments.Production));
        builder.Services.AddCominkRateLimiting(config);
        builder.Services.AddRouting();

        await using var app = builder.Build();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseRateLimiter();
        app.MapPost("/test-auth", () => Results.Ok(new { ok = true }))
            .RequireRateLimiting(RateLimitingExtensions.AuthStrictPolicy);

        await app.StartAsync();
        var client = app.GetTestClient();

        var r1 = await client.PostAsync("/test-auth", null);
        var r2 = await client.PostAsync("/test-auth", null);
        var r3 = await client.PostAsync("/test-auth", null);

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, r3.StatusCode);

        // Kiểm tra các HTTP Security Headers chuẩn
        Assert.True(r1.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", nosniff);
        Assert.True(r1.Headers.TryGetValues("X-Frame-Options", out var xfo));
        Assert.Contains("DENY", xfo);
        Assert.True(r1.Headers.Contains("Referrer-Policy"));
        Assert.True(r1.Headers.Contains("Permissions-Policy"));

        var problem = await r3.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        Assert.NotNull(problem);
        Assert.Equal(ErrorCodes.RateLimitExceeded, problem!["code"]?.ToString());
    }
}
