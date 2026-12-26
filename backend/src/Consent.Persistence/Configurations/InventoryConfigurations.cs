using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Đợt kiểm kê thiết bị CNTT (quyết định 70, phần 70c): phạm vi lưu dạng chữ lúc lập đợt; rowversion khi khóa sổ.</summary>
internal sealed class InventoryAuditConfiguration : IEntityTypeConfiguration<InventoryAudit>
{
    public void Configure(EntityTypeBuilder<InventoryAudit> builder)
    {
        builder.ToTable("EquipmentInventories");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(InventoryAudit.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(a => a.ScopeLabel).HasMaxLength(InventoryAudit.ScopeMaxLength).IsRequired();
        builder.Property(a => a.Note).HasMaxLength(InventoryAudit.NoteMaxLength);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.CreatedByName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.Property(a => a.ClosedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.HasIndex(a => a.CreatedAtUtc);
        builder.HasMany(a => a.Lines).WithOne().HasForeignKey(l => l.AuditId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Dòng kiểm kê: chép mã, tên, khoa, vị trí, trạng thái trên sổ lúc lập đợt (không khóa ngoại tới khoa, như phiếu sửa chữa); mỗi tài
/// sản có hồ sơ một dòng trong đợt (quét lại thì cập nhật dòng đó).
/// </summary>
internal sealed class InventoryLineConfiguration : IEntityTypeConfiguration<InventoryLine>
{
    public void Configure(EntityTypeBuilder<InventoryLine> builder)
    {
        builder.ToTable("EquipmentInventoryLines");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Code).HasMaxLength(Asset.CodeMaxLength);
        builder.Property(l => l.Name).HasMaxLength(Asset.NameMaxLength + InventoryLine.DescriptionMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(l => l.BookLocation).HasMaxLength(Asset.LocationMaxLength);
        builder.Property(l => l.BookStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Condition).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Note).HasMaxLength(InventoryLine.NoteMaxLength);
        builder.Property(l => l.FoundByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Ignore(l => l.WrongLocation);
        builder.Ignore(l => l.WrongCondition);
        builder.HasIndex(l => new { l.AuditId, l.AssetId }).IsUnique().HasFilter("[AssetId] IS NOT NULL");
        builder.HasIndex(l => new { l.AuditId, l.Code });
        builder.HasOne<Asset>().WithMany().HasForeignKey(l => l.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}
