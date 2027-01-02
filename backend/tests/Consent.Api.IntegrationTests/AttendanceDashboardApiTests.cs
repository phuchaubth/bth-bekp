using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Dashboard chấm công (quyết định 89) qua API với SQL Server thật: vai trò "Ban Giám đốc (chấm công)" có sẵn với đúng quyền; người chấm
/// công xem khoa/phòng của mình, Phòng TCCB và Ban Giám đốc xem toàn viện; ký hiệu người chấm công ghi trên bảng chấm công là lý do vắng,
/// trừ người đã bỏ khỏi bảng; lượt điểm danh đi trễ vào nhật ký. Ngày 10/11/2026 (đã qua) để test không phụ thuộc ngày chạy. Dữ liệu
/// giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AttendanceDashboardApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "ChamCong@DaDoi2026";
    private const string Day = "2026-11-10";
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

    private static string RoleId(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;

    private static string[] PermissionsOf(JsonElement roles, string code) =>
    [
        .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
    ];

    /// <summary>Quản trị tạo tài khoản một vai trò, khoa chính; trả về mã tài khoản.</summary>
    private async Task<string> AddAccountAsync(string admin, JsonElement roles, string userName, string roleCode, string? departmentId)
    {
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"{userName} (giả lập)",
            departmentId,
            roleIds = new[] { RoleId(roles, roleCode) },
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());
        return user.GetProperty("id").GetString()!;
    }

    /// <summary>Tạo tài khoản, đổi mật khẩu bắt buộc lần đầu rồi đăng nhập; trả về mã truy cập.</summary>
    private async Task<string> SignedInAsync(string admin, JsonElement roles, string userName, string roleCode, string? departmentId)
    {
        await AddAccountAsync(admin, roles, userName, roleCode, departmentId);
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

    private async Task ExecuteAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task DirectorRoleSeeded_KeeperOwnDepartment_DirectorAndHrHospital_KeeperCodesExceptRemovedMember()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Equal(
            ["attendance.overview", "attendance.self", "documents.use", "leave.request", "meetings.use", "overtime.director"], PermissionsOf(roles, "ATTENDANCE_DIRECTOR"));
        Assert.Equal(
            "Ban Giám đốc (chấm công)",
            roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "ATTENDANCE_DIRECTOR").GetProperty("name").GetString());

        var (_, ward) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "DBNOI", name = "Khoa Nội dashboard (giả lập)" });
        var (_, other) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "DBNGOAI", name = "Khoa Ngoại dashboard (giả lập)" });
        var wardId = ward.GetProperty("id").GetString()!;
        var otherId = other.GetProperty("id").GetString()!;
        var keeper = await SignedInAsync(admin, roles, "chamcong.dashboard", "ATTENDANCE_KEEPER", wardId);
        var director = await SignedInAsync(admin, roles, "bgd.dashboard", "ATTENDANCE_DIRECTOR", null);
        var hr = await SignedInAsync(admin, roles, "tccb.dashboard", "ATTENDANCE_HR", null);
        var nurse = await SignedInAsync(admin, roles, "dieuduong.dashboard", "NURSE", wardId);
        var nurseId = (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", nurse)).Body.GetProperty("id").GetString()!;
        var sickId = await AddAccountAsync(admin, roles, "dieuduong.om.dashboard", "NURSE", wardId);
        var removedId = await AddAccountAsync(admin, roles, "dieuduong.bo.dashboard", "NURSE", wardId);

        // Người chấm công ghi ốm cả ngày cho một người; ghi công tác cho một người rồi bỏ người đó khỏi bảng (ô vẫn giữ trong CSDL).
        var (created, sheet) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/sheets", keeper, new { departmentId = wardId, year = 2026, month = 11 });
        Assert.True(created == HttpStatusCode.OK, sheet.ToString());
        var sheetId = sheet.GetProperty("id").GetString();
        var (marked, marks) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/sheets/{sheetId}/marks", keeper, new
        {
            cells = new[]
            {
                new { userId = sickId, date = Day, half = "Morning", code = "O" },
                new { userId = sickId, date = Day, half = "Afternoon", code = "O" },
                new { userId = removedId, date = Day, half = "Morning", code = "CT" },
                new { userId = removedId, date = Day, half = "Afternoon", code = "CT" },
            },
        });
        Assert.True(marked == HttpStatusCode.OK, marks.ToString());
        var (removed, afterRemove) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/attendance/sheets/{sheetId}/members/{removedId}", keeper);
        Assert.True(removed == HttpStatusCode.OK, afterRemove.ToString());

        // Điều dưỡng điểm danh 7:50 giờ bệnh viện (trễ 20 phút).
        await ExecuteAsync($"""
            INSERT INTO dbo.AttendancePunches (Id, UserId, OccurredAtUtc, [Date], [Time], Method)
            VALUES (NEWID(), '{nurseId}', '{Day}T07:50:00+07:00', '{Day}', '07:50', 'Phone')
            """);

        var (status, dashboard) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?departmentId={wardId}&date={Day}", keeper);
        Assert.True(status == HttpStatusCode.OK, dashboard.ToString());
        var totals = dashboard.GetProperty("totals");
        Assert.Equal(
            (4, 4, 1, 1, 1, 2, 33.3m),
            (totals.GetProperty("staff").GetInt32(), totals.GetProperty("required").GetInt32(), totals.GetProperty("present").GetInt32(),
             totals.GetProperty("late").GetInt32(), totals.GetProperty("excused").GetInt32(), totals.GetProperty("missing").GetInt32(),
             totals.GetProperty("rate").GetDecimal()));
        Assert.Equal((Day, false), (dashboard.GetProperty("date").GetString(), dashboard.GetProperty("isToday").GetBoolean()));
        JsonElement Person(string id) => dashboard.GetProperty("people").EnumerateArray().Single(p => p.GetProperty("userId").GetString() == id);
        Assert.Equal("Excused", Person(sickId).GetProperty("group").GetString());
        Assert.Equal(
            ["Morning:O:Manual", "Afternoon:O:Manual"],
            Person(sickId).GetProperty("reasons").EnumerateArray()
                .Select(r => $"{r.GetProperty("half").GetString()}:{r.GetProperty("code").GetString()}:{r.GetProperty("source").GetString()}"));
        Assert.Equal(("Missing", 0), (Person(removedId).GetProperty("group").GetString(), Person(removedId).GetProperty("reasons").GetArrayLength()));

        // Thẻ Bảng điểm danh cùng ngày: nhóm và lý do vắng như Dashboard (quyết định 90).
        var (boardStatus, board) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/board?departmentId={wardId}&date={Day}", keeper);
        Assert.True(boardStatus == HttpStatusCode.OK, board.ToString());
        static string Group(JsonElement p) =>
            $"{p.GetProperty("group").GetString()}:{p.GetProperty("notDueYet").GetBoolean()}:" + string.Join(
                "|", p.GetProperty("reasons").EnumerateArray().Select(r => $"{r.GetProperty("half").GetString()}:{r.GetProperty("code").GetString()}"));
        Assert.Equal(
            dashboard.GetProperty("people").EnumerateArray().Select(p => (p.GetProperty("userId").GetString(), Group(p))).OrderBy(p => p.Item1),
            board.GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("userId").GetString(), Group(r))).OrderBy(r => r.Item1));
        var sickRow = board.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("userId").GetString() == sickId);
        Assert.Equal(
            ("Excused:False:Morning:O|Afternoon:O", "Nghỉ ốm hưởng BHXH (bản thân ốm)"),
            (Group(sickRow), sickRow.GetProperty("reasons")[0].GetProperty("name").GetString()));
        var entry = dashboard.GetProperty("log").EnumerateArray().Single();
        Assert.Equal(
            (nurseId, "07:50:00", true, 20, "Phone", "Khoa Nội dashboard (giả lập)"),
            (entry.GetProperty("userId").GetString(), entry.GetProperty("time").GetString(), entry.GetProperty("isIn").GetBoolean(),
             entry.GetProperty("lateMinutes").GetInt32(), entry.GetProperty("method").GetString(), entry.GetProperty("homeDepartmentName").GetString()));
        Assert.Equal(1, dashboard.GetProperty("logTotal").GetInt32());

        // Người chấm công không xem toàn viện, khoa/phòng khác; nhân viên không xem dashboard.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?date={Day}", keeper)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?departmentId={otherId}", keeper)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?departmentId={wardId}", nurse)).Status);

        // Ban Giám đốc: toàn viện (dòng khoa Nội như dashboard của khoa), xu hướng 7 ngày, danh sách khoa/phòng; không sửa quy định khoa/phòng,
        // không mở bảng điểm danh.
        var (hospitalStatus, hospital) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?date={Day}", director);
        Assert.True(hospitalStatus == HttpStatusCode.OK, hospital.ToString());
        var row = hospital.GetProperty("departments").EnumerateArray().Single(d => d.GetProperty("departmentId").GetString() == wardId);
        Assert.Equal(totals.ToString(), row.GetProperty("totals").ToString());
        Assert.Equal(0, hospital.GetProperty("people").GetArrayLength());
        var (trendStatus, trend) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard/trend?departmentId={wardId}&date={Day}", director);
        Assert.True(trendStatus == HttpStatusCode.OK, trend.ToString());
        var days = trend.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(("2026-11-04", Day), (days[0].GetProperty("date").GetString(), days[^1].GetProperty("date").GetString()));
        Assert.Equal(totals.ToString(), days[^1].GetProperty("totals").ToString());
        Assert.Equal(
            ["2026-11-07", "2026-11-08"],
            days.Where(d => d.GetProperty("totals").GetProperty("rate").ValueKind == JsonValueKind.Null).Select(d => d.GetProperty("date").GetString()));
        var (rulesStatus, rules) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/departments", director);
        Assert.True(rulesStatus == HttpStatusCode.OK, rules.ToString());
        Assert.Contains(rules.EnumerateArray(), r => r.GetProperty("departmentId").GetString() == wardId);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/attendance/departments/{wardId}", director, new { campusId = (Guid?)null, saturday = "Morning" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/board?departmentId={wardId}", director)).Status);

        // Phòng TCCB: ngày chưa đến báo lỗi ô ngày; khoa/phòng không có.
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var (futureStatus, future) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?date={tomorrow}", hr);
        Assert.Equal(HttpStatusCode.BadRequest, futureStatus);
        Assert.True(future.GetProperty("errors").TryGetProperty("date", out _), future.ToString());
        var (missingStatus, missing) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/dashboard?departmentId={Guid.NewGuid()}", hr);
        Assert.Equal((HttpStatusCode.NotFound, "attendance.department.not_found"), (missingStatus, missing.GetProperty("code").GetString()));
    }
}
