using Consent.Domain.Equipment;

namespace Consent.Application.Equipment;

/// <summary>Kho đợt kiểm kê thiết bị CNTT (quyết định 70, phần 70c).</summary>
public interface IInventoryRepository
{
    void Add(InventoryAudit audit);

    /// <summary>Các đợt (không kèm dòng), mới nhất trước.</summary>
    Task<IReadOnlyList<InventoryAudit>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Số dòng của từng đợt: trong danh sách, đã thấy, thừa.</summary>
    Task<IReadOnlyDictionary<Guid, InventoryCounts>> CountLinesAsync(CancellationToken cancellationToken);

    /// <summary>Đợt kèm mọi dòng.</summary>
    Task<InventoryAudit?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Tài sản nằm trong danh sách của đợt kiểm kê đang mở (BR-KK-02: khóa điều chuyển, thanh lý trong lúc kiểm kê): mã tài sản → tên
    /// đợt.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> FindOpenAuditsAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);
}

public sealed record InventoryCounts(int Listed, int Found, int Extra);

/// <summary>
/// Lập đợt kiểm kê: <paramref name="DepartmentIds"/> các khoa, <paramref name="IncludeWarehouse"/> gồm kho Phòng CNTT; không chọn
/// khoa nào và không chọn kho là toàn viện.
/// </summary>
public sealed record OpenInventoryRequest(string? Name, IReadOnlyList<Guid>? DepartmentIds, bool? IncludeWarehouse, string? Note);

/// <summary>
/// Ghi nhận khi quét tem hoặc gõ mã. Nơi thấy: <paramref name="FoundInWarehouse"/> là kho Phòng CNTT, <paramref name="FoundDepartmentId"/>
/// là khoa; không ghi thì coi như thấy đúng nơi trên sổ.
/// </summary>
public sealed record ScanInventoryRequest(
    string? Code, Guid? FoundDepartmentId, bool? FoundInWarehouse, InventoryCondition? Condition, bool? NeedsRelabel, string? Note);

/// <summary>Ghi tài sản thừa chưa có hồ sơ (mã trên tem nếu còn đọc được, mô tả bắt buộc).</summary>
public sealed record UnknownInventoryRequest(
    string? Code, string? Description, Guid? FoundDepartmentId, bool? FoundInWarehouse, InventoryCondition? Condition, string? Note);

public sealed record InventoryAuditListItemDto(
    Guid Id,
    string Name,
    string ScopeLabel,
    InventoryStatus Status,
    DateTimeOffset CreatedAtUtc,
    string CreatedByName,
    DateTimeOffset? ClosedAtUtc,
    int Listed,
    int Found,
    int Extra);

public sealed record InventoryLineDto(
    Guid Id,
    Guid? AssetId,
    string? Code,
    string Name,
    bool Listed,
    Guid? BookDepartmentId,
    string? BookDepartmentName,
    string? BookLocation,
    AssetStatus? BookStatus,
    bool Found,
    Guid? FoundDepartmentId,
    string? FoundDepartmentName,
    InventoryCondition? Condition,
    bool NeedsRelabel,
    string? Note,
    DateTimeOffset? FoundAtUtc,
    string? FoundByName,
    InventoryResult Result,
    bool WrongLocation,
    bool WrongCondition);

/// <summary>Tiến độ của một khoa (theo khoa trên sổ): số tài sản trong danh sách, số đã thấy.</summary>
public sealed record InventoryProgressDto(string Key, string Label, int Listed, int Found);

/// <summary>Thao tác người xem làm được: quét, ghi nhận; khóa sổ.</summary>
public sealed record InventoryActionsDto(bool Scan, bool Close);

public sealed record InventoryAuditDto(
    Guid Id,
    string Name,
    string ScopeLabel,
    string? Note,
    InventoryStatus Status,
    DateTimeOffset CreatedAtUtc,
    string CreatedByName,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedByName,
    IReadOnlyDictionary<InventoryResult, int> Results,
    int NeedsRelabel,
    IReadOnlyList<InventoryProgressDto> Progress,
    IReadOnlyList<InventoryLineDto> Lines,
    InventoryActionsDto Actions);

/// <summary>Kết quả một lần quét: dòng vừa ghi; <paramref name="Again"/> là đã ghi trước đó (quét lại thì cập nhật kết quả mới nhất).</summary>
public sealed record InventoryScanDto(InventoryLineDto Line, bool Again);
