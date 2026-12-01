using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Kho phiếu điều chuyển thiết bị CNTT (quyết định 70, phần 70d).</summary>
public interface ITransferRepository
{
    void Add(TransferTicket ticket);

    /// <summary>Phiếu kèm tài sản và nhật ký.</summary>
    Task<TransferTicket?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Phiếu kèm tài sản (không kèm nhật ký), mới nhất trước.</summary>
    Task<PagedResult<TransferTicket>> SearchAsync(TransferSearch search, CancellationToken cancellationToken);

    /// <summary>Phiếu còn hiệu lực (chờ duyệt, chờ bàn giao) kèm tài sản và nhật ký: lọc "chờ tôi duyệt", đếm.</summary>
    Task<IReadOnlyList<TransferTicket>> ListActiveAsync(CancellationToken cancellationToken);

    /// <summary>Tài sản đang nằm trong phiếu còn hiệu lực (BR-DC-01): mã tài sản → số phiếu.</summary>
    Task<IReadOnlyDictionary<Guid, string>> FindActiveAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);
}

/// <summary>Số phiếu điều chuyển <c>DC-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence, không trùng kể cả khi lập đồng thời.</summary>
public interface ITransferNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Nhóm phiếu trên danh sách.</summary>
public enum TransferView
{
    /// <summary>Còn hiệu lực: chờ duyệt hoặc chờ bàn giao.</summary>
    Active,

    /// <summary>Chờ người xem duyệt.</summary>
    Mine,

    /// <summary>Đã duyệt đủ, chờ bàn giao.</summary>
    AwaitingHandover,

    /// <summary>Đã bàn giao, bị từ chối hoặc đã hủy.</summary>
    Closed,

    /// <summary>Mọi phiếu.</summary>
    All,
}

/// <summary>
/// Điều kiện tìm phiếu; <paramref name="Scope"/> là các khoa được xem (phiếu có khoa đi hoặc khoa đến trong phạm vi, <c>null</c> là mọi
/// phiếu), <paramref name="IncludeCreator"/> thêm phiếu do người này lập.
/// </summary>
public sealed record TransferSearch(
    string? Text,
    IReadOnlyCollection<Guid>? Scope,
    Guid? IncludeCreator,
    IReadOnlyCollection<TransferStatus>? Statuses,
    Guid? DepartmentId,
    Guid? AssetId,
    int Page,
    int PageSize);

public sealed record TransferListQuery(
    TransferView View = TransferView.Active,
    string? Search = null,
    Guid? DepartmentId = null,
    Guid? AssetId = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>
/// Lập phiếu: các tài sản cùng nơi đi; nơi đến là khoa <paramref name="ToDepartmentId"/> hoặc kho Phòng CNTT
/// (<paramref name="ToWarehouse"/>).
/// </summary>
public sealed record CreateTransferRequest(
    IReadOnlyList<Guid>? AssetIds,
    Guid? ToDepartmentId,
    bool? ToWarehouse,
    string? ToLocation,
    string? ReceiverName,
    string? Reason,
    DateOnly? ExpectedDate);

public sealed record ApproveTransferRequest(string? Comment);

/// <summary>Từ chối hoặc hủy: lý do bắt buộc.</summary>
public sealed record TransferReasonRequest(string? Reason);

public sealed record TransferConditionRequest(Guid AssetId, string? Condition);

/// <summary>Bàn giao: tình trạng từng tài sản lúc giao (không bắt buộc), ghi chú.</summary>
public sealed record CompleteTransferRequest(IReadOnlyList<TransferConditionRequest>? Items, string? Note);

public sealed record TransferListItemDto(
    Guid Id,
    string Number,
    Guid? FromDepartmentId,
    string FromName,
    Guid? ToDepartmentId,
    string ToName,
    int AssetCount,
    string AssetSummary,
    decimal TotalCost,
    TransferStatus Status,
    TransferStep? CurrentStep,
    bool NeedsDirector,
    DateOnly? ExpectedDate,
    DateTimeOffset CreatedAtUtc,
    string CreatedByName,
    DateTimeOffset? CompletedAtUtc,
    bool CanDecide);

public sealed record TransferItemDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string? SerialNumber,
    decimal Cost,
    string? FromLocation,
    string? Condition);

/// <summary>Tình trạng một cấp duyệt trên dòng thời gian.</summary>
public enum TransferStepState
{
    Waiting,
    Current,
    Approved,
    Rejected,
}

public sealed record TransferStepDto(TransferStep Step, TransferStepState State, string? ActorName, DateTimeOffset? AtUtc);

public sealed record TransferEntryDto(Guid Id, TransferEntryKind Kind, TransferStep? Step, string Text, string ActorName, DateTimeOffset AtUtc);

/// <summary>Thao tác người xem làm được: duyệt hoặc từ chối cấp đang chờ; hủy; bàn giao.</summary>
public sealed record TransferActionsDto(bool Decide, bool Cancel, bool Complete);

public sealed record TransferDto(
    Guid Id,
    string Number,
    Guid? FromDepartmentId,
    string FromName,
    Guid? ToDepartmentId,
    string ToName,
    string? ToLocation,
    string? ReceiverName,
    string Reason,
    DateOnly? ExpectedDate,
    decimal TotalCost,
    decimal DirectorThreshold,
    bool NeedsDirector,
    TransferStatus Status,
    TransferStep? CurrentStep,
    DateTimeOffset CreatedAtUtc,
    string CreatedByName,
    DateTimeOffset? ApprovedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? CompletedByName,
    string? HandoverNote,
    DateTimeOffset? ClosedAtUtc,
    string? CloseReason,
    IReadOnlyList<TransferItemDto> Items,
    IReadOnlyList<TransferStepDto> Steps,
    IReadOnlyList<TransferEntryDto> Entries,
    TransferActionsDto Actions);

/// <summary>Số phiếu chờ người xem duyệt, chờ bàn giao, còn hiệu lực (trong phạm vi người xem).</summary>
public sealed record TransferCountsDto(int Mine, int AwaitingHandover, int Active);
