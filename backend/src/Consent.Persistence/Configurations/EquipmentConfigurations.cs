using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Consent.Persistence.Configurations;

/// <summary>Loại thiết bị (quyết định 70), thuộc nhóm CNTT hoặc y tế (quyết định 74).</summary>
internal sealed class EquipmentTypeConfiguration : IEntityTypeConfiguration<EquipmentType>
{
    public void Configure(EntityTypeBuilder<EquipmentType> builder)
    {
        builder.ToTable("EquipmentTypes");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Code).HasMaxLength(EquipmentType.CodeMaxLength).IsRequired();
        builder.HasIndex(t => t.Code).IsUnique();
        builder.Property(t => t.Name).HasMaxLength(EquipmentType.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);

        // Loại có từ trước quyết định 74 là CNTT (giá trị mặc định đặt trong migration, không đặt ở mô hình để EF luôn ghi giá trị).
        builder.Property(t => t.Group).HasConversion<string>().HasMaxLength(20);

        // Lịch cần theo dõi (quyết định 82): tên các loại lịch cách nhau dấu phẩy, ví dụ "Verification,RadiationSafety"; rỗng là không
        // cần lịch nào. Nghiệp vụ đọc cả danh mục loại (ít dòng) rồi lọc trong bộ nhớ, không truy vấn theo cột này.
        builder.Property(t => t.InspectionKinds)
            .HasConversion(InspectionKindList.Converter, InspectionKindList.Comparer)
            .HasMaxLength(InspectionKindList.MaxLength)
            .IsUnicode(false)
            .IsRequired();
        builder.HasRowVersion();
    }
}

/// <summary>Chuyển danh sách loại lịch kiểm định thành chuỗi tên cách nhau dấu phẩy và ngược lại (bỏ tên không còn trong mã).</summary>
internal static class InspectionKindList
{
    public const int MaxLength = 200;

    public static ValueConverter<IReadOnlyList<InspectionKind>, string> Converter { get; } = new(
        kinds => string.Join(",", kinds),
        text => Parse(text));

    public static ValueComparer<IReadOnlyList<InspectionKind>> Comparer { get; } = new(
        (left, right) => (left == null && right == null) || (left != null && right != null && left.SequenceEqual(right)),
        kinds => kinds.Aggregate(0, (hash, kind) => HashCode.Combine(hash, kind)),
        kinds => kinds.ToArray());

    private static InspectionKind[] Parse(string text) =>
        [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => Enum.TryParse<InspectionKind>(name, ignoreCase: false, out var kind) && Enum.IsDefined(kind) ? kind : (InspectionKind?)null)
            .OfType<InspectionKind>()
            .Distinct()
            .Order()];
}

/// <summary>Tài sản CNTT (quyết định 70): cấu hình máy nằm cùng bảng (kiểu phức hợp, không có bảng riêng).</summary>
internal sealed class AssetConfigurationMapping : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("EquipmentAssets");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Code).HasMaxLength(Asset.CodeMaxLength).IsRequired();
        builder.HasIndex(a => a.Code).IsUnique();
        builder.Property(a => a.Name).HasMaxLength(Asset.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(a => a.Manufacturer).HasMaxLength(Asset.ManufacturerMaxLength);
        builder.Property(a => a.Model).HasMaxLength(Asset.ModelMaxLength);
        builder.Property(a => a.SerialNumber).HasMaxLength(Asset.SerialMaxLength);
        builder.Property(a => a.Location).HasMaxLength(Asset.LocationMaxLength).UseCollation(Collations.AccentInsensitive);
        builder.Property(a => a.AssignedTo).HasMaxLength(Asset.AssignedToMaxLength).UseCollation(Collations.AccentInsensitive);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Cost).HasPrecision(18, 0);
        builder.Property(a => a.Supplier).HasMaxLength(Asset.SupplierMaxLength);
        builder.Property(a => a.ContractNumber).HasMaxLength(Asset.ContractMaxLength);
        builder.Property(a => a.Notes).HasMaxLength(Asset.NotesMaxLength);
        builder.ComplexProperty(a => a.Configuration, c =>
        {
            c.Property(x => x.Hostname).HasColumnName("Hostname").HasMaxLength(AssetConfiguration.HostnameMaxLength);
            c.Property(x => x.IpAddress).HasColumnName("IpAddress").HasMaxLength(AssetConfiguration.IpAddressMaxLength);
            c.Property(x => x.MacAddress).HasColumnName("MacAddress").HasMaxLength(AssetConfiguration.MacAddressMaxLength);
            c.Property(x => x.Cpu).HasColumnName("Cpu").HasMaxLength(AssetConfiguration.CpuMaxLength);
            c.Property(x => x.Ram).HasColumnName("Ram").HasMaxLength(AssetConfiguration.RamMaxLength);
            c.Property(x => x.Storage).HasColumnName("Storage").HasMaxLength(AssetConfiguration.StorageMaxLength);
            c.Property(x => x.OperatingSystem).HasColumnName("OperatingSystem").HasMaxLength(AssetConfiguration.OperatingSystemMaxLength);
            c.Property(x => x.License).HasColumnName("License").HasMaxLength(AssetConfiguration.LicenseMaxLength);
            c.Property(x => x.Software).HasColumnName("Software").HasMaxLength(AssetConfiguration.SoftwareMaxLength);
            c.Property(x => x.Detail).HasColumnName("ConfigurationDetail").HasMaxLength(AssetConfiguration.DetailMaxLength);
        });
        builder.Ignore(a => a.IsDisposed);

        // Danh sách theo khoa, trạng thái; tìm theo số serial.
        builder.HasIndex(a => new { a.DepartmentId, a.Status });
        builder.HasIndex(a => a.TypeId);
        builder.HasIndex(a => a.SerialNumber);
        builder.HasOne<EquipmentType>().WithMany().HasForeignKey(a => a.TypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(a => a.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Dòng thời gian của tài sản: chỉ thêm.</summary>
internal sealed class AssetEventConfiguration : IEntityTypeConfiguration<AssetEvent>
{
    public void Configure(EntityTypeBuilder<AssetEvent> builder)
    {
        builder.ToTable("EquipmentAssetEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Description).HasMaxLength(AssetEvent.DescriptionMaxLength).IsRequired();
        builder.Property(e => e.ActorName).HasMaxLength(AssetEvent.ActorMaxLength).IsRequired();
        builder.Property(e => e.ReferenceNumber).HasMaxLength(AssetEvent.ReferenceMaxLength);
        builder.HasIndex(e => new { e.AssetId, e.AtUtc });
        builder.HasOne<Asset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}
