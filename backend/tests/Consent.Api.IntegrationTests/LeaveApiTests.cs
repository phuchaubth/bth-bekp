using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Nghỉ phép năm (quyết định 78) qua API với SQL Server thật: nhân viên làm đơn, Ban phụ trách khoa duyệt, Phòng TCCB xác nhận; khoa không
/// đồng ý thì trình Giám đốc; hồ sơ nhân viên, mã nhân viên không trùng; xuất Đơn xin nghỉ phép năm. Dữ liệu giả lập; ngày nghỉ đặt ở năm
/// sau để test không phụ thuộc ngày chạy.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LeaveApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "NghiPhep@DaDoi2026";

    private static readonly int Year = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).Year + 1;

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

    private static string Date(int month, int day) => new DateOnly(Year, month, day).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string[] PermissionsOf(JsonElement roles, string code) =>
    [
        .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
    ];

    /// <summary>Quản trị tạo tài khoản với một vai trò; người dùng đăng nhập, đổi mật khẩu bắt buộc lần đầu, nhận token có quyền.</summary>
    private async Task<string> CreateUserAndLoginAsync(string admin, JsonElement roles, string userName, string roleCode)
    {
        var roleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == roleCode).GetProperty("id").GetString();
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"Nhân viên {userName} (giả lập)",
            title = "Chuyên viên",
            roleIds = new[] { roleId },
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());

        var login = await _client.LoginAsync(userName, TemporaryPassword);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = TemporaryPassword, newPassword = NewPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await _client.LoginAsync(userName, NewPassword)).AccessToken!;
    }

    private async Task<JsonElement> DecideAsync(string token, string id, bool approve, string? note = null)
    {
        var (status, body) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/leave/requests/{id}/decision", token, new { approve, note });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private async Task<string[]> AwaitingAsync(string token)
    {
        var (status, page) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/leave/requests?view=AwaitingMe&year={Year}", token);
        Assert.True(status == HttpStatusCode.OK, page.ToString());
        return [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetString()!)];
    }

    [Fact]
    public async Task Leave_StaffHeadHr_DeclineEscalateDirector_ProfileAndWorkbook()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var head = (await _client.LoginAsync("truongkhoa.demo", TestSettings.DemoPassword)).AccessToken!;

        // Quyền mặc định của cài đặt mới: nhân viên làm đơn, trưởng khoa duyệt, Phòng Điều dưỡng cho ý kiến; hai vai trò mới.
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Contains("leave.request", PermissionsOf(roles, "NURSE"));
        Assert.Contains("leave.approve", PermissionsOf(roles, "DEPARTMENT_HEAD"));
        Assert.Contains("leave.nursing", PermissionsOf(roles, "NURSING_OFFICE"));
        // Có đơn nghỉ phép thì có Công của tôi (quyết định 81a).
        Assert.Equal(["attendance.self", "documents.use", "leave.manage", "leave.request", "meetings.use"], PermissionsOf(roles, "LEAVE_HR"));
        Assert.Equal(["attendance.self", "documents.use", "leave.director", "leave.request", "meetings.use"], PermissionsOf(roles, "LEAVE_DIRECTOR"));
        Assert.DoesNotContain("leave.request", PermissionsOf(roles, "KIOSK"));
        var hr = await CreateUserAndLoginAsync(admin, roles, "tccb.lan", "LEAVE_HR");
        var director = await CreateUserAndLoginAsync(admin, roles, "giamdoc.an", "LEAVE_DIRECTOR");

        var (_, me) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/leave/me?year={Year}", nurse);
        Assert.True(me.GetProperty("canRequest").GetBoolean());
        Assert.Equal(12, me.GetProperty("balance").GetProperty("entitlement").GetDecimal());
        var nurseId = me.GetProperty("profile").GetProperty("userId").GetString();

        // Nhân viên làm đơn → trưởng khoa đồng ý → Phòng TCCB xác nhận.
        var (created, leave) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/leave/requests", nurse,
            new { fromDate = Date(3, 2), toDate = Date(3, 3), days = 2, reason = "Việc gia đình (giả lập)" });
        Assert.True(created == HttpStatusCode.OK, leave.ToString());
        Assert.Equal("PendingDepartment", leave.GetProperty("status").GetString());
        var number = leave.GetProperty("number").GetString()!;
        Assert.Matches(@"^NP-\d{4}-\d{6}$", number);
        var id = leave.GetProperty("id").GetString()!;
        var (overlapStatus, overlap) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/leave/requests", nurse,
            new { fromDate = Date(3, 3), toDate = Date(3, 3), days = 1, reason = "Trùng ngày (giả lập)" });
        Assert.Equal(HttpStatusCode.BadRequest, overlapStatus);
        Assert.StartsWith($"Trùng ngày nghỉ với đơn {number}", overlap.GetProperty("errors").GetProperty("fromDate")[0].GetString(), StringComparison.Ordinal);

        Assert.Contains(number, await AwaitingAsync(head));
        Assert.DoesNotContain(number, await AwaitingAsync(hr));
        var (selfStatus, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/leave/requests/{id}/decision", nurse, new { approve = true });
        Assert.Equal(HttpStatusCode.Forbidden, selfStatus);
        await DecideAsync(head, id, approve: true);
        Assert.Contains(number, await AwaitingAsync(hr));
        var approved = await DecideAsync(hr, id, approve: true);
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Equal(10, approved.GetProperty("balance").GetProperty("remainingDays").GetDecimal());

        // Khoa không đồng ý → nhân viên trình Giám đốc → Phòng TCCB tham mưu → Giám đốc phê duyệt.
        var (_, second) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/leave/requests", nurse,
            new { fromDate = Date(4, 6), toDate = Date(4, 6), days = 0.5, reason = "Khám sức khỏe (giả lập)" });
        var secondId = second.GetProperty("id").GetString()!;
        var (missingStatus, missing) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/leave/requests/{secondId}/decision", head, new { approve = false });
        Assert.Equal(HttpStatusCode.BadRequest, missingStatus);
        Assert.Equal("Nhập lý do không đồng ý.", missing.GetProperty("errors").GetProperty("note")[0].GetString());
        var declined = await DecideAsync(head, secondId, approve: false, "Trùng ca trực (giả lập)");
        Assert.Equal("Rejected", declined.GetProperty("status").GetString());
        var (escalateStatus, escalated) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/leave/requests/{secondId}/escalate", nurse);
        Assert.True(escalateStatus == HttpStatusCode.OK, escalated.ToString());
        Assert.Equal(("PendingHr", true), (escalated.GetProperty("status").GetString(), escalated.GetProperty("needsDirector").GetBoolean()));
        await DecideAsync(hr, secondId, approve: true, "Đề nghị Giám đốc đồng ý (giả lập)");
        Assert.Contains(second.GetProperty("number").GetString(), await AwaitingAsync(director));
        var final = await DecideAsync(director, secondId, approve: true);
        Assert.Equal("Approved", final.GetProperty("status").GetString());
        Assert.Equal(
            ["Department:Declined", "Hr:Approved", "Director:Approved"],
            final.GetProperty("steps").EnumerateArray().Select(s => $"{s.GetProperty("step").GetString()}:{s.GetProperty("state").GetString()}"));

        // Phòng TCCB ghi hồ sơ: mã nhân viên không trùng (chỉ mục duy nhất trên SQL Server).
        var (profileStatus, row) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/leave/staff/{nurseId}/profile?year={Year}", hr,
            new { employeeCode = "nv-0001", position = "Điều dưỡng hạng IV", jobTitle = (string?)null, hireDate = "2015-03-01", annualLeaveDays = 12, leaveTrack = "Staff" });
        Assert.True(profileStatus == HttpStatusCode.OK, row.ToString());
        Assert.Equal(("NV-0001", 12m + ((Year - 2015) / 5)), (row.GetProperty("profile").GetProperty("employeeCode").GetString(), row.GetProperty("balance").GetProperty("entitlement").GetDecimal()));
        var (_, headMe) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/leave/me", head);
        var headId = headMe.GetProperty("profile").GetProperty("userId").GetString();
        var (duplicateStatus, duplicate) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/leave/staff/{headId}/profile", hr,
            new { employeeCode = "NV-0001", annualLeaveDays = 12, leaveTrack = "DepartmentLeader" });
        Assert.Equal(HttpStatusCode.BadRequest, duplicateStatus);
        Assert.Equal("Mã nhân viên NV-0001 đã dùng cho người khác.", duplicate.GetProperty("errors").GetProperty("employeeCode")[0].GetString());
        var (nurseEdit, _) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/leave/staff/{nurseId}/profile", nurse, new { annualLeaveDays = 30 });
        Assert.Equal(HttpStatusCode.Forbidden, nurseEdit);

        var (_, staff) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/leave/staff?year={Year}&search=NV-0001", hr);
        Assert.Equal(["dieuduong.demo"], staff.GetProperty("items").EnumerateArray().Select(r => r.GetProperty("profile").GetProperty("userName").GetString()));

        // Xuất Đơn xin nghỉ phép năm: nhân viên chỉ xuất đơn của mình; Phòng TCCB xuất được của người khác.
        using (var response = await ExportAsync(nurse, [headId!]))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var response = await ExportAsync(hr, [nurseId!]))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal($"don-nghi-phep-{Year}-nv-0001.xlsx", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName);
            using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync(), ZipArchiveMode.Read);
            XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var workbook = XDocument.Load(zip.GetEntry("xl/workbook.xml")!.Open());
            Assert.Equal("NV-0001 Điều dưỡng Demo", (string)workbook.Descendants(main + "sheet").Single().Attribute("name")!);
            var sheetText = string.Concat(XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).Descendants(main + "t").Select(t => t.Value));
            Assert.Contains($"ĐƠN XIN NGHỈ PHÉP NĂM {Year}", sheetText, StringComparison.Ordinal);
            Assert.Contains("Trùng ca trực (giả lập)", sheetText, StringComparison.Ordinal);
            Assert.Contains("Phê duyệt", sheetText, StringComparison.Ordinal);
        }

        // CSDL lưu trạng thái, cấp, loại nhật ký dạng chữ.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT r.Status + ':' + ISNULL(CAST(r.Days AS nvarchar(10)), '') FROM dbo.LeaveRequests r ORDER BY r.Number", connection);
        var statuses = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                statuses.Add(reader.GetString(0));
            }
        }

        Assert.Equal(["Approved:2.0", "Approved:0.5"], statuses);
    }

    private async Task<HttpResponseMessage> ExportAsync(string token, string[] userIds)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/leave/forms/export")
        {
            Content = JsonContent.Create(new { year = Year, userIds }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }
}
