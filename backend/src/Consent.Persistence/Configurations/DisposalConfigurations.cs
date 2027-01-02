using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Hồ sơ thanh lý thiết bị CNTT (quyết định 70, phần 70d): lưu vĩnh viễn (BR-TL-03); rowversion để hai người không ghi đè nhau.</summary>
internal sealed class DisposalCaseConfiguration : IEntityTypeConfiguration<DisposalCase>
{
    public void Configure(EntityTypeBuilder<DisposalCase> builder)
    {
        builder.ToTable("EquipmentDisposals");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Number).HasMaxLength(DisposalCase.NumberMaxLength).IsRequired();
        builder.HasIndex(d => d.Number).IsUnique();
        builder.Property(d => d.Reason).HasMaxLength(DisposalCase.ReasonMaxLength).IsRequired();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.TotalCost).HasPrecision(18, 0);
        builder.Property(d => d.CreatedByName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.Property(d => d.DecisionNumber).HasMaxLength(DisposalCase.DecisionMaxLength);
        builder.Property(d => d.ApprovedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Property(d => d.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.Recipient).HasMaxLength(DisposalCase.RecipientMaxLength);
        builder.Property(d => d.Proceeds).HasPrecision(18, 0);
        builder.Property(d => d.CompletionNote).HasMaxLength(DisposalCase.NoteMaxLength);
        builder.Property(d => d.CompletedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Property(d => d.CloseReason).HasMaxLength(DisposalCase.NoteMaxLength);
        builder.Ignore(d => d.IsActive);
        builder.Ignore(d => d.MissingDiskRecords);
        builder.HasIndex(d => new { d.Status, d.CreatedAtUtc });
        builder.HasIndex(d => d.CreatedAtUtc);
        builder.HasMany(d => d.Items).WithOne().HasForeignKey(i => i.DisposalId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(d => d.Entries).WithOne().HasForeignKey(e => e.DisposalId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(d => d.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(d => d.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Tài sản trong hồ sơ thanh lý và ghi nhận tháo ổ lưu trữ (QĐ-03); khoa lưu theo lúc lập (không khóa ngoại tới danh mục khoa).</summary>
internal sealed class DisposalItemConfiguration : IEntityTypeConfiguration<DisposalItem>
{
    public void Configure(EntityTypeBuilder<DisposalItem> builder)
    {
        builder.ToTable("EquipmentDisposalItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.AssetCode).HasMaxLength(Asset.CodeMaxLength).IsRequired();
        builder.Property(i => i.AssetName).HasMaxLength(Asset.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(i => i.SerialNumber).HasMaxLength(Asset.SerialMaxLength);
        builder.Property(i => i.Cost).HasPrecision(18, 0);
        builder.Property(i => i.PreviousStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.DiskSerial).HasMaxLength(DisposalItem.SerialMaxLength);
        builder.Property(i => i.DiskRemovedBy).HasMaxLength(DisposalItem.PersonMaxLength);
        builder.Property(i => i.DiskStoragePlace).HasMaxLength(DisposalItem.PlaceMaxLength);
        builder.Property(i => i.DiskHandling).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.DestructionMinutes).HasMaxLength(DisposalItem.MinutesMaxLength);
        builder.Ignore(i => i.DiskRecorded);
        builder.HasIndex(i => new { i.DisposalId, i.AssetId }).IsUnique();
        builder.HasIndex(i => i.AssetId);
        builder.HasIndex(i => i.AssetCode);
        builder.HasIndex(i => i.DiskHandling);
        builder.HasOne<Asset>().WithMany().HasForeignKey(i => i.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Nhật ký của hồ sơ thanh lý: chỉ thêm.</summary>
internal sealed class DisposalEntryConfiguration : IEntityTypeConfiguration<DisposalEntry>
{
    public void Configure(EntityTypeBuilder<DisposalEntry> builder)
    {
        builder.ToTable("EquipmentDisposalEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Text).HasMaxLength(DisposalEntry.TextMaxLength).IsRequired();
        builder.Property(e => e.ActorName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.HasIndex(e => new { e.DisposalId, e.AtUtc });
    }
}
