// Cấu hình EF Core cho bảng `albums` và `album_items` (docs/03_database_design.md mục 3.5).
using Comink.Domain.Enums;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Comink.Infrastructure.Persistence.Configurations.Social;

public class AlbumConfiguration : IEntityTypeConfiguration<Album>
{
    public void Configure(EntityTypeBuilder<Album> builder)
    {
        builder.ToTable("albums", t =>
        {
            t.HasCheckConstraint("ck_albums_visibility", "visibility IN ('Public', 'Friends', 'OnlyMe')");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.Title).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Description).HasMaxLength(500);

        builder.Property(a => a.Visibility)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired()
            .HasDefaultValue(Visibility.Friends)
            // Tránh bẫy Visibility.Public = 0 bị EF bỏ qua khi INSERT.
            .HasSentinel((Visibility)(-1));

        builder.Property(a => a.CreatedAt).IsRequired();
        builder.Property(a => a.UpdatedAt).IsRequired();

        builder.HasOne(a => a.Owner)
            .WithMany()
            .HasForeignKey(a => a.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.CoverMedia)
            .WithMany()
            .HasForeignKey(a => a.CoverMediaId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(a => new { a.OwnerId, a.CreatedAt })
            .IsDescending(false, true);
    }
}

public class AlbumItemConfiguration : IEntityTypeConfiguration<AlbumItem>
{
    public void Configure(EntityTypeBuilder<AlbumItem> builder)
    {
        builder.ToTable("album_items");

        builder.HasKey(i => new { i.AlbumId, i.MediaId });

        builder.Property(i => i.SortOrder).IsRequired().HasDefaultValue((short)0);
        builder.Property(i => i.AddedAt).IsRequired();

        builder.HasOne(i => i.Album)
            .WithMany(a => a.Items)
            .HasForeignKey(i => i.AlbumId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.Media)
            .WithMany()
            .HasForeignKey(i => i.MediaId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(i => new { i.AlbumId, i.SortOrder, i.AddedAt })
            .IsDescending(false, false, true);
    }
}
