using Consent.Domain.ConsentForms;
using Consent.Domain.Departments;
using Consent.Domain.Exports;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Consent.Persistence.Configurations;

/// <summary>
/// Phiếu sàng lọc và nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137), bác sĩ (quyết định 165). Câu trả lời, thông tin người bệnh đóng băng và
/// ảnh chữ ký lưu dạng bản mã. Mỗi lượt tiếp nhận của một người bệnh tối đa một phiếu mỗi loại, điều dưỡng hoặc bác sĩ (chỉ mục duy nhất).
/// </summary>
internal sealed class OutpatientAssessmentConfiguration : IEntityTypeConfiguration<OutpatientAssessment>
{
    public void Configure(EntityTypeBuilder<OutpatientAssessment> builder)
    {
        builder.ToTable("OutpatientAssessments");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Number).HasMaxLength(OutpatientAssessment.NumberMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(a => a.Number).IsUnique();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.EncounterNo).HasMaxLength(ConsentEncounter.NumberMaxLength);
        builder.Property(a => a.EncounterPlace).HasMaxLength(ConsentEncounter.TextMaxLength);
        builder.Property(a => a.EncounterReceivedBy).HasMaxLength(ConsentEncounter.TextMaxLength);
        builder.Property(a => a.NoEncounterReason).HasMaxLength(OutpatientAssessment.ReasonMaxLength);
        builder.Property(a => a.LateReason).HasMaxLength(OutpatientAssessment.ReasonMaxLength);
        builder.Property(a => a.CreatedByName).HasMaxLength(OutpatientAssessment.ActorNameMaxLength).IsRequired();
        builder.Property(a => a.CompletedByName).HasMaxLength(OutpatientAssessment.ActorNameMaxLength);
        builder.Property(a => a.CompletedByTitle).HasMaxLength(User.TitleMaxLength);
        builder.Property(a => a.ReopenedByName).HasMaxLength(OutpatientAssessment.ActorNameMaxLength);
        builder.Property(a => a.ReopenReason).HasMaxLength(OutpatientAssessment.ReasonMaxLength);
        builder.Property(a => a.LastExportedPath).HasMaxLength(ConsentFormPdfExport.PathMaxLength);
        builder.Ignore(a => a.IsCompleted);
        builder.Ignore(a => a.EarliestSigningAtUtc);
        builder.Ignore(a => a.Encounter);

        // Mỗi lượt tiếp nhận một phiếu mỗi loại; phiếu lần trước của người bệnh (kế thừa); danh sách theo khoa, mới lập trước.
        builder.HasIndex(a => new { a.PatientId, a.EncounterNo, a.Kind }).IsUnique().HasFilter("[EncounterNo] IS NOT NULL");
        builder.HasIndex(a => new { a.PatientId, a.Status, a.CompletedAtUtc });
        builder.HasIndex(a => new { a.DepartmentId, a.CreatedAtUtc });
        builder.HasIndex(a => a.CreatedAtUtc);
        // Quyết định 206: tìm phiếu tới lượt tự gửi lên HIS (mỗi phút), đếm đối chiếu; phiếu mở lại thì bản đã lên HIS phải gỡ.
        builder.HasIndex(a => a.CompletedAtUtc).HasFilter("[CompletedAtUtc] IS NOT NULL")
            .IncludeProperties(a => new { a.Status, a.Kind, a.DepartmentId, a.PatientId, a.EncounterNo, a.CompletedByUserId });
        builder.HasIndex(a => a.ReopenedAtUtc).HasFilter("[ReopenedAtUtc] IS NOT NULL")
            .IncludeProperties(a => new { a.Status, a.CompletedAtUtc, a.DepartmentId });
        builder.HasOne<Patient>().WithMany().HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(a => a.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }

    /// <summary>Câu trả lời và thông tin người bệnh của phiếu: mã hóa như dữ liệu phiếu đồng thuận.</summary>
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedStringConverter encrypted) =>
        modelBuilder.Entity<OutpatientAssessment>(builder =>
        {
            builder.Property(a => a.DataJson).HasColumnName("DataEncrypted").IsUnicode(false).IsRequired()
                .HasConversion((ValueConverter)encrypted);
            builder.Property(a => a.PatientSnapshotJson).HasColumnName("PatientSnapshotEncrypted").IsUnicode(false)
                .HasConversion((ValueConverter)encrypted);
        });

    /// <summary>Ảnh chữ ký của điều dưỡng: mã hóa như ảnh chữ ký trên phiếu đồng thuận.</summary>
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedBytesConverter encrypted) =>
        modelBuilder.Entity<OutpatientAssessment>().Property(a => a.SignaturePng).HasColumnName("SignaturePngEncrypted").IsUnicode(false)
            .HasConversion((ValueConverter)encrypted)
            // So sánh theo nội dung để EF không coi mỗi lần nạp là thay đổi (ảnh chỉ đổi khi ký hoặc mở lại).
            .Metadata.SetValueComparer(new ValueComparer<byte[]?>(
                (a, b) => (a == null && b == null) || (a != null && b != null && a.SequenceEqual(b)),
                v => v == null ? 0 : v.Length,
                v => v == null ? null : v.ToArray()));
}
