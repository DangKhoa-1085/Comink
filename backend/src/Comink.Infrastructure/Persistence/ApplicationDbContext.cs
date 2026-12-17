// ApplicationDbContext — EF Core DbContext chính
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Persistence;

/// <summary>
/// DbContext chính của Comink.
/// Kế thừa từ IdentityDbContext để tích hợp ASP.NET Core Identity.
/// Dùng EFCore.NamingConventions để tự chuyển PascalCase → snake_case.
/// </summary>
public class ApplicationDbContext : IdentityDbContext<
    ApplicationUser, IdentityRole<Guid>, Guid,
    IdentityUserClaim<Guid>, IdentityUserRole<Guid>, IdentityUserLogin<Guid>,
    IdentityRoleClaim<Guid>, IdentityUserToken<Guid>>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    // --- Identity mở rộng ---
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    // --- Mạng xã hội (Giai đoạn 2) ---
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostMedia> PostMediaLinks => Set<PostMedia>();
    public DbSet<PostLike> PostLikes => Set<PostLike>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<LocketMoment> LocketMoments => Set<LocketMoment>();
    public DbSet<LocketRecipient> LocketRecipients => Set<LocketRecipient>();
    public DbSet<LocketReaction> LocketReactions => Set<LocketReaction>();

    // --- Hình ảnh và tệp (Giai đoạn 2 & [NC] 3.4) ---
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<Album> Albums => Set<Album>();
    public DbSet<AlbumItem> AlbumItems => Set<AlbumItem>();

    // --- Nhắn tin (Giai đoạn 3) ---
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();
    public DbSet<UserE2eeKey> UserE2eeKeys => Set<UserE2eeKey>();
    public DbSet<ConversationE2eeKey> ConversationE2eeKeys => Set<ConversationE2eeKey>();

    // --- Nhắn tin nâng cao (Giai đoạn 7 — Ưu tiên 2, M7) ---
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<PinnedMessage> PinnedMessages => Set<PinnedMessage>();

    // --- Cuộc gọi (Giai đoạn 4) ---
    public DbSet<Call> Calls => Set<Call>();
    public DbSet<CallParticipant> CallParticipants => Set<CallParticipant>();
    public DbSet<CallRecording> CallRecordings => Set<CallRecording>();

    // --- Thông báo / push (Giai đoạn 6) ---
    public DbSet<UserDevice> UserDevices => Set<UserDevice>();
    public DbSet<Notification> Notifications => Set<Notification>();

    // --- Quản trị & Kiểm duyệt nâng cao (Giai đoạn 7 — Ưu tiên 7) ---
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<DailyStat> DailyStats => Set<DailyStat>();
    public DbSet<BannedKeyword> BannedKeywords => Set<BannedKeyword>();

    // --- Trợ lý AI & Nhật ký sử dụng (Giai đoạn 7 — Ưu tiên 8) ---
    public DbSet<AiConversation> AiConversations => Set<AiConversation>();
    public DbSet<AiMessage> AiMessages => Set<AiMessage>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Áp dụng tất cả IEntityTypeConfiguration<T> từ cùng assembly
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        // Ánh xạ hàm PostgreSQL tuỳ biến để gọi được từ LINQ (tìm kiếm không dấu).
        builder.HasDbFunction(typeof(CominkDbFunctions).GetMethod(nameof(CominkDbFunctions.ImmutableUnaccent))!)
            .HasName("immutable_unaccent")
            .HasSchema("public");

        // Đổi tên bảng Identity sang snake_case (EFCore.NamingConventions đã xử lý cột,
        // nhưng tên bảng Identity cần đổi thủ công vì chúng được đặt tên cứng)
        builder.Entity<ApplicationUser>().ToTable("users");
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Chỉ áp dụng nếu chưa được cấu hình từ bên ngoài (ví dụ từ AddDbContext)
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseSnakeCaseNamingConvention();
        }
    }
}
