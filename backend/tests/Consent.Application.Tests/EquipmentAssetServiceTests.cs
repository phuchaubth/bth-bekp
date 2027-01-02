using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Thiết bị CNTT, phần tài sản (quyết định 70): loại thiết bị, hồ sơ tài sản theo phạm vi khoa, mã tự sinh theo mẫu, lịch sử thay
/// đổi dễ đọc, cấu hình máy, tem QR, tham số. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentAssetServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _surgery = Department.Create("K02", "Khoa Ngoại tổng hợp");
    private readonly EquipmentType _pc;
    private readonly EquipmentType _printer;

    public EquipmentAssetServiceTests()
    {
        _ward.SetShortName("Nội");
        _ctx.Store.Departments.AddRange([_ward, _surgery]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _printer = EquipmentType.Create("MIN", "Máy in", hasStorage: false, 6, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.AddRange([_pc, _printer]);
    }

    private void ActAs(string userName, Guid? department, params string[] permissions)
    {
        var user = User.Create(userName, $"Người dùng {userName} (giả lập)", _ctx.Clock.UtcNow);
        _ctx.Store.Users.Add(user);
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

    private static SaveAssetRequest Request(
        string name,
        Guid typeId,
        Guid? departmentId,
        AssetStatus status = AssetStatus.InUse,
        string? code = null,
        decimal cost = 15_000_000,
        SaveAssetConfigurationRequest? configuration = null,
        DateOnly? warrantyUntil = null) =>
        new(code, name, typeId, "Hãng A (giả lập)", "Model X", "SN-GL-0001", departmentId, "Phòng 101", null, status,
            new DateOnly(2025, 1, 10), new DateOnly(2025, 1, 15), cost, "Nhà cung cấp B (giả lập)", warrantyUntil, "HD-01/2025", null,
            configuration);

    private async Task<AssetDetailDto> CreateAsync(SaveAssetRequest request)
    {
        var result = await _ctx.CreateAssetService().CreateAsync(request, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    [Fact]
    public async Task Types_ItDeclares_EveryEquipmentUserLists_CodesAreUniqueAndWellFormed()
    {
        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var catalog = _ctx.CreateEquipmentCatalogService();
        var listed = await catalog.ListTypesAsync(CancellationToken.None);
        Assert.Equal(["Máy in", "Máy tính để bàn"], listed.Value.Select(t => t.Name));
        var denied = await catalog.CreateTypeAsync(new("UPS", "Bộ lưu điện", false, 5, null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, denied.Error!.Type);

        ActAs("khong-quyen", _ward.Id, Permissions.ConsentsRead);
        Assert.Equal(ErrorType.Forbidden, (await catalog.ListTypesAsync(CancellationToken.None)).Error!.Type);

        ActAsIt();
        var created = await catalog.CreateTypeAsync(new(" ups ", "Bộ lưu điện", false, 4, null), CancellationToken.None);
        Assert.Equal("UPS", created.Value.Code);
        Assert.Equal(4, created.Value.LifespanYears);
        var duplicate = await catalog.CreateTypeAsync(new("pc", "Trùng", false, 5, null), CancellationToken.None);
        Assert.Contains("code", duplicate.Error!.FieldErrors!.Keys);
        var badCode = await catalog.CreateTypeAsync(new("MÁY-IN", "Sai mã", false, 5, null), CancellationToken.None);
        Assert.Contains("code", badCode.Error!.FieldErrors!.Keys);
        var badLife = await catalog.CreateTypeAsync(new("CAM", "Camera", false, 31, null), CancellationToken.None);
        Assert.Contains("lifespanYears", badLife.Error!.FieldErrors!.Keys);

        var stopped = await catalog.UpdateTypeAsync(created.Value.Id, new("UPS", "Bộ lưu điện", false, 4, false), CancellationToken.None);
        Assert.False(stopped.Value.IsActive);
    }

    [Fact]
    public async Task Types_MedicalGroup_ListedWithGroup_GroupKeptWhenNotSent_AssetsFilteredByGroup()
    {
        // Quyết định 74: loại thiết bị y tế cùng danh mục; tài sản, hồ sơ mang nhóm của loại; danh sách lọc theo nhóm.
        ActAsIt();
        var catalog = _ctx.CreateEquipmentCatalogService();
        var medical = await catalog.CreateTypeAsync(new("MTH", "Máy thở", false, 10, null, EquipmentGroup.Medical), CancellationToken.None);
        Assert.Equal(EquipmentGroup.Medical, medical.Value.Group);
        var it = await catalog.CreateTypeAsync(new("UPS", "Bộ lưu điện", false, 4, null), CancellationToken.None);
        Assert.Equal(EquipmentGroup.It, it.Value.Group);
        var badGroup = await catalog.CreateTypeAsync(new("CAM", "Camera", false, 5, null, (EquipmentGroup)7), CancellationToken.None);
        Assert.Contains("group", badGroup.Error!.FieldErrors!.Keys);

        // Sửa không gửi nhóm thì giữ nhóm cũ; gửi nhóm thì đổi.
        var renamed = await catalog.UpdateTypeAsync(medical.Value.Id, new("MTH", "Máy thở xâm nhập", false, 10, true), CancellationToken.None);
        Assert.Equal(("Máy thở xâm nhập", EquipmentGroup.Medical), (renamed.Value.Name, renamed.Value.Group));
        var listedTypes = await catalog.ListTypesAsync(CancellationToken.None);
        Assert.Equal(EquipmentGroup.Medical, listedTypes.Value.Single(t => t.Code == "MTH").Group);

        var ventilator = await CreateAsync(Request("Máy thở hồi sức 01 (giả lập)", medical.Value.Id, _ward.Id, code: "MTH-01"));
        var pc = await CreateAsync(Request("Máy tính trạm điều dưỡng (giả lập)", _pc.Id, _ward.Id, code: "PC-01"));
        Assert.Equal((EquipmentGroup.Medical, EquipmentGroup.It), (ventilator.Group, pc.Group));

        var service = _ctx.CreateAssetService();
        var all = await service.ListAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None);
        Assert.Equal(["MTH-01", "PC-01"], all.Value.Items.Select(a => a.Code));
        var medicalOnly = await service.ListAsync(new AssetListQuery(null, null, false, null, null, Group: EquipmentGroup.Medical), CancellationToken.None);
        Assert.Equal(("MTH-01", EquipmentGroup.Medical), (Assert.Single(medicalOnly.Value.Items).Code, medicalOnly.Value.Items[0].Group));
        var itOnly = await service.ListAsync(new AssetListQuery(null, null, false, null, null, Group: EquipmentGroup.It), CancellationToken.None);
        Assert.Equal("PC-01", Assert.Single(itOnly.Value.Items).Code);

        // Nhóm không hợp lệ (gõ tay trên địa chỉ) thì bỏ qua, không lọc.
        var unknown = await service.ListAsync(new AssetListQuery(null, null, false, null, null, Group: (EquipmentGroup)5), CancellationToken.None);
        Assert.Equal(2, unknown.Value.TotalCount);

        // Đổi nhóm của loại thì tài sản của loại theo nhóm mới.
        await catalog.UpdateTypeAsync(medical.Value.Id, new("MTH", "Máy thở xâm nhập", false, 10, true, EquipmentGroup.It), CancellationToken.None);
        var afterMove = await service.ListAsync(new AssetListQuery(null, null, false, null, null, Group: EquipmentGroup.It), CancellationToken.None);
        Assert.Equal(2, afterMove.Value.TotalCount);
    }

    [Fact]
    public async Task CreateAsset_GeneratesCodeFromPattern_UsesWarehouseToken_AndRecordsHistory()
    {
        ActAsIt();
        var inWard = await CreateAsync(Request("Máy tính quầy tiếp đón (giả lập)", _pc.Id, _ward.Id));
        var inStock = await CreateAsync(Request("Máy in dự phòng (giả lập)", _printer.Id, null, AssetStatus.InStock));

        // Tên viết tắt "Nội" bỏ dấu thành NOI; thiết bị trong kho dùng KHO; số thứ tự chung cho mọi tài sản.
        Assert.Equal("PC-NOI-2026-00001", inWard.Code);
        Assert.Equal("MIN-KHO-2026-00002", inStock.Code);
        Assert.Equal("Khoa Nội tổng hợp", inWard.DepartmentName);
        Assert.Null(inStock.DepartmentName);
        var created = Assert.Single(inWard.Events);
        Assert.Equal(AssetEventKind.Created, created.Kind);
        Assert.Equal("Lập hồ sơ tài sản: Máy tính quầy tiếp đón (giả lập) (Máy tính để bàn), Khoa Nội tổng hợp, đang sử dụng.", created.Description);
        Assert.Equal("Người dùng cntt (giả lập)", created.ActorName);
        Assert.Contains("Kho thiết bị", Assert.Single(inStock.Events).Description, StringComparison.Ordinal);

        // Khoa không có tên viết tắt thì dùng mã khoa.
        var surgery = await CreateAsync(Request("Máy tính phòng mổ (giả lập)", _pc.Id, _surgery.Id));
        Assert.Equal("PC-K02-2026-00003", surgery.Code);
        Assert.True(surgery.CanEdit);
        Assert.True(surgery.CanEditConfiguration);
    }

    [Fact]
    public async Task CreateAsset_TypedCode_IsNormalizedUniqueAndWellFormed_AutoCodeOffRequiresCode()
    {
        ActAsIt();
        var typed = await CreateAsync(Request("Máy in A4 (giả lập)", _printer.Id, _ward.Id, code: " min-cu/01 "));
        Assert.Equal("MIN-CU/01", typed.Code);

        var service = _ctx.CreateAssetService();
        var duplicate = await service.CreateAsync(Request("Trùng mã", _printer.Id, _ward.Id, code: "min-cu/01"), CancellationToken.None);
        Assert.Equal(["Mã tài sản đã có."], duplicate.Error!.FieldErrors!["code"]);
        var malformed = await service.CreateAsync(Request("Mã sai", _printer.Id, _ward.Id, code: "-MÃ CÓ DẤU"), CancellationToken.None);
        Assert.Contains("code", malformed.Error!.FieldErrors!.Keys);

        var settings = _ctx.CreateEquipmentSettingsService();
        var turnedOff = await settings.UpdateAsync(EquipmentSettings.Default with { AutoAssetCode = false }, CancellationToken.None);
        Assert.True(turnedOff.IsSuccess);
        var missing = await service.CreateAsync(Request("Không mã", _pc.Id, _ward.Id), CancellationToken.None);
        Assert.Equal(["Nhập mã tài sản."], missing.Error!.FieldErrors!["code"]);
        Assert.Equal(0, await _ctx.AssetNumbers.NextAsync(CancellationToken.None) - 1);
    }

    [Fact]
    public async Task CreateAsset_ChecksTypeDepartmentStatusCostDatesAndConfiguration()
    {
        ActAsIt();
        var service = _ctx.CreateAssetService();
        async Task<string> FieldOf(SaveAssetRequest request)
        {
            var result = await service.CreateAsync(request, CancellationToken.None);
            return Assert.Single(result.Error!.FieldErrors!).Key;
        }

        Assert.Equal("name", await FieldOf(Request(" ", _pc.Id, _ward.Id)));
        Assert.Equal("typeId", await FieldOf(Request("Máy", Guid.NewGuid(), _ward.Id)));
        Assert.Equal("departmentId", await FieldOf(Request("Máy", _pc.Id, Guid.NewGuid())));
        Assert.Equal("departmentId", await FieldOf(Request("Máy", _pc.Id, null, AssetStatus.InUse)));
        Assert.Equal("status", await FieldOf(Request("Máy", _pc.Id, _ward.Id, AssetStatus.UnderRepair)));
        Assert.Equal("cost", await FieldOf(Request("Máy", _pc.Id, _ward.Id, cost: -1)));
        Assert.Equal("inServiceDate", await FieldOf(Request("Máy", _pc.Id, _ward.Id) with { InServiceDate = new DateOnly(2024, 12, 31) }));
        Assert.Equal("ipAddress", await FieldOf(Request("Máy", _pc.Id, _ward.Id, configuration: new(null, "192.168.1", null, null, null, null, null, null, null))));
        Assert.Equal("macAddress", await FieldOf(Request("Máy", _pc.Id, _ward.Id, configuration: new(null, null, "AA-BB", null, null, null, null, null, null))));

        _surgery.Deactivate();
        Assert.Equal("departmentId", await FieldOf(Request("Máy", _pc.Id, _surgery.Id)));
        _printer.Update("MIN", "Máy in", EquipmentGroup.It, false, 6, isActive: false, []);
        Assert.Equal("typeId", await FieldOf(Request("Máy in", _printer.Id, _ward.Id)));

        var withConfig = await CreateAsync(Request("Máy chủ HIS phụ (giả lập)", _pc.Id, _ward.Id,
            configuration: new(" pc-noi-01 ", "10.10.1.25", "aa-bb-cc-dd-ee-0f", "Core i5", "16 GB", "SSD 512 GB", "Windows 11", null, null)));
        Assert.Equal("pc-noi-01", withConfig.Configuration.Hostname);
        Assert.Equal("AA:BB:CC:DD:EE:0F", withConfig.Configuration.MacAddress);
        Assert.DoesNotContain(_ctx.Store.Assets, a => a.Name == "Máy");
    }

    [Fact]
    public async Task DepartmentStaff_SeeOnlyTheirDepartment_ItTechnicianDirectorSeeEverything()
    {
        ActAsIt();
        var mine = await CreateAsync(Request("Máy tính khoa Nội (giả lập)", _pc.Id, _ward.Id,
            configuration: new("NOI-TD-01", "10.10.1.30", null, null, null, null, null, null, null)));
        var other = await CreateAsync(Request("Máy tính khoa Ngoại (giả lập)", _pc.Id, _surgery.Id));
        var stock = await CreateAsync(Request("Máy in trong kho (giả lập)", _printer.Id, null, AssetStatus.InStock));

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var service = _ctx.CreateAssetService();
        var listed = await service.ListAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None);
        Assert.Equal([mine.Code], listed.Value.Items.Select(a => a.Code));
        Assert.Equal(ErrorType.Forbidden, (await service.ListAsync(new AssetListQuery(null, _surgery.Id, false, null, null), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.ListAsync(new AssetListQuery(null, null, true, null, null), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.GetAsync(other.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.GetByCodeAsync(other.Code, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await service.GetAsync(stock.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(mine.Id, (await service.GetByCodeAsync(mine.Code.ToLowerInvariant(), CancellationToken.None)).Value.Id);
        Assert.False((await service.GetAsync(mine.Id, CancellationToken.None)).Value.CanEdit);
        Assert.Equal(ErrorType.NotFound, (await service.GetByCodeAsync("KHONG-CO", CancellationToken.None)).Error!.Type);

        // Tìm theo tên máy, địa chỉ IP, mã.
        Assert.Single((await service.ListAsync(new AssetListQuery("noi-td", null, false, null, null), CancellationToken.None)).Value.Items);
        Assert.Single((await service.ListAsync(new AssetListQuery("10.10.1.30", null, false, null, null), CancellationToken.None)).Value.Items);

        // Người không có quyền thiết bị thì không xem được, kể cả có quyền xem toàn viện.
        ActAs("baocao", _ward.Id, Permissions.ScopeAllDepartments);
        Assert.Equal(ErrorType.Forbidden, (await service.ListAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None)).Error!.Type);

        // Có quyền thiết bị và quyền xem toàn viện: mọi khoa và kho.
        ActAs("baocao2", _ward.Id, Permissions.EquipmentReport, Permissions.ScopeAllDepartments);
        Assert.Equal(3, (await service.ListAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None)).Value.TotalCount);

        foreach (var permission in new[] { Permissions.EquipmentRepair, Permissions.EquipmentDirector, Permissions.EquipmentManage })
        {
            ActAs("xem-" + permission, null, permission);
            var all = await service.ListAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None);
            Assert.Equal(3, all.Value.TotalCount);
            var warehouse = await service.ListAsync(new AssetListQuery(null, null, true, null, null), CancellationToken.None);
            Assert.Equal([stock.Id], warehouse.Value.Items.Select(a => a.Id));
        }

        ActAs("kythuat", null, Permissions.EquipmentRepair);
        var detail = (await service.GetAsync(other.Id, CancellationToken.None)).Value;
        Assert.False(detail.CanEdit);
        Assert.True(detail.CanEditConfiguration);
        var byType = await service.ListAsync(new AssetListQuery(null, null, false, _printer.Id, AssetStatus.InStock), CancellationToken.None);
        Assert.Equal([stock.Id], byType.Value.Items.Select(a => a.Id));
    }

    [Fact]
    public async Task UpdateAsset_RecordsReadableChanges_NoChangeNoEvent()
    {
        ActAsIt();
        var asset = await CreateAsync(Request("Máy in tầng 2 (giả lập)", _printer.Id, null, AssetStatus.InStock, cost: 10_000_000));
        var service = _ctx.CreateAssetService();

        // Mỗi thao tác một phút sau (sự kiện cùng thời điểm thì thứ tự theo mã ngẫu nhiên, test sẽ chập chờn).
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var moved = await service.UpdateAsync(asset.Id, Request("Máy in tầng 2 (giả lập)", _printer.Id, _ward.Id, AssetStatus.InUse,
            cost: 12_500_000, warrantyUntil: new DateOnly(2027, 1, 15)), CancellationToken.None);
        Assert.True(moved.IsSuccess, moved.IsSuccess ? null : moved.Error!.Message);
        Assert.Equal(asset.Code, moved.Value.Code);
        var updated = moved.Value.Events.First();
        Assert.Equal(AssetEventKind.Updated, updated.Kind);
        Assert.Equal(
            "Sửa hồ sơ: Khoa sử dụng: Kho thiết bị → Khoa Nội tổng hợp; Trạng thái: Trong kho → Đang sử dụng; Nguyên giá: 10.000.000 đ → 12.500.000 đ; Hạn bảo hành: (trống) → 15/01/2027.",
            updated.Description);

        var unchanged = await service.UpdateAsync(asset.Id, Request("Máy in tầng 2 (giả lập)", _printer.Id, _ward.Id, AssetStatus.InUse,
            cost: 12_500_000, warrantyUntil: new DateOnly(2027, 1, 15)), CancellationToken.None);
        Assert.Equal(2, unchanged.Value.Events.Count);

        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var broken = await service.UpdateAsync(asset.Id, Request("Máy in tầng 2 (giả lập)", _printer.Id, _ward.Id, AssetStatus.Broken,
            cost: 12_500_000, warrantyUntil: new DateOnly(2027, 1, 15)), CancellationToken.None);
        Assert.Equal("Sửa hồ sơ: Trạng thái: Đang sử dụng → Hỏng.", broken.Value.Events.First().Description);

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        Assert.Equal(ErrorType.Forbidden, (await service.UpdateAsync(asset.Id, Request("Đổi tên", _printer.Id, _ward.Id), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task UpdateAsset_WorkflowStatusStays_DisposedAssetIsLocked()
    {
        ActAsIt();
        var asset = await CreateAsync(Request("Máy tính hỏng nguồn (giả lập)", _pc.Id, _ward.Id));
        var entity = _ctx.Store.Assets.Single(a => a.Id == asset.Id);
        entity.SetStatus(AssetStatus.UnderRepair, _ctx.Clock.UtcNow);
        var service = _ctx.CreateAssetService();

        var overridden = await service.UpdateAsync(asset.Id, Request("Máy tính hỏng nguồn (giả lập)", _pc.Id, _ward.Id, AssetStatus.InUse), CancellationToken.None);
        Assert.Contains("phiếu đang mở", Assert.Single(overridden.Error!.FieldErrors!["status"]), StringComparison.Ordinal);

        // Giữ đúng trạng thái đang sửa chữa thì vẫn sửa được thông tin khác.
        var renamed = await service.UpdateAsync(asset.Id, Request("Máy tính quầy 2 (giả lập)", _pc.Id, _ward.Id, AssetStatus.UnderRepair), CancellationToken.None);
        Assert.Equal("Máy tính quầy 2 (giả lập)", renamed.Value.Name);

        entity.SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);
        var locked = await service.UpdateAsync(asset.Id, Request("Tên mới", _pc.Id, _ward.Id, AssetStatus.Disposed), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, locked.Error!.Type);
        Assert.Equal("Tài sản đã thanh lý, không sửa được nữa.", locked.Error!.Message);
        Assert.False((await service.GetAsync(asset.Id, CancellationToken.None)).Value.CanEdit);
    }

    [Fact]
    public async Task Configuration_ItAndTechnicianUpdate_ChangesAreLogged_ReporterCannot()
    {
        ActAsIt();
        var asset = await CreateAsync(Request("Máy tính phòng hành chính (giả lập)", _pc.Id, _ward.Id,
            configuration: new("HC-01", "10.0.0.5", null, "Core i3", "8 GB", null, "Windows 10", null, null)));

        ActAs("kythuat", null, Permissions.EquipmentRepair);
        var service = _ctx.CreateAssetService();
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var upgraded = await service.UpdateConfigurationAsync(asset.Id,
            new("HC-01", "10.0.0.6", null, "Core i3", "16 GB", null, "Windows 11", null, null), CancellationToken.None);
        var changed = upgraded.Value.Events.First();
        Assert.Equal(AssetEventKind.ConfigurationChanged, changed.Kind);
        Assert.Equal("Đổi cấu hình: Địa chỉ IP: 10.0.0.5 → 10.0.0.6; RAM: 8 GB → 16 GB; Hệ điều hành: Windows 10 → Windows 11.", changed.Description);
        Assert.Equal("Người dùng kythuat (giả lập)", changed.ActorName);

        var same = await service.UpdateConfigurationAsync(asset.Id,
            new("HC-01", "10.0.0.6", null, "Core i3", "16 GB", null, "Windows 11", null, null), CancellationToken.None);
        Assert.Equal(2, same.Value.Events.Count);
        var invalid = await service.UpdateConfigurationAsync(asset.Id, new(null, "300.1.1.1", null, null, null, null, null, null, null), CancellationToken.None);
        Assert.Contains("ipAddress", invalid.Error!.FieldErrors!.Keys);

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var denied = await service.UpdateConfigurationAsync(asset.Id, new(null, null, null, null, null, null, null, null, null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, denied.Error!.Type);
    }

    [Fact]
    public async Task Labels_ItOnly_SortedByCode_Limited()
    {
        ActAsIt();
        var b = await CreateAsync(Request("Máy in B (giả lập)", _printer.Id, _ward.Id, code: "TB-002"));
        var a = await CreateAsync(Request("Máy tính A (giả lập)", _pc.Id, null, AssetStatus.InStock, code: "TB-001"));
        var service = _ctx.CreateAssetService();

        var labels = await service.LabelsAsync([b.Id, a.Id, b.Id], CancellationToken.None);
        Assert.Equal(["TB-001", "TB-002"], labels.Value.Select(l => l.Code));
        Assert.Equal("Khoa Nội tổng hợp", labels.Value[1].DepartmentName);
        Assert.Equal("Máy in", labels.Value[1].TypeName);
        Assert.Contains("ids", (await service.LabelsAsync([], CancellationToken.None)).Error!.FieldErrors!.Keys);
        var tooMany = Enumerable.Range(0, AssetService.LabelLimit + 1).Select(_ => Guid.NewGuid()).ToList();
        Assert.Contains("ids", (await service.LabelsAsync(tooMany, CancellationToken.None)).Error!.FieldErrors!.Keys);

        ActAs("kythuat", null, Permissions.EquipmentRepair);
        Assert.Equal(ErrorType.Forbidden, (await service.LabelsAsync([a.Id], CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Settings_ReadByEquipmentUsers_UpdatedByIt_ValidatedAndAudited()
    {
        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var settings = _ctx.CreateEquipmentSettingsService();
        var read = await settings.GetAsync(CancellationToken.None);
        Assert.Equal(EquipmentSettings.Default, read.Value.Values);
        Assert.Equal(ErrorType.Forbidden, (await settings.UpdateAsync(EquipmentSettings.Default, CancellationToken.None)).Error!.Type);

        ActAsIt();
        var noNumber = await settings.UpdateAsync(EquipmentSettings.Default with { AssetCodePattern = "{LOAI}-{KHOA}" }, CancellationToken.None);
        Assert.Contains("assetCodePattern", noNumber.Error!.FieldErrors!.Keys);
        var badWarn = await settings.UpdateAsync(EquipmentSettings.Default with { WarrantyWarnDays = 400 }, CancellationToken.None);
        Assert.Contains("warrantyWarnDays", badWarn.Error!.FieldErrors!.Keys);

        var saved = await settings.UpdateAsync(
            EquipmentSettings.Default with { AssetCodePattern = " TB{NAM2}-{STT:6} ", WarrantyWarnDays = 30 }, CancellationToken.None);
        Assert.Equal("TB{NAM2}-{STT:6}", saved.Value.Values.AssetCodePattern);
        Assert.Equal("Người dùng cntt (giả lập) (cntt)", saved.Value.UpdatedBy);
        var audit = Assert.Single(_ctx.Store.AuditLogs, l => l.Action == AuditActions.EquipmentSettingsUpdated);
        Assert.Contains("\"WarrantyWarnDays\":[\"60\",\"30\"]", audit.Details, StringComparison.Ordinal);

        var asset = await CreateAsync(Request("Máy tính mẫu mã mới (giả lập)", _pc.Id, _ward.Id));
        Assert.Equal("TB26-000001", asset.Code);
    }

    [Fact]
    public async Task WarrantyExpiringSoon_FollowsSetting_AgeAndLifespanShown()
    {
        ActAsIt();
        var today = new DateOnly(2026, 11, 11);
        var soon = await CreateAsync(Request("Máy sắp hết bảo hành (giả lập)", _pc.Id, _ward.Id, warrantyUntil: today.AddDays(30)));
        var later = await CreateAsync(Request("Máy còn lâu (giả lập)", _pc.Id, _ward.Id, warrantyUntil: today.AddDays(200)));
        var expired = await CreateAsync(Request("Máy hết bảo hành (giả lập)", _pc.Id, _ward.Id, warrantyUntil: today.AddDays(-1)));

        Assert.True(soon.WarrantyExpiringSoon);
        Assert.True(soon.UnderWarranty);
        Assert.False(later.WarrantyExpiringSoon);
        Assert.False(expired.WarrantyExpiringSoon);
        Assert.False(expired.UnderWarranty);
        Assert.Equal(1, soon.AgeYears);
        Assert.Equal(5, soon.LifespanYears);

        await _ctx.CreateEquipmentSettingsService().UpdateAsync(EquipmentSettings.Default with { WarrantyWarnDays = 0 }, CancellationToken.None);
        var list = await _ctx.CreateAssetService().ListAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None);
        Assert.DoesNotContain(list.Value.Items, a => a.WarrantyExpiringSoon);
    }
}
