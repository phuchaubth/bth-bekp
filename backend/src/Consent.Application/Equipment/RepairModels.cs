using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Kho dữ liệu phiếu sửa chữa và lịch tính hạn (ngày nghỉ, khoa trọng yếu) của phân hệ thiết bị CNTT (quyết định 70).</summary>
public interface IRepairRepository
{
    void Add(RepairTicket ticket);

    void Add(EquipmentHoliday holiday);

    void Remove(EquipmentHoliday holiday);

    void Add(EquipmentCriticalDepartment department);

    void Remove(EquipmentCriticalDepartment department);

    /// <summary>Phiếu kèm nhật ký.</summary>
    Task<RepairTicket?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Phiếu còn việc (chưa nghiệm thu, chưa hủy) của một thiết bị.</summary>
    Task<RepairTicket?> FindOpenForAssetAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Các thiết bị đang có phiếu còn việc (chưa nghiệm thu, chưa hủy): mã thiết bị → số phiếu.</summary>
    Task<IReadOnlyDictionary<Guid, string>> FindOpenNumbersAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);

    Task<PagedResult<RepairTicket>> SearchAsync(RepairSearch search, CancellationToken cancellationToken);

    /// <summary>Phiếu hoàn thành trước <paramref name="completedBeforeUtc"/> chưa nghiệm thu (tự nghiệm thu).</summary>
    Task<IReadOnlyList<RepairTicket>> ListCompletedBeforeAsync(DateTimeOffset completedBeforeUtc, CancellationToken cancellationToken);

    /// <summary>Phiếu báo trong khoảng thời gian hoặc còn mở (số liệu dashboard), theo phạm vi khoa (<c>null</c> là mọi khoa).</summary>
    Task<IReadOnlyList<RepairTicket>> ListForSummaryAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? scope, CancellationToken cancellationToken);

    /// <summary>Lịch sử sửa chữa của một thiết bị, mới nhất trước.</summary>
    Task<IReadOnlyList<RepairTicket>> ListForAssetAsync(Guid assetId, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<EquipmentHoliday>> ListHolidaysAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<EquipmentCriticalDepartment>> ListCriticalDepartmentsAsync(CancellationToken cancellationToken);
}

/// <summary>Số phiếu sửa chữa <c>SC-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence, không trùng kể cả khi báo đồng thời.</summary>
public interface IRepairNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Nhóm phiếu trên danh sách.</summary>
public enum RepairView
{
    /// <summary>Còn việc: chưa hoàn thành (kể cả quá hạn).</summary>
    Open,

    /// <summary>Quá hạn xử lý.</summary>
    Overdue,

    /// <summary>Hoàn thành, chờ khoa nghiệm thu.</summary>
    AwaitingAcceptance,

    /// <summary>Đã nghiệm thu hoặc đã hủy.</summary>
    Closed,

    /// <summary>Mọi phiếu.</summary>
    All,
}

/// <summary>Điều kiện tìm phiếu; <paramref name="Scope"/> là các khoa được xem (<c>null</c> là mọi khoa và kho).</summary>
public sealed record RepairSearch(
    string? Text,
    IReadOnlyCollection<Guid>? Scope,
    Guid? IncludeReporter,
    RepairView View,
    DateTimeOffset NowUtc,
    Guid? DepartmentId,
    Guid? TechnicianUserId,
    Guid? AssetId,
    RepairPriority? Priority,
    int Page,
    int PageSize,
    EquipmentGroup? Group = null);

/// <summary>Lọc danh sách phiếu; <paramref name="Group"/> là nhóm CNTT hoặc y tế của thiết bị (quyết định 74).</summary>
public sealed record RepairListQuery(
    string? Search,
    RepairView View = RepairView.Open,
    Guid? DepartmentId = null,
    bool Mine = false,
    Guid? AssetId = null,
    RepairPriority? Priority = null,
    int Page = 1,
    int PageSize = 20,
    EquipmentGroup? Group = null);

public sealed record ReportRepairRequest(Guid? AssetId, string? Description, RepairPriority? Priority, string? ContactPhone);

/// <summary>Tiếp nhận (để trống kỹ thuật viên là người đang đăng nhập) hoặc Phòng CNTT giao cho kỹ thuật viên khác.</summary>
public sealed record ReceiveRepairRequest(Guid? TechnicianUserId, RepairMethod? Method, RepairPriority? Priority);

