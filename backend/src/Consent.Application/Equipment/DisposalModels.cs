using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Kho hồ sơ thanh lý thiết bị CNTT (quyết định 70, phần 70d).</summary>
public interface IDisposalRepository
{
    void Add(DisposalCase disposal);

    /// <summary>Hồ sơ kèm tài sản và nhật ký.</summary>
    Task<DisposalCase?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Hồ sơ kèm tài sản (không kèm nhật ký), mới nhất trước.</summary>
    Task<PagedResult<DisposalCase>> SearchAsync(DisposalSearch search, CancellationToken cancellationToken);

    /// <summary>Các ổ lưu trữ đã tháo (QĐ-03), mới nhất trước; <paramref name="storedOnly"/> chỉ lấy ổ còn lưu kho chưa hủy.</summary>
    Task<IReadOnlyList<RecoveredDisk>> ListDisksAsync(bool storedOnly, CancellationToken cancellationToken);
}

/// <summary>Số hồ sơ thanh lý <c>TL-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence, không trùng kể cả khi lập đồng thời.</summary>
public interface IDisposalNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Nhóm hồ sơ trên danh sách.</summary>
public enum DisposalView
{
    /// <summary>Chờ lãnh đạo duyệt hoặc chờ thực hiện.</summary>
    Active,

    /// <summary>Đã thanh lý, không được duyệt hoặc đã hủy.</summary>
    Closed,

    /// <summary>Mọi hồ sơ.</summary>
    All,
}

public sealed record DisposalSearch(string? Text, IReadOnlyCollection<DisposalStatus>? Statuses, Guid? AssetId, int Page, int PageSize);

public sealed record DisposalListQuery(DisposalView View = DisposalView.Active, string? Search = null, Guid? AssetId = null, int Page = 1, int PageSize = 20);

/// <summary>Một ổ lưu trữ đã tháo (danh sách ổ thu hồi theo dõi đến khi hủy, QĐ-03).</summary>
public sealed record RecoveredDisk(
    Guid DisposalId,
    string DisposalNumber,
    DisposalStatus DisposalStatus,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string Serial,
    string RemovedBy,
    DateOnly RemovedOn,
    string StoragePlace,
    DiskHandling Handling,
    DateOnly? DestroyedOn,
    string? DestructionMinutes);

public sealed record CreateDisposalRequest(IReadOnlyList<Guid>? AssetIds, string? Reason);

public sealed record RecordDiskRequest(
    string? Serial,
    string? RemovedBy,
    DateOnly? RemovedOn,
    string? StoragePlace,
    DiskHandling? Handling,
    DateOnly? DestroyedOn,
    string? DestructionMinutes);

public sealed record ApproveDisposalRequest(string? DecisionNumber, DateOnly? DecisionDate);

public sealed record DisposalReasonRequest(string? Reason);

public sealed record CompleteDisposalRequest(DisposalMethod? Method, DateOnly? DisposedOn, string? Recipient, decimal? Proceeds, string? Note);

public sealed record DisposalListItemDto(
    Guid Id,
    string Number,
    string Reason,
    int AssetCount,
    string AssetSummary,
    decimal TotalCost,
    DisposalStatus Status,
    int MissingDisks,
    DateTimeOffset CreatedAtUtc,
    string CreatedByName,
    string? DecisionNumber,
    DateTimeOffset? CompletedAtUtc);

public sealed record DisposalItemDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string? SerialNumber,
    decimal Cost,
    string? DepartmentName,
    AssetStatus PreviousStatus,
    bool HasStorage,
    string? DiskSerial,
    string? DiskRemovedBy,
    DateOnly? DiskRemovedOn,
    string? DiskStoragePlace,
    DiskHandling? DiskHandling,
    DateOnly? DestroyedOn,
    string? DestructionMinutes);

public sealed record DisposalEntryDto(Guid Id, DisposalEntryKind Kind, string Text, string ActorName, DateTimeOffset AtUtc);

/// <summary>Thao tác người xem làm được (máy chủ quyết định).</summary>
public sealed record DisposalActionsDto(bool RecordDisk, bool Decide, bool Cancel, bool Complete);

public sealed record DisposalDto(
    Guid Id,
    string Number,
    string Reason,
    DisposalStatus Status,
    decimal TotalCost,
    DateTimeOffset CreatedAtUtc,
    string CreatedByName,
    string? DecisionNumber,
    DateOnly? DecisionDate,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAtUtc,
    DisposalMethod? Method,
    DateOnly? DisposedOn,
    string? Recipient,
    decimal Proceeds,
    string? CompletionNote,
    string? CompletedByName,
    DateTimeOffset? CompletedAtUtc,
    string? CloseReason,
    DateTimeOffset? ClosedAtUtc,
    int MissingDisks,
    IReadOnlyList<DisposalItemDto> Items,
    IReadOnlyList<DisposalEntryDto> Entries,
    DisposalActionsDto Actions);
