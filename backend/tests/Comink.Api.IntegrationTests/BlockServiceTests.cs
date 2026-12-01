// Test tích hợp cho chặn / bỏ chặn người dùng trên PostgreSQL thật (NC Bảo mật).
using Comink.Application.Common;
using Comink.Application.Messaging.Dtos;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Messaging;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class BlockServiceTests : IntegrationTestBase
{
    public BlockServiceTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private static ApplicationUser NewUser(string userName, string displayName) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = userName,
        NormalizedUserName = userName.ToUpperInvariant(),
        Email = $"{userName}@test.local",
        NormalizedEmail = $"{userName}@test.local".ToUpperInvariant(),
        EmailConfirmed = true,
        CreatedAt = DateTimeOffset.UtcNow,
        Profile = new UserProfile { DisplayName = displayName, Bio = "Bio test" },
        Settings = new UserSettings()
    };

    private static BlockService Blocks(ApplicationDbContext db) => new(db);
    private static FriendshipService Friendships(ApplicationDbContext db) => new(db);
    private static FollowService Follows(ApplicationDbContext db) => new(db);
    private static UserDirectoryService Directory(ApplicationDbContext db) => new(db);
    private static PostService Posts(ApplicationDbContext db) => new(db);
    private static ConversationService Conversations(ApplicationDbContext db) =>
        new(db, new FakePresenceService(), new NullChatNotifier());
    private static MessageService Messages(ApplicationDbContext db) => new(db, new NullChatNotifier());

    [Fact]
    public async Task BlockUser_ClearsFriendshipAndFollows_AndRejectsSelfAndAdmin()
    {
        await using var db = await CreateDbContextAsync();
        var alice = NewUser("blk-alice", "Alice");
        var bob = NewUser("blk-bob", "Bob");
        var admin = NewUser("blk-admin", "Admin");
        var adminRole = new Microsoft.AspNetCore.Identity.IdentityRole<Guid>
        {
            Id = Guid.CreateVersion7(),
            Name = "Admin",
            NormalizedName = "ADMIN"
        };
        db.Users.AddRange(alice, bob, admin);
        db.Roles.Add(adminRole);
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>
        {
            UserId = admin.Id,
            RoleId = adminRole.Id
        });
        await db.SaveChangesAsync();

        // Thiết lập bạn bè + theo dõi 2 chiều
        var req = await Friendships(db).SendRequestAsync(alice.Id, bob.Id);
        Assert.True(req.Succeeded);
        Assert.True((await Friendships(db).AcceptAsync(bob.Id, req.Value!.Id)).Succeeded);
        Assert.True((await Follows(db).FollowAsync(alice.Id, bob.Id)).Succeeded);
        Assert.True((await Follows(db).FollowAsync(bob.Id, alice.Id)).Succeeded);

        var service = Blocks(db);

        // Tự chặn → SOCIAL_CANNOT_BLOCK_SELF
        var selfBlock = await service.BlockAsync(alice.Id, alice.Id);
        Assert.False(selfBlock.Succeeded);
        Assert.Equal(ErrorCodes.SocialCannotBlockSelf, selfBlock.ErrorCode);

        // Chặn Admin → 404 NOT_FOUND (ẩn tài khoản quản trị)
        var adminBlock = await service.BlockAsync(alice.Id, admin.Id);
        Assert.False(adminBlock.Succeeded);
        Assert.Equal(ErrorCodes.NotFound, adminBlock.ErrorCode);

        // Alice chặn Bob → thành công & idempotent
        Assert.True((await service.BlockAsync(alice.Id, bob.Id)).Succeeded);
        Assert.True((await service.BlockAsync(alice.Id, bob.Id)).Succeeded);

        // Kết bạn và theo dõi 2 chiều đều bị xóa; số đếm giảm về 0
        Assert.False(await db.Friendships.AnyAsync(
            f => (f.RequesterId == alice.Id && f.AddresseeId == bob.Id) ||
                 (f.RequesterId == bob.Id && f.AddresseeId == alice.Id)));
        Assert.False(await db.Follows.AnyAsync(
            f => (f.FollowerId == alice.Id && f.FolloweeId == bob.Id) ||
                 (f.FollowerId == bob.Id && f.FolloweeId == alice.Id)));

        var aliceProfile = await db.UserProfiles.AsNoTracking().FirstAsync(p => p.UserId == alice.Id);
        var bobProfile = await db.UserProfiles.AsNoTracking().FirstAsync(p => p.UserId == bob.Id);
        Assert.Equal(0, aliceProfile.FriendCount);
        Assert.Equal(0, aliceProfile.FollowerCount);
        Assert.Equal(0, aliceProfile.FollowingCount);
        Assert.Equal(0, bobProfile.FriendCount);
        Assert.Equal(0, bobProfile.FollowerCount);
        Assert.Equal(0, bobProfile.FollowingCount);

        var blockedPage = await service.GetBlockedAsync(alice.Id, null, 20);
        Assert.True(blockedPage.Succeeded);
        var entry = Assert.Single(blockedPage.Value!.Items);
        Assert.Equal(bob.Id, entry.Id);
    }

    [Fact]
    public async Task BlockUser_EnforcesTwoWayIsolation_AcrossSocialAndMessaging()
    {
        await using var db = await CreateDbContextAsync();
        var alice = NewUser("iso-alice", "Alice Isolate");
        var bob = NewUser("iso-bob", "Bob Isolate");
        db.Users.AddRange(alice, bob);
        await db.SaveChangesAsync();

        // Kết bạn và mở hội thoại 1–1 trước khi chặn
        var req = await Friendships(db).SendRequestAsync(alice.Id, bob.Id);
        await Friendships(db).AcceptAsync(bob.Id, req.Value!.Id);
        var direct = await Conversations(db).OpenDirectAsync(alice.Id, bob.Id);
        Assert.True(direct.Succeeded);
        var conversationId = direct.Value!.Conversation.Id;

        await Posts(db).CreateAsync(alice.Id, new CreatePostRequest("Bài public Alice", "Public", null, null));
        await Posts(db).CreateAsync(bob.Id, new CreatePostRequest("Bài public Bob", "Public", null, null));

        // Alice chặn Bob
        Assert.True((await Blocks(db).BlockAsync(alice.Id, bob.Id)).Succeeded);

        // 1) Tìm kiếm ẩn hai chiều
        Assert.Empty((await Directory(db).SearchAsync(bob.Id, "iso-alice", null, 20)).Value!.Items);
        Assert.Empty((await Directory(db).SearchAsync(alice.Id, "iso-bob", null, 20)).Value!.Items);

        // 2) Trang cá nhân: Bob thấy 404; Alice thấy trạng thái đã chặn
        var bobViewingAlice = await Directory(db).GetPublicProfileAsync(bob.Id, alice.Id);
        Assert.False(bobViewingAlice.Succeeded);
        Assert.Equal(ErrorCodes.NotFound, bobViewingAlice.ErrorCode);

        var aliceViewingBob = await Directory(db).GetPublicProfileAsync(alice.Id, bob.Id);
        Assert.True(aliceViewingBob.Succeeded);
        Assert.True(aliceViewingBob.Value!.Relationship.IsBlockedByMe);
        Assert.Null(aliceViewingBob.Value.Bio);

        // 3) Bài viết không còn hiện với cả hai phía
        Assert.Empty((await Posts(db).GetUserPostsAsync(bob.Id, alice.Id, null, 20)).Value!.Items);
        Assert.Empty((await Posts(db).GetUserPostsAsync(alice.Id, bob.Id, null, 20)).Value!.Items);

        // 4) Không thể gửi kết bạn hoặc theo dõi lại khi đang chặn
        Assert.Equal(ErrorCodes.SocialUserBlocked, (await Friendships(db).SendRequestAsync(bob.Id, alice.Id)).ErrorCode);
        Assert.Equal(ErrorCodes.SocialUserBlocked, (await Follows(db).FollowAsync(bob.Id, alice.Id)).ErrorCode);

        // 5) Chat 1–1 bị khóa gửi tin và mở mới; giữ lịch sử cũ và báo cờ chặn ở GetByIdAsync
        Assert.Equal(ErrorCodes.MessagingUserBlocked, (await Conversations(db).OpenDirectAsync(bob.Id, alice.Id)).ErrorCode);

        var aliceDetail = await Conversations(db).GetByIdAsync(alice.Id, conversationId);
        Assert.True(aliceDetail.Value!.IsBlockedByMe);
        Assert.False(aliceDetail.Value.IsBlockedByPeer);

        var bobDetail = await Conversations(db).GetByIdAsync(bob.Id, conversationId);
        Assert.False(bobDetail.Value!.IsBlockedByMe);
        Assert.True(bobDetail.Value.IsBlockedByPeer);

        var sendAlice = await Messages(db).SendAsync(alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "Chào", null));
        Assert.Equal(ErrorCodes.MessagingUserBlocked, sendAlice.ErrorCode);
        var sendBob = await Messages(db).SendAsync(bob.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "Alo", null));
        Assert.Equal(ErrorCodes.MessagingUserBlocked, sendBob.ErrorCode);

        // 6) Bỏ chặn: danh sách chặn trống, không tự kết bạn lại, có thể kết bạn lại từ đầu
        Assert.True((await Blocks(db).UnblockAsync(alice.Id, bob.Id)).Succeeded);
        Assert.Empty((await Blocks(db).GetBlockedAsync(alice.Id, null, 20)).Value!.Items);

        var profileAfter = await Directory(db).GetPublicProfileAsync(bob.Id, alice.Id);
        Assert.True(profileAfter.Succeeded);
        Assert.Equal(FriendshipRelation.None, profileAfter.Value!.Relationship.Friendship);
        Assert.False(profileAfter.Value.Relationship.IsBlockedByMe);

        var reRequest = await Friendships(db).SendRequestAsync(bob.Id, alice.Id);
        Assert.True(reRequest.Succeeded);
    }
}
