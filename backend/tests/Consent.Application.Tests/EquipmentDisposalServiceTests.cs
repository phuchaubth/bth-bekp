using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Thanh lý thiết bị CNTT (quyết định 70, phần 70d; QĐ-03): Phòng CNTT lập hồ sơ, chặn tài sản đang sửa, đang điều chuyển, đang kiểm kê;
/// kỹ thuật viên ghi nhận tháo ổ; lãnh đạo duyệt hoặc không duyệt; ghi giảm bỏ qua phiếu bảo trì chưa làm, ghi lý lịch; ổ thu hồi; quyền.
/// Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentDisposalServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly EquipmentType _pcType;
    private readonly EquipmentType _printerType;
    private readonly Asset _pc;
    private readonly Asset _printer;
    private readonly Asset _laptop;

    public EquipmentDisposalServiceTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(7));
        _ctx.Store.Departments.Add(_ward);
        _pcType = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _printerType = EquipmentType.Create("MIN", "Máy in", hasStorage: false, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.AddRange([_pcType, _printerType]);
        _pc = AddAsset("PC-NOI-01", _pcType, _ward, AssetStatus.Broken);
        _printer = AddAsset("MIN-NOI-01", _printerType, _ward, AssetStatus.InUse);
        _laptop = AddAsset("LAP-KHO-01", _pcType, null, AssetStatus.InStock);
    }

    private Asset AddAsset(string code, EquipmentType type, Department? department, AssetStatus status)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", type.Id, null, null, null, department?.Id, null, null, null, null, 8_000_000, null, null, null, null),
            status,
            AssetConfiguration.Empty,
            _ctx.Clock.UtcNow);
        _ctx.Store.Assets.Add(asset);
        return asset;
    }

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

    private void ActAsDirector() => ActAs("lanhdao", null, Permissions.EquipmentDirector);

    private static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    private async Task<DisposalDto> CreateAsync(params Guid[] assets)
    {
        ActAsIt();
        return Ok(await _ctx.CreateDisposalService().CreateAsync(new CreateDisposalRequest(assets, "Hỏng nặng, hết khấu hao (giả lập)"), CancellationToken.None));
    }

    private static RecordDiskRequest Disk(DiskHandling handling = DiskHandling.Stored) =>
        new("WD-0001", "Kỹ thuật viên (giả lập)", new DateOnly(2026, 12, 2), null, handling, null, null);

    [Fact]
    public async Task FullFlow_DiskRecorded_DirectorApproves_ItWritesOff()
    {
        var plan = MaintenancePlan.Create(
            new MaintenancePlanDetails("Bảo trì máy in hằng quý (giả lập)", _printerType.Id, null, 3, new DateOnly(2026, 11, 1), null, 7, ["Vệ sinh"], true),
            _ctx.Clock.UtcNow);
        _ctx.Store.MaintenancePlans.Add(plan);
        var order = MaintenanceOrder.Generate("BT-2026-000001", plan, _printer, new DateOnly(2026, 12, 5), _ctx.Clock.UtcNow);
        _ctx.Store.MaintenanceOrders.Add(order);

        var created = await CreateAsync(_pc.Id, _printer.Id);
        Assert.Equal(("TL-2026-000001", DisposalStatus.PendingApproval, 1), (created.Number, created.Status, created.MissingDisks));
        Assert.Equal((AssetStatus.PendingDisposal, AssetStatus.PendingDisposal), (_pc.Status, _printer.Status));
        Assert.Equal(new DisposalActionsDto(true, false, true, false), created.Actions);
        Assert.Equal(2, _ctx.Store.AssetEvents.Count(e => e.Kind == AssetEventKind.Disposal));

        ActAsTechnician();
        var noStorage = await _ctx.CreateDisposalService().RecordDiskAsync(created.Id, _printer.Id, Disk(), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, noStorage.Error!.Type);
        var missingSerial = await _ctx.CreateDisposalService().RecordDiskAsync(created.Id, _pc.Id, Disk() with { Serial = null }, CancellationToken.None);
        Assert.Equal("serial", missingSerial.Error!.FieldErrors!.Keys.Single());
        var recorded = Ok(await _ctx.CreateDisposalService().RecordDiskAsync(created.Id, _pc.Id, Disk(), CancellationToken.None));
        Assert.Equal(0, recorded.MissingDisks);
        Assert.Equal(("WD-0001", "Kho Phòng CNTT"), (recorded.Items.Single(i => i.AssetId == _pc.Id).DiskSerial, recorded.Items.Single(i => i.AssetId == _pc.Id).DiskStoragePlace));
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateDisposalService().ApproveAsync(created.Id, new ApproveDisposalRequest("12/QĐ-BV", new DateOnly(2026, 12, 5)), CancellationToken.None)).Error!.Type);

        ActAsDirector();
        Assert.True(Ok(await _ctx.CreateDisposalService().GetAsync(created.Id, CancellationToken.None)).Actions.Decide);
        var noDecision = await _ctx.CreateDisposalService().ApproveAsync(created.Id, new ApproveDisposalRequest(null, new DateOnly(2026, 12, 5)), CancellationToken.None);
        Assert.Equal("decisionNumber", noDecision.Error!.FieldErrors!.Keys.Single());
        var approved = Ok(await _ctx.CreateDisposalService().ApproveAsync(created.Id, new ApproveDisposalRequest("12/QĐ-BV", new DateOnly(2026, 12, 5)), CancellationToken.None));
        Assert.Equal((DisposalStatus.Approved, "12/QĐ-BV"), (approved.Status, approved.DecisionNumber));

        ActAsIt();
        var noMethod = await _ctx.CreateDisposalService().CompleteAsync(created.Id, new CompleteDisposalRequest(null, new DateOnly(2026, 12, 10), null, null, null), CancellationToken.None);
        Assert.Equal("method", noMethod.Error!.FieldErrors!.Keys.Single());
        var done = Ok(await _ctx.CreateDisposalService().CompleteAsync(
            created.Id, new CompleteDisposalRequest(DisposalMethod.Destruction, new DateOnly(2026, 12, 10), "Đơn vị tiêu hủy (giả lập)", null, null), CancellationToken.None));

        Assert.Equal((DisposalStatus.Completed, 0m), (done.Status, done.Proceeds));
        Assert.Equal((AssetStatus.Disposed, AssetStatus.Disposed), (_pc.Status, _printer.Status));
        Assert.Equal((MaintenanceStatus.Skipped, "Thiết bị đã thanh lý (hồ sơ TL-2026-000001)."), (order.Status, order.SkipReason));
        Assert.Equal(
            "Thanh lý, ghi giảm (hồ sơ TL-2026-000001, quyết định số 12/QĐ-BV): tiêu hủy ngày 10/12/2026, Đơn vị tiêu hủy (giả lập).",
            _ctx.Store.AssetEvents.Last(e => e.AssetId == _pc.Id).Description);
        Assert.Equal(new DisposalActionsDto(true, false, false, false), done.Actions);

        var disks = Ok(await _ctx.CreateDisposalService().ListDisksAsync(storedOnly: true, CancellationToken.None));
        Assert.Equal(("PC-NOI-01", "WD-0001", DisposalStatus.Completed), (disks.Single().AssetCode, disks.Single().Serial, disks.Single().DisposalStatus));
        ActAsTechnician();
        Ok(await _ctx.CreateDisposalService().RecordDiskAsync(
            created.Id, _pc.Id, Disk(DiskHandling.Destroyed) with { DestroyedOn = new DateOnly(2026, 12, 20), DestructionMinutes = "BB-02/2026" }, CancellationToken.None));
        Assert.Empty(Ok(await _ctx.CreateDisposalService().ListDisksAsync(storedOnly: true, CancellationToken.None)));
        Assert.Single(Ok(await _ctx.CreateDisposalService().ListDisksAsync(storedOnly: false, CancellationToken.None)));
    }

    [Fact]
    public async Task Complete_BlockedUntilDisksRecorded_RejectRestoresStatuses()
    {
        var created = await CreateAsync(_pc.Id, _laptop.Id);
        ActAsDirector();
        Ok(await _ctx.CreateDisposalService().ApproveAsync(created.Id, new ApproveDisposalRequest("12/QĐ-BV", new DateOnly(2026, 12, 5)), CancellationToken.None));
        ActAsIt();
        var blocked = await _ctx.CreateDisposalService().CompleteAsync(
            created.Id, new CompleteDisposalRequest(DisposalMethod.Sale, new DateOnly(2026, 12, 10), null, 500_000, null), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, blocked.Error!.Type);
        Assert.Contains("LAP-KHO-01, PC-NOI-01", blocked.Error.Message, StringComparison.Ordinal);
        var cancelled = Ok(await _ctx.CreateDisposalService().CancelAsync(created.Id, new DisposalReasonRequest("Chờ đợt thanh lý sau"), CancellationToken.None));
        Assert.Equal(DisposalStatus.Cancelled, cancelled.Status);
        Assert.Equal((AssetStatus.Broken, AssetStatus.InStock), (_pc.Status, _laptop.Status));
        Assert.Contains(_ctx.Store.AssetEvents, e => e.AssetId == _laptop.Id && e.Description.EndsWith("tài sản về trạng thái trong kho.", StringComparison.Ordinal));

        var again = await CreateAsync(_pc.Id);
        ActAsDirector();
        var noReason = await _ctx.CreateDisposalService().RejectAsync(again.Id, new DisposalReasonRequest(" "), CancellationToken.None);
        Assert.Equal("reason", noReason.Error!.FieldErrors!.Keys.Single());
        var rejected = Ok(await _ctx.CreateDisposalService().RejectAsync(again.Id, new DisposalReasonRequest("Còn sửa được"), CancellationToken.None));
        Assert.Equal((DisposalStatus.Rejected, "Còn sửa được"), (rejected.Status, rejected.CloseReason));
        Assert.Equal(AssetStatus.Broken, _pc.Status);
    }

    [Fact]
    public async Task Create_BlocksOpenRepairTransferOrInventory_AndPermissions()
    {
        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateDisposalService().CreateAsync(new CreateDisposalRequest([_pc.Id], "Lý do"), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateDisposalService().ListAsync(new DisposalListQuery(), CancellationToken.None)).Error!.Type);
        ActAsTechnician();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateDisposalService().CreateAsync(new CreateDisposalRequest([_pc.Id], "Lý do"), CancellationToken.None)).Error!.Type);

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var report = await _ctx.CreateRepairService().ReportAsync(new ReportRepairRequest(_printer.Id, "Kẹt giấy (giả lập)", RepairPriority.Low, null), CancellationToken.None);
        Assert.True(report.IsSuccess);
        ActAsIt();
        var service = _ctx.CreateDisposalService();
        var repairing = await service.CreateAsync(new CreateDisposalRequest([_printer.Id], "Lý do"), CancellationToken.None);
        Assert.Equal(("equipment.repair_open", ErrorType.BusinessRule), (repairing.Error!.Code, repairing.Error.Type));
        Assert.StartsWith("Tài sản MIN-NOI-01 đang có phiếu sửa chữa chưa xong (SC-", repairing.Error.Message, StringComparison.Ordinal);

        Ok(await _ctx.CreateTransferService().CreateAsync(new CreateTransferRequest([_laptop.Id], _ward.Id, null, null, null, "Cấp máy (giả lập)", null), CancellationToken.None));
        var moving = await service.CreateAsync(new CreateDisposalRequest([_laptop.Id], "Lý do"), CancellationToken.None);
        Assert.Equal("equipment.transfer_busy", moving.Error!.Code);

        Ok(await _ctx.CreateInventoryService().OpenAsync(new OpenInventoryRequest("Kiểm kê khoa Nội (giả lập)", [_ward.Id], null, null), CancellationToken.None));
        var counting = await service.CreateAsync(new CreateDisposalRequest([_pc.Id], "Lý do"), CancellationToken.None);
        Assert.Equal("equipment.inventory_open", counting.Error!.Code);
        Assert.Equal("assetIds", (await service.CreateAsync(new CreateDisposalRequest([], "Lý do"), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("assetIds", (await service.CreateAsync(new CreateDisposalRequest([Guid.NewGuid()], "Lý do"), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Empty(_ctx.Store.Disposals);
    }

    [Fact]
    public async Task List_ViewsAndSearch()
    {
        var first = await CreateAsync(_pc.Id);
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var second = await CreateAsync(_laptop.Id);
        Ok(await _ctx.CreateDisposalService().CancelAsync(second.Id, new DisposalReasonRequest("Nhầm"), CancellationToken.None));

        var service = _ctx.CreateDisposalService();
        Assert.Equal([first.Id], Ok(await service.ListAsync(new DisposalListQuery(), CancellationToken.None)).Items.Select(d => d.Id));
        Assert.Equal([second.Id], Ok(await service.ListAsync(new DisposalListQuery(DisposalView.Closed), CancellationToken.None)).Items.Select(d => d.Id));
        Assert.Equal([second.Id, first.Id], Ok(await service.ListAsync(new DisposalListQuery(DisposalView.All), CancellationToken.None)).Items.Select(d => d.Id));
        var found = Ok(await service.ListAsync(new DisposalListQuery(DisposalView.All, "lap-kho"), CancellationToken.None)).Items.Single();
        Assert.Equal((second.Id, "LAP-KHO-01", 1), (found.Id, found.AssetSummary, found.MissingDisks));
        Assert.Equal([first.Id], Ok(await service.ListAsync(new DisposalListQuery(DisposalView.All, AssetId: _pc.Id), CancellationToken.None)).Items.Select(d => d.Id));

        ActAsTechnician();
        Assert.Equal(2, Ok(await _ctx.CreateDisposalService().ListAsync(new DisposalListQuery(DisposalView.All), CancellationToken.None)).TotalCount);
    }
}
