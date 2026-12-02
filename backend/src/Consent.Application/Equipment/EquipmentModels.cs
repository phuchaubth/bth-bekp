using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Kho dữ liệu tài sản (quyết định 70): loại thiết bị, tài sản, dòng thời gian.</summary>
public interface IEquipmentRepository
{
    void Add(EquipmentType type);

    void Add(Asset asset);

    void Add(AssetEvent assetEvent);

    Task<IReadOnlyList<EquipmentType>> ListTypesAsync(CancellationToken cancellationToken);

    Task<EquipmentType?> GetTypeAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> TypeCodeExistsAsync(string code, Guid? excludeId, CancellationToken cancellationToken);

    /// <summary>Số tài sản (chưa thanh lý) của từng loại.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountAssetsByTypeAsync(CancellationToken cancellationToken);

    Task<Asset?> GetAssetAsync(Guid id, CancellationToken cancellationToken);

    Task<Asset?> FindAssetByCodeAsync(string code, CancellationToken cancellationToken);

    Task<bool> AssetCodeExistsAsync(string code, Guid? excludeId, CancellationToken cancellationToken);

    Task<PagedResult<Asset>> SearchAssetsAsync(AssetSearch search, CancellationToken cancellationToken);

    /// <summary>
    /// Tài sản theo điều kiện tìm (không chia trang, bỏ qua <see cref="AssetSearch.Page"/>), theo thứ tự mã, tối đa
    /// <paramref name="take"/> tài sản, chỉ đọc (xuất Excel, quyết định 72).
    /// </summary>
    Task<IReadOnlyList<Asset>> ListAssetsForExportAsync(AssetSearch search, int take, CancellationToken cancellationToken);

    /// <summary>Các mã trong <paramref name="codes"/> đã có trên phần mềm (nhập Excel).</summary>
    Task<IReadOnlyCollection<string>> FindExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    /// <summary>Tài sản có số serial trong <paramref name="serials"/> (so không phân biệt hoa thường): serial → mã tài sản (nhập Excel).</summary>
    Task<IReadOnlyDictionary<string, string>> FindCodesBySerialAsync(IReadOnlyCollection<string> serials, CancellationToken cancellationToken);

    /// <summary>Các tài sản theo mã (in tem nhiều tài sản một lần), chỉ đọc.</summary>
    Task<IReadOnlyList<Asset>> ListAssetsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Các tài sản theo mã để sửa (bàn giao điều chuyển, thanh lý): thay đổi được lưu khi ghi.</summary>
    Task<IReadOnlyList<Asset>> ListAssetsForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Sự kiện mới nhất trước của một tài sản.</summary>
    Task<IReadOnlyList<AssetEvent>> ListEventsAsync(Guid assetId, int take, CancellationToken cancellationToken);

    /// <summary>Tài sản đang sử dụng thuộc các loại (sinh phiếu bảo trì định kỳ), chỉ đọc.</summary>
    Task<IReadOnlyList<Asset>> ListInUseByTypesAsync(IReadOnlyCollection<Guid> typeIds, CancellationToken cancellationToken);

    /// <summary>
    /// Tài sản chưa thanh lý trong phạm vi kiểm kê, chỉ đọc: các khoa <paramref name="departmentIds"/> và kho thiết bị nếu
    /// <paramref name="includeWarehouse"/>; <paramref name="departmentIds"/> là <c>null</c> thì mọi khoa và kho.
    /// </summary>
    Task<IReadOnlyList<Asset>> ListForInventoryAsync(
        IReadOnlyCollection<Guid>? departmentIds, bool includeWarehouse, CancellationToken cancellationToken);
}

