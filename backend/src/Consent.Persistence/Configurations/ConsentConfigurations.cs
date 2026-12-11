using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Consent.Persistence.Configurations;

internal sealed class TemplateEmrMappingConfiguration : IEntityTypeConfiguration<TemplateEmrMapping>
{
    public void Configure(EntityTypeBuilder<TemplateEmrMapping> builder)
    {
        builder.ToTable("TemplateEmrMappings");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => m.TemplateId).IsUnique();
        builder.HasOne<ConsentTemplate>().WithMany().HasForeignKey(m => m.TemplateId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(m => m.DocumentTypeId).HasMaxLength(TemplateEmrMapping.IdMaxLength).IsRequired();
        builder.Property(m => m.DocumentTypeCode).HasMaxLength(TemplateEmrMapping.CodeMaxLength).IsRequired();
        builder.Property(m => m.DocumentTypeName).HasMaxLength(TemplateEmrMapping.NameMaxLength).IsRequired();
        builder.Property(m => m.FolderId).HasMaxLength(TemplateEmrMapping.IdMaxLength).IsRequired();
        builder.Property(m => m.FolderName).HasMaxLength(TemplateEmrMapping.NameMaxLength).IsRequired();
        builder.Property(m => m.FolderGroupName).HasMaxLength(TemplateEmrMapping.GroupNameMaxLength);
    }
}

internal sealed class EmrSubmissionConfiguration : IEntityTypeConfiguration<EmrSubmission>
{
    public void Configure(EntityTypeBuilder<EmrSubmission> builder)
    {
        builder.ToTable("EmrSubmissions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => s.FormId).IsUnique();
        builder.HasOne<ConsentForm>().WithMany().HasForeignKey(s => s.FormId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(s => s.AttachmentId).HasMaxLength(EmrSubmission.AttachmentIdLength).IsUnicode(false).IsRequired();
        builder.HasIndex(s => s.AttachmentId).IsUnique();
        builder.Property(s => s.HisEmployeeId).HasMaxLength(EmrSubmission.EmployeeIdMaxLength);
        builder.Property(s => s.FileName).HasMaxLength(EmrSubmission.FileNameMaxLength);
        builder.Property(s => s.FilePath).HasMaxLength(EmrSubmission.FilePathMaxLength);
        builder.Property(s => s.SentPdfSha256).HasMaxLength(64).IsUnicode(false);
        builder.Property(s => s.Error).HasMaxLength(EmrSubmission.ErrorMaxLength);
        builder.HasRowVersion();
    }
}

internal sealed class ConsentTemplateConfiguration : IEntityTypeConfiguration<ConsentTemplate>
{
    public void Configure(EntityTypeBuilder<ConsentTemplate> builder)
    {
        builder.ToTable("ConsentTemplates");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Code).HasMaxLength(ConsentTemplate.CodeMaxLength).IsRequired();
        builder.HasIndex(t => t.Code).IsUnique();
        builder.Property(t => t.Name).HasMaxLength(ConsentTemplate.NameMaxLength).IsRequired();
        builder.Property(t => t.HospitalSignerRoleCode).HasMaxLength(ConsentTemplate.RoleCodeMaxLength).IsRequired();
        builder.HasOne<Department>().WithMany().HasForeignKey(t => t.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Versions).WithOne().HasForeignKey(v => v.TemplateId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Versions).HasField("_versions").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(t => t.PublishedVersion);
        builder.Ignore(t => t.DraftVersion);
        builder.HasRowVersion();
    }
}

internal sealed class ConsentTemplateVersionConfiguration : IEntityTypeConfiguration<ConsentTemplateVersion>
{
    public void Configure(EntityTypeBuilder<ConsentTemplateVersion> builder)
    {
        builder.ToTable("ConsentTemplateVersions");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.ContentJson).IsRequired();
        builder.HasIndex(v => new { v.TemplateId, v.VersionNo }).IsUnique();
    }
}

