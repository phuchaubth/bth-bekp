using Consent.Domain.Documents;
using Consent.Domain.Identity;
using Consent.Domain.Meetings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>
/// Hồ sơ trình ký văn bản (quyết định 93): mã theo năm và số thứ tự không trùng; khoa/phòng lưu theo lúc lập (không khóa ngoại tới danh mục
/// khoa); rowversion để hai người thao tác cùng lúc không ghi đè nhau. Các bước ký, nhật ký xóa theo hồ sơ (hồ sơ không bị xóa, chỉ hủy).
/// </summary>
internal sealed class DocRequestConfiguration : IEntityTypeConfiguration<DocRequest>
{
    public void Configure(EntityTypeBuilder<DocRequest> builder)
    {
        builder.ToTable("DocRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => new { r.Year, r.Number }).IsUnique();
        builder.Property(r => r.Title).HasMaxLength(DocRequest.TitleMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(r => r.DocType).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Summary).HasMaxLength(DocRequest.SummaryMaxLength);
        builder.Property(r => r.RequestedByName).HasMaxLength(DocRequest.NameMaxLength);
        builder.Property(r => r.DrafterName).HasMaxLength(DocRequest.NameMaxLength).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.IssuedNumber).HasMaxLength(DocRequest.IssuedNumberMaxLength).UseCollation(Collations.AccentInsensitive);
        builder.Property(r => r.IssuedByName).HasMaxLength(DocRequest.NameMaxLength);
        builder.Property(r => r.CancelledByName).HasMaxLength(DocRequest.NameMaxLength);
        builder.Property(r => r.CancelReason).HasMaxLength(DocRequest.NoteMaxLength);
        builder.Ignore(r => r.Code);
        builder.Ignore(r => r.OwnerUserId);
        builder.Ignore(r => r.IsOpen);
        builder.Ignore(r => r.IsWithDrafter);
        builder.Ignore(r => r.CurrentStep);

        // Hồ sơ tôi soạn, tôi giao, chờ tôi ký; hồ sơ chờ ban hành và sổ văn bản.
        builder.HasIndex(r => new { r.DrafterUserId, r.Status });
        builder.HasIndex(r => r.RequestedByUserId);
        builder.HasIndex(r => r.CurrentSignerUserId);
        builder.HasIndex(r => new { r.Status, r.CreatedAtUtc });
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.DrafterUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Steps).WithOne().HasForeignKey(s => s.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Steps).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(r => r.Events).WithOne().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Events).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Bước ký: mỗi lần trình, mỗi thứ tự một dòng.</summary>
internal sealed class DocStepConfiguration : IEntityTypeConfiguration<DocStep>
{
    public void Configure(EntityTypeBuilder<DocStep> builder)
    {
        builder.ToTable("DocSteps");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.SignerName).HasMaxLength(DocRequest.NameMaxLength).IsRequired();
        builder.Property(s => s.SignerTitle).HasMaxLength(DocRequest.SignerTitleMaxLength);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Comment).HasMaxLength(DocRequest.NoteMaxLength);
        builder.HasIndex(s => new { s.RequestId, s.Round, s.Order }).IsUnique();
        builder.HasIndex(s => s.SignerUserId);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.SignerUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Nhật ký trình ký: thứ tự trong hồ sơ không trùng (hai thao tác cùng lúc thì một thao tác phải làm lại).</summary>
internal sealed class DocEventConfiguration : IEntityTypeConfiguration<DocEvent>
{
    public void Configure(EntityTypeBuilder<DocEvent> builder)
    {
        builder.ToTable("DocEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Note).HasMaxLength(DocRequest.EventNoteMaxLength);
        builder.Property(e => e.ByName).HasMaxLength(DocRequest.NameMaxLength).IsRequired();
        builder.HasIndex(e => new { e.RequestId, e.Sequence }).IsUnique();
    }
}

/// <summary>File của hồ sơ: nội dung nằm trong kho tài liệu mã hóa, CSDL chỉ giữ khóa lưu trữ.</summary>
internal sealed class DocFileConfiguration : IEntityTypeConfiguration<DocFile>
{
    public void Configure(EntityTypeBuilder<DocFile> builder)
    {
        builder.ToTable("DocFiles");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.FileName).HasMaxLength(MeetingFileTypes.NameMaxLength).IsRequired();
        builder.Property(f => f.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(f => f.StorageKey).HasMaxLength(DocFile.StorageKeyMaxLength).IsRequired();
        builder.Property(f => f.UploadedByName).HasMaxLength(DocRequest.NameMaxLength).IsRequired();
        builder.HasIndex(f => new { f.RequestId, f.UploadedAtUtc });
        builder.HasOne<DocRequest>().WithMany().HasForeignKey(f => f.RequestId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Lượt tải file theo từng phần (tạm thời): các phần xóa theo lượt tải.</summary>
internal sealed class DocUploadConfiguration : IEntityTypeConfiguration<DocUpload>
{
    public void Configure(EntityTypeBuilder<DocUpload> builder)
    {
        builder.ToTable("DocUploads");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(u => u.FileName).HasMaxLength(MeetingFileTypes.NameMaxLength).IsRequired();
        builder.HasIndex(u => u.CreatedAtUtc);
        builder.HasIndex(u => u.UserId);
        builder.HasOne<DocRequest>().WithMany().HasForeignKey(u => u.RequestId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DocUploadChunkConfiguration : IEntityTypeConfiguration<DocUploadChunk>
{
    public void Configure(EntityTypeBuilder<DocUploadChunk> builder)
    {
        builder.ToTable("DocUploadChunks");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Content).IsRequired();
        builder.HasIndex(c => new { c.UploadId, c.Index }).IsUnique();
        builder.HasOne<DocUpload>().WithMany().HasForeignKey(c => c.UploadId).OnDelete(DeleteBehavior.Cascade);
    }
}
