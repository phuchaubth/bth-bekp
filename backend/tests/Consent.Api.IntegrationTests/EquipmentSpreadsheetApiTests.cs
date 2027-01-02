using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Xuất, nhập danh sách thiết bị bằng Excel (quyết định 72) qua API với SQL Server thật: file xuất đọc lại được bằng chính bộ nhập,
/// file mẫu, nhập tất cả hoặc không, mã tự sinh từ sequence, chi tiết cấu hình nhiều dòng, phân quyền. Dữ liệu demo giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class EquipmentSpreadsheetApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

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

    [GeneratedRegex(@"^danh-sach-thiet-bi-\d{8}-\d{4}\.xlsx$")]
    private static partial Regex ExportFileName();

    [GeneratedRegex(@"^PC-NOI-\d{4}-\d{5}$")]
    private static partial Regex GeneratedPcCode();

    [GeneratedRegex(@"^MIN-KHO-\d{4}-\d{5}$")]
    private static partial Regex GeneratedPrinterCode();

    private async Task<(HttpResponseMessage Response, byte[] Content)> DownloadAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(request);
        return (response, await response.Content.ReadAsByteArrayAsync());
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> ImportAsync(string token, byte[] file, bool commit, string fileName = "thiet-bi.xlsx") =>
        _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets/import", token, new
        {
            fileName,
            contentBase64 = $"data:{Xlsx};base64,{Convert.ToBase64String(file)}",
            commit,
        });

    private static List<string> Errors(JsonElement result) =>
        [.. result.GetProperty("errors").EnumerateArray().Select(e => $"{e.GetProperty("row").GetInt32()}|{e.GetProperty("column").GetString()}|{e.GetProperty("message").GetString()}")];

    /// <summary>File .xlsx tối giản như bảng tính khác tạo: một trang "Thiết bị", chữ trong ô (inline string), không định dạng.</summary>
    private static byte[] Workbook(params string?[][] rows)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var sheet = new StringBuilder($"<worksheet xmlns=\"{main}\"><sheetData>");
        for (var r = 0; r < rows.Length; r++)
        {
            sheet.Append(System.Globalization.CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
            for (var c = 0; c < rows[r].Length; c++)
            {
                if (rows[r][c] is { } value)
                {
                    sheet.Append(System.Globalization.CultureInfo.InvariantCulture,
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

            Part("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"Thiết bị\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels",
                $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Part("xl/worksheets/sheet1.xml", sheet.ToString());
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task ExportReadsBackWithTheImporter_TemplateImport_AllOrNothing_GeneratedCodes_Permissions()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        // Điều dưỡng khoa Nội xuất danh sách: chỉ thiết bị khoa Nội; không tải file mẫu, không nhập.
        var (export, exported) = await DownloadAsync("/api/v1/equipment/assets/export", nurse);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal(Xlsx, export.Content.Headers.ContentType!.MediaType);
        Assert.Equal("no-store", export.Headers.CacheControl!.ToString());
        Assert.Matches(ExportFileName(), export.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.Equal(HttpStatusCode.Forbidden, (await DownloadAsync("/api/v1/equipment/assets/export?warehouse=true", nurse)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DownloadAsync("/api/v1/equipment/assets/import-template", nurse)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ImportAsync(nurse, exported, commit: false)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await ImportAsync(technician, exported, commit: false)).Status);

        // File xuất ra nhập lại được (cùng cột với file mẫu): loại, khoa ghi bằng tên vẫn nhận; mã, serial đã có thì báo từng dòng.
        var (backStatus, back) = await ImportAsync(it, exported, commit: false);
        Assert.True(backStatus == HttpStatusCode.OK, back.ToString());
        Assert.Equal(3, back.GetProperty("rowCount").GetInt32());
        Assert.Equal(
            [
                "2|Mã tài sản|Mã DEMO-MIN-01 đã có trên phần mềm.",
                "2|Số serial|Số serial SN-DEMO-MIN-01 đã có ở tài sản DEMO-MIN-01.",
                "3|Mã tài sản|Mã DEMO-PC-02 đã có trên phần mềm.",
                "3|Số serial|Số serial SN-DEMO-PC-02 đã có ở tài sản DEMO-PC-02.",
                "4|Mã tài sản|Mã DEMO-SW-01 đã có trên phần mềm.",
                "4|Số serial|Số serial SN-DEMO-SW-01 đã có ở tài sản DEMO-SW-01.",
            ],
            Errors(back));

        // File mẫu: trang Thiết bị chỉ có tiêu đề, nhập ngay thì báo không có dòng nào.
        var (template, templateFile) = await DownloadAsync("/api/v1/equipment/assets/import-template", it);
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal("mau-nhap-thiet-bi.xlsx", template.Content.Headers.ContentDisposition!.FileNameStar);
        var (emptyStatus, empty) = await ImportAsync(it, templateFile, commit: false);
        Assert.Equal(HttpStatusCode.BadRequest, emptyStatus);
        Assert.Equal("File không có dòng tài sản nào dưới dòng tiêu đề.", empty.GetProperty("errors").GetProperty("file")[0].GetString());
        var (notExcel, notExcelBody) = await ImportAsync(it, Encoding.UTF8.GetBytes("Tên tài sản,Loại thiết bị"), commit: false, "danh-sach.csv");
        Assert.Equal(HttpStatusCode.BadRequest, notExcel);
        Assert.StartsWith("File không phải Excel .xlsx", notExcelBody.GetProperty("errors").GetProperty("file")[0].GetString(), StringComparison.Ordinal);

        // File tự làm (dòng tên bảng phía trên, tên cột viết tắt): kiểm tra rồi nhập; mã sinh từ sequence; chi tiết nhiều dòng giữ nguyên.
        var file = Workbook(
            ["DANH SÁCH THIẾT BỊ NHẬP THỬ (giả lập)"],
            ["Tên thiết bị", "Loại", "Khoa", "Số serial", "Ngày mua", "Chi tiết cấu hình"],
            ["Máy tính nhập từ Excel (giả lập)", "pc", "NOI", "SN-XL-01", "15/03/2025", "CPU: Core i5\nRAM: 2 x 8 GB"],
            ["Máy in nhập từ Excel (giả lập)", "Máy in", null, "SN-XL-02", null, null]);
        var (checkStatus, check) = await ImportAsync(it, file, commit: false);
        Assert.True(checkStatus == HttpStatusCode.OK, check.ToString());
        Assert.False(check.GetProperty("committed").GetBoolean());
        Assert.Empty(Errors(check));
        Assert.Equal(2, check.GetProperty("rows").GetArrayLength());

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        async Task<int> CountAsync()
        {
            await using var count = new SqlCommand("SELECT COUNT(*) FROM EquipmentAssets", connection);
            return (int)(await count.ExecuteScalarAsync())!;
        }

        var before = await CountAsync();
        var (commitStatus, committed) = await ImportAsync(it, file, commit: true);
        Assert.True(commitStatus == HttpStatusCode.OK, committed.ToString());
        Assert.True(committed.GetProperty("committed").GetBoolean());
        var codes = committed.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("code").GetString()!).ToList();
        Assert.Matches(GeneratedPcCode(), codes[0]);
        Assert.Matches(GeneratedPrinterCode(), codes[1]);
        Assert.Equal(before + 2, await CountAsync());

        await using (var saved = new SqlCommand(
            "SELECT a.Code, a.Status, a.PurchaseDate, a.ConfigurationDetail, e.Description FROM EquipmentAssets a " +
            "JOIN EquipmentAssetEvents e ON e.AssetId = a.Id WHERE a.SerialNumber = 'SN-XL-01'", connection))
        await using (var reader = await saved.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(codes[0], reader.GetString(0));
            Assert.Equal("InUse", reader.GetString(1));
            Assert.Equal(new DateTime(2025, 3, 15), reader.GetDateTime(2));
            Assert.Equal("CPU: Core i5\nRAM: 2 x 8 GB", reader.GetString(3));
            Assert.Equal(
                "Lập hồ sơ tài sản (nhập từ file Excel, dòng 3): Máy tính nhập từ Excel (giả lập) (Máy tính để bàn), Khoa Nội tổng hợp, đang sử dụng.",
                reader.GetString(4));
            Assert.False(await reader.ReadAsync());
        }

        // Nhập lại cùng file: số serial đã có, không nhập thêm dòng nào.
        var (againStatus, again) = await ImportAsync(it, file, commit: true);
        Assert.Equal(HttpStatusCode.OK, againStatus);
        Assert.False(again.GetProperty("committed").GetBoolean());
        Assert.Equal(
            [$"3|Số serial|Số serial SN-XL-01 đã có ở tài sản {codes[0]}.", $"4|Số serial|Số serial SN-XL-02 đã có ở tài sản {codes[1]}."],
            Errors(again));
        Assert.Equal(before + 2, await CountAsync());

        // Phòng CNTT xuất theo bộ lọc (tìm theo serial): chỉ hai tài sản vừa nhập, xếp theo mã; nhập lại thì báo trùng mã, trùng serial.
        var (filtered, filteredFile) = await DownloadAsync("/api/v1/equipment/assets/export?search=SN-XL", it);
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        var (_, reimport) = await ImportAsync(it, filteredFile, commit: false);
        Assert.Equal(2, reimport.GetProperty("rowCount").GetInt32());
        Assert.Equal(
            [
                $"2|Mã tài sản|Mã {codes[1]} đã có trên phần mềm.",
                $"2|Số serial|Số serial SN-XL-02 đã có ở tài sản {codes[1]}.",
                $"3|Mã tài sản|Mã {codes[0]} đã có trên phần mềm.",
                $"3|Số serial|Số serial SN-XL-01 đã có ở tài sản {codes[0]}.",
            ],
            Errors(reimport));
    }
}
