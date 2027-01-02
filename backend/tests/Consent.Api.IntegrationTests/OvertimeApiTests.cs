using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Domain.Attendance;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Làm thêm giờ (quyết định 81d) qua API với SQL Server thật (migration <c>AddOvertimeRequests</c>): vai trò Trưởng khoa, Ban Giám đốc
/// (chấm công) có sẵn quyền duyệt; người chấm công lập đề nghị lập sau cho hôm qua, Trưởng khoa duyệt, giờ được tính lấy từ lượt điểm danh
/// (khoảng duyệt giao giờ có mặt, làm tròn xuống 15 phút); bảng tổng hợp, Excel, PDF; làm thêm giờ của Trưởng khoa do Ban Giám đốc duyệt;
/// hủy; Phòng TCCB đặt mức cảnh báo. Ngày tính từ hôm nay giờ bệnh viện để test không phụ thuộc ngày chạy. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OvertimeApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "LamThem@DaDoi2026";
    private const string WardName = "Khoa Nội làm thêm (giả lập)";
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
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

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string RoleId(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;

    private static string[] PermissionsOf(JsonElement roles, string code) =>
    [
        .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
    ];

    /// <summary>Tạo tài khoản một vai trò, khoa chính; đổi mật khẩu bắt buộc lần đầu rồi đăng nhập. Trả về (mã tài khoản, mã truy cập).</summary>
    private async Task<(string Id, string Token)> SignedInAsync(string admin, JsonElement roles, string userName, string roleCode, string? departmentId)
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
        var login = await _client.LoginAsync(userName, TemporaryPassword);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = TemporaryPassword, newPassword = NewPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (user.GetProperty("id").GetString()!, (await _client.LoginAsync(userName, NewPassword)).AccessToken!);
    }

    /// <summary>Gọi API, bắt buộc thành công, trả về nội dung.</summary>
    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    /// <summary>Gọi API, bắt buộc lỗi đúng mã HTTP, trả về mã lỗi nghiệp vụ (<c>code</c> của ProblemDetails).</summary>
    private async Task<string?> FailAsync(HttpStatusCode expected, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == expected, $"{method} {path}: {(int)status} {json}");
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private async Task<HttpResponseMessage> DownloadAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private async Task ExecuteAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Lượt điểm danh bằng điện thoại lúc <paramref name="time"/> giờ bệnh viện.</summary>
    private Task PunchAsync(string userId, DateOnly date, string time) => ExecuteAsync($"""
        INSERT INTO dbo.AttendancePunches (Id, UserId, OccurredAtUtc, [Date], [Time], Method)
        VALUES (NEWID(), '{userId}', '{Iso(date)}T{time}:00+07:00', '{Iso(date)}', '{time}', 'Phone')
        """);

    private static object Ask(string departmentId, DateOnly date, string start, string end, string compensation, params string[] userIds) => new
    {
        departmentId,
        date = Iso(date),
        startTime = start,
        endTime = end,
        userIds,
        content = "Mổ cấp cứu (giả lập)",
        compensation,
    };

    private static int Minutes(JsonElement count, params string[] names) =>
        names.Sum(name => count.GetProperty("minutes").GetProperty(name).GetInt32());

    [Fact]
    public async Task KeeperCreatesLate_HeadApproves_HoursFromPunches_SummaryAndFiles_HeadOwnToDirector_Cancel_HrLimits()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var yesterday = today.AddDays(-1);
        var nextWeek = today.AddDays(7);
        var (year, month) = AttendanceCalendar.MonthOf(yesterday, AttendanceCalendar.DefaultPeriodStartDay);
        var period = $"year={year}&month={month}";

        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Contains("overtime.approve", PermissionsOf(roles, "DEPARTMENT_HEAD"));
        Assert.Contains("overtime.director", PermissionsOf(roles, "ATTENDANCE_DIRECTOR"));
        Assert.DoesNotContain("overtime.approve", PermissionsOf(roles, "ATTENDANCE_KEEPER"));
        Assert.DoesNotContain(PermissionsOf(roles, "KIOSK"), p => p.StartsWith("overtime.", StringComparison.Ordinal));

        var (_, ward) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "LTNOI", name = WardName });
        var (_, other) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "LTNGOAI", name = "Khoa Ngoại làm thêm (giả lập)" });
        var wardId = ward.GetProperty("id").GetString()!;
        var otherId = other.GetProperty("id").GetString()!;
        var (_, keeper) = await SignedInAsync(admin, roles, "chamcong.lamthem", "ATTENDANCE_KEEPER", wardId);
        var (headId, head) = await SignedInAsync(admin, roles, "truongkhoa.lamthem", "DEPARTMENT_HEAD", wardId);
        var (nurseId, nurse) = await SignedInAsync(admin, roles, "dieuduong.lamthem", "NURSE", wardId);
        var (_, otherKeeper) = await SignedInAsync(admin, roles, "chamcong.ngoai.lamthem", "ATTENDANCE_KEEPER", otherId);
        var (_, director) = await SignedInAsync(admin, roles, "bgd.lamthem", "ATTENDANCE_DIRECTOR", null);
        var (_, hr) = await SignedInAsync(admin, roles, "tccb.lamthem", "ATTENDANCE_HR", null);

        // Mở trang: người chấm công lập được cho khoa mình; mức cảnh báo mặc định; nhân viên không mở trang khoa.
        var options = await OkAsync(HttpMethod.Get, "/api/v1/overtime/options", keeper);
        Assert.Equal(
            [$"{wardId}:True"],
            options.GetProperty("departments").EnumerateArray().Select(d => $"{d.GetProperty("id").GetString()}:{d.GetProperty("canCreate").GetBoolean()}"));
        Assert.Equal(
            (4, 12, 40, 200),
            (options.GetProperty("limits").GetProperty("workdayHours").GetInt32(), options.GetProperty("limits").GetProperty("restDayHours").GetInt32(),
             options.GetProperty("limits").GetProperty("monthHours").GetInt32(), options.GetProperty("limits").GetProperty("yearHours").GetInt32()));
        Assert.Equal("overtime.forbidden", await FailAsync(
            HttpStatusCode.Forbidden, HttpMethod.Get, $"/api/v1/overtime/requests?departmentId={wardId}&{period}", nurse));

        // Người chọn được: nhân viên khoa; Trưởng khoa do Ban Giám đốc duyệt.
        var staff = await OkAsync(HttpMethod.Get, $"/api/v1/overtime/staff?departmentId={wardId}&date={Iso(yesterday)}", keeper);
        Assert.Equal(
            ["chamcong.lamthem (giả lập):Department", "dieuduong.lamthem (giả lập):Department", "truongkhoa.lamthem (giả lập):Director"],
            staff.EnumerateArray().Select(s => $"{s.GetProperty("fullName").GetString()}:{s.GetProperty("level").GetString()}"));

        // Kiểm tra trước khi lập: việc đột xuất hôm qua là lập sau, 3 giờ.
        var check = await OkAsync(HttpMethod.Post, "/api/v1/overtime/check", keeper, Ask(wardId, yesterday, "17:00", "20:00", "Pay", nurseId));
        Assert.Equal((true, 180), (check.GetProperty("isLate").GetBoolean(), check.GetProperty("plannedMinutes").GetInt32()));
        Assert.Equal(JsonValueKind.Null, check.GetProperty("people")[0].GetProperty("conflict").ValueKind);

        var created = await OkAsync(HttpMethod.Post, "/api/v1/overtime/requests", keeper, Ask(wardId, yesterday, "17:00", "20:00", "Pay", nurseId));
        var request = created.EnumerateArray().Single();
        var requestId = request.GetProperty("id").GetString()!;
        Assert.Equal(
            (nurseId, "Pending", true, "Department", "Pay", 180, true, false),
            (request.GetProperty("userId").GetString(), request.GetProperty("status").GetString(), request.GetProperty("isLate").GetBoolean(),
             request.GetProperty("level").GetString(), request.GetProperty("compensation").GetString(), request.GetProperty("plannedMinutes").GetInt32(),
             request.GetProperty("canCancel").GetBoolean(), request.GetProperty("canDecide").GetBoolean()));

        // Trùng giờ của cùng người: không lập được; khoa khác không lập cho khoa này.
        Assert.Equal("overtime.overlap", await FailAsync(
            HttpStatusCode.UnprocessableEntity, HttpMethod.Post, "/api/v1/overtime/requests", keeper, Ask(wardId, yesterday, "19:00", "21:00", "Pay", nurseId)));
        Assert.Equal("overtime.forbidden", await FailAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/overtime/requests", otherKeeper, Ask(wardId, yesterday, "21:00", "22:00", "Pay", nurseId)));

        // Điều dưỡng vào 07:25, ra 19:50: giờ được tính 17:00–19:45 (2 giờ 45 phút, làm tròn xuống 15 phút), ban ngày.
        await PunchAsync(nurseId, yesterday, "07:25");
        await PunchAsync(nurseId, yesterday, "19:50");
        var pending = (await OkAsync(HttpMethod.Get, "/api/v1/overtime/requests/pending", head)).EnumerateArray()
            .Single(r => r.GetProperty("id").GetString() == requestId);
        Assert.True(pending.GetProperty("canDecide").GetBoolean());
        var count = pending.GetProperty("count");
        Assert.Equal(("Counted", true, 165), (count.GetProperty("state").GetString(), count.GetProperty("final").GetBoolean(), Minutes(count, "total")));
        Assert.Equal(0, Minutes(count, "workdayNight", "restDayNight", "holidayNight"));

        // Nhân viên không duyệt được; Trưởng khoa duyệt.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/overtime/requests/decide", nurse, new { ids = new[] { requestId }, approve = true })).Status);
        var decided = (await OkAsync(HttpMethod.Post, "/api/v1/overtime/requests/decide", head, new { ids = new[] { requestId }, approve = true }))
            .EnumerateArray().Single();
        Assert.Equal(
            ("Approved", "truongkhoa.lamthem (giả lập)"),
            (decided.GetProperty("status").GetString(), decided.GetProperty("decidedByName").GetString()));

        // Làm thêm giờ của tôi, danh sách của khoa.
        var mine = (await OkAsync(HttpMethod.Get, $"/api/v1/overtime/mine?{period}", nurse)).GetProperty("requests").EnumerateArray().Single();
        Assert.Equal((requestId, "Approved", 165), (mine.GetProperty("id").GetString(), mine.GetProperty("status").GetString(), Minutes(mine.GetProperty("count"), "total")));
        var list = await OkAsync(HttpMethod.Get, $"/api/v1/overtime/requests?departmentId={wardId}&{period}", keeper);
        Assert.Equal((true, JsonValueKind.Null, 1), (list.GetProperty("canCreate").GetBoolean(), list.GetProperty("sheetStatus").ValueKind, list.GetProperty("requests").GetArrayLength()));

        // Bảng tổng hợp của khoa: giờ được tính của đề nghị đã duyệt.
        var summary = await OkAsync(HttpMethod.Get, $"/api/v1/overtime/summary?departmentId={wardId}&{period}", keeper);
        var row = summary.GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(
            (nurseId, 165, 0, 1, 165, 0),
            (row.GetProperty("userId").GetString(), row.GetProperty("totalMinutes").GetInt32(), row.GetProperty("restMinutes").GetInt32(),
             row.GetProperty("requestCount").GetInt32(), summary.GetProperty("total").GetInt32(), summary.GetProperty("pendingCount").GetInt32()));

        using (var excel = await DownloadAsync($"/api/v1/overtime/summary/export?departmentId={wardId}&{period}&format=xlsx", keeper))
        {
            Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
            Assert.Equal(XlsxType, excel.Content.Headers.ContentType?.MediaType);
            Assert.Equal($"lam-them-gio-{year}-{month:D2}.xlsx", excel.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(excel.Headers.CacheControl?.NoStore);
            Assert.Equal("PK"u8.ToArray(), (await excel.Content.ReadAsByteArrayAsync())[..2]);
        }

        using (var pdf = await DownloadAsync($"/api/v1/overtime/summary/export?departmentId={wardId}&{period}&format=pdf", keeper))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            Assert.Equal($"lam-them-gio-{year}-{month:D2}.pdf", pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
        }

        // Toàn viện: Phòng TCCB, Ban Giám đốc xem và xuất; người chấm công khoa không xem.
        Assert.Equal("overtime.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"/api/v1/overtime/summary?{period}", keeper));
        foreach (var viewer in new[] { hr, director })
        {
            var hospital = await OkAsync(HttpMethod.Get, $"/api/v1/overtime/summary?{period}", viewer);
            Assert.Contains(
                hospital.GetProperty("rows").EnumerateArray(),
                r => r.GetProperty("userId").GetString() == nurseId && r.GetProperty("departmentName").GetString() == WardName);
        }

        using (var detail = await DownloadAsync($"/api/v1/overtime/summary/export?{period}&format=xlsx&detail=true", hr))
        {
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            Assert.Equal($"lam-them-gio-toan-vien-chi-tiet-{year}-{month:D2}.xlsx", detail.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        }

        // Làm thêm giờ của Trưởng khoa: Ban Giám đốc duyệt, Trưởng khoa không tự duyệt.
        var own = (await OkAsync(HttpMethod.Post, "/api/v1/overtime/requests", keeper, Ask(wardId, nextWeek, "17:00", "19:00", "Rest", headId)))
            .EnumerateArray().Single();
        var ownId = own.GetProperty("id").GetString()!;
        Assert.Equal(("Director", false, "Rest"), (own.GetProperty("level").GetString(), own.GetProperty("isLate").GetBoolean(), own.GetProperty("compensation").GetString()));
        Assert.Equal("overtime.director_only", await FailAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/overtime/requests/decide", head, new { ids = new[] { ownId }, approve = true }));
        Assert.Contains(
            (await OkAsync(HttpMethod.Get, "/api/v1/overtime/requests/pending", director)).EnumerateArray(),
            r => r.GetProperty("id").GetString() == ownId);
        Assert.Equal(
            "Approved",
            (await OkAsync(HttpMethod.Post, "/api/v1/overtime/requests/decide", director, new { ids = new[] { ownId }, approve = true }))
                .EnumerateArray().Single().GetProperty("status").GetString());

        // Hủy: nhân viên không hủy được; người chấm công hủy, khoảng giờ được giải phóng.
        var later = (await OkAsync(HttpMethod.Post, "/api/v1/overtime/requests", keeper, Ask(wardId, nextWeek, "17:00", "19:00", "Pay", nurseId)))
            .EnumerateArray().Single().GetProperty("id").GetString()!;
        Assert.Equal("overtime.cancel_forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/v1/overtime/requests/{later}/cancel", nurse));
        Assert.Equal(
            "Cancelled",
            (await OkAsync(HttpMethod.Post, $"/api/v1/overtime/requests/{later}/cancel", keeper)).GetProperty("status").GetString());
        Assert.Equal("overtime.inactive", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/overtime/requests/{later}/cancel", keeper));
        Assert.Equal("overtime.not_found", await FailAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"/api/v1/overtime/requests/{Guid.NewGuid()}/cancel", keeper));

        // Mức cảnh báo: chỉ Phòng TCCB sửa; 12 giờ một ngày vượt mức ngày (ngày thường 3 giờ, ngày nghỉ 10 giờ).
        var limits = new { workdayHours = 3, restDayHours = 10, monthHours = 30, yearHours = 150 };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/overtime/limits", nurse, limits)).Status);
        await OkAsync(HttpMethod.Put, "/api/v1/overtime/limits", hr, limits);
        var saved = await OkAsync(HttpMethod.Get, "/api/v1/overtime/limits", nurse);
        Assert.Equal((3, 10, 30, 150), (saved.GetProperty("workdayHours").GetInt32(), saved.GetProperty("restDayHours").GetInt32(),
            saved.GetProperty("monthHours").GetInt32(), saved.GetProperty("yearHours").GetInt32()));
        var warned = await OkAsync(HttpMethod.Post, "/api/v1/overtime/check", keeper, Ask(wardId, nextWeek, "06:00", "18:00", "Pay", nurseId));
        Assert.Contains(
            warned.GetProperty("people")[0].GetProperty("excesses").EnumerateArray(),
            e => e.GetProperty("kind").GetString() == "Day" && e.GetProperty("plannedMinutes").GetInt32() == 720);
    }
}
