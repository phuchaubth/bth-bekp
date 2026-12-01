using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Kiểm kê thiết bị CNTT (quyết định 70, phần 70c): Phòng CNTT lập đợt theo khoa, kho hoặc toàn viện; kỹ thuật viên quét tem (mã
/// không phân biệt hoa thường), nơi thấy mặc định theo sổ, ghi tài sản thừa; khóa sổ ghi lý lịch thiết bị; quyền. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentInventoryServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _surgery = Department.Create("K02", "Khoa Ngoại tổng hợp");
    private readonly EquipmentType _pc;
    private readonly Asset _wardPc;
    private readonly Asset _wardPrinter;
    private readonly Asset _surgeryPc;
    private readonly Asset _spare;

    public EquipmentInventoryServiceTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(7));
        _ctx.Store.Departments.AddRange([_ward, _surgery]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.Add(_pc);
        _wardPc = AddAsset("PC-NOI-01", _ward);
        _wardPrinter = AddAsset("MIN-NOI-01", _ward, AssetStatus.Broken);
        _surgeryPc = AddAsset("PC-NGOAI-01", _surgery);
        _spare = AddAsset("PC-KHO-01", null, AssetStatus.InStock);
    }

    private Asset AddAsset(string code, Department? department, AssetStatus status = AssetStatus.InUse)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", _pc.Id, null, null, null, department?.Id, null, null, null, null, 0, null, null, null, null),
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

    private async Task<InventoryAuditDto> OpenAsync(IReadOnlyList<Guid>? departments = null, bool? warehouse = null)
    {
        ActAsIt();
        var result = await _ctx.CreateInventoryService().OpenAsync(new OpenInventoryRequest("Kiểm kê cuối năm 2026", departments, warehouse, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    private async Task<InventoryScanDto> ScanAsync(Guid auditId, string code, Guid? at = null, bool? warehouse = null, InventoryCondition? condition = null)
    {
        var result = await _ctx.CreateInventoryService().ScanAsync(
            auditId, new ScanInventoryRequest(code, at, warehouse, condition, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    [Fact]
    public async Task Open_SnapshotsScope_DepartmentsWarehouseOrWholeHospital()
    {
        var ward = await OpenAsync([_ward.Id]);
        Assert.Equal("Khoa Nội tổng hợp", ward.ScopeLabel);
        Assert.Equal(["MIN-NOI-01", "PC-NOI-01"], ward.Lines.Select(l => l.Code));
        Assert.Equal([("Khoa Nội tổng hợp", 2, 0)], ward.Progress.Select(p => (p.Label, p.Listed, p.Found)));
        Assert.Equal(2, ward.Results[InventoryResult.Pending]);

        var withWarehouse = await OpenAsync([_ward.Id], warehouse: true);
        Assert.Equal("Khoa Nội tổng hợp, Kho Phòng CNTT", withWarehouse.ScopeLabel);
        Assert.Equal(3, withWarehouse.Lines.Count);

        var hospital = await OpenAsync();
        Assert.Equal("Toàn viện (mọi khoa và kho Phòng CNTT)", hospital.ScopeLabel);
        Assert.Equal(4, hospital.Lines.Count);
        Assert.Equal(new InventoryActionsDto(true, true), hospital.Actions);

        var list = (await _ctx.CreateInventoryService().ListAsync(CancellationToken.None)).Value;
        Assert.Equal([2, 3, 4], list.Select(a => a.Listed).Order());
        var invalid = await _ctx.CreateInventoryService().OpenAsync(new OpenInventoryRequest("Đợt", [Guid.NewGuid()], null, null), CancellationToken.None);
        Assert.Contains("departmentIds", invalid.Error!.FieldErrors!.Keys);
        var blank = await _ctx.CreateInventoryService().OpenAsync(new OpenInventoryRequest(" ", null, null, null), CancellationToken.None);
        Assert.Contains("name", blank.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Scan_DefaultsToBookPlace_RescanUpdates_OutsideScopeIsExtra_UnknownCodeAsksForExtra()
    {
        var audit = await OpenAsync([_ward.Id]);
        ActAsTechnician();

        var first = await ScanAsync(audit.Id, " pc-noi-01 ");
        Assert.Equal((InventoryResult.Matched, false, "Khoa Nội tổng hợp"), (first.Line.Result, first.Again, first.Line.FoundDepartmentName));

        var moved = await ScanAsync(audit.Id, "PC-NOI-01", at: _surgery.Id, condition: InventoryCondition.Broken);
        Assert.Equal((InventoryResult.WrongLocation, true, true), (moved.Line.Result, moved.Again, moved.Line.WrongCondition));

        var stored = await ScanAsync(audit.Id, "MIN-NOI-01", warehouse: true, condition: InventoryCondition.Broken);
        Assert.Equal(("Kho Phòng CNTT", InventoryResult.WrongLocation), (stored.Line.FoundDepartmentName, stored.Line.Result));

        var outside = await ScanAsync(audit.Id, "PC-NGOAI-01");
        Assert.Equal((false, InventoryResult.Extra, "Khoa Ngoại tổng hợp"), (outside.Line.Listed, outside.Line.Result, outside.Line.FoundDepartmentName));

        var service = _ctx.CreateInventoryService();
        var unknown = await service.ScanAsync(audit.Id, new ScanInventoryRequest("KHONG-CO-01", null, null, null, null, null), CancellationToken.None);
        Assert.Equal(("equipment.inventory_unknown_code", ErrorType.NotFound), (unknown.Error!.Code, unknown.Error.Type));
        Assert.Contains("code", (await service.ScanAsync(audit.Id, new ScanInventoryRequest(" ", null, null, null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("foundDepartmentId", (await service.ScanAsync(audit.Id, new ScanInventoryRequest("PC-NOI-01", Guid.NewGuid(), null, null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);

        var noPlace = await service.RecordUnknownAsync(audit.Id, new UnknownInventoryRequest("KHONG-CO-01", "Máy in cũ (giả lập)", null, null, null, null), CancellationToken.None);
        Assert.Contains("foundDepartmentId", noPlace.Error!.FieldErrors!.Keys);
        Assert.Contains("description", (await service.RecordUnknownAsync(audit.Id, new UnknownInventoryRequest(null, " ", _ward.Id, null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        var extra = await service.RecordUnknownAsync(audit.Id, new UnknownInventoryRequest("khong-co-01", "Máy in cũ (giả lập)", _ward.Id, null, InventoryCondition.Unused, null), CancellationToken.None);
        Assert.Equal(("KHONG-CO-01", (Guid?)null, InventoryResult.Extra), (extra.Value.Line.Code, extra.Value.Line.AssetId, extra.Value.Line.Result));

        var detail = (await service.GetAsync(audit.Id, CancellationToken.None)).Value;
        Assert.Equal((2, 2), (detail.Results[InventoryResult.WrongLocation], detail.Results[InventoryResult.Extra]));
        Assert.Equal([("Khoa Nội tổng hợp", 2, 2)], detail.Progress.Select(p => (p.Label, p.Listed, p.Found)));
    }

    [Fact]
    public async Task Close_RecordsLifecycleEvents_AndLocksTheAudit()
    {
        var audit = await OpenAsync();
        ActAsTechnician();
        await ScanAsync(audit.Id, "PC-NOI-01");
        await ScanAsync(audit.Id, "PC-NGOAI-01", at: _ward.Id);
        await ScanAsync(audit.Id, "PC-KHO-01", warehouse: true, condition: InventoryCondition.Good);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInventoryService().CloseAsync(audit.Id, CancellationToken.None)).Error!.Type);

        ActAsIt();
        var closed = (await _ctx.CreateInventoryService().CloseAsync(audit.Id, CancellationToken.None)).Value;

        Assert.Equal((InventoryStatus.Closed, new InventoryActionsDto(false, false)), (closed.Status, closed.Actions));
        Assert.Equal((2, 1, 1), (closed.Results[InventoryResult.Matched], closed.Results[InventoryResult.WrongLocation], closed.Results[InventoryResult.Missing]));
        string EventOf(Asset asset) => _ctx.Store.AssetEvents.Single(e => e.AssetId == asset.Id && e.Kind == AssetEventKind.Inventory).Description;
        Assert.Equal("Kiểm kê Kiểm kê cuối năm 2026: khớp sổ sách.", EventOf(_wardPc));
        Assert.Equal("Kiểm kê Kiểm kê cuối năm 2026: không tìm thấy.", EventOf(_wardPrinter));
        Assert.Equal("Kiểm kê Kiểm kê cuối năm 2026: thấy tại Khoa Nội tổng hợp, sổ ghi Khoa Ngoại tổng hợp.", EventOf(_surgeryPc));
        Assert.Equal("Kiểm kê Kiểm kê cuối năm 2026: khớp sổ sách.", EventOf(_spare));
        // Kết quả kiểm kê không tự sửa sổ tài sản (BR-KK-03).
        Assert.Equal(_surgery.Id, _surgeryPc.DepartmentId);

        ActAsTechnician();
        var late = await _ctx.CreateInventoryService().ScanAsync(audit.Id, new ScanInventoryRequest("PC-NOI-01", null, null, null, null, null), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, late.Error!.Type);
        ActAsIt();
        Assert.Equal(ErrorType.BusinessRule, (await _ctx.CreateInventoryService().CloseAsync(audit.Id, CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task OnlyItAndTechniciansWork_WardsCannotSeeAudits()
    {
        var audit = await OpenAsync([_ward.Id]);

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var service = _ctx.CreateInventoryService();
        Assert.Equal(ErrorType.Forbidden, (await service.ListAsync(CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.GetAsync(audit.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.ScanAsync(audit.Id, new ScanInventoryRequest("PC-NOI-01", null, null, null, null, null), CancellationToken.None)).Error!.Type);

        ActAs("lanhdao", null, Permissions.EquipmentDirector);
        Assert.Equal(new InventoryActionsDto(false, false), (await service.GetAsync(audit.Id, CancellationToken.None)).Value.Actions);
        Assert.Equal(ErrorType.Forbidden, (await service.ScanAsync(audit.Id, new ScanInventoryRequest("PC-NOI-01", null, null, null, null, null), CancellationToken.None)).Error!.Type);

        ActAsTechnician();
        Assert.Equal(new InventoryActionsDto(true, false), (await service.GetAsync(audit.Id, CancellationToken.None)).Value.Actions);
        Assert.Equal(ErrorType.Forbidden, (await service.OpenAsync(new OpenInventoryRequest("Đợt", null, null, null), CancellationToken.None)).Error!.Type);
    }
}
