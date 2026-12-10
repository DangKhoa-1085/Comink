// Test tích hợp cho AiService (Chatbot CRUD + bảo mật user, Hạn mức ngày, WritingAssist,
// SummarizeConversation kiểm tra thành viên/ClearedAt và không lưu tin gốc vào bảng AI).
using System.Runtime.CompilerServices;
using Comink.Application.Ai.Dtos;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Messaging.Dtos;
using Comink.Domain.Enums;
using Comink.Infrastructure.Ai;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Messaging;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class AiServiceTests : IntegrationTestBase
{
    public AiServiceTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private sealed class StubAiProvider : IAiProvider
    {
        public string ProviderName => "Gemini";
        public string ModelName => "gemini-2.5-flash";
        public bool IsConfigured { get; set; } = true;
        public string NextReply { get; set; } = "Đây là phản hồi mẫu từ AI.";
        public List<IReadOnlyList<AiChatMessage>> RecordedCalls { get; } = [];

        public Task<string> ChatAsync(
            IEnumerable<AiChatMessage> messages,
            AiOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            RecordedCalls.Add(messages.ToList());
            return Task.FromResult(NextReply);
        }

        public Task<AiChatResult> ChatWithUsageAsync(
            IEnumerable<AiChatMessage> messages,
            AiOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            RecordedCalls.Add(messages.ToList());
            return Task.FromResult(new AiChatResult(NextReply, InputTokens: 20, OutputTokens: 15));
        }

        public async IAsyncEnumerable<string> ChatStreamAsync(
            IEnumerable<AiChatMessage> messages,
            AiOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            RecordedCalls.Add(messages.ToList());
            await Task.CompletedTask;
            yield return NextReply;
        }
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

    private static AiService CreateSut(
        Infrastructure.Persistence.ApplicationDbContext db,
        StubAiProvider provider,
        int dailyQuota = 30) =>
        new(
            db,
            provider,
            Options.Create(new AiProviderOptions
            {
                ApiKey = provider.IsConfigured ? "AIzaStub" : null,
                DailyQuotaPerUser = dailyQuota
            }),
            TimeProvider.System,
            NullLogger<AiService>.Instance);

    [Fact]
    public async Task Chatbot_luu_ngu_canh_tach_biet_nguoi_dung_va_han_muc_ngay()
    {
        await using var db = await CreateDbContextAsync();
        var userA = NewUser("ai-user-a", "Sinh viên A");
        var userB = NewUser("ai-user-b", "Sinh viên B");
        db.Users.AddRange(userA, userB);
        await db.SaveChangesAsync();

        var provider = new StubAiProvider();
        var sut = CreateSut(db, provider, dailyQuota: 2);

        // Lượt 1: tạo phiên chat mới
        var first = await sut.SendChatMessageAsync(userA.Id, new SendAiChatRequest(null, "Xin chào AI!", "vi"));
        Assert.True(first.Succeeded);
        Assert.Equal(1, first.Value!.Quota.UsedToday);
        Assert.Equal(1, first.Value.Quota.RemainingToday);
        var convId = first.Value.Conversation.Id;

        // User B không thể xem hoặc chat vào phiên của User A
        var crossRead = await sut.GetMessagesAsync(userB.Id, convId);
        Assert.False(crossRead.Succeeded);
        Assert.Equal(ErrorCodes.AiConversationNotFound, crossRead.ErrorCode);

        // Lượt 2: gửi tiếp vào cùng phiên, ngữ cảnh gửi lên phải có cả lượt 1 + lượt 2
        var second = await sut.SendChatMessageAsync(userA.Id, new SendAiChatRequest(convId, "Kể tiếp đi", "vi"));
        Assert.True(second.Succeeded);
        Assert.Equal(0, second.Value!.Quota.RemainingToday);
        Assert.Contains(provider.RecordedCalls[1], m => m.Role == AiRole.User && m.Content == "Xin chào AI!");
        Assert.Contains(provider.RecordedCalls[1], m => m.Role == AiRole.Assistant && m.Content == provider.NextReply);

        // Lượt 3: vượt hạn mức 2 lượt/ngày → AI_DAILY_QUOTA_EXCEEDED và ghi log RateLimited
        var overQuota = await sut.SendChatMessageAsync(userA.Id, new SendAiChatRequest(convId, "Hỏi thêm câu nữa", "vi"));
        Assert.False(overQuota.Succeeded);
        Assert.Equal(ErrorCodes.AiDailyQuotaExceeded, overQuota.ErrorCode);
        Assert.True(await db.AiUsageLogs.AnyAsync(l => l.UserId == userA.Id && l.Status == AiUsageStatus.RateLimited));

        // User B vẫn có hạn mức riêng bình thường
        var bChat = await sut.WritingAssistAsync(userB.Id, new WritingAssistRequest("Khai giảng năm học mới", "Friendly", "vi"));
        Assert.True(bChat.Succeeded);

        // Xóa phiên chat của User A
        var deleted = await sut.DeleteConversationAsync(userA.Id, convId);
        Assert.True(deleted.Succeeded);
        Assert.Empty((await sut.ListConversationsAsync(userA.Id)).Value!);
    }

    [Fact]
    public async Task SummarizeConversation_kiem_tra_quyen_thanh_vien_va_khong_luu_tin_goc_vao_bang_AI()
    {
        await using var db = await CreateDbContextAsync();
        var owner = NewUser("ai-sum-owner", "An");
        var member = NewUser("ai-sum-member", "Bình");
        var third = NewUser("ai-sum-3", "Chi");
        var outsider = NewUser("ai-sum-out", "Người ngoài");
        db.Users.AddRange(owner, member, third, outsider);
        db.Friendships.AddRange(
            new Friendship { RequesterId = owner.Id, AddresseeId = member.Id, Status = FriendshipStatus.Accepted, RespondedAt = DateTimeOffset.UtcNow },
            new Friendship { RequesterId = owner.Id, AddresseeId = third.Id, Status = FriendshipStatus.Accepted, RespondedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var notifier = new NullChatNotifier();
        var conversations = new ConversationService(db, new FakePresenceService(), notifier);
        var messages = new MessageService(db, notifier);

        var group = (await conversations.CreateGroupAsync(owner.Id, new CreateGroupConversationRequest("Nhóm K22", [member.Id, third.Id]))).Value!;
        await messages.SendAsync(owner.Id, group.Id, new SendMessageRequest(Guid.NewGuid(), "Tối nay 8h họp nhóm nhé", null));
        await messages.SendAsync(member.Id, group.Id, new SendMessageRequest(Guid.NewGuid(), "Ok mình chuẩn bị slide phần Backend", null));

        var provider = new StubAiProvider { NextReply = "- Họp nhóm lúc 8h tối nay.\n- Bình chuẩn bị slide Backend." };
        var sut = CreateSut(db, provider);

        // Người ngoài hội thoại bị chặn
        var outsiderRes = await sut.SummarizeConversationAsync(outsider.Id, group.Id, new SummarizeConversationRequest());
        Assert.False(outsiderRes.Succeeded);
        Assert.Equal(ErrorCodes.ConversationNotFound, outsiderRes.ErrorCode);

        // Thành viên trong hội thoại tóm tắt thành công
        var memberRes = await sut.SummarizeConversationAsync(member.Id, group.Id, new SummarizeConversationRequest(10, "vi"));
        Assert.True(memberRes.Succeeded);
        Assert.Equal(2, memberRes.Value!.SummarizedMessageCount);
        Assert.Contains("8h tối", memberRes.Value.Summary);

        // Ràng buộc tài liệu 03 mục 3.8: tóm tắt KHÔNG được lưu tin gốc vào ai_conversations / ai_messages
        Assert.Empty(await db.AiConversations.ToListAsync());
        Assert.Empty(await db.AiMessages.ToListAsync());
        Assert.True(await db.AiUsageLogs.AnyAsync(l => l.UserId == member.Id && l.Feature == AiFeature.Summarize && l.Status == AiUsageStatus.Success));

        // Thành viên rời nhóm không còn quyền tóm tắt
        await conversations.LeaveGroupAsync(member.Id, group.Id);
        var afterLeave = await sut.SummarizeConversationAsync(member.Id, group.Id, new SummarizeConversationRequest());
        Assert.False(afterLeave.Succeeded);
        Assert.Equal(ErrorCodes.ConversationNotFound, afterLeave.ErrorCode);
    }

    [Fact]
    public async Task AiService_tra_AI_PROVIDER_UNAVAILABLE_khi_chua_cau_hinh_ApiKey()
    {
        await using var db = await CreateDbContextAsync();
        var user = NewUser("ai-nokey", "No Key");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var provider = new StubAiProvider { IsConfigured = false };
        var sut = CreateSut(db, provider);

        var res = await sut.SendChatMessageAsync(user.Id, new SendAiChatRequest(null, "Test"));
        Assert.False(res.Succeeded);
        Assert.Equal(ErrorCodes.AiProviderUnavailable, res.ErrorCode);
    }
}
