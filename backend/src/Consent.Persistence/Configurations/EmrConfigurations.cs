using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Nơi lưu PDF trên HIS (quyết định 196): mỗi mẫu phiếu một nơi lưu trên mỗi HIS.</summary>
internal sealed class EmrFilingPlaceConfiguration : IEntityTypeConfiguration<EmrFilingPlace>
{
    public void Configure(EntityTypeBuilder<EmrFilingPlace> builder)
    {
        builder.ToTable("EmrFilingPlaces");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Target).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(p => p.FormKind).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(p => p.TemplateCode).HasMaxLength(EmrFilingPlace.TemplateCodeMaxLength).IsRequired();
        builder.Property(p => p.DocumentTypeId).HasMaxLength(EmrFilingPlace.IdMaxLength).IsRequired();
        builder.Property(p => p.DocumentTypeCode).HasMaxLength(EmrFilingPlace.CodeMaxLength).IsRequired();
        builder.Property(p => p.DocumentTypeName).HasMaxLength(EmrFilingPlace.NameMaxLength).IsRequired();
        builder.Property(p => p.FolderId).HasMaxLength(EmrFilingPlace.IdMaxLength).IsRequired();
        builder.Property(p => p.FolderName).HasMaxLength(EmrFilingPlace.NameMaxLength).IsRequired();
        builder.Property(p => p.FolderGroupName).HasMaxLength(EmrFilingPlace.GroupNameMaxLength);
        builder.HasIndex(p => new { p.Target, p.FormKind, p.TemplateCode }).IsUnique();
        builder.HasRowVersion();
    }
}

/// <summary>Liên kết tài khoản HIS (quyết định 196): mỗi người một liên kết trên mỗi HIS; không có mật khẩu, tên đăng nhập HIS.</summary>
internal sealed class HisAccountLinkConfiguration : IEntityTypeConfiguration<HisAccountLink>
{
    public void Configure(EntityTypeBuilder<HisAccountLink> builder)
    {
        builder.ToTable("HisAccountLinks");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Target).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(l => l.EmployeeId).HasMaxLength(HisAccountLink.EmployeeIdMaxLength).IsRequired();
        builder.Property(l => l.EmployeeName).HasMaxLength(HisAccountLink.EmployeeNameMaxLength);
        builder.HasIndex(l => new { l.Target, l.UserId }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Lần gửi PDF lên HIS (quyết định 196): mỗi lần ký của một phiếu có một dòng trên mỗi HIS, nên không gửi trùng.</summary>
internal sealed class EmrSubmissionConfiguration : IEntityTypeConfiguration<EmrSubmission>
{
    public void Configure(EntityTypeBuilder<EmrSubmission> builder)
    {
        builder.ToTable("EmrSubmissions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Target).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(s => s.FormKind).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(s => s.AttachmentId).HasMaxLength(EmrSubmission.AttachmentIdLength).IsUnicode(false).IsRequired();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(s => s.StartedByName).HasMaxLength(EmrSubmission.NameMaxLength).IsRequired();
        builder.Property(s => s.HisEmployeeId).HasMaxLength(HisAccountLink.EmployeeIdMaxLength);
        builder.Property(s => s.DocumentTypeName).HasMaxLength(EmrFilingPlace.NameMaxLength);
        builder.Property(s => s.FolderName).HasMaxLength(EmrFilingPlace.NameMaxLength);
        builder.Property(s => s.PdfKey).HasMaxLength(EmrSubmission.PdfKeyMaxLength).IsUnicode(false);
        builder.Property(s => s.PdfSha256).HasMaxLength(64).IsUnicode(false);
        builder.Property(s => s.FileName).HasMaxLength(EmrSubmission.FileNameMaxLength);
        builder.Property(s => s.FilePath).HasMaxLength(EmrSubmission.FilePathMaxLength);
        builder.Property(s => s.Error).HasMaxLength(EmrSubmission.ErrorMaxLength);
        builder.Property(s => s.EncounterNo).HasMaxLength(ConsentEncounter.NumberMaxLength);
        builder.Property(s => s.DocumentTypeId).HasMaxLength(EmrFilingPlace.IdMaxLength);
        builder.Property(s => s.FolderId).HasMaxLength(EmrFilingPlace.IdMaxLength);

        // FormId trỏ tới một trong hai bảng phiếu nên không có khóa ngoại.
        builder.HasIndex(s => new { s.FormId, s.Target, s.FormKind, s.SignedAtUtc }).IsUnique();
        builder.HasIndex(s => s.AttachmentId).IsUnique();
        // Phiếu đang chờ tự gửi lại, lần gửi bị gián đoạn (quyết định 206); file phần mềm đã gửi cho một lượt tiếp nhận.
        builder.HasIndex(s => new { s.Status, s.NextAttemptAtUtc });
        builder.HasIndex(s => s.EncounterNo).HasFilter("[EncounterNo] IS NOT NULL");
        builder.HasRowVersion();
    }
}
