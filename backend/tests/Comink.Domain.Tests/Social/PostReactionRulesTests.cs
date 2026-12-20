// Unit test cho quy tắc parse loại cảm xúc bài viết.
using Comink.Domain.Enums;
using Comink.Domain.Social;
using Xunit;

namespace Comink.Domain.Tests.Social;

public class PostReactionRulesTests
{
    [Theory]
    [InlineData("Like", PostReactionType.Like)]
    [InlineData("love", PostReactionType.Love)]
    [InlineData(" HAHA ", PostReactionType.Haha)]
    [InlineData("Wow", PostReactionType.Wow)]
    [InlineData("sad", PostReactionType.Sad)]
    [InlineData("ANGRY", PostReactionType.Angry)]
    public void TryParseStrict_AcceptsAllowedNames(string input, PostReactionType expected)
    {
        var ok = PostReactionRules.TryParseStrict(input, out var parsed);

        Assert.True(ok);
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("2")]
    [InlineData("Fire")]
    [InlineData("Like,Love")]
    public void TryParseStrict_RejectsEmptyNumericOrUnknown(string? input)
    {
        var ok = PostReactionRules.TryParseStrict(input, out _);

        Assert.False(ok);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseOrDefault_DefaultsToLikeWhenEmpty(string? input)
    {
        var ok = PostReactionRules.TryParseOrDefault(input, out var parsed);

        Assert.True(ok);
        Assert.Equal(PostReactionType.Like, parsed);
    }

    [Fact]
    public void TryParseOrDefault_RejectsUnknownValue()
    {
        var ok = PostReactionRules.TryParseOrDefault("Invalid", out _);

        Assert.False(ok);
    }
}
