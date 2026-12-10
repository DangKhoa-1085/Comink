# Phase 7E — Quản trị & Kiểm duyệt nâng cao (Đợt 2)

> Tài liệu phân rã công việc cho **Đợt 2** của Giai đoạn 7 (Ưu tiên 7 trong `docs/04_roadmap.md`), kết hợp sửa lỗi trình bày bảng tài khoản `/admin/users`.
> Tuân thủ `docs/01_COMINK_SPEC.md` (§3.5 NC), `docs/03_database_design.md` (§3.6) và `AGENTS.md`.

---

## Mục tiêu

1. Hoàn thiện 4 bảng quản trị nâng cao (`reports`, `audit_logs`, `daily_stats`, `banned_keywords`) bằng một migration EF Core riêng.
2. Cung cấp **Dashboard thống kê hoạt động** (số liệu tổng quan + biểu đồ theo ngày + job nền tổng hợp `daily_stats`).
3. Cung cấp **Quản lý bài viết & bình luận** (xem, tìm kiếm, ẩn/khôi phục, xóa mềm; ẩn bình luận được lọc ở luồng công khai).
4. Cung cấp **Hàng đợi báo cáo vi phạm** (`POST /api/reports`, xử lý/bác bỏ kèm hành động lên nội dung/tài khoản).
5. Ghi nhận **Nhật ký quản trị (`audit_logs`)** append-only cho mọi thao tác nhạy cảm của admin.
6. Cung cấp **Công cụ kiểm duyệt nâng cao** (từ khóa cấm `Flag` tự gắn cờ báo cáo / `Block` chặn đăng bài & bình luận, so khớp không phân biệt dấu tiếng Việt).
7. Xây dựng khu vực `/admin` đa tab đầy đủ trên Web (i18n `vi`/`en`) và sửa lỗi tràn ngang / xuống dòng trên trang `/admin/users`.

---

## Danh sách công việc chi tiết

### Nhóm 1 — Tài liệu & Schema CSDL
- [x] Tạo `docs/tasks/phase7e_admin_moderation.md` và cập nhật các mục đã xong trước đó ở `docs/04_roadmap.md`.
- [x] Thêm Domain enums (`ReportTargetType`, `ReportReason`, `ReportStatus`, `KeywordAction`) và `ModerationRules`.
- [x] Tạo Entities (`Report`, `AuditLog`, `DailyStat`, `BannedKeyword`), `AdminConfigurations`, cập nhật `ApplicationDbContext`.
- [x] Tạo & áp dụng migration `Admin_AddModerationTables` lên PostgreSQL local.

### Nhóm 2 — Backend Application, Infrastructure & Minimal APIs
- [x] Bổ sung mã lỗi vào `ErrorCodes.cs` và ánh xạ HTTP status / title trong `ApiResults.cs`.
- [x] Bổ sung `IAuditLogWriter`, `IContentModerationService`, `IReportService`, `IAdminModerationService`, DTOs và FluentValidation validators.
- [x] Cập nhật `AdminService` ghi `AuditLog` khi khóa/mở khóa tài khoản; giữ tương thích ngược test cũ.
- [x] Cài đặt `AuditLogWriter`, `ContentModerationService`, `ReportService`, `AdminModerationService` và job nền `DailyStatsBackgroundService`.
- [x] Tích hợp lọc `Comment.Status == Active` và kiểm duyệt từ khóa (`Block`/`Flag`) vào `PostService` & `CommentService`.
- [x] Mở rộng `AdminEndpoints` (`/api/admin/dashboard`, `stats/rebuild`, `posts/*`, `comments/*`, `reports/*`, `audit-logs`, `keywords/*`) và tạo `ReportEndpoints` (`POST /api/reports`).

### Nhóm 3 — Giao diện Web `/admin`, Sửa bảng Users & Báo cáo người dùng
- [x] Mở rộng API client (`types.ts`, `admin.ts`, `reports.ts`).
- [x] Tạo `AdminLayout.tsx` với điều hướng tab và cập nhật `router.tsx`, `AppLayout.tsx`.
- [x] Sửa lỗi tràn bảng & badge xuống dòng trong `AdminUsersPage.tsx`.
- [x] Tạo `AdminDashboardPage`, `AdminContentPage`, `AdminReportsPage`, `AdminAuditLogsPage`, `AdminModerationPage`.
- [x] Tạo `ReportModal.tsx` và gắn nút báo cáo ở `PostCard.tsx` (bài viết + bình luận) và `UserProfilePage.tsx`.
- [x] Bổ sung đầy đủ i18n `vi.json` / `en.json`.

### Nhóm 4 — Kiểm thử & Cập nhật tài liệu
- [x] Viết unit test `ModerationRulesTests` và integration test `AdminModerationTests`.
- [x] Chạy `dotnet build -c Release`, `dotnet test -c Release --no-build`, `npm run lint`, `npm run build` đều pass.
- [x] Cập nhật `docs/03_database_design.md`, `docs/05_api_contract.md` và tick hoàn thành `docs/04_roadmap.md` + tài liệu này.
