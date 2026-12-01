// Unit test cho validator cập nhật nhóm & thêm thành viên (không cần Docker).
using Comink.Application.Messaging.Dtos;
using Comink.Application.Messaging.Validators;
using Comink.Domain.Messaging;

namespace Comink.Application.Tests;

public class MessagingValidatorsTests
{
    [Theory]
    [InlineData("Nhóm mới", "https://res.cloudinary.com/demo/image/upload/v1/group.png", true)]
    [InlineData(null, "/uploads/avatar/group.png", true)]
    [InlineData(null, "", true)]
    [InlineData("   ", null, false)]
    [InlineData(null, "ftp://invalid.local/img.png", false)]
    public void UpdateGroupValidator_KiemTraTenVaAvatar(string? title, string? avatarUrl, bool expectedValid)
    {
        var validator = new UpdateGroupConversationRequestValidator();
        var result = validator.Validate(new UpdateGroupConversationRequest(title, avatarUrl));

        Assert.Equal(expectedValid, result.IsValid);
    }

    [Fact]
    public void AddGroupMembersValidator_TuChoiDanhSachRongHoacQuaGioiHan()
    {
        var validator = new AddGroupMembersRequestValidator();

        Assert.False(validator.Validate(new AddGroupMembersRequest([])).IsValid);

        var tooMany = Enumerable.Range(0, ConversationRules.MaxGroupMembers + 1)
            .Select(_ => Guid.CreateVersion7())
            .ToList();
        Assert.False(validator.Validate(new AddGroupMembersRequest(tooMany)).IsValid);

        Assert.True(validator.Validate(new AddGroupMembersRequest([Guid.CreateVersion7()])).IsValid);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("CloseFriends", true)]
    [InlineData("Important", true)]
    [InlineData("Invalid", false)]
    public void SetConversationCategoryValidator_KiemTraDanhMuc(string? category, bool expectedValid)
    {
        var validator = new SetConversationCategoryRequestValidator();
        Assert.Equal(expectedValid, validator.Validate(new SetConversationCategoryRequest(category)).IsValid);
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, "1234", true)]
    [InlineData(true, "12a", false)]
    [InlineData(false, null, true)]
    public void HideConversationValidator_KiemTraPinKhiCo(bool isHidden, string? pin, bool expectedValid)
    {
        var validator = new HideConversationRequestValidator();
        Assert.Equal(expectedValid, validator.Validate(new HideConversationRequest(isHidden, pin)).IsValid);
    }

    [Theory]
    [InlineData("0420", true)]
    [InlineData("123", false)]
    [InlineData("abcd", false)]
    public void VerifyAndChangeHiddenPinValidators_YeuCau4ChuSo(string pin, bool expectedValid)
    {
        var verifyValidator = new VerifyHiddenPinRequestValidator();
        Assert.Equal(expectedValid, verifyValidator.Validate(new VerifyHiddenPinRequest(pin)).IsValid);

        var changeValidator = new ChangeHiddenPinRequestValidator();
        Assert.Equal(expectedValid, changeValidator.Validate(new ChangeHiddenPinRequest("1234", pin)).IsValid);
    }
}
