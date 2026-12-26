using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Xuất, file mẫu, nhập danh sách tài sản bằng Excel và chi tiết cấu hình (quyết định 72). Bộ đọc, bộ ghi Excel giả: kiểm tra nghiệp
/// vụ (phạm vi khoa, cột, kiểm tra từng dòng, nhập tất cả hoặc không), không kiểm tra định dạng file. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentSpreadsheetServiceTests
{
    private static readonly string[] Header =
    [
        "Mã tài sản", "Tên tài sản (*)", "Loại thiết bị (*)", "Số serial", "Khoa sử dụng", "Trạng thái", "Ngày mua", "Ngày đưa vào sử dụng",
        "Nguyên giá (đồng)", "Địa chỉ IP", "Chi tiết cấu hình",
    ];

    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _surgery = Department.Create("K02", "Khoa Ngoại tổng hợp");
    private readonly Department _closed = Department.Create("K09", "Khoa Đã đóng (giả lập)");
    private readonly EquipmentType _pc;
    private readonly EquipmentType _printer;
    private readonly EquipmentType _fax;

    public EquipmentSpreadsheetServiceTests()
    {
        _ward.SetShortName("Nội");
        _closed.Deactivate();
        _ctx.Store.Departments.AddRange([_ward, _surgery, _closed]);
        _pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, _ctx.Clock.UtcNow);
        _printer = EquipmentType.Create("MIN", "Máy in", hasStorage: false, 6, _ctx.Clock.UtcNow);
        _fax = EquipmentType.Create("FAX", "Máy fax", hasStorage: false, 6, _ctx.Clock.UtcNow);
        _fax.Update("FAX", "Máy fax", EquipmentGroup.It, false, 6, isActive: false, []);
        _ctx.Store.EquipmentTypes.AddRange([_pc, _printer, _fax]);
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

    private Asset AddAsset(string code, Department? department, AssetStatus status = AssetStatus.InUse, string? serial = null)
    {
        var details = new AssetDetails(
            $"Máy {code} (giả lập)", _pc.Id, "Hãng A", "Model X", serial, department?.Id, "Phòng 1", "Người dùng A", new DateOnly(2024, 3, 1),
            new DateOnly(2024, 3, 5), 15_200_000, "Nhà cung cấp B", new DateOnly(2027, 3, 1), "HD-01", "Ghi chú");
        var configuration = AssetConfiguration.Create(
            code, "10.20.1.11", "aa-bb-cc-dd-ee-ff", "Core i5", "16 GB", "SSD 512 GB", "Windows 11 Pro", null, null,
            "CPU: Core i5\nRAM: 2 x 8 GB");
        var asset = Asset.Create(code, details, status, configuration, _ctx.Clock.UtcNow);
        _ctx.Store.Assets.Add(asset);
        return asset;
    }

    private static ImportAssetsRequest Upload(bool commit) => new("thiet-bi.xlsx", Convert.ToBase64String([1, 2, 3, 4]), commit);

    private Task<Result<AssetImportResultDto>> ImportAsync(bool commit, params object?[][] rows)
    {
        _ctx.TabularReader.Rows([.. new[] { Header.Cast<object?>().ToArray() }.Concat(rows)]);
        return _ctx.CreateAssetSpreadsheetService().ImportAsync(Upload(commit), CancellationToken.None);
    }

    [Fact]
    public async Task Export_ColumnsLikeTemplate_ValuesReadable_ScopedToOwnDepartment()
    {
        AddAsset("PC-NOI-01", _ward);
        AddAsset("PC-NGOAI-01", _surgery);
        AddAsset("PC-KHO-01", null, AssetStatus.InStock);

        ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);
        var service = _ctx.CreateAssetSpreadsheetService();
        var file = (await service.ExportAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None)).Value;

        Assert.Equal("danh-sach-thiet-bi-20261111-1500.xlsx", file.FileName);
        var writer = _ctx.XlsxWriter;
        Assert.Equal(AssetSheet.SheetName, writer.SheetName);
        Assert.Null(writer.InfoSheetName);
        Assert.Equal(AssetSheet.Columns.Select(c => c.Header), writer.Headers);
        var row = Assert.Single(writer.Rows);
        Assert.Equal("PC-NOI-01", writer.Cell(0, "Mã tài sản"));
        Assert.Equal("Máy tính để bàn", writer.Cell(0, "Loại thiết bị (*)"));
        Assert.Equal("Khoa Nội tổng hợp", writer.Cell(0, "Khoa sử dụng"));
        Assert.Equal("Đang sử dụng", writer.Cell(0, "Trạng thái"));
        Assert.Equal(new DateOnly(2024, 3, 1), writer.Cell(0, "Ngày mua"));
        Assert.Equal(15_200_000L, writer.Cell(0, "Nguyên giá (đồng)"));
        Assert.Equal("AA:BB:CC:DD:EE:FF", writer.Cell(0, "Địa chỉ MAC"));
        Assert.Equal("CPU: Core i5\nRAM: 2 x 8 GB", writer.Cell(0, "Chi tiết cấu hình"));
        Assert.Equal(AssetSheet.Columns.Count, row.Count);
        Assert.Contains(writer.Properties, p => p.Key == "Điều kiện lọc" && p.Value == "Mọi tài sản (các khoa của người xuất)");
        Assert.Contains(writer.Properties, p => p.Key == "Người xuất" && p.Value == "Người dùng dieuduong (giả lập)");
        Assert.Contains(writer.Properties, p => p.Key == "Số tài sản" && p.Value == "1");

        var other = await service.ExportAsync(new AssetListQuery(null, _surgery.Id, false, null, null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, other.Error!.Type);
        var warehouse = await service.ExportAsync(new AssetListQuery(null, null, true, null, null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, warehouse.Error!.Type);
    }

    [Fact]
    public async Task Export_ItSeesAll_FilterDescribed_KhoBlank_NoAccessForbidden()
    {
        AddAsset("PC-NOI-01", _ward);
        AddAsset("PC-KHO-01", null, AssetStatus.InStock);
        ActAsIt();
        var service = _ctx.CreateAssetSpreadsheetService();
        await service.ExportAsync(new AssetListQuery(" kho ", null, true, _pc.Id, AssetStatus.InStock), CancellationToken.None);
        var writer = _ctx.XlsxWriter;
        Assert.Equal("PC-KHO-01", writer.Cell(0, "Mã tài sản"));
        Assert.Null(writer.Cell(0, "Khoa sử dụng"));
        Assert.Contains(
            writer.Properties,
            p => p.Key == "Điều kiện lọc" && p.Value == "Tìm \"kho\"; Kho thiết bị; loại Máy tính để bàn; trạng thái Trong kho");

        ActAs("ketoan", null);
        var denied = await service.ExportAsync(new AssetListQuery(null, null, false, null, null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, denied.Error!.Type);
    }

    [Fact]
    public async Task Template_ManageOnly_HeadersAndGuide_ActiveTypesAndDepartments()
    {
        ActAs("kythuat", null, Permissions.EquipmentRepair, Permissions.EquipmentReport);
        var service = _ctx.CreateAssetSpreadsheetService();
        Assert.Equal(ErrorType.Forbidden, (await service.TemplateAsync(CancellationToken.None)).Error!.Type);

        ActAsIt();
        var file = (await service.TemplateAsync(CancellationToken.None)).Value;
        Assert.Equal("mau-nhap-thiet-bi.xlsx", file.FileName);
        var writer = _ctx.XlsxWriter;
        Assert.Equal(AssetSheet.GuideSheetName, writer.InfoSheetName);
        Assert.Equal(AssetSheet.Columns.Select(c => c.Header), writer.Headers);
        Assert.Empty(writer.Rows);
        var guide = writer.Properties.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal("Máy tính để bàn (có ổ lưu trữ)", guide["PC"]);
        Assert.Equal("Máy in", guide["MIN"]);
        Assert.False(guide.ContainsKey("FAX"));
        Assert.Equal("Khoa Nội tổng hợp", guide["K01"]);
        Assert.False(guide.ContainsKey("K09"));
        Assert.Equal("Trong kho; Đang sử dụng; Hỏng", guide["TRẠNG THÁI"]);
        Assert.Contains("PC-NOI-2026-00012", guide["Mã tự sinh"], StringComparison.Ordinal);
        Assert.Contains("Bắt buộc", guide["Tên tài sản (*)"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_Check_DoesNotSave_ThenCommit_SavesAllWithGeneratedCodesAndHistory()
    {
        ActAsIt();
        object?[] withCode = ["pc-tay-01", "Máy tính quầy 1 (giả lập)", "PC", "SN-A1", "K01", null, "15/03/2024", 45366.0, "15.000.000 đ", "10.20.1.11", "CPU: i5\r\nRAM: 8 GB"];
        object?[] generated = [null, "Máy in khoa Nội (giả lập)", "máy in", 12345.0, "Khoa Nội tổng hợp", "Hỏng", null, null, 3_200_000.0, null, null];
        object?[] warehouse = [null, "Máy tính dự phòng (giả lập)", "Máy tính để bàn", null, null, null, "2025-01-02T00:00:00", null, null, null, null];

        var check = (await ImportAsync(false, withCode, generated, warehouse)).Value;
        Assert.False(check.Committed);
        Assert.Equal(3, check.RowCount);
        Assert.Empty(check.Errors);
        Assert.Equal([2, 3, 4], check.Rows.Select(r => r.Row));
        Assert.Equal(["PC-TAY-01", null, null], check.Rows.Select(r => r.Code));
        Assert.Empty(_ctx.Store.Assets);
        Assert.Equal("Thiết bị", _ctx.TabularReader.LastSheetName);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, _ctx.TabularReader.LastContent);

        var done = (await ImportAsync(true, withCode, generated, warehouse)).Value;
        Assert.True(done.Committed);
        Assert.Equal(["PC-TAY-01", "MIN-NOI-2026-00001", "PC-KHO-2026-00002"], done.Rows.Select(r => r.Code));
        Assert.Equal(3, _ctx.Store.Assets.Count);

        var first = _ctx.Store.Assets.Single(a => a.Code == "PC-TAY-01");
        Assert.Equal((_ward.Id, AssetStatus.InUse, "SN-A1"), (first.DepartmentId, first.Status, first.SerialNumber));
        Assert.Equal((new DateOnly(2024, 3, 15), new DateOnly(2024, 3, 15), 15_000_000m), (first.PurchaseDate, first.InServiceDate, first.Cost));
        Assert.Equal(("10.20.1.11", "CPU: i5\nRAM: 8 GB"), (first.Configuration.IpAddress, first.Configuration.Detail));

        var printer = _ctx.Store.Assets.Single(a => a.Code == "MIN-NOI-2026-00001");
        Assert.Equal((_printer.Id, AssetStatus.Broken, "12345", 3_200_000m), (printer.TypeId, printer.Status, printer.SerialNumber, printer.Cost));
        var spare = _ctx.Store.Assets.Single(a => a.Code == "PC-KHO-2026-00002");
        Assert.Equal((null, AssetStatus.InStock, 0m, new DateOnly(2025, 1, 2)), (spare.DepartmentId, spare.Status, spare.Cost, spare.PurchaseDate));

        var history = _ctx.Store.AssetEvents.Single(e => e.AssetId == printer.Id);
        Assert.Equal(AssetEventKind.Created, history.Kind);
        Assert.Equal("Lập hồ sơ tài sản (nhập từ file Excel, dòng 3): Máy in khoa Nội (giả lập) (Máy in), Khoa Nội tổng hợp, hỏng.", history.Description);
        Assert.Equal("Người dùng cntt (giả lập)", history.ActorName);
    }

    [Fact]
    public async Task Import_GeneratedCode_SkipsCodesTypedLaterInTheFileAndCodesOnTheSystem()
    {
        AddAsset("MIN-NOI-2026-00002", _ward);
        ActAsIt();
        object?[] generated = [null, "Máy in 2 (giả lập)", "MIN", null, "K01", null, null, null, null, null, null];
        object?[] typed = ["MIN-NOI-2026-00001", "Máy in 1 (giả lập)", "MIN", null, "K01", null, null, null, null, null, null];

        var result = (await ImportAsync(true, generated, typed)).Value;

        Assert.True(result.Committed);
        Assert.Equal(["MIN-NOI-2026-00003", "MIN-NOI-2026-00001"], result.Rows.Select(r => r.Code));
        Assert.Equal(3, _ctx.Store.Assets.Select(a => a.Code).Distinct().Count());
    }

    [Fact]
    public async Task Import_RowErrors_NothingSavedEvenWhenCommitting()
    {
        AddAsset("PC-CO-SAN", _ward, serial: "SN-DA-CO");
        ActAsIt();
        object?[][] rows =
        [
            ["A-1", null, "PC", null, null, null, null, null, null, null, null],
            [null, "Máy 3", "Bàn ủi", null, null, null, null, null, null, null, null],
            [null, "Máy 4", "FAX", null, null, null, null, null, null, null, null],
            [null, "Máy 5", "PC", null, "Khoa Mắt", null, null, null, null, null, null],
            [null, "Máy 6", "PC", null, "K09", null, null, null, null, null, null],
            [null, "Máy 7", "PC", null, null, "Mượn", null, null, null, null, null],
            [null, "Máy 8", "PC", null, null, "Đang sử dụng", null, null, null, null, null],
            [null, "Máy 9", "PC", null, null, null, "31/02/2024", null, "mười triệu", null, null],
            [null, "Máy 10", "PC", null, null, null, "10/03/2024", "01/03/2024", null, null, null],
            [null, "Máy 11", "PC", null, null, null, null, null, null, "10.20.1", null],
            ["B-1", "Máy 12", "PC", "sn-da-co", null, null, null, null, null, null, null],
            ["b-1", "Máy 13", "PC", "SN-X", null, null, null, null, null, null, null],
            ["PC-CO-SAN", "Máy 14", "PC", "sn-x", null, null, null, null, null, null, null],
            ["mã có dấu", "Máy 15", "PC", null, null, null, null, null, null, null, null],
            [null, "Máy 16 hợp lệ", "PC", "SN-16", "K02", null, null, null, null, null, null],
        ];

        var result = (await ImportAsync(true, rows)).Value;

        // Có lỗi thì không nhập dòng nào, kể cả dòng hợp lệ (dòng 16 vẫn hiện trong danh sách xem trước).
        Assert.False(result.Committed);
        Assert.Equal(15, result.RowCount);
        Assert.Single(_ctx.Store.Assets);
        Assert.Empty(_ctx.Store.AssetEvents);
        var valid = Assert.Single(result.Rows);
        Assert.Equal((16, null, "Khoa Ngoại tổng hợp", AssetStatus.InUse), (valid.Row, valid.Code, valid.DepartmentName, valid.Status));
        string Error(int row) => string.Join(" | ", result.Errors.Where(e => e.Row == row).Select(e => $"{e.Column}: {e.Message}"));
        Assert.Equal("Tên tài sản (*): Thiếu tên tài sản.", Error(2));
        Assert.Equal("Loại thiết bị (*): Không có loại thiết bị \"Bàn ủi\" (xem trang Hướng dẫn của file mẫu).", Error(3));
        Assert.Equal("Loại thiết bị (*): Loại \"Máy fax\" đã ngưng sử dụng.", Error(4));
        Assert.StartsWith("Khoa sử dụng: Không có khoa \"Khoa Mắt\"", Error(5), StringComparison.Ordinal);
        Assert.Equal("Khoa sử dụng: Khoa \"Khoa Đã đóng (giả lập)\" đã ngưng sử dụng.", Error(6));
        Assert.Equal("Trạng thái: Trạng thái \"Mượn\" không đúng; ghi Trong kho, Đang sử dụng hoặc Hỏng.", Error(7));
        Assert.Equal("Khoa sử dụng: Thiết bị Đang sử dụng phải có khoa sử dụng.", Error(8));
        Assert.Equal(
            "Ngày mua: Không đọc được ngày \"31/02/2024\" (ghi dạng dd/mm/yyyy). | Nguyên giá (đồng): Không đọc được nguyên giá \"mười triệu\" (ghi số đồng, ví dụ 15000000).",
            Error(9));
        Assert.Equal(": Ngày đưa vào sử dụng không được trước ngày mua.", Error(10));
        Assert.Equal(": Địa chỉ IP không đúng dạng (ví dụ 192.168.1.20).", Error(11));
        Assert.Equal("Số serial: Số serial sn-da-co đã có ở tài sản PC-CO-SAN.", Error(12));
        Assert.Equal("Mã tài sản: Mã B-1 lặp với dòng 12.", Error(13));
        Assert.Equal("Mã tài sản: Mã PC-CO-SAN đã có trên phần mềm. | Số serial: Số serial sn-x lặp với dòng 13.", Error(14));
        Assert.StartsWith("Mã tài sản: Mã \"mã có dấu\" không hợp lệ", Error(15), StringComparison.Ordinal);
        Assert.Equal(result.Errors.OrderBy(e => e.Row).Select(e => e.Row), result.Errors.Select(e => e.Row));
    }

    [Fact]
    public async Task Import_FileLevelErrors()
    {
        ActAsIt();
        var service = _ctx.CreateAssetSpreadsheetService();
        async Task<string> FailAsync(ImportAssetsRequest request)
        {
            var result = await service.ImportAsync(request, CancellationToken.None);
            Assert.Equal(ErrorType.Validation, result.Error!.Type);
            return result.Error!.FieldErrors!["file"][0];
        }

        Assert.Equal("Chọn file Excel (.xlsx) để nhập.", await FailAsync(new ImportAssetsRequest("a.xlsx", null, false)));
        Assert.Equal("Chọn file Excel (.xlsx) để nhập.", await FailAsync(new ImportAssetsRequest("a.xlsx", "không phải base64!", false)));
        Assert.Equal(
            "File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.",
            await FailAsync(new ImportAssetsRequest("a.xlsx", Convert.ToBase64String(new byte[AssetSpreadsheetService.MaxImportBytes + 1]), false)));

        _ctx.TabularReader.Rows(["Tên tài sản", "Loại thiết bị"], ["Máy 1", "PC"]);
        var dataUrl = "data:application/vnd.openxmlformats-officedocument.spreadsheetml.sheet;base64," + Convert.ToBase64String([9, 8, 7]);
        Assert.True((await service.ImportAsync(new ImportAssetsRequest("a.xlsx", dataUrl, false), CancellationToken.None)).IsSuccess);
        Assert.Equal(new byte[] { 9, 8, 7 }, _ctx.TabularReader.LastContent);
        Assert.Equal(AssetSpreadsheetService.MaxImportRows + 10, _ctx.TabularReader.LastMaxRows);

        _ctx.TabularReader.Failure = "File không phải Excel .xlsx hoặc đã hỏng.";
        Assert.Equal("File không phải Excel .xlsx hoặc đã hỏng.", await FailAsync(Upload(false)));
        _ctx.TabularReader.Failure = null;

        _ctx.TabularReader.Rows(["Tên", "Hãng"], ["Máy 1", "Dell"]);
        Assert.StartsWith("Không thấy dòng tiêu đề", await FailAsync(Upload(false)), StringComparison.Ordinal);

        _ctx.TabularReader.Rows(["Tên tài sản", "Loại thiết bị"]);
        Assert.Equal("File không có dòng tài sản nào dưới dòng tiêu đề.", await FailAsync(Upload(false)));

        _ctx.TabularReader.Rows([.. new[] { new object?[] { "Tên tài sản", "Loại thiết bị" } }
            .Concat(Enumerable.Range(1, AssetSpreadsheetService.MaxImportRows + 1).Select(i => new object?[] { $"Máy {i}", "PC" }))]);
        Assert.Equal("File có 1.001 dòng; mỗi lần nhập tối đa 1.000 dòng.", await FailAsync(Upload(false)));
        Assert.Empty(_ctx.Store.Assets);
    }

    [Fact]
    public async Task Import_HeaderFoundBelowTitle_AliasesAndExtraColumns_AutoCodeOff()
    {
        ActAsIt();
        _ctx.TabularReader.Rows(
            ["DANH SÁCH THIẾT BỊ (giả lập)"],
            [],
            ["STT", "Tên thiết bị", "Loại", "Khoa", "IP", "Cột riêng của khoa", "Phần mềm", "Mã"],
            [1.0, "Máy  tính\nquầy\u00072", "pc", "nội", "10.20.1.12", "bỏ qua", "Office\nHIS", "PC-Q2"]);
        var result = (await _ctx.CreateAssetSpreadsheetService().ImportAsync(Upload(true), CancellationToken.None)).Value;
        Assert.True(result.Committed);
        var asset = Assert.Single(_ctx.Store.Assets);
        Assert.Equal(("PC-Q2", "Máy tính quầy 2", _ward.Id), (asset.Code, asset.Name, asset.DepartmentId));
        Assert.Equal(("10.20.1.12", "Office\nHIS"), (asset.Configuration.IpAddress, asset.Configuration.Software));

        await _ctx.CreateEquipmentSettingsService().UpdateAsync(EquipmentSettings.Default with { AutoAssetCode = false }, CancellationToken.None);
        _ctx.TabularReader.Rows(["Tên tài sản", "Loại thiết bị"], ["Máy không mã", "PC"]);
        var noCode = (await _ctx.CreateAssetSpreadsheetService().ImportAsync(Upload(true), CancellationToken.None)).Value;
        Assert.False(noCode.Committed);
        var error = Assert.Single(noCode.Errors);
        Assert.Equal((2, "Mã tài sản", "Ghi mã tài sản (tham số đang tắt tự sinh mã)."), (error.Row, error.Column, error.Message));
    }

    [Fact]
    public async Task Import_ManageOnly_AndErrorListLimited()
    {
        ActAs("kythuat", null, Permissions.EquipmentRepair, Permissions.EquipmentReport);
        var denied = await _ctx.CreateAssetSpreadsheetService().ImportAsync(Upload(false), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, denied.Error!.Type);

        ActAsIt();
        _ctx.TabularReader.Rows([.. new[] { new object?[] { "Tên tài sản", "Loại thiết bị" } }
            .Concat(Enumerable.Range(1, 400).Select(_ => new object?[] { null, "Không có" }))]);
        var result = (await _ctx.CreateAssetSpreadsheetService().ImportAsync(Upload(false), CancellationToken.None)).Value;
        Assert.Equal(AssetSpreadsheetService.MaxErrors + 1, result.Errors.Count);
        Assert.Equal("Còn 500 lỗi khác; sửa các lỗi trên rồi kiểm tra lại.", result.Errors[^1].Message);
        // Lỗi xếp theo dòng, trong một dòng giữ thứ tự cột như khi kiểm tra.
        Assert.All(result.Errors.Take(AssetSpreadsheetService.MaxErrors).Chunk(2), pair => Assert.Equal(["Tên tài sản", "Loại thiết bị"], pair.Select(e => e.Column)));
        Assert.Equal(Enumerable.Range(2, 150).SelectMany(r => new[] { r, r }), result.Errors.Take(AssetSpreadsheetService.MaxErrors).Select(e => e.Row));
    }

    [Fact]
    public async Task ConfigurationDetail_SavedAndShown_HistoryDoesNotCopyLongText()
    {
        ActAsIt();
        var asset = AddAsset("PC-NOI-02", _ward);
        var service = _ctx.CreateAssetService();
        SaveAssetConfigurationRequest Request(string? detail) =>
            new("PC-NOI-02", "10.20.1.11", null, "Core i5", "16 GB", "SSD 512 GB", "Windows 11 Pro", null, null, detail);

        var cleared = (await service.UpdateConfigurationAsync(asset.Id, Request(null), CancellationToken.None)).Value;
        Assert.Null(cleared.Configuration.Detail);
        var added = (await service.UpdateConfigurationAsync(asset.Id, Request("Bo mạch: H410\nRAM: 2 x 8 GB"), CancellationToken.None)).Value;
        Assert.Equal("Bo mạch: H410\nRAM: 2 x 8 GB", added.Configuration.Detail);
        await service.UpdateConfigurationAsync(asset.Id, Request("Bo mạch: H410\nRAM: 2 x 16 GB"), CancellationToken.None);

        var events = _ctx.Store.AssetEvents.Where(e => e.AssetId == asset.Id).Select(e => e.Description).ToList();
        Assert.Equal(
            [
                "Đổi cấu hình: Địa chỉ MAC: AA:BB:CC:DD:EE:FF → (trống); Chi tiết cấu hình: xóa.",
                "Đổi cấu hình: Chi tiết cấu hình: nhập mới.",
                "Đổi cấu hình: Chi tiết cấu hình: cập nhật.",
            ],
            events);

        var tooLong = await service.UpdateConfigurationAsync(asset.Id, Request(new string('x', AssetConfiguration.DetailMaxLength + 1)), CancellationToken.None);
        Assert.Equal("Chi tiết cấu hình tối đa 4000 ký tự.", tooLong.Error!.Message);
    }
}
