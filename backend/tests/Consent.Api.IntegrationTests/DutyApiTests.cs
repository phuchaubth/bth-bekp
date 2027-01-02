using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Lịch trực (quyết định 81c) qua API với SQL Server thật: người lập lịch của khoa lập lịch tháng, gửi Phòng KHTH; Phòng KHTH duyệt (lịch
/// tự điền vào công của nhân viên), trả lại kèm lý do; lịch toàn viện có tên (không trùng tên, không phân biệt hoa thường); không duyệt được
/// khi trùng ngày với lịch đã duyệt khác; đổi trực (đề nghị, đồng ý, duyệt); in PDF, xuất Excel; người không có quyền không xem, không sửa
/// được. Dữ liệu giả lập; tháng 3/2027 để test không phụ thuộc ngày chạy (01/03/2027 là thứ Hai).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DutyApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "LichTruc@DaDoi2026";
    private const string Leaders = "Trực lãnh đạo (giả lập)";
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

    /// <summary>Quản trị tạo tài khoản một vai trò, khoa chính; người dùng đổi mật khẩu bắt buộc lần đầu rồi đăng nhập.</summary>
    private async Task<(string Token, string Id)> CreateUserAsync(string admin, JsonElement roles, string userName, string roleCode, string? departmentId)
    {
        var roleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == roleCode).GetProperty("id").GetString();
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"{userName} (giả lập)",
            title = "Điều dưỡng",
            departmentId,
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
        return ((await _client.LoginAsync(userName, NewPassword)).AccessToken!, user.GetProperty("id").GetString()!);
    }

    private async Task<string> DepartmentAsync(string admin, string code, string name)
    {
        var (status, department) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code, name });
        Assert.True(status == HttpStatusCode.Created, department.ToString());
        return department.GetProperty("id").GetString()!;
    }

    private async Task<HttpResponseMessage> DownloadAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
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

    private static object Cells(params (string UserId, string Date, string? Code)[] cells) =>
        new { cells = cells.Select(c => new { userId = c.UserId, date = c.Date, code = c.Code }).ToArray() };

    /// <summary>Ký hiệu của một người ngày <paramref name="day"/> trên lịch (trống là không có lịch).</summary>
    private static string? Code(JsonElement roster, string userId, int day) =>
        roster.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("userId").GetString() == userId)
            .GetProperty("codes")[day - 1].GetString();

    /// <summary>Ký hiệu buổi sáng, buổi chiều của một ngày trên trang Công của tôi.</summary>
    private static (string? Morning, string? Afternoon) MyDay(JsonElement me, string date)
    {
        var day = me.GetProperty("days").EnumerateArray().Single(d => d.GetProperty("date").GetString() == date);
        return (day.GetProperty("morning").GetString(), day.GetProperty("afternoon").GetString());
    }

    /// <summary>Người trực (hoặc nghỉ bù) của một lịch trong một ngày của lịch trực toàn viện: "tên đăng nhập:ký hiệu", sắp theo tên.</summary>
    private static string[] HospitalPeople(JsonElement hospital, string date, string rosterName, string part) =>
    [
        .. hospital.GetProperty("days").EnumerateArray().Single(d => d.GetProperty("date").GetString() == date)
            .GetProperty("groups").EnumerateArray().Single(g => g.GetProperty("name").GetString() == rosterName)
            .GetProperty(part).EnumerateArray()
            .Select(p => $"{p.GetProperty("fullName").GetString()}:{p.GetProperty("code").GetString()}")
            .Order(StringComparer.Ordinal),
    ];

    [Fact]
    public async Task DepartmentRoster_PlannerSubmits_KhthApprovesAndReturns_FillsTimesheet_PdfExcel_OthersForbidden()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        const string wardName = "Khoa Nội lịch trực (giả lập)";
        var wardId = await DepartmentAsync(admin, "LTNOI", wardName);
        var otherId = await DepartmentAsync(admin, "LTNGOAI", "Khoa Ngoại lịch trực (giả lập)");
        var (planner, plannerId) = await CreateUserAsync(admin, roles, "laplich.noi", "DUTY_PLANNER", wardId);
        var (nurse, nurseId) = await CreateUserAsync(admin, roles, "dieuduong.lt", "NURSE", wardId);
        var (khth, _) = await CreateUserAsync(admin, roles, "khth.lichtruc", "DUTY_OFFICE", null);
        var (otherPlanner, _) = await CreateUserAsync(admin, roles, "laplich.ngoai", "DUTY_PLANNER", otherId);
        var create = new { departmentId = wardId, year = 2027, month = 3 };

        // Chỉ người lập lịch của khoa lập được lịch khoa.
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/duty/rosters", nurse, create));
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/duty/rosters", otherPlanner, create));
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/duty/rosters", khth, create));

        // Lịch tháng 3/2027 (01/03–31/03), nhân viên mặc định là tài khoản có khoa chính là khoa này; mỗi khoa mỗi tháng một lịch.
        var roster = await OkAsync(HttpMethod.Post, "/api/v1/duty/rosters", planner, create);
        var rosterId = roster.GetProperty("id").GetString();
        Assert.Equal(
            ("Department", "Draft", wardName, "2027-03-01", "2027-03-31", 31),
            (roster.GetProperty("kind").GetString(), roster.GetProperty("status").GetString(), roster.GetProperty("name").GetString(),
                roster.GetProperty("fromDate").GetString(), roster.GetProperty("toDate").GetString(), roster.GetProperty("days").GetArrayLength()));
        Assert.Equal(
            new[] { plannerId, nurseId }.Order(StringComparer.Ordinal),
            roster.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("userId").GetString()!).Order(StringComparer.Ordinal));
        Assert.True(roster.GetProperty("canEdit").GetBoolean() && roster.GetProperty("canSubmit").GetBoolean());
        Assert.Equal("duty.roster.exists", await FailAsync(HttpStatusCode.Conflict, HttpMethod.Post, "/api/v1/duty/rosters", planner, create));

        // Xếp lịch: T ghi vào thứ Bảy 06/03 thành T1; chỉ nhận ký hiệu trực, nghỉ bù; sai một ô thì không ghi ô nào.
        roster = await OkAsync(HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", planner, Cells(
            (nurseId, "2027-03-02", "N"), (nurseId, "2027-03-03", "B1"), (nurseId, "2027-03-06", "T"), (plannerId, "2027-03-02", "Đ")));
        Assert.Equal(("N", "B1", "T1", "Đ", null), (Code(roster, nurseId, 2), Code(roster, nurseId, 3), Code(roster, nurseId, 6), Code(roster, plannerId, 2), Code(roster, plannerId, 3)));
        Assert.Equal("validation", await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", planner, Cells(
            (nurseId, "2027-03-09", "N"), (nurseId, "2027-03-10", "X"))));
        Assert.Equal("validation", await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", planner, Cells(
            (nurseId, "2027-04-01", "N"))));
        Assert.Null(Code(await OkAsync(HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", planner), nurseId, 9));

        // Lịch nháp: nhân viên, người lập lịch khoa khác không xem được (như không có), không sửa được.
        Assert.Equal("duty.roster.not_found", await FailAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", nurse));
        Assert.Equal("duty.roster.not_found", await FailAsync(HttpStatusCode.NotFound, HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", otherPlanner, Cells(
            (nurseId, "2027-03-09", "N"))));

        // Gửi Phòng KHTH: khoa không sửa được nữa; người lập lịch không duyệt được.
        roster = await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/submit", planner);
        Assert.Equal(("Submitted", "laplich.noi (giả lập)"), (roster.GetProperty("status").GetString(), roster.GetProperty("submittedByName").GetString()));
        Assert.Equal("duty.roster.locked", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", planner, Cells(
            (nurseId, "2027-03-09", "N"))));
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/approve", planner));

        // Lịch chưa duyệt chưa điền vào công của nhân viên.
        Assert.NotEqual("N", MyDay(await OkAsync(HttpMethod.Get, "/api/v1/attendance/me?year=2027&month=3", nurse), "2027-03-02").Morning);

        // Phòng KHTH thấy lịch chờ duyệt, duyệt.
        var counts = await OkAsync(HttpMethod.Get, "/api/v1/duty/counts", khth);
        Assert.Equal(1, counts.GetProperty("rostersToApprove").GetInt32());
        var list = await OkAsync(HttpMethod.Get, "/api/v1/duty/rosters?year=2027&month=3", khth);
        Assert.Equal(
            ("Submitted", 2, 4),
            list.GetProperty("departments").EnumerateArray().Where(d => d.GetProperty("departmentId").GetString() == wardId)
                .Select(d => (d.GetProperty("status").GetString(), d.GetProperty("memberCount").GetInt32(), d.GetProperty("entryCount").GetInt32()))
                .Single());
        Assert.True(list.GetProperty("canCreateHospital").GetBoolean());
        roster = await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/approve", khth);
        Assert.Equal(("Approved", "khth.lichtruc (giả lập)"), (roster.GetProperty("status").GetString(), roster.GetProperty("approvedByName").GetString()));
        Assert.Equal("duty.roster.state", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/approve", khth));
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/duty/counts", khth)).GetProperty("rostersToApprove").GetInt32());

        // Lịch đã duyệt điền cả hai buổi vào công của tôi; nhân viên xem được lịch của khoa, lịch trực của tôi.
        var me = await OkAsync(HttpMethod.Get, "/api/v1/attendance/me?year=2027&month=3", nurse);
        Assert.Equal(("N", "N"), MyDay(me, "2027-03-02"));
        Assert.Equal(("B1", "B1"), MyDay(me, "2027-03-03"));
        Assert.Equal(("T1", "T1"), MyDay(me, "2027-03-06"));
        var mine = await OkAsync(HttpMethod.Get, "/api/v1/duty/me?year=2027&month=3", nurse);
        Assert.Equal(
            ["2027-03-02:N", "2027-03-03:B1", "2027-03-06:T1"],
            mine.GetProperty("days").EnumerateArray().Select(d => $"{d.GetProperty("date").GetString()}:{d.GetProperty("code").GetString()}"));
        Assert.Equal([rosterId], mine.GetProperty("rosters").EnumerateArray().Select(r => r.GetProperty("rosterId").GetString()));
        var seen = await OkAsync(HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", nurse);
        Assert.True(seen.GetProperty("canRequestSwap").GetBoolean());
        Assert.False(seen.GetProperty("canEdit").GetBoolean());

        // In lịch của khoa (PDF) cho người xem được lịch; khoa khác không in được.
        using (var pdf = await DownloadAsync($"/api/v1/duty/rosters/{rosterId}/pdf", nurse))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            Assert.Equal("lich-truc-2027-03.pdf", pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(pdf.Headers.CacheControl?.NoStore);
            Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
        }

        using (var hidden = await DownloadAsync($"/api/v1/duty/rosters/{rosterId}/pdf", otherPlanner))
        {
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        }

        // Lịch trực toàn viện (Phòng KHTH): người trực, người nghỉ bù theo ngày; in PDF để Giám đốc ký, xuất Excel. Nhân viên không xem được.
        var hospital = await OkAsync(HttpMethod.Get, "/api/v1/duty/hospital?year=2027&month=3", khth);
        Assert.Equal((1, 31), (hospital.GetProperty("approvedCount").GetInt32(), hospital.GetProperty("days").GetArrayLength()));
        Assert.Equal(["dieuduong.lt (giả lập):N", "laplich.noi (giả lập):Đ"], HospitalPeople(hospital, "2027-03-02", wardName, "duty"));
        Assert.Equal(["dieuduong.lt (giả lập):B1"], HospitalPeople(hospital, "2027-03-03", wardName, "rest"));
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/v1/duty/hospital?year=2027&month=3", nurse));

        using (var pdf = await DownloadAsync("/api/v1/duty/hospital/pdf?year=2027&month=3", khth))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            Assert.Equal("lich-truc-toan-vien-2027-03.pdf", pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(pdf.Headers.CacheControl?.NoStore);
            Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
        }

        using (var excel = await DownloadAsync("/api/v1/duty/hospital/export?year=2027&month=3", khth))
        {
            Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
            Assert.Equal(Xlsx, excel.Content.Headers.ContentType?.MediaType);
            Assert.Equal("lich-truc-toan-vien-2027-03.xlsx", excel.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(excel.Headers.CacheControl?.NoStore);
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(await excel.Content.ReadAsByteArrayAsync()));
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
        }

        foreach (var url in new[] { "/api/v1/duty/hospital/pdf?year=2027&month=3", "/api/v1/duty/hospital/export?year=2027&month=3" })
        {
            using var forbidden = await DownloadAsync(url, planner);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        // Phòng KHTH trả lại (bắt buộc lý do): lịch về nháp, thôi điền vào công, nhân viên không còn thấy lịch.
        Assert.Equal("validation", await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/return", khth, new { reason = " " }));
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/return", planner, new { reason = "Tự trả (giả lập)" }));
        roster = await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/return", khth, new { reason = "Thiếu người trực đêm (giả lập)" });
        Assert.Equal(
            ("Draft", "Thiếu người trực đêm (giả lập)", "khth.lichtruc (giả lập)"),
            (roster.GetProperty("status").GetString(), roster.GetProperty("returnReason").GetString(), roster.GetProperty("returnedByName").GetString()));
        Assert.NotEqual("N", MyDay(await OkAsync(HttpMethod.Get, "/api/v1/attendance/me?year=2027&month=3", nurse), "2027-03-02").Morning);
        Assert.Equal("duty.roster.not_found", await FailAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", nurse));
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/duty/me?year=2027&month=3", nurse)).GetProperty("days").GetArrayLength());

        // Khoa sửa được lại; xóa được lịch nháp chưa có đề nghị đổi trực, lập lại được.
        var again = await OkAsync(HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", planner);
        Assert.True(again.GetProperty("canEdit").GetBoolean() && again.GetProperty("canDelete").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/duty/rosters/{rosterId}", planner)).Status);
        Assert.Equal("duty.roster.not_found", await FailAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", planner));
        await OkAsync(HttpMethod.Post, "/api/v1/duty/rosters", planner, create);
    }

    [Fact]
    public async Task HospitalRoster_UniqueTitleIgnoringCase_ApproveBlockedByOverlap_SwapRequestAcceptApprove_FollowsTimesheet()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        const string wardName = "Khoa Hồi sức lịch trực (giả lập)";
        var wardId = await DepartmentAsync(admin, "LTHOISUC", wardName);
        var (head, headId) = await CreateUserAsync(admin, roles, "truongkhoa.hoisuc", "DEPARTMENT_HEAD", wardId);
        var (nurseA, nurseAId) = await CreateUserAsync(admin, roles, "dieuduong.hoisuc.a", "NURSE", wardId);
        var (nurseB, nurseBId) = await CreateUserAsync(admin, roles, "dieuduong.hoisuc.b", "NURSE", wardId);
        var (khth, _) = await CreateUserAsync(admin, roles, "khth.doitruc", "DUTY_OFFICE", null);

        // Lịch toàn viện có tên do Phòng KHTH lập: tên không trùng trong tháng (không phân biệt hoa thường); khoa không lập được.
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/duty/rosters", head, new { title = Leaders, year = 2027, month = 3 }));
        var leaders = await OkAsync(HttpMethod.Post, "/api/v1/duty/rosters", khth, new { title = Leaders, year = 2027, month = 3 });
        var leadersId = leaders.GetProperty("id").GetString();
        Assert.Equal(("Hospital", Leaders, 0), (leaders.GetProperty("kind").GetString(), leaders.GetProperty("name").GetString(), leaders.GetProperty("rows").GetArrayLength()));
        Assert.Equal("duty.roster.title_exists", await FailAsync(HttpStatusCode.Conflict, HttpMethod.Post, "/api/v1/duty/rosters", khth, new { title = "TRỰC LÃNH ĐẠO (giả lập)", year = 2027, month = 3 }));
        await OkAsync(HttpMethod.Post, "/api/v1/duty/rosters", khth, new { title = Leaders, year = 2027, month = 4 });

        // Lịch toàn viện: tìm nhân viên mọi khoa (nhân viên không tìm được), thêm từng người, xếp lịch, duyệt thẳng.
        var staff = await OkAsync(HttpMethod.Get, "/api/v1/duty/staff?search=truongkhoa.hoisuc", khth);
        Assert.Contains(staff.EnumerateArray(), s => s.GetProperty("userId").GetString() == headId && s.GetProperty("departmentName").GetString() == wardName);
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/v1/duty/staff?search=hoisuc", nurseA));
        leaders = await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{leadersId}/members", khth, new { userId = headId });
        Assert.Equal([headId], leaders.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("userId").GetString()));
        leaders = await OkAsync(HttpMethod.Put, $"/api/v1/duty/rosters/{leadersId}/entries", khth, Cells((headId, "2027-03-04", "T")));
        Assert.Equal("Approved", (await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{leadersId}/approve", khth)).GetProperty("status").GetString());
        Assert.Equal("duty.roster.locked", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, $"/api/v1/duty/rosters/{leadersId}/title", khth, new { title = "Trực lãnh đạo mới (giả lập)" }));

        // Trưởng khoa lập lịch khoa; người trùng ngày với lịch toàn viện đã duyệt được báo, không duyệt được cho đến khi sửa.
        var roster = await OkAsync(HttpMethod.Post, "/api/v1/duty/rosters", head, new { departmentId = wardId, year = 2027, month = 3 });
        var rosterId = roster.GetProperty("id").GetString();
        Assert.Equal(3, roster.GetProperty("rows").GetArrayLength());
        roster = await OkAsync(HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", head, Cells(
            (headId, "2027-03-04", "N"), (nurseAId, "2027-03-02", "N"), (nurseAId, "2027-03-04", "Đ"), (nurseBId, "2027-03-05", "Đ")));
        var conflict = Assert.Single(roster.GetProperty("conflicts").EnumerateArray());
        Assert.Equal(
            (headId, "2027-03-04", "N", Leaders, "T"),
            (conflict.GetProperty("userId").GetString(), conflict.GetProperty("date").GetString(), conflict.GetProperty("code").GetString(),
                conflict.GetProperty("otherRosterName").GetString(), conflict.GetProperty("otherCode").GetString()));
        await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/submit", head);
        Assert.Equal("duty.roster.conflict", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/approve", khth));
        await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/return", khth, new { reason = "Trùng lịch trực lãnh đạo (giả lập)" });
        roster = await OkAsync(HttpMethod.Put, $"/api/v1/duty/rosters/{rosterId}/entries", head, Cells((headId, "2027-03-04", null)));
        Assert.Equal(0, roster.GetProperty("conflicts").GetArrayLength());
        await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/submit", head);
        Assert.Equal("Approved", (await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/approve", khth)).GetProperty("status").GetString());

        // Lịch trực toàn viện: lịch toàn viện trước, rồi các khoa/phòng.
        var hospital = await OkAsync(HttpMethod.Get, "/api/v1/duty/hospital?year=2027&month=3", khth);
        Assert.Equal(
            [Leaders, wardName],
            hospital.GetProperty("days").EnumerateArray().Single(d => d.GetProperty("date").GetString() == "2027-03-04")
                .GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("name").GetString()));

        // Đổi trực: điều dưỡng A đề nghị B đổi ngày 02/03 (A trực N) lấy ngày 05/03 (B trực Đ).
        var swapRequest = new { rosterId, counterpartUserId = nurseBId, dates = new[] { "2027-03-05", "2027-03-02" }, reason = "Việc gia đình (giả lập)" };
        var swap = await OkAsync(HttpMethod.Post, "/api/v1/duty/swaps", nurseA, swapRequest);
        var swapId = swap.GetProperty("id").GetString();
        Assert.Equal(("PendingCounterpart", wardName, true), (swap.GetProperty("status").GetString(), swap.GetProperty("rosterName").GetString(), swap.GetProperty("canCancel").GetBoolean()));
        Assert.Equal(
            ["2027-03-02:N:", "2027-03-05::Đ"],
            swap.GetProperty("items").EnumerateArray().Select(i => $"{i.GetProperty("date").GetString()}:{i.GetProperty("requesterCode").GetString()}:{i.GetProperty("counterpartCode").GetString()}"));
        Assert.Equal("duty.swap.pending", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, "/api/v1/duty/swaps", nurseA, swapRequest));
        Assert.Equal("validation", await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/duty/swaps", nurseA, new
        {
            rosterId, counterpartUserId = nurseAId, dates = new[] { "2027-03-09" }, reason = "Tự đổi (giả lập)",
        }));

        // Người nhận ô trực đã có lịch trực khác đã duyệt cùng ngày: không đề nghị được.
        Assert.Equal("duty.swap.conflict", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, "/api/v1/duty/swaps", nurseA, new
        {
            rosterId, counterpartUserId = headId, dates = new[] { "2027-03-04" }, reason = "Nhờ trực thay (giả lập)",
        }));

        // B thấy đề nghị chờ mình trả lời; A không tự đồng ý được; B đồng ý; Phòng KHTH duyệt; lịch và công đổi theo.
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/duty/counts", nurseB)).GetProperty("swapsToAnswer").GetInt32());
        var waiting = (await OkAsync(HttpMethod.Get, "/api/v1/duty/swaps?year=2027&month=3", nurseB)).EnumerateArray().Single();
        Assert.True(waiting.GetProperty("id").GetString() == swapId && waiting.GetProperty("canAccept").GetBoolean());
        Assert.Equal("duty.swap.state", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/duty/swaps/{swapId}/accept", nurseA));
        Assert.Equal("duty.forbidden", await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/v1/duty/swaps/{swapId}/approve", nurseB, new { note = (string?)null }));
        Assert.Equal("PendingApproval", (await OkAsync(HttpMethod.Post, $"/api/v1/duty/swaps/{swapId}/accept", nurseB)).GetProperty("status").GetString());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/duty/counts", khth)).GetProperty("swapsToApprove").GetInt32());
        swap = await OkAsync(HttpMethod.Post, $"/api/v1/duty/swaps/{swapId}/approve", khth, new { note = "Đồng ý (giả lập)" });
        Assert.Equal(("Approved", "khth.doitruc (giả lập)", "Đồng ý (giả lập)"), (swap.GetProperty("status").GetString(), swap.GetProperty("decidedByName").GetString(), swap.GetProperty("decisionNote").GetString()));
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/duty/counts", khth)).GetProperty("swapsToApprove").GetInt32());

        roster = await OkAsync(HttpMethod.Get, $"/api/v1/duty/rosters/{rosterId}", head);
        Assert.Equal((null, "Đ", "N", null), (Code(roster, nurseAId, 2), Code(roster, nurseAId, 5), Code(roster, nurseBId, 2), Code(roster, nurseBId, 5)));
        var meA = await OkAsync(HttpMethod.Get, "/api/v1/attendance/me?year=2027&month=3", nurseA);
        Assert.NotEqual("N", MyDay(meA, "2027-03-02").Morning);
        Assert.Equal(("Đ", "Đ"), MyDay(meA, "2027-03-05"));
        Assert.Equal(("N", "N"), MyDay(await OkAsync(HttpMethod.Get, "/api/v1/attendance/me?year=2027&month=3", nurseB), "2027-03-02"));

        // Đề nghị đã duyệt: không rút, không duyệt lại được; Phòng KHTH thấy mọi đề nghị của tháng.
        Assert.Equal("duty.swap.state", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/duty/swaps/{swapId}/cancel", nurseA));
        Assert.Equal("duty.swap.state", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/duty/swaps/{swapId}/approve", khth, new { note = (string?)null }));
        Assert.Equal([swapId], (await OkAsync(HttpMethod.Get, "/api/v1/duty/swaps?year=2027&month=3", khth)).EnumerateArray().Select(s => s.GetProperty("id").GetString()));
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/duty/swaps?year=2027&month=4", khth)).GetArrayLength());

        // Đề nghị mới, B không đồng ý; đề nghị khác A tự rút. Lịch đã có đề nghị đổi trực: trả lại rồi cũng không xóa được (giữ lịch sử).
        var declined = await OkAsync(HttpMethod.Post, "/api/v1/duty/swaps", nurseA, new { rosterId, counterpartUserId = nurseBId, dates = new[] { "2027-03-04" }, reason = "Đi học (giả lập)" });
        Assert.Equal("Declined", (await OkAsync(HttpMethod.Post, $"/api/v1/duty/swaps/{declined.GetProperty("id").GetString()}/decline", nurseB, new { note = "Bận (giả lập)" })).GetProperty("status").GetString());
        var cancelled = await OkAsync(HttpMethod.Post, "/api/v1/duty/swaps", nurseA, new { rosterId, counterpartUserId = nurseBId, dates = new[] { "2027-03-04" }, reason = "Đi học (giả lập)" });
        Assert.Equal("Cancelled", (await OkAsync(HttpMethod.Post, $"/api/v1/duty/swaps/{cancelled.GetProperty("id").GetString()}/cancel", nurseA)).GetProperty("status").GetString());
        await OkAsync(HttpMethod.Post, $"/api/v1/duty/rosters/{rosterId}/return", khth, new { reason = "Sửa lịch (giả lập)" });
        Assert.Equal("duty.roster.history", await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Delete, $"/api/v1/duty/rosters/{rosterId}", head));
    }
}
