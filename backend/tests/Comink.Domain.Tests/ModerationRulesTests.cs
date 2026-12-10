// Unit test cho ModerationRules (chuẩn hóa từ khóa không dấu, ranh giới từ và chuyển trạng thái báo cáo).
using Comink.Domain.Admin;
using Comink.Domain.Enums;
using Xunit;

namespace Comink.Domain.Tests;

public class ModerationRulesTests
{
    [Theory]
    [InlineData("  Lừa   Đảo  ", "lua dao")]
    [InlineData("Đồi   Trụy", "doi truy")]
    [InlineData("SPAM", "spam")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void NormalizeKeyword_Chuan_hoa_chu_thuong_bo_dau_va_gom_khoang_trang(string? input, string expected)
    {
        Assert.Equal(expected, ModerationRules.NormalizeKeyword(input));
    }

    [Fact]
    public void EvaluateContent_Khong_khop_khi_chu_noi_ben_trong_tu_binh_thuong()
    {
        var rules = new List<(string Keyword, KeywordAction Action)>
        {
            ("rac", KeywordAction.Block),
            ("spam", KeywordAction.Flag)
        };

        // Từ "rac" nằm bên trong "track" hoặc "tracking" không bị bắt nhầm.
        var (action, matched) = ModerationRules.EvaluateContent("Theo dõi tracking đơn hàng hôm nay", rules);

        Assert.Null(action);
        Assert.Empty(matched);
    }

    [Fact]
    public void EvaluateContent_Block_uu_tien_hon_Flag_va_khong_phan_biet_dau()
    {
        var rules = new List<(string Keyword, KeywordAction Action)>
        {
            ("quang cao", KeywordAction.Flag),
            ("lừa đảo", KeywordAction.Block)
        };

        var (action, matched) = ModerationRules.EvaluateContent("Bài viết QUẢNG CÁO có dấu hiệu LUA DAO!", rules);

        Assert.Equal(KeywordAction.Block, action);
        Assert.Equal(2, matched.Count);
        Assert.Contains("quang cao", matched);
        Assert.Contains("lua dao", matched);
    }

    [Theory]
    [InlineData(ReportStatus.Pending, true)]
    [InlineData(ReportStatus.Resolved, false)]
    [InlineData(ReportStatus.Dismissed, false)]
    public void CanHandleReport_Chi_cho_phep_khi_dang_Pending(ReportStatus status, bool expected)
    {
        Assert.Equal(expected, ModerationRules.CanHandleReport(status));
    }
}