/// <summary>Số thứ tự của mã tài sản tự sinh, tăng dần, không trùng kể cả khi lập đồng thời.</summary>
public interface IAssetNumberGenerator
{
    Task<long> NextAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Điều kiện tìm tài sản; <paramref name="Scope"/> là các khoa được xem (<c>null</c> là mọi khoa và kho), <paramref name="Group"/>
/// là nhóm CNTT hoặc y tế của loại (<c>null</c> là cả hai, quyết định 74).
/// </summary>
public sealed record AssetSearch(
    string? Text,
    IReadOnlyCollection<Guid>? Scope,
    Guid? DepartmentId,
    bool WarehouseOnly,
    Guid? TypeId,
    AssetStatus? Status,
    int Page,
    int PageSize,
    EquipmentGroup? Group = null);

/// <summary>Loại thiết bị; <paramref name="InspectionKinds"/>: các lịch kiểm định, bảo hiểm cần theo dõi (quyết định 82).</summary>
public sealed record EquipmentTypeDto(
    Guid Id,
    string Code,
    string Name,
    EquipmentGroup Group,
    bool HasStorage,
    int LifespanYears,
    bool IsActive,
    int AssetCount,
    IReadOnlyList<InspectionKind> InspectionKinds);

/// <summary>
/// Thêm, sửa loại thiết bị; <paramref name="Group"/> trống: thêm mới là CNTT, sửa thì giữ nhóm cũ. <paramref name="InspectionKinds"/>
/// (quyết định 82): các lịch cần theo dõi; trống: thêm mới là không cần lịch nào, sửa thì giữ như cũ.
/// </summary>
public sealed record SaveEquipmentTypeRequest(
    string? Code,
    string? Name,
    bool? HasStorage,
    int? LifespanYears,
    bool? IsActive,
    EquipmentGroup? Group = null,
    IReadOnlyList<InspectionKind>? InspectionKinds = null);

public sealed record AssetConfigurationDto(
    string? Hostname,
    string? IpAddress,
    string? MacAddress,
    string? Cpu,
    string? Ram,
    string? Storage,
    string? OperatingSystem,
    string? License,
    string? Software,
    string? Detail = null);

/// <summary>Cấu hình máy; <paramref name="Detail"/> là chi tiết cấu hình nhiều dòng (quyết định 72).</summary>
public sealed record SaveAssetConfigurationRequest(
    string? Hostname,
    string? IpAddress,
    string? MacAddress,
    string? Cpu,
    string? Ram,
    string? Storage,
    string? OperatingSystem,
    string? License,
    string? Software,
    string? Detail = null);

/// <summary>Lập hoặc sửa hồ sơ tài sản. Mã để trống thì tự sinh theo mẫu (khi tham số cho phép); khi sửa, mã không đổi.</summary>
public sealed record SaveAssetRequest(
    string? Code,
    string? Name,
    Guid? TypeId,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    Guid? DepartmentId,
    string? Location,
    string? AssignedTo,
    AssetStatus? Status,
    DateOnly? PurchaseDate,
    DateOnly? InServiceDate,
    decimal? Cost,
    string? Supplier,
    DateOnly? WarrantyUntil,
    string? ContractNumber,
    string? Notes,
    SaveAssetConfigurationRequest? Configuration);

public sealed record AssetListItemDto(
    Guid Id,
    string Code,
    string Name,
    Guid TypeId,
    string TypeName,
    EquipmentGroup Group,
    string? Model,
    string? SerialNumber,
    Guid? DepartmentId,
    string? DepartmentName,
    string? Location,
    string? AssignedTo,
    AssetStatus Status,
    DateOnly? WarrantyUntil,
    bool WarrantyExpiringSoon,
    string? Hostname,
    string? IpAddress);

public sealed record AssetEventDto(
    Guid Id,
    AssetEventKind Kind,
    DateTimeOffset AtUtc,
    string Description,
    string ActorName,
    Guid? ReferenceId,
    string? ReferenceNumber);

public sealed record AssetDetailDto(
    Guid Id,
    string Code,
    string Name,
    Guid TypeId,
    string TypeName,
    EquipmentGroup Group,
    bool TypeHasStorage,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    Guid? DepartmentId,
    string? DepartmentName,
    string? Location,
    string? AssignedTo,
    AssetStatus Status,
    DateOnly? PurchaseDate,
    DateOnly? InServiceDate,
    decimal Cost,
    string? Supplier,
    DateOnly? WarrantyUntil,
    bool UnderWarranty,
    bool WarrantyExpiringSoon,
    int? AgeYears,
    int LifespanYears,
    string? ContractNumber,
    string? Notes,
    AssetConfigurationDto Configuration,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<AssetEventDto> Events,
    bool CanEdit,
    bool CanEditConfiguration);

/// <summary>Một tem QR: mã, tên, loại, khoa (in nhiều tem trên khổ A4).</summary>
public sealed record AssetLabelDto(Guid Id, string Code, string Name, string TypeName, string? DepartmentName, string? Location);

/// <summary>Tên tiếng Việt của trạng thái, loại sự kiện (dùng khi ghi lịch sử, xuất dữ liệu).</summary>
public static class EquipmentLabels
{
    public static string Status(AssetStatus status) => Asset.StatusLabel(status);

    public static string Event(AssetEventKind kind) => kind switch
    {
        AssetEventKind.Created => "Lập hồ sơ",
        AssetEventKind.Updated => "Sửa hồ sơ",
        AssetEventKind.ConfigurationChanged => "Đổi cấu hình",
        AssetEventKind.StatusChanged => "Đổi trạng thái",
        AssetEventKind.Repair => "Sửa chữa",
        AssetEventKind.Maintenance => "Bảo trì",
        AssetEventKind.Transfer => "Điều chuyển",
        AssetEventKind.Disposal => "Thanh lý",
        AssetEventKind.Inventory => "Kiểm kê",
        _ => kind.ToString(),
    };
}
