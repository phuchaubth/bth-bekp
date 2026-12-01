using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Kế hoạch bảo trì định kỳ (quyết định 70, phần 70c): các mục kiểm tra lưu một cột, mỗi mục một dòng.</summary>
internal sealed class MaintenancePlanConfiguration : IEntityTypeConfiguration<MaintenancePlan>
{
    public void Configure(EntityTypeBuilder<MaintenancePlan> builder)
    {
        builder.ToTable("EquipmentMaintenancePlans");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(MaintenancePlan.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(p => p.Checklist)
            .HasMaxLength((MaintenancePlan.ItemMaxLength + 1) * MaintenancePlan.MaxItems)
            .IsRequired();
        builder.Ignore(p => p.Items);
        builder.HasOne<EquipmentType>().WithMany().HasForeignKey(p => p.TypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(p => p.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Phiếu bảo trì định kỳ. Mỗi kế hoạch và thiết bị chỉ một phiếu chưa làm, mỗi kỳ (hạn) chỉ một phiếu: hai người mở danh sách cùng
/// lúc không sinh trùng phiếu. Khoa lưu theo lúc sinh phiếu (không khóa ngoại tới danh mục khoa, như phiếu sửa chữa).
/// </summary>
internal sealed class MaintenanceOrderConfiguration : IEntityTypeConfiguration<MaintenanceOrder>
{
    public void Configure(EntityTypeBuilder<MaintenanceOrder> builder)
    {
        builder.ToTable("EquipmentMaintenanceOrders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Number).HasMaxLength(MaintenanceOrder.NumberMaxLength).IsRequired();
        builder.HasIndex(o => o.Number).IsUnique();
        builder.Property(o => o.PlanName).HasMaxLength(MaintenancePlan.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(o => o.AssetCode).HasMaxLength(Asset.CodeMaxLength).IsRequired();
        builder.Property(o => o.AssetName).HasMaxLength(Asset.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Note).HasMaxLength(MaintenanceOrder.NoteMaxLength);
        builder.Property(o => o.LaborHours).HasPrecision(8, 2);
        builder.Property(o => o.SkipReason).HasMaxLength(MaintenanceOrder.NoteMaxLength);
        builder.Property(o => o.ClosedByName).HasMaxLength(RepairTicket.NameMaxLength).UseCollation(Collations.AccentInsensitive);
        builder.Property(o => o.RepairTicketNumber).HasMaxLength(RepairTicket.NumberMaxLength);
        builder.Ignore(o => o.DoneOnTime);
        builder.Ignore(o => o.FailedCount);

        builder.HasIndex(o => new { o.PlanId, o.AssetId, o.DueDate }).IsUnique();
        builder.HasIndex(o => new { o.PlanId, o.AssetId })
            .IsUnique()
            .HasFilter("[Status] = 'Open'")
            .HasDatabaseName("IX_EquipmentMaintenanceOrders_PlanId_AssetId_Open");
        builder.HasIndex(o => new { o.Status, o.DueDate });
        builder.HasIndex(o => new { o.AssetId, o.DueDate });
        builder.HasIndex(o => new { o.DepartmentId, o.DueDate });
        builder.HasIndex(o => o.ClosedOn);
        builder.HasOne<MaintenancePlan>().WithMany().HasForeignKey(o => o.PlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(o => o.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Mục kiểm tra của phiếu bảo trì.</summary>
internal sealed class MaintenanceOrderItemConfiguration : IEntityTypeConfiguration<MaintenanceOrderItem>
{
    public void Configure(EntityTypeBuilder<MaintenanceOrderItem> builder)
    {
        builder.ToTable("EquipmentMaintenanceOrderItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Text).HasMaxLength(MaintenancePlan.ItemMaxLength).IsRequired();
        builder.Property(i => i.Result).HasConversion<string>().HasMaxLength(10);
        builder.Property(i => i.Note).HasMaxLength(MaintenanceOrder.ItemNoteMaxLength);
        builder.HasIndex(i => new { i.OrderId, i.Position }).IsUnique();
    }
}
