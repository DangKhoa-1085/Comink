// Cấu hình EF Core cho 2 bảng khóa mã hóa đầu cuối: user_e2ee_keys và conversation_e2ee_keys.
using Comink.Domain.Messaging;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Comink.Infrastructure.Persistence.Configurations.Messaging;

public class UserE2eeKeyConfiguration : IEntityTypeConfiguration<UserE2eeKey>
{
    public void Configure(EntityTypeBuilder<UserE2eeKey> builder)
    {
        builder.ToTable("user_e2ee_keys", t =>
        {
            t.HasCheckConstraint(
                "ck_user_e2ee_keys_kdf_iterations",
                $"kdf_iterations >= {E2eeRules.MinKdfIterations}");
        });

        builder.HasKey(k => k.UserId);

        builder.Property(k => k.PublicKeyJwk).HasMaxLength(E2eeRules.MaxPublicKeyLength).IsRequired();
        builder.Property(k => k.EncryptedPrivateKey).HasMaxLength(E2eeRules.MaxEncryptedPrivateKeyLength).IsRequired();
        builder.Property(k => k.KeySalt).HasMaxLength(E2eeRules.MaxSaltOrIvLength).IsRequired();
        builder.Property(k => k.KeyIv).HasMaxLength(E2eeRules.MaxSaltOrIvLength).IsRequired();
        builder.Property(k => k.KdfIterations).IsRequired();
        builder.Property(k => k.KeyFingerprint).HasMaxLength(E2eeRules.MaxFingerprintLength).IsRequired();
        builder.Property(k => k.CreatedAt).IsRequired();
        builder.Property(k => k.UpdatedAt).IsRequired();

        builder.HasOne(k => k.User)
            .WithOne()
            .HasForeignKey<UserE2eeKey>(k => k.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class ConversationE2eeKeyConfiguration : IEntityTypeConfiguration<ConversationE2eeKey>
{
    public void Configure(EntityTypeBuilder<ConversationE2eeKey> builder)
    {
        builder.ToTable("conversation_e2ee_keys", t =>
        {
            t.HasCheckConstraint("ck_conversation_e2ee_keys_version", "key_version >= 1");
        });

        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();

        builder.Property(k => k.KeyVersion).IsRequired();
        builder.Property(k => k.WrappedKey).HasMaxLength(E2eeRules.MaxWrappedKeyLength).IsRequired();
        builder.Property(k => k.WrapIv).HasMaxLength(E2eeRules.MaxSaltOrIvLength).IsRequired();
        builder.Property(k => k.SenderPublicKeyJwk).HasMaxLength(E2eeRules.MaxPublicKeyLength).IsRequired();
        builder.Property(k => k.CreatedAt).IsRequired();

        builder.HasOne(k => k.Conversation)
            .WithMany()
            .HasForeignKey(k => k.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(k => k.User)
            .WithMany()
            .HasForeignKey(k => k.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(k => k.Creator)
            .WithMany()
            .HasForeignKey(k => k.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(k => new { k.ConversationId, k.KeyVersion, k.UserId }).IsUnique();
        builder.HasIndex(k => new { k.ConversationId, k.UserId });
    }
}
