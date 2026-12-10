# Phase 7F — Trợ lý AI & Chatbox với Google Gemini API (Đợt 3)

> Tài liệu phân rã công việc cho **Đợt 3** của Giai đoạn 7 (Ưu tiên 8 trong `docs/04_roadmap.md`).
> Tuân thủ `docs/01_COMINK_SPEC.md` (§3.7), `docs/03_database_design.md` (§3.8) và `AGENTS.md` (§8.5).

---

## Mục tiêu

1. Bổ sung 3 bảng AI (`ai_conversations`, `ai_messages`, `ai_usage_logs`) qua migration EF Core `Ai_AddAiTables`.
2. Cài đặt `GeminiAiProvider` (gọi Google Gemini REST API bằng `x-goog-api-key` chỉ lưu ở backend) và `AiService` (Chatbot, Hỗ trợ viết bài, Tóm tắt hội thoại).
3. Áp dụng giới hạn lượt sử dụng AI mỗi ngày theo từng người dùng (`429 AI_DAILY_QUOTA_EXCEEDED`), kiểm tra quyền thành viên hội thoại khi tóm tắt và không lưu tin gốc vào bảng AI.
4. Xây dựng giao diện Web `/ai` (Chatbox AI đa phiên), tích hợp nút **Trợ lý AI** trong khung soạn bài và nút **Tóm tắt** trong cuộc trò chuyện, hỗ trợ `vi`/`en`.
5. Kiểm thử unit + integration và cung cấp hướng dẫn chi tiết cách lấy & cấu hình Gemini API Key.

---

## Danh sách công việc chi tiết

### Nhóm 1 — Tài liệu, Domain & Schema CSDL
- [x] Tạo `docs/tasks/phase7f_ai_gemini.md`.
- [x] Tạo enums `AiFeature`, `AiMessageRole`, `AiUsageStatus` và `AiRules`.
- [x] Tạo entities `AiConversation`, `AiMessage`, `AiUsageLog`, `AiConfigurations` và cập nhật `ApplicationDbContext`.
- [x] Tạo và áp dụng migration `Ai_AddAiTables` lên PostgreSQL local.

### Nhóm 2 — Backend Provider, Nghiệp vụ & Minimal APIs
- [x] Bổ sung mã lỗi AI vào `ErrorCodes.cs` và `ApiResults.cs`.
- [x] Mở rộng `IAiProvider.cs` hỗ trợ trả token usage; thêm `AiDtos.cs`, `IAiService.cs`, `AiValidators.cs`.
- [x] Cài đặt `AiProviderOptions`, `GeminiAiProvider`, `AiService` và đăng ký DI + startup log + `AiEndpoints` (`/api/ai/*`).
- [x] Cập nhật `.env.example` với mẫu cấu hình Gemini.

### Nhóm 3 — Frontend Web & Đa ngôn ngữ (`vi` / `en`)
- [x] Bổ sung types và `web/src/api/ai.ts`.
- [x] Tạo `AiChatPage.tsx` (`/ai`), gắn route vào `router.tsx` và menu `AppLayout.tsx`.
- [x] Tích hợp nút Trợ lý AI trong `PostComposer.tsx` và nút Tóm tắt cuộc trò chuyện trong `ChatPage.tsx`.
- [x] Bổ sung bản dịch `ai.*` và mã lỗi mới vào `vi.json` / `en.json`.

### Nhóm 4 — Kiểm thử & Tài liệu
- [x] Viết `AiRulesTests`, `GeminiAiProviderTests`, `AiServiceTests`.
- [x] Chạy `dotnet build -c Release`, `dotnet test -c Release --no-build`, `npm run lint`, `npm run build` đều pass.
- [x] Cập nhật `docs/03_database_design.md`, `docs/05_api_contract.md`, `docs/04_roadmap.md` và đánh dấu hoàn thành tài liệu này.
