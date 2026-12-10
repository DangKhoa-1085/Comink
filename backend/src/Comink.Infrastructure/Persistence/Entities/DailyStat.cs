// Entity ánh xạ bảng `daily_stats` (docs/03_database_design.md mục 3.6).
namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Thống kê hoạt động tổng hợp theo từng ngày UTC phục vụ dashboard quản trị.</summary>
public class DailyStat
{
    public DateOnly StatDate { get; set; }

    public int NewUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int NewPosts { get; set; }
    public int NewComments { get; set; }
    public int NewMessages { get; set; }
    public int CallsCount { get; set; }
    public int ReportsCount { get; set; }
}
