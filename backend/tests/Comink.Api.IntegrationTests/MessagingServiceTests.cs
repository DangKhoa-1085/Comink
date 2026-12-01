// Test tích hợp cho nhắn tin: mở hội thoại 1–1, gửi tin idempotent, lịch sử và quyền truy cập
// (docs/05_api_contract.md mục 8, docs/tasks/phase3_messaging.md mục 4.8).
using Comink.Application.Common;
using Comink.Application.Messaging.Abstractions;
using Comink.Application.Messaging.Dtos;
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Messaging;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class MessagingServiceTests : IntegrationTestBase
{
    public MessagingServiceTests(PostgresFixture fixture) : base(fixture)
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
        Profile = new UserProfile { DisplayName = displayName },
        Settings = new UserSettings()
    };

    private async Task<(ApplicationDbContext Db, ApplicationUser First, ApplicationUser Second)> CreatePairAsync(
        bool areFriends = true)
    {
        var db = await CreateDbContextAsync();
        var first = NewUser("alice", "Alice");
        var second = NewUser("bob", "Bob");
        db.Users.AddRange(first, second);

        if (areFriends)
        {
            db.Friendships.Add(new Friendship
            {
                RequesterId = first.Id,
                AddresseeId = second.Id,
                Status = FriendshipStatus.Accepted,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }

        await db.SaveChangesAsync();
        return (db, first, second);
    }

    private static ConversationService Conversations(ApplicationDbContext db) =>
        new(db, new FakePresenceService(), new NullChatNotifier());

    private static MessageService Messages(ApplicationDbContext db) => new(db, new NullChatNotifier());

    [Fact]
    public async Task OpenDirect_WhenFriends_CreatesConversationWithTwoMembers()
    {
        var (db, alice, bob) = await CreatePairAsync();

        var result = await Conversations(db).OpenDirectAsync(alice.Id, bob.Id);

        Assert.True(result.Succeeded);
        Assert.True(result.Value!.WasCreated);
        Assert.Equal(2, result.Value.Conversation.Members.Count);
        Assert.Equal(nameof(ConversationType.Direct), result.Value.Conversation.Type);
    }

    [Fact]
    public async Task OpenDirect_SecondTime_ReturnsSameConversationForBothSides()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var service = Conversations(db);

        var created = await service.OpenDirectAsync(alice.Id, bob.Id);
        var againByAlice = await service.OpenDirectAsync(alice.Id, bob.Id);
        var againByBob = await service.OpenDirectAsync(bob.Id, alice.Id);

        Assert.True(againByAlice.Succeeded);
        Assert.False(againByAlice.Value!.WasCreated);
        Assert.Equal(created.Value!.Conversation.Id, againByAlice.Value.Conversation.Id);

        // Khoá direct_key phải đối xứng: phía kia mở cũng ra đúng hội thoại đó.
        Assert.Equal(created.Value.Conversation.Id, againByBob.Value!.Conversation.Id);
    }

    [Fact]
    public async Task OpenDirect_WhenNotFriends_IsForbidden()
    {
        var (db, alice, bob) = await CreatePairAsync(areFriends: false);

        var result = await Conversations(db).OpenDirectAsync(alice.Id, bob.Id);

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.MessagingNotFriends, result.ErrorCode);
    }

    [Fact]
    public async Task OpenDirect_WithSelf_IsRejected()
    {
        var (db, alice, _) = await CreatePairAsync();

        var result = await Conversations(db).OpenDirectAsync(alice.Id, alice.Id);

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.MessagingCannotMessageSelf, result.ErrorCode);
    }

    [Fact]
    public async Task Send_SavesMessageAndUpdatesConversationPointer()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversation = await Conversations(db).OpenDirectAsync(alice.Id, bob.Id);
        var conversationId = conversation.Value!.Conversation.Id;

        var result = await Messages(db).SendAsync(
            alice.Id,
            conversationId,
            new SendMessageRequest(Guid.CreateVersion7(), "Xin chào Bob", null));

        Assert.True(result.Succeeded);
        Assert.True(result.Value!.WasCreated);
        Assert.Equal("Xin chào Bob", result.Value.Message.Content);
        Assert.Equal(nameof(MessageType.Text), result.Value.Message.Type);

        var stored = await db.Conversations.FindAsync(conversationId);
        Assert.Equal(result.Value.Message.Id, stored!.LastMessageId);
        Assert.NotNull(stored.LastMessageAt);
    }

    [Fact]
    public async Task Send_SameClientMessageId_ReturnsExistingMessageOnce()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;
        var clientMessageId = Guid.CreateVersion7();

        var first = await Messages(db).SendAsync(
            alice.Id, conversationId, new SendMessageRequest(clientMessageId, "Chỉ một lần", null));
        var second = await Messages(db).SendAsync(
            alice.Id, conversationId, new SendMessageRequest(clientMessageId, "Chỉ một lần", null));

        Assert.True(first.Value!.WasCreated);
        Assert.False(second.Value!.WasCreated);
        Assert.Equal(first.Value.Message.Id, second.Value.Message.Id);

        var count = db.Messages.Count(m => m.ConversationId == conversationId);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Send_WithoutContentOrMedia_IsRejected()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var result = await Messages(db).SendAsync(
            alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "   ", null));

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.MessageContentRequired, result.ErrorCode);
    }

    [Fact]
    public async Task Send_ByNonMember_IsRejectedAsNotFound()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var outsider = NewUser("mallory", "Mallory");
        db.Users.Add(outsider);
        await db.SaveChangesAsync();

        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var result = await Messages(db).SendAsync(
            outsider.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "Tôi chen vào", null));

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.ConversationNotFound, result.ErrorCode);
    }

    [Fact]
    public async Task History_ForNonMember_IsRejectedAsNotFound()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var outsider = NewUser("mallory", "Mallory");
        db.Users.Add(outsider);
        await db.SaveChangesAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var result = await Messages(db).GetHistoryAsync(outsider.Id, conversationId, null, null, 20);

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.ConversationNotFound, result.ErrorCode);
    }

    [Fact]
    public async Task History_ReturnsNewestFirst_AndPagesBackwards()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;
        var messages = Messages(db);

        for (var index = 1; index <= 3; index++)
        {
            await messages.SendAsync(
                alice.Id,
                conversationId,
                new SendMessageRequest(Guid.CreateVersion7(), $"tin {index}", null));
        }

        var firstPage = await messages.GetHistoryAsync(alice.Id, conversationId, null, null, 2);

        Assert.True(firstPage.Succeeded);
        Assert.Equal(2, firstPage.Value!.Items.Count);
        Assert.True(firstPage.Value.HasMore);
        // Mới nhất trước (cuộn lên tải thêm).
        Assert.Equal("tin 3", firstPage.Value.Items[0].Content);

        var secondPage = await messages.GetHistoryAsync(
            alice.Id, conversationId, firstPage.Value.NextCursor, null, 2);

        Assert.True(secondPage.Succeeded);
        Assert.Single(secondPage.Value!.Items);
        Assert.Equal("tin 1", secondPage.Value.Items[0].Content);
    }

    [Fact]
    public async Task History_AfterCursor_ReturnsOnlyNewerMessages()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;
        var messages = Messages(db);

        var first = await messages.SendAsync(
            alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "tin 1", null));

        var cursorCreatedAt = first.Value!.Message.CreatedAt;
        var cursorId = first.Value.Message.Id;
        var cursor = CursorCodec.Encode(cursorCreatedAt, cursorId);

        // Đồng bộ sau khi mất kết nối: chỉ lấy tin mới hơn mốc, cũ nhất trước.
        await messages.SendAsync(
            bob.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "tin 2", null));
        await messages.SendAsync(
            bob.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "tin 3", null));

        var result = await messages.GetHistoryAsync(alice.Id, conversationId, null, cursor, 20);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Value!.Items.Count);
        Assert.Equal("tin 2", result.Value.Items[0].Content);
        Assert.Equal("tin 3", result.Value.Items[1].Content);
    }

    [Fact]
    public async Task History_WithBothCursors_IsRejected()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var result = await Messages(db).GetHistoryAsync(alice.Id, conversationId, "x", "y", 20);

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.ValidationFailed, result.ErrorCode);
    }

    [Fact]
    public async Task Send_NotifiesEveryMemberOfTheConversation()
    {
        // Lỗi thật đã gặp khi kiểm thử GĐ 3: chỉ phát vào group hội thoại, mà client chỉ vào group
        // lúc kết nối → hội thoại tạo sau đó thì phải tải lại trang mới thấy tin.
        // Nay phải phát cho TẤT CẢ thành viên (group user:{id} luôn có sẵn).
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;
        var notifier = new RecordingChatNotifier();
        var service = new MessageService(db, notifier);

        var sent = await service.SendAsync(
            alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "xin chào", null));

        var call = Assert.Single(notifier.Messages);
        Assert.Equal(conversationId, call.ConversationId);
        Assert.Equal(sent.Value!.Message.Id, call.MessageId);
        Assert.Equal(2, call.Members.Count);
        Assert.Contains(alice.Id, call.Members);
        Assert.Contains(bob.Id, call.Members);
    }

    [Fact]
    public async Task Send_PushesOnlyToOtherMembers()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;
        var push = new FakeNotificationService();
        var service = new MessageService(db, new NullChatNotifier(), push);

        await service.SendAsync(
            alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "push nhé", null));

        var pushed = Assert.Single(push.Pushes);
        Assert.DoesNotContain(alice.Id, pushed.UserIds);
        Assert.Contains(bob.Id, pushed.UserIds);
        Assert.Equal("Tin nhắn mới", pushed.Title);
        Assert.Contains("push nhé", pushed.Body);
        Assert.True(pushed.HighPriority);
        Assert.Equal(conversationId.ToString(), pushed.Data!["conversationId"]);
    }

    [Fact]
    public async Task GetActiveConversationIds_OnlyReturnsMemberships()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var aliceIds = await Conversations(db).GetActiveConversationIdsAsync(alice.Id);
        var outsiderIds = await Conversations(db).GetActiveConversationIdsAsync(Guid.CreateVersion7());

        Assert.Contains(conversationId, aliceIds);
        Assert.Empty(outsiderIds);
    }

    [Fact]
    public async Task GroupManagement_AddKickAvatarAndOwnerTransferOnLeave()
    {
        var db = await CreateDbContextAsync();
        var owner = NewUser("owner", "Nhóm trưởng");
        var memberA = NewUser("member_a", "Thành viên A");
        var memberB = NewUser("member_b", "Thành viên B");
        var memberC = NewUser("member_c", "Thành viên C");
        db.Users.AddRange(owner, memberA, memberB, memberC);

        foreach (var target in new[] { memberA, memberB, memberC })
        {
            db.Friendships.Add(new Friendship
            {
                RequesterId = owner.Id,
                AddresseeId = target.Id,
                Status = FriendshipStatus.Accepted,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        await db.SaveChangesAsync();

        var service = Conversations(db);
        var created = await service.CreateGroupAsync(
            owner.Id,
            new CreateGroupConversationRequest("Nhóm đồ án", [memberA.Id, memberB.Id]));
        Assert.True(created.Succeeded);
        var groupId = created.Value!.Id;
        Assert.Contains(created.Value.Members, m => m.UserId == owner.Id && m.Role == "Owner");

        // 1) Cập nhật avatar và tên nhóm
        var updated = await service.UpdateGroupAsync(
            memberA.Id,
            groupId,
            new UpdateGroupConversationRequest("Nhóm KTPM", "https://cdn.example/group.png"));
        Assert.True(updated.Succeeded);
        Assert.Equal("Nhóm KTPM", updated.Value!.Title);
        Assert.Equal("https://cdn.example/group.png", updated.Value.AvatarUrl);

        // 2) Thêm thành viên mới sau khi tạo nhóm
        var added = await service.AddGroupMembersAsync(
            owner.Id,
            groupId,
            new AddGroupMembersRequest([memberC.Id]));
        Assert.True(added.Succeeded);
        Assert.Equal(4, added.Value!.Members.Count);

        // 3) Thành viên thường không được phép kick → Forbidden; nhóm trưởng kick được
        var nonOwnerKick = await service.RemoveGroupMemberAsync(memberA.Id, groupId, memberB.Id);
        Assert.False(nonOwnerKick.Succeeded);
        Assert.Equal(ErrorCodes.Forbidden, nonOwnerKick.ErrorCode);

        var ownerKick = await service.RemoveGroupMemberAsync(owner.Id, groupId, memberB.Id);
        Assert.True(ownerKick.Succeeded);
        Assert.DoesNotContain(ownerKick.Value!.Members, m => m.UserId == memberB.Id);

        // 4) Thêm lại người vừa bị kick → kích hoạt lại dòng thành viên cũ
        var readded = await service.AddGroupMembersAsync(
            owner.Id,
            groupId,
            new AddGroupMembersRequest([memberB.Id]));
        Assert.True(readded.Succeeded);
        Assert.Equal(4, readded.Value!.Members.Count);

        // 5) Nhóm trưởng rời nhóm → tự chuyển quyền Owner cho thành viên tiếp theo
        var left = await service.LeaveGroupAsync(owner.Id, groupId);
        Assert.True(left.Succeeded);

        var afterLeave = await service.GetByIdAsync(memberA.Id, groupId);
        Assert.True(afterLeave.Succeeded);
        Assert.DoesNotContain(afterLeave.Value!.Members, m => m.UserId == owner.Id);
        Assert.Contains(afterLeave.Value.Members, m => m.UserId == memberA.Id && m.Role == "Owner");
    }

    [Fact]
    public async Task GetMedia_ReturnsSentImagesExcludingRecalled_WithPaginationAndAuthCheck()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var outsider = NewUser("outsider", "Người lạ");
        db.Users.Add(outsider);
        await db.SaveChangesAsync();

        var conversationId = (await Conversations(db).OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var img1 = new Comink.Infrastructure.Persistence.Entities.MediaAsset
        {
            OwnerId = alice.Id,
            ProviderPublicId = "msg/img1",
            Url = "https://cdn.example/img1.jpg",
            ThumbnailUrl = "https://cdn.example/img1-thumb.jpg",
            MimeType = "image/jpeg",
            SizeBytes = 1024,
            Context = Comink.Domain.Enums.MediaContext.Message,
        };
        var img2 = new Comink.Infrastructure.Persistence.Entities.MediaAsset
        {
            OwnerId = bob.Id,
            ProviderPublicId = "msg/img2",
            Url = "https://cdn.example/img2.jpg",
            MimeType = "image/jpeg",
            SizeBytes = 2048,
            Context = Comink.Domain.Enums.MediaContext.Message,
        };
        var imgRecalled = new Comink.Infrastructure.Persistence.Entities.MediaAsset
        {
            OwnerId = alice.Id,
            ProviderPublicId = "msg/img3",
            Url = "https://cdn.example/img3.jpg",
            MimeType = "image/jpeg",
            SizeBytes = 512,
            Context = Comink.Domain.Enums.MediaContext.Message,
        };
        db.MediaAssets.AddRange(img1, img2, imgRecalled);
        await db.SaveChangesAsync();

        var service = Messages(db);
        await service.SendAsync(alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), null, [img1.Id]));
        var second = await service.SendAsync(bob.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), "Ảnh 2", [img2.Id]));
        var recalled = await service.SendAsync(alice.Id, conversationId, new SendMessageRequest(Guid.CreateVersion7(), null, [imgRecalled.Id]));
        await service.RecallAsync(alice.Id, conversationId, recalled.Value!.Message.Id);

        var forbidden = await service.GetMediaAsync(outsider.Id, conversationId, null, 20);
        Assert.False(forbidden.Succeeded);
        Assert.Equal(ErrorCodes.ConversationNotFound, forbidden.ErrorCode);

        var page1 = await service.GetMediaAsync(alice.Id, conversationId, null, 1);
        Assert.True(page1.Succeeded);
        Assert.True(page1.Value!.HasMore);
        var item1 = Assert.Single(page1.Value.Items);
        Assert.Equal(img2.Id, item1.MediaId);
        Assert.Equal(second.Value!.Message.Id, item1.MessageId);

        var page2 = await service.GetMediaAsync(alice.Id, conversationId, page1.Value.NextCursor, 1);
        Assert.True(page2.Succeeded);
        Assert.False(page2.Value!.HasMore);
        var item2 = Assert.Single(page2.Value.Items);
        Assert.Equal(img1.Id, item2.MediaId);

        // Lọc theo loại Video/File trả rỗng khi hội thoại chỉ có ảnh
        var videosOnly = await service.GetMediaAsync(alice.Id, conversationId, null, 10, "Video");
        Assert.True(videosOnly.Succeeded);
        Assert.Empty(videosOnly.Value!.Items);
    }

    [Fact]
    public async Task ConversationPreferences_PinLimitCategoryAndUnread_WorkPerUser()
    {
        await using var db = await CreateDbContextAsync();
        var alice = NewUser("pref-alice", "Alice");
        var peers = Enumerable.Range(1, 6)
            .Select(i => NewUser($"pref-p{i}", $"Peer {i}"))
            .ToList();
        db.Users.Add(alice);
        db.Users.AddRange(peers);

        foreach (var peer in peers)
        {
            db.Friendships.Add(new Comink.Infrastructure.Persistence.Entities.Friendship
            {
                RequesterId = alice.Id,
                AddresseeId = peer.Id,
                Status = Comink.Domain.Enums.FriendshipStatus.Accepted
            });
        }
        await db.SaveChangesAsync();

        var convService = Conversations(db);
        var msgService = Messages(db);
        var convIds = new List<Guid>();
        foreach (var peer in peers)
        {
            var opened = await convService.OpenDirectAsync(alice.Id, peer.Id);
            convIds.Add(opened.Value!.Conversation.Id);
        }

        // 1) Ghim tối đa 5 hội thoại; hội thoại thứ 6 báo lỗi CONVERSATION_PIN_LIMIT_REACHED
        for (var i = 0; i < 5; i++)
        {
            var pinRes = await convService.SetPinAsync(alice.Id, convIds[i], true);
            Assert.True(pinRes.Succeeded);
            Assert.True(pinRes.Value!.IsPinned);
        }

        var overLimit = await convService.SetPinAsync(alice.Id, convIds[5], true);
        Assert.False(overLimit.Succeeded);
        Assert.Equal(ErrorCodes.ConversationPinLimitReached, overLimit.ErrorCode);

        // Bỏ ghim 1 cuộc thì ghim cuộc thứ 6 thành công
        Assert.True((await convService.SetPinAsync(alice.Id, convIds[0], false)).Succeeded);
        Assert.True((await convService.SetPinAsync(alice.Id, convIds[5], true)).Succeeded);

        // Danh sách hội thoại đưa các cuộc ghim lên đầu, người kia (peer 6) không bị ghim theo
        var aliceList = await convService.GetMyConversationsAsync(alice.Id, null, 20);
        Assert.True(aliceList.Succeeded);
        Assert.Equal(5, aliceList.Value!.Items.Count(c => c.IsPinned));
        Assert.False(aliceList.Value.Items[^1].IsPinned);

        var peer6List = await convService.GetMyConversationsAsync(peers[5].Id, null, 20);
        Assert.True(peer6List.Succeeded);
        Assert.False(Assert.Single(peer6List.Value!.Items).IsPinned);

        // 2) Phân loại và lọc theo Category
        var tagRes = await convService.SetCategoryAsync(alice.Id, convIds[0], "Work");
        Assert.True(tagRes.Succeeded);
        Assert.Equal("Work", tagRes.Value!.Category);

        var workOnly = await convService.GetMyConversationsAsync(alice.Id, null, 20, "Work");
        Assert.True(workOnly.Succeeded);
        var workItem = Assert.Single(workOnly.Value!.Items);
        Assert.Equal(convIds[0], workItem.Id);
        Assert.Equal("Work", workItem.Category);

        // 3) Đánh dấu chưa đọc thủ công → bật IsMarkedUnread; gửi tin mới tự xóa cờ
        var unreadOn = await convService.SetUnreadAsync(alice.Id, convIds[0], true);
        Assert.True(unreadOn.Succeeded);
        Assert.True(unreadOn.Value!.IsMarkedUnread);

        var listUnread = await convService.GetMyConversationsAsync(alice.Id, null, 20);
        Assert.True(listUnread.Value!.Items.First(c => c.Id == convIds[0]).IsMarkedUnread);

        await msgService.SendAsync(alice.Id, convIds[0], new SendMessageRequest(Guid.CreateVersion7(), "Mình đã đọc và trả lời", null));
        var detail = await convService.GetByIdAsync(alice.Id, convIds[0]);
        Assert.False(detail.Value!.IsMarkedUnread);
    }

    [Fact]
    public async Task HideConversation_PinProtectionAndChangePin_WorkEndToEnd()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var convService = Conversations(db);
        var convId = (await convService.OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        // Lần đầu ẩn mà không truyền PIN → HIDDEN_CHAT_PIN_REQUIRED
        var noPin = await convService.SetHiddenAsync(alice.Id, convId, true, null);
        Assert.False(noPin.Succeeded);
        Assert.Equal(ErrorCodes.HiddenChatPinRequired, noPin.ErrorCode);

        // Lần đầu ẩn với PIN 4 số hợp lệ
        var hideOk = await convService.SetHiddenAsync(alice.Id, convId, true, "2580");
        Assert.True(hideOk.Succeeded);
        Assert.True(hideOk.Value!.IsHidden);

        // Hội thoại biến mất khỏi danh sách chính của Alice nhưng Bob vẫn thấy bình thường
        var aliceMain = await convService.GetMyConversationsAsync(alice.Id, null, 20);
        Assert.DoesNotContain(aliceMain.Value!.Items, c => c.Id == convId);
        var bobMain = await convService.GetMyConversationsAsync(bob.Id, null, 20);
        Assert.Contains(bobMain.Value!.Items, c => c.Id == convId);

        var status = await convService.GetHiddenStatusAsync(alice.Id);
        Assert.True(status.Value!.HasPin);
        Assert.Equal(1, status.Value.HiddenCount);

        // Nhập sai PIN → HIDDEN_CHAT_PIN_INVALID
        var wrongPin = await convService.GetHiddenConversationsAsync(alice.Id, "0000");
        Assert.False(wrongPin.Succeeded);
        Assert.Equal(ErrorCodes.HiddenChatPinInvalid, wrongPin.ErrorCode);

        // Nhập đúng PIN → trả về hội thoại ẩn
        var unlocked = await convService.GetHiddenConversationsAsync(alice.Id, "2580");
        Assert.True(unlocked.Succeeded);
        Assert.Equal(convId, Assert.Single(unlocked.Value!).Id);

        // Đổi PIN rồi mở khóa bằng PIN mới, bỏ ẩn
        Assert.True((await convService.ChangeHiddenPinAsync(alice.Id, "2580", "1379")).Succeeded);
        Assert.Equal(ErrorCodes.HiddenChatPinInvalid, (await convService.GetHiddenConversationsAsync(alice.Id, "2580")).ErrorCode);
        Assert.True((await convService.GetHiddenConversationsAsync(alice.Id, "1379")).Succeeded);

        var unhideOk = await convService.SetHiddenAsync(alice.Id, convId, false, null);
        Assert.True(unhideOk.Succeeded);
        Assert.False(unhideOk.Value!.IsHidden);
        Assert.Contains((await convService.GetMyConversationsAsync(alice.Id, null, 20)).Value!.Items, c => c.Id == convId);
    }

    [Fact]
    public async Task DeleteForMe_HidesOldMessagesOnlyForCallerAndReappearsOnNewMessage()
    {
        var (db, alice, bob) = await CreatePairAsync();
        var convService = Conversations(db);
        var msgService = Messages(db);
        var convId = (await convService.OpenDirectAsync(alice.Id, bob.Id)).Value!.Conversation.Id;

        var oldMsg = await msgService.SendAsync(bob.Id, convId, new SendMessageRequest(Guid.CreateVersion7(), "Tin cũ bí mật", null));
        Assert.True(oldMsg.Succeeded);

        // Alice xóa hội thoại phía mình
        var del = await convService.DeleteForMeAsync(alice.Id, convId);
        Assert.True(del.Succeeded);

        // Alice không còn thấy ở danh sách chính, lịch sử và tìm kiếm; Bob vẫn thấy đầy đủ
        Assert.DoesNotContain((await convService.GetMyConversationsAsync(alice.Id, null, 20)).Value!.Items, c => c.Id == convId);
        Assert.Empty((await msgService.GetHistoryAsync(alice.Id, convId, null, null, 20)).Value!.Items);
        Assert.Empty((await msgService.SearchAsync(alice.Id, convId, "bí mật", null, 20)).Value!.Items);

        Assert.Contains((await convService.GetMyConversationsAsync(bob.Id, null, 20)).Value!.Items, c => c.Id == convId);
        Assert.Single((await msgService.GetHistoryAsync(bob.Id, convId, null, null, 20)).Value!.Items);

        // Bob nhắn tin mới → hội thoại tự hiện lại cho Alice nhưng chỉ thấy tin mới
        var newMsg = await msgService.SendAsync(bob.Id, convId, new SendMessageRequest(Guid.CreateVersion7(), "Tin mới sau xóa", null));
        Assert.True(newMsg.Succeeded);

        var aliceAfter = await convService.GetMyConversationsAsync(alice.Id, null, 20);
        var restored = Assert.Single(aliceAfter.Value!.Items, c => c.Id == convId);
        Assert.Equal(1, restored.UnreadCount);

        var aliceHistory = await msgService.GetHistoryAsync(alice.Id, convId, null, null, 20);
        var onlyNew = Assert.Single(aliceHistory.Value!.Items);
        Assert.Equal(newMsg.Value!.Message.Id, onlyNew.Id);
    }
}