public sealed record PauseRepairRequest(RepairStatus? Reason, string? VendorTicketNumber, DateOnly? VendorPromisedDate, string? Note);

public sealed record CompleteRepairRequest(
    bool? Fixed,
    RepairCause? Cause,
    string? CauseNote,
    string? Resolution,
    RepairAction? Action,
    decimal? LaborHours,
    decimal? ExternalCost);

public sealed record AcceptRepairRequest(int? Rating, string? Feedback);

public sealed record RepairReasonRequest(string? Reason);

public sealed record RepairListItemDto(
    Guid Id,
    string Number,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    Guid? DepartmentId,
    string? DepartmentName,
    bool Critical,
    string ReporterName,
    string Description,
    RepairPriority Priority,
    RepairStatus Status,
    DateTimeOffset ReportedAtUtc,
    DateTimeOffset DueAtUtc,
    bool Overdue,
    bool Paused,
    string? TechnicianName,
    DateTimeOffset? CompletedAtUtc);

public sealed record RepairEntryDto(Guid Id, RepairEntryKind Kind, DateTimeOffset AtUtc, string Text, string ActorName);

/// <summary>Thao tác người xem làm được trên phiếu (giao diện chỉ hiện nút tương ứng).</summary>
public sealed record RepairActionsDto(
    bool Receive,
    bool Assign,
    bool Start,
    bool Pause,
    bool Complete,
    bool Accept,
    bool Return,
    bool Cancel);

/// <summary>Phiếu sửa chữa đầy đủ kèm nhật ký và thao tác người xem làm được.</summary>
/// <param name="ResolutionHours">Thời gian xử lý hiệu dụng (giờ), trừ thời gian tạm dừng.</param>
public sealed record RepairDetailDto(
    Guid Id,
    string Number,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    Guid? DepartmentId,
    string? DepartmentName,
    bool Critical,
    string ReporterName,
    string? ContactPhone,
    string Description,
    RepairPriority Priority,
    RepairStatus Status,
    DateTimeOffset ReportedAtUtc,
    DateTimeOffset DueAtUtc,
    bool Overdue,
    bool Paused,
    DateTimeOffset? ReceivedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? AcceptedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    Guid? TechnicianUserId,
    string? TechnicianName,
    RepairMethod? Method,
    string? VendorTicketNumber,
    DateOnly? VendorPromisedDate,
    bool VendorLate,
    bool? Fixed,
    RepairCause? Cause,
    string? CauseNote,
    string? Resolution,
    RepairAction? Action,
    decimal LaborHours,
    decimal ExternalCost,
    string? AcceptedByName,
    bool AutoAccepted,
    int? Rating,
    string? Feedback,
    int ReturnCount,
    string? CancelReason,
    double? ResolutionHours,
    IReadOnlyList<RepairEntryDto> Entries,
    RepairActionsDto Actions);

public sealed record TechnicianDto(Guid Id, string FullName, string UserName);

public sealed record HolidayDto(DateOnly Date, string Name);

/// <summary>Thêm ngày nghỉ: một ngày, hoặc từ ngày đến ngày (tối đa 31 ngày) cùng một tên.</summary>
public sealed record AddHolidaysRequest(DateOnly? From, DateOnly? To, string? Name);

public sealed record CriticalDepartmentsRequest(IReadOnlyList<Guid>? DepartmentIds);

/// <summary>Số đếm theo một nhóm (khoa, nguyên nhân, kỹ thuật viên).</summary>
public sealed record RepairCountDto(string Key, string Label, int Count);

/// <summary>
/// Dashboard sửa chữa: phiếu đang mở (theo trạng thái), quá hạn, chờ nghiệm thu; trong khoảng ngày: số phiếu báo, hoàn thành, tỷ lệ
/// đúng hạn, thời gian xử lý trung bình (MTTR, trừ tạm dừng), điểm đánh giá; theo khoa, nguyên nhân, kỹ thuật viên.
/// </summary>
public sealed record RepairSummaryDto(
    DateOnly From,
    DateOnly To,
    int Open,
    int Overdue,
    int Paused,
    int AwaitingAcceptance,
    IReadOnlyList<RepairCountDto> OpenByStatus,
    int Reported,
    int Completed,
    int CompletedOnTime,
    double? OnTimeRate,
    double? AverageResolutionHours,
    double? AverageRating,
    IReadOnlyList<RepairCountDto> ByDepartment,
    IReadOnlyList<RepairCountDto> ByCause,
    IReadOnlyList<RepairCountDto> ByTechnician);
