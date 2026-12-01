using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Điều chuyển thiết bị CNTT (quyết định 70, phần 70d; QĐ-02): ai lập được phiếu, cấp duyệt theo nơi đi và ngưỡng tham số, "chờ tôi
/// duyệt", chặn tài sản đang trong phiếu khác hoặc đang kiểm kê, hủy, bàn giao ghi lý lịch, phạm vi khoa. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentTransferServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _surgery = Department.Create("K02", "Khoa Ngoại tổng hợp");
    private readonly Department _lab = Department.Create("K03", "Khoa Xét nghiệm");
    private readonly EquipmentType _pc;
    private readonly Asset _wardPc;
    private readonly Asset _wardServer;
    private readonly Asset _surgeryPc;
    private readonly Asset _spare;

    public EquipmentTransferServiceTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(7));
        _ctx.Store.Departments.AddRange([_ward, _surgery, _lab]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.Add(_pc);
        _wardPc = AddAsset("PC-NOI-01", _ward, 12_000_000);
        _wardServer = AddAsset("MC-NOI-01", _ward, 80_000_000);
        _surgeryPc = AddAsset("PC-NGOAI-01", _surgery, 12_000_000);
        _spare = AddAsset("PC-KHO-01", null, 9_000_000, AssetStatus.InStock);
    }

    private Asset AddAsset(string code, Department? department, decimal cost, AssetStatus status = AssetStatus.InUse)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", _pc.Id, null, null, null, department?.Id, "Phòng 1", "Người cũ", null, null, cost, null, null, null, null),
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

    private void ActAsIt(string userName = "cntt") => ActAs(userName, null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsTechnician() => ActAs("kythuat", null, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsWardHead() => ActAs("truongkhoa.noi", _ward.Id, Permissions.EquipmentApprove, Permissions.EquipmentReport);

    private void ActAsDirector() => ActAs("lanhdao", null, Permissions.EquipmentDirector);

    private static CreateTransferRequest Request(IReadOnlyList<Guid> assets, Guid? to, bool? warehouse = null) =>
        new(assets, to, warehouse, "Phòng hành chính", "Điều dưỡng trưởng (giả lập)", "Bổ sung máy cho khoa (giả lập)", new DateOnly(2026, 12, 5));

    private async Task<TransferDto> CreateAsync(IReadOnlyList<Guid> assets, Guid? to, bool? warehouse = null)
    {
        var result = await _ctx.CreateTransferService().CreateAsync(Request(assets, to, warehouse), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    private async Task<TransferDto> ApproveAsync(Guid id)
    {
        var result = await _ctx.CreateTransferService().ApproveAsync(id, new ApproveTransferRequest(null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    private async Task<PagedResult<TransferListItemDto>> ListAsync(TransferView view, string? search = null)
    {
        var result = await _ctx.CreateTransferService().ListAsync(new TransferListQuery(view, search), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    [Fact]
    public async Task HeadCreatesForOwnDepartment_ItApproves_TechnicianHandsOver()
    {
        ActAsWardHead();
        var created = await CreateAsync([_wardPc.Id], _surgery.Id);

        Assert.Equal(("DC-2026-000001", TransferStatus.PendingIt), (created.Number, created.Status));
        Assert.Equal(("Khoa Nội tổng hợp", "Khoa Ngoại tổng hợp"), (created.FromName, created.ToName));
        Assert.Equal([TransferStep.It], created.Steps.Select(s => s.Step));
        Assert.Equal((12_000_000m, 30_000_000m, false), (created.TotalCost, created.DirectorThreshold, created.NeedsDirector));
        Assert.Equal(new TransferActionsDto(false, true, false), created.Actions);

        ActAsIt();
        Assert.Equal([created.Id], (await ListAsync(TransferView.Mine)).Items.Select(t => t.Id));
        var approved = await ApproveAsync(created.Id);
        Assert.Equal(TransferStatus.Approved, approved.Status);
        Assert.Equal(TransferStepState.Approved, Assert.Single(approved.Steps).State);
        Assert.Equal("Người dùng cntt (giả lập)", approved.Steps[0].ActorName);
        Assert.Equal(new TransferActionsDto(false, true, true), approved.Actions);

        ActAsTechnician();
        Assert.Equal([created.Id], (await ListAsync(TransferView.AwaitingHandover)).Items.Select(t => t.Id));
        var done = await _ctx.CreateTransferService().CompleteAsync(
            created.Id, new CompleteTransferRequest([new TransferConditionRequest(_wardPc.Id, "Tốt, đủ chuột phím")], "Giao tận khoa"), CancellationToken.None);

        Assert.True(done.IsSuccess, done.IsSuccess ? null : done.Error!.Message);
        Assert.Equal((TransferStatus.Completed, "Người dùng kythuat (giả lập)"), (done.Value.Status, done.Value.CompletedByName));
        Assert.Equal((_surgery.Id, "Phòng hành chính", "Điều dưỡng trưởng (giả lập)"), (_wardPc.DepartmentId, _wardPc.Location, _wardPc.AssignedTo));
        var assetEvent = Assert.Single(_ctx.Store.AssetEvents, e => e.AssetId == _wardPc.Id);
        Assert.Equal((AssetEventKind.Transfer, created.Id, "DC-2026-000001"), (assetEvent.Kind, assetEvent.ReferenceId, assetEvent.ReferenceNumber));
        Assert.Equal(
            "Điều chuyển từ Khoa Nội tổng hợp sang Khoa Ngoại tổng hợp, vị trí Phòng hành chính, người nhận Điều dưỡng trưởng (giả lập); tình trạng khi giao: Tốt, đủ chuột phím.",
            assetEvent.Description);
        Assert.Empty((await ListAsync(TransferView.Active)).Items);
        Assert.Single((await ListAsync(TransferView.Closed)).Items);
    }

    [Fact]
    public async Task ItCreatesFromDepartment_SourceHeadFirst_AnotherItThenDirectorAboveThreshold()
    {
        ActAsIt();
        var created = await CreateAsync([_wardServer.Id, _wardPc.Id], _lab.Id);
        Assert.Equal(TransferStatus.PendingSourceHead, created.Status);
        Assert.Equal([TransferStep.SourceHead, TransferStep.It, TransferStep.Director], created.Steps.Select(s => s.Step));
        Assert.Equal([TransferStepState.Current, TransferStepState.Waiting, TransferStepState.Waiting], created.Steps.Select(s => s.State));
        Assert.Equal(92_000_000m, created.TotalCost);
        var self = await _ctx.CreateTransferService().ApproveAsync(created.Id, new ApproveTransferRequest(null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, self.Error!.Type);

        ActAs("truongkhoa.ngoai", _surgery.Id, Permissions.EquipmentApprove);
        Assert.Equal("equipment.other_department", (await _ctx.CreateTransferService().GetAsync(created.Id, CancellationToken.None)).Error!.Code);
        Assert.Empty((await ListAsync(TransferView.Mine)).Items);

        ActAsWardHead();
        Assert.Equal(1, (await _ctx.CreateTransferService().CountsAsync(CancellationToken.None)).Value.Mine);
        await ApproveAsync(created.Id);

        ActAsIt();
        var creatorAgain = await _ctx.CreateTransferService().ApproveAsync(created.Id, new ApproveTransferRequest(null), CancellationToken.None);
        Assert.Equal(("equipment.transfer_self", ErrorType.Forbidden), (creatorAgain.Error!.Code, creatorAgain.Error.Type));
        ActAsIt("cntt2");
        var it = await ApproveAsync(created.Id);
        Assert.Equal(TransferStatus.PendingDirector, it.Status);

        ActAsTechnician();
        var early = await _ctx.CreateTransferService().CompleteAsync(created.Id, new CompleteTransferRequest(null, null), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, early.Error!.Type);

        ActAsDirector();
        Assert.Equal([created.Id], (await ListAsync(TransferView.Mine)).Items.Select(t => t.Id));
        var approved = await ApproveAsync(created.Id);
        Assert.Equal(TransferStatus.Approved, approved.Status);
        Assert.All(approved.Steps, s => Assert.Equal(TransferStepState.Approved, s.State));
        Assert.Equal(4, approved.Entries.Count);
    }

    [Fact]
    public async Task Create_OnlyItOrHeadOfSource_AndValidatesDestination()
    {
        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateTransferService().CreateAsync(Request([_wardPc.Id], _surgery.Id), CancellationToken.None)).Error!.Type);

        ActAsWardHead();
        var other = await _ctx.CreateTransferService().CreateAsync(Request([_surgeryPc.Id], _ward.Id), CancellationToken.None);
        Assert.Equal("equipment.other_department", other.Error!.Code);
        var warehouse = await _ctx.CreateTransferService().CreateAsync(Request([_spare.Id], _ward.Id), CancellationToken.None);
        Assert.Equal("equipment.other_department", warehouse.Error!.Code);

        ActAsIt();
        var service = _ctx.CreateTransferService();
        Assert.Equal("assetIds", (await service.CreateAsync(Request([], _surgery.Id), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("assetIds", (await service.CreateAsync(Request([Guid.NewGuid()], _surgery.Id), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("toDepartmentId", (await service.CreateAsync(Request([_wardPc.Id], null), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("toDepartmentId", (await service.CreateAsync(Request([_wardPc.Id], Guid.NewGuid()), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("toDepartmentId", (await service.CreateAsync(Request([_wardPc.Id], _ward.Id), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("assetIds", (await service.CreateAsync(Request([_wardPc.Id, _surgeryPc.Id], _lab.Id), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        Assert.Equal("reason", (await service.CreateAsync(Request([_wardPc.Id], _lab.Id) with { Reason = " " }, CancellationToken.None)).Error!.FieldErrors!.Keys.Single());
        _lab.Deactivate();
        Assert.Equal("toDepartmentId", (await service.CreateAsync(Request([_wardPc.Id], _lab.Id), CancellationToken.None)).Error!.FieldErrors!.Keys.Single());

        var toWarehouse = await CreateAsync([_wardPc.Id], _surgery.Id, warehouse: true);
        Assert.Equal((null, "Kho Phòng CNTT"), (toWarehouse.ToDepartmentId, toWarehouse.ToName));
        Assert.Empty(_ctx.Store.AssetEvents);
    }

    [Fact]
    public async Task Create_BlocksAssetsInAnotherActiveTransfer_OrOpenInventory()
    {
        ActAsIt();
        var first = await CreateAsync([_wardPc.Id], _surgery.Id);
        var busy = await _ctx.CreateTransferService().CreateAsync(Request([_wardPc.Id, _wardServer.Id], _lab.Id), CancellationToken.None);
        Assert.Equal(("equipment.transfer_busy", ErrorType.BusinessRule), (busy.Error!.Code, busy.Error.Type));
        Assert.Equal($"Tài sản PC-NOI-01 đang nằm trong phiếu điều chuyển {first.Number} chưa xong.", busy.Error.Message);

        var cancelled = await _ctx.CreateTransferService().CancelAsync(first.Id, new TransferReasonRequest("Lập nhầm"), CancellationToken.None);
        Assert.Equal(TransferStatus.Cancelled, cancelled.Value.Status);
        await CreateAsync([_wardPc.Id], _surgery.Id);

        var audit = await _ctx.CreateInventoryService().OpenAsync(new OpenInventoryRequest("Kiểm kê khoa Ngoại (giả lập)", [_surgery.Id], null, null), CancellationToken.None);
        Assert.True(audit.IsSuccess);
        var counting = await _ctx.CreateTransferService().CreateAsync(Request([_surgeryPc.Id], _ward.Id), CancellationToken.None);
        Assert.Equal(("equipment.inventory_open", ErrorType.BusinessRule), (counting.Error!.Code, counting.Error.Type));
        Assert.Equal(
            "Tài sản PC-NGOAI-01 thuộc đợt kiểm kê đang mở (Kiểm kê khoa Ngoại (giả lập)): khóa sổ đợt kiểm kê rồi mới điều chuyển.", counting.Error.Message);

        _wardServer.SetStatus(AssetStatus.UnderRepair, _ctx.Clock.UtcNow);
        var repairing = await _ctx.CreateTransferService().CreateAsync(Request([_wardServer.Id], _lab.Id), CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, "Tài sản MC-NOI-01 đang sửa chữa: chỉ điều chuyển về kho Phòng CNTT."), (repairing.Error!.Type, repairing.Error.Message));
        var back = await CreateAsync([_wardServer.Id], null, warehouse: true);
        Assert.Equal(TransferStatus.PendingSourceHead, back.Status);
    }

    [Fact]
    public async Task Complete_BlockedWhileInventoryOpens_AfterApproval()
    {
        ActAsIt();
        var created = await CreateAsync([_spare.Id], _ward.Id);
        ActAsIt("cntt2");
        await ApproveAsync(created.Id);
        ActAsIt();
        var audit = await _ctx.CreateInventoryService().OpenAsync(new OpenInventoryRequest("Kiểm kê kho (giả lập)", null, true, null), CancellationToken.None);
        Assert.True(audit.IsSuccess);

        ActAsTechnician();
        var blocked = await _ctx.CreateTransferService().CompleteAsync(created.Id, new CompleteTransferRequest(null, null), CancellationToken.None);
        Assert.Equal("equipment.inventory_open", blocked.Error!.Code);
        Assert.Null(_spare.DepartmentId);

        ActAsIt();
        Assert.True((await _ctx.CreateInventoryService().CloseAsync(audit.Value.Id, CancellationToken.None)).IsSuccess);
        ActAsTechnician();
        var done = await _ctx.CreateTransferService().CompleteAsync(created.Id, new CompleteTransferRequest(null, null), CancellationToken.None);
        Assert.True(done.IsSuccess, done.IsSuccess ? null : done.Error!.Message);
        Assert.Equal((_ward.Id, AssetStatus.InUse), (_spare.DepartmentId, _spare.Status));
        Assert.Equal("Điều chuyển từ Kho Phòng CNTT sang Khoa Nội tổng hợp, vị trí Phòng hành chính, người nhận Điều dưỡng trưởng (giả lập).",
            _ctx.Store.AssetEvents.Single(e => e.Kind == AssetEventKind.Transfer).Description);
    }

    [Fact]
    public async Task RejectAndCancel_Permissions()
    {
        ActAsWardHead();
        var created = await CreateAsync([_wardPc.Id], _surgery.Id);

        ActAsTechnician();
        var technicianCancel = await _ctx.CreateTransferService().CancelAsync(created.Id, new TransferReasonRequest("Không cần"), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, technicianCancel.Error!.Type);
        var technicianReject = await _ctx.CreateTransferService().RejectAsync(created.Id, new TransferReasonRequest("Không"), CancellationToken.None);
        Assert.Equal("equipment.transfer_step", technicianReject.Error!.Code);
        var technicianComplete = await _ctx.CreateTransferService().CompleteAsync(created.Id, new CompleteTransferRequest(null, null), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, technicianComplete.Error!.Type);

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateTransferService().CompleteAsync(created.Id, new CompleteTransferRequest(null, null), CancellationToken.None)).Error!.Type);
        var seen = await _ctx.CreateTransferService().GetAsync(created.Id, CancellationToken.None);
        Assert.Equal(new TransferActionsDto(false, false, false), seen.Value.Actions);

        ActAsIt();
        var noReason = await _ctx.CreateTransferService().RejectAsync(created.Id, new TransferReasonRequest(null), CancellationToken.None);
        Assert.Equal("reason", noReason.Error!.FieldErrors!.Keys.Single());
        var rejected = await _ctx.CreateTransferService().RejectAsync(created.Id, new TransferReasonRequest("Khoa Ngoại đã có máy"), CancellationToken.None);
        Assert.Equal((TransferStatus.Rejected, "Khoa Ngoại đã có máy"), (rejected.Value.Status, rejected.Value.CloseReason));
        Assert.Equal(TransferStepState.Rejected, Assert.Single(rejected.Value.Steps).State);
        var again = await _ctx.CreateTransferService().CancelAsync(created.Id, new TransferReasonRequest("Hủy"), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, again.Error!.Type);
        Assert.Equal(_ward.Id, _wardPc.DepartmentId);
    }

    [Fact]
    public async Task DirectorThreshold_IsSettingValidatedAndTakenAtCreation()
    {
        ActAsIt();
        var settings = _ctx.CreateEquipmentSettingsService();
        var invalid = await settings.UpdateAsync(EquipmentSettings.Default with { TransferDirectorThreshold = -1 }, CancellationToken.None);
        Assert.Equal("transferDirectorThreshold", invalid.Error!.FieldErrors!.Keys.Single());
        var tooBig = await settings.UpdateAsync(EquipmentSettings.Default with { TransferDirectorThreshold = Asset.MaxCost + 1 }, CancellationToken.None);
        Assert.Equal("transferDirectorThreshold", tooBig.Error!.FieldErrors!.Keys.Single());

        var saved = await settings.UpdateAsync(new EquipmentSettingsRequest(
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, TransferDirectorThreshold: 100_000_000), CancellationToken.None);
        Assert.Equal((100_000_000m, 3), (saved.Value.Values.TransferDirectorThreshold, saved.Value.Values.AutoAcceptDays));
        Assert.Equal("100000000", _ctx.Store.SystemSettings.Single(s => s.Key == "Equipment.TransferDirectorThreshold").Value);

        var created = await CreateAsync([_wardServer.Id], _lab.Id);
        Assert.Equal((80_000_000m, 100_000_000m, false), (created.TotalCost, created.DirectorThreshold, created.NeedsDirector));
        Assert.Equal([TransferStep.SourceHead, TransferStep.It], created.Steps.Select(s => s.Step));

        // Ngưỡng lấy lúc lập phiếu: đổi tham số sau đó không đổi cấp duyệt của phiếu đã lập; nguyên giá bằng ngưỡng là cần lãnh đạo.
        Assert.True((await settings.UpdateAsync(EquipmentSettings.Default with { TransferDirectorThreshold = 12_000_000 }, CancellationToken.None)).IsSuccess);
        Assert.False((await _ctx.CreateTransferService().GetAsync(created.Id, CancellationToken.None)).Value.NeedsDirector);
        var later = await CreateAsync([_surgeryPc.Id], _lab.Id);
        Assert.Equal((12_000_000m, true), (later.DirectorThreshold, later.NeedsDirector));
    }

    [Fact]
    public async Task List_ScopeSearchAndCounts()
    {
        ActAsIt();
        var toSurgery = await CreateAsync([_wardPc.Id], _surgery.Id);
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var toWard = await CreateAsync([_spare.Id], _ward.Id);
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var fromSurgery = await CreateAsync([_surgeryPc.Id], _lab.Id);

        Assert.Equal([fromSurgery.Id, toWard.Id, toSurgery.Id], (await ListAsync(TransferView.All)).Items.Select(t => t.Id));
        Assert.Equal([toWard.Id], (await ListAsync(TransferView.All, "pc-kho")).Items.Select(t => t.Id));
        Assert.Equal([toWard.Id], (await ListAsync(TransferView.All, toWard.Number)).Items.Select(t => t.Id));
        var byAsset = await _ctx.CreateTransferService().ListAsync(new TransferListQuery(TransferView.All, AssetId: _surgeryPc.Id), CancellationToken.None);
        Assert.Equal([fromSurgery.Id], byAsset.Value.Items.Select(t => t.Id));
        var item = (await ListAsync(TransferView.All, "PC-NOI")).Items.Single();
        Assert.Equal(("PC-NOI-01", 1, TransferStep.SourceHead), (item.AssetSummary, item.AssetCount, item.CurrentStep));

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        Assert.Equal([toWard.Id, toSurgery.Id], (await ListAsync(TransferView.All)).Items.Select(t => t.Id));
        var counts = await _ctx.CreateTransferService().CountsAsync(CancellationToken.None);
        Assert.Equal(new TransferCountsDto(0, 0, 2), counts.Value);

        ActAsIt("cntt2");
        Assert.Equal(new TransferCountsDto(1, 0, 3), (await _ctx.CreateTransferService().CountsAsync(CancellationToken.None)).Value);
        ActAs("khach", null);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateTransferService().ListAsync(new TransferListQuery(), CancellationToken.None)).Error!.Type);
    }
}
