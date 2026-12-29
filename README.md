# Comink

**Comink** là mạng xã hội thu nhỏ dành cho sinh viên và cộng đồng học tập, lấy **nhắn tin thời gian thực và gọi thoại/video** làm trải nghiệm cốt lõi. Dự án gồm **2 nền tảng: Web (React) và Mobile (Flutter Android)** dùng chung **1 Backend (ASP.NET Core .NET 10)** theo kiến trúc Clean Architecture.

> Đồ án chuyên ngành — 3 lập trình viên full-stack, 3 tháng.

---

## Tính năng chính

### 1. Tài khoản, quyền riêng tư & bảo mật
- Đăng ký (kèm xác minh email), đăng nhập JWT ngắn hạn + **Rotating Refresh Token**, quên/đặt lại mật khẩu qua email (Mailpit khi dev, Google Apps Script / Resend khi production).
- Phân quyền `User` / `Admin`; kiểm tra quyền truy cập và sở hữu tài nguyên ở backend cho cả REST lẫn SignalR (trả `404` cho tài nguyên riêng tư nhằm chống dò ID).
- **Quản lý phiên đăng nhập theo thiết bị**: xem danh sách phiên, thu hồi từng phiên từ xa, đăng xuất thiết bị khác khi đổi mật khẩu.
- **Quyền riêng tư (6 thiết lập)**: ai xem hồ sơ, phạm vi mặc định bài viết, ai nhắn tin, ai gọi điện, bật/tắt trạng thái online và đã đọc.
- **Chặn người dùng 2 chiều**, **Rate Limiting** (ASP.NET Core `FixedWindowRateLimiter`), **chống spam trùng lặp** (Redis) và bộ lọc từ khóa cấm.
- HTTP Security Headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, HSTS).

### 2. Mạng xã hội & Comink Locket
- Kết bạn hai chiều (gửi, chấp nhận, từ chối, thu hồi, hủy kết bạn) và theo dõi một chiều.
- Tìm kiếm người dùng hỗ trợ **tiếng Việt không dấu** (`unaccent` + `pg_trgm`).
- Đăng/sửa/xóa bài viết kèm **ảnh & video** (upload trực tiếp lên Cloudinary bằng chữ ký HMAC từ backend), chọn phạm vi (`Public` / `Friends` / `OnlyMe`), chia sẻ bài viết.
- **Đa cảm xúc 6 loại (`Like`, `Love`, `Haha`, `Wow`, `Sad`, `Angry`)**: khay chọn cảm xúc (hover trên Web, nhấn giữ trên Mobile), bộ đếm gọn (`2,1K`), cụm biểu tượng xếp chồng và **modal/bottom sheet danh sách người đã thả cảm xúc** (lọc theo từng tab, nút kết bạn).
- Bình luận và trả lời 1 cấp; phân trang con trỏ `(created_at, id)` trên toàn bộ danh sách.
- **Comink Locket (24 giờ)**: chia sẻ khoảnh khắc ảnh ngắn hạn tới tất cả hoặc nhóm bạn đã chọn.
- **Album ảnh cá nhân** và **Kho tệp của tôi** (thống kê dung lượng trên hạn mức `2 GB`/tài khoản).

### 3. Nhắn tin thời gian thực & Mã hóa đầu cuối (E2EE)
- Chat 1–1 và **chat nhóm (3–10 thành viên)** real-time qua **SignalR (`/hub/chat`)**, chống gửi trùng (`client_message_id`), tự đồng bộ tin bị lỡ khi mất mạng (`after` cursor).
- Đầy đủ tương tác: trạng thái online/offline, đang nhập, đã gửi/đã đọc, phản hồi, chỉnh sửa, thu hồi, thả cảm xúc, ghim tin nhắn, chuyển tiếp, tìm kiếm trong hội thoại, tắt thông báo, **ẩn hội thoại bằng mã PIN** và âm thanh thông báo tùy chỉnh.
- **Mã hóa đầu cuối (E2EE)** cho cả tin nhắn 1–1, nhóm và tệp đính kèm (`.cenc`) bằng **ECDH P-256 + HKDF-SHA256 + AES-256-GCM** (khóa riêng bảo vệ bằng mã PIN cá nhân, server không lưu khóa giải mã).

