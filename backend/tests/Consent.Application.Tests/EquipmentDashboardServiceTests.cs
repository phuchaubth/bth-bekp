using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Dashboard trang thiết bị (quyết định 75): thiết bị theo trạng thái, nhóm, loại, khoa (bỏ tài sản đã thanh lý), nguyên giá, sắp hết
/// bảo hành, quá tuổi thọ; kiểm định cần xử lý; phiếu sửa chữa đang mở, quá hạn, chờ nghiệm thu (sau tự nghiệm thu) và 12 tháng gần
/// nhất; bảo trì chưa làm, quá hạn (sau khi sinh phiếu đến kỳ). Theo phạm vi khoa của người xem, lọc nhóm CNTT hoặc y tế. Giờ bệnh viện
/// 01/12/2026. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentDashboardServiceTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _imaging = Department.Create("K02", "Khoa Chẩn đoán hình ảnh");
    private readonly EquipmentType _xray;
    private readonly EquipmentType _monitor;
    private readonly EquipmentType _pc;
    private readonly RepairActor _technician = new(Guid.CreateVersion7(), "Kỹ thuật viên (giả lập)");
    private readonly RepairActor _reporter = new(Guid.CreateVersion7(), "Điều dưỡng (giả lập)");
    private int _ticketNumber;

    public EquipmentDashboardServiceTests()
    {
        _ctx.Clock.UtcNow = At(2026, 12, 1);
        _ctx.Store.Departments.AddRange([_ward, _imaging]);
        _xray = EquipmentType.Create(
            "XQ", "Máy X-quang", hasStorage: true, 10, _ctx.Clock.UtcNow, EquipmentGroup.Medical,
            [InspectionKind.Verification, InspectionKind.Calibration, InspectionKind.RadiationSafety]);
        _monitor = EquipmentType.Create(
            "MON", "Monitor theo dõi", hasStorage: false, 8, _ctx.Clock.UtcNow, EquipmentGroup.Medical, [InspectionKind.Verification, InspectionKind.Calibration]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.AddRange([_xray, _monitor, _pc]);
    }

    private static DateTimeOffset At(int year, int month, int day, int hour = 9) => new(year, month, day, hour, 0, 0, Vn);

    private void ActAs(string userName, Guid? department, params string[] permissions)
    {
        var user = _ctx.Store.Users.Find(u => u.UserName == userName) ?? User.Create(userName, $"Người dùng {userName} (giả lập)", _ctx.Clock.UtcNow);
        if (!_ctx.Store.Users.Contains(user))
        {
            _ctx.Store.Users.Add(user);
        }

        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = userName;
        _ctx.CurrentUser.DepartmentId = department;
        _ctx.CurrentUser.AdditionalDepartmentIds.Clear();
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in permissions)
        {
            _ctx.CurrentUser.Permissions.Add(permission);
        }
    }

    private void ActAsManager() => ActAs("tbyt", null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsNurse() => ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);

    private Asset AddAsset(
        string code,
        EquipmentType type,
        Department? department,
        decimal cost = 0,
        DateOnly? inService = null,
        DateOnly? warrantyUntil = null,
        AssetStatus status = AssetStatus.InUse)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", type.Id, null, null, $"SN-{code}", department?.Id, null, null, null, inService, cost, null, warrantyUntil, null, null),
            Asset.ManualStatuses.Contains(status) ? status : AssetStatus.InUse,
            AssetConfiguration.Empty,
            _ctx.Clock.UtcNow);
        if (asset.Status != status)
        {
            asset.SetStatus(status, _ctx.Clock.UtcNow);
        }

        _ctx.Store.Assets.Add(asset);
        return asset;
    }

    private RepairTicket Report(Asset asset, DateTimeOffset at, int dueDays = 2)
    {
        var ticket = RepairTicket.Report(
            $"SC-2026-{++_ticketNumber:000000}", asset, "Không lên nguồn (giả lập)", RepairPriority.Medium, null, critical: false, at.AddDays(dueDays), _reporter, at);
        _ctx.Store.RepairTickets.Add(ticket);
        return ticket;
    }

    private void Complete(RepairTicket ticket, DateTimeOffset at)
    {
        ticket.Receive(_technician, RepairMethod.InHouse, ticket.Priority, ticket.DueAtUtc, _technician, ticket.ReportedAtUtc.AddMinutes(30));
        ticket.Complete(new RepairCompletion(true, null, null, "Thay bộ nguồn (giả lập)", null, 1, 0), _technician, at, null);
    }

    private InspectionSchedule Schedule(Asset asset, InspectionKind kind, DateOnly due)
    {
        var schedule = InspectionSchedule.Create(asset.Id, kind, 12, due, null, _ctx.Clock.UtcNow);
        _ctx.Store.InspectionSchedules.Add(schedule);
        return schedule;
    }

    private async Task<EquipmentDashboardDto> GetAsync(EquipmentGroup? group = null) =>
        Ok(await _ctx.CreateEquipmentDashboardService().GetAsync(group, CancellationToken.None));

    private static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error!.Type}: {result.Error.Message}");
        return result.Value;
    }

    private static string Show(RepairCountDto count) => $"{count.Key}:{count.Label}:{count.Count}";

    private static IEnumerable<string> Busy(EquipmentDashboardDto dashboard) =>
        dashboard.RepairsByMonth.Where(m => m.Reported + m.Completed > 0).Select(m => $"{m.Month}:{m.Reported}/{m.Completed}");

    [Fact]
    public async Task Assets_ByStatusGroupTypeDepartment_SkipDisposed_CostWarrantyLifespan_ByGroupAndDepartmentScope()
    {
        AddAsset("PC-01", _pc, _ward, 15_000_000, new DateOnly(2020, 1, 1), new DateOnly(2026, 12, 20));
        AddAsset("PC-02", _pc, _ward, 12_000_000, new DateOnly(2025, 1, 1), new DateOnly(2027, 12, 31), AssetStatus.Broken);
        AddAsset("PC-03", _pc, null, 10_000_000, warrantyUntil: new DateOnly(2026, 11, 30), status: AssetStatus.InStock);
        AddAsset("XQ-01", _xray, _imaging, 2_000_000_000, new DateOnly(2015, 6, 1));
        AddAsset("MON-01", _monitor, _ward, 80_000_000, new DateOnly(2022, 1, 1), new DateOnly(2027, 1, 15), AssetStatus.UnderRepair);
        AddAsset("MON-02", _monitor, _imaging, 50_000_000, new DateOnly(2018, 11, 1), status: AssetStatus.PendingDisposal);
        AddAsset("MON-CU", _monitor, _ward, 99_000_000, new DateOnly(2010, 1, 1), new DateOnly(2026, 12, 2), AssetStatus.Disposed);

        ActAsManager();
        var all = await GetAsync();
        Assert.Equal((null, 6, 2_167_000_000m), (all.Group, all.Assets, all.TotalCost));
        Assert.Equal(
            ["InUse:Đang sử dụng:2", "InStock:Trong kho:1", "Broken:Hỏng:1", "UnderRepair:Đang sửa chữa:1", "PendingDisposal:Chờ thanh lý:1"],
            all.ByStatus.Select(Show));
        Assert.Equal(["It:CNTT:3", "Medical:Y tế:3", "Facility:HCQT:0"], all.ByGroup.Select(Show));
        Assert.Equal([$"{_pc.Id}:Máy tính để bàn:3", $"{_monitor.Id}:Monitor theo dõi:2", $"{_xray.Id}:Máy X-quang:1"], all.ByType.Select(Show));
        Assert.Equal(
            [$"{_ward.Id}:Khoa Nội tổng hợp:3", $"{_imaging.Id}:Khoa Chẩn đoán hình ảnh:2", "kho:Kho thiết bị:1"],
            all.ByDepartment.Select(Show));

        // Sắp hết bảo hành trong 60 ngày (PC-01, MON-01; PC-03 hết hôm qua); dùng từ tuổi thọ của loại trở lên (PC-01 6/5 năm,
        // XQ-01 11/10 năm, MON-02 đúng 8/8 năm).
        Assert.Equal((2, 60, 3), (all.WarrantyExpiringSoon, all.WarrantyWarnDays, all.OverLifespan));

        var medical = await GetAsync(EquipmentGroup.Medical);
        Assert.Equal((EquipmentGroup.Medical, 3, 2_130_000_000m), (medical.Group, medical.Assets, medical.TotalCost));
        Assert.Empty(medical.ByGroup);
        Assert.Equal([$"{_monitor.Id}:Monitor theo dõi:2", $"{_xray.Id}:Máy X-quang:1"], medical.ByType.Select(Show));
        Assert.Equal((1, 2), (medical.WarrantyExpiringSoon, medical.OverLifespan));
        Assert.Equal((3, 15_000_000m + 12_000_000m + 10_000_000m), ((await GetAsync(EquipmentGroup.It)).Assets, (await GetAsync(EquipmentGroup.It)).TotalCost));

        // Tham số 0 ngày: không báo sắp hết bảo hành.
        Ok(await _ctx.CreateEquipmentSettingsService().UpdateAsync(new EquipmentSettingsRequest(null, null, 0, null, null, null, null, null, null, null, null, null, null, null), CancellationToken.None));
        Assert.Equal((0, 0), ((await GetAsync()).WarrantyExpiringSoon, (await GetAsync()).WarrantyWarnDays));

        // Khoa chỉ thấy thiết bị của khoa mình.
        ActAsNurse();
        var ward = await GetAsync();
        Assert.Equal((3, 107_000_000m), (ward.Assets, ward.TotalCost));
        Assert.Equal([$"{_ward.Id}:Khoa Nội tổng hợp:3"], ward.ByDepartment.Select(Show));
        Assert.Equal(["It:CNTT:2", "Medical:Y tế:1", "Facility:HCQT:0"], ward.ByGroup.Select(Show));
    }

    [Fact]
    public async Task FacilityGroup_Hcqt_CountsOnlyItsAssetsTicketsInspections_ListedInByGroup()
    {
        // Quyết định 76: tài sản, thiết bị của Phòng HCQT là nhóm thứ ba; lọc HCQT chỉ đếm tài sản, phiếu, lịch kiểm định của nhóm.
        var airConditioner = EquipmentType.Create("DH", "Điều hòa", hasStorage: false, 8, _ctx.Clock.UtcNow, EquipmentGroup.Facility);
        var elevator = EquipmentType.Create("TM", "Thang máy", hasStorage: false, 20, _ctx.Clock.UtcNow, EquipmentGroup.Facility);
        _ctx.Store.EquipmentTypes.AddRange([airConditioner, elevator]);
        var wardAc = AddAsset("DH-01", airConditioner, _ward, 18_000_000, new DateOnly(2016, 5, 1));
        AddAsset("DH-02", airConditioner, null, 18_000_000, status: AssetStatus.InStock);
        var lift = AddAsset("TM-01", elevator, _imaging, 900_000_000, new DateOnly(2020, 1, 1));
        var pc = AddAsset("PC-01", _pc, _ward, 15_000_000, new DateOnly(2025, 1, 1));
        Report(wardAc, At(2026, 11, 28));
        Report(pc, At(2026, 11, 29));
        Schedule(lift, InspectionKind.Verification, new DateOnly(2026, 12, 10));
        Schedule(pc, InspectionKind.Verification, new DateOnly(2026, 12, 11));

        ActAsManager();
        var facility = await GetAsync(EquipmentGroup.Facility);
        Assert.Equal((EquipmentGroup.Facility, 3, 936_000_000m), (facility.Group, facility.Assets, facility.TotalCost));
        Assert.Empty(facility.ByGroup);
        Assert.Equal([$"{airConditioner.Id}:Điều hòa:2", $"{elevator.Id}:Thang máy:1"], facility.ByType.Select(Show));
        Assert.Equal((1, 1), (facility.OverLifespan, facility.RepairsOpen));
        Assert.Equal(["TM-01"], facility.InspectionAttention.Select(i => i.AssetCode));
        Assert.Equal(["2026-11:1/0"], Busy(facility));

        var all = await GetAsync();
        Assert.Equal(["It:CNTT:1", "Medical:Y tế:0", "Facility:HCQT:3"], all.ByGroup.Select(Show));
        Assert.Equal((2, 2), (all.RepairsOpen, all.InspectionAttention.Count));
        Assert.Equal((1, 1), ((await GetAsync(EquipmentGroup.It)).RepairsOpen, (await GetAsync(EquipmentGroup.It)).InspectionAttention.Count));
    }

    [Fact]
    public async Task Repairs_TwelveMonths_OpenOverdueAwaitingAcceptanceAfterAutoAccept_ByGroupAndDepartmentScope()
    {
        var pc1 = AddAsset("PC-01", _pc, _ward);
        var pc2 = AddAsset("PC-02", _pc, _ward);
        var xray = AddAsset("XQ-01", _xray, _imaging);
        var monitor = AddAsset("MON-01", _monitor, _ward);
        var moved = AddAsset("MON-03", _monitor, _ward);

        // 03:00 ngày 01/01 giờ bệnh viện (31/12 theo UTC): vẫn là tháng đầu của biểu đồ.
        Report(pc2, At(2026, 1, 1, 3)).Cancel("Báo nhầm (giả lập)", _reporter, At(2026, 1, 1, 4));
        var first = Report(xray, At(2026, 1, 10));
        Complete(first, At(2026, 1, 12));
        first.Accept(_reporter, 5, null, At(2026, 1, 13));
        var beforeWindow = Report(pc1, At(2025, 12, 28));
        Complete(beforeWindow, At(2026, 1, 3));
        beforeWindow.Accept(_reporter, null, null, At(2026, 1, 4));
        Report(pc2, At(2026, 11, 25, 8), dueDays: 1);
        var autoAccepted = Report(pc1, At(2026, 11, 2));
        Complete(autoAccepted, At(2026, 11, 5));
        var awaiting = Report(xray, At(2026, 11, 28));
        Complete(awaiting, At(2026, 11, 30));
        Report(xray, At(2026, 11, 10)).Cancel("Báo nhầm (giả lập)", _reporter, At(2026, 11, 10, 10));
        var movedTicket = Report(moved, At(2026, 10, 15));
        Complete(movedTicket, At(2026, 10, 16));
        movedTicket.Accept(_reporter, 4, null, At(2026, 10, 17));
        moved.MoveTo(_imaging.Id, null, null, At(2026, 11, 1));
        // 06:00 ngày 01/12 giờ bệnh viện (30/11 theo UTC): tính vào tháng 12.
        Report(monitor, At(2026, 12, 1, 6));
        monitor.SetStatus(AssetStatus.UnderRepair, At(2026, 12, 1, 6));

        ActAsManager();
        var all = await GetAsync();

        // Phiếu hoàn thành quá 3 ngày chưa nghiệm thu được tự nghiệm thu trước khi đếm (như trang Sửa chữa).
        Assert.Equal((RepairStatus.Accepted, true), (autoAccepted.Status, autoAccepted.AutoAccepted));
        Assert.Equal((2, 1, 1), (all.RepairsOpen, all.RepairsOverdue, all.RepairsAwaitingAcceptance));
        Assert.Equal(12, all.RepairsByMonth.Count);
        Assert.Equal(("2026-01", "2026-12"), (all.RepairsByMonth[0].Month, all.RepairsByMonth[^1].Month));

        // Báo theo ngày báo (cả phiếu đã hủy), hoàn thành theo ngày hoàn thành (cả phiếu báo trước 12 tháng); tháng theo giờ bệnh viện.
        Assert.Equal(["2026-01:2/2", "2026-10:1/1", "2026-11:4/2", "2026-12:1/0"], Busy(all));

        var medical = await GetAsync(EquipmentGroup.Medical);
        Assert.Equal((1, 0, 1), (medical.RepairsOpen, medical.RepairsOverdue, medical.RepairsAwaitingAcceptance));
        Assert.Equal(["2026-01:1/1", "2026-10:1/1", "2026-11:2/1", "2026-12:1/0"], Busy(medical));
        var it = await GetAsync(EquipmentGroup.It);
        Assert.Equal((1, 1, 0), (it.RepairsOpen, it.RepairsOverdue, it.RepairsAwaitingAcceptance));
        Assert.Equal(["2026-01:1/1", "2026-11:2/1"], Busy(it));

        // Khoa Nội: phiếu khoa mình báo, kể cả thiết bị nay đã chuyển sang khoa khác (lọc nhóm theo thiết bị của phiếu).
        ActAsNurse();
        var ward = await GetAsync();
        Assert.Equal((2, 1, 0), (ward.RepairsOpen, ward.RepairsOverdue, ward.RepairsAwaitingAcceptance));
        Assert.Equal(["2026-01:1/1", "2026-10:1/1", "2026-11:2/1", "2026-12:1/0"], Busy(ward));
        var wardMedical = await GetAsync(EquipmentGroup.Medical);
        Assert.Equal(1, wardMedical.Assets);
        Assert.Equal((1, 0, 0), (wardMedical.RepairsOpen, wardMedical.RepairsOverdue, wardMedical.RepairsAwaitingAcceptance));
        Assert.Equal(["2026-10:1/1", "2026-12:1/0"], Busy(wardMedical));
    }

    [Fact]
    public async Task MaintenanceAfterGeneratingDueOrders_InspectionSummaryAndAttentionByDueDate_ByGroupAndDepartmentScope()
    {
        var pc = AddAsset("PC-01", _pc, _ward);
        var xray = AddAsset("XQ-01", _xray, _imaging);
        var monitor = AddAsset("MON-01", _monitor, _ward);
        var monitor2 = AddAsset("MON-02", _monitor, _imaging);
        var old = AddAsset("MON-CU", _monitor, _ward);

        // Kế hoạch bảo trì máy tính đến kỳ hôm nay: xem dashboard thì sinh phiếu (chưa quá hạn). Phiếu monitor đã quá hạn; phiếu bỏ qua
        // hôm nay không tính.
        _ctx.Store.MaintenancePlans.Add(MaintenancePlan.Create(
            new MaintenancePlanDetails("Bảo trì máy tính hằng quý (giả lập)", _pc.Id, null, 3, new DateOnly(2026, 12, 1), null, 7, ["Vệ sinh"], true),
            _ctx.Clock.UtcNow));
        var monitorPlan = MaintenancePlan.Create(
            new MaintenancePlanDetails("Bảo trì monitor (giả lập)", _monitor.Id, null, 6, new DateOnly(2026, 5, 20), null, 7, ["Kiểm tra"], false),
            _ctx.Clock.UtcNow);
        _ctx.Store.MaintenancePlans.Add(monitorPlan);
        _ctx.Store.MaintenanceOrders.Add(MaintenanceOrder.Generate("BT-2026-000900", monitorPlan, monitor, new DateOnly(2026, 11, 20), _ctx.Clock.UtcNow));
        var skipped = MaintenanceOrder.Generate("BT-2026-000901", monitorPlan, monitor2, new DateOnly(2026, 12, 1), _ctx.Clock.UtcNow);
        skipped.Skip("Máy đang gửi hãng (giả lập)", _technician, new DateOnly(2026, 12, 1), _ctx.Clock.UtcNow);
        _ctx.Store.MaintenanceOrders.Add(skipped);

        // Lịch kiểm định: hết hạn, không đạt, đến hạn (7 ngày), gần hạn (30 ngày), còn hạn, tạm ngưng, của thiết bị đã thanh lý. MON-02
        // chưa lập lịch hiệu chuẩn mà loại monitor cần (quyết định 82); lịch tạm ngưng vẫn tính là đã lập.
        Schedule(xray, InspectionKind.Verification, new DateOnly(2026, 11, 25));
        Schedule(xray, InspectionKind.Calibration, new DateOnly(2026, 12, 5));
        Schedule(monitor, InspectionKind.Calibration, new DateOnly(2026, 12, 20));
        Schedule(monitor2, InspectionKind.Verification, new DateOnly(2026, 12, 10)).Record(
            new InspectionRecordDetails(new DateOnly(2026, 11, 28), InspectionResult.Fail, null, "Trung tâm kiểm định (giả lập)", null, null),
            _technician,
            new DateOnly(2026, 12, 1),
            _ctx.Clock.UtcNow);
        Schedule(monitor, InspectionKind.Verification, new DateOnly(2027, 6, 1));
        Schedule(xray, InspectionKind.RadiationSafety, new DateOnly(2026, 12, 5)).Update(12, new DateOnly(2026, 12, 5), false, null, _ctx.Clock.UtcNow);
        Schedule(old, InspectionKind.Verification, new DateOnly(2026, 10, 1));
        old.SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);

        ActAsManager();
        var all = await GetAsync();
        var generated = Assert.Single(_ctx.Store.MaintenanceOrders, o => o.AssetId == pc.Id);
        Assert.Equal(new DateOnly(2026, 12, 1), generated.DueDate);
        Assert.Equal((2, 1), (all.MaintenanceOpen, all.MaintenanceOverdue));
        Assert.Equal(new InspectionSummaryDto(1, 1, 1, 1, 1, 5, 30, 7), all.Inspections);
        Assert.Equal(
            ["XQ-01:Verification:Overdue:-6", "MON-02:Verification:Failed:-3", "XQ-01:Calibration:Due:4", "MON-01:Calibration:DueSoon:19"],
            all.InspectionAttention.Select(i => $"{i.AssetCode}:{i.Kind}:{i.State}:{i.DaysLeft}"));
        Assert.Equal(("Khoa Chẩn đoán hình ảnh", "Máy X-quang", EquipmentGroup.Medical), (all.InspectionAttention[0].DepartmentName, all.InspectionAttention[0].TypeName, all.InspectionAttention[0].Group));

        var it = await GetAsync(EquipmentGroup.It);
        Assert.Equal((1, 0), (it.MaintenanceOpen, it.MaintenanceOverdue));
        Assert.Equal(new InspectionSummaryDto(0, 0, 0, 0, 0, 0, 30, 7), it.Inspections);
        Assert.Empty(it.InspectionAttention);
        var medical = await GetAsync(EquipmentGroup.Medical);
        Assert.Equal((1, 1), (medical.MaintenanceOpen, medical.MaintenanceOverdue));
        Assert.Equal(4, medical.InspectionAttention.Count);
        Assert.Equal(1, medical.Inspections.Missing);

        // Tham số nhắc 10 ngày: lịch hạn 20/12 chưa vào diện gần hạn; báo đến hạn 0 ngày: lịch hạn 05/12 chỉ là gần hạn.
        var settings = _ctx.CreateEquipmentSettingsService();
        Ok(await settings.UpdateAsync(new EquipmentSettingsRequest(null, null, null, null, null, null, null, null, null, null, null, null, null, null, InspectionWarnDays: 10), CancellationToken.None));
        Assert.Equal(new InspectionSummaryDto(1, 1, 0, 1, 1, 5, 10, 7), (await GetAsync()).Inspections);
        Ok(await settings.UpdateAsync(new EquipmentSettingsRequest(null, null, null, null, null, null, null, null, null, null, null, null, null, null, InspectionDueDays: 0), CancellationToken.None));
        Assert.Equal(new InspectionSummaryDto(1, 0, 1, 1, 1, 5, 10, 0), (await GetAsync()).Inspections);

        // Khoa Nội: lịch, phiếu bảo trì của thiết bị khoa mình (MON-02 thiếu lịch ở khoa khác).
        ActAsNurse();
        var ward = await GetAsync();
        Assert.Equal((2, 1), (ward.MaintenanceOpen, ward.MaintenanceOverdue));
        Assert.Equal(new InspectionSummaryDto(0, 0, 0, 0, 0, 2, 10, 0), ward.Inspections);
        Assert.Empty(ward.InspectionAttention);
    }

    [Fact]
    public async Task Lists_TopTenTypesAndDepartments_EightEarliestInspections_ForbiddenWithoutEquipmentPermission_UnknownGroupIsAll()
    {
        for (var i = 1; i <= 11; i++)
        {
            var department = Department.Create($"K{i + 10}", $"Khoa {i:00} (giả lập)");
            _ctx.Store.Departments.Add(department);
            var type = EquipmentType.Create($"T{i:00}", $"Loại {i:00}", hasStorage: false, 8, _ctx.Clock.UtcNow, EquipmentGroup.Medical);
            _ctx.Store.EquipmentTypes.Add(type);
            var asset = AddAsset($"TB-{i:00}", type, department);
            Schedule(asset, InspectionKind.Verification, new DateOnly(2026, 11, 20).AddDays(-i));
        }

        ActAsManager();
        var dashboard = await GetAsync();
        Assert.Equal(11, dashboard.Assets);
        Assert.Equal([.. Enumerable.Range(1, 10).Select(i => $"Loại {i:00}")], dashboard.ByType.Select(t => t.Label));
        Assert.Equal([.. Enumerable.Range(1, 10).Select(i => $"Khoa {i:00} (giả lập)")], dashboard.ByDepartment.Select(d => d.Label));
        Assert.Equal(11, dashboard.Inspections.Overdue);
        Assert.Equal([.. Enumerable.Range(4, 8).Reverse().Select(i => $"TB-{i:00}")], dashboard.InspectionAttention.Select(i => i.AssetCode));

        Assert.Equal(11, (await GetAsync((EquipmentGroup)9)).Assets);
        Assert.Null((await GetAsync((EquipmentGroup)9)).Group);

        ActAs("ketoan", _ward.Id);
        var forbidden = await _ctx.CreateEquipmentDashboardService().GetAsync(null, CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, forbidden.Error!.Type);
    }
}
