using Consent.Domain.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Consent.Persistence.Configurations;

/// <summary>Chat nội bộ (quyết định 145): chữ và hình của tin nhắn lưu dạng bản mã.</summary>
internal sealed class ChatConfiguration
    : IEntityTypeConfiguration<ChatConversation>, IEntityTypeConfiguration<ChatMember>, IEntityTypeConfiguration<ChatMessage>,
        IEntityTypeConfiguration<ChatImage>, IEntityTypeConfiguration<ChatPreference>,
        IEntityTypeConfiguration<ChatImageOriginal>, IEntityTypeConfiguration<ChatImageReveal>,
        IEntityTypeConfiguration<ChatEmergencyTeam>, IEntityTypeConfiguration<ChatEmergencyTeamMember>
{
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedStringConverter text, EncryptedBytesConverter bytes)
    {
        modelBuilder.Entity<ChatMessage>().Property(m => m.Text).HasColumnName("TextEncrypted").IsUnicode(false)
            .HasConversion((ValueConverter)text);
        modelBuilder.Entity<ChatPreference>().Property(p => p.QuickReplies).HasColumnName("QuickRepliesEncrypted").IsUnicode(false)
            .HasConversion((ValueConverter)text);
        // Hình không bao giờ sửa: so sánh theo tham chiếu, không so từng byte.
        modelBuilder.Entity<ChatImage>().Property(i => i.Content).HasColumnName("ContentEncrypted").IsUnicode(false).IsRequired()
            .HasConversion((ValueConverter)bytes)
            .Metadata.SetValueComparer(new ValueComparer<byte[]>((a, b) => ReferenceEquals(a, b), v => v.Length, v => v));
        modelBuilder.Entity<ChatImageOriginal>().Property(i => i.Content).HasColumnName("ContentEncrypted").IsUnicode(false).IsRequired()
            .HasConversion((ValueConverter)bytes)
            .Metadata.SetValueComparer(new ValueComparer<byte[]>((a, b) => ReferenceEquals(a, b), v => v.Length, v => v));
    }

    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("ChatConversations");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Name).HasMaxLength(ChatConversation.NameMaxLength);
        builder.Property(c => c.DirectKey).HasMaxLength(ChatConversation.DirectKeyLength).IsUnicode(false);
        builder.HasIndex(c => c.DirectKey).IsUnique();
        builder.HasIndex(c => c.DepartmentId).IsUnique();
    }

    public void Configure(EntityTypeBuilder<ChatMember> builder)
    {
        builder.ToTable("ChatMembers");
        builder.HasKey(m => new { m.ConversationId, m.UserId });
        builder.HasOne<ChatConversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => m.UserId);
    }

    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("ChatMessages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasOne<ChatConversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => new { m.ConversationId, m.Sequence }).IsUnique();
        builder.HasIndex(m => new { m.SenderId, m.ClientId }).IsUnique();
        builder.HasIndex(m => m.SentAtUtc);
        // Mã tin gốc của bản tự chuyển (quyết định 152): không đặt khóa ngoại vì tin gốc và bản chuyển hết hạn lưu, bị xóa riêng.
        builder.HasIndex(m => m.EscalatedFromId).HasFilter("[EscalatedFromId] IS NOT NULL");
        builder.HasIndex(m => m.CriticalNotificationId).HasFilter("[CriticalNotificationId] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<ChatEmergencyTeam> builder)
    {
        builder.ToTable("ChatEmergencyTeams");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(ChatEmergencyTeam.NameMaxLength).IsRequired();
        builder.HasMany(t => t.Members).WithOne().HasForeignKey(m => m.TeamId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ChatEmergencyTeamMember> builder)
    {
        builder.ToTable("ChatEmergencyTeamMembers");
        builder.HasKey(m => new { m.TeamId, m.UserId });
    }

    public void Configure(EntityTypeBuilder<ChatPreference> builder)
    {
        builder.ToTable("ChatPreferences");
        builder.HasKey(p => p.UserId);
        builder.Property(p => p.UserId).ValueGeneratedNever();
    }

    public void Configure(EntityTypeBuilder<ChatImageOriginal> builder)
    {
        builder.ToTable("ChatImageOriginals");
        builder.HasKey(i => i.ImageId);
        builder.Property(i => i.ImageId).ValueGeneratedNever();
        builder.Property(i => i.ContentType).HasMaxLength(50).IsRequired();
        builder.HasOne<ChatImage>().WithOne().HasForeignKey<ChatImageOriginal>(i => i.ImageId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(i => i.ExpiresAtUtc);
    }

    public void Configure(EntityTypeBuilder<ChatImageReveal> builder)
    {
        builder.ToTable("ChatImageReveals");
        builder.HasKey(r => new { r.ImageId, r.UserId });
        builder.HasOne<ChatImage>().WithMany().HasForeignKey(r => r.ImageId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ChatImage> builder)
    {
        builder.ToTable("ChatImages");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.ContentType).HasMaxLength(50).IsRequired();
        builder.HasOne<ChatConversation>().WithMany().HasForeignKey(i => i.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(i => i.SentAtUtc);
    }
}