### 4. Gọi thoại/video & Ghi âm 2 chiều
- Gọi thoại & video 1–1 và gọi nhóm qua **LiveKit + TURN** (hoạt động ổn định giữa 2 mạng khác nhau).
- Màn hình cuộc gọi đến, tự động hủy sau **30 giây** không nghe máy (timeout phía server), lưu lịch sử & cuộc gọi nhỡ vào đoạn chat.
- **Ghi âm cuộc gọi 2 chiều phía server (LiveKit RoomComposite Egress)**: 1 người bấm ghi âm sẽ trộn giọng của tất cả thành viên trong phòng thành 1 file `.mp4` (audio-only) lưu lên **Supabase Storage**, đồng bộ trạng thái real-time qua SignalR và Webhook `egress_ended` (xác thực chữ ký JWT + SHA-256), nghe lại & tải xuống ngay trên Web và Mobile.

### 5. Trợ lý Comink AI (Google Gemini)
- **Bong bóng chat AI** (kéo thả trên Web), lưu đa phiên hội thoại, hiển thị Markdown và công thức toán **KaTeX**.
- **Đọc tệp đính kèm (≤ 10 MB)**: kiểm tra magic bytes, gửi trực tiếp ảnh/PDF dạng multimodal, trích xuất text từ văn bản/code/DOCX/XLSX (có chặn Zip Bomb).
- **Hỗ trợ viết bài** (gợi ý/chỉnh caption) và **Tóm tắt hội thoại** (chỉ gửi những tin nhắn mà người yêu cầu có quyền xem).
- Khóa API chỉ nằm ở backend; áp hạn mức **30 lượt/ngày/tài khoản** (reset UTC) kèm rate limit.

### 6. Trung tâm Quản trị (`/admin`)
- Dashboard biểu đồ thống kê hoạt động theo ngày.
- Quản lý tài khoản (khóa/mở khóa tài khoản — khi khóa lập tức thu hồi token và ngắt kết nối SignalR).
- Quản lý bài viết/bình luận, hàng đợi báo cáo vi phạm, bộ lọc từ khóa kiểm duyệt tự động (gắn cờ/chặn) và **Nhật ký quản trị (`audit_logs`)**.

### 7. Đa nền tảng & trải nghiệm
- Song ngữ **Việt / Anh** (`i18next` trên Web, `AppLocalizations` trên Mobile — không hard-code chuỗi UI).
- Hỗ trợ giao diện Sáng / Tối (Light / Dark mode).
- **Push Notification (FCM HTTP v1)** trên Android cho tin nhắn mới, lời mời kết bạn và cuộc gọi đến — hoạt động cả khi **app đã vuốt tắt**.

---

## Kiến trúc & Công nghệ

- **Backend:** Modular Monolith theo **Clean Architecture** (`Api → Application → Domain` và `Infrastructure → Application → Domain`), tách **8 module**: `Identity`, `Social`, `Messaging`, `Calls`, `Media`, `Admin`, `Notifications`, `Ai`. Dịch vụ bên thứ 3 được trừu tượng hóa qua interface ở `Application` (`IMediaStorage`, `ICallProvider`, `IPushSender`, `IEmailSender`, `IAiProvider`).
- **Luồng giao tiếp:** REST Minimal API cho thao tác ghi (kèm FluentValidation & RFC 7807 `ProblemDetails`) · SignalR cho đẩy sự kiện real-time · WebRTC SFU (LiveKit) cho media thoại/video.
- **Database:** PostgreSQL 17, tên `snake_case`, khóa chính **UUIDv7**, `timestamptz` UTC, xóa mềm (`deleted_at`), cursor pagination `(created_at, id)`.

