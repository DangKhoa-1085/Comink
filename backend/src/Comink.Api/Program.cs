// Program.cs — Entry point của Comink.Api
using Comink.Api.Common;
using Comink.Api.Endpoints;
using Comink.Api.Hubs;
using Comink.Api.Realtime;
using Comink.Application.Admin.Abstractions;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Identity.Validators;
using Comink.Infrastructure;
using Comink.Infrastructure.Media;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Serilog;

// --- Cấu hình Serilog sớm để bắt lỗi khởi động ---
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    // --- Nạp biến môi trường từ file .env ---
    // Thư mục làm việc khi `dotnet run` là thư mục project (backend/src/Comink.Api),
    // nên phải dò ngược lên các thư mục cha để tìm .env ở gốc repository.
    // File .env là tuỳ chọn: thiếu file thì dùng appsettings/user-secrets.
    // Biến môi trường đã có sẵn trong hệ điều hành KHÔNG bị ghi đè.
    static string? FindEnvFile(string startDirectory, int maxLevels = 6)
    {
        var dir = new DirectoryInfo(startDirectory);
        for (var i = 0; i < maxLevels && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    var envFilePath = FindEnvFile(Directory.GetCurrentDirectory());
    if (envFilePath is not null)
    {
        DotNetEnv.Env.NoClobber().Load(envFilePath);
        Log.Information("Đã nạp cấu hình từ {EnvFile}", envFilePath);
    }
    else
    {
        Log.Information("Không tìm thấy file .env — dùng appsettings và user-secrets");
    }

    var builder = WebApplication.CreateBuilder(args);

    // --- Serilog ---
    builder.Host.UseSerilog((context, services, config) =>
    {
        config
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .WriteTo.Console();
    });

    // --- Infrastructure (DbContext, Identity, JWT, Redis, v.v.) ---
    builder.Services.AddInfrastructure(builder.Configuration);

    // --- Validator của FluentValidation (đặt ở tầng Application) ---
    builder.Services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();

    // --- Phát sự kiện thời gian thực cho chat (cài đặt SignalR nằm ở tầng Api) ---
    builder.Services.AddScoped<Comink.Application.Messaging.Abstractions.IChatNotifier,
        Comink.Api.Realtime.SignalRChatNotifier>();

    // --- Phát sự kiện cuộc gọi (CallIncoming/CallUpdated/CallEnded) ---
    builder.Services.AddScoped<Comink.Application.Calls.Abstractions.ICallNotifier,
        Comink.Api.Realtime.SignalRCallNotifier>();

    // --- Phát sự kiện thời gian thực cho Comink Locket ---
    builder.Services.AddScoped<Comink.Application.Social.Abstractions.ILocketNotifier,
        Comink.Api.Realtime.SignalRLocketNotifier>();

    // --- Phát sự kiện thời gian thực cho thông báo và trạng thái kết bạn ---
    builder.Services.AddScoped<Comink.Application.Notifications.Abstractions.INotificationNotifier,
        Comink.Api.Realtime.SignalRNotificationNotifier>();

    // --- Quản trị (Giai đoạn 5): thông báo + ngắt kết nối SignalR khi tài khoản bị khóa ---
    // Sổ đăng ký kết nối phải là singleton: nó sống lâu hơn từng request/hub connection.
    builder.Services.AddSingleton<IUserConnectionRegistry, UserConnectionRegistry>();
    builder.Services.AddScoped<IAccountNotifier, SignalRAccountNotifier>();

    // --- Nhắn tin NC (Giai đoạn 7): chặn spam tín hiệu "đang nhập" phía server ---
    builder.Services.AddSingleton<ITypingThrottle, TypingThrottle>();

    // --- Dọn cuộc gọi đổ chuông quá hạn (30s) — bắt buộc phía server, client có thể đóng tab ---
    builder.Services.AddHostedService<Comink.Api.Realtime.CallRingTimeoutService>();

    // --- Dọn các khoảnh khắc Locket hết hạn 24 giờ ---
    builder.Services.AddHostedService<Comink.Api.Realtime.LocketExpiryCleanupService>();

    // --- Tổng hợp thống kê hoạt động hằng ngày cho Dashboard quản trị (Đợt 2) ---
    builder.Services.AddHostedService<Comink.Api.Realtime.DailyStatsBackgroundService>();

    // --- OpenAPI / Swagger ---
    // Mốc A: hợp đồng phải đủ ổn định để app Flutter sinh client từ đó.
    // - Khai báo security scheme Bearer JWT (Swagger UI hiện nút Authorize).
    // - Chỉ gắn yêu cầu bảo mật cho endpoint cần đăng nhập (bỏ login/register/refresh/health/webhook).
    builder.Services.AddOpenApi(options =>
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Access token JWT lấy từ /api/auth/login (không kèm tiền tố Bearer)."
            };

            return Task.CompletedTask;
        });

        options.AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            var requiresAuth = metadata.OfType<IAuthorizeData>().Any();
            var allowsAnonymous = metadata.OfType<IAllowAnonymous>().Any();

            if (requiresAuth && !allowsAnonymous)
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
                });
            }

            return Task.CompletedTask;
        });
    });

    // --- SignalR ---
    builder.Services.AddSignalR();

    // --- Rate Limiting (Đợt 1 Bảo mật NC) ---
    builder.Services.AddCominkRateLimiting(builder.Configuration);

    // --- CORS ---
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("AllowWebClient", policy =>
        {
            var allowedOrigins = Comink.Api.Common.CorsOriginsParser.Parse(
                builder.Configuration["FrontendUrl"]);
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials(); // cần cho SignalR
        });
    });

    // --- Forwarded Headers (cần khi chạy sau reverse proxy như Railway) ---
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // Reverse proxy của nền tảng cloud dùng IP động nên xóa danh sách mặc định (chỉ tin loopback).
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });

    // --- ProblemDetails cho error handling thống nhất ---
    // Lỗi do framework sinh (401 chưa xác thực, 403 thiếu quyền, 404 không tìm thấy, 405…)
    // không đi qua ApiResults nên thiếu trường `code`; bổ sung tại đây để client luôn dịch
    // được sang vi/en (docs/05_api_contract.md mục 5). Lỗi nghiệp vụ đã tự đặt `code`
    // trong ApiResults nên được giữ nguyên.
    builder.Services.AddProblemDetails(options =>
    {
        // Gắn `code` + `title` cho lỗi do framework sinh (401/403/404/… và 400 khi body JSON hỏng)
        // theo đúng một nguồn duy nhất là `code` — xem ApiResults.ApplyProblemDefaults.
        options.CustomizeProblemDetails = context =>
            Comink.Api.Common.ApiResults.ApplyProblemDefaults(context.ProblemDetails);
    });

    var app = builder.Build();

    // --- Middleware pipeline ---
    app.UseForwardedHeaders();
    app.UseSerilogRequestLogging();

    // --- Phục vụ tệp lưu cục bộ khi dev (phương án B: chỉ bật khi KHÔNG dùng Cloudinary) ---
    using (var mediaScope = app.Services.CreateScope())
    {
        var mediaOptions = mediaScope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<MediaStorageOptions>>().Value;

        if (!mediaOptions.UseCloudinary
            && mediaScope.ServiceProvider.GetRequiredService<IMediaStorage>() is LocalDiskMediaStorage localStorage)
        {
            Directory.CreateDirectory(localStorage.RootPath);
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(localStorage.RootPath),
                RequestPath = mediaOptions.PublicBaseUrl
            });
        }
    }

    // --- Trạng thái push FCM (Giai đoạn 6) ---
    // Thiếu cấu hình Firebase thì backend vẫn chạy và push bị bỏ qua (KI-06). Log rõ ở đây để
    // biết push đang BẬT hay TẮT, và cảnh báo khi đặt đường dẫn service account mà file không có
    // (trường hợp hay gặp nhất khi cấu hình FCM lần đầu).
    using (var pushScope = app.Services.CreateScope())
    {
        var pushOptions = pushScope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                Comink.Infrastructure.Notifications.FirebasePushOptions>>()
            .Value;
        var pushLogger = pushScope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Push.Fcm");

        if (!string.IsNullOrWhiteSpace(pushOptions.ServiceAccountJson))
        {
            pushLogger.LogInformation("Push FCM: BẬT (service account JSON lấy từ cấu hình)");
        }
        else if (!string.IsNullOrWhiteSpace(pushOptions.ServiceAccountPath))
        {
            if (File.Exists(pushOptions.ServiceAccountPath))
            {
                pushLogger.LogInformation(
                    "Push FCM: BẬT (service account: {Path})",
                    pushOptions.ServiceAccountPath);
            }
            else
            {
                pushLogger.LogWarning(
                    "Push FCM: TẮT — không tìm thấy file service account tại {Path}. "
                    + "Kiểm tra Firebase__ServiceAccountPath (hướng dẫn: mobile/README.md mục 3.2)",
                    pushOptions.ServiceAccountPath);
            }
        }
        else
        {
            pushLogger.LogInformation(
                "Push FCM: TẮT — thiếu Firebase__ServiceAccountPath/Firebase__ServiceAccountJson; "
                + "app vẫn chạy nhưng không có thông báo đẩy (hướng dẫn: mobile/README.md mục 3.2)");
        }
    }

    // --- Trạng thái LiveKit (Giai đoạn 4) ---
    // Ghi log cấu hình khi khởi động (không ghi ApiKey/ApiSecret) để phát hiện ngay
    // thiếu biến môi trường hoặc trỏ nhầm localhost trên Production.
    using (var liveKitScope = app.Services.CreateScope())
    {
        var liveKitOptions = liveKitScope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                Comink.Infrastructure.Calls.LiveKitOptions>>()
            .Value;
        var liveKitLogger = liveKitScope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Calls.LiveKit");

        if (!liveKitOptions.IsConfigured)
        {
            liveKitLogger.LogWarning(
                "LiveKit: TẮT — thiếu LiveKit__ApiKey hoặc LiveKit__ApiSecret; "
                + "cuộc gọi sẽ trả về CALL_PROVIDER_UNAVAILABLE (503).");
        }
        else if (!app.Environment.IsDevelopment()
                 && (liveKitOptions.ServerUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase)
                     || liveKitOptions.ServerUrl.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                     || liveKitOptions.ClientUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase)
                     || liveKitOptions.ClientUrl.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase)))
        {
            liveKitLogger.LogWarning(
                "LiveKit: BẬT nhưng đang trỏ về localhost (ServerUrl={ServerUrl}, ClientUrl={ClientUrl}) "
                + "ở môi trường {Environment} — kiểm tra LiveKit__Host và LiveKit__PublicUrl.",
                liveKitOptions.ServerUrl,
                liveKitOptions.ClientUrl,
                app.Environment.EnvironmentName);
        }
        else
        {
            liveKitLogger.LogInformation(
                "LiveKit: BẬT (ServerUrl={ServerUrl}, ClientUrl={ClientUrl})",
                liveKitOptions.ServerUrl,
                liveKitOptions.ClientUrl);
        }
    }

    // --- Trạng thái dịch vụ Email (Đợt 1 Bảo mật NC) ---
    using (var emailScope = app.Services.CreateScope())
    {
        var emailOptions = emailScope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                Comink.Infrastructure.Email.EmailOptions>>()
            .Value;
        var emailLogger = emailScope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Email");

        if (emailOptions.UseAppsScript)
        {
            var secretConfigured = !string.IsNullOrWhiteSpace(emailOptions.AppsScriptSecret);
            emailLogger.LogInformation(
                "Email: BẬT qua Google Apps Script Web App (secretConfigured={SecretConfigured})",
                secretConfigured);
            if (!secretConfigured)
            {
                emailLogger.LogWarning(
                    "Email: Thiếu Email__AppsScriptSecret — nên cấu hình secret khớp với Apps Script để chống spam.");
            }
        }
        else if (emailOptions.UseResendHttp)
        {
            emailLogger.LogInformation(
                "Email: BẬT qua Resend HTTPS API (from={From})",
                emailOptions.From);
        }
        else if (!string.IsNullOrWhiteSpace(emailOptions.Host))
        {
            emailLogger.LogInformation(
                "Email: BẬT qua SMTP ({Host}:{Port}, from={From})",
                emailOptions.Host,
                emailOptions.Port,
                emailOptions.From);
        }
        else
        {
            emailLogger.LogWarning(
                "Email: TẮT — chưa cấu hình Email__AppsScriptUrl, Email__ResendApiKey hoặc Email__Host; email xác minh và đặt lại mật khẩu sẽ bị bỏ qua.");
        }
    }

    // --- Trạng thái dịch vụ AI / Gemini (Đợt 3) ---
    using (var aiScope = app.Services.CreateScope())
    {
        var aiOptions = aiScope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                Comink.Infrastructure.Ai.AiProviderOptions>>()
            .Value;
        var aiLogger = aiScope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Ai");

        if (aiOptions.IsConfigured)
        {
            aiLogger.LogInformation(
                "AI ({Provider}): BẬT (model={Model}, dailyQuota={DailyQuota})",
                aiOptions.Provider,
                aiOptions.Model,
                aiOptions.DailyQuotaPerUser);
        }
        else
        {
            aiLogger.LogWarning(
                "AI: TẮT — chưa cấu hình Ai__ApiKey; chatbot và trợ lý AI sẽ trả AI_PROVIDER_UNAVAILABLE (503).");
        }
    }

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        // Tự động áp dụng migration và seed khi dev (bỏ qua khi dotnet ef chạy design-time)
        if (!EF.IsDesignTime)
        {
            await app.Services.ApplyMigrationsAsync();
        }
    }
    else if (!EF.IsDesignTime)
    {
        // Production: KHÔNG tự chạy migration (AGENTS.md mục 8.2), nhưng đảm bảo role
        // cơ bản (User, Admin) và tài khoản admin đầu tiên (nếu cấu hình AdminSeed) tồn tại.
        await app.Services.SeedEssentialDataAsync();
    }

    // Lỗi đọc body (JSON sai định dạng / sai kiểu / thiếu trường) do framework ném
    // BadHttpRequestException(400) → trả 400 + code VALIDATION_FAILED thay vì 500 INTERNAL_ERROR
    // (xem Common/ExceptionStatusMapper.cs và docs/05_api_contract.md mục 5).
    app.UseExceptionHandler(new ExceptionHandlerOptions
    {
        StatusCodeSelector = Comink.Api.Common.ExceptionStatusMapper.StatusCodeFor
    });

    // Ghi log mọi lỗi không xử lý được (kèm đường dẫn) trước khi trả ProblemDetails — nếu không,
    // lỗi 500 chỉ hiện ở client dưới dạng "Máy chủ gặp lỗi" mà không có dấu vết phía server.
    app.Use(async (context, next) =>
    {
        try
        {
            await next();
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            context.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("UnhandledException")
                .LogError(exception, "Lỗi không xử lý tại {Method} {Path}", context.Request.Method, context.Request.Path);
            throw;
        }
    });
    app.UseStatusCodePages();
    app.UseMiddleware<Comink.Api.Common.SecurityHeadersMiddleware>();
    app.UseCors("AllowWebClient");
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();

    // --- Health check endpoint ---
    app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTimeOffset.UtcNow }))
       .WithName("HealthCheck")
       .WithTags("System");

    // --- Endpoint nghiệp vụ (vertical slice theo nhóm tính năng) ---
    app.MapAuthEndpoints();
    app.MapUserEndpoints();
    app.MapAdminEndpoints();
    app.MapReportEndpoints();
    app.MapAiEndpoints();
    app.MapFriendshipEndpoints();
    app.MapFollowEndpoints();
    app.MapBlockEndpoints();
    app.MapPostEndpoints();
    app.MapCommentEndpoints();
    app.MapMediaEndpoints();
    app.MapAlbumEndpoints();
    app.MapLocketEndpoints();
    app.MapMessagingEndpoints();
    app.MapE2eeEndpoints();
    app.MapCallEndpoints();
    app.MapLiveKitWebhookEndpoints();
    app.MapNotificationEndpoints();

    // --- Hub SignalR ---
    // Group hội thoại được thêm khi kết nối (ChatHub.OnConnectedAsync); phát sự kiện qua IChatNotifier.
    app.MapHub<ChatHub>("/hub/chat");

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Ứng dụng khởi động thất bại");
}
finally
{
    Log.CloseAndFlush();
}

// Cần cho integration tests
public partial class Program { }
