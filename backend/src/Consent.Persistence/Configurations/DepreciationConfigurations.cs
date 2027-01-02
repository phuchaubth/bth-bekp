using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Bộ quy định hao mòn tài sản cố định (quyết định 91): mỗi năm bắt đầu áp dụng một bộ.</summary>
internal sealed class DepreciationRegulationConfiguration : IEntityTypeConfiguration<DepreciationRegulation>
{
    public void Configure(EntityTypeBuilder<DepreciationRegulation> builder)
    {
        builder.ToTable("EquipmentDepreciationRegulations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(DepreciationRegulation.NameMaxLength).IsRequired();
        builder.Property(r => r.DocumentNumber).HasMaxLength(DepreciationRegulation.DocumentMaxLength);
        builder.Property(r => r.MinCost).HasPrecision(18, 0);
        builder.Property(r => r.TransitionMethod).HasConversion<string>().HasMaxLength(40);
        builder.Property(r => r.Note).HasMaxLength(DepreciationRegulation.NoteMaxLength);
        builder.HasIndex(r => r.AppliesFromYear).IsUnique();
        builder.HasRowVersion();
    }
}

/// <summary>Danh mục loại tài sản của một bộ quy định: mã không trùng trong bộ.</summary>
internal sealed class DepreciationCategoryConfiguration : IEntityTypeConfiguration<DepreciationCategory>
{
    public void Configure(EntityTypeBuilder<DepreciationCategory> builder)
    {
        builder.ToTable("EquipmentDepreciationCategories");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Code).HasMaxLength(DepreciationCategory.CodeMaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(DepreciationCategory.NameMaxLength).IsRequired();
        builder.Property(c => c.GroupName).HasMaxLength(DepreciationCategory.GroupMaxLength).IsRequired();
        builder.Property(c => c.RatePercent).HasPrecision(5, 2);
        builder.HasIndex(c => new { c.RegulationId, c.Code }).IsUnique();
        builder.HasOne<DepreciationRegulation>().WithMany().HasForeignKey(c => c.RegulationId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Loại thiết bị thuộc loại tài sản nào trong một bộ quy định.</summary>
internal sealed class DepreciationTypeMappingConfiguration : IEntityTypeConfiguration<DepreciationTypeMapping>
{
    public void Configure(EntityTypeBuilder<DepreciationTypeMapping> builder)
    {
        builder.ToTable("EquipmentDepreciationTypeMappings");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => new { m.RegulationId, m.EquipmentTypeId }).IsUnique();
        builder.HasOne<DepreciationRegulation>().WithMany().HasForeignKey(m => m.RegulationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DepreciationCategory>().WithMany().HasForeignKey(m => m.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EquipmentType>().WithMany().HasForeignKey(m => m.EquipmentTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Thông tin ghi sổ của một tài sản: mỗi tài sản một dòng.</summary>
internal sealed class AssetFinanceConfiguration : IEntityTypeConfiguration<AssetFinance>
{
    public void Configure(EntityTypeBuilder<AssetFinance> builder)
    {
        builder.ToTable("EquipmentAssetFinances");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.CategoryCode).HasMaxLength(DepreciationCategory.CodeMaxLength);
        builder.Property(f => f.OpeningAccumulated).HasPrecision(18, 0);
        builder.Property(f => f.Note).HasMaxLength(AssetFinance.NoteMaxLength);
        builder.HasIndex(f => f.AssetId).IsUnique();
        builder.HasOne<Asset>().WithMany().HasForeignKey(f => f.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Các lần thay đổi nguyên giá của tài sản.</summary>
internal sealed class AssetCostChangeConfiguration : IEntityTypeConfiguration<AssetCostChange>
{
    public void Configure(EntityTypeBuilder<AssetCostChange> builder)
    {
        builder.ToTable("EquipmentAssetCostChanges");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Reason).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Amount).HasPrecision(18, 0);
        builder.Property(c => c.CostBefore).HasPrecision(18, 0);
        builder.Property(c => c.CostAfter).HasPrecision(18, 0);
        builder.Property(c => c.DocumentNumber).HasMaxLength(AssetCostChange.DocumentMaxLength);
        builder.Property(c => c.Note).HasMaxLength(AssetCostChange.NoteMaxLength);
        builder.Property(c => c.RecordedByName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.HasIndex(c => new { c.AssetId, c.ChangedOn });
        builder.HasOne<Asset>().WithMany().HasForeignKey(c => c.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Kỳ hao mòn năm: mỗi năm một kỳ.</summary>
internal sealed class DepreciationPeriodConfiguration : IEntityTypeConfiguration<DepreciationPeriod>
{
    public void Configure(EntityTypeBuilder<DepreciationPeriod> builder)
    {
        builder.ToTable("EquipmentDepreciationPeriods");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.RegulationName).HasMaxLength(DepreciationRegulation.NameMaxLength + DepreciationRegulation.DocumentMaxLength + 3).IsRequired();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(10);
        builder.Property(p => p.ComputedByName).HasMaxLength(RepairTicket.NameMaxLength).IsRequired();
        builder.Property(p => p.ClosedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Property(p => p.ReopenedByName).HasMaxLength(RepairTicket.NameMaxLength);
        builder.Property(p => p.ReopenReason).HasMaxLength(DepreciationPeriod.ReasonMaxLength);
        builder.Ignore(p => p.IsClosed);
        builder.HasIndex(p => p.Year).IsUnique();
        builder.HasOne<DepreciationRegulation>().WithMany().HasForeignKey(p => p.RegulationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Dòng của bảng tính hao mòn năm: mỗi tài sản một dòng trong một kỳ.</summary>
internal sealed class DepreciationLineConfiguration : IEntityTypeConfiguration<DepreciationLine>
{
    public void Configure(EntityTypeBuilder<DepreciationLine> builder)
    {
        builder.ToTable("EquipmentDepreciationLines");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.AssetCode).HasMaxLength(Asset.CodeMaxLength).IsRequired();
        builder.Property(l => l.AssetName).HasMaxLength(Asset.NameMaxLength).IsRequired();
        builder.Property(l => l.DepartmentName).HasMaxLength(250).IsRequired();
        builder.Property(l => l.TypeName).HasMaxLength(250).IsRequired();
        builder.Property(l => l.Group).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Classification).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.CategoryCode).HasMaxLength(DepreciationCategory.CodeMaxLength);
        builder.Property(l => l.CategoryName).HasMaxLength(DepreciationCategory.NameMaxLength);
        builder.Property(l => l.CategoryGroup).HasMaxLength(DepreciationCategory.GroupMaxLength);
        builder.Property(l => l.RatePercent).HasPrecision(5, 2);
        builder.Property(l => l.Cost).HasPrecision(18, 0);
        builder.Property(l => l.CostIncrease).HasPrecision(18, 0);
        builder.Property(l => l.CostDecrease).HasPrecision(18, 0);
        builder.Property(l => l.OpeningAccumulated).HasPrecision(18, 0);
        builder.Property(l => l.AnnualAmount).HasPrecision(18, 0);
        builder.Property(l => l.Amount).HasPrecision(18, 0);
        builder.Property(l => l.ClosingAccumulated).HasPrecision(18, 0);
        builder.Property(l => l.RemainingValue).HasPrecision(18, 0);
        builder.Property(l => l.Basis).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Issue).HasMaxLength(DepreciationLine.IssueMaxLength);
        builder.HasIndex(l => new { l.PeriodId, l.AssetId }).IsUnique();
        builder.HasIndex(l => new { l.AssetId, l.Year });
        builder.HasOne<DepreciationPeriod>().WithMany().HasForeignKey(l => l.PeriodId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Asset>().WithMany().HasForeignKey(l => l.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}
