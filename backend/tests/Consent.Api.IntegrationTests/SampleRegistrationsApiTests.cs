using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Consent.Api.Infrastructure;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118) qua API, với SQL Server thật: tài khoản đơn
/// vị (donvi.demo, đơn vị DV01) lập, sửa phiếu; tìm theo họ tên không dấu, số hộ chiếu; bộ phận nhận mẫu (nhanmau.demo) xem theo đơn
/// vị, xuất Excel, danh sách PDF, in PDF, thu hồi phiếu; số căn cước, số thẻ BHYT, số điện thoại lưu dạng bản mã; tài khoản đơn vị
/// không phải nhân viên, bị từ chối ở mọi endpoint ngoài phân hệ gửi mẫu và phiên đăng nhập; đổi đơn vị, ngưng sử dụng tài khoản có
/// hiệu lực ngay. Quyết định 119: bệnh viện tra phiếu theo số, nhận mẫu (chỉ phiếu còn chờ nhận mẫu, mỗi phiếu một lần), người quản
/// lý hủy nhận mẫu ghi nhầm; hạn nhận mẫu theo tham số, lọc theo trạng thái. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class SampleRegistrationsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/sample-registrations";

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

    private async Task<string> LoginAsync(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    /// <summary>Nhân viên mới của bệnh viện chỉ có các quyền đã cho (vai trò riêng), đã đổi mật khẩu lần đầu.</summary>
    private async Task<string> NewStaffAsync(string admin, string userName, string fullName, params string[] permissions)
    {
        var (roleStatus, role) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/roles", admin, new { name = $"Vai trò {userName} (giả lập)", permissions });
        Assert.True(roleStatus == HttpStatusCode.Created, role.ToString());
        var (userStatus, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName,
            roleIds = new[] { role.GetProperty("id").GetString() },
            password = "Mat-Khau-Tam-2026",
        });
        Assert.True(userStatus == HttpStatusCode.Created, user.ToString());
        var login = await _client.LoginAsync(userName, "Mat-Khau-Tam-2026");
        var (changed, session) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/auth/change-password", login.AccessToken,
            new { currentPassword = "Mat-Khau-Tam-2026", newPassword = "Gui-Mau-Gia-Lap-2026!" });
        Assert.True(changed == HttpStatusCode.OK, session.ToString());
        Assert.Equal(
            permissions.Order(StringComparer.Ordinal),
            session.GetProperty("user").GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).Order(StringComparer.Ordinal));
        return session.GetProperty("accessToken").GetString()!;
    }

    /// <summary>Gọi API và kiểm tra bị từ chối đúng mã HTTP, đúng mã lỗi.</summary>
    private async Task<JsonElement> RefusedAsync(
        HttpStatusCode expected, string code, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, problem) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == expected, $"{method} {path}: {(int)status} {problem}");
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem;
    }

    private static object Form(
        string fullName = "Nguyễn Văn Mẫu (giả lập)",
        string? citizenId = "001085000123",
        string phone = "0900000123",
        string religion = "Không") => new
    {
        fullName,
        gender = "Male",
        dateOfBirth = "1985-03-12",
        ethnicity = "Kinh",
        religion,
        educationLevel = "12/12",
        citizenId,
        healthInsuranceNumber = "DN4790000000123",
        occupation = "Kỹ sư",
        permanentAddress = "Số 1 Đường Thử Nghiệm, Phường Mẫu (giả lập)",
        currentAddress = (string?)null,
        phoneNumber = phone,
    };

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<(HttpStatusCode Status, string? ContentType, byte[] Content)> DownloadAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsByteArrayAsync());
    }

    private async Task<List<Dictionary<string, object?>>> RowsAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync())
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i)));
        }

        return rows;
    }

    /// <summary>Lùi giờ lập của một phiếu thẳng trong CSDL (giả lập phiếu lập từ trước; API không cho sửa giờ lập).</summary>
    private async Task ShiftCreatedAsync(string id, int hours)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE SampleRegistrations SET CreatedAtUtc = DATEADD(hour, @hours, CreatedAtUtc) WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@hours", hours);
        command.Parameters.AddWithValue("@id", Guid.Parse(id));
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private async Task<string[]> IdsAsync(string query, string token) =>
        [.. (await OkAsync(HttpMethod.Get, $"{Base}{query}", token)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString()!).Order(StringComparer.Ordinal)];

    private static string[] Sorted(params string[] values) => [.. values.Order(StringComparer.Ordinal)];

    /// <summary>Giá trị một cột (theo tên cột ở dòng tiêu đề) của trang đầu trong file Excel xuất ra; ô trống là chuỗi rỗng.</summary>
    private static List<string> SheetColumn(byte[] workbook, string header)
    {
        using var zip = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read);
        using var stream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var rows = XDocument.Load(stream).Descendants().Where(e => e.Name.LocalName == "row")
            .Select(row => row.Elements().ToDictionary(
                cell => string.Concat(cell.Attribute("r")!.Value.TakeWhile(char.IsLetter)),
                cell => string.Concat(cell.Descendants().Where(e => e.Name.LocalName is "t" or "v").Select(e => e.Value))))
            .ToList();
        var column = rows[0].Single(cell => cell.Value == header).Key;
        return [.. rows.Skip(1).Select(row => row.GetValueOrDefault(column, string.Empty))];
    }

    [Fact]
    public async Task UnitRegisters_HospitalListsByUnit_ExportsPrintsCancels_NumbersAreEncrypted_AndEverythingIsAudited()
    {
        var unit = await LoginAsync("donvi.demo");
        var receiver = await LoginAsync("nhanmau.demo");

        var context = await OkAsync(HttpMethod.Get, $"{Base}/context", unit);
        Assert.True(context.GetProperty("canRegister").GetBoolean());
        Assert.False(context.GetProperty("canReadAll").GetBoolean());
        Assert.False(context.GetProperty("canReceive").GetBoolean());
        Assert.Equal(24, context.GetProperty("validHours").GetInt32());
        Assert.Equal("DV01", context.GetProperty("unit").GetProperty("code").GetString());

        // Đơn vị lập hai phiếu; số phiếu lấy từ sequence. Phiếu sai không lấy số.
        var (invalidStatus, invalid) = await _client.SendJsonAsync(HttpMethod.Post, Base, unit, Form(phone: "09"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidStatus);
        Assert.Equal("samples.rule", invalid.GetProperty("code").GetString());
        var first = await OkAsync(HttpMethod.Post, Base, unit, Form());
        var second = await OkAsync(HttpMethod.Post, Base, unit, Form("Trần Thị Hộ Chiếu (giả lập)", citizenId: "c 1234567", religion: "phật giáo"));
        Assert.Matches(NumberPattern(), first.GetProperty("number").GetString()!);
        Assert.EndsWith("-000001", first.GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("-000002", second.GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.Equal("C1234567", second.GetProperty("citizenId").GetString());
        Assert.Equal("Phật giáo", second.GetProperty("religion").GetString());
        Assert.Equal("Đơn vị gửi mẫu Demo", first.GetProperty("createdByName").GetString());
        Assert.Equal("Pending", first.GetProperty("status").GetString());
        Assert.Equal(first.GetProperty("createdAtUtc").GetDateTimeOffset().AddHours(24), first.GetProperty("receiveDeadlineUtc").GetDateTimeOffset());
        Assert.True(first.GetProperty("canEdit").GetBoolean());
        Assert.False(first.GetProperty("canReceive").GetBoolean());
        var firstId = first.GetProperty("id").GetString();
        var secondId = second.GetProperty("id").GetString();

        // Tìm theo họ tên không dấu, thứ tự chữ bất kỳ; theo số hộ chiếu (chỉ mục mù), theo số phiếu.
        Assert.Equal(firstId, Assert.Single((await OkAsync(HttpMethod.Get, $"{Base}?keyword=mau%20nguyen", unit)).GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(secondId, Assert.Single((await OkAsync(HttpMethod.Get, $"{Base}?keyword=C1234567", unit)).GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(firstId, Assert.Single((await OkAsync(HttpMethod.Get, $"{Base}?keyword=001085000123", unit)).GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(2, (await OkAsync(HttpMethod.Get, $"{Base}?keyword=CLS-", unit)).GetProperty("totalCount").GetInt32());

        // Sửa phiếu của đơn vị mình.
        var edited = await OkAsync(HttpMethod.Put, $"{Base}/{firstId}", unit, Form("Nguyễn Văn Sửa (giả lập)"));
        Assert.Equal("Nguyễn Văn Sửa (giả lập)", edited.GetProperty("fullName").GetString());

        // Bộ phận nhận mẫu thêm đơn vị thứ hai; lọc theo đơn vị; danh sách che số, chi tiết đủ số.
        var dv02 = await OkAsync(HttpMethod.Post, "/api/v1/sample-units", receiver, new { code = "dv02", name = "Trung tâm Demo (giả lập)", note = (string?)null, isActive = true });
        Assert.Equal("DV02", dv02.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/sample-units", receiver, new { code = "DV02", name = "Trùng (giả lập)" })).Status);
        var units = await OkAsync(HttpMethod.Get, "/api/v1/sample-units", receiver);
        Assert.Equal(1, units.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "DV01").GetProperty("accountCount").GetInt32());
        var dv01Id = units.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "DV01").GetProperty("id").GetString();
        var list = await OkAsync(HttpMethod.Get, $"{Base}?unitId={dv01Id}", receiver);
        Assert.Equal(2, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, $"{Base}?unitId={dv02.GetProperty("id").GetString()}", receiver)).GetProperty("totalCount").GetInt32());
        var row = list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetString() == firstId);
        Assert.Equal("0010******23", row.GetProperty("citizenIdMasked").GetString());
        Assert.False(row.TryGetProperty("citizenId", out _));
        Assert.Equal("Pending", row.GetProperty("status").GetString());
        var detail = await OkAsync(HttpMethod.Get, $"{Base}/{firstId}", receiver);
        Assert.Equal("001085000123", detail.GetProperty("citizenId").GetString());
        Assert.False(detail.GetProperty("canEdit").GetBoolean());
        Assert.True(detail.GetProperty("canCancel").GetBoolean());
        Assert.True(detail.GetProperty("canReceive").GetBoolean());
        Assert.True(detail.GetProperty("sampleUnitIsActive").GetBoolean());

        // Bệnh viện không sửa được phiếu; bộ phận nhận mẫu thu hồi phiếu lập nhầm, đơn vị không sửa được phiếu đã thu hồi.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/{secondId}", receiver, Form())).Status);
        var cancelled = await OkAsync(HttpMethod.Post, $"{Base}/{secondId}/cancel", receiver, new { reason = "Lập trùng phiếu" });
        Assert.True(cancelled.GetProperty("isCancelled").GetBoolean());
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.False(cancelled.GetProperty("canReceive").GetBoolean());
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.cancelled", HttpMethod.Put, $"{Base}/{secondId}", unit, Form());
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.cancelled", HttpMethod.Post, $"{Base}/{secondId}/cancel", unit, new { reason = "Thu hồi lần nữa" });
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, $"{Base}?state=Active", receiver)).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, $"{Base}?state=Cancelled", receiver)).GetProperty("totalCount").GetInt32());
        Assert.Equal(2, (await OkAsync(HttpMethod.Get, Base, receiver)).GetProperty("totalCount").GetInt32());

        // Excel, danh sách PDF, PDF nhiều phiếu (bệnh viện), PDF một phiếu (đơn vị).
        var excel = await DownloadAsync($"{Base}/export?unitId={dv01Id}", receiver);
        Assert.Equal(HttpStatusCode.OK, excel.Status);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.ContentType);
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(excel.Content, 0, 2));
        Assert.Equal(["Chờ nhận mẫu", "Đã thu hồi: Lập trùng phiếu"], SheetColumn(excel.Content, "Trạng thái"));
        Assert.Equal(2, SheetColumn(excel.Content, "Hạn nhận mẫu").Count(value => value.Length > 0));
        Assert.Equal([string.Empty, string.Empty], SheetColumn(excel.Content, "Người nhận mẫu"));
        var listPdf = await DownloadAsync($"{Base}/export-pdf?unitId={dv01Id}", receiver);
        Assert.Equal(HttpStatusCode.OK, listPdf.Status);
        Assert.Equal("application/pdf", listPdf.ContentType);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(listPdf.Content, 0, 4));
        var ownListPdf = await DownloadAsync($"{Base}/export-pdf?state=Pending", unit);
        Assert.Equal(HttpStatusCode.OK, ownListPdf.Status);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(ownListPdf.Content, 0, 4));
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.nothing_to_export", HttpMethod.Get, $"{Base}/export-pdf?keyword=khong-co-phieu-nao", receiver);
        var batch = await DownloadAsync($"{Base}/pdf?unitId={dv01Id}", receiver);
        Assert.Equal(HttpStatusCode.OK, batch.Status);
        Assert.Equal("application/pdf", batch.ContentType);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(batch.Content, 0, 4));
        var single = await DownloadAsync($"{Base}/{firstId}/pdf", unit);
        Assert.Equal(HttpStatusCode.OK, single.Status);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(single.Content, 0, 4));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await DownloadAsync($"{Base}/pdf?keyword=khong-co-phieu-nao", receiver)).Status);

        // CSDL: số căn cước, số thẻ BHYT, số điện thoại là bản mã; chỉ mục mù có cho số căn cước, số hộ chiếu.
        var stored = await RowsAsync("SELECT Number, CitizenIdEncrypted, HealthInsuranceNumberEncrypted, PhoneNumberEncrypted, CitizenIdHash FROM SampleRegistrations ORDER BY Number");
        Assert.Equal(2, stored.Count);
        foreach (var data in stored)
        {
            Assert.DoesNotContain("001085000123", (string)data["CitizenIdEncrypted"]!, StringComparison.Ordinal);
            Assert.DoesNotContain("C1234567", (string)data["CitizenIdEncrypted"]!, StringComparison.Ordinal);
            Assert.DoesNotContain("DN4790000000123", (string)data["HealthInsuranceNumberEncrypted"]!, StringComparison.Ordinal);
            Assert.DoesNotContain("0900000123", (string)data["PhoneNumberEncrypted"]!, StringComparison.Ordinal);
            Assert.Equal(64, ((string)data["CitizenIdHash"]!).Length);
        }

        // Nhật ký: lập, sửa, thu hồi (tự động, số đã che), xem chi tiết, xuất (Excel, danh sách PDF), in.
        var audits = await RowsAsync("SELECT Action, EntityType, Details FROM AuditLogs WHERE EntityType = 'SampleRegistration'");
        Assert.Equal(2, audits.Count(a => (string)a["Action"]! == "Create"));
        Assert.True(audits.Count(a => (string)a["Action"]! == "Update") >= 2);
        Assert.Contains(audits, a => (string)a["Action"]! == "SampleRegistrations.Viewed");
        var exports = audits.Where(a => (string)a["Action"]! == "SampleRegistrations.Exported").Select(a => (string)a["Details"]!).ToList();
        Assert.Equal(3, exports.Count);
        Assert.Single(exports, details => details.Contains("\"format\":\"xlsx\"", StringComparison.Ordinal));
        Assert.Equal(2, exports.Count(details => details.Contains("\"format\":\"pdf\"", StringComparison.Ordinal)));
        Assert.Equal(2, audits.Count(a => (string)a["Action"]! == "SampleRegistrations.Printed"));
        Assert.All(audits, a => Assert.DoesNotContain("001085000123", a["Details"] as string ?? string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnitAccount_IsNotStaff_SeesNothingElse_AndMovingStoppingOrLockingItAppliesAtOnce()
    {
        var unit = await LoginAsync("donvi.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var receiver = await LoginAsync("nhanmau.demo");
        var admin = await _client.LoginAsAdministratorAsync();
        var created = await OkAsync(HttpMethod.Post, Base, unit, Form());
        var id = created.GetProperty("id").GetString();

        // Tài khoản đơn vị chỉ vào được phân hệ gửi mẫu: không thấy người bệnh, phiếu, nhân viên, khoa/phòng, vai trò của bệnh viện.
        foreach (var path in new[]
                 {
                     "/api/v1/patients", "/api/v1/consent-forms", "/api/v1/meetings/people", "/api/v1/sample-units", "/api/v1/users",
                     "/api/v1/departments", "/api/v1/roles", "/api/v1/permissions", "/api/v1/duty/hospital", "/api/v1/attendance/me",
                 })
        {
            var (status, problem) = await _client.SendJsonAsync(HttpMethod.Get, path, unit);
            Assert.True(status == HttpStatusCode.Forbidden, $"{path}: {status}");
            Assert.Equal(SampleUnitAccessMiddleware.ErrorCode, problem.GetProperty("code").GetString());
        }

        // Phiên làm việc vẫn dùng được: thông tin tài khoản (chỉ hai quyền cố định), các tính năng đang bật.
        var me = await OkAsync(HttpMethod.Get, "/api/v1/auth/me", unit);
        Assert.Equal(["access.remote", "samples.register"], me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).Order(StringComparer.Ordinal));
        await OkAsync(HttpMethod.Get, "/api/v1/features", unit);

        // Không phải nhân viên: không có trong danh sách mời họp; nhân viên không có quyền gửi mẫu không xem được phiếu.
        var people = await OkAsync(HttpMethod.Get, "/api/v1/meetings/people?search=demo", doctor);
        Assert.DoesNotContain(people.EnumerateArray(), p => p.ToString().Contains("donvi.demo", StringComparison.Ordinal)
            || p.ToString().Contains("Đơn vị gửi mẫu Demo", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, Base, doctor)).Status);

        // Quản trị gắn tài khoản sang đơn vị khác: ngay lần gọi sau, tài khoản không còn thấy phiếu của đơn vị cũ.
        var dv00 = await OkAsync(HttpMethod.Post, "/api/v1/sample-units", receiver, new { code = "DV00", name = "Trung tâm Demo (giả lập)", note = (string?)null, isActive = true });
        var user = Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/users?keyword=donvi.demo", admin)).GetProperty("items").EnumerateArray());
        Assert.Equal("Phòng khám Đa khoa Demo (giả lập)", user.GetProperty("sampleUnitName").GetString());
        var userId = user.GetProperty("id").GetString();
        var account = await OkAsync(HttpMethod.Get, $"/api/v1/users/{userId}", admin);
        var roleIds = account.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToArray();
        var (badStatus, bad) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/users/{userId}", admin, new
        {
            fullName = "Đơn vị gửi mẫu Demo",
            roleIds,
            departmentId = (await RowsAsync("SELECT TOP 1 Id FROM Departments WHERE Code = 'HSH'"))[0]["Id"],
            sampleUnitId = dv00.GetProperty("id").GetString(),
        });
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.True(bad.GetProperty("errors").TryGetProperty("departmentId", out _), bad.ToString());
        await OkAsync(HttpMethod.Put, $"/api/v1/users/{userId}", admin, new
        {
            fullName = "Đơn vị gửi mẫu Demo",
            roleIds,
            sampleUnitId = dv00.GetProperty("id").GetString(),
        });

        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", unit)).Status);
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, Base, unit)).GetProperty("totalCount").GetInt32());
        Assert.Equal("DV00", (await OkAsync(HttpMethod.Get, $"{Base}/context", unit)).GetProperty("unit").GetProperty("code").GetString());

        // File xuất của bệnh viện xếp theo mã đơn vị rồi giờ lập: phiếu của DV00 (lập sau) đứng trước phiếu của DV01 (lập trước).
        await OkAsync(HttpMethod.Post, Base, unit, Form("Lê Văn Sau (giả lập)", citizenId: null));
        var export = await DownloadAsync($"{Base}/export", receiver);
        Assert.Equal(HttpStatusCode.OK, export.Status);
        Assert.Equal(["DV00", "DV01"], SheetColumn(export.Content, "Mã đơn vị gửi mẫu"));
        Assert.Equal(["Lê Văn Sau (giả lập)", "Nguyễn Văn Mẫu (giả lập)"], SheetColumn(export.Content, "Họ và tên"));

        // Đơn vị ngưng dùng: tài khoản không lập được phiếu mới.
        await OkAsync(HttpMethod.Put, $"/api/v1/sample-units/{dv00.GetProperty("id").GetString()}", receiver, new { code = "DV00", name = "Trung tâm Demo (giả lập)", isActive = false });
        var (stoppedStatus, stopped) = await _client.SendJsonAsync(HttpMethod.Post, Base, unit, Form());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stoppedStatus);
        Assert.Equal("samples.unit_inactive", stopped.GetProperty("code").GetString());

        // Quản trị ngưng sử dụng tài khoản đơn vị: token đang còn hạn cũng không dùng được phân hệ nữa (không chờ hết phiên).
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/users/{userId}/lock", admin)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendJsonAsync(HttpMethod.Get, Base, unit)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/context", unit)).Status);
    }

    /// <summary>
    /// Tài khoản đơn vị gửi mẫu là người ngoài bệnh viện, đăng nhập từ internet: duyệt mọi endpoint của API, endpoint nào cần đăng
    /// nhập mà không gắn <see cref="AllowSampleUnitAttribute"/> đều trả 403 trước khi tới nghiệp vụ. Danh sách endpoint được gắn là
    /// cố định: thêm endpoint mới không tự mở cho người ngoài, muốn mở phải sửa danh sách này. Tài khoản đơn vị vừa được cấp (còn phải
    /// đổi mật khẩu tạm, token chưa có quyền nào) cũng bị từ chối như vậy: không gọi được endpoint chỉ cần đăng nhập của nhân viên.
    /// </summary>
    [Fact]
    public async Task UnitAccount_IsRefusedByEveryEndpointOutsideItsOwnModuleAndSession()
    {
        var unit = await LoginAsync("donvi.demo");
        var admin = await _client.LoginAsAdministratorAsync();
        var roleId = (await OkAsync(HttpMethod.Get, "/api/v1/roles", admin)).EnumerateArray()
            .Single(r => r.GetProperty("code").GetString() == "SAMPLE_UNIT").GetProperty("id").GetString();
        var unitId = (await OkAsync(HttpMethod.Get, "/api/v1/sample-units", admin)).EnumerateArray()
            .Single(u => u.GetProperty("code").GetString() == "DV01").GetProperty("id").GetString();
        var (createdStatus, createdUser) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName = "donvi.tam",
            fullName = "Nhân viên Đơn vị Tạm (giả lập)",
            roleIds = new[] { roleId },
            sampleUnitId = unitId,
            password = "Mat-Khau-Tam-2026",
        });
        Assert.True(createdStatus == HttpStatusCode.Created, createdUser.ToString());
        var temporary = (await _client.LoginAsync("donvi.tam", "Mat-Khau-Tam-2026")).AccessToken!;
        var me = await OkAsync(HttpMethod.Get, "/api/v1/auth/me", temporary);
        Assert.True(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.Empty(me.GetProperty("permissions").EnumerateArray());
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (
                Method: method,
                Template: "/" + e.RoutePattern.RawText!.TrimStart('/'),
                Allowed: e.Metadata.GetMetadata<AllowSampleUnitAttribute>() is not null)))
            .Distinct()
            .ToList();

        string[] expected =
        [
            "GET /api/v1/auth/me",
            "GET /api/v1/features",
            "GET /api/v1/sample-registrations",
            "GET /api/v1/sample-registrations/context",
            "GET /api/v1/sample-registrations/export",
            "GET /api/v1/sample-registrations/export-pdf",
            "GET /api/v1/sample-registrations/pdf",
            "GET /api/v1/sample-registrations/{id:guid}",
            "GET /api/v1/sample-registrations/{id:guid}/pdf",
            "POST /api/v1/auth/change-password",
            "POST /api/v1/sample-registrations",
            "POST /api/v1/sample-registrations/{id:guid}/cancel",
            "PUT /api/v1/sample-registrations/{id:guid}",
        ];
        Assert.Equal(expected, endpoints.Where(e => e.Allowed).Select(e => $"{e.Method} {e.Template}").Order(StringComparer.Ordinal));

        var refused = endpoints.Where(e => !e.Allowed).ToList();
        Assert.True(refused.Count > 400, $"Chỉ duyệt được {refused.Count} endpoint.");

        // Việc chỉ của bệnh viện trong phân hệ gửi mẫu (quyết định 119) nằm trong số bị từ chối.
        string[] hospitalOnly =
        [
            "GET /api/v1/sample-registrations/by-number",
            "POST /api/v1/sample-registrations/{id:guid}/receive",
            "POST /api/v1/sample-registrations/{id:guid}/undo-receive",
            "GET /api/v1/sample-settings",
            "PUT /api/v1/sample-settings",
            "GET /api/v1/sample-units",
        ];
        Assert.All(hospitalOnly, endpoint => Assert.Contains(refused, e => $"{e.Method} {e.Template}" == endpoint));
        foreach (var (method, template, _) in refused)
        {
            var path = RouteParameter().Replace(template, m => m.Groups["name"].Value switch
            {
                "year" => "2026",
                "month" => "11",
                _ => m.Groups["type"].Value == "int" ? "1" : Guid.NewGuid().ToString(),
            });
            foreach (var token in new[] { unit, temporary })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (method is "POST" or "PUT" or "PATCH")
                {
                    request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
                }

                using var response = await _client.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();
                var who = token == unit ? "tài khoản đơn vị" : "tài khoản đơn vị còn phải đổi mật khẩu";
                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {template} ({who}): {(int)response.StatusCode} {body}");
                Assert.Contains(SampleUnitAccessMiddleware.ErrorCode, body, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// Quyết định 119, bước nhận mẫu: bệnh viện tra phiếu theo số ghi kèm mẫu (đủ số hoặc số cuối); chỉ người có quyền Nhận mẫu ghi
    /// nhận được, mỗi phiếu một lần (kể cả khi nhiều người bấm cùng lúc); phiếu đã nhận mẫu thì đơn vị không sửa, không thu hồi được;
    /// chỉ người quản lý hủy nhận mẫu ghi nhầm, phải có lý do; phiếu đã thu hồi không nhận được. Mọi việc đều có trong nhật ký.
    /// </summary>
    [Fact]
    public async Task Hospital_LooksUpByNumber_ReceivesOnce_AndOnlyTheManagerUndoesAReceipt()
    {
        var unit = await LoginAsync("donvi.demo");
        var manager = await LoginAsync("nhanmau.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var admin = await _client.LoginAsAdministratorAsync();
        var receiver = await NewStaffAsync(admin, "nhanmau.thu", "Kỹ thuật viên Nhận Mẫu (giả lập)", "samples.receive");
        var reader = await NewStaffAsync(admin, "xemmau.thu", "Nhân viên Xem Mẫu (giả lập)", "samples.read");

        var a = await OkAsync(HttpMethod.Post, Base, unit, Form("Nguyễn Văn Một (giả lập)"));
        var b = await OkAsync(HttpMethod.Post, Base, unit, Form("Trần Thị Hai (giả lập)"));
        var aId = a.GetProperty("id").GetString()!;
        var bId = b.GetProperty("id").GetString()!;
        var aNumber = a.GetProperty("number").GetString()!;

        // Quyền: người chỉ có quyền Nhận mẫu xem được mọi đơn vị, nhận mẫu được, không quản lý; người chỉ xem thì không nhận mẫu.
        var receiverContext = await OkAsync(HttpMethod.Get, $"{Base}/context", receiver);
        Assert.True(receiverContext.GetProperty("canReadAll").GetBoolean());
        Assert.True(receiverContext.GetProperty("canReceive").GetBoolean());
        Assert.False(receiverContext.GetProperty("canManage").GetBoolean());
        Assert.False(receiverContext.GetProperty("canRegister").GetBoolean());
        var readerContext = await OkAsync(HttpMethod.Get, $"{Base}/context", reader);
        Assert.True(readerContext.GetProperty("canReadAll").GetBoolean());
        Assert.False(readerContext.GetProperty("canReceive").GetBoolean());
        var managerContext = await OkAsync(HttpMethod.Get, $"{Base}/context", manager);
        Assert.True(managerContext.GetProperty("canReceive").GetBoolean());
        Assert.True(managerContext.GetProperty("canManage").GetBoolean());

        // Tra theo số phiếu: đủ số (không phân biệt hoa thường, thừa khoảng trắng), hoặc chỉ số cuối.
        var byFull = await OkAsync(
            HttpMethod.Get, $"{Base}/by-number?number={Uri.EscapeDataString(" " + aNumber.ToLowerInvariant() + " ")}", receiver);
        Assert.Equal(aId, byFull.GetProperty("id").GetString());
        Assert.Equal("001085000123", byFull.GetProperty("citizenId").GetString());
        Assert.True(byFull.GetProperty("canReceive").GetBoolean());
        Assert.False(byFull.GetProperty("canEdit").GetBoolean());
        Assert.Equal(bId, (await OkAsync(HttpMethod.Get, $"{Base}/by-number?number=2", reader)).GetProperty("id").GetString());
        Assert.Equal(bId, (await OkAsync(HttpMethod.Get, $"{Base}/by-number?number=000002", receiver)).GetProperty("id").GetString());
        await RefusedAsync(HttpStatusCode.NotFound, "samples.not_found", HttpMethod.Get, $"{Base}/by-number?number=999", receiver);
        await RefusedAsync(HttpStatusCode.NotFound, "samples.not_found", HttpMethod.Get, $"{Base}/by-number?number=CLS-2020-000001", receiver);
        foreach (var blank in new[] { $"{Base}/by-number?number=%20", $"{Base}/by-number" })
        {
            var (emptyStatus, empty) = await _client.SendJsonAsync(HttpMethod.Get, blank, receiver);
            Assert.Equal(HttpStatusCode.BadRequest, emptyStatus);
            Assert.True(empty.GetProperty("errors").TryGetProperty("number", out _), empty.ToString());
        }

        await RefusedAsync(HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Get, $"{Base}/by-number?number=1", doctor);
        await RefusedAsync(HttpStatusCode.Forbidden, SampleUnitAccessMiddleware.ErrorCode, HttpMethod.Get, $"{Base}/by-number?number=1", unit);

        // Nhận mẫu: người chỉ xem, người không có quyền, tài khoản đơn vị đều bị từ chối; người nhận mẫu ghi nhận được, một lần.
        await RefusedAsync(HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Post, $"{Base}/{aId}/receive", reader);
        await RefusedAsync(HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Post, $"{Base}/{aId}/receive", doctor);
        await RefusedAsync(HttpStatusCode.Forbidden, SampleUnitAccessMiddleware.ErrorCode, HttpMethod.Post, $"{Base}/{aId}/receive", unit);
        await RefusedAsync(HttpStatusCode.NotFound, "samples.not_found", HttpMethod.Post, $"{Base}/{Guid.NewGuid()}/receive", receiver);
        var received = await OkAsync(HttpMethod.Post, $"{Base}/{aId}/receive", receiver);
        Assert.Equal("Received", received.GetProperty("status").GetString());
        Assert.Equal("Kỹ thuật viên Nhận Mẫu (giả lập)", received.GetProperty("receivedByName").GetString());
        Assert.Equal(JsonValueKind.String, received.GetProperty("receivedAtUtc").ValueKind);
        Assert.False(received.GetProperty("canReceive").GetBoolean());
        Assert.False(received.GetProperty("canUndoReceive").GetBoolean());
        Assert.False(received.GetProperty("canCancel").GetBoolean());
        Assert.Equal(a.GetProperty("updatedAtUtc").ToString(), received.GetProperty("updatedAtUtc").ToString());
        var again = await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.received", HttpMethod.Post, $"{Base}/{aId}/receive", manager);
        Assert.Equal("Phiếu này đã được nhận mẫu.", again.GetProperty("title").GetString());

        // Phiếu đã nhận mẫu: đơn vị thấy trạng thái, không sửa, không thu hồi được; người quản lý cũng không thu hồi được.
        var seenByUnit = await OkAsync(HttpMethod.Get, $"{Base}/{aId}", unit);
        Assert.Equal("Received", seenByUnit.GetProperty("status").GetString());
        Assert.False(seenByUnit.GetProperty("canEdit").GetBoolean());
        Assert.False(seenByUnit.GetProperty("canCancel").GetBoolean());
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.received", HttpMethod.Put, $"{Base}/{aId}", unit, Form("Nguyễn Văn Sửa (giả lập)"));
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.received", HttpMethod.Post, $"{Base}/{aId}/cancel", unit, new { reason = "Lập nhầm" });
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.received", HttpMethod.Post, $"{Base}/{aId}/cancel", manager, new { reason = "Lập nhầm" });
        var stored = (await RowsAsync("SELECT Number, FullName, ReceivedAtUtc, ReceivedByName, ReceivedByUserId, CancelledAtUtc FROM SampleRegistrations"))
            .Single(row => (string)row["Number"]! == aNumber);
        Assert.Equal("Nguyễn Văn Một (giả lập)", stored["FullName"]);
        Assert.NotNull(stored["ReceivedAtUtc"]);
        Assert.NotNull(stored["ReceivedByUserId"]);
        Assert.Equal("Kỹ thuật viên Nhận Mẫu (giả lập)", stored["ReceivedByName"]);
        Assert.Null(stored["CancelledAtUtc"]);

        // Hủy nhận mẫu ghi nhầm: chỉ người quản lý, phải có lý do; phiếu trở lại chờ nhận mẫu, đơn vị sửa lại được.
        var undoPath = $"{Base}/{aId}/undo-receive";
        await RefusedAsync(HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Post, undoPath, receiver, new { reason = "Ghi nhầm phiếu" });
        await RefusedAsync(HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Post, undoPath, reader, new { reason = "Ghi nhầm phiếu" });
        await RefusedAsync(
            HttpStatusCode.Forbidden, SampleUnitAccessMiddleware.ErrorCode, HttpMethod.Post, undoPath, unit, new { reason = "Ghi nhầm phiếu" });
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.rule", HttpMethod.Post, undoPath, manager, new { reason = "  " });
        Assert.True((await OkAsync(HttpMethod.Get, $"{Base}/{aId}", manager)).GetProperty("canUndoReceive").GetBoolean());
        var undone = await OkAsync(HttpMethod.Post, undoPath, manager, new { reason = "Ghi nhầm phiếu" });
        Assert.Equal("Pending", undone.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, undone.GetProperty("receivedAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, undone.GetProperty("receivedByName").ValueKind);
        Assert.True(undone.GetProperty("canReceive").GetBoolean());
        Assert.False(undone.GetProperty("canUndoReceive").GetBoolean());
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.not_received", HttpMethod.Post, undoPath, manager, new { reason = "Ghi nhầm phiếu" });
        var edited = await OkAsync(HttpMethod.Put, $"{Base}/{aId}", unit, Form("Nguyễn Văn Sửa (giả lập)"));
        Assert.Equal("Nguyễn Văn Sửa (giả lập)", edited.GetProperty("fullName").GetString());
        Assert.Equal("Pending", edited.GetProperty("status").GetString());
        var cleared = (await RowsAsync("SELECT Number, ReceivedAtUtc, ReceivedByName, ReceivedByUserId FROM SampleRegistrations"))
            .Single(row => (string)row["Number"]! == aNumber);
        Assert.Null(cleared["ReceivedAtUtc"]);
        Assert.Null(cleared["ReceivedByName"]);
        Assert.Null(cleared["ReceivedByUserId"]);

        // Phiếu đã thu hồi không nhận được.
        await OkAsync(HttpMethod.Post, $"{Base}/{bId}/cancel", unit, new { reason = "Người bệnh không gửi mẫu nữa" });
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.cancelled", HttpMethod.Post, $"{Base}/{bId}/receive", receiver);
        Assert.False((await OkAsync(HttpMethod.Get, $"{Base}/by-number?number=2", receiver)).GetProperty("canReceive").GetBoolean());

        // Nhiều người bấm nhận cùng lúc: chỉ một lần ghi nhận, các lần khác bị từ chối (đã nhận mẫu, hoặc dữ liệu vừa đổi).
        var c = await OkAsync(HttpMethod.Post, Base, unit, Form("Lê Văn Ba (giả lập)"));
        var cId = c.GetProperty("id").GetString()!;
        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{cId}/receive", i % 2 == 0 ? receiver : manager)));
        Assert.Single(attempts, attempt => attempt.Status == HttpStatusCode.OK);
        Assert.All(
            attempts.Where(attempt => attempt.Status != HttpStatusCode.OK),
            attempt => Assert.True(
                attempt.Status is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, $"{(int)attempt.Status} {attempt.Body}"));
        Assert.Equal("Received", (await OkAsync(HttpMethod.Get, $"{Base}/{cId}", reader)).GetProperty("status").GetString());

        // Nhật ký: mỗi lần nhận mẫu thành công một dòng, hủy nhận mẫu có số phiếu, lý do, người đã nhận; không lộ số căn cước.
        var audits = await RowsAsync("SELECT Action, EntityId, UserName, Details FROM AuditLogs WHERE EntityType = 'SampleRegistration'");
        var receipts = audits.Where(x => (string)x["Action"]! == "SampleRegistrations.Received").ToList();
        Assert.Equal(2, receipts.Count);
        var firstReceipt = Assert.Single(receipts, x => string.Equals((string)x["EntityId"]!, aId, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("nhanmau.thu", firstReceipt["UserName"]);
        Assert.Contains(aNumber, (string)firstReceipt["Details"]!, StringComparison.Ordinal);
        Assert.Single(receipts, x => string.Equals((string)x["EntityId"]!, cId, StringComparison.OrdinalIgnoreCase));
        var undo = Assert.Single(audits, x => (string)x["Action"]! == "SampleRegistrations.ReceiptUndone");
        Assert.Equal("nhanmau.demo", undo["UserName"]);
        using var undoDetails = JsonDocument.Parse((string)undo["Details"]!);
        Assert.Equal(aNumber, undoDetails.RootElement.GetProperty("number").GetString());
        Assert.Equal("Ghi nhầm phiếu", undoDetails.RootElement.GetProperty("reason").GetString());
        Assert.Equal("Kỹ thuật viên Nhận Mẫu (giả lập)", undoDetails.RootElement.GetProperty("receivedBy").GetString());
        Assert.Equal(JsonValueKind.String, undoDetails.RootElement.GetProperty("receivedAtUtc").ValueKind);
        Assert.All(audits, x => Assert.DoesNotContain("001085000123", x["Details"] as string ?? string.Empty, StringComparison.Ordinal));
    }

    /// <summary>
    /// Quyết định 119, hạn nhận mẫu: phiếu quá hạn (mặc định 24 giờ kể từ lúc lập) không nhận được, đơn vị không sửa được nhưng còn thu
    /// hồi được; lọc danh sách theo trạng thái (tính trên SQL Server); chỉ người quản lý đổi hạn (1–720 giờ), có hiệu lực ngay với
    /// phiếu đang chờ; mẫu của đơn vị đã ngưng dùng vẫn nhận được. Giờ lập được lùi thẳng trong CSDL để giả lập phiếu lập từ trước.
    /// </summary>
    [Fact]
    public async Task ReceiveDeadline_FollowsTheParameter_FiltersByStatus_AndOnlyTheManagerChangesIt()
    {
        var unit = await LoginAsync("donvi.demo");
        var manager = await LoginAsync("nhanmau.demo");
        var admin = await _client.LoginAsAdministratorAsync();
        var receiver = await NewStaffAsync(admin, "nhanmau.thu", "Kỹ thuật viên Nhận Mẫu (giả lập)", "samples.receive");

        var ids = new List<string>();
        foreach (var name in new[]
                 {
                     "Nguyễn Văn Chờ (giả lập)", "Trần Thị Cũ (giả lập)", "Lê Văn Nhận (giả lập)", "Phạm Thị Thu Hồi (giả lập)",
                     "Đỗ Văn Sát Hạn (giả lập)",
                 })
        {
            ids.Add((await OkAsync(HttpMethod.Post, Base, unit, Form(name))).GetProperty("id").GetString()!);
        }

        var (pendingId, oldId, receivedId, cancelledId, nearId) = (ids[0], ids[1], ids[2], ids[3], ids[4]);
        await OkAsync(HttpMethod.Post, $"{Base}/{receivedId}/receive", receiver);
        await OkAsync(HttpMethod.Post, $"{Base}/{cancelledId}/cancel", unit, new { reason = "Không gửi mẫu nữa" });
        // Phiếu "cũ" lập cách đây 25 giờ (quá hạn 24 giờ), phiếu "sát hạn" lập cách đây 23 giờ (còn hạn).
        await ShiftCreatedAsync(oldId, -25);
        await ShiftCreatedAsync(nearId, -23);

        // Trạng thái trên chi tiết: phiếu quá hạn không nhận, không sửa được, còn thu hồi được.
        var old = await OkAsync(HttpMethod.Get, $"{Base}/{oldId}", manager);
        Assert.Equal("Expired", old.GetProperty("status").GetString());
        Assert.False(old.GetProperty("canReceive").GetBoolean());
        Assert.True(old.GetProperty("canCancel").GetBoolean());
        Assert.Equal(old.GetProperty("createdAtUtc").GetDateTimeOffset().AddHours(24), old.GetProperty("receiveDeadlineUtc").GetDateTimeOffset());
        var oldByUnit = await OkAsync(HttpMethod.Get, $"{Base}/{oldId}", unit);
        Assert.Equal("Expired", oldByUnit.GetProperty("status").GetString());
        Assert.False(oldByUnit.GetProperty("canEdit").GetBoolean());
        Assert.True(oldByUnit.GetProperty("canCancel").GetBoolean());
        var near = await OkAsync(HttpMethod.Get, $"{Base}/{nearId}", unit);
        Assert.Equal("Pending", near.GetProperty("status").GetString());
        Assert.True(near.GetProperty("canEdit").GetBoolean());

        // Lọc theo trạng thái, tính trên SQL Server; tài khoản đơn vị lọc được trong đơn vị mình.
        Assert.Equal(Sorted(pendingId, nearId), await IdsAsync("?state=Pending", manager));
        Assert.Equal(Sorted(oldId), await IdsAsync("?state=Expired", manager));
        Assert.Equal(Sorted(receivedId), await IdsAsync("?state=Received", manager));
        Assert.Equal(Sorted(cancelledId), await IdsAsync("?state=Cancelled", manager));
        Assert.Equal(Sorted(pendingId, oldId, receivedId, nearId), await IdsAsync("?state=Active", manager));
        Assert.Equal(Sorted([.. ids]), await IdsAsync(string.Empty, manager));
        Assert.Equal(Sorted(oldId), await IdsAsync("?state=Expired", unit));
        Assert.Equal(Sorted(pendingId, nearId), await IdsAsync("?state=Pending", receiver));
        var statuses = (await OkAsync(HttpMethod.Get, Base, manager)).GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetString()!, item => item.GetProperty("status").GetString());
        Assert.Equal("Pending", statuses[pendingId]);
        Assert.Equal("Expired", statuses[oldId]);
        Assert.Equal("Received", statuses[receivedId]);
        Assert.Equal("Cancelled", statuses[cancelledId]);
        Assert.Equal("Pending", statuses[nearId]);
        // Trạng thái lạ bị từ chối (không coi như "tất cả").
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}?state=99", manager)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}?state=Khac", manager)).Status);

        // Phiếu quá hạn: không nhận mẫu được (báo rõ hạn), đơn vị không sửa được.
        var expired = await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.expired", HttpMethod.Post, $"{Base}/{oldId}/receive", receiver);
        Assert.Contains("24 giờ", expired.GetProperty("title").GetString(), StringComparison.Ordinal);
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.expired", HttpMethod.Put, $"{Base}/{oldId}", unit, Form("Trần Thị Sửa (giả lập)"));

        // Tham số hạn nhận mẫu: bệnh viện xem; chỉ người quản lý sửa, trong giới hạn; tài khoản đơn vị không vào được.
        const string settingsPath = "/api/v1/sample-settings";
        var settings = await OkAsync(HttpMethod.Get, settingsPath, receiver);
        Assert.Equal(24, settings.GetProperty("validHours").GetInt32());
        Assert.Equal(1, settings.GetProperty("minValidHours").GetInt32());
        Assert.Equal(720, settings.GetProperty("maxValidHours").GetInt32());
        Assert.Equal(24, settings.GetProperty("defaultValidHours").GetInt32());
        Assert.Equal(JsonValueKind.Null, settings.GetProperty("updatedBy").ValueKind);
        await RefusedAsync(HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Put, settingsPath, receiver, new { validHours = 48 });
        await RefusedAsync(HttpStatusCode.Forbidden, SampleUnitAccessMiddleware.ErrorCode, HttpMethod.Get, settingsPath, unit);
        await RefusedAsync(HttpStatusCode.Forbidden, SampleUnitAccessMiddleware.ErrorCode, HttpMethod.Put, settingsPath, unit, new { validHours = 48 });
        foreach (var bad in new object[] { new { validHours = 0 }, new { validHours = 721 }, new { validHours = (int?)null } })
        {
            var (status, problem) = await _client.SendJsonAsync(HttpMethod.Put, settingsPath, manager, bad);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.True(problem.GetProperty("errors").TryGetProperty("validHours", out _), problem.ToString());
        }

        Assert.Equal(24, (await OkAsync(HttpMethod.Get, settingsPath, manager)).GetProperty("validHours").GetInt32());
        var saved = await OkAsync(HttpMethod.Put, settingsPath, manager, new { validHours = 48 });
        Assert.Equal(48, saved.GetProperty("validHours").GetInt32());
        Assert.Equal("Nhận mẫu CLS Demo (nhanmau.demo)", saved.GetProperty("updatedBy").GetString());
        Assert.Equal(JsonValueKind.String, saved.GetProperty("updatedAtUtc").ValueKind);
        Assert.Equal(48, (await OkAsync(HttpMethod.Get, $"{Base}/context", unit)).GetProperty("validHours").GetInt32());

        // Đổi hạn có hiệu lực ngay: phiếu lập 25 giờ trước trở lại chờ nhận mẫu, nhận được.
        Assert.Empty(await IdsAsync("?state=Expired", manager));
        var revived = await OkAsync(HttpMethod.Get, $"{Base}/{oldId}", manager);
        Assert.Equal("Pending", revived.GetProperty("status").GetString());
        Assert.Equal(
            revived.GetProperty("createdAtUtc").GetDateTimeOffset().AddHours(48), revived.GetProperty("receiveDeadlineUtc").GetDateTimeOffset());
        Assert.Equal("Received", (await OkAsync(HttpMethod.Post, $"{Base}/{oldId}/receive", receiver)).GetProperty("status").GetString());

        // Rút hạn còn 1 giờ: phiếu lập 23 giờ trước thành quá hạn; phiếu đã nhận mẫu không đổi; đơn vị thu hồi được phiếu quá hạn.
        await OkAsync(HttpMethod.Put, settingsPath, manager, new { validHours = 1 });
        Assert.Equal(Sorted(nearId), await IdsAsync("?state=Expired", manager));
        Assert.Equal(Sorted(oldId, receivedId), await IdsAsync("?state=Received", manager));
        Assert.Equal(Sorted(pendingId), await IdsAsync("?state=Pending", manager));
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.expired", HttpMethod.Post, $"{Base}/{nearId}/receive", receiver);
        await RefusedAsync(
            HttpStatusCode.UnprocessableEntity, "samples.rule", HttpMethod.Post, $"{Base}/{nearId}/cancel", unit, new { reason = " " });
        var withdrawn = await OkAsync(HttpMethod.Post, $"{Base}/{nearId}/cancel", unit, new { reason = "Quá hạn, lập phiếu mới" });
        Assert.Equal("Cancelled", withdrawn.GetProperty("status").GetString());

        // Excel ghi trạng thái, giờ và người nhận mẫu.
        var excel = await DownloadAsync($"{Base}/export?state=Received", manager);
        Assert.Equal(HttpStatusCode.OK, excel.Status);
        Assert.Equal(["Đã nhận mẫu", "Đã nhận mẫu"], SheetColumn(excel.Content, "Trạng thái"));
        Assert.Equal(
            ["Kỹ thuật viên Nhận Mẫu (giả lập)", "Kỹ thuật viên Nhận Mẫu (giả lập)"], SheetColumn(excel.Content, "Người nhận mẫu"));
        Assert.All(SheetColumn(excel.Content, "Nhận mẫu lúc"), value => Assert.NotEqual(string.Empty, value));
        var listPdf = await DownloadAsync($"{Base}/export-pdf?state=Expired", manager);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, listPdf.Status);

        // Đơn vị ngưng dùng: không lập được phiếu mới, nhưng mẫu của phiếu còn chờ vẫn nhận được (chi tiết báo đơn vị đã ngưng).
        var units = await OkAsync(HttpMethod.Get, "/api/v1/sample-units", receiver);
        var dv01 = units.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "DV01");
        await RefusedAsync(
            HttpStatusCode.Forbidden, "samples.forbidden", HttpMethod.Post, "/api/v1/sample-units", receiver,
            new { code = "DV09", name = "Không được thêm (giả lập)" });
        await OkAsync(HttpMethod.Put, $"/api/v1/sample-units/{dv01.GetProperty("id").GetString()}", manager, new
        {
            code = "DV01",
            name = dv01.GetProperty("name").GetString(),
            isActive = false,
        });
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, "samples.unit_inactive", HttpMethod.Post, Base, unit, Form());
        var stoppedUnit = await OkAsync(HttpMethod.Get, $"{Base}/by-number?number=1", receiver);
        Assert.Equal(pendingId, stoppedUnit.GetProperty("id").GetString());
        Assert.False(stoppedUnit.GetProperty("sampleUnitIsActive").GetBoolean());
        Assert.True(stoppedUnit.GetProperty("canReceive").GetBoolean());
        Assert.Equal("Received", (await OkAsync(HttpMethod.Post, $"{Base}/{pendingId}/receive", receiver)).GetProperty("status").GetString());

        // Nhật ký: mỗi lần đổi hạn một dòng, ghi giá trị cũ và mới.
        var settingAudits = await RowsAsync(
            "SELECT UserName, Details FROM AuditLogs WHERE Action = 'SampleRegistrations.SettingsUpdated' ORDER BY OccurredAtUtc");
        Assert.Equal(["{\"validHours\":[24,48]}", "{\"validHours\":[48,1]}"], settingAudits.Select(x => (string)x["Details"]!));
        Assert.All(settingAudits, x => Assert.Equal("nhanmau.demo", x["UserName"]));
    }

    [GeneratedRegex(@"\{(?<name>\w+)(:(?<type>\w+))?\??\}", RegexOptions.ExplicitCapture)]
    private static partial Regex RouteParameter();

    [GeneratedRegex(@"^CLS-\d{4}-\d{6}$")]
    private static partial Regex NumberPattern();
}
