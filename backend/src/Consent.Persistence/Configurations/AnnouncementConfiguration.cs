using Consent.Domain.Announcements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Thông báo toàn hệ thống (quyết định 144).</summary>
internal sealed class AnnouncementConfiguration
    : IEntityTypeConfiguration<Announcement>, IEntityTypeConfiguration<AnnouncementRead>, IEntityTypeConfiguration<AnnouncementImage>
{
    public void Configure(EntityTypeBuilder<Announcement> builder)
    {
        builder.ToTable("Announcements");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Title).HasMaxLength(Announcement.TitleMaxLength).IsRequired();
        builder.Property(a => a.Icon).HasMaxLength(Announcement.IconMaxLength);
        builder.Property(a => a.Theme).HasMaxLength(Announcement.ThemeMaxLength).IsRequired();
        builder.Property(a => a.ContentJson).IsRequired();
        builder.HasIndex(a => a.EndsAtUtc);
        builder.HasRowVersion();
    }

    public void Configure(EntityTypeBuilder<AnnouncementRead> builder)
    {
        builder.ToTable("AnnouncementReads");
        builder.HasKey(r => new { r.AnnouncementId, r.UserId });
        builder.HasOne<Announcement>().WithMany().HasForeignKey(r => r.AnnouncementId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<AnnouncementImage> builder)
    {
        builder.ToTable("AnnouncementImages");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.ContentType).HasMaxLength(50).IsRequired();
        builder.Property(i => i.Content).IsRequired();
        // Không khai báo khóa ngoại: hình tải lên trước khi có thông báo, dịch vụ gắn và dọn hình.
        builder.HasIndex(i => i.AnnouncementId);
    }
}
