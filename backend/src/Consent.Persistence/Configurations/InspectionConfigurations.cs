using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Lịch kiểm định của thiết bị (quyết định 74): mỗi thiết bị một lịch cho mỗi loại.</summary>
internal sealed class InspectionScheduleConfiguration : IEntityTypeConfiguration<InspectionSchedule>
{
    public void Configure(EntityTypeBuilder<InspectionSchedule> builder)
    {
        builder.ToTable("EquipmentInspectionSchedules");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.Note).HasMaxLength(InspectionSchedule.NoteMaxLength);
        builder.Property(s => s.LastResult).HasConversion<string>().HasMaxLength(10);
        builder.Property(s => s.LastCertificateNumber).HasMaxLength(InspectionRecord.CertificateMaxLength);
        builder.HasIndex(s => new { s.AssetId, s.Kind }).IsUnique();

        // Danh sách nhắc: lịch đang theo dõi theo hạn.
        builder.HasIndex(s => new { s.IsActive, s.DueDate });
        builder.HasOne<Asset>().WithMany().HasForeignKey(s => s.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Các lần kiểm định: chỉ thêm; lịch có lần kiểm định thì không xóa được.</summary>
internal sealed class InspectionRecordConfiguration : IEntityTypeConfiguration<InspectionRecord>
{
    public void Configure(EntityTypeBuilder<InspectionRecord> builder)
    {
        builder.ToTable("EquipmentInspectionRecords");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.Result).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Organization).HasMaxLength(InspectionRecord.OrganizationMaxLength).IsRequired();
        builder.Property(r => r.CertificateNumber).HasMaxLength(InspectionRecord.CertificateMaxLength);
        builder.Property(r => r.Note).HasMaxLength(InspectionRecord.NoteMaxLength);
        builder.Property(r => r.RecordedByName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.HasIndex(r => new { r.AssetId, r.PerformedOn });
        builder.HasIndex(r => r.ScheduleId);
        builder.HasOne<InspectionSchedule>().WithMany().HasForeignKey(r => r.ScheduleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(r => r.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}
