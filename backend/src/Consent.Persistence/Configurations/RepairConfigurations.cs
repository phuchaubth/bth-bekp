using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT (quyết định 70, phần 70b). Khoa lưu theo lúc báo (không khóa ngoại tới danh mục khoa: phiếu cũ giữ
/// nguyên khi khoa đổi, ngừng sử dụng); rowversion để hai người, hoặc người và lần tự nghiệm thu, không ghi đè nhau.
/// </summary>
internal sealed class RepairTicketConfiguration : IEntityTypeConfiguration<RepairTicket>
{
    public void Configure(EntityTypeBuilder<RepairTicket> builder)
    {
        builder.ToTable("EquipmentRepairTickets");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Number).HasMaxLength(RepairTicket.NumberMaxLength).IsRequired();
        builder.HasIndex(t => t.Number).IsUnique();
        builder.Property(t => t.AssetCode).HasMaxLength(Asset.CodeMaxLength).IsRequired();
        builder.Property(t => t.AssetName).HasMaxLength(Asset.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(t => t.ReporterName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(t => t.ContactPhone).HasMaxLength(RepairTicket.PhoneMaxLength);
        builder.Property(t => t.Description).HasMaxLength(RepairTicket.DescriptionMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.PreviousAssetStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.TechnicianName).HasMaxLength(RepairTicket.NameMaxLength).UseCollation(Collations.AccentInsensitive);
        builder.Property(t => t.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.VendorTicketNumber).HasMaxLength(RepairTicket.VendorTicketMaxLength);
        builder.Property(t => t.Cause).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.CauseNote).HasMaxLength(RepairTicket.NoteMaxLength);
        builder.Property(t => t.Resolution).HasMaxLength(RepairTicket.ResolutionMaxLength);
        builder.Property(t => t.Action).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.LaborHours).HasPrecision(8, 2);
        builder.Property(t => t.ExternalCost).HasPrecision(18, 0);
        builder.Property(t => t.AcceptedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Property(t => t.Feedback).HasMaxLength(RepairTicket.NoteMaxLength);
        builder.Property(t => t.CancelReason).HasMaxLength(RepairTicket.NoteMaxLength);
        builder.Ignore(t => t.IsOpen);
        builder.Ignore(t => t.IsClosed);
        builder.Ignore(t => t.IsPaused);
        builder.Ignore(t => t.CompletedOnTime);
        builder.Ignore(t => t.ResolutionTime);
        builder.Ignore(t => t.AssetStatusAfterCompletion);

        // Phiếu đang mở của thiết bị, danh sách theo trạng thái và hạn, theo khoa, theo kỹ thuật viên, tự nghiệm thu.
        builder.HasIndex(t => new { t.AssetId, t.Status });
        builder.HasIndex(t => new { t.Status, t.DueAtUtc });
        builder.HasIndex(t => new { t.DepartmentId, t.ReportedAtUtc });
        builder.HasIndex(t => t.TechnicianUserId);
        builder.HasIndex(t => t.CompletedAtUtc);
        builder.HasOne<Asset>().WithMany().HasForeignKey(t => t.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Entries).WithOne().HasForeignKey(e => e.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Nhật ký của phiếu sửa chữa: chỉ thêm.</summary>
internal sealed class RepairTicketEntryConfiguration : IEntityTypeConfiguration<RepairTicketEntry>
{
    public void Configure(EntityTypeBuilder<RepairTicketEntry> builder)
    {
        builder.ToTable("EquipmentRepairEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Text).HasMaxLength(RepairTicketEntry.TextMaxLength).IsRequired();
        builder.Property(e => e.ActorName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.HasIndex(e => new { e.TicketId, e.AtUtc });
    }
}

/// <summary>Ngày nghỉ lễ của lịch tính hạn sửa chữa.</summary>
internal sealed class EquipmentHolidayConfiguration : IEntityTypeConfiguration<EquipmentHoliday>
{
    public void Configure(EntityTypeBuilder<EquipmentHoliday> builder)
    {
        builder.ToTable("EquipmentHolidays");
        builder.HasKey(h => h.Date);
        builder.Property(h => h.Name).HasMaxLength(EquipmentHoliday.NameMaxLength).IsRequired();
    }
}

/// <summary>Khoa trọng yếu: xóa khoa khỏi danh mục thì bỏ luôn dấu trọng yếu.</summary>
internal sealed class EquipmentCriticalDepartmentConfiguration : IEntityTypeConfiguration<EquipmentCriticalDepartment>
{
    public void Configure(EntityTypeBuilder<EquipmentCriticalDepartment> builder)
    {
        builder.ToTable("EquipmentCriticalDepartments");
        builder.HasKey(c => c.DepartmentId);
        builder.Property(c => c.DepartmentId).ValueGeneratedNever();
        builder.HasOne<Department>().WithMany().HasForeignKey(c => c.DepartmentId).OnDelete(DeleteBehavior.Cascade);
    }
}
