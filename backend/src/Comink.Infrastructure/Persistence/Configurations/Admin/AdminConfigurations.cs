// Cấu hình EF Core cho module Quản trị NC: reports, audit_logs, daily_stats, banned_keywords
// theo docs/03_database_design.md mục 3.6, 4 và 5.2.
using Comink.Domain.Enums;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Comink.Infrastructure.Persistence.Configurations.Admin;

public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.ToTable("reports", t =>
        {
            t.HasCheckConstraint("ck_reports_target_type", "target_type IN ('Post', 'Comment', 'Message', 'User')");
            t.HasCheckConstraint("ck_reports_reason", "reason IN ('Spam', 'Harassment', 'Inappropriate', 'Misinformation', 'Other')");
            t.HasCheckConstraint("ck_reports_status", "status IN ('Pending', 'Resolved', 'Dismissed')");
        });

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.TargetType)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(r => r.Reason)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(r => r.Description).HasMaxLength(1000);

        builder.Property(r => r.Status)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired()
            .HasDefaultValue(ReportStatus.Pending);

        builder.Property(r => r.ResolutionNote).HasMaxLength(1000);
        builder.Property(r => r.CreatedAt).IsRequired();

        builder.HasOne(r => r.Reporter)
            .WithMany()
            .HasForeignKey(r => r.ReporterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.TargetOwner)
            .WithMany()
            .HasForeignKey(r => r.TargetOwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.Handler)
            .WithMany()
            .HasForeignKey(r => r.HandledBy)
            .OnDelete(DeleteBehavior.Restrict);

        // Chống một người báo cáo trùng cùng một đối tượng
        builder.HasIndex(r => new { r.ReporterId, r.TargetType, r.TargetId })
            .IsUnique()
            .HasDatabaseName("ux_reports_reporter_target");

        // Hàng đợi báo cáo & tra cứu theo đối tượng
        builder.HasIndex(r => new { r.Status, r.CreatedAt });
        builder.HasIndex(r => new { r.TargetType, r.TargetId });
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.Action).HasMaxLength(48).IsRequired();
        builder.Property(a => a.TargetType).HasMaxLength(16);
        builder.Property(a => a.Details).HasColumnType("jsonb");
        builder.Property(a => a.IpAddress).HasColumnType("inet");
        builder.Property(a => a.CreatedAt).IsRequired();

        builder.HasOne(a => a.Admin)
            .WithMany()
            .HasForeignKey(a => a.AdminId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.AdminId, a.CreatedAt });
        builder.HasIndex(a => a.CreatedAt);
    }
}

public class DailyStatConfiguration : IEntityTypeConfiguration<DailyStat>
{
    public void Configure(EntityTypeBuilder<DailyStat> builder)
    {
        builder.ToTable("daily_stats");

        builder.HasKey(d => d.StatDate);
        builder.Property(d => d.StatDate).ValueGeneratedNever();

        builder.Property(d => d.NewUsers).HasDefaultValue(0);
        builder.Property(d => d.ActiveUsers).HasDefaultValue(0);
        builder.Property(d => d.NewPosts).HasDefaultValue(0);
        builder.Property(d => d.NewComments).HasDefaultValue(0);
        builder.Property(d => d.NewMessages).HasDefaultValue(0);
        builder.Property(d => d.CallsCount).HasDefaultValue(0);
        builder.Property(d => d.ReportsCount).HasDefaultValue(0);
    }
}

public class BannedKeywordConfiguration : IEntityTypeConfiguration<BannedKeyword>
{
    public void Configure(EntityTypeBuilder<BannedKeyword> builder)
    {
        builder.ToTable("banned_keywords", t =>
            t.HasCheckConstraint("ck_banned_keywords_action", "action IN ('Flag', 'Block')"));

        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();

        builder.Property(k => k.Keyword).HasMaxLength(100).IsRequired();
        builder.Property(k => k.Action)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(k => k.CreatedAt).IsRequired();

        builder.HasIndex(k => k.Keyword).IsUnique();

        builder.HasOne(k => k.Creator)
            .WithMany()
            .HasForeignKey(k => k.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
