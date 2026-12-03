using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Số phiếu sửa chữa báo và hoàn thành trong một tháng (<paramref name="Month"/> dạng yyyy-MM).</summary>
public sealed record DashboardMonthDto(string Month, int Reported, int Completed);

/// <summary>
/// Dashboard trang thiết bị (quyết định 75): thiết bị (không tính đã thanh lý) theo trạng thái, nhóm, loại, khoa; nguyên giá; sắp
/// hết bảo hành, quá tuổi thọ; kiểm định cần xử lý; phiếu sửa chữa đang mở, quá hạn, chờ nghiệm thu và 12 tháng gần nhất; bảo trì
/// chưa làm, quá hạn. Theo phạm vi khoa của người xem, lọc nhóm CNTT hoặc y tế nếu có.
/// </summary>
public sealed record EquipmentDashboardDto(
    EquipmentGroup? Group,
    int Assets,
    decimal TotalCost,
    IReadOnlyList<RepairCountDto> ByStatus,
    IReadOnlyList<RepairCountDto> ByGroup,
    IReadOnlyList<RepairCountDto> ByType,
    IReadOnlyList<RepairCountDto> ByDepartment,
    int WarrantyExpiringSoon,
    int WarrantyWarnDays,
    int OverLifespan,
    InspectionSummaryDto Inspections,
    IReadOnlyList<InspectionListItemDto> InspectionAttention,
    int RepairsOpen,
    int RepairsOverdue,
    int RepairsAwaitingAcceptance,
    IReadOnlyList<DashboardMonthDto> RepairsByMonth,
    int MaintenanceOpen,
    int MaintenanceOverdue);

