using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>
/// Phiếu điều chuyển thiết bị CNTT (quyết định 70, phần 70d). Khoa đi, khoa đến lưu theo lúc lập (không khóa ngoại tới danh mục khoa,
/// như phiếu sửa chữa); rowversion để hai người duyệt cùng lúc không ghi đè nhau.
/// </summary>
internal sealed class TransferTicketConfiguration : IEntityTypeConfiguration<TransferTicket>
{
    public void Configure(EntityTypeBuilder<TransferTicket> builder)
    {
        builder.ToTable("EquipmentTransfers");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Number).HasMaxLength(TransferTicket.NumberMaxLength).IsRequired();
        builder.HasIndex(t => t.Number).IsUnique();
        builder.Property(t => t.ToLocation).HasMaxLength(Asset.LocationMaxLength);
        builder.Property(t => t.ReceiverName).HasMaxLength(Asset.AssignedToMaxLength);
        builder.Property(t => t.Reason).HasMaxLength(TransferTicket.ReasonMaxLength).IsRequired();
        builder.Property(t => t.TotalCost).HasPrecision(18, 0);
        builder.Property(t => t.DirectorThreshold).HasPrecision(18, 0);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.CreatedByName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.Property(t => t.CompletedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Property(t => t.HandoverNote).HasMaxLength(TransferTicket.NoteMaxLength);
        builder.Property(t => t.CloseReason).HasMaxLength(TransferTicket.NoteMaxLength);
        builder.Ignore(t => t.IsActive);
        builder.Ignore(t => t.CurrentStep);
        builder.Ignore(t => t.Steps);

        // Danh sách theo trạng thái và ngày lập, theo khoa đi, khoa đến.
        builder.HasIndex(t => new { t.Status, t.CreatedAtUtc });
        builder.HasIndex(t => t.FromDepartmentId);
        builder.HasIndex(t => t.ToDepartmentId);
        builder.HasIndex(t => t.CreatedAtUtc);
        builder.HasMany(t => t.Items).WithOne().HasForeignKey(i => i.TransferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(t => t.Entries).WithOne().HasForeignKey(e => e.TransferId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Tài sản trong phiếu điều chuyển: chỉ mục duy nhất có lọc trên tài sản của phiếu còn hiệu lực chặn một tài sản nằm trong hai phiếu
/// cùng lúc kể cả khi lập đồng thời (BR-DC-01).
/// </summary>
internal sealed class TransferItemConfiguration : IEntityTypeConfiguration<TransferItem>
{
    public void Configure(EntityTypeBuilder<TransferItem> builder)
    {
        builder.ToTable("EquipmentTransferItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.AssetCode).HasMaxLength(Asset.CodeMaxLength).IsRequired();
        builder.Property(i => i.AssetName).HasMaxLength(Asset.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(i => i.SerialNumber).HasMaxLength(Asset.SerialMaxLength);
        builder.Property(i => i.Cost).HasPrecision(18, 0);
        builder.Property(i => i.FromLocation).HasMaxLength(Asset.LocationMaxLength);
        builder.Property(i => i.Condition).HasMaxLength(TransferItem.ConditionMaxLength);
        builder.HasIndex(i => new { i.TransferId, i.AssetId }).IsUnique();
        builder.HasIndex(i => i.AssetId).IsUnique().HasFilter("[Active] = 1").HasDatabaseName("IX_EquipmentTransferItems_AssetId_Active");
        builder.HasIndex(i => i.AssetCode);
        builder.HasOne<Asset>().WithMany().HasForeignKey(i => i.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Nhật ký của phiếu điều chuyển: chỉ thêm.</summary>
internal sealed class TransferEntryConfiguration : IEntityTypeConfiguration<TransferEntry>
{
    public void Configure(EntityTypeBuilder<TransferEntry> builder)
    {
        builder.ToTable("EquipmentTransferEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Step).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Text).HasMaxLength(TransferEntry.TextMaxLength).IsRequired();
        builder.Property(e => e.ActorName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.HasIndex(e => new { e.TransferId, e.AtUtc });
    }
}
