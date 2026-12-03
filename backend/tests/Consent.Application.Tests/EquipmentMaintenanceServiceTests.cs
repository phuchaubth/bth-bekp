using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c): sinh phiếu cho thiết bị đang sử dụng của loại trong kế hoạch, trước hạn
/// theo số ngày sinh trước, không trùng (BR-PM-01); kỳ sau tính từ hạn và ngày làm kỳ trước; hoàn thành lập phiếu sửa chữa cho mục
/// không đạt; bỏ qua có lý do; phạm vi khoa, quyền; tỷ lệ tuân thủ. Giờ bệnh viện: 01/12/2026 là thứ Ba. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentMaintenanceServiceTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _surgery = Department.Create("K02", "Khoa Ngoại tổng hợp");
    private readonly EquipmentType _pc;
    private readonly EquipmentType _printer;

    public EquipmentMaintenanceServiceTests()
    {
        _ctx.Clock.UtcNow = Local(2026, 12, 1);
        _ctx.Store.Departments.AddRange([_ward, _surgery]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _printer = EquipmentType.Create("MIN", "Máy in", hasStorage: false, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.AddRange([_pc, _printer]);
    }

    private static DateTimeOffset Local(int year, int month, int day) => new(year, month, day, 9, 0, 0, Vn);

    private static DateOnly Day(int year, int month, int day) => new(year, month, day);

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

    private void ActAsIt() => ActAs("cntt", null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsTechnician() => ActAs("kythuat", null, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsNurse() => ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);

    private Asset AddAsset(string code, EquipmentType type, Department? department, AssetStatus status = AssetStatus.InUse)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", type.Id, null, null, null, department?.Id, null, null, null, null, 0, null, null, null, null),
            status,
            AssetConfiguration.Empty,
            _ctx.Clock.UtcNow);
        _ctx.Store.Assets.Add(asset);
        return asset;
    }

    private async Task<MaintenancePlanDto> CreatePlanAsync(
        DateOnly start, int interval = 1, EquipmentType? type = null, Department? department = null, int lead = 7, DateOnly? end = null)
    {
        ActAsIt();
        var result = await _ctx.CreateEquipmentMaintenanceService().CreatePlanAsync(
            new SaveMaintenancePlanRequest("Vệ sinh máy tính hằng tháng", (type ?? _pc).Id, department?.Id, interval, start, end, lead,
                ["Vệ sinh bụi, quạt", "Quét virus"], true),
            CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    private async Task<IReadOnlyList<MaintenanceListItemDto>> ListAsync(MaintenanceView view = MaintenanceView.Open)
    {
        var result = await _ctx.CreateEquipmentMaintenanceService().ListAsync(new MaintenanceListQuery(null, view, PageSize: 100), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value.Items;
    }

    private async Task<MaintenanceOrderDto> CompleteAsync(Guid orderId, MaintenanceItemResult second = MaintenanceItemResult.Pass, bool createRepair = false)
    {
        var result = await _ctx.CreateEquipmentMaintenanceService().CompleteAsync(
            orderId,
            new CompleteMaintenanceRequest(
                [new MaintenanceItemRequest(MaintenanceItemResult.Pass, null), new MaintenanceItemRequest(second, second == MaintenanceItemResult.Fail ? "Có mã độc" : null)],
                null,
                0.5m,
                createRepair),
            CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    [Fact]
    public async Task Generates_ForInUseAssetsOfThePlanType_WithinLeadDays_OnlyOnce()
    {
        var wardPc = AddAsset("PC-NOI-01", _pc, _ward);
        var surgeryPc = AddAsset("PC-NGOAI-01", _pc, _surgery);
        AddAsset("PC-KHO-01", _pc, null, AssetStatus.InStock);
        AddAsset("PC-NOI-02", _pc, _ward, AssetStatus.Broken);
        AddAsset("MIN-NOI-01", _printer, _ward);
        var plan = await CreatePlanAsync(Day(2026, 12, 5));
        await CreatePlanAsync(Day(2026, 12, 5), type: _printer, department: _surgery);

        Assert.Equal((2, 0), (plan.AssetCount, plan.OpenOrders));
        ActAsTechnician();
        var orders = await ListAsync();
        Assert.Equal(
            [("BT-2026-000001", "PC-NGOAI-01", Day(2026, 12, 5)), ("BT-2026-000002", "PC-NOI-01", Day(2026, 12, 5))],
            orders.Select(o => (o.Number, o.AssetCode, o.DueDate)).OrderBy(o => o.Number, StringComparer.Ordinal));
        Assert.Equal([surgeryPc.Id, wardPc.Id], orders.Select(o => o.AssetId));
        Assert.Equal(2, (await ListAsync()).Count);
        Assert.Equal(2, _ctx.Store.MaintenanceOrders.Count);
        var detail = await _ctx.CreateEquipmentMaintenanceService().GetAsync(orders[0].Id, CancellationToken.None);
        Assert.Equal(["Vệ sinh bụi, quạt", "Quét virus"], detail.Value.Items.Select(i => i.Text));
        Assert.Equal(new MaintenanceActionsDto(true, true), detail.Value.Actions);
        ActAsIt();
        Assert.Equal(2, (await _ctx.CreateEquipmentMaintenanceService().ListPlansAsync(CancellationToken.None)).Value.Single(p => p.Id == plan.Id).OpenOrders);
    }

    [Fact]
    public async Task NextPeriod_FollowsDueAndCompletionDate_WithoutPilingUpLateOrders()
    {
        AddAsset("PC-NOI-01", _pc, _ward);
        await CreatePlanAsync(Day(2026, 12, 20));

        ActAsTechnician();
        Assert.Empty(await ListAsync());
        _ctx.Clock.UtcNow = Local(2026, 12, 13);
        var first = Assert.Single(await ListAsync());
        Assert.Equal(Day(2026, 12, 20), first.DueDate);

        // Làm sớm (trong khoảng sinh trước): kỳ sau là 20/01, chưa sinh cho tới 13/01.
        await CompleteAsync(first.Id);
        Assert.Empty(await ListAsync());
        _ctx.Clock.UtcNow = Local(2027, 1, 13);
        var second = Assert.Single(await ListAsync());
        Assert.Equal(Day(2027, 1, 20), second.DueDate);

        // Làm trễ ba tuần: không sinh dồn kỳ 20/02 đã qua mà là kỳ kế tiếp sau ngày làm.
        _ctx.Clock.UtcNow = Local(2027, 2, 25);
        Assert.True(Assert.Single(await ListAsync(MaintenanceView.Overdue)).Overdue);
        await CompleteAsync(second.Id);
        Assert.Empty(await ListAsync());
        _ctx.Clock.UtcNow = Local(2027, 3, 13);
        Assert.Equal(Day(2027, 3, 20), Assert.Single(await ListAsync()).DueDate);
        Assert.Equal(3, _ctx.Store.MaintenanceOrders.Count);
    }

    [Fact]
    public async Task InactivePlan_OrEndedPlan_GeneratesNothing()
    {
        AddAsset("PC-NOI-01", _pc, _ward);
        var plan = await CreatePlanAsync(Day(2026, 12, 5), end: Day(2026, 12, 4).AddMonths(1));
        ActAsIt();
        var update = await _ctx.CreateEquipmentMaintenanceService().UpdatePlanAsync(
            plan.Id,
            new SaveMaintenancePlanRequest(plan.Name, _pc.Id, null, 1, Day(2026, 12, 5), null, 7, ["Vệ sinh"], IsActive: false),
            CancellationToken.None);
        Assert.False(update.Value.IsActive);
        Assert.Empty(await ListAsync());

        await _ctx.CreateEquipmentMaintenanceService().UpdatePlanAsync(
            plan.Id,
            new SaveMaintenancePlanRequest(plan.Name, _pc.Id, null, 1, Day(2026, 11, 5), Day(2026, 11, 30), 7, ["Vệ sinh"], IsActive: true),
            CancellationToken.None);
        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task Complete_WithFailedItem_CreatesRepairTicket_OrLinksTheOpenOne()
    {
        var wardPc = AddAsset("PC-NOI-01", _pc, _ward);
        var surgeryPc = AddAsset("PC-NGOAI-01", _pc, _surgery);
        await CreatePlanAsync(Day(2026, 12, 5));
        ActAsTechnician();
        var orders = await ListAsync();

        var done = await CompleteAsync(orders.Single(o => o.AssetId == wardPc.Id).Id, MaintenanceItemResult.Fail, createRepair: true);

        var ticket = Assert.Single(_ctx.Store.RepairTickets);
        Assert.Equal((ticket.Id, ticket.Number), (done.RepairTicketId!.Value, done.RepairTicketNumber));
        Assert.Equal(AssetStatus.UnderRepair, wardPc.Status);
        Assert.Contains("mục không đạt: Quét virus (Có mã độc)", ticket.Description, StringComparison.Ordinal);
        Assert.Equal(RepairPriority.Medium, ticket.Priority);
        Assert.Contains(_ctx.Store.AssetEvents, e => e.Kind == AssetEventKind.Maintenance && e.AssetId == wardPc.Id
            && e.Description.Contains("1/2 mục không đạt: Quét virus", StringComparison.Ordinal));

        // Thiết bị đã có phiếu sửa chữa chưa xong: gắn phiếu đó, không báo hỏng thêm.
        ActAs("dieuduong-ngoai", _surgery.Id, Permissions.EquipmentReport);
        var reported = await _ctx.CreateRepairService().ReportAsync(new ReportRepairRequest(surgeryPc.Id, "Máy chạy chậm (giả lập)", null, null), CancellationToken.None);
        ActAsTechnician();
        var linked = await CompleteAsync(orders.Single(o => o.AssetId == surgeryPc.Id).Id, MaintenanceItemResult.Fail, createRepair: true);
        Assert.Equal(reported.Value.Number, linked.RepairTicketNumber);
        Assert.Equal(2, _ctx.Store.RepairTickets.Count);
    }

    [Fact]
    public async Task Complete_WithoutRepair_KeepsAssetInUse_AndRejectsMissingResults()
    {
        var asset = AddAsset("PC-NOI-01", _pc, _ward);
        await CreatePlanAsync(Day(2026, 12, 5));
        ActAsTechnician();
        var order = Assert.Single(await ListAsync());

        var missing = await _ctx.CreateEquipmentMaintenanceService().CompleteAsync(
            order.Id, new CompleteMaintenanceRequest([new MaintenanceItemRequest(MaintenanceItemResult.Pass, null)], null, null, null),
            CancellationToken.None);
        Assert.Contains("items", missing.Error!.FieldErrors!.Keys);

        var done = await CompleteAsync(order.Id, MaintenanceItemResult.Fail);
        Assert.Equal((MaintenanceStatus.Done, true, (string?)null), (done.Status, done.OnTime, done.RepairTicketNumber));
        Assert.Equal(AssetStatus.InUse, asset.Status);
        Assert.Empty(_ctx.Store.RepairTickets);
        Assert.Equal(ErrorType.BusinessRule, (await _ctx.CreateEquipmentMaintenanceService().SkipAsync(order.Id, new("Lỡ tay"), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Skip_NeedsReason()
    {
        var asset = AddAsset("PC-NOI-01", _pc, _ward);
        await CreatePlanAsync(Day(2026, 12, 5));
        ActAsTechnician();
        var order = Assert.Single(await ListAsync());

        Assert.Contains("reason", (await _ctx.CreateEquipmentMaintenanceService().SkipAsync(order.Id, new(" "), CancellationToken.None)).Error!.FieldErrors!.Keys);
        var skipped = await _ctx.CreateEquipmentMaintenanceService().SkipAsync(order.Id, new("Máy mang đi sửa ở hãng"), CancellationToken.None);

        Assert.Equal((MaintenanceStatus.Skipped, "Máy mang đi sửa ở hãng"), (skipped.Value.Status, skipped.Value.SkipReason));
        Assert.Contains(_ctx.Store.AssetEvents, e => e.AssetId == asset.Id && e.Description.StartsWith("Bỏ qua kỳ bảo trì", StringComparison.Ordinal));
        Assert.Equal([order.Id], (await ListAsync(MaintenanceView.Closed)).Select(o => o.Id));
    }

    [Fact]
    public async Task DepartmentsSeeTheirOrders_OnlyTechniciansWork_OnlyItPlans()
    {
        AddAsset("PC-NOI-01", _pc, _ward);
        AddAsset("PC-NGOAI-01", _pc, _surgery);
        await CreatePlanAsync(Day(2026, 12, 5));
        ActAsTechnician();
        var all = await ListAsync();
        var surgeryOrder = all.Single(o => o.AssetCode == "PC-NGOAI-01");

        ActAsNurse();
        var mine = await ListAsync();
        Assert.Equal(["PC-NOI-01"], mine.Select(o => o.AssetCode));
        var service = _ctx.CreateEquipmentMaintenanceService();
        Assert.Equal(ErrorType.Forbidden, (await service.GetAsync(surgeryOrder.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(new MaintenanceActionsDto(false, false), (await service.GetAsync(mine[0].Id, CancellationToken.None)).Value.Actions);
        Assert.Equal(ErrorType.Forbidden, (await service.SkipAsync(mine[0].Id, new("Không"), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.ListPlansAsync(CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.ListAsync(new MaintenanceListQuery(null, DepartmentId: _surgery.Id), CancellationToken.None)).Error!.Type);

        ActAsTechnician();
        var request = new SaveMaintenancePlanRequest("Kế hoạch", _pc.Id, null, 1, Day(2027, 1, 1), null, 7, ["Vệ sinh"], true);
        Assert.Equal(ErrorType.Forbidden, (await service.CreatePlanAsync(request, CancellationToken.None)).Error!.Type);
        ActAsIt();
        Assert.Contains("typeId", (await service.CreatePlanAsync(request with { TypeId = Guid.NewGuid() }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("departmentId", (await service.CreatePlanAsync(request with { DepartmentId = Guid.NewGuid() }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("items", (await service.CreatePlanAsync(request with { Items = [" "] }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("intervalMonths", (await service.CreatePlanAsync(request with { IntervalMonths = 0 }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("name", (await service.CreatePlanAsync(request with { Name = null }, CancellationToken.None)).Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Summary_ComplianceRate_AndOverdueByDepartment()
    {
        AddAsset("PC-NOI-01", _pc, _ward);
        AddAsset("PC-NGOAI-01", _pc, _surgery);
        await CreatePlanAsync(Day(2026, 12, 5));
        ActAsTechnician();
        var orders = await ListAsync();
        _ctx.Clock.UtcNow = Local(2026, 12, 4);
        await CompleteAsync(orders.Single(o => o.AssetCode == "PC-NOI-01").Id, MaintenanceItemResult.Fail);
        _ctx.Clock.UtcNow = Local(2026, 12, 10);

        var summary = (await _ctx.CreateEquipmentMaintenanceService().SummaryAsync(null, null, CancellationToken.None)).Value;

        Assert.Equal((Day(2026, 9, 12), Day(2026, 12, 10)), (summary.From, summary.To));
        Assert.Equal((1, 1, 2, 1, (double?)50.0, 1, 0, 1), (summary.Open, summary.Overdue, summary.Due, summary.DoneOnTime, summary.ComplianceRate, summary.Done, summary.Skipped, summary.FailedItems));
        Assert.Equal([("Khoa Ngoại tổng hợp", 1)], summary.OverdueByDepartment.Select(c => (c.Label, c.Count)));
        Assert.Contains("from", (await _ctx.CreateEquipmentMaintenanceService().SummaryAsync(Day(2026, 12, 10), Day(2026, 12, 1), CancellationToken.None)).Error!.FieldErrors!.Keys);
    }
}
