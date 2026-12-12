using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Hao mòn tài sản cố định (quyết định 91) qua API với SQL Server thật: bộ quy định mặc định Thông tư 141/2025/TT-BTC có sẵn danh mục,
/// Phòng TCKT nhập số dư đầu kỳ, tính hao mòn năm, chốt, mở chốt có lý do, xóa kỳ chưa chốt; phòng quản lý thiết bị chỉ xem, khoa
/// không xem được; năm đã chốt khóa nguyên giá và thay đổi nguyên giá; số liệu lưu đúng đến đồng; có nhật ký hệ thống. Dữ liệu demo
/// giả lập. Báo cáo: bảng tính hao mòn năm (Excel, PDF), sổ tài sản cố định, thẻ tài sản, danh sách tài sản cần chú ý; file số dư đầu
/// kỳ và danh mục loại tài sản tải về rồi nhập lại được (bộ ghi và bộ đọc Excel thật).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentDepreciationApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/equipment";
    private readonly DatabaseApiFactory _factory = new(sql);
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static string Text(FormattableString value) => FormattableString.Invariant(value);

    [Fact]
    public async Task FinanceComputesClosesReopens_ManagersOnlyView_ClosedYearLocksCost()
    {
        var finance = (await _client.LoginAsync("tckt.demo", TestSettings.DemoPassword)).AccessToken!;
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var year = DateTime.UtcNow.AddHours(7).Year;

        // Bộ quy định mặc định với danh mục Phụ lục I; loại thiết bị demo đã gắn loại tài sản.
        var (_, regulations) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", finance);
        var regulation = Assert.Single(regulations.EnumerateArray());
        Assert.Equal(
            ("Thông tư 141/2025/TT-BTC", 2026, 10_000_000m, 17, false),
            (regulation.GetProperty("name").GetString(), regulation.GetProperty("appliesFromYear").GetInt32(), regulation.GetProperty("minCost").GetDecimal(),
                regulation.GetProperty("categoryCount").GetInt32(), regulation.GetProperty("locked").GetBoolean()));
        var regulationId = regulation.GetProperty("id").GetString();
        var (_, detail) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations/{regulationId}", it);
        Assert.False(detail.GetProperty("canManage").GetBoolean());
        Assert.Equal(5, detail.GetProperty("mappings").EnumerateArray().Count(m => m.GetProperty("categoryId").ValueKind == JsonValueKind.String));
        var office = detail.GetProperty("categories").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "MM3");
        Assert.Equal((7, 14.29m), (office.GetProperty("lifeYears").GetInt32(), office.GetProperty("ratePercent").GetDecimal()));

        // Chưa tính: số ước tính. 3 tài sản từ 10 triệu (thiếu số dư đầu kỳ), 3 công cụ dụng cụ dưới 10 triệu.
        var (_, estimate) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}", it);
        Assert.Equal(
            (true, 3, 3, 3, false),
            (estimate.GetProperty("estimated").GetBoolean(), estimate.GetProperty("total").GetProperty("count").GetInt32(), estimate.GetProperty("toolCount").GetInt32(),
                estimate.GetProperty("missingCount").GetInt32(), estimate.GetProperty("canManage").GetBoolean()));

        // Khoa không xem; phòng quản lý thiết bị không tính, không sửa.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", it)).Status);

        var (_, assets) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets?pageSize=50", finance);
        string IdOf(string code) => assets.GetProperty("items").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
        var pc1 = IdOf("DEMO-PC-01");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{pc1}/depreciation", it, new { kind = "Auto" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets/{pc1}/depreciation", nurse)).Status);

        // Còn thiếu thông tin thì tính được nhưng không chốt được.
        Assert.Equal(3, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance)).Body.GetProperty("missingCount").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/close", finance)).Status);

        // Nhập số dư đầu kỳ: bắt đầu dùng từ 2 năm trước, hao mòn lũy kế đến 31/12 năm trước.
        foreach (var (code, opening) in new[] { ("DEMO-PC-01", 4_000_000m), ("DEMO-PC-02", 5_200_000m), ("DEMO-LAP-01", 3_000_000m) })
        {
            var (saveStatus, saved) = await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{IdOf(code)}/depreciation", finance,
                new { kind = "Auto", startYear = year - 2, openingYear = year - 1, openingAccumulated = opening });
            Assert.True(saveStatus == HttpStatusCode.OK, saved.ToString());
            Assert.Equal("FixedAsset", saved.GetProperty("classification").GetString());
        }

        var (computeStatus, computed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance);
        Assert.True(computeStatus == HttpStatusCode.OK, computed.ToString());
        // Máy vi tính 7 năm, đã dùng 2 năm, còn 5 năm: (14,5 − 4) ÷ 5 = 2,1 triệu; (15,2 − 5,2) ÷ 5 = 2 triệu; (18 − 3) ÷ 5 = 3 triệu.
        var total = computed.GetProperty("total");
        Assert.Equal(
            (false, 0, 3, 47_700_000m, 12_200_000m, 7_100_000m, 19_300_000m, 28_400_000m, "Draft"),
            (computed.GetProperty("estimated").GetBoolean(), computed.GetProperty("missingCount").GetInt32(), total.GetProperty("count").GetInt32(),
                total.GetProperty("cost").GetDecimal(), total.GetProperty("openingAccumulated").GetDecimal(), total.GetProperty("amount").GetDecimal(),
                total.GetProperty("closingAccumulated").GetDecimal(), total.GetProperty("remainingValue").GetDecimal(),
                computed.GetProperty("period").GetProperty("status").GetString()));
        var (_, lines) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}/lines?search=PC-01&basis=Transition", it);
        var line = Assert.Single(lines.GetProperty("items").EnumerateArray());
        Assert.Equal(
            ("DEMO-PC-01", 2_100_000m, "Transition", "MM3", 7),
            (line.GetProperty("assetCode").GetString(), line.GetProperty("amount").GetDecimal(), line.GetProperty("basis").GetString(),
                line.GetProperty("categoryCode").GetString(), line.GetProperty("lifeYears").GetInt32()));

        // Chốt: bộ quy định khóa, nguyên giá khóa (cả ở hồ sơ thiết bị), không ghi thay đổi nguyên giá vào năm đã chốt.
        var (closeStatus, closed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/close", finance);
        Assert.True(closeStatus == HttpStatusCode.OK, closed.ToString());
        Assert.Equal("Closed", closed.GetProperty("period").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance)).Status);
        Assert.True((await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", finance)).Body[0].GetProperty("locked").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/depreciation/regulations/{regulationId}/mappings", finance, new { items = Array.Empty<object>() })).Status);
        var change = new { changedOn = Text($"{year}-06-01"), reason = "AddPart", amount = 2_000_000m, documentNumber = "BB-01 (giả lập)" };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/assets/{pc1}/cost-changes", finance, change)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{pc1}/depreciation", finance, new { kind = "Auto", cost = 20_000_000m })).Status);
        var (_, asset) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets/{pc1}", it);
        var (lockedStatus, locked) = await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{pc1}", it, new
        {
            code = "DEMO-PC-01",
            name = asset.GetProperty("name").GetString(),
            typeId = asset.GetProperty("typeId").GetString(),
            departmentId = asset.GetProperty("departmentId").GetString(),
            status = asset.GetProperty("status").GetString(),
            cost = 20_000_000m,
        });
        Assert.True(lockedStatus == HttpStatusCode.UnprocessableEntity, locked.ToString());
        var (_, card) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets/{pc1}/depreciation", it);
        Assert.Equal((year, 14_500_000m, false), (card.GetProperty("lastClosedYear").GetInt32(), card.GetProperty("cost").GetDecimal(), card.GetProperty("canManage").GetBoolean()));
        Assert.True(card.GetProperty("years")[0].GetProperty("closed").GetBoolean());

        // Mở chốt phải có lý do; mở rồi thì ghi được thay đổi nguyên giá, tính lại theo nguyên giá mới (khoản 7 Điều 14: 16,5 triệu × 14,29%).
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/reopen", finance, new { reason = "" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/reopen", it, new { reason = "x" })).Status);
        var (_, reopened) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/reopen", finance, new { reason = "Ghi bổ sung lắp thêm (giả lập)" });
        Assert.Equal("Draft", reopened.GetProperty("period").GetProperty("status").GetString());
        var (changeStatus, changed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/assets/{pc1}/cost-changes", finance, change);
        Assert.True(changeStatus == HttpStatusCode.OK, changed.ToString());
        Assert.Equal(16_500_000m, changed.GetProperty("cost").GetDecimal());
        var (_, recomputed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance);
        Assert.Equal(49_700_000m, recomputed.GetProperty("total").GetProperty("cost").GetDecimal());
        var (_, pcLines) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}/lines?search=PC-01", finance);
        var pcLine = pcLines.GetProperty("items")[0];
        Assert.Equal((2_000_000m, 16_500_000m), (pcLine.GetProperty("costIncrease").GetDecimal(), pcLine.GetProperty("cost").GetDecimal()));

        await using (var connection = new SqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT (SELECT COUNT(*) FROM dbo.EquipmentDepreciationLines), (SELECT SUM(Amount) FROM dbo.EquipmentDepreciationLines), " +
                "(SELECT COUNT(*) FROM dbo.EquipmentAssetCostChanges), (SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType = 'DepreciationPeriod'), " +
                "(SELECT Cost FROM dbo.EquipmentAssets WHERE Code = 'DEMO-PC-01')";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal((3, pcLine.GetProperty("amount").GetDecimal() + 5_000_000m, 1, 16_500_000m), (reader.GetInt32(0), reader.GetDecimal(1), reader.GetInt32(2), reader.GetDecimal(4)));
            Assert.True(reader.GetInt32(3) >= 3, string.Create(CultureInfo.InvariantCulture, $"audit rows: {reader.GetInt32(3)}"));
        }

        // Kỳ chưa chốt xóa được; xóa rồi trang hiện lại số ước tính.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Delete, $"{Base}/depreciation/years/{year}", it)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Delete, $"{Base}/depreciation/years/{year}", finance)).Status);
        Assert.True((await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}", finance)).Body.GetProperty("estimated").GetBoolean());
        Assert.Empty((await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/periods", finance)).Body.EnumerateArray());
    }

    [Fact]
    public async Task Reports_Download_AndBalanceAndCategoryFiles_RoundTripThroughExcel()
    {
        const string xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        var finance = (await _client.LoginAsync("tckt.demo", TestSettings.DemoPassword)).AccessToken!;
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var year = DateTime.UtcNow.AddHours(7).Year;

        // File số dư đầu kỳ tải về nhập lại được ngay (không sửa gì thì không đổi gì); phòng quản lý thiết bị không tải, không nhập.
        byte[] balanceFile;
        using (var file = await DownloadAsync($"{Base}/depreciation/balances/export", finance))
        {
            Assert.Equal((HttpStatusCode.OK, xlsx), (file.StatusCode, file.Content.Headers.ContentType?.MediaType));
            Assert.Equal("so-du-dau-ky-tai-san.xlsx", file.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(file.Headers.CacheControl?.NoStore);
            balanceFile = await file.Content.ReadAsByteArrayAsync();
            Assert.Equal(["Số dư đầu kỳ", "Hướng dẫn"], SheetNames(balanceFile));
        }

        using (var denied = await DownloadAsync($"{Base}/depreciation/balances/export", it))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        var same = new { fileName = "so-du.xlsx", contentBase64 = Convert.ToBase64String(balanceFile), openingYear = year - 1, commit = true };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/balances/import", it, same)).Status);
        var (sameStatus, unchanged) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/balances/import", finance, same);
        Assert.True(sameStatus == HttpStatusCode.OK, unchanged.ToString());
        Assert.Equal((true, 6, 0), (unchanged.GetProperty("committed").GetBoolean(), unchanged.GetProperty("rowCount").GetInt32(), unchanged.GetProperty("errors").GetArrayLength()));
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.EquipmentAssetFinances WHERE OpeningAccumulated IS NOT NULL"));

        // File do Phòng TCKT điền: có dòng lỗi thì không ghi dòng nào; sửa xong thì ghi cả nguyên giá, năm bắt đầu, số dư.
        var start = (year - 2).ToString(CultureInfo.InvariantCulture);
        string?[] header = ["Mã tài sản (*)", "Nguyên giá", "Năm bắt đầu tính hao mòn", "Hao mòn lũy kế đầu kỳ"];
        object Import(bool commit, params string?[][] rows) => new
        {
            fileName = "so-du.xlsx",
            contentBase64 = Convert.ToBase64String(Workbook("Số dư đầu kỳ", [header, .. rows])),
            openingYear = year - 1,
            commit,
        };
        var (badStatus, bad) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/balances/import", finance, Import(
            true, ["DEMO-PC-01", "15000000", start, "4000000"], ["KHONG-CO", null, null, "1"], ["DEMO-PC-02", null, start, "99000000"]));
        Assert.True(badStatus == HttpStatusCode.OK, bad.ToString());
        Assert.False(bad.GetProperty("committed").GetBoolean());
        Assert.Equal([3, 4], bad.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("row").GetInt32()));
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.EquipmentAssetFinances WHERE OpeningAccumulated IS NOT NULL"));
        var (goodStatus, good) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/balances/import", finance, Import(
            true, ["DEMO-PC-01", "15000000", start, "4000000"], ["DEMO-PC-02", null, start, "5200000"], ["DEMO-LAP-01", null, start, "3000000"]));
        Assert.True(goodStatus == HttpStatusCode.OK, good.ToString());
        Assert.True(good.GetProperty("committed").GetBoolean());
        Assert.Equal(3, await CountAsync(Text($"SELECT COUNT(*) FROM dbo.EquipmentAssetFinances WHERE OpeningYear = {year - 1} AND StartYear = {year - 2} AND OpeningAccumulated > 0")));
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.EquipmentAssets WHERE Code = 'DEMO-PC-01' AND Cost = 15000000"));
        var (_, balances) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/balances", it);
        var pc1 = balances.EnumerateArray().Single(b => b.GetProperty("assetCode").GetString() == "DEMO-PC-01");
        Assert.Equal((15_000_000m, year - 2, 4_000_000m), (pc1.GetProperty("cost").GetDecimal(), pc1.GetProperty("startYear").GetInt32(), pc1.GetProperty("openingAccumulated").GetDecimal()));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/balances", nurse)).Status);

        // Tính xong: đủ thông tin, (15 − 4) ÷ 5 + 2 + 3 = 7,2 triệu.
        var (_, computed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance);
        Assert.Equal((0, 7_200_000m), (computed.GetProperty("missingCount").GetInt32(), computed.GetProperty("total").GetProperty("amount").GetDecimal()));

        // Các báo cáo: phòng quản lý thiết bị tải được, khoa thì không.
        foreach (var (url, name, type) in new[]
        {
            ($"{Base}/depreciation/years/{year}/export", Text($"bang-tinh-hao-mon-{year}.xlsx"), xlsx),
            ($"{Base}/depreciation/years/{year}/ledger", Text($"so-tai-san-co-dinh-{year}.xlsx"), xlsx),
            ($"{Base}/depreciation/years/{year}/pdf", Text($"bang-tinh-hao-mon-{year}.pdf"), "application/pdf"),
            ($"{Base}/assets/{pc1.GetProperty("assetId").GetString()}/depreciation/card", "the-tai-san-DEMO-PC-01.pdf", "application/pdf"),
        })
        {
            using var file = await DownloadAsync(url, it);
            Assert.True(file.StatusCode == HttpStatusCode.OK, url);
            Assert.Equal((type, name), (file.Content.Headers.ContentType?.MediaType, file.Content.Headers.ContentDisposition?.FileName?.Trim('"')));
            Assert.True(file.Headers.CacheControl?.NoStore);
            var bytes = await file.Content.ReadAsByteArrayAsync();
            Assert.Equal(type == xlsx ? "PK"u8.ToArray() : "%P"u8.ToArray(), bytes[..2]);
            using var denied = await DownloadAsync(url, nurse);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        using (var alerts = await DownloadAsync($"{Base}/depreciation/alerts/export?group=It", it))
        {
            Assert.Equal((HttpStatusCode.OK, xlsx), (alerts.StatusCode, alerts.Content.Headers.ContentType?.MediaType));
        }

        // Danh mục loại tài sản: tải về, nhập lại nguyên file thì cập nhật đủ 17 loại, không thêm loại nào.
        var (_, regulations) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", finance);
        var regulationId = regulations[0].GetProperty("id").GetString();
        byte[] categoryFile;
        using (var file = await DownloadAsync($"{Base}/depreciation/regulations/{regulationId}/categories/export", it))
        {
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
            categoryFile = await file.Content.ReadAsByteArrayAsync();
            Assert.Equal(["Loại tài sản", "Hướng dẫn"], SheetNames(categoryFile));
        }

        var categories = new { fileName = "loai.xlsx", contentBase64 = Convert.ToBase64String(categoryFile), commit = true };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/regulations/{regulationId}/categories/import", it, categories)).Status);
        var (categoryStatus, imported) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/regulations/{regulationId}/categories/import", finance, categories);
        Assert.True(categoryStatus == HttpStatusCode.OK, imported.ToString());
        Assert.Equal((true, 0, 17), (imported.GetProperty("committed").GetBoolean(), imported.GetProperty("added").GetInt32(), imported.GetProperty("updated").GetInt32()));
        var extra = new
        {
            fileName = "loai.xlsx",
            contentBase64 = Convert.ToBase64String(Workbook(
                "Loại tài sản",
                ["Mã loại (*)", "Tên loại tài sản (*)", "Nhóm tài sản (*)", "Thời gian sử dụng (năm)", "Tỷ lệ hao mòn (% năm)"],
                ["MM3", "Máy vi tính, máy in (giả lập sửa tên)", "Máy móc, thiết bị", "7", "14,29"],
                ["MOI-1", "Loại bổ sung (giả lập)", "Máy móc, thiết bị", "4", null])),
            commit = true,
        };
        var (extraStatus, added) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/regulations/{regulationId}/categories/import", finance, extra);
        Assert.True(extraStatus == HttpStatusCode.OK, added.ToString());
        Assert.Equal((true, 1, 1), (added.GetProperty("committed").GetBoolean(), added.GetProperty("added").GetInt32(), added.GetProperty("updated").GetInt32()));
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.EquipmentDepreciationCategories WHERE Code = 'MOI-1' AND LifeYears = 4 AND RatePercent = 25"));
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.EquipmentDepreciationCategories WHERE Code = 'MM3' AND RatePercent = 14.29 AND Name LIKE N'%giả lập sửa tên%'"));
        Assert.Equal(18, await CountAsync("SELECT COUNT(*) FROM dbo.EquipmentDepreciationCategories"));
    }

    private async Task<HttpResponseMessage> DownloadAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private async Task<int> CountAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sqlText;
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static string[] SheetNames(byte[] workbook)
    {
        using var zip = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read);
        using var stream = zip.GetEntry("xl/workbook.xml")!.Open();
        return [.. System.Xml.Linq.XDocument.Load(stream).Descendants().Where(e => e.Name.LocalName == "sheet").Select(e => e.Attribute("name")!.Value)];
    }

    /// <summary>File .xlsx tối giản như bảng tính khác tạo: một trang, chữ trong ô (inline string), không định dạng.</summary>
    private static byte[] Workbook(string sheetName, params string?[][] rows)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var sheet = new StringBuilder($"<worksheet xmlns=\"{main}\"><sheetData>");
        for (var r = 0; r < rows.Length; r++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
            for (var c = 0; c < rows[r].Length; c++)
            {
                if (rows[r][c] is { } value)
                {
                    sheet.Append(CultureInfo.InvariantCulture,
                        $"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(value)}</t></is></c>");
                }
            }

            sheet.Append("</row>");
        }

        sheet.Append("</sheetData></worksheet>");
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string path, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }

            Part("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"{sheetName}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels",
                $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Part("xl/worksheets/sheet1.xml", sheet.ToString());
        }

        return stream.ToArray();
    }
}
