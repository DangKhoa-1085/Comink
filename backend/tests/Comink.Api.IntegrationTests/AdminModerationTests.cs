// Test tích hợp cho Đợt 2 (Phase 7E):
// 1. Gửi báo cáo vi phạm (thành công, chống trùng, chặn tự báo cáo)
// 2. Xử lý báo cáo + ẩn/khôi phục bài viết & bình luận + ghi AuditLog + lọc bình luận ẩn
// 3. Từ khóa kiểm duyệt (Block chặn không dấu, Flag tự tạo báo cáo Pending)
// 4. Dashboard & RebuildDailyStatsAsync + JSON enum serialization
using System.Text.Json;
using Comink.Application.Admin.Abstractions;
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;
using Comink.Application.Identity.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Domain.Admin;
using Comink.Domain.Enums;
using Comink.Infrastructure.Admin;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class AdminModerationTests : IntegrationTestBase
{
    public AdminModerationTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private sealed class FakeAdminService(AuditLogWriter auditLogWriter) : IAdminService
    {
        public Guid? LastLockedUserId { get; private set; }

        public async Task<OperationResult<AdminUserData>> LockUserAsync(
            Guid adminId,
            Guid targetUserId,
            string? reason,
            CancellationToken cancellationToken = default,
            string? ipAddress = null)
        {
            LastLockedUserId = targetUserId;
            await auditLogWriter.WriteAsync(adminId, "User.Lock", "User", targetUserId, new { reason }, ipAddress, cancellationToken);
            return OperationResult<AdminUserData>.Success(
                new AdminUserData(targetUserId, "locked", "locked@test.local", "Locked", "Locked", reason, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<OperationResult<AdminUserData>> UnlockUserAsync(
            Guid adminId,
            Guid targetUserId,
            CancellationToken cancellationToken = default,
            string? ipAddress = null) =>
            Task.FromResult(OperationResult<AdminUserData>.Success(
                new AdminUserData(targetUserId, "unlocked", "unlocked@test.local", "Unlocked", "Active", null, null, DateTimeOffset.UtcNow)));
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

    private static AdminModerationService CreateAdminModerationService(
        Infrastructure.Persistence.ApplicationDbContext db,
        out FakeAdminService fakeAdmin)
    {
        var writer = new AuditLogWriter(db, TimeProvider.System);
        fakeAdmin = new FakeAdminService(writer);
        return new AdminModerationService(
            db,
            writer,
            fakeAdmin,
            TimeProvider.System,
            NullLogger<AdminModerationService>.Instance);
    }

    [Fact]
    public async Task Report_va_HandleReport_an_bai_viet_va_ghi_AuditLog()
    {
        await using var db = await CreateDbContextAsync();
        var admin = NewUser("mod-admin", "Quản trị viên");
        var author = NewUser("mod-author", "Tác giả");
        var reporter = NewUser("mod-reporter", "Người báo cáo");
        db.Users.AddRange(admin, author, reporter);
        await db.SaveChangesAsync();

        var posts = new PostService(db);
        var createdPost = await posts.CreateAsync(author.Id, new CreatePostRequest("Bài viết có dấu hiệu spam", "Public", null, null));
        Assert.True(createdPost.Succeeded);
        var postId = createdPost.Value!.Id;

        var reportService = new ReportService(db, TimeProvider.System);

        // Tự báo cáo bài của chính mình → REPORT_CANNOT_REPORT_SELF
        var selfReport = await reportService.CreateReportAsync(
            author.Id,
            new CreateReportRequest(ReportTargetType.Post, postId, ReportReason.Spam, null));
        Assert.False(selfReport.Succeeded);
        Assert.Equal(ErrorCodes.ReportCannotReportSelf, selfReport.ErrorCode);

        // Người khác báo cáo → thành công Pending
        var okReport = await reportService.CreateReportAsync(
            reporter.Id,
            new CreateReportRequest(ReportTargetType.Post, postId, ReportReason.Spam, "Lặp nội dung nhiều lần"));
        Assert.True(okReport.Succeeded);
        Assert.Equal("Pending", okReport.Value!.Status);
        var reportId = okReport.Value.Id;

        // Báo cáo trùng cùng đối tượng → REPORT_ALREADY_EXISTS
        var duplicate = await reportService.CreateReportAsync(
            reporter.Id,
            new CreateReportRequest(ReportTargetType.Post, postId, ReportReason.Harassment, null));
        Assert.False(duplicate.Succeeded);
        Assert.Equal(ErrorCodes.ReportAlreadyExists, duplicate.ErrorCode);

        // Admin xử lý Resolve + HideContent
        var moderation = CreateAdminModerationService(db, out _);
        var handled = await moderation.HandleReportAsync(
            admin.Id,
            reportId,
            new HandleReportRequest(ReportResolutionDecision.Resolve, ReportContentAction.HideContent, "Đã ẩn bài spam"),
            "127.0.0.1");

        Assert.True(handled.Succeeded);
        Assert.Equal("Resolved", handled.Value!.Status);

        // Bài viết bị ẩn khỏi người dùng thường
        var viewerCheck = await posts.GetByIdAsync(reporter.Id, postId);
        Assert.False(viewerCheck.Succeeded);
        Assert.Equal(ErrorCodes.PostNotFound, viewerCheck.ErrorCode);

        // Xử lý lại lần 2 → REPORT_ALREADY_HANDLED
        var handleAgain = await moderation.HandleReportAsync(
            admin.Id,
            reportId,
            new HandleReportRequest(ReportResolutionDecision.Dismiss, ReportContentAction.None, null),
            "127.0.0.1");
        Assert.False(handleAgain.Succeeded);
        Assert.Equal(ErrorCodes.ReportAlreadyHandled, handleAgain.ErrorCode);

        // AuditLog ghi nhận cả Post.Hide và Report.Resolve kèm IP
        var logs = await moderation.ListAuditLogsAsync(null, admin.Id, null, 20);
        Assert.True(logs.Succeeded);
        Assert.Contains(logs.Value!.Items, l => l.Action == "Post.Hide" && l.IpAddress == "127.0.0.1");
        Assert.Contains(logs.Value.Items, l => l.Action == "Report.Resolve" && l.IpAddress == "127.0.0.1");
    }

    [Fact]
    public async Task An_va_khoi_phuc_binh_luan_loc_o_luong_cong_khai()
    {
        await using var db = await CreateDbContextAsync();
        var admin = NewUser("cmt-admin", "Admin");
        var author = NewUser("cmt-author", "Tác giả");
        var viewer = NewUser("cmt-viewer", "Người xem");
        db.Users.AddRange(admin, author, viewer);
        await db.SaveChangesAsync();

        var posts = new PostService(db);
        var comments = new CommentService(db);

        var post = (await posts.CreateAsync(author.Id, new CreatePostRequest("Bài viết gốc", "Public", null, null))).Value!;
        var cmt = (await comments.CreateAsync(viewer.Id, post.Id, new CreateCommentRequest("Bình luận cần kiểm duyệt", null))).Value!;

        var moderation = CreateAdminModerationService(db, out _);
        var hideResult = await moderation.HideCommentAsync(admin.Id, cmt.Id, "Ngôn từ không phù hợp", null);
        Assert.True(hideResult.Succeeded);
        Assert.Equal("Hidden", hideResult.Value!.Status);

        // Khi bị ẩn, người dùng thường không thấy bình luận đó nữa.
        var publicCommentsWhileHidden = await comments.GetPostCommentsAsync(author.Id, post.Id, null, 20);
        Assert.Empty(publicCommentsWhileHidden.Value!.Items);

        // Khôi phục lại → hiển thị bình thường.
        var restoreResult = await moderation.RestoreCommentAsync(admin.Id, cmt.Id, "Nhầm lẫn", null);
        Assert.True(restoreResult.Succeeded);
        Assert.Equal("Active", restoreResult.Value!.Status);

        var publicCommentsAfterRestore = await comments.GetPostCommentsAsync(author.Id, post.Id, null, 20);
        Assert.Single(publicCommentsAfterRestore.Value!.Items);
    }

    [Fact]
    public async Task BannedKeywords_Block_chan_khong_dau_va_Flag_tu_tao_bao_cao_Pending()
    {
        await using var db = await CreateDbContextAsync();
        var admin = NewUser("kw-admin", "Admin");
        var user = NewUser("kw-user", "Thành viên");
        var adminRole = new IdentityRole<Guid>
        {
            Id = Guid.CreateVersion7(),
            Name = "Admin",
            NormalizedName = "ADMIN"
        };
        db.Users.AddRange(admin, user);
        db.Roles.Add(adminRole);
        db.UserRoles.Add(new IdentityUserRole<Guid> { RoleId = adminRole.Id, UserId = admin.Id });
        await db.SaveChangesAsync();

        var adminModeration = CreateAdminModerationService(db, out _);
        var blockKw = await adminModeration.CreateKeywordAsync(
            admin.Id,
            new CreateBannedKeywordRequest("lừa đảo", KeywordAction.Block),
            null);
        Assert.True(blockKw.Succeeded);
        Assert.Equal("lua dao", blockKw.Value!.Keyword);

        var flagKw = await adminModeration.CreateKeywordAsync(
            admin.Id,
            new CreateBannedKeywordRequest("tin đồn", KeywordAction.Flag),
            null);
        Assert.True(flagKw.Succeeded);

        var contentModeration = new ContentModerationService(db, TimeProvider.System);
        var posts = new PostService(db, moderation: contentModeration);
        var comments = new CommentService(db, moderation: contentModeration);

        // Nhập không dấu + chữ hoa vẫn bị chặn bởi từ khóa Block "lừa đảo"
        var blockedPost = await posts.CreateAsync(user.Id, new CreatePostRequest("Cảnh giác LUA DAO chuyển khoản!", "Public", null, null));
        Assert.False(blockedPost.Succeeded);
        Assert.Equal(ErrorCodes.ContentBlockedByModeration, blockedPost.ErrorCode);

        // Từ khóa Flag cho phép đăng nhưng tự tạo báo cáo Pending
        var flaggedPost = await posts.CreateAsync(user.Id, new CreatePostRequest("Đang có tin don mới về lịch học", "Public", null, null));
        Assert.True(flaggedPost.Succeeded);

        var blockedComment = await comments.CreateAsync(
            user.Id,
            flaggedPost.Value!.Id,
            new CreateCommentRequest("Link LUA DAO đấy", null));
        Assert.False(blockedComment.Succeeded);
        Assert.Equal(ErrorCodes.ContentBlockedByModeration, blockedComment.ErrorCode);

        var pendingReports = await adminModeration.ListReportsAsync(ReportStatus.Pending, ReportTargetType.Post, null, 20);
        Assert.Contains(pendingReports.Value!.Items, r => r.TargetId == flaggedPost.Value.Id && r.Description!.Contains("tin don"));
    }

    [Fact]
    public async Task Dashboard_va_RebuildDailyStats_tra_dung_so_lieu_va_JsonEnum()
    {
        await using var db = await CreateDbContextAsync();
        var admin = NewUser("dash-admin", "Admin");
        var user = NewUser("dash-user", "User");
        db.Users.AddRange(admin, user);
        await db.SaveChangesAsync();

        var posts = new PostService(db);
        var p1 = (await posts.CreateAsync(user.Id, new CreatePostRequest("Bài 1", "Public", null, null))).Value!;
        var p2 = (await posts.CreateAsync(user.Id, new CreatePostRequest("Bài 2", "Public", null, null))).Value!;

        var adminModeration = CreateAdminModerationService(db, out _);
        await adminModeration.HidePostAsync(admin.Id, p2.Id, null, null);
        await adminModeration.RebuildDailyStatsAsync(7);

        var dashboard = await adminModeration.GetDashboardAsync(7);
        Assert.True(dashboard.Succeeded);
        Assert.Equal(2, dashboard.Value!.Overview.TotalUsers);
        Assert.Equal(2, dashboard.Value.Overview.TotalPosts);
        Assert.Equal(1, dashboard.Value.Overview.HiddenPosts);
        Assert.Equal(7, dashboard.Value.DailyStats.Count);

        var todayStats = dashboard.Value.DailyStats[^1];
        Assert.Equal(2, todayStats.NewUsers);
        Assert.Equal(2, todayStats.NewPosts);
        Assert.True(todayStats.ActiveUsers >= 1);

        // Kiểm tra JSON chuỗi từ frontend được deserialize chính xác thành enum.
        var reportReq = JsonSerializer.Deserialize<CreateReportRequest>(
            """{"targetType":"Post","targetId":"019a0000-0000-7000-8000-000000000001","reason":"Spam","description":"test"}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(reportReq);
        Assert.Equal(ReportTargetType.Post, reportReq!.TargetType);
        Assert.Equal(ReportReason.Spam, reportReq.Reason);

        var handleReq = JsonSerializer.Deserialize<HandleReportRequest>(
            """{"decision":"Resolve","contentAction":"HideContent","note":"ok"}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(handleReq);
        Assert.Equal(ReportResolutionDecision.Resolve, handleReq!.Decision);
        Assert.Equal(ReportContentAction.HideContent, handleReq.ContentAction);

        // Đảm bảo vẫn tồn tại p1
        Assert.NotEqual(Guid.Empty, p1.Id);
    }
}
