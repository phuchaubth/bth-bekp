using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Kho kế hoạch và phiếu bảo trì định kỳ (quyết định 70, phần 70c).</summary>
public interface IMaintenanceRepository
{
    void Add(MaintenancePlan plan);

    void Add(MaintenanceOrder order);

    Task<IReadOnlyList<MaintenancePlan>> ListPlansAsync(CancellationToken cancellationToken);

    Task<MaintenancePlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Phiếu kèm các mục kiểm tra.</summary>
    Task<MaintenanceOrder?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<MaintenanceOrder>> SearchAsync(MaintenanceSearch search, CancellationToken cancellationToken);

    /// <summary>Kỳ gần nhất của từng thiết bị trong các kế hoạch (để sinh phiếu kỳ sau).</summary>
    Task<IReadOnlyList<MaintenanceHistory>> ListHistoryAsync(IReadOnlyCollection<Guid> planIds, CancellationToken cancellationToken);

    /// <summary>Phiếu đến hạn hoặc đóng trong khoảng ngày, hoặc còn mở (số liệu), theo phạm vi khoa (<c>null</c> là mọi khoa).</summary>
    Task<IReadOnlyList<MaintenanceOrder>> ListForSummaryAsync(
        DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? scope, CancellationToken cancellationToken);

    /// <summary>Số phiếu chưa làm của từng kế hoạch.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountOpenByPlanAsync(CancellationToken cancellationToken);

    /// <summary>Phiếu chưa làm của các thiết bị (bỏ qua khi thiết bị thanh lý), thay đổi được lưu khi ghi.</summary>
    Task<IReadOnlyList<MaintenanceOrder>> ListOpenForAssetsAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);
}

/// <summary>Số phiếu bảo trì <c>BT-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence, không trùng kể cả khi sinh đồng thời.</summary>
public interface IMaintenanceNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Kỳ gần nhất của một thiết bị trong một kế hoạch: hạn muộn nhất, ngày đóng muộn nhất, còn phiếu chưa làm không.</summary>
public sealed record MaintenanceHistory(Guid PlanId, Guid AssetId, DateOnly LastDue, DateOnly? LastClosed, bool HasOpen);

/// <summary>Nhóm phiếu bảo trì trên danh sách.</summary>
public enum MaintenanceView
{
    /// <summary>Chưa làm (đến kỳ).</summary>
    Open,

    /// <summary>Chưa làm, đã qua ngày đến hạn.</summary>
    Overdue,

    /// <summary>Đã hoàn thành hoặc bỏ qua.</summary>
    Closed,

    All,
}

/// <summary>Điều kiện tìm phiếu; <paramref name="Scope"/> là các khoa được xem (<c>null</c> là mọi khoa).</summary>
public sealed record MaintenanceSearch(
    string? Text,
    IReadOnlyCollection<Guid>? Scope,
    MaintenanceView View,
    DateOnly Today,
    Guid? DepartmentId,
    Guid? PlanId,
    Guid? AssetId,
    int Page,
    int PageSize);

public sealed record MaintenanceListQuery(
    string? Search,
    MaintenanceView View = MaintenanceView.Open,
    Guid? DepartmentId = null,
    Guid? PlanId = null,
    Guid? AssetId = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>Lập, sửa kế hoạch (mọi ô có thể thiếu: báo lỗi theo ô thay vì lỗi model).</summary>
public sealed record SaveMaintenancePlanRequest(
    string? Name,
    Guid? TypeId,
    Guid? DepartmentId,
    int? IntervalMonths,
    DateOnly? StartDate,
    DateOnly? EndDate,
    int? LeadDays,
    IReadOnlyList<string?>? Items,
    bool? IsActive);

public sealed record MaintenancePlanDto(
    Guid Id,
    string Name,
    Guid TypeId,
    string TypeName,
    Guid? DepartmentId,
    string? DepartmentName,
    int IntervalMonths,
    DateOnly StartDate,
    DateOnly? EndDate,
    int LeadDays,
    bool IsActive,
    IReadOnlyList<string> Items,
    int AssetCount,
    int OpenOrders,
    DateTimeOffset UpdatedAtUtc);

public sealed record MaintenanceListItemDto(
    Guid Id,
    string Number,
    Guid PlanId,
    string PlanName,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    Guid? DepartmentId,
    string? DepartmentName,
    DateOnly DueDate,
    MaintenanceStatus Status,
    bool Overdue,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedByName,
    int FailedItems);

public sealed record MaintenanceItemDto(int Position, string Text, MaintenanceItemResult? Result, string? Note);

/// <summary>Thao tác người xem làm được trên phiếu.</summary>
public sealed record MaintenanceActionsDto(bool Complete, bool Skip);

public sealed record MaintenanceOrderDto(
    Guid Id,
    string Number,
    Guid PlanId,
    string PlanName,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    Guid? DepartmentId,
    string? DepartmentName,
    DateOnly DueDate,
    MaintenanceStatus Status,
    bool Overdue,
    bool OnTime,
    IReadOnlyList<MaintenanceItemDto> Items,
    string? Note,
    decimal LaborHours,
    string? SkipReason,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedByName,
    Guid? RepairTicketId,
    string? RepairTicketNumber,
    DateTimeOffset CreatedAtUtc,
    MaintenanceActionsDto Actions);

public sealed record MaintenanceItemRequest(MaintenanceItemResult? Result, string? Note);

/// <summary>Hoàn thành phiếu; <paramref name="CreateRepair"/>: có mục không đạt thì lập phiếu sửa chữa cho thiết bị.</summary>
public sealed record CompleteMaintenanceRequest(
    IReadOnlyList<MaintenanceItemRequest>? Items, string? Note, decimal? LaborHours, bool? CreateRepair);

public sealed record SkipMaintenanceRequest(string? Reason);

/// <summary>
/// Số liệu bảo trì: phiếu chưa làm, quá hạn (hiện tại); trong khoảng ngày: số phiếu đến hạn (tới hôm nay), làm đúng hạn, tỷ lệ
/// tuân thủ (BR-PM-04), đã làm, bỏ qua; quá hạn theo khoa.
/// </summary>
public sealed record MaintenanceSummaryDto(
    DateOnly From,
    DateOnly To,
    int Open,
    int Overdue,
    int Due,
    int DoneOnTime,
    double? ComplianceRate,
    int Done,
    int Skipped,
    int FailedItems,
    IReadOnlyList<RepairCountDto> OverdueByDepartment);
