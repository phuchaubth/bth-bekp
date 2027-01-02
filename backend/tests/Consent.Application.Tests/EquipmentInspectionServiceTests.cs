using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Kiểm định thiết bị (quyết định 74): phòng quản lý lập lịch cho nhiều thiết bị một lần (không trùng loại, không thiết bị đã thanh
/// lý, loại thiết bị phải ghi cần lịch đó: quyết định 82), sửa, tạm ngưng, xóa lịch lập nhầm; phòng quản lý, kỹ thuật viên ghi kết
/// quả (không đạt có thể chuyển thiết bị Hỏng); danh sách nhắc (hết hạn, đến hạn, gần hạn theo tham số, không đạt), thiết bị chưa lập
/// lịch cần theo dõi, số liệu theo phạm vi khoa và nhóm thiết bị. Giờ bệnh viện 01/12/2026. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentInspectionServiceTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private static readonly DateOnly Today = new(2026, 12, 1);
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _imaging = Department.Create("K02", "Khoa Chẩn đoán hình ảnh");
    private readonly EquipmentType _xray;
    private readonly EquipmentType _monitor;
    private readonly EquipmentType _pc;

    public EquipmentInspectionServiceTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 1, 9, 0, 0, Vn);
        _ctx.Store.Departments.AddRange([_ward, _imaging]);
        // Quyết định 82: loại thiết bị ghi các lịch cần theo dõi; máy tính không cần lịch nào.
        _xray = EquipmentType.Create(
            "XQ", "Máy X-quang", hasStorage: true, 10, _ctx.Clock.UtcNow, EquipmentGroup.Medical, [InspectionKind.Verification, InspectionKind.RadiationSafety]);
        _monitor = EquipmentType.Create(
            "MON", "Monitor theo dõi", hasStorage: false, 8, _ctx.Clock.UtcNow, EquipmentGroup.Medical, [InspectionKind.Verification, InspectionKind.Calibration]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.AddRange([_xray, _monitor, _pc]);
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

    private void ActAsManager() => ActAs("tbyt", null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsTechnician() => ActAs("kythuat", null, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsNurse() => ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);

    private Asset AddAsset(string code, EquipmentType type, Department? department, AssetStatus status = AssetStatus.InUse)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", type.Id, null, null, $"SN-{code}", department?.Id, null, null, null, null, 0, null, null, null, null),
            status,
            AssetConfiguration.Empty,
            _ctx.Clock.UtcNow);
        _ctx.Store.Assets.Add(asset);
        return asset;
    }

    private static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error!.Type}: {result.Error.Message}");
        return result.Value;
    }

    private async Task<InspectionScheduleDto> ScheduleAsync(Asset asset, DateOnly due, InspectionKind kind = InspectionKind.Verification, int interval = 12)
    {
        ActAsManager();
        var service = _ctx.CreateInspectionService();
        Ok(await service.CreateAsync(new([asset.Id], kind, interval, due, null), CancellationToken.None));
        return Ok(await service.ForAssetAsync(asset.Id, CancellationToken.None)).Schedules.Single(s => s.Kind == kind);
    }

    private static RecordInspectionRequest Pass(DateOnly performedOn, DateOnly validUntil) =>
        new(performedOn, InspectionResult.Pass, validUntil, "Trung tâm kiểm định (giả lập)", "GCN-001/2026", null, null);

    [Fact]
    public async Task Create_ForManyAssets_RecordsHistory_RejectsDuplicatesDisposedAndBadInput_ManagerOnly()
    {
        var xray = AddAsset("XQ-01", _xray, _imaging);
        var monitor = AddAsset("MON-01", _monitor, _ward);
        var old = AddAsset("MON-CU", _monitor, _ward);
        old.SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);

        ActAsTechnician();
        var request = new CreateInspectionSchedulesRequest([xray.Id, monitor.Id], InspectionKind.Verification, 12, new DateOnly(2027, 3, 15), "Theo tem kiểm định cũ");
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().CreateAsync(request, CancellationToken.None)).Error!.Type);

        ActAsManager();
        var service = _ctx.CreateInspectionService();
        Assert.Equal(2, Ok(await service.CreateAsync(request, CancellationToken.None)).Created);
        var schedules = _ctx.Store.InspectionSchedules;
        Assert.Equal(2, schedules.Count);
        Assert.All(schedules, s => Assert.Equal((12, new DateOnly(2027, 3, 15), "Theo tem kiểm định cũ"), (s.IntervalMonths, s.DueDate, s.Note)));
        var history = _ctx.Store.AssetEvents.Single(e => e.AssetId == xray.Id);
        Assert.Equal((AssetEventKind.Inspection, "Thêm lịch kiểm định: chu kỳ 12 tháng, hạn 15/03/2027."), (history.Kind, history.Description));

        // Đã có lịch kiểm định thì báo mã thiết bị, không thêm lịch nào (kể cả thiết bị chưa có).
        var newMonitor = AddAsset("MON-02", _monitor, _ward);
        var duplicate = await service.CreateAsync(request with { AssetIds = [newMonitor.Id, monitor.Id] }, CancellationToken.None);
        Assert.Equal(
            "Đã có lịch kiểm định: MON-01 (sửa lịch đang có ở hồ sơ thiết bị).",
            Assert.Single(duplicate.Error!.FieldErrors!["assetIds"]));
        Assert.Equal(2, schedules.Count);

        // Cùng thiết bị, loại khác (hiệu chuẩn) thì được.
        Ok(await service.CreateAsync(request with { AssetIds = [monitor.Id], Kind = InspectionKind.Calibration }, CancellationToken.None));
        Assert.Equal(3, schedules.Count);

        // Quyết định 82: loại thiết bị chưa ghi cần lịch đó (máy X-quang không cần hiệu chuẩn, máy tính không cần lịch nào) thì báo mã
        // thiết bị, không thêm lịch nào.
        var pc = AddAsset("PC-01", _pc, _ward);
        var notNeeded = await service.CreateAsync(
            request with { AssetIds = [pc.Id, newMonitor.Id, xray.Id], Kind = InspectionKind.Calibration }, CancellationToken.None);
        Assert.Equal(
            "Loại thiết bị chưa ghi cần hiệu chuẩn: PC-01, XQ-01. Phòng quản lý thiết bị đánh dấu ở Danh mục và tham số, thẻ Loại thiết bị, rồi lập lịch.",
            Assert.Single(notNeeded.Error!.FieldErrors!["assetIds"]));
        Assert.Equal(3, schedules.Count);

        Assert.Equal("Thiết bị đã thanh lý: MON-CU.", Assert.Single((await service.CreateAsync(request with { AssetIds = [old.Id] }, CancellationToken.None)).Error!.FieldErrors!["assetIds"]));
        Assert.Contains("assetIds", (await service.CreateAsync(request with { AssetIds = [] }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("assetIds", (await service.CreateAsync(request with { AssetIds = [Guid.NewGuid()] }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("kind", (await service.CreateAsync(request with { Kind = null }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("intervalMonths", (await service.CreateAsync(request with { IntervalMonths = 0 }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("dueDate", (await service.CreateAsync(request with { DueDate = null }, CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Equal(3, schedules.Count);
    }

    [Fact]
    public async Task List_Attention_OverdueFailedDueSoon_ByDueDate_ScopeGroupKindAndSearch()
    {
        var overdue = AddAsset("XQ-01", _xray, _imaging);
        var dueSoon = AddAsset("MON-01", _monitor, _ward);
        var later = AddAsset("MON-02", _monitor, _ward);
        var failed = AddAsset("MON-03", _monitor, _ward);
        var paused = AddAsset("MON-04", _monitor, _ward);
        var thermometerType = EquipmentType.Create(
            "NK", "Nhiệt kế phòng máy chủ", hasStorage: false, 5, _ctx.Clock.UtcNow, EquipmentGroup.It, [InspectionKind.Calibration]);
        _ctx.Store.EquipmentTypes.Add(thermometerType);
        var thermometer = AddAsset("NK-01", thermometerType, _ward);
        await ScheduleAsync(overdue, Today.AddDays(-3));
        await ScheduleAsync(dueSoon, Today.AddDays(20));
        await ScheduleAsync(later, Today.AddDays(31));
        var failedSchedule = await ScheduleAsync(failed, Today.AddDays(200));
        var pausedSchedule = await ScheduleAsync(paused, Today.AddDays(-30));
        await ScheduleAsync(thermometer, Today.AddDays(5), InspectionKind.Calibration);

        ActAsTechnician();
        Ok(await _ctx.CreateInspectionService().RecordAsync(
            failedSchedule.Id, new(Today.AddDays(-1), InspectionResult.Fail, null, "Trung tâm (giả lập)", null, "Rò điện", false), CancellationToken.None));
        ActAsManager();
        Ok(await _ctx.CreateInspectionService().UpdateAsync(pausedSchedule.Id, new(12, Today.AddDays(-30), false, null), CancellationToken.None));

        var service = _ctx.CreateInspectionService();
        var attention = Ok(await service.ListAsync(new(null), CancellationToken.None));
        // Theo hạn: hết hạn 3 ngày, không đạt hôm qua (hạn là ngày kiểm định), đến hạn (5 ngày, trong 7 ngày), gần hạn (20 ngày).
        Assert.Equal(["XQ-01", "MON-03", "NK-01", "MON-01"], attention.Items.Select(i => i.AssetCode));
        Assert.Equal(
            [InspectionState.Overdue, InspectionState.Failed, InspectionState.Due, InspectionState.DueSoon],
            attention.Items.Select(i => i.State));
        var xrayRow = attention.Items.Single(i => i.AssetCode == "XQ-01");
        Assert.Equal((-3, "Khoa Chẩn đoán hình ảnh", "Máy X-quang", EquipmentGroup.Medical), (xrayRow.DaysLeft, xrayRow.DepartmentName, xrayRow.TypeName, xrayRow.Group));

        Assert.Equal(5, Ok(await service.ListAsync(new(null, InspectionView.Active), CancellationToken.None)).TotalCount);
        Assert.Equal(["MON-04"], Ok(await service.ListAsync(new(null, InspectionView.Paused), CancellationToken.None)).Items.Select(i => i.AssetCode));
        Assert.Equal(6, Ok(await service.ListAsync(new(null, InspectionView.All), CancellationToken.None)).TotalCount);
        Assert.Equal(["NK-01"], Ok(await service.ListAsync(new(null, Group: EquipmentGroup.It), CancellationToken.None)).Items.Select(i => i.AssetCode));
        Assert.Equal(["NK-01"], Ok(await service.ListAsync(new(null, Kind: InspectionKind.Calibration), CancellationToken.None)).Items.Select(i => i.AssetCode));
        Assert.Equal(["XQ-01"], Ok(await service.ListAsync(new("sn-xq"), CancellationToken.None)).Items.Select(i => i.AssetCode));
        Assert.Equal(["XQ-01"], Ok(await service.ListAsync(new(null, DepartmentId: _imaging.Id), CancellationToken.None)).Items.Select(i => i.AssetCode));

        // Còn thiếu: XQ-01 chưa có lịch kiểm xạ, bốn monitor chưa có lịch hiệu chuẩn.
        var summary = Ok(await service.SummaryAsync(null, CancellationToken.None));
        Assert.Equal((1, 1, 1, 1, 5, 5), Counts(summary));
        Assert.Equal((30, 7), (summary.WarnDays, summary.DueDays));
        Assert.Equal((0, 1, 0, 0, 0, 1), Counts(Ok(await service.SummaryAsync(EquipmentGroup.It, CancellationToken.None))));

        // Khoa Nội chỉ thấy thiết bị của khoa; khoa khác thì không xem được.
        ActAsNurse();
        var ward = Ok(await _ctx.CreateInspectionService().ListAsync(new(null), CancellationToken.None));
        Assert.Equal(["MON-03", "NK-01", "MON-01"], ward.Items.Select(i => i.AssetCode));
        Assert.Equal((0, 1, 1, 1, 4, 4), Counts(Ok(await _ctx.CreateInspectionService().SummaryAsync(null, CancellationToken.None))));
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().ListAsync(new(null, DepartmentId: _imaging.Id), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().ForAssetAsync(overdue.Id, CancellationToken.None)).Error!.Type);

        // Báo đến hạn không được nhiều ngày hơn nhắc trước; cả hai 0 thì chỉ còn hết hạn và không đạt.
        ActAsManager();
        var settings = _ctx.CreateEquipmentSettingsService();
        var tooMany = await settings.UpdateAsync(
            new EquipmentSettingsRequest(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, 0), CancellationToken.None);
        Assert.Equal(
            "Báo đến hạn trước không được nhiều ngày hơn nhắc kiểm định trước.",
            Assert.Single(tooMany.Error!.FieldErrors!["inspectionDueDays"]));
        Ok(await settings.UpdateAsync(
            new EquipmentSettingsRequest(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, 0, 0), CancellationToken.None));
        Assert.Equal(["XQ-01", "MON-03"], Ok(await _ctx.CreateInspectionService().ListAsync(new(null), CancellationToken.None)).Items.Select(i => i.AssetCode));

        // Thiết bị đã thanh lý không còn trong danh sách, số liệu.
        _ctx.Store.Assets.Single(a => a.Id == overdue.Id).SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);
        Assert.Equal(0, Ok(await _ctx.CreateInspectionService().SummaryAsync(null, CancellationToken.None)).Overdue);
    }

    private static (int Overdue, int Due, int DueSoon, int Failed, int Missing, int Active) Counts(InspectionSummaryDto summary) =>
        (summary.Overdue, summary.Due, summary.DueSoon, summary.Failed, summary.Missing, summary.Active);

    private static string[] Missing(PagedResult<MissingInspectionDto> page) => [.. page.Items.Select(i => $"{i.AssetCode}:{i.Kind}")];

    [Fact]
    public async Task Missing_AssetsOfTypesNeedingKindWithoutSchedule_PausedCounts_ScopeFiltersPaging_RemovingKindKeepsSchedules()
    {
        // Quyết định 82: thiết bị thuộc loại cần lịch mà chưa có lịch đó là "chưa lập lịch"; lịch tạm ngưng vẫn tính là đã có.
        var xray = AddAsset("XQ-01", _xray, _imaging);
        var monitor = AddAsset("MON-01", _monitor, _ward);
        var stock = AddAsset("MON-KHO", _monitor, null, AssetStatus.InStock);
        var pc = AddAsset("PC-01", _pc, _ward);
        var old = AddAsset("XQ-CU", _xray, _imaging);
        old.SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);
        var radiation = await ScheduleAsync(xray, Today.AddDays(100), InspectionKind.RadiationSafety);
        Ok(await _ctx.CreateInspectionService().UpdateAsync(radiation.Id, new(12, Today.AddDays(100), false, "Chờ thay bóng"), CancellationToken.None));
        await ScheduleAsync(monitor, Today.AddDays(100), InspectionKind.Calibration);

        var service = _ctx.CreateInspectionService();
        var all = Ok(await service.MissingAsync(new(null), CancellationToken.None));
        Assert.Equal(["MON-01:Verification", "MON-KHO:Verification", "MON-KHO:Calibration", "XQ-01:Verification"], Missing(all));
        Assert.Equal(4, all.TotalCount);
        var first = all.Items[0];
        Assert.Equal(
            (monitor.Id, "Thiết bị MON-01 (giả lập)", "Monitor theo dõi", EquipmentGroup.Medical, "Khoa Nội tổng hợp", AssetStatus.InUse),
            (first.AssetId, first.AssetName, first.TypeName, first.Group, first.DepartmentName, first.AssetStatus));
        Assert.Null(all.Items[1].DepartmentName);
        Assert.Equal(4, Ok(await service.SummaryAsync(null, CancellationToken.None)).Missing);

        Assert.Equal(["MON-KHO:Calibration"], Missing(Ok(await service.MissingAsync(new(null, Kind: InspectionKind.Calibration), CancellationToken.None))));
        Assert.Empty(Missing(Ok(await service.MissingAsync(new(null, Group: EquipmentGroup.It), CancellationToken.None))));
        Assert.Equal(["MON-KHO:Verification", "MON-KHO:Calibration"], Missing(Ok(await service.MissingAsync(new(null, WarehouseOnly: true), CancellationToken.None))));
        Assert.Equal(["XQ-01:Verification"], Missing(Ok(await service.MissingAsync(new(null, DepartmentId: _imaging.Id), CancellationToken.None))));
        Assert.Equal(["MON-01:Verification"], Missing(Ok(await service.MissingAsync(new("sn-mon-01"), CancellationToken.None))));
        var page = Ok(await service.MissingAsync(new(null, Page: 2, PageSize: 3), CancellationToken.None));
        Assert.Equal(["XQ-01:Verification"], Missing(page));
        Assert.Equal(4, page.TotalCount);

        // Hồ sơ thiết bị: các lịch loại thiết bị cần (máy tính không cần lịch nào).
        var monitorCard = Ok(await service.ForAssetAsync(monitor.Id, CancellationToken.None));
        Assert.Equal([InspectionKind.Verification, InspectionKind.Calibration], monitorCard.RequiredKinds);
        Assert.Equal(7, monitorCard.DueDays);
        Assert.Empty(Ok(await service.ForAssetAsync(pc.Id, CancellationToken.None)).RequiredKinds);

        // Khoa Nội: chỉ thiết bị của khoa; không xem kho, khoa khác.
        ActAsNurse();
        var nurse = _ctx.CreateInspectionService();
        Assert.Equal(["MON-01:Verification"], Missing(Ok(await nurse.MissingAsync(new(null), CancellationToken.None))));
        Assert.Equal(1, Ok(await nurse.SummaryAsync(null, CancellationToken.None)).Missing);
        Assert.Equal(ErrorType.Forbidden, (await nurse.MissingAsync(new(null, WarehouseOnly: true), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await nurse.MissingAsync(new(null, DepartmentId: _imaging.Id), CancellationToken.None)).Error!.Type);
        ActAs("khach", null);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().MissingAsync(new(null), CancellationToken.None)).Error!.Type);

        // Lập lịch thì hết thiếu; bỏ hiệu chuẩn ở loại monitor: lịch hiệu chuẩn đã lập vẫn theo dõi, không lập thêm được, không còn thiếu.
        ActAsManager();
        Ok(await _ctx.CreateInspectionService().CreateAsync(new([monitor.Id, stock.Id], InspectionKind.Verification, 12, Today.AddDays(60), null), CancellationToken.None));
        Assert.Equal(["MON-KHO:Calibration", "XQ-01:Verification"], Missing(Ok(await _ctx.CreateInspectionService().MissingAsync(new(null), CancellationToken.None))));
        var catalog = _ctx.CreateEquipmentCatalogService();
        Ok(await catalog.UpdateTypeAsync(
            _monitor.Id, new("MON", "Monitor theo dõi", null, null, null, InspectionKinds: [InspectionKind.Verification]), CancellationToken.None));
        service = _ctx.CreateInspectionService();
        Assert.Equal(["XQ-01:Verification"], Missing(Ok(await service.MissingAsync(new(null), CancellationToken.None))));
        Assert.Contains(
            InspectionKind.Calibration, Ok(await service.ForAssetAsync(monitor.Id, CancellationToken.None)).Schedules.Select(s => s.Kind));
        Assert.Contains(
            "assetIds",
            (await service.CreateAsync(new([stock.Id], InspectionKind.Calibration, 12, Today.AddDays(60), null), CancellationToken.None)).Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Settings_DueDaysUpToWarnDays_StoredWarnDaysBelowDefaultDueDaysClampsDueDays()
    {
        // Quyết định 82: báo đến hạn trước không nhiều hơn nhắc trước (đúng ranh giới).
        ActAsManager();
        var settings = _ctx.CreateEquipmentSettingsService();
        EquipmentSettingsRequest Days(int warn, int due) =>
            new(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, warn, due);
        var tooMany = await settings.UpdateAsync(Days(10, 11), CancellationToken.None);
        Assert.Contains("inspectionDueDays", tooMany.Error!.FieldErrors!.Keys);
        var saved = Ok(await settings.UpdateAsync(Days(10, 10), CancellationToken.None));
        Assert.Equal((10, 10), (saved.Values.InspectionWarnDays, saved.Values.InspectionDueDays));

        // Máy đã đặt nhắc trước 5 ngày từ trước quyết định 82 (chưa có tham số báo đến hạn): đến hạn theo 5 ngày, không theo mặc định 7.
        var before82 = EquipmentSettings.Read([SystemSetting.Create(EquipmentSettings.KeyPrefix + "InspectionWarnDays", "5", _ctx.Clock.UtcNow)]);
        Assert.Equal((5, 5), (before82.InspectionWarnDays, before82.InspectionDueDays));
        var both = EquipmentSettings.Read(
        [
            SystemSetting.Create(EquipmentSettings.KeyPrefix + "InspectionWarnDays", "20", _ctx.Clock.UtcNow),
            SystemSetting.Create(EquipmentSettings.KeyPrefix + "InspectionDueDays", "12", _ctx.Clock.UtcNow),
        ]);
        Assert.Equal((20, 12), (both.InspectionWarnDays, both.InspectionDueDays));
        Assert.Equal((30, 7), (EquipmentSettings.Read([]).InspectionWarnDays, EquipmentSettings.Read([]).InspectionDueDays));
    }

    [Fact]
    public async Task Catalog_TypeInspectionKinds_CreateKeepOnUpdateWithoutKinds_InvalidRejected()
    {
        // Quyết định 82: danh mục loại thiết bị ghi các lịch cần theo dõi; sửa không gửi thì giữ như cũ.
        ActAsManager();
        var catalog = _ctx.CreateEquipmentCatalogService();
        var car = Ok(await catalog.CreateTypeAsync(
            new("OTO", "Xe ô tô", false, 15, null, EquipmentGroup.Facility, [InspectionKind.VoluntaryInsurance, InspectionKind.CompulsoryInsurance]),
            CancellationToken.None));
        Assert.Equal([InspectionKind.CompulsoryInsurance, InspectionKind.VoluntaryInsurance], car.InspectionKinds);
        Assert.Empty(Ok(await catalog.CreateTypeAsync(new("UPS", "Bộ lưu điện", false, 4, null), CancellationToken.None)).InspectionKinds);

        var renamed = Ok(await catalog.UpdateTypeAsync(car.Id, new("OTO", "Xe ô tô con", null, null, null), CancellationToken.None));
        Assert.Equal("Xe ô tô con", renamed.Name);
        Assert.Equal(car.InspectionKinds, renamed.InspectionKinds);
        var cleared = Ok(await catalog.UpdateTypeAsync(car.Id, new("OTO", "Xe ô tô con", null, null, null, InspectionKinds: []), CancellationToken.None));
        Assert.Empty(cleared.InspectionKinds);

        var invalid = await catalog.UpdateTypeAsync(car.Id, new("OTO", "Xe ô tô con", null, null, null, InspectionKinds: [(InspectionKind)7]), CancellationToken.None);
        Assert.Equal(
            "Lịch cần theo dõi chỉ gồm kiểm định, hiệu chuẩn, kiểm xạ, bảo hiểm bắt buộc, bảo hiểm tự nguyện.",
            Assert.Single(invalid.Error!.FieldErrors!["inspectionKinds"]));
        Assert.Contains(
            Ok(await catalog.ListTypesAsync(CancellationToken.None)),
            t => t.Code == "XQ" && t.InspectionKinds.SequenceEqual([InspectionKind.Verification, InspectionKind.RadiationSafety]));
    }

    [Fact]
    public async Task Record_PassMovesDue_FailCanMarkBroken_FieldErrors_TechnicianYes_NurseNo()
    {
        var xray = AddAsset("XQ-01", _xray, _imaging);
        var schedule = await ScheduleAsync(xray, Today.AddDays(-3));

        ActAsNurse();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().RecordAsync(schedule.Id, Pass(Today, Today.AddYears(1)), CancellationToken.None)).Error!.Type);

        ActAsTechnician();
        var service = _ctx.CreateInspectionService();
        var errors = new Dictionary<string, RecordInspectionRequest>
        {
            ["performedOn"] = Pass(Today, Today.AddYears(1)) with { PerformedOn = null },
            ["result"] = Pass(Today, Today.AddYears(1)) with { Result = null },
            ["organization"] = Pass(Today, Today.AddYears(1)) with { Organization = " " },
            ["validUntil"] = Pass(Today, Today.AddYears(1)) with { ValidUntil = null },
        };
        foreach (var (field, bad) in errors)
        {
            Assert.Contains(field, (await service.RecordAsync(schedule.Id, bad, CancellationToken.None)).Error!.FieldErrors!.Keys);
        }

        Assert.Equal(
            "Ngày kiểm định không được sau hôm nay.",
            Assert.Single((await service.RecordAsync(schedule.Id, Pass(Today.AddDays(1), Today.AddYears(1)), CancellationToken.None)).Error!.FieldErrors!["performedOn"]));
        Assert.Contains("validUntil", (await service.RecordAsync(schedule.Id, Pass(Today, Today), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Empty(_ctx.Store.InspectionRecords);

        var passed = Ok(await service.RecordAsync(schedule.Id, Pass(Today.AddDays(-1), new DateOnly(2027, 11, 29)), CancellationToken.None));
        var current = Assert.Single(passed.Schedules);
        Assert.Equal((new DateOnly(2027, 11, 29), InspectionState.Valid, InspectionResult.Pass, "GCN-001/2026", true),
            (current.DueDate, current.State, current.LastResult, current.LastCertificateNumber, current.HasRecords));
        var record = Assert.Single(passed.Records);
        Assert.Equal(("Trung tâm kiểm định (giả lập)", "Người dùng kythuat (giả lập)"), (record.Organization, record.RecordedByName));
        var history = _ctx.Store.AssetEvents.Where(e => e.AssetId == xray.Id).OrderBy(e => e.AtUtc).Last();
        Assert.Equal(
            "Kiểm định: đạt ngày 30/11/2026, hiệu lực đến 29/11/2027; đơn vị Trung tâm kiểm định (giả lập); số GCN-001/2026.",
            history.Description);
        Assert.Equal(("GCN-001/2026", record.Id), (history.ReferenceNumber, history.ReferenceId));
        Assert.True(passed.CanRecord);
        Assert.False(passed.CanManage);

        // Không đạt, chọn chuyển Hỏng: thiết bị đang sử dụng chuyển Hỏng, lịch vào danh sách cần xử lý.
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(5);
        var failed = Ok(await service.RecordAsync(
            schedule.Id, new(Today, InspectionResult.Fail, null, "Trung tâm kiểm định (giả lập)", "BB-02", "Liều chiếu vượt ngưỡng", true), CancellationToken.None));
        Assert.Equal((InspectionState.Failed, Today), (failed.Schedules[0].State, failed.Schedules[0].DueDate));
        Assert.Equal(AssetStatus.Broken, _ctx.Store.Assets.Single(a => a.Id == xray.Id).Status);
        Assert.EndsWith("Thiết bị chuyển hỏng (trước đó đang sử dụng).", _ctx.Store.AssetEvents.Where(e => e.AssetId == xray.Id).OrderBy(e => e.AtUtc).Last().Description, StringComparison.Ordinal);
        Assert.Equal(2, failed.Records.Count);
        Assert.Equal(["XQ-01"], Ok(await service.ListAsync(new(null), CancellationToken.None)).Items.Select(i => i.AssetCode));

        // Ngày trước lần đã ghi bị từ chối; thiết bị đã thanh lý thì không ghi nữa.
        Assert.Contains("performedOn", (await service.RecordAsync(schedule.Id, Pass(Today.AddDays(-5), Today.AddYears(1)), CancellationToken.None)).Error!.FieldErrors!.Keys);
        _ctx.Store.Assets.Single(a => a.Id == xray.Id).SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);
        Assert.Equal(ErrorType.BusinessRule, (await service.RecordAsync(schedule.Id, Pass(Today, Today.AddYears(1)), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Insurance_VehicleRenewal_NoResultNeeded_FailRejected_InsurerTerms_ListedAndCountedWithInspections()
    {
        // Quyết định 77: bảo hiểm xe máy, xe ô tô dùng chung lịch; ghi gia hạn không chọn kết quả; nhắc như kiểm định.
        var car = EquipmentType.Create(
            "OTO", "Xe ô tô", hasStorage: false, 15, _ctx.Clock.UtcNow, EquipmentGroup.Facility,
            [InspectionKind.CompulsoryInsurance, InspectionKind.VoluntaryInsurance]);
        var motorbike = EquipmentType.Create(
            "XM", "Xe máy", hasStorage: false, 10, _ctx.Clock.UtcNow, EquipmentGroup.Facility, [InspectionKind.CompulsoryInsurance]);
        _ctx.Store.EquipmentTypes.AddRange([car, motorbike]);
        var van = AddAsset("OTO-01", car, null, AssetStatus.InStock);
        var scooter = AddAsset("XM-01", motorbike, null, AssetStatus.InStock);
        var xray = AddAsset("XQ-01", _xray, _imaging);

        ActAsManager();
        var service = _ctx.CreateInspectionService();
        var missingDue = (await service.CreateAsync(new([van.Id], InspectionKind.CompulsoryInsurance, 12, null, null), CancellationToken.None)).Error!;
        Assert.Equal("Nhập ngày hết hạn bảo hiểm (theo giấy chứng nhận đang có).", Assert.Single(missingDue.FieldErrors!["dueDate"]));
        Ok(await service.CreateAsync(new([van.Id, scooter.Id], InspectionKind.CompulsoryInsurance, 12, Today.AddDays(14), null), CancellationToken.None));
        Ok(await service.CreateAsync(new([van.Id], InspectionKind.VoluntaryInsurance, 12, Today.AddDays(-2), null), CancellationToken.None));
        Ok(await service.CreateAsync(new([xray.Id], InspectionKind.Verification, 12, Today.AddDays(5), null), CancellationToken.None));
        Assert.Contains(
            "Thêm lịch bảo hiểm bắt buộc: chu kỳ 12 tháng, hạn 15/12/2026.",
            _ctx.Store.AssetEvents.Where(e => e.AssetId == van.Id).Select(e => e.Description));

        // Danh sách cần xử lý gồm cả bảo hiểm (hết hạn, gần hạn) và kiểm định (đến hạn); lọc theo loại; số liệu đếm chung (X-quang
        // còn thiếu lịch kiểm xạ).
        Assert.Equal(
            ["OTO-01:VoluntaryInsurance", "XQ-01:Verification", "OTO-01:CompulsoryInsurance", "XM-01:CompulsoryInsurance"],
            Ok(await service.ListAsync(new(null), CancellationToken.None)).Items.Select(i => $"{i.AssetCode}:{i.Kind}"));
        Assert.Equal(
            ["OTO-01", "XM-01"],
            Ok(await service.ListAsync(new(null, Kind: InspectionKind.CompulsoryInsurance), CancellationToken.None)).Items.Select(i => i.AssetCode).Order(StringComparer.Ordinal));
        Assert.Equal((1, 1, 2, 0, 1, 4), Counts(Ok(await service.SummaryAsync(null, CancellationToken.None))));
        Assert.Equal((1, 0, 2, 0, 0, 3), Counts(Ok(await service.SummaryAsync(EquipmentGroup.Facility, CancellationToken.None))));

        // Ghi gia hạn: không cần kết quả; chữ báo lỗi theo bảo hiểm; không đạt bị từ chối.
        var compulsory = Ok(await service.ForAssetAsync(van.Id, CancellationToken.None)).Schedules.Single(x => x.Kind == InspectionKind.CompulsoryInsurance);
        RecordInspectionRequest Renewal(DateOnly? issuedOn, DateOnly? until, string? insurer = "Công ty bảo hiểm (giả lập)") =>
            new(issuedOn, null, until, insurer, "BH-0001/2026", null, null);
        Assert.Equal(
            "Nhập ngày cấp giấy chứng nhận bảo hiểm.",
            Assert.Single((await service.RecordAsync(compulsory.Id, Renewal(null, Today.AddYears(1)), CancellationToken.None)).Error!.FieldErrors!["performedOn"]));
        Assert.Equal(
            "Nhập công ty bảo hiểm.",
            Assert.Single((await service.RecordAsync(compulsory.Id, Renewal(Today, Today.AddYears(1), " "), CancellationToken.None)).Error!.FieldErrors!["organization"]));
        Assert.Equal(
            "Ngày cấp không được sau hôm nay.",
            Assert.Single((await service.RecordAsync(compulsory.Id, Renewal(Today.AddDays(1), Today.AddYears(1)), CancellationToken.None)).Error!.FieldErrors!["performedOn"]));
        Assert.Equal(
            "Bảo hiểm chỉ ghi lần cấp mới, gia hạn (không có kết quả Không đạt).",
            Assert.Single((await service.RecordAsync(
                compulsory.Id, Renewal(Today, null) with { Result = InspectionResult.Fail, MarkBroken = true }, CancellationToken.None)).Error!.FieldErrors!["result"]));
        Assert.Equal(AssetStatus.InStock, _ctx.Store.Assets.Single(a => a.Id == van.Id).Status);
        Assert.Empty(_ctx.Store.InspectionRecords);

        var renewed = Ok(await service.RecordAsync(compulsory.Id, Renewal(Today, new DateOnly(2027, 12, 15)), CancellationToken.None));
        var schedule = renewed.Schedules.Single(x => x.Kind == InspectionKind.CompulsoryInsurance);
        Assert.Equal((new DateOnly(2027, 12, 15), InspectionState.Valid, InspectionResult.Pass), (schedule.DueDate, schedule.State, schedule.LastResult));
        Assert.Equal(
            "Bảo hiểm bắt buộc: cấp ngày 01/12/2026, hiệu lực đến 15/12/2027; công ty Công ty bảo hiểm (giả lập); số BH-0001/2026.",
            _ctx.Store.AssetEvents.Where(e => e.AssetId == van.Id).OrderBy(e => e.AtUtc).Last().Description);
        Assert.Equal((1, 1, 1, 0, 1, 4), Counts(Ok(await service.SummaryAsync(null, CancellationToken.None))));
    }

    [Fact]
    public async Task Record_Fail_WithoutMarkBroken_KeepsStatus_UnderRepairNeverChanged()
    {
        var monitor = AddAsset("MON-01", _monitor, _ward);
        var repairing = AddAsset("MON-02", _monitor, _ward, AssetStatus.InUse);
        _ctx.Store.Assets.Single(a => a.Id == repairing.Id).SetStatus(AssetStatus.UnderRepair, _ctx.Clock.UtcNow);
        var first = await ScheduleAsync(monitor, Today);
        var second = await ScheduleAsync(repairing, Today);

        var service = _ctx.CreateInspectionService();
        Ok(await service.RecordAsync(first.Id, new(Today, InspectionResult.Fail, null, "Trung tâm (giả lập)", null, null, false), CancellationToken.None));
        Ok(await service.RecordAsync(second.Id, new(Today, InspectionResult.Fail, null, "Trung tâm (giả lập)", null, null, true), CancellationToken.None));
        Assert.Equal(AssetStatus.InUse, _ctx.Store.Assets.Single(a => a.Id == monitor.Id).Status);
        Assert.Equal(AssetStatus.UnderRepair, _ctx.Store.Assets.Single(a => a.Id == repairing.Id).Status);
    }

    [Fact]
    public async Task Update_ChangesLogged_PauseHidesReminder_DeleteOnlyWithoutRecords()
    {
        var monitor = AddAsset("MON-01", _monitor, _ward);
        var schedule = await ScheduleAsync(monitor, Today.AddDays(10));

        ActAsTechnician();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().UpdateAsync(schedule.Id, new(6, null, null, null), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateInspectionService().DeleteAsync(schedule.Id, CancellationToken.None)).Error!.Type);

        ActAsManager();
        var service = _ctx.CreateInspectionService();
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddMinutes(1);
        var updated = Ok(await service.UpdateAsync(schedule.Id, new(6, Today.AddDays(40), false, "Niêm cất chờ điều chuyển"), CancellationToken.None));
        Assert.Equal((6, Today.AddDays(40), false, InspectionState.Paused, "Niêm cất chờ điều chuyển"),
            (updated.Schedules[0].IntervalMonths, updated.Schedules[0].DueDate, updated.Schedules[0].IsActive, updated.Schedules[0].State, updated.Schedules[0].Note));
        Assert.Equal(
            "Sửa lịch kiểm định: chu kỳ 12 → 6 tháng, hạn 11/12/2026 → 10/01/2027, tạm ngưng theo dõi, ghi chú.",
            _ctx.Store.AssetEvents.Where(e => e.AssetId == monitor.Id).OrderBy(e => e.AtUtc).Last().Description);
        Assert.Contains("intervalMonths", (await service.UpdateAsync(schedule.Id, new(0, null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Equal(0, Ok(await service.SummaryAsync(null, CancellationToken.None)).Active);

        // Lịch tạm ngưng không ghi kết quả được; theo dõi lại rồi ghi; đã có kết quả thì không xóa được.
        Assert.Contains("performedOn", (await service.RecordAsync(schedule.Id, Pass(Today, Today.AddYears(1)), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Ok(await service.UpdateAsync(schedule.Id, new(null, null, true, "Niêm cất chờ điều chuyển"), CancellationToken.None));
        Ok(await service.RecordAsync(schedule.Id, Pass(Today, Today.AddMonths(6)), CancellationToken.None));
        Assert.Equal(ErrorType.BusinessRule, (await service.DeleteAsync(schedule.Id, CancellationToken.None)).Error!.Type);

        var other = await ScheduleAsync(monitor, Today, InspectionKind.Calibration);
        var deleted = Ok(await service.DeleteAsync(other.Id, CancellationToken.None));
        Assert.Equal([InspectionKind.Verification], deleted.Schedules.Select(s => s.Kind));
        Assert.Equal(ErrorType.NotFound, (await service.DeleteAsync(other.Id, CancellationToken.None)).Error!.Type);
    }
}