/// <summary>Mã ký trên điện thoại riêng của người bệnh (quyết định 32): chỉ lưu mã băm, có rowversion để hai máy không cùng mở.</summary>
internal sealed class RemoteSigningLinkConfiguration : IEntityTypeConfiguration<RemoteSigningLink>
{
    public void Configure(EntityTypeBuilder<RemoteSigningLink> builder)
    {
        builder.ToTable("RemoteSigningLinks");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.CodeHash).HasMaxLength(RemoteSigningLink.HashLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.HasIndex(l => l.CodeHash).IsUnique();
        builder.Property(l => l.DeviceKeyHash).HasMaxLength(RemoteSigningLink.HashLength).IsFixedLength().IsUnicode(false);
        builder.Property(l => l.FormIds).IsRequired();
        builder.Property(l => l.CancelReason).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(l => l.SessionId);
        builder.HasOne<Patient>().WithMany().HasForeignKey(l => l.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(l => l.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

internal sealed class ConsentFormConfiguration : IEntityTypeConfiguration<ConsentForm>
{
    public void Configure(EntityTypeBuilder<ConsentForm> builder)
    {
        builder.ToTable("ConsentForms");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.FormNo).HasMaxLength(ConsentForm.FormNoMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(f => f.FormNo).IsUnique();
        builder.Property(f => f.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(f => f.SignerKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.CancelReason).HasMaxLength(ConsentForm.ReasonMaxLength);
        builder.Property(f => f.RevokeReason).HasMaxLength(ConsentForm.ReasonMaxLength);
        builder.Property(f => f.Decision).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.SignedPdfKey).HasMaxLength(200).IsUnicode(false);
        builder.Property(f => f.SignedPdfSha256).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        builder.HasOne<ConsentForm>().WithMany().HasForeignKey(f => f.ReplacesFormId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => f.ReplacesFormId).IsUnique().HasFilter("[ReplacesFormId] IS NOT NULL");
        builder.HasOne<ConsentForm>().WithMany().HasForeignKey(f => f.InheritedFromFormId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => f.BundleId).HasFilter("[BundleId] IS NOT NULL");
        builder.Property(f => f.KioskIdentity).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.EncounterNo).HasMaxLength(ConsentEncounter.NumberMaxLength);
        builder.Property(f => f.EncounterPlace).HasMaxLength(ConsentEncounter.TextMaxLength);
        builder.Property(f => f.EncounterReceivedBy).HasMaxLength(ConsentEncounter.TextMaxLength);
        builder.HasIndex(f => new { f.PatientId, f.EncounterNo }).HasFilter("[EncounterNo] IS NOT NULL");

        builder.HasMany(f => f.Signatures).WithOne().HasForeignKey(s => s.FormId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(f => f.Signatures).HasField("_signatures").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(f => f.PatientSignature);
        builder.Ignore(f => f.HospitalSignature);
        builder.Ignore(f => f.StepSignatures);

        // Tham chiếu chỉ để toàn vẹn dữ liệu; không xóa dây chuyền (phiếu là hồ sơ cần lưu trữ).
        builder.HasOne<Patient>().WithMany().HasForeignKey(f => f.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ConsentTemplate>().WithMany().HasForeignKey(f => f.TemplateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ConsentTemplateVersion>().WithMany().HasForeignKey(f => f.TemplateVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(f => f.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(f => f.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(f => new { f.Status, f.DepartmentId, f.CreatedAtUtc });
        builder.HasIndex(f => f.PatientId);
        builder.HasIndex(f => f.TemplateId);
        // Báo cáo, xuất dữ liệu (lọc theo ngày lập) và trang tổng quan: đếm/nhóm chỉ cần đọc chỉ mục, không đọc cả dòng
        // (dòng phiếu có nội dung mã hóa khá lớn).
        builder.HasIndex(f => f.CreatedAtUtc).IncludeProperties(f => new
        {
            f.DepartmentId, f.TemplateId, f.Status, f.Decision, f.SignerKind, f.CreatedByUserId, f.CompletedAtUtc,
        });
        builder.HasIndex(f => f.CompletedAtUtc).HasFilter("[CompletedAtUtc] IS NOT NULL")
            .IncludeProperties(f => new { f.DepartmentId, f.CreatedByUserId });
        builder.HasIndex(f => f.RevokedAtUtc).HasFilter("[RevokedAtUtc] IS NOT NULL")
            .IncludeProperties(f => new { f.DepartmentId, f.CreatedByUserId });
        builder.HasIndex(f => new { f.CreatedByUserId, f.Status });
        builder.HasRowVersion();
    }

    /// <summary>Nội dung phiếu và thông tin đóng băng có dữ liệu cá nhân: lưu dạng bản mã (AES-256-GCM).</summary>
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedStringConverter encrypted)
    {
        modelBuilder.Entity<ConsentForm>(builder =>
        {
            builder.Property(f => f.DataJson).HasColumnName("DataEncrypted").IsUnicode(false).IsRequired()
                .HasConversion((ValueConverter)encrypted);
            builder.Property(f => f.SnapshotJson).HasColumnName("SnapshotEncrypted").IsUnicode(false)
                .HasConversion((ValueConverter)encrypted);
        });
    }
}

internal sealed class ConsentSignatureConfiguration : IEntityTypeConfiguration<ConsentSignature>
{
    public void Configure(EntityTypeBuilder<ConsentSignature> builder)
    {
        builder.ToTable("ConsentSignatures");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Role).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Method).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.SignerName).HasMaxLength(ConsentSignature.NameMaxLength).IsRequired();
        builder.Property(s => s.SignerTitle).HasMaxLength(ConsentSignature.TitleMaxLength);
        builder.Property(s => s.Device).HasMaxLength(ConsentSignature.DeviceMaxLength);
        builder.Property(s => s.StepKey).HasMaxLength(ConsentSignature.StepKeyMaxLength).IsUnicode(false);
        builder.Property(s => s.Statement).HasMaxLength(ConsentSignature.StatementMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.FormId);
        // Mỗi bước xác nhận chỉ một lần trên một phiếu, kể cả khi hai người bấm cùng lúc.
        builder.HasIndex(s => new { s.FormId, s.StepKey }).IsUnique().HasFilter("[StepKey] IS NOT NULL");
    }

    /// <summary>Ảnh chữ ký tay là dữ liệu cá nhân: lưu dạng bản mã (AES-256-GCM).</summary>
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedBytesConverter encrypted) =>
        modelBuilder.Entity<ConsentSignature>().Property(s => s.ImagePng).HasColumnName("ImagePngEncrypted").IsUnicode(false)
            .HasConversion((ValueConverter)encrypted)
            // Ảnh được ghi một lần, không sửa: so sánh theo nội dung để EF không coi mỗi lần nạp là thay đổi.
            .Metadata.SetValueComparer(new ValueComparer<byte[]?>(
                (a, b) => (a == null && b == null) || (a != null && b != null && a.SequenceEqual(b)),
                v => v == null ? 0 : v.Length,
                v => v == null ? null : v.ToArray()));
}
