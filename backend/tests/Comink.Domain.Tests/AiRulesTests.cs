// Unit test cho AiRules (rút gọn tiêu đề phiên chat AI và kiểm tra hạn mức lượt gọi/ngày).
using Comink.Domain.Ai;
using Xunit;

namespace Comink.Domain.Tests;

public class AiRulesTests
{
    [Fact]
    public void DeriveTitle_Cat_khoang_trang_xuong_dong_va_rut_gon_80_ky_tu()
    {
        Assert.Equal("Trò chuyện AI mới", AiRules.DeriveTitle("   "));

        var multiline = "  Lên   dàn ý\n\ncho  báo cáo   đồ án  ";
        Assert.Equal("Lên dàn ý cho báo cáo đồ án", AiRules.DeriveTitle(multiline));

        var longText = new string('a', 120);
        var title = AiRules.DeriveTitle(longText);
        Assert.Equal(80, title.Length);
        Assert.EndsWith("...", title);
    }

    [Theory]
    [InlineData(0, 30, true)]
    [InlineData(29, 30, true)]
    [InlineData(30, 30, false)]
    [InlineData(5, 0, false)]
    public void HasQuotaRemaining_Kiem_tra_dung_han_muc(int used, int limit, bool expected)
    {
        Assert.Equal(expected, AiRules.HasQuotaRemaining(used, limit));
    }
}