| Tầng | Công nghệ chính |
|---|---|
| **Backend** | `.NET 10`, ASP.NET Core Minimal API, SignalR, EF Core 10 + Npgsql (`EFCore.NamingConventions`), Redis (`StackExchange.Redis`), ASP.NET Core Identity + JWT, FluentValidation 12, Serilog 10, xUnit + Testcontainers |
| **Web** | React 19, TypeScript 6 (`strict`), Vite 8, Tailwind CSS v4, TanStack Query v5, Zustand v5, React Router v7, React Hook Form + Zod, `i18next`, `@microsoft/signalr`, `livekit-client`, `react-markdown` + KaTeX, `oxlint` |
| **Mobile** | Flutter (Dart 3.13+), Riverpod 3, `dio`, `go_router`, `flutter_secure_storage`, `signalr_netcore`, `livekit_client`, `firebase_core` + `firebase_messaging` + `flutter_local_notifications`, `video_player`, `cryptography` / `pointycastle` |
| **Hạ tầng & Cloud** | Docker / Docker Compose, **Neon** (PostgreSQL 17), **Railway** (Docker Backend + Redis), **Vercel** (Web), **Cloudinary** (ảnh/video/tệp), **Supabase Storage** (bản ghi âm `.mp4`), **LiveKit Cloud + Egress**, **Firebase FCM**, **Google Apps Script** (Email), **Google Gemini API** |

---

## Yêu cầu môi trường (chạy cục bộ)