/// <summary>Dựng số liệu dashboard trang thiết bị từ tài sản, lịch kiểm định, phiếu sửa chữa, phiếu bảo trì trong phạm vi người xem.</summary>
public sealed class EquipmentDashboardService(
    IEquipmentRepository equipment,
    IInspectionRepository inspections,
    IRepairRepository repairs,
    IMaintenanceRepository maintenance,
    RepairService repairService,
    EquipmentMaintenanceService maintenanceService,
    IDepartmentRepository departments,
    EquipmentSettingsService settings,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số tháng của biểu đồ sửa chữa (tính cả tháng này).</summary>
    public const int Months = 12;

    /// <summary>Số dòng tối đa của mỗi danh sách xếp hạng (loại, khoa).</summary>
    public const int TopCount = 10;

    /// <summary>Số lịch kiểm định cần xử lý hiện trên dashboard (hạn sớm nhất trước); đủ danh sách ở trang Kiểm định.</summary>
    public const int AttentionCount = 8;

    /// <summary>Giới hạn tài sản đọc một lần (đủ cho một bệnh viện; hơn thế thì đếm phần đầu).</summary>
    private const int AssetLimit = 100_000;

    private static readonly AssetStatus[] StatusOrder =
        [AssetStatus.InUse, AssetStatus.InStock, AssetStatus.Broken, AssetStatus.UnderRepair, AssetStatus.PendingDisposal];

    public async Task<Result<EquipmentDashboardDto>> GetAsync(EquipmentGroup? requestedGroup, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");
        }

        // Như trang Sửa chữa, Bảo trì: tự nghiệm thu phiếu quá hạn nghiệm thu, sinh phiếu bảo trì đến kỳ rồi mới đếm.
        await repairService.EnsureAutoAcceptedAsync(cancellationToken).ConfigureAwait(false);
        await maintenanceService.EnsureOrdersAsync(cancellationToken).ConfigureAwait(false);

        var group = requestedGroup is { } g && Enum.IsDefined(g) ? g : (EquipmentGroup?)null;
        var scope = EquipmentAccess.Scope(currentUser);
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(ConsentFormService.VietnamOffset).DateTime);
        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var names = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

        // Tài sản trong phạm vi và nhóm; số liệu thiết bị bỏ tài sản đã thanh lý.
        var all = await equipment.ListAssetsForExportAsync(
            new AssetSearch(null, scope, null, false, null, null, 1, AssetLimit, group), AssetLimit, cancellationToken).ConfigureAwait(false);
        var assets = all.Where(a => !a.IsDisposed).ToList();

        // Phiếu sửa chữa, bảo trì lọc nhóm theo thiết bị của phiếu: nhóm không đổi khi thiết bị chuyển khoa, nên người xem theo khoa
        // vẫn đếm phiếu khoa mình đã báo cho thiết bị nay ở khoa khác (như danh sách phiếu sửa chữa lọc theo nhóm).
        var inGroup = group is not { } selected ? null
            : scope is null ? all.Select(a => a.Id).ToHashSet()
            : (await equipment.ListAssetsForExportAsync(
                new AssetSearch(null, null, null, false, null, null, 1, AssetLimit, selected), AssetLimit, cancellationToken).ConfigureAwait(false))
                .Select(a => a.Id)
                .ToHashSet();
        string TypeName(Guid id) => types.TryGetValue(id, out var type) ? type.Name : string.Empty;
        string Place(Guid? id) => id is { } value && names.TryGetValue(value, out var name) ? name : EquipmentText.Warehouse;

        var warn = current.WarrantyWarnDays;
        var expiring = assets.Count(a => AssetService.ExpiringSoon(a, today, warn));
        var overLifespan = assets.Count(a => a.AgeYears(today) is { } age && types.TryGetValue(a.TypeId, out var type) && age >= type.LifespanYears);

        // Kiểm định: số liệu nhắc (cả lịch còn thiếu, quyết định 82) và các lịch cần xử lý sớm nhất.
        var schedules = await inspections.ListActiveAsync(scope, group, cancellationToken).ConfigureAwait(false);
        var (warnDays, dueDays) = (current.InspectionWarnDays, current.InspectionDueDays);
        var attention = schedules
            .Where(r => r.Schedule.State(today, warnDays, dueDays)
                is InspectionState.Overdue or InspectionState.Due or InspectionState.DueSoon or InspectionState.Failed)
            .OrderBy(r => r.Schedule.DueDate)
            .ThenBy(r => r.Asset.Code, StringComparer.Ordinal)
            .Take(AttentionCount)
            .Select(r => InspectionService.ToListItem(r, names, types, today, warnDays, dueDays))
            .ToList();
        var needing = InspectionService.TypesNeeding(types.Values, group);
        var missing = needing.Count == 0 ? 0
            : InspectionService.Missing(
                await inspections.ListCoverageAsync(new InspectionCoverageSearch(needing, null, scope, null, false), cancellationToken)
                    .ConfigureAwait(false),
                types).Count();

        // Sửa chữa: phiếu còn mở và phiếu báo từ đầu tháng thứ 12 trở lại (giờ Việt Nam).
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-(Months - 1));
        var fromUtc = new DateTimeOffset(firstMonth.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset);
        var tickets = (await repairs.ListForSummaryAsync(fromUtc, now.AddDays(1), scope, cancellationToken).ConfigureAwait(false))
            .Where(t => inGroup is null || inGroup.Contains(t.AssetId))
            .ToList();
        var open = tickets.Where(t => RepairService.OpenStatuses.Contains(t.Status)).ToList();
        string MonthOf(DateTimeOffset at) => at.ToOffset(ConsentFormService.VietnamOffset).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var months = Enumerable.Range(0, Months)
            .Select(i => firstMonth.AddMonths(i).ToString("yyyy-MM", CultureInfo.InvariantCulture))
            .Select(month => new DashboardMonthDto(
                month,
                tickets.Count(t => MonthOf(t.ReportedAtUtc) == month),
                tickets.Count(t => t.CompletedAtUtc is { } done && t.Status is RepairStatus.Completed or RepairStatus.Accepted && MonthOf(done) == month)))
            .ToList();

        // Bảo trì: phiếu chưa làm, quá hạn.
        var orders = (await maintenance.ListForSummaryAsync(today, today, scope, cancellationToken).ConfigureAwait(false))
            .Where(o => o.Status == MaintenanceStatus.Open && (inGroup is null || inGroup.Contains(o.AssetId)))
            .ToList();

        return new EquipmentDashboardDto(
            group,
            assets.Count,
            assets.Sum(a => a.Cost),
            [.. StatusOrder.Select(s => new RepairCountDto(s.ToString(), Asset.StatusLabel(s), assets.Count(a => a.Status == s)))],
            group is null
                ? [.. Enum.GetValues<EquipmentGroup>().Select(gr => new RepairCountDto(
                    gr.ToString(), EquipmentType.GroupLabel(gr), assets.Count(a => types.TryGetValue(a.TypeId, out var type) && type.Group == gr)))]
                : [],
            Top(assets.Select(a => (a.TypeId.ToString(), TypeName(a.TypeId)))),
            Top(assets.Select(a => (a.DepartmentId?.ToString() ?? "kho", Place(a.DepartmentId)))),
            expiring,
            warn,
            overLifespan,
            InspectionService.Summarize(schedules.Select(r => r.Schedule), today, current, missing),
            attention,
            open.Count,
            open.Count(t => t.IsOverdue(now)),
            tickets.Count(t => t.Status == RepairStatus.Completed),
            months,
            orders.Count,
            orders.Count(o => o.IsOverdue(today)));
    }

    /// <summary>Đếm theo khóa, nhiều nhất trước (bằng nhau thì theo tên), tối đa <see cref="TopCount"/> dòng.</summary>
    private static IReadOnlyList<RepairCountDto> Top(IEnumerable<(string Key, string Label)> items) =>
    [
        .. items
            .GroupBy(i => i.Key)
            .Select(g => new RepairCountDto(g.Key, g.First().Label, g.Count()))
            .OrderByDescending(c => c.Count)
            .ThenBy(c => c.Label, StringComparer.Ordinal)
            .Take(TopCount),
    ];
}
