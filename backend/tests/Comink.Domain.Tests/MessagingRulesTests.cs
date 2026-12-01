// Test đơn vị cho quy tắc nhắn tin (docs/05_api_contract.md mục 8, docs/03_database_design.md mục 3.3).
using Comink.Domain.Enums;
using Comink.Domain.Messaging;

namespace Comink.Domain.Tests;

public class MessagingRulesTests
{
    [Fact]
    public void BuildDirectKey_IsOrderIndependent()
    {
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        // Hai phía gọi theo thứ tự nào cũng phải ra cùng một khoá,
        // nếu không sẽ tạo ra hai hội thoại cho cùng một cặp người.
        Assert.Equal(ConversationRules.BuildDirectKey(a, b), ConversationRules.BuildDirectKey(b, a));
    }

    [Fact]
    public void BuildDirectKey_FitsColumnLengthAndUsesGuidFormat()
    {
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        var key = ConversationRules.BuildDirectKey(a, b);

        Assert.Equal(ConversationRules.DirectKeyMaxLength, key.Length);
        Assert.Contains('_', key);
        Assert.StartsWith(key[..36], key);
    }

    [Fact]
    public void BuildDirectKey_OrdersByIdStringNotArgumentOrder()
    {
        var small = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var large = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

        Assert.Equal($"{small:D}_{large:D}", ConversationRules.BuildDirectKey(large, small));
    }

    [Fact]
    public void IsSelfConversation_OnlyTrueForSameUser()
    {
        var user = Guid.CreateVersion7();

        Assert.True(ConversationRules.IsSelfConversation(user, user));
        Assert.False(ConversationRules.IsSelfConversation(user, Guid.CreateVersion7()));
    }

    [Theory]
    [InlineData(null, 0, false)]
    [InlineData("   ", 0, false)]
    [InlineData("xin chào", 0, true)]
    [InlineData(null, 1, true)]
    [InlineData("kèm ảnh", 3, true)]
    public void HasPayload_RequiresContentOrAttachment(string? content, int attachments, bool expected) =>
        Assert.Equal(expected, MessageRules.HasPayload(content, attachments));

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("a", true)]
    [InlineData("1234567890", true)]
    public void IsContentLengthValid_AcceptsWithinLimit(string? content, bool expected) =>
        Assert.Equal(expected, MessageRules.IsContentLengthValid(content));

    [Fact]
    public void IsContentLengthValid_RejectsOverLimit()
    {
        var tooLong = new string('a', MessageRules.MaxContentLength + 1);

        Assert.False(MessageRules.IsContentLengthValid(tooLong));
        Assert.True(MessageRules.IsContentLengthValid(new string('a', MessageRules.MaxContentLength)));
    }

    [Theory]
    [InlineData(0, MessageType.Text)]
    [InlineData(1, MessageType.Image)]
    [InlineData(5, MessageType.Image)]
    public void ResolveType_DependsOnAttachments(int attachments, MessageType expected) =>
        Assert.Equal(expected, MessageRules.ResolveType(attachments));

    [Fact]
    public void ResolveType_FromResourceTypes_DetectsVideoFileImageAndText()
    {
        Assert.Equal(MessageType.Text, MessageRules.ResolveType(Array.Empty<MediaResourceType>()));
        Assert.Equal(MessageType.Image, MessageRules.ResolveType([MediaResourceType.Image]));
        Assert.Equal(MessageType.File, MessageRules.ResolveType([MediaResourceType.File]));
        Assert.Equal(MessageType.Video, MessageRules.ResolveType([MediaResourceType.Video]));
        Assert.Equal(MessageType.Video, MessageRules.ResolveType([MediaResourceType.Image, MediaResourceType.Video]));
    }

    [Fact]
    public void MaxAttachments_IsTen() => Assert.Equal(10, MessageRules.MaxAttachments);

    // --- Mốc đã đọc (NC Giai đoạn 7) ---

    [Fact]
    public void CanAdvanceReadMarker_FirstReadAlwaysAdvances()
    {
        Assert.True(ConversationRules.CanAdvanceReadMarker(
            null,
            null,
            DateTimeOffset.UtcNow,
            Guid.CreateVersion7()));
    }

    [Fact]
    public void CanAdvanceReadMarker_NewerMessageAdvances()
    {
        var oldId = Guid.CreateVersion7();
        var currentAt = DateTimeOffset.UtcNow;
        var newerAt = currentAt.AddSeconds(1);

        Assert.True(ConversationRules.CanAdvanceReadMarker(
            currentAt,
            oldId,
            newerAt,
            Guid.CreateVersion7()));
    }

    [Fact]
    public void CanAdvanceReadMarker_OlderMessageDoesNotMoveBack()
    {
        var currentAt = DateTimeOffset.UtcNow;
        var olderAt = currentAt.AddSeconds(-5);

        Assert.False(ConversationRules.CanAdvanceReadMarker(
            currentAt,
            Guid.CreateVersion7(),
            olderAt,
            Guid.CreateVersion7()));
    }

    [Fact]
    public void CanAdvanceReadMarker_SameTimestampComparesIds()
    {
        var at = DateTimeOffset.UtcNow;
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");

        // Cùng thời điểm: id lớn hơn (UUIDv7 mới hơn) thì tiến.
        Assert.True(ConversationRules.CanAdvanceReadMarker(at, first, at, second));
        // Cùng id (lặp lại request) hoặc id nhỏ hơn thì không tiến.
        Assert.False(ConversationRules.CanAdvanceReadMarker(at, second, at, first));
        Assert.False(ConversationRules.CanAdvanceReadMarker(at, second, at, second));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("CloseFriends", true)]
    [InlineData("Work", true)]
    [InlineData("Family", true)]
    [InlineData("Study", true)]
    [InlineData("Important", true)]
    [InlineData("work", false)]
    [InlineData("Other", false)]
    public void IsValidCategory_ChecksAllowedPresets(string? category, bool expected) =>
        Assert.Equal(expected, ConversationRules.IsValidCategory(category));

    [Theory]
    [InlineData("1234", true)]
    [InlineData("0000", true)]
    [InlineData("9876", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("123", false)]
    [InlineData("12345", false)]
    [InlineData("12a4", false)]
    [InlineData("١٢٣٤", false)]
    public void IsValidHiddenPin_RequiresFourAsciiDigits(string? pin, bool expected) =>
        Assert.Equal(expected, ConversationRules.IsValidHiddenPin(pin));

    [Fact]
    public void MaxPinnedConversations_IsFive() => Assert.Equal(5, ConversationRules.MaxPinnedConversations);
}