| Phần mềm | Phiên bản tối thiểu |
|---|---|
| [.NET SDK](https://dotnet.microsoft.com/) | 10.0 (`global.json` pin `10.0.400`) |
| [Node.js](https://nodejs.org/) | 20 LTS |
| [Flutter SDK](https://flutter.dev/) | stable |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | 4.x |
| [Git](https://git-scm.com/) | 2.x |

---

## Hướng dẫn cài đặt & chạy cục bộ (Local Development)

### 1. Clone repo & bật hook chặn bí mật

```bash
git clone <repo-url>
cd comink

# Bật pre-commit hook chặn commit .env, khóa API, private key
git config core.hooksPath .githooks
chmod +x .githooks/pre-commit     # macOS/Linux
```

### 2. Cấu hình biến môi trường

```bash
cp .env.example .env
# Điền các giá trị thật trong .env (KHÔNG commit file .env)
```

- **Docker Compose** đọc `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`, `REDIS_PASSWORD`.
- **Backend** nạp `.env` tự động khi khởi động (qua `DotNetEnv`), quy ước `__` tương ứng `:` (ví dụ `ConnectionStrings__Postgres`).
- **Thứ tự ưu tiên (cao → thấp):** biến môi trường OS → `dotnet user-secrets` → `.env` → `appsettings.Development.json`.

Khuyến nghị đặt bí mật dev bằng `user-secrets`:

```bash
cd backend/src/Comink.Api
dotnet user-secrets set "Jwt:Secret" "<chuỗi-ngẫu-nhiên-ít-nhất-32-ký-tự>"
dotnet user-secrets set "AdminSeed:Password" "<mật-khẩu-admin-mạnh>"
```

### 3. Khởi động hạ tầng Docker

```bash
docker compose -f infra/docker-compose.yml up -d
docker compose -f infra/docker-compose.yml ps
```

| Service | Địa chỉ cục bộ |
|---|---|
| PostgreSQL 17 | `localhost:5432` |
| Redis | `localhost:6379` |
| Mailpit (UI xem email dev) | http://localhost:8025 |
| LiveKit | `localhost:7880` |

### 4. Áp dụng Migration & (tùy chọn) Seed dữ liệu mẫu

```bash
cd backend
dotnet ef database update --project src/Comink.Infrastructure --startup-project src/Comink.Api
```

> Ở môi trường `Development`, backend tự áp migration còn thiếu và seed role `User`/`Admin`.

Để bật dữ liệu mẫu (`an.demo`, `binh.demo`, `chi.demo` — chỉ chạy ở `Development`, idempotent):

```bash
cd backend/src/Comink.Api
dotnet user-secrets set "DemoSeed:Enabled" "true"
dotnet user-secrets set "DemoSeed:Password" "<mật-khẩu-demo-mạnh>"
```

### 5. Chạy Backend API

```bash
cd backend
dotnet run --project src/Comink.Api
# Health check: http://localhost:5117/health
# OpenAPI spec: http://localhost:5117/openapi/v1.json
```

Bản chụp OpenAPI dùng cho client: [`docs/openapi/comink.v1.json`](docs/openapi/comink.v1.json) (xem [`docs/openapi/README.md`](docs/openapi/README.md)).

### 6. Chạy Web (React + Vite)

```bash
cd web
npm install
npm run dev
# http://localhost:5173
```

### 7. Chạy Mobile (Flutter)

```bash
cd mobile
flutter pub get

# Tạo file cấu hình cục bộ (đã git-ignore)
Copy-Item config\dev.example.json config\dev.json
# Điền API_BASE_URL và 4 khóa công khai Firebase trong config/dev.json

# Thiết bị Android cắm cáp USB (tự chạy adb reverse + kiểm tra /health)
.\scripts\run-dev.ps1

# Hoặc chạy Emulator (đặt API_BASE_URL = http://10.0.2.2:5117 trong config/dev.json)
flutter run -d emulator-5554 --dart-define-from-file=config/dev.json
```

Chi tiết chạy qua LAN/USB, bật FCM và khắc phục lỗi kết nối Android: xem [`mobile/README.md`](mobile/README.md).

> **Lưu ý khi test gọi thoại/video giữa 2 máy cục bộ:** Chạy [`infra/set-lan-ip.ps1`](infra/set-lan-ip.ps1) (hoặc thêm `-Tailscale` khi dùng Wi-Fi trường/công cộng có AP isolation) để LiveKit quảng bá đúng `rtc.node_ip` và đặt `LiveKit__PublicUrl` tương ứng. Trình duyệt yêu cầu secure context (`https://` hoặc `http://localhost`) để cấp quyền camera/micro.

---

## Triển khai Production & Build APK Release

Hướng dẫn chi tiết đầy đủ từng biến môi trường và webhook nằm tại [`docs/07_deployment_guide.md`](docs/07_deployment_guide.md).

### Kiến trúc Production
- **PostgreSQL 17:** Neon
- **Backend (.NET 10) + Redis:** Railway (build từ `backend/Dockerfile`, Healthcheck `/health`)
- **Web (React + Vite):** Vercel (`VITE_API_BASE_URL` trỏ về domain Railway, redeploy sau khi đổi biến)
- **Dịch vụ đi kèm:** Cloudinary (media), LiveKit Cloud + Egress (call & recording), Supabase Storage (lưu file `.mp4` ghi âm), Firebase FCM (`Firebase__ServiceAccountJson` trên Railway), Google Apps Script (gửi email HTTPS), Google Gemini API (`Ai__ApiKey` trên Railway).

### Chạy Migration lên Neon
```powershell
cd backend
$env:ConnectionStrings__Postgres="postgresql://<USER>:<PASSWORD>@<DIRECT_HOST>/<DB>?sslmode=require"
dotnet ef database update --configuration Release --project src/Comink.Infrastructure --startup-project src/Comink.Api
```

*(Khuyến nghị dùng Direct connection — không có `-pooler` — khi chạy EF Core migration. Ở `Production`, backend không tự chạy migration khi khởi động.)*

### Build Android APK Release (đầy đủ API Production + Firebase FCM)

Đảm bảo `mobile/config/dev.json` đã điền đủ 4 giá trị thật của Android app `com.comink.comink_mobile` từ Firebase Console (`FIREBASE_PROJECT_ID`, `FIREBASE_APP_ID`, `FIREBASE_API_KEY`, `FIREBASE_MESSAGING_SENDER_ID`), sau đó chạy:

```powershell
cd mobile
flutter build apk --release --dart-define-from-file=config/dev.json --dart-define=API_BASE_URL=https://<backend-domain>.up.railway.app
```

File đầu ra: `mobile/build/app/outputs/flutter-apk/app-release.apk`.

> **Quan trọng cho thông báo đẩy khi app đã tắt hẳn:**
> - Trên **Railway** phải có biến `Firebase__ServiceAccountJson` (chuỗi JSON 1 dòng của Firebase Service Account — **không** dùng `Firebase__ServiceAccountPath`). Kiểm tra **Deploy Logs** thấy dòng `Push FCM: BẬT (service account JSON lấy từ cấu hình)`.
> - **Lúc build APK bắt buộc** kèm `--dart-define-from-file=config/dev.json` để app khởi tạo Firebase, xin quyền thông báo Android và gửi FCM token về backend.

---

## Cấu trúc thư mục

```text
comink/
├── AGENTS.md                 # Quy tắc làm việc cho AI coding agent
├── README.md
├── .env.example              # Biến môi trường mẫu (không chứa bí mật)
├── .githooks/                # Git pre-commit hook chặn bí mật
├── .github/workflows/        # CI/CD (GitHub Actions)
├── docs/                     # Tài liệu dự án (nguồn chân lý)
│   ├── 01_COMINK_SPEC.md     # Đặc tả sản phẩm (CB / NC)
│   ├── 02_tech_stack_decisions.md
│   ├── 03_database_design.md # Thiết kế CSDL PostgreSQL & ERD
│   ├── 04_roadmap.md         # Lộ trình phát triển & checklist
│   ├── 05_api_contract.md    # Hợp đồng REST API & SignalR
│   ├── 06_known_issues.md    # Các lỗi đã biết
│   ├── 07_deployment_guide.md# Hướng dẫn deploy Neon + Railway + Vercel
│   ├── openapi/              # Bản chụp OpenAPI v1
│   └── tasks/                # Phân rã công việc theo từng giai đoạn
├── backend/                  # ASP.NET Core .NET 10 (Clean Architecture)
│   ├── Comink.slnx
│   ├── Dockerfile
│   ├── src/
│   │   ├── Comink.Domain/
│   │   ├── Comink.Application/
│   │   ├── Comink.Infrastructure/
│   │   └── Comink.Api/
│   └── tests/
│       ├── Comink.Domain.Tests/
│       ├── Comink.Application.Tests/
│       └── Comink.Api.IntegrationTests/
├── web/                      # React 19 + TypeScript + Vite 8
├── mobile/                   # Flutter Android (Riverpod + dio + go_router)
└── infra/                    # docker-compose, livekit.yaml, set-lan-ip.ps1
```

---

## Lệnh thường dùng

| Công việc | Lệnh | Thư mục |
|---|---|---|
| Bật / tắt hạ tầng dev | `docker compose -f infra/docker-compose.yml up -d` / `down` | gốc repo |
| Build backend | `dotnet build` | `backend/` |
| Chạy test backend | `dotnet test` | `backend/` |
| Format code backend | `dotnet format` | `backend/` |
| Chạy backend API | `dotnet run --project src/Comink.Api` | `backend/` |
| Tạo migration mới | `dotnet ef migrations add <Name> --project src/Comink.Infrastructure --startup-project src/Comink.Api --output-dir Persistence/Migrations` | `backend/` |
| Áp migration | `dotnet ef database update --project src/Comink.Infrastructure --startup-project src/Comink.Api` | `backend/` |
| Cài gói / chạy dev Web | `npm install` / `npm run dev` | `web/` |
| Lint / build Web | `npm run lint` / `npm run build` | `web/` |
| Analyze / test Mobile | `flutter analyze` / `flutter test` | `mobile/` |
| Build APK Release + FCM | `flutter build apk --release --dart-define-from-file=config/dev.json --dart-define=API_BASE_URL=https://<backend-domain>.up.railway.app` | `mobile/` |

---

## Quy tắc đóng góp & Tài liệu liên quan

- **Nhánh:** `main` luôn chạy được; phát triển trên `feature/<tên-tính-năng>`.
- **Commit:** Conventional Commits bằng tiếng Anh (`feat:`, `fix:`, `refactor:`, `docs:`, `test:`, `chore:`).
- **Migration:** chỉ một người tạo migration tại một thời điểm; `git pull` trước khi tạo mới.
- **Bảo mật:** không bao giờ commit `.env`, `mobile/config/dev.json`, file service account JSON hoặc khóa bí mật.

Xem thêm: [`AGENTS.md`](AGENTS.md) · [`docs/01_COMINK_SPEC.md`](docs/01_COMINK_SPEC.md) · [`docs/03_database_design.md`](docs/03_database_design.md) · [`docs/04_roadmap.md`](docs/04_roadmap.md) · [`docs/05_api_contract.md`](docs/05_api_contract.md) · [`docs/06_known_issues.md`](docs/06_known_issues.md) · [`docs/07_deployment_guide.md`](docs/07_deployment_guide.md).
