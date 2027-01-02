using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91): Phòng TCKT tính hao mòn năm theo bộ quy định áp dụng cho năm
/// đó, chốt, mở chốt có lý do; tài sản dưới tiêu chuẩn là công cụ dụng cụ; tài sản thiếu thông tin chặn chốt; quy định đổi thì lập bộ
/// mới, năm đã chốt giữ nguyên; nguyên giá, số dư đầu kỳ, thay đổi nguyên giá; phòng quản lý thiết bị chỉ xem. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentDepreciationServiceTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly EquipmentType _pc;
    private readonly EquipmentType _pump;
    private readonly EquipmentType _unmapped;
    private readonly DepreciationRegulation _tt141;
    private readonly Dictionary<string, DepreciationCategory> _categories;

    public EquipmentDepreciationServiceTests()
    {
        SetToday(2026, 12, 15);
        _ctx.Store.Departments.Add(_ward);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _pump = EquipmentType.Create("BTD", "Bơm tiêm điện", hasStorage: false, 8, _ctx.Clock.UtcNow, EquipmentGroup.Medical);
        _unmapped = EquipmentType.Create("KHAC", "Thiết bị chưa gắn", hasStorage: false, 5, _ctx.Clock.UtcNow, EquipmentGroup.Facility);
        _ctx.Store.EquipmentTypes.AddRange([_pc, _pump, _unmapped]);
        _tt141 = DepreciationRegulation.Create(DepreciationDefaults.Regulation, _ctx.Clock.UtcNow);
        _ctx.Store.DepreciationRegulations.Add(_tt141);
        _categories = DepreciationDefaults.Categories.Select(c => DepreciationCategory.Create(_tt141.Id, c)).ToDictionary(c => c.Code);
        _ctx.Store.DepreciationCategories.AddRange(_categories.Values);
        _ctx.Store.DepreciationMappings.Add(DepreciationTypeMapping.Create(_tt141.Id, _pc.Id, _categories["MM3"].Id));
        _ctx.Store.DepreciationMappings.Add(DepreciationTypeMapping.Create(_tt141.Id, _pump.Id, _categories["MM5"].Id));
    }

    private void SetToday(int year, int month, int day) => _ctx.Clock.UtcNow = new DateTimeOffset(year, month, day, 9, 0, 0, Vn);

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

    private DepreciationService AsFinance()
    {
        ActAs("tckt", null, Permissions.EquipmentFinance);
        return _ctx.CreateDepreciationService();
    }

    private DepreciationService AsManager()
    {
        ActAs("cntt", null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);
        return _ctx.CreateDepreciationService();
    }

    private Asset AddAsset(string code, EquipmentType type, decimal cost, int? inServiceYear, AssetStatus status = AssetStatus.InUse)
    {
        DateOnly? inService = inServiceYear is { } year ? new DateOnly(year, 3, 10) : null;
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", type.Id, null, null, $"SN-{code}", _ward.Id, null, null, inService, inService, cost, null, null, null, null),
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

    private static void Fails<T>(Result<T> result, ErrorType type, string? code = null)
    {
        Assert.True(result.IsFailure, "Thao tác phải bị từ chối.");
        Assert.Equal(type, result.Error!.Type);
        if (code is not null)
        {
            Assert.Equal(code, result.Error.Code);
        }
    }

    private async Task<List<DepreciationLineDto>> LinesAsync(DepreciationService service, int year) =>
        [.. Ok(await service.ListLinesAsync(year, new(null, null, null, null, null, 1, 200), CancellationToken.None)).Items];

    private static SaveAssetFinanceRequest Finance(
        int? openingYear = null, decimal? opening = null, int? life = null, string? category = null, decimal? cost = null, int? startYear = null,
        AssetAccountingKind kind = AssetAccountingKind.Auto) =>
        new(kind, category, life, startYear, openingYear, opening, cost, null);

    [Fact]
    public async Task Compute_ClassifiesAndCalculates_ByTheRegulationOfTheYear()
    {
        var pc = AddAsset("PC-01", _pc, 21_000_000m, 2026);
        var old = AddAsset("PC-02", _pc, 20_000_000m, 2022);
        AddAsset("PC-03", _pc, 9_999_999m, 2026);
        var special = AddAsset("BTD-01", _pump, 10_000_000m, 2020);
        var pending = AddAsset("BTD-02", _pump, 30_000_000m, 2026, AssetStatus.Broken);
        pending.SetStatus(AssetStatus.PendingDisposal, _ctx.Clock.UtcNow);
        var service = AsFinance();
        Ok(await service.SaveFinanceAsync(old.Id, Finance(2025, 16_000_000m), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(special.Id, Finance(kind: AssetAccountingKind.Special), CancellationToken.None));

        var year = Ok(await service.ComputeAsync(2026, CancellationToken.None));
        var lines = (await LinesAsync(service, 2026)).ToDictionary(l => l.AssetCode);

        Assert.Equal((false, DepreciationPeriodStatus.Draft, 1, 0), (year.Estimated, year.Period!.Status, year.ToolCount, year.MissingCount));
        Assert.Equal("Thông tư 141/2025/TT-BTC", year.RegulationName);
        Assert.Equal(["BTD-01", "BTD-02", "PC-01", "PC-02"], lines.Keys.Order(StringComparer.Ordinal));
        // Máy mới 2026: 21.000.000 × 14,29% = 3.000.900; tăng trong năm bằng nguyên giá.
        var first = lines["PC-01"];
        Assert.Equal(
            (3_000_900m, 3_000_900m, 17_999_100m, DepreciationBasis.Rate, 21_000_000m, "MM3", 7, 14.29m),
            (first.Amount, first.ClosingAccumulated, first.RemainingValue, first.Basis, first.CostIncrease, first.CategoryCode, first.LifeYears, first.RatePercent));
        // Máy có từ 2022: (20.000.000 − 16.000.000) ÷ (7 − 4) = 1.333.333 (khoản 1 Điều 18).
        var transition = lines["PC-02"];
        Assert.Equal(
            (16_000_000m, 1_333_333m, 17_333_333m, 2_666_667m, DepreciationBasis.Transition, 0m),
            (transition.OpeningAccumulated, transition.Amount, transition.ClosingAccumulated, transition.RemainingValue, transition.Basis, transition.CostIncrease));
        Assert.Equal((AssetClassification.Special, 0m, DepreciationBasis.Special), (lines["BTD-01"].Classification, lines["BTD-01"].Amount, lines["BTD-01"].Basis));
        Assert.Equal((0m, DepreciationBasis.NotUsable, EquipmentGroup.Medical), (lines["BTD-02"].Amount, lines["BTD-02"].Basis, lines["BTD-02"].Group));
        Assert.Equal((4, 81_000_000m, 4_334_233m), (year.Total.Count, year.Total.Cost, year.Total.Amount));
        Assert.Equal(["Máy móc, thiết bị"], year.ByCategoryGroup.Select(t => t.Name));
        Assert.Equal(["Khoa Nội tổng hợp"], year.ByDepartment.Select(t => t.Name));
        Assert.Single(Ok(await service.ListLinesAsync(2026, new("pc-02", EquipmentGroup.It, _ward.Id, "Máy móc, thiết bị", DepreciationBasis.Transition, 1, 20), CancellationToken.None)).Items);
        Assert.Empty(Ok(await service.ListLinesAsync(2026, new(null, EquipmentGroup.Facility, null, null, null, 1, 20), CancellationToken.None)).Items);
        Assert.Equal(pc.Id, first.AssetId);
    }

    [Fact]
    public async Task MissingInformation_BlocksClose_UntilFixedAndRecomputed()
    {
        var unmapped = AddAsset("KH-01", _unmapped, 15_000_000m, 2026);
        var noOpening = AddAsset("PC-10", _pc, 20_000_000m, 2023);
        var noDate = AddAsset("PC-11", _pc, 20_000_000m, null);
        var specialized = AddAsset("BTD-10", _pump, 50_000_000m, 2026);
        var tooMuch = AddAsset("PC-12", _pc, 12_000_000m, 2024);
        var service = AsFinance();
        Ok(await service.SaveFinanceAsync(specialized.Id, Finance(category: "MM4"), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(tooMuch.Id, Finance(2025, 12_000_000m), CancellationToken.None));
        tooMuch.SetCost(11_000_000m, _ctx.Clock.UtcNow);

        var year = Ok(await service.ComputeAsync(2026, CancellationToken.None));
        var lines = (await LinesAsync(service, 2026)).ToDictionary(l => l.AssetCode);

        Assert.Equal(5, year.MissingCount);
        Assert.All(lines.Values, l => Assert.Equal((DepreciationBasis.Missing, 0m), (l.Basis, l.Amount)));
        Assert.Contains("chưa gắn loại tài sản", lines["KH-01"].Issue, StringComparison.Ordinal);
        Assert.Contains("31/12/2025", lines["PC-10"].Issue, StringComparison.Ordinal);
        Assert.Contains("ngày đưa vào sử dụng", lines["PC-11"].Issue, StringComparison.Ordinal);
        Assert.Contains("thời gian sử dụng riêng", lines["BTD-10"].Issue, StringComparison.Ordinal);
        Assert.Contains("lớn hơn nguyên giá", lines["PC-12"].Issue, StringComparison.Ordinal);
        Fails(await service.CloseAsync(2026, CancellationToken.None), ErrorType.BusinessRule, "equipment.depreciation_missing");

        Ok(await service.SaveMappingsAsync(_tt141.Id, new([new(_unmapped.Id, _categories["HHK"].Id)]), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(noOpening.Id, Finance(2025, 8_000_000m), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(noDate.Id, Finance(startYear: 2026), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(specialized.Id, Finance(category: "MM4", life: 10), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(tooMuch.Id, Finance(2025, 11_000_000m), CancellationToken.None));
        Assert.Equal(0, Ok(await service.ComputeAsync(2026, CancellationToken.None)).MissingCount);
        lines = (await LinesAsync(service, 2026)).ToDictionary(l => l.AssetCode);

        Assert.Equal(5, _ctx.Store.DepreciationLines.Count);
        Assert.Equal((1_875_000m, "HHK"), (lines["KH-01"].Amount, lines["KH-01"].CategoryCode));
        // 2023 → 2026 đã dùng 3 năm, còn 4 năm: (20.000.000 − 8.000.000) ÷ 4.
        Assert.Equal(3_000_000m, lines["PC-10"].Amount);
        Assert.Equal(2_858_000m, lines["PC-11"].Amount);
        // Thời gian sử dụng riêng 10 năm: 50.000.000 ÷ 10; tỷ lệ hiển thị 10%.
        Assert.Equal((5_000_000m, 10, 10m), (lines["BTD-10"].Amount, lines["BTD-10"].LifeYears, lines["BTD-10"].RatePercent));
        Assert.Equal((0m, DepreciationBasis.FullyDepreciated), (lines["PC-12"].Amount, lines["PC-12"].Basis));
        Assert.True(Ok(await service.CloseAsync(2026, CancellationToken.None)).Period!.Status == DepreciationPeriodStatus.Closed);
    }

    [Fact]
    public async Task ClosedYear_KeepsItsNumbers_WhenANewRegulationAppliesFromTheNextYear()
    {
        var pc = AddAsset("PC-01", _pc, 21_000_000m, 2026);
        var service = AsFinance();
        Ok(await service.ComputeAsync(2026, CancellationToken.None));
        Ok(await service.CloseAsync(2026, CancellationToken.None));

        // Bộ quy định đã dùng để chốt thì khóa: không sửa danh mục, tiêu chuẩn; lập bộ mới cho năm sau.
        Fails(await service.SaveCategoryAsync(_tt141.Id, _categories["MM3"].Id, new("MM3", "Máy vi tính", "Máy móc, thiết bị", 5, 20m, 120), CancellationToken.None), ErrorType.BusinessRule, "equipment.regulation_locked");
        Fails(await service.UpdateRegulationAsync(_tt141.Id, Request("Sửa (giả lập)", 2026), CancellationToken.None), ErrorType.BusinessRule, "equipment.regulation_locked");
        Fails(await service.SaveMappingsAsync(_tt141.Id, new([]), CancellationToken.None), ErrorType.BusinessRule, "equipment.regulation_locked");
        Assert.False(await service.DeleteRegulationAsync(_tt141.Id, CancellationToken.None) is { IsSuccess: true });
        Fails(await service.CreateRegulationAsync(Request("Trùng năm (giả lập)", 2026), CancellationToken.None), ErrorType.Conflict);
        Fails(await service.CreateRegulationAsync(Request("Trước năm đã chốt (giả lập)", 2025), CancellationToken.None), ErrorType.BusinessRule, "equipment.regulation_year_closed");

        var created = Ok(await service.CreateRegulationAsync(Request("Quy định mới (giả lập)", 2027, copyFrom: _tt141.Id, minCost: 30_000_000m), CancellationToken.None));
        Assert.Equal((17, true, false), (created.Categories.Count, created.CanManage, created.Regulation.Locked));
        Assert.Equal(created.Categories.Single(c => c.Code == "MM3").Id, created.Mappings.Single(m => m.TypeId == _pc.Id).CategoryId);
        var regulations = Ok(await service.ListRegulationsAsync(CancellationToken.None));
        Assert.Equal([(2027, (int?)null, false), (2026, 2026, true)], regulations.Select(r => (r.AppliesFromYear, r.AppliesToYear, r.Locked)));
        Assert.Equal([2026], regulations[1].ClosedYears);
        // Bộ mới đổi máy vi tính về 5 năm, 20% và nâng tiêu chuẩn lên 30 triệu rồi hạ lại 10 triệu.
        var mm3 = created.Categories.Single(c => c.Code == "MM3");
        Ok(await service.SaveCategoryAsync(created.Regulation.Id, mm3.Id, new("MM3", mm3.Name, mm3.GroupName, 5, 20m, mm3.SortOrder), CancellationToken.None));

        SetToday(2027, 12, 15);
        var estimate = Ok(await service.GetYearAsync(2027, CancellationToken.None));
        Assert.Equal((true, 0, 1, "Quy định mới (giả lập)"), (estimate.Estimated, estimate.Total.Count, estimate.ToolCount, estimate.RegulationName));
        // Tên chưa có số văn bản thì nhãn ghi thêm số văn bản; tên đã có (Thông tư 141/2025/TT-BTC) thì không ghi lặp.
        Ok(await service.UpdateRegulationAsync(created.Regulation.Id, Request("Quy định mới (giả lập)", 2027) with { DocumentNumber = "99/2026/TT-BTC" }, CancellationToken.None));
        var year = Ok(await service.ComputeAsync(2027, CancellationToken.None));
        var line2027 = (await LinesAsync(service, 2027)).Single();
        var line2026 = (await LinesAsync(service, 2026)).Single();

        // Năm 2026 giữ nguyên theo Thông tư 141: 7 năm, 3.000.900.
        Assert.Equal((3_000_900m, 7, 14.29m), (line2026.Amount, line2026.LifeYears, line2026.RatePercent));
        Assert.Equal("Thông tư 141/2025/TT-BTC", Ok(await service.GetYearAsync(2026, CancellationToken.None)).RegulationName);
        // Năm 2027 theo bộ mới (5 năm): đã dùng 1 năm, còn 4 năm: (21.000.000 − 3.000.900) ÷ 4 = 4.499.775.
        Assert.Equal("Quy định mới (giả lập) (99/2026/TT-BTC)", year.RegulationName);
        Assert.Equal((3_000_900m, 4_499_775m, 5, 20m, DepreciationBasis.Transition), (line2027.OpeningAccumulated, line2027.Amount, line2027.LifeYears, line2027.RatePercent, line2027.Basis));
        Assert.Equal(pc.Id, line2027.AssetId);
    }

    private static SaveDepreciationRegulationRequest Request(string name, int year, Guid? copyFrom = null, decimal minCost = 10_000_000m) =>
        new(name, null, new DateOnly(year, 1, 1), year, minCost, 1, DepreciationTransitionMethod.RemainingValueOverRemainingYears, null, copyFrom);

    [Fact]
    public async Task Periods_MustBeComputedInOrder_ReopenNeedsReason_DraftCanBeDeleted()
    {
        AddAsset("PC-01", _pc, 21_000_000m, 2026);
        var service = AsFinance();

        Fails(await service.ComputeAsync(2027, CancellationToken.None), ErrorType.BusinessRule);
        Fails(await service.ComputeAsync(2025, CancellationToken.None), ErrorType.BusinessRule);
        Fails(await service.CloseAsync(2026, CancellationToken.None), ErrorType.BusinessRule, "equipment.depreciation_not_computed");
        Assert.Equal((true, true, (string?)null), await Flags(service, 2026));
        Ok(await service.ComputeAsync(2026, CancellationToken.None));
        Ok(await service.ComputeAsync(2026, CancellationToken.None));
        Assert.Single(_ctx.Store.DepreciationLines);

        SetToday(2027, 12, 15);
        Fails(await service.ComputeAsync(2027, CancellationToken.None), ErrorType.BusinessRule);
        Assert.Contains("Chốt hao mòn năm 2026", (await Flags(service, 2027)).Reason, StringComparison.Ordinal);
        Ok(await service.CloseAsync(2026, CancellationToken.None));
        Fails(await service.ComputeAsync(2026, CancellationToken.None), ErrorType.BusinessRule);
        Assert.False((await service.DeletePeriodAsync(2026, CancellationToken.None)).IsSuccess);
        Fails(await service.ReopenAsync(2026, new(" "), CancellationToken.None), ErrorType.Validation);
        Ok(await service.ComputeAsync(2027, CancellationToken.None));
        // Đã có kỳ 2027: không mở chốt 2026.
        Fails(await service.ReopenAsync(2026, new("Sửa số dư (giả lập)"), CancellationToken.None), ErrorType.BusinessRule, "equipment.depreciation_later_exists");
        Assert.True((await service.DeletePeriodAsync(2027, CancellationToken.None)).IsSuccess);
        Assert.Single(_ctx.Store.DepreciationLines);
        var reopened = Ok(await service.ReopenAsync(2026, new("Sửa số dư (giả lập)"), CancellationToken.None));
        Assert.Equal((DepreciationPeriodStatus.Draft, "Sửa số dư (giả lập)"), (reopened.Period!.Status, reopened.Period.ReopenReason));
        Assert.Equal([2026], Ok(await service.ListPeriodsAsync(CancellationToken.None)).Select(p => p.Year));
    }

    private static async Task<(bool Estimated, bool CanCompute, string? Reason)> Flags(DepreciationService service, int year)
    {
        var dto = Ok(await service.GetYearAsync(year, CancellationToken.None));
        return (dto.Estimated, dto.CanCompute, dto.ComputeBlockedReason);
    }

    [Fact]
    public async Task CostChange_UpdatesCostAndFollowingYears_ClosedYearsStay_LatestCanBeDeleted()
    {
        var pump = AddAsset("BTD-01", _pump, 20_000_000m, 2026);
        var service = AsFinance();
        Ok(await service.ComputeAsync(2026, CancellationToken.None));
        Ok(await service.CloseAsync(2026, CancellationToken.None));
        SetToday(2027, 12, 15);

        Fails(await service.AddCostChangeAsync(pump.Id, new(new DateOnly(2026, 12, 1), CostChangeReason.AddPart, 5_000_000m, "BB-01", null), CancellationToken.None), ErrorType.BusinessRule, "equipment.cost_change_closed");
        Fails(await service.AddCostChangeAsync(pump.Id, new(new DateOnly(2027, 6, 1), CostChangeReason.AddPart, 0, null, null), CancellationToken.None), ErrorType.Validation);
        var dto = Ok(await service.AddCostChangeAsync(pump.Id, new(new DateOnly(2027, 6, 1), CostChangeReason.AddPart, 5_000_000m, "BB-01/2027", null), CancellationToken.None));

        Assert.Equal((25_000_000m, 25_000_000m), (dto.Cost, pump.Cost));
        var change = Assert.Single(dto.CostChanges);
        Assert.Equal((20_000_000m, 25_000_000m, true, "Người dùng tckt (giả lập)"), (change.CostBefore, change.CostAfter, change.CanDelete, change.RecordedByName));
        Assert.Contains(_ctx.Store.AssetEvents, e => e.AssetId == pump.Id && e.Description.Contains("Thay đổi nguyên giá ngày 01/06/2027", StringComparison.Ordinal));
        Fails(await service.AddCostChangeAsync(pump.Id, new(new DateOnly(2027, 5, 1), CostChangeReason.Other, 1_000m, null, null), CancellationToken.None), ErrorType.Validation);
        // Ước tính 2027 trên hồ sơ: 25.000.000 × 20% = 5.000.000 (khoản 7 Điều 14); năm 2026 đã chốt vẫn 4.000.000 trên nguyên giá 20.000.000.
        Assert.Equal((2027, 5_000_000m, 5_000_000m, 0m), (dto.Year, dto.Current!.Amount, dto.Current.CostIncrease, dto.Current.CostDecrease));
        Assert.Equal([(2027, false, true), (2026, true, false)], dto.Years.Select(y => (y.Year, y.Closed, y.Estimated)));
        Assert.Equal((4_000_000m, 20_000_000m), (dto.Years[1].Line.Amount, dto.Years[1].Line.Cost));
        Assert.Equal(2026, dto.LastClosedYear);

        // Tài sản đã có năm chốt: nguyên giá, số dư đầu kỳ, năm bắt đầu không sửa trực tiếp; phòng quản lý thiết bị cũng không sửa nguyên giá.
        Fails(await service.SaveFinanceAsync(pump.Id, Finance(cost: 30_000_000m), CancellationToken.None), ErrorType.BusinessRule, "equipment.finance_locked");
        Fails(await service.SaveFinanceAsync(pump.Id, Finance(2025, 1_000_000m), CancellationToken.None), ErrorType.BusinessRule, "equipment.finance_locked");
        Ok(await service.SaveFinanceAsync(pump.Id, Finance(life: 8), CancellationToken.None));
        ActAs("cntt", null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);
        var update = await _ctx.CreateAssetService().UpdateAsync(
            pump.Id,
            new SaveAssetRequest(pump.Code, pump.Name, pump.TypeId, null, null, pump.SerialNumber, pump.DepartmentId, null, null, pump.Status, pump.PurchaseDate, pump.InServiceDate, 26_000_000m, null, null, null, null, null),
            CancellationToken.None);
        Fails(update, ErrorType.BusinessRule, "equipment.cost_locked");

        service = AsFinance();
        var removed = Ok(await service.DeleteCostChangeAsync(pump.Id, change.Id, CancellationToken.None));
        Assert.Equal((20_000_000m, 0), (removed.Cost, removed.CostChanges.Count));
        Fails(await service.DeleteCostChangeAsync(pump.Id, change.Id, CancellationToken.None), ErrorType.NotFound);
    }

    [Fact]
    public async Task CostAtYearEnd_IgnoresLaterChanges_DisposedAssetLeavesTheBooks()
    {
        var pump = AddAsset("BTD-01", _pump, 20_000_000m, 2026);
        var gone = AddAsset("BTD-02", _pump, 40_000_000m, 2026);
        var service = AsFinance();
        SetToday(2027, 3, 1);
        Ok(await service.AddCostChangeAsync(pump.Id, new(new DateOnly(2027, 2, 1), CostChangeReason.Dismantle, -5_000_000m, null, null), CancellationToken.None));

        // Tính năm 2026 sau khi nguyên giá giảm năm 2027: nguyên giá cuối 2026 vẫn 20.000.000.
        Ok(await service.ComputeAsync(2026, CancellationToken.None));
        var lines2026 = (await LinesAsync(service, 2026)).ToDictionary(l => l.AssetCode);
        Assert.Equal((20_000_000m, 4_000_000m), (lines2026["BTD-01"].Cost, lines2026["BTD-01"].Amount));
        Ok(await service.CloseAsync(2026, CancellationToken.None));

        gone.SetStatus(AssetStatus.Disposed, _ctx.Clock.UtcNow);
        var year2027 = Ok(await service.ComputeAsync(2027, CancellationToken.None));
        var lines2027 = (await LinesAsync(service, 2027)).ToDictionary(l => l.AssetCode);
        // 2027: nguyên giá 15.000.000 (giảm 5.000.000) × 20% = 3.000.000; tài sản thanh lý trong năm ghi giảm, không tính.
        Assert.Equal((15_000_000m, 5_000_000m, 3_000_000m), (lines2027["BTD-01"].Cost, lines2027["BTD-01"].CostDecrease, lines2027["BTD-01"].Amount));
        Assert.Equal((DepreciationBasis.Disposed, 0m, 40_000_000m, 0m), (lines2027["BTD-02"].Basis, lines2027["BTD-02"].Amount, lines2027["BTD-02"].CostDecrease, lines2027["BTD-02"].RemainingValue));
        Assert.Equal((15_000_000m, 8_000_000m), (year2027.Total.Cost, year2027.Total.RemainingValue));
        Ok(await service.CloseAsync(2027, CancellationToken.None));
        SetToday(2028, 12, 15);
        Assert.Equal(["BTD-01"], (await LinesAsync(service, 2028)).Select(l => l.AssetCode));
    }

    [Fact]
    public async Task Alerts_ListFullyDepreciatedAndExpiringAssets()
    {
        var done = AddAsset("PC-01", _pc, 12_000_000m, 2018);
        var expiring = AddAsset("PC-02", _pc, 14_000_000m, 2021);
        var fresh = AddAsset("PC-03", _pc, 14_000_000m, 2026);
        var service = AsFinance();
        Ok(await service.SaveFinanceAsync(done.Id, Finance(2025, 12_000_000m), CancellationToken.None));
        Ok(await service.SaveFinanceAsync(expiring.Id, Finance(2025, 10_000_000m), CancellationToken.None));

        var alerts = Ok(await AsManager().AlertsAsync(null, CancellationToken.None));

        Assert.Equal((2026, 1, 1), (alerts.Year, alerts.FullyDepreciatedCount, alerts.ExpiringCount));
        Assert.Equal([("PC-01", true, (int?)2024), ("PC-02", false, 2027)], alerts.Items.Select(a => (a.AssetCode, a.FullyDepreciated, a.EndYear)));
        Assert.Empty(Ok(await service.AlertsAsync(EquipmentGroup.Medical, CancellationToken.None)).Items);
        Assert.DoesNotContain(alerts.Items, a => a.AssetId == fresh.Id);
    }

    [Fact]
    public async Task ExactlyAtTheThresholds_IsAFixedAsset()
    {
        // Thông tư 141: nguyên giá TỪ 10.000.000 đ và thời gian sử dụng TỪ 1 năm trở lên là tài sản cố định.
        var atCost = AddAsset("PC-01", _pc, 10_000_000m, 2026);
        var oneYear = AddAsset("BTD-01", _pump, 12_000_000m, 2026);
        var service = AsFinance();
        Ok(await service.SaveFinanceAsync(oneYear.Id, Finance(life: 1, category: "MM4"), CancellationToken.None));

        Assert.Equal(AssetClassification.FixedAsset, Ok(await service.GetAssetAsync(atCost.Id, CancellationToken.None)).Classification);
        var detail = Ok(await service.GetAssetAsync(oneYear.Id, CancellationToken.None));
        Assert.Equal((AssetClassification.FixedAsset, 12_000_000m), (detail.Classification, detail.Current!.Amount));
        Assert.Equal(0, Ok(await service.GetYearAsync(2026, CancellationToken.None)).ToolCount);
    }

    [Fact]
    public async Task OnlyFinanceManages_EquipmentDepartmentsAndDirectorView_OthersHaveNoAccess()
    {
        var pc = AddAsset("PC-01", _pc, 21_000_000m, 2026);
        var tool = AddAsset("PC-02", _pc, 2_000_000m, 2026);
        var manager = AsManager();

        Assert.False(Ok(await manager.GetYearAsync(2026, CancellationToken.None)).CanManage);
        Assert.Equal(AssetClassification.Tool, Ok(await manager.GetAssetAsync(tool.Id, CancellationToken.None)).Classification);
        var detail = Ok(await manager.GetAssetAsync(pc.Id, CancellationToken.None));
        Assert.Equal((AssetClassification.FixedAsset, false, 3_000_900m, 17), (detail.Classification, detail.CanManage, detail.Current!.Amount, detail.Categories.Count));
        Assert.False(Ok(await manager.GetRegulationAsync(_tt141.Id, CancellationToken.None)).CanManage);
        Fails(await manager.ComputeAsync(2026, CancellationToken.None), ErrorType.Forbidden);
        Fails(await manager.CloseAsync(2026, CancellationToken.None), ErrorType.Forbidden);
        Fails(await manager.ReopenAsync(2026, new("x"), CancellationToken.None), ErrorType.Forbidden);
        Fails(await manager.SaveFinanceAsync(pc.Id, Finance(), CancellationToken.None), ErrorType.Forbidden);
        Fails(await manager.AddCostChangeAsync(pc.Id, new(new DateOnly(2026, 6, 1), CostChangeReason.AddPart, 1_000m, null, null), CancellationToken.None), ErrorType.Forbidden);
        Fails(await manager.CreateRegulationAsync(Request("x", 2030), CancellationToken.None), ErrorType.Forbidden);
        Fails(await manager.SaveCategoryAsync(_tt141.Id, null, new("X", "x", "x", 5, null, 0), CancellationToken.None), ErrorType.Forbidden);
        Assert.False((await manager.DeletePeriodAsync(2026, CancellationToken.None)).IsSuccess);
        Assert.False((await manager.DeleteRegulationAsync(_tt141.Id, CancellationToken.None)).IsSuccess);

        ActAs("lanhdao", null, Permissions.EquipmentDirector);
        Assert.Equal(1, Ok(await _ctx.CreateDepreciationService().GetYearAsync(2026, CancellationToken.None)).Total.Count);
        foreach (var permissions in new[] { new[] { Permissions.EquipmentReport }, [Permissions.EquipmentRepair, Permissions.EquipmentReport], [Permissions.EquipmentApprove] })
        {
            ActAs("khac", _ward.Id, permissions);
            var service = _ctx.CreateDepreciationService();
            Fails(await service.GetYearAsync(2026, CancellationToken.None), ErrorType.Forbidden);
            Fails(await service.ListLinesAsync(2026, new(null, null, null, null, null, 1, 20), CancellationToken.None), ErrorType.Forbidden);
            Fails(await service.GetAssetAsync(pc.Id, CancellationToken.None), ErrorType.Forbidden);
            Fails(await service.ListRegulationsAsync(CancellationToken.None), ErrorType.Forbidden);
            Fails(await service.AlertsAsync(null, CancellationToken.None), ErrorType.Forbidden);
            Fails(await service.ListPeriodsAsync(CancellationToken.None), ErrorType.Forbidden);
        }

        // Phòng TCKT xem được hồ sơ mọi thiết bị (chỉ xem).
        ActAs("tckt", null, Permissions.EquipmentFinance);
        Assert.True(EquipmentAccess.SeesAll(_ctx.CurrentUser));
    }

    [Fact]
    public async Task Regulation_CategoriesAndMappings_AreEditableUntilUsedForAClosedYear()
    {
        var service = AsFinance();

        var added = Ok(await service.SaveCategoryAsync(_tt141.Id, null, new("yt1", "Thiết bị y tế (giả lập)", "Máy móc, thiết bị", 8, null, 135), CancellationToken.None));
        var category = added.Categories.Single(c => c.Code == "YT1");
        Assert.Equal((18, 12.5m), (added.Categories.Count, category.RatePercent));
        Fails(await service.SaveCategoryAsync(_tt141.Id, null, new("YT1", "Trùng mã", "Nhóm", 5, null, 0), CancellationToken.None), ErrorType.Conflict);
        Fails(await service.SaveCategoryAsync(_tt141.Id, null, new("YT2", "", "Nhóm", 5, null, 0), CancellationToken.None), ErrorType.Validation);
        Fails(await service.SaveMappingsAsync(_tt141.Id, new([new(Guid.NewGuid(), category.Id)]), CancellationToken.None), ErrorType.Validation);
        var mapped = Ok(await service.SaveMappingsAsync(_tt141.Id, new([new(_pump.Id, category.Id), new(_pc.Id, null)]), CancellationToken.None));
        Assert.Equal([(_pump.Id, (Guid?)category.Id), (_pc.Id, null), (_unmapped.Id, null)], mapped.Mappings.Select(m => (m.TypeId, m.CategoryId)).OrderByDescending(m => m.CategoryId));
        // Xóa loại tài sản thì bỏ gắn các loại thiết bị đang gắn vào đó.
        var deleted = Ok(await service.DeleteCategoryAsync(_tt141.Id, category.Id, CancellationToken.None));
        Assert.Equal((17, 0), (deleted.Categories.Count, deleted.Mappings.Count(m => m.CategoryId is not null)));
        Fails(await service.SaveFinanceAsync(AddAsset("PC-01", _pc, 1, 2026).Id, Finance(category: "KHONG-CO"), CancellationToken.None), ErrorType.Validation);

        var draft = Ok(await service.CreateRegulationAsync(Request("Bộ lập nhầm (giả lập)", 2030), CancellationToken.None));
        Assert.Empty(draft.Categories);
        Assert.True((await service.DeleteRegulationAsync(draft.Regulation.Id, CancellationToken.None)).IsSuccess);
        Assert.Single(_ctx.Store.DepreciationRegulations);
    }
}
