using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Báo cáo hao mòn tài sản cố định (quyết định 91): bảng tính hao mòn năm (Excel, PDF có chỗ ký), sổ tài sản cố định, thẻ tài sản cố
/// định, danh sách tài sản đã tính đủ hao mòn; nhập nguyên giá và số dư đầu kỳ, danh mục loại tài sản từ Excel (kiểm tra cả file, có
/// lỗi thì không ghi dòng nào). Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentDepreciationReportTests
{
    private const string Machinery = "Máy móc, thiết bị";
    private const string Intangible = "Tài sản cố định vô hình";
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly EquipmentType _pc;
    private readonly EquipmentType _software;
    private readonly DepreciationRegulation _tt141;
    private readonly Asset _new;
    private readonly Asset _old;

    public EquipmentDepreciationReportTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 15, 9, 0, 0, Vn);
        _ctx.Store.Departments.Add(_ward);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _software = EquipmentType.Create("PM", "Phần mềm", hasStorage: false, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.AddRange([_pc, _software]);
        _tt141 = DepreciationRegulation.Create(DepreciationDefaults.Regulation, _ctx.Clock.UtcNow);
        _ctx.Store.DepreciationRegulations.Add(_tt141);
        var categories = DepreciationDefaults.Categories.Select(c => DepreciationCategory.Create(_tt141.Id, c)).ToDictionary(c => c.Code);
        _ctx.Store.DepreciationCategories.AddRange(categories.Values);
        _ctx.Store.DepreciationMappings.Add(DepreciationTypeMapping.Create(_tt141.Id, _pc.Id, categories["MM3"].Id));
        _ctx.Store.DepreciationMappings.Add(DepreciationTypeMapping.Create(_tt141.Id, _software.Id, categories["VH-PM"].Id));
        _new = AddAsset("PC-01", _pc, 21_000_000m, 2026);
        _old = AddAsset("PC-02", _pc, 20_000_000m, 2022);
        AddAsset("PC-03", _pc, 9_999_999m, 2026);
        AddAsset("PM-01", _software, 50_000_000m, 2026);
    }

    private void ActAs(string userName, params string[] permissions)
    {
        var user = _ctx.Store.Users.Find(u => u.UserName == userName) ?? User.Create(userName, $"Người dùng {userName} (giả lập)", _ctx.Clock.UtcNow);
        if (!_ctx.Store.Users.Contains(user))
        {
            _ctx.Store.Users.Add(user);
        }

        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = userName;
        _ctx.CurrentUser.DepartmentId = null;
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in permissions)
        {
            _ctx.CurrentUser.Permissions.Add(permission);
        }
    }

    private void AsFinance() => ActAs("tckt", Permissions.EquipmentFinance);

    private void AsManager() => ActAs("cntt", Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private Asset AddAsset(string code, EquipmentType type, decimal cost, int inServiceYear)
    {
        var inService = new DateOnly(inServiceYear, 3, 10);
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", type.Id, null, null, $"SN-{code}", _ward.Id, null, null, inService, inService, cost, null, null, null, null),
            AssetStatus.InUse,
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

    /// <summary>Máy cũ có số dư đầu kỳ 16 triệu đến 31/12/2025 và một lần nâng cấp 5 triệu trong năm 2026; rồi tính hao mòn 2026.</summary>
    private async Task<Dictionary<string, DepreciationLineDto>> ComputeAsync()
    {
        AsFinance();
        var service = _ctx.CreateDepreciationService();
        Ok(await service.SaveFinanceAsync(
            _old.Id, new SaveAssetFinanceRequest(AssetAccountingKind.Auto, null, null, null, 2025, 16_000_000m, null, null), CancellationToken.None));
        Ok(await service.AddCostChangeAsync(
            _old.Id, new AddCostChangeRequest(new DateOnly(2026, 6, 1), CostChangeReason.Upgrade, 5_000_000m, "QĐ-01 (giả lập)", null), CancellationToken.None));
        Ok(await service.ComputeAsync(2026, CancellationToken.None));
        return Ok(await service.ListLinesAsync(2026, new(null, null, null, null, null, 1, 200), CancellationToken.None)).Items.ToDictionary(l => l.AssetCode);
    }

    private string Property(string name) => _ctx.XlsxWriter.Properties.Single(p => p.Key == name).Value;

    [Fact]
    public async Task YearExcel_GroupsByAssetGroup_WithSubtotalsAndTotals()
    {
        var lines = await ComputeAsync();

        var file = Ok(await _ctx.CreateDepreciationReportService().YearExcelAsync(2026, CancellationToken.None));

        var writer = _ctx.XlsxWriter;
        Assert.Equal("bang-tinh-hao-mon-2026.xlsx", file.FileName);
        Assert.Equal("Hao mòn 2026", writer.SheetName);
        // Công cụ, dụng cụ (PC-03 dưới 10 triệu) không vào bảng.
        Assert.Equal(
            ["PC-01", "PC-02", $"Cộng {Machinery}", "PM-01", $"Cộng {Intangible}", "TỔNG CỘNG"],
            writer.Rows.Select((_, i) => (string?)(writer.Cell(i, "Mã tài sản") ?? writer.Cell(i, "Tên tài sản"))));
        Assert.Equal([1, 2, null, 3, null, null], writer.Rows.Select((_, i) => writer.Cell(i, "STT")));
        Assert.Equal((21_000_000m, 0m, 3_000_900m, 3_000_900m, 17_999_100m), Money(0));
        Assert.Equal("Nguyên giá × tỷ lệ", DepreciationLabels.Basis(DepreciationBasis.Rate));
        Assert.Equal(DepreciationLabels.Basis(DepreciationBasis.Rate), writer.Cell(0, "Cách tính"));
        var old = lines["PC-02"];
        Assert.Equal((25_000_000m, 16_000_000m, old.Amount, 16_000_000m + old.Amount, 9_000_000m - old.Amount), Money(1));
        Assert.True(old.Amount > 0);
        Assert.Equal((46_000_000m, 16_000_000m, 3_000_900m + old.Amount, 19_000_900m + old.Amount, 26_999_100m - old.Amount), Money(2));
        Assert.Equal((50_000_000m, 0m, 10_000_000m, 10_000_000m, 40_000_000m), Money(4));
        Assert.Equal((96_000_000m, 16_000_000m, 13_000_900m + old.Amount, 29_000_900m + old.Amount, 66_999_100m - old.Amount), Money(5));
        Assert.Equal("2026", Property("Năm"));
        Assert.Equal("Thông tư 141/2025/TT-BTC (141/2025/TT-BTC)", Property("Bộ quy định áp dụng"));
        Assert.Equal("Đã tính, chưa chốt", Property("Trạng thái"));
        Assert.Equal(("3", "1", "0"), (Property("Số tài sản cố định"), Property("Công cụ, dụng cụ (không vào sổ)"), Property("Tài sản thiếu thông tin")));
        Assert.Equal("Người dùng tckt (giả lập)", Property("Người xuất"));
        Assert.Equal("15/12/2026 09:00", Property("Thời điểm xuất"));
        Assert.StartsWith("3; 96.000.000; ", Property(_ward.Name), StringComparison.Ordinal);

        (decimal Cost, decimal Opening, decimal Amount, decimal Closing, decimal Remaining) Money(int row) => (
            (decimal)writer.Cell(row, "Nguyên giá")!,
            (decimal)writer.Cell(row, "Hao mòn lũy kế đầu năm")!,
            (decimal)writer.Cell(row, "Hao mòn trong năm")!,
            (decimal)writer.Cell(row, "Hao mòn lũy kế cuối năm")!,
            (decimal)writer.Cell(row, "Giá trị còn lại")!);
    }

    [Fact]
    public async Task YearExcel_ShowsEstimateBeforeComputing_AndClosedAfterClosing()
    {
        AsManager();
        var reports = _ctx.CreateDepreciationReportService();

        Ok(await reports.YearExcelAsync(2026, CancellationToken.None));
        Assert.Equal("Ước tính theo dữ liệu hiện tại (chưa tính hao mòn năm)", Property("Trạng thái"));
        // Máy cũ chưa có số dư đầu kỳ: thiếu thông tin.
        Assert.Equal("1", Property("Tài sản thiếu thông tin"));

        await ComputeAsync();
        Ok(await _ctx.CreateDepreciationService().CloseAsync(2026, CancellationToken.None));
        Ok(await _ctx.CreateDepreciationReportService().YearExcelAsync(2026, CancellationToken.None));
        Assert.Equal("Đã chốt", Property("Trạng thái"));
    }

    [Fact]
    public async Task Ledger_ShowsCostAtYearStart_IncreasesAndDecreases()
    {
        var lines = await ComputeAsync();

        var file = Ok(await _ctx.CreateDepreciationReportService().LedgerExcelAsync(2026, CancellationToken.None));

        var writer = _ctx.XlsxWriter;
        Assert.Equal(("so-tai-san-co-dinh-2026.xlsx", "Sổ TSCĐ 2026"), (file.FileName, writer.SheetName));
        Assert.Equal(["PC-01", "PC-02", "PM-01", null], writer.Rows.Select((_, i) => (string?)writer.Cell(i, "Mã tài sản")));
        // Máy mua trong năm: đầu năm chưa có, tăng bằng nguyên giá. Máy cũ: tăng 5 triệu do nâng cấp.
        Assert.Equal((0m, 21_000_000m, 0m, 21_000_000m), Costs(0));
        Assert.Equal((20_000_000m, 5_000_000m, 0m, 25_000_000m), Costs(1));
        Assert.Equal((20_000_000m, 76_000_000m, 0m, 96_000_000m), Costs(3));
        Assert.Equal("TỔNG CỘNG", writer.Cell(3, "Tên tài sản"));
        Assert.Equal(13_000_900m + lines["PC-02"].Amount, writer.Cell(3, "Hao mòn trong năm"));
        Assert.Equal(2022, writer.Cell(1, "Năm đưa vào sử dụng"));

        (decimal Start, decimal Increase, decimal Decrease, decimal End) Costs(int row) => (
            (decimal)writer.Cell(row, "Nguyên giá đầu năm")!,
            (decimal)writer.Cell(row, "Tăng trong năm")!,
            (decimal)writer.Cell(row, "Giảm trong năm")!,
            (decimal)writer.Cell(row, "Nguyên giá cuối năm")!);
    }

    [Fact]
    public async Task YearPdf_CarriesGroupsTotalsSigners_AndMarksUnclosedYears()
    {
        var lines = await ComputeAsync();
        var reports = _ctx.CreateDepreciationReportService();

        var file = Ok(await reports.YearPdfAsync(2026, CancellationToken.None));

        var document = Assert.Single(_ctx.DepreciationPdf.Years);
        Assert.Equal(("bang-tinh-hao-mon-2026.pdf", "application/pdf"), (file.FileName, file.ContentType));
        Assert.Equal((2026, "Thông tư 141/2025/TT-BTC (141/2025/TT-BTC)", DepreciationReportService.DraftStatusText), (document.Year, document.RegulationName, document.StatusText));
        Assert.Equal([Machinery, Intangible], document.Groups.Select(g => g.Name));
        Assert.Equal(["PC-01", "PC-02"], document.Groups[0].Lines.Select(l => l.AssetCode));
        Assert.Equal((2, 46_000_000m, 3_000_900m + lines["PC-02"].Amount), (document.Groups[0].Total.Count, document.Groups[0].Total.Cost, document.Groups[0].Total.Amount));
        Assert.Equal((3, 96_000_000m), (document.Total.Count, document.Total.Cost));
        Assert.Equal([_ward.Name], document.ByDepartment.Select(d => d.Name));
        Assert.Equal(["Người lập biểu", "Kế toán trưởng", "Thủ trưởng đơn vị"], document.Signers);
        Assert.Contains(document.Notes, n => n.Contains("Có 1 thiết bị dưới tiêu chuẩn tài sản cố định", StringComparison.Ordinal));
        Assert.DoesNotContain(document.Notes, n => n.Contains("thiếu thông tin", StringComparison.Ordinal));
        Assert.Equal("In lúc 09:00 ngày 15/12/2026 bởi Người dùng tckt (giả lập)", document.PrintedText);

        Ok(await _ctx.CreateDepreciationService().CloseAsync(2026, CancellationToken.None));
        Ok(await reports.YearPdfAsync(2026, CancellationToken.None));
        Assert.Null(_ctx.DepreciationPdf.Years[1].StatusText);
    }

    [Fact]
    public async Task YearPdf_BeforeComputing_IsMarkedAsEstimate_AndCountsMissingAssets()
    {
        AsManager();

        Ok(await _ctx.CreateDepreciationReportService().YearPdfAsync(2026, CancellationToken.None));

        var document = Assert.Single(_ctx.DepreciationPdf.Years);
        Assert.Equal(DepreciationReportService.EstimateStatusText, document.StatusText);
        Assert.Contains(document.Notes, n => n.StartsWith("Có 1 tài sản thiếu thông tin", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AssetCard_ListsGeneralInformation_CostChanges_AndYears()
    {
        var lines = await ComputeAsync();
        var reports = _ctx.CreateDepreciationReportService();

        var file = Ok(await reports.AssetCardPdfAsync(_old.Id, CancellationToken.None));

        var card = Assert.Single(_ctx.DepreciationPdf.Cards);
        Assert.Equal("the-tai-san-PC-02.pdf", file.FileName);
        string Field(string label) => card.Fields.Single(f => f.Label == label).Value;
        Assert.Equal(("PC-02", "Thiết bị PC-02 (giả lập)", "Khoa Nội tổng hợp", "Máy tính để bàn"), (Field("Mã tài sản"), Field("Tên tài sản"), Field("Khoa/phòng sử dụng"), Field("Loại thiết bị")));
        Assert.StartsWith("MM3 - ", Field("Loại tài sản"), StringComparison.Ordinal);
        Assert.Equal(("2022", "7 năm", "14,29% năm", "25.000.000 đồng"), (Field("Năm bắt đầu tính hao mòn"), Field("Thời gian sử dụng"), Field("Tỷ lệ hao mòn"), Field("Nguyên giá hiện tại")));
        Assert.Equal("16.000.000 đồng", Field("Hao mòn lũy kế đến 31/12/2025"));
        var change = Assert.Single(card.Changes);
        Assert.Equal((new DateOnly(2026, 6, 1), 5_000_000m, 25_000_000m, "QĐ-01 (giả lập)"), (change.ChangedOn, change.Amount, change.CostAfter, change.DocumentNumber));
        Assert.Equal(DepreciationLabels.Reason(CostChangeReason.Upgrade), change.Reason);
        var year = Assert.Single(card.Years);
        Assert.Equal((2026, 25_000_000m, lines["PC-02"].Amount, 16_000_000m + lines["PC-02"].Amount, "Chưa chốt"), (year.Year, year.Cost, year.Amount, year.ClosingAccumulated, year.Note));
        Assert.Equal(["Người lập thẻ", "Kế toán trưởng", "Thủ trưởng đơn vị"], card.Signers);

        Ok(await _ctx.CreateDepreciationService().CloseAsync(2026, CancellationToken.None));
        Ok(await reports.AssetCardPdfAsync(_old.Id, CancellationToken.None));
        Assert.Equal("Đã chốt", Assert.Single(_ctx.DepreciationPdf.Cards[1].Years).Note);

        Assert.Equal(ErrorType.NotFound, (await reports.AssetCardPdfAsync(Guid.NewGuid(), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task AlertsExcel_ListsFullyDepreciatedAndExpiringAssets()
    {
        // Máy 2020 thời gian sử dụng 7 năm: hết thời gian sử dụng năm 2026.
        var expiring = AddAsset("PC-09", _pc, 14_000_000m, 2020);
        AsFinance();
        Ok(await _ctx.CreateDepreciationService().SaveFinanceAsync(
            expiring.Id, new SaveAssetFinanceRequest(AssetAccountingKind.Auto, null, null, null, 2025, 12_000_000m, null, null), CancellationToken.None));
        await ComputeAsync();
        var alerts = Ok(await _ctx.CreateDepreciationService().AlertsAsync(null, CancellationToken.None));

        var file = Ok(await _ctx.CreateDepreciationReportService().AlertsExcelAsync(null, CancellationToken.None));

        var writer = _ctx.XlsxWriter;
        Assert.Equal("tai-san-het-hao-mon-20261215-0900.xlsx", file.FileName);
        Assert.NotEmpty(alerts.Items);
        Assert.Equal(alerts.Items.Select(a => a.AssetCode), writer.Rows.Select((_, i) => (string?)writer.Cell(i, "Mã tài sản")));
        Assert.Contains("PC-09", alerts.Items.Select(a => a.AssetCode));
        var row = alerts.Items.ToList().FindIndex(a => a.AssetCode == "PC-09");
        Assert.Equal((2020, 7, 2026, 14_000_000m), (writer.Cell(row, "Năm bắt đầu tính"), writer.Cell(row, "Thời gian sử dụng (năm)"), writer.Cell(row, "Năm hết thời gian sử dụng"), writer.Cell(row, "Nguyên giá")));
        Assert.Equal("CNTT", EquipmentType.GroupLabel(EquipmentGroup.It));
        Assert.Equal(EquipmentType.GroupLabel(EquipmentGroup.It), writer.Cell(row, "Nhóm thiết bị"));
        Assert.Equal(("2026", "Tất cả"), (Property("Năm"), Property("Nhóm thiết bị")));
        Assert.Equal(alerts.FullyDepreciatedCount.ToString(System.Globalization.CultureInfo.InvariantCulture), Property("Đã tính đủ hao mòn, còn sử dụng"));
        Assert.Equal(alerts.ExpiringCount.ToString(System.Globalization.CultureInfo.InvariantCulture), Property("Sắp hết thời gian sử dụng"));
    }

    [Fact]
    public async Task BalanceFile_ListsEveryAssetWithCurrentNumbers_AndTheCategoryCodes()
    {
        await ComputeAsync();

        var file = Ok(await _ctx.CreateDepreciationReportService().BalanceFileAsync(CancellationToken.None));

        var writer = _ctx.XlsxWriter;
        Assert.Equal(("so-du-dau-ky-tai-san.xlsx", "Số dư đầu kỳ", "Hướng dẫn"), (file.FileName, writer.SheetName, writer.InfoSheetName));
        Assert.Equal(
            ["Mã tài sản (*)", "Tên tài sản", "Khoa/phòng", "Loại thiết bị", "Nguyên giá", "Năm bắt đầu tính hao mòn", "Hao mòn lũy kế đầu kỳ",
                "Mã loại tài sản riêng", "Thời gian sử dụng riêng (năm)", "Tài sản đặc thù"],
            writer.Headers);
        Assert.Equal(["PC-01", "PC-02", "PC-03", "PM-01"], writer.Rows.Select((_, i) => (string?)writer.Cell(i, "Mã tài sản (*)")));
        Assert.Equal((25_000_000m, 16_000_000m), (writer.Cell(1, "Nguyên giá"), writer.Cell(1, "Hao mòn lũy kế đầu kỳ")));
        Assert.Null(writer.Cell(0, "Hao mòn lũy kế đầu kỳ"));
        Assert.StartsWith("Máy vi tính", Property("MM3"), StringComparison.Ordinal);
        Assert.EndsWith("(7 năm)", Property("MM3"), StringComparison.Ordinal);
        Assert.EndsWith("(thời gian sử dụng riêng từng tài sản)", Property("MM4"), StringComparison.Ordinal);
    }

    private static readonly object?[] BalanceHeader =
    [
        "Mã tài sản (*)", "Tên tài sản", "Khoa/phòng", "Loại thiết bị", "Nguyên giá", "Năm bắt đầu tính hao mòn", "Hao mòn lũy kế đầu kỳ",
        "Mã loại tài sản riêng", "Thời gian sử dụng riêng (năm)", "Tài sản đặc thù",
    ];

    private static string FileError<T>(Result<T> result) => result.Error!.FieldErrors!["file"][0];

    private static ImportBalancesRequest Balances(bool commit, int openingYear = 2025) => new("so-du.xlsx", Convert.ToBase64String([1, 2, 3]), openingYear, commit);

    [Fact]
    public async Task ImportBalances_ChecksFirst_ThenWritesEveryRow()
    {
        AsFinance();
        var reports = _ctx.CreateDepreciationReportService();
        _ctx.TabularReader.Rows(
            ["File số dư đầu kỳ (giả lập)"],
            BalanceHeader,
            ["pc-02", "bỏ qua", null, null, 22_000_000d, 2021d, "17.500.000", null, null, null],
            ["PC-01", null, null, null, null, null, null, "mm5", 6d, null],
            ["PM-01", null, null, null, null, null, null, null, null, "Có"]);

        var check = Ok(await reports.ImportBalancesAsync(Balances(commit: false), CancellationToken.None));

        Assert.Equal((false, 3, 2025, 0), (check.Committed, check.RowCount, check.OpeningYear, check.Errors.Count));
        Assert.Equal(["PC-02", "PC-01", "PM-01"], check.Rows.Select(r => r.AssetCode));
        Assert.Equal((22_000_000m, 2021, 17_500_000m), (check.Rows[0].Cost, check.Rows[0].StartYear, check.Rows[0].OpeningAccumulated));
        Assert.Equal("Số dư đầu kỳ", _ctx.TabularReader.LastSheetName);
        Assert.Equal(20_000_000m, _old.Cost);
        Assert.Empty(_ctx.Store.AssetFinances);

        var done = Ok(await reports.ImportBalancesAsync(Balances(commit: true), CancellationToken.None));

        Assert.True(done.Committed);
        Assert.Equal(22_000_000m, _old.Cost);
        var old = _ctx.Store.AssetFinances.Single(f => f.AssetId == _old.Id);
        Assert.Equal((2021, 2025, 17_500_000m, AssetAccountingKind.Auto), (old.StartYear, old.OpeningYear, old.OpeningAccumulated, old.Kind));
        var first = _ctx.Store.AssetFinances.Single(f => f.AssetId == _new.Id);
        Assert.Equal(("MM5", 6, (int?)null, (decimal?)null), (first.CategoryCode, first.LifeYears, first.OpeningYear, first.OpeningAccumulated));
        Assert.Equal(21_000_000m, _new.Cost);
        Assert.Equal(AssetAccountingKind.Special, _ctx.Store.AssetFinances.Single(f => f.AssetId != _old.Id && f.AssetId != _new.Id).Kind);
        Assert.Contains(_ctx.Store.AssetEvents, e => e.AssetId == _old.Id && e.Description.Contains("20.000.000 → 22.000.000", StringComparison.Ordinal));

        // Nhập lại file chỉ có mã và ô trống: giữ nguyên số đã có.
        _ctx.TabularReader.Rows(BalanceHeader, ["PC-02", null, null, null, null, null, null, null, null, null]);
        Ok(await reports.ImportBalancesAsync(Balances(commit: true, openingYear: 2024), CancellationToken.None));
        Assert.Equal((2021, 2025, 17_500_000m), (old.StartYear, old.OpeningYear, old.OpeningAccumulated));
    }

    [Fact]
    public async Task ImportBalances_WithAnyError_WritesNothing_AndListsErrorsByRow()
    {
        AsFinance();
        var reports = _ctx.CreateDepreciationReportService();
        _ctx.TabularReader.Rows(
            BalanceHeader,
            ["PC-02", null, null, null, 22_000_000d, null, 17_000_000d, null, null, null],
            ["KHONG-CO", null, null, null, 1_000_000d, null, null, null, null, null],
            ["PC-01", null, null, null, "mười triệu", 2026.5d, null, null, null, "có lẽ"],
            ["PC-02", null, null, null, null, null, null, null, null, null],
            ["PM-01", null, null, null, 10_000_000d, 2027d, 11_000_000d, "KHONGCO", 0d, null]);

        var result = Ok(await reports.ImportBalancesAsync(Balances(commit: true), CancellationToken.None));

        Assert.False(result.Committed);
        Assert.Equal(5, result.RowCount);
        Assert.Equal(
            [
                (3, "Mã tài sản"), (4, "Nguyên giá"), (4, "Năm bắt đầu tính hao mòn"), (4, "Tài sản đặc thù"), (5, "Mã tài sản"),
                (6, "Năm bắt đầu tính hao mòn"), (6, "Hao mòn lũy kế đầu kỳ"), (6, "Thời gian sử dụng riêng (năm)"), (6, "Mã loại tài sản riêng"),
            ],
            result.Errors.Select(e => (e.Row, e.Column!)));
        Assert.Equal("Không có tài sản mã KHONG-CO.", result.Errors[0].Message);
        Assert.Equal("Mã PC-02 đã có ở dòng 2.", result.Errors[4].Message);
        Assert.Equal("Hao mòn lũy kế (11.000.000) lớn hơn nguyên giá (10.000.000).", result.Errors[6].Message);
        Assert.Equal(20_000_000m, _old.Cost);
        Assert.Empty(_ctx.Store.AssetFinances);
    }

    [Fact]
    public async Task ImportBalances_RejectsBadFiles_OtherRoles_AndClosedAssets()
    {
        AsFinance();
        var reports = _ctx.CreateDepreciationReportService();
        _ctx.TabularReader.Rows(BalanceHeader, ["PC-02", null, null, null, null, null, 16_000_000d, null, null, null]);

        Assert.Equal(ErrorType.Validation, (await reports.ImportBalancesAsync(new("a.xlsx", null, 2025, true), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Validation, (await reports.ImportBalancesAsync(Balances(true, openingYear: 2027), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Validation, (await reports.ImportBalancesAsync(Balances(true, openingYear: 1949), CancellationToken.None)).Error!.Type);
        var big = new ImportBalancesRequest("a.xlsx", Convert.ToBase64String(new byte[DepreciationReportService.MaxImportBytes + 1]), 2025, true);
        Assert.Contains("1 MB", FileError(await reports.ImportBalancesAsync(big, CancellationToken.None)), StringComparison.Ordinal);
        _ctx.TabularReader.Failure = "File không phải Excel (.xlsx).";
        Assert.Equal("File không phải Excel (.xlsx).", FileError(await reports.ImportBalancesAsync(Balances(true), CancellationToken.None)));
        _ctx.TabularReader.Failure = null;
        _ctx.TabularReader.Rows(["Tên tài sản", "Nguyên giá"], ["Máy (giả lập)", 1d]);
        Assert.Contains("Không thấy dòng tiêu đề", FileError(await reports.ImportBalancesAsync(Balances(true), CancellationToken.None)), StringComparison.Ordinal);
        _ctx.TabularReader.Rows(BalanceHeader);
        Assert.Contains("không có dòng dữ liệu", FileError(await reports.ImportBalancesAsync(Balances(true), CancellationToken.None)), StringComparison.Ordinal);
        Assert.Empty(_ctx.Store.AssetFinances);

        // Phòng quản lý thiết bị xem được báo cáo nhưng không nhập, không tải file số dư.
        _ctx.TabularReader.Rows(BalanceHeader, ["PC-02", null, null, null, null, null, 16_000_000d, null, null, null]);
        AsManager();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateDepreciationReportService().ImportBalancesAsync(Balances(true), CancellationToken.None)).Error!.Type);
        Assert.Empty(_ctx.Store.AssetFinances);

        // Năm 2026 đã chốt: số dư, nguyên giá của tài sản trong bảng không sửa được bằng file; ô trống (giữ nguyên) thì vẫn qua.
        await ComputeAsync();
        Ok(await _ctx.CreateDepreciationService().CloseAsync(2026, CancellationToken.None));
        _ctx.TabularReader.Rows(
            BalanceHeader,
            ["PC-02", null, null, null, 30_000_000d, null, null, null, null, null],
            ["PC-01", null, null, null, null, null, null, null, null, null]);
        var locked = Ok(await _ctx.CreateDepreciationReportService().ImportBalancesAsync(Balances(true), CancellationToken.None));
        var error = Assert.Single(locked.Errors);
        Assert.Equal(2, error.Row);
        Assert.StartsWith("Tài sản đã có hao mòn năm chốt", error.Message, StringComparison.Ordinal);
        Assert.Equal(25_000_000m, _old.Cost);
    }

    [Fact]
    public async Task Reports_AreDeniedWithoutEquipmentAccess()
    {
        ActAs("dieuduong", Permissions.AuditRead);
        var reports = _ctx.CreateDepreciationReportService();

        Assert.Equal(ErrorType.Forbidden, (await reports.YearExcelAsync(2026, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await reports.LedgerExcelAsync(2026, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await reports.YearPdfAsync(2026, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await reports.AssetCardPdfAsync(_old.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await reports.AlertsExcelAsync(null, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await reports.BalanceFileAsync(CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await reports.CategoryFileAsync(_tt141.Id, CancellationToken.None)).Error!.Type);
        Assert.Empty(_ctx.DepreciationPdf.Years);
        Assert.Empty(_ctx.DepreciationPdf.Cards);
    }

    private static readonly object?[] CategoryHeader =
        ["Mã loại (*)", "Tên loại tài sản (*)", "Nhóm tài sản (*)", "Thời gian sử dụng (năm)", "Tỷ lệ hao mòn (% năm)", "Thứ tự"];

    private static ImportAssetsRequest Categories(bool commit) => new("loai.xlsx", Convert.ToBase64String([1, 2, 3]), commit);

    [Fact]
    public async Task CategoryFile_AndImport_UpdateExistingCodes_AndAddNewOnes()
    {
        AsFinance();
        var reports = _ctx.CreateDepreciationReportService();

        var file = Ok(await reports.CategoryFileAsync(_tt141.Id, CancellationToken.None));
        Assert.Equal(("danh-muc-loai-tai-san.xlsx", "Loại tài sản"), (file.FileName, _ctx.XlsxWriter.SheetName));
        Assert.Equal(CategoryHeader.Cast<string>(), _ctx.XlsxWriter.Headers);
        Assert.Equal(DepreciationDefaults.Categories.Count, _ctx.XlsxWriter.Rows.Count);
        var mm3 = _ctx.XlsxWriter.Rows.FindIndex(r => (string?)r[0] == "MM3");
        Assert.Equal((7, 14.29m), (_ctx.XlsxWriter.Cell(mm3, "Thời gian sử dụng (năm)"), _ctx.XlsxWriter.Cell(mm3, "Tỷ lệ hao mòn (% năm)")));

        var before = _ctx.Store.DepreciationCategories.Count;
        _ctx.TabularReader.Rows(
            CategoryHeader,
            ["mm3", "Máy vi tính, máy in (sửa, giả lập)", Machinery, 8d, "12,5", null],
            ["MOI-1", "Loại mới (giả lập)", Machinery, 4d, null, 999d]);

        var check = Ok(await reports.ImportCategoriesAsync(_tt141.Id, Categories(false), CancellationToken.None));
        Assert.Equal((false, 2, 1, 1, 0), (check.Committed, check.RowCount, check.Added, check.Updated, check.Errors.Count));
        Assert.Equal(before, _ctx.Store.DepreciationCategories.Count);

        var done = Ok(await reports.ImportCategoriesAsync(_tt141.Id, Categories(true), CancellationToken.None));
        Assert.True(done.Committed);
        var updated = _ctx.Store.DepreciationCategories.Single(c => c.Code == "MM3");
        Assert.Equal(("Máy vi tính, máy in (sửa, giả lập)", 8, 12.5m), (updated.Name, updated.LifeYears, updated.RatePercent));
        var added = _ctx.Store.DepreciationCategories.Single(c => c.Code == "MOI-1");
        Assert.Equal((4, 999, _tt141.Id), (added.LifeYears, added.SortOrder, added.RegulationId));
        Assert.Equal(before + 1, _ctx.Store.DepreciationCategories.Count);

        // File lỗi: không ghi dòng nào.
        _ctx.TabularReader.Rows(
            CategoryHeader,
            ["MOI-2", "Loại khác (giả lập)", Machinery, 5d, "một trăm", null],
            ["MOI-3", null, Machinery, 5d, null, null],
            ["MOI-1", "Trùng (giả lập)", Machinery, 5d, null, null],
            ["MOI-1", "Trùng (giả lập)", Machinery, 5d, null, null]);
        var bad = Ok(await reports.ImportCategoriesAsync(_tt141.Id, Categories(true), CancellationToken.None));
        Assert.False(bad.Committed);
        Assert.Equal([2, 3, 5], bad.Errors.Select(e => e.Row));
        Assert.Equal(before + 1, _ctx.Store.DepreciationCategories.Count);
        Assert.Equal("Loại mới (giả lập)", added.Name);

        AsManager();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateDepreciationReportService().ImportCategoriesAsync(_tt141.Id, Categories(true), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task ImportCategories_IsBlocked_OnceTheRegulationHasAClosedYear()
    {
        await ComputeAsync();
        Ok(await _ctx.CreateDepreciationService().CloseAsync(2026, CancellationToken.None));
        _ctx.TabularReader.Rows(CategoryHeader, ["MM3", "Máy vi tính (giả lập)", Machinery, 9d, null, null]);

        var result = await _ctx.CreateDepreciationReportService().ImportCategoriesAsync(_tt141.Id, Categories(true), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(7, _ctx.Store.DepreciationCategories.Single(c => c.Code == "MM3").LifeYears);
    }
}
