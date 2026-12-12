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
/// vị, xuất Excel, in PDF, hủy phiếu; số căn cước, số thẻ BHYT, số điện thoại lưu dạng bản mã; tài khoản đơn vị không phải nhân viên,
/// bị từ chối ở mọi endpoint ngoài phân hệ gửi mẫu và phiên đăng nhập; đổi đơn vị, ngưng sử dụng tài khoản có hiệu lực ngay. Dữ liệu
/// giả lập.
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
        var detail = await OkAsync(HttpMethod.Get, $"{Base}/{firstId}", receiver);
        Assert.Equal("001085000123", detail.GetProperty("citizenId").GetString());
        Assert.False(detail.GetProperty("canEdit").GetBoolean());
        Assert.True(detail.GetProperty("canCancel").GetBoolean());

        // Bệnh viện không sửa được phiếu; bộ phận nhận mẫu hủy phiếu lập nhầm, đơn vị không sửa được phiếu đã hủy.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/{secondId}", receiver, Form())).Status);
        var cancelled = await OkAsync(HttpMethod.Post, $"{Base}/{secondId}/cancel", receiver, new { reason = "Lập trùng phiếu" });
        Assert.True(cancelled.GetProperty("isCancelled").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/{secondId}", unit, Form())).Status);
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, $"{Base}?state=Active", receiver)).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, $"{Base}?state=Cancelled", receiver)).GetProperty("totalCount").GetInt32());
        Assert.Equal(2, (await OkAsync(HttpMethod.Get, Base, receiver)).GetProperty("totalCount").GetInt32());

        // Excel, PDF nhiều phiếu (bệnh viện), PDF một phiếu (đơn vị).
        var excel = await DownloadAsync($"{Base}/export?unitId={dv01Id}", receiver);
        Assert.Equal(HttpStatusCode.OK, excel.Status);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.ContentType);
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(excel.Content, 0, 2));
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

        // Nhật ký: lập, sửa, hủy (tự động, số đã che), xem chi tiết, xuất, in.
        var audits = await RowsAsync("SELECT Action, EntityType, Details FROM AuditLogs WHERE EntityType = 'SampleRegistration'");
        Assert.Equal(2, audits.Count(a => (string)a["Action"]! == "Create"));
        Assert.True(audits.Count(a => (string)a["Action"]! == "Update") >= 2);
        Assert.Contains(audits, a => (string)a["Action"]! == "SampleRegistrations.Viewed");
        Assert.Contains(audits, a => (string)a["Action"]! == "SampleRegistrations.Exported");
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

    [GeneratedRegex(@"\{(?<name>\w+)(:(?<type>\w+))?\??\}", RegexOptions.ExplicitCapture)]
    private static partial Regex RouteParameter();

    [GeneratedRegex(@"^CLS-\d{4}-\d{6}$")]
    private static partial Regex NumberPattern();
}
