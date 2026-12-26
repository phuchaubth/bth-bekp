using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Bảng chấm công của khoa (quyết định 81a) qua API với SQL Server thật: người chấm công tạo bảng cho khoa của mình, ghi ô (ký hiệu trực
/// tự đổi biến thể theo ngày), gửi; Phòng TCCB duyệt, trả lại; nhân viên, người chấm công khoa khác không xem, không sửa được. Dữ liệu
/// giả lập; tháng 3/2027 để test không phụ thuộc ngày chạy.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AttendanceApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "ChamCong@DaDoi2026";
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

    /// <summary>Quản trị tạo tài khoản có các vai trò, khoa chính; không đăng nhập (chỉ xem tài khoản có là nhân viên của khoa không).</summary>
    private async Task<string> AddAccountAsync(string admin, JsonElement roles, string userName, string? departmentId, params string[] roleCodes)
    {
        var roleIds = roleCodes
            .Select(code => roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString())
            .ToArray();
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"{userName} (giả lập)",
            departmentId,
            roleIds,
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());
        return user.GetProperty("id").GetString()!;
    }

    private async Task<HttpResponseMessage> DownloadAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private static string CellCode(JsonElement sheet, string userId, int dayIndex, int half) =>
        sheet.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("userId").GetString() == userId)
            .GetProperty("cells")[(dayIndex * 2) + half].GetProperty("code").GetString() ?? string.Empty;

    [Fact]
    public async Task Sheet_KeeperCreatesMarksSubmits_HrApprovesReturns_OthersForbidden()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var (_, ward) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "CCNOI", name = "Khoa Nội chấm công (giả lập)" });
        var (_, other) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "CCNGOAI", name = "Khoa Ngoại chấm công (giả lập)" });
        var wardId = ward.GetProperty("id").GetString();
        var (keeper, keeperId) = await CreateUserAsync(admin, roles, "chamcong.noi", "ATTENDANCE_KEEPER", wardId);
        var (nurse, nurseId) = await CreateUserAsync(admin, roles, "dieuduong.noi", "NURSE", wardId);
        var (hr, _) = await CreateUserAsync(admin, roles, "tccb.chamcong", "ATTENDANCE_HR", null);
        var (otherKeeper, _) = await CreateUserAsync(admin, roles, "chamcong.ngoai", "ATTENDANCE_KEEPER", other.GetProperty("id").GetString());

        // Mọi nhân viên xem được danh mục ký hiệu; chỉ Phòng TCCB sửa tham số.
        var (symbolsStatus, symbols) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/symbols", nurse);
        Assert.Equal(HttpStatusCode.OK, symbolsStatus);
        Assert.Equal(33, symbols.GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/attendance/settings", nurse, new { periodStartDay = 1 })).Status);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/attendance/settings", hr, new { periodStartDay = 21 })).Status);

        // Người chấm công tạo bảng tháng 3/2027 của khoa mình: kỳ 21/02–20/03, nhân viên có khoa chính là khoa này.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/sheets", nurse, new { departmentId = wardId, year = 2027, month = 3 })).Status);
        var (created, sheet) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/sheets", keeper, new { departmentId = wardId, year = 2027, month = 3 });
        Assert.True(created == HttpStatusCode.OK, sheet.ToString());
        Assert.Equal("2027-02-21", sheet.GetProperty("fromDate").GetString());
        Assert.Equal("2027-03-20", sheet.GetProperty("toDate").GetString());
        Assert.Equal("Draft", sheet.GetProperty("status").GetString());
        Assert.Equal(
            new[] { keeperId, nurseId }.Order(StringComparer.Ordinal),
            sheet.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("userId").GetString()!).Order(StringComparer.Ordinal));
        var sheetId = sheet.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/sheets/{wardId}/2027/3", otherKeeper)).Status);

        // Thứ Bảy 06/03/2027 (ngày thứ 13 của kỳ): ghi "t" thành T1.
        var (marked, afterMarks) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/sheets/{sheetId}/marks", keeper, new
        {
            cells = new[] { new { userId = nurseId, date = "2027-03-06", half = "Morning", code = "t" } },
        });
        Assert.True(marked == HttpStatusCode.OK, afterMarks.ToString());
        Assert.Equal("T1", CellCode(afterMarks, nurseId, 13, 0));
        Assert.Equal("X", CellCode(afterMarks, nurseId, 15, 0));
        var (badStatus, bad) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/sheets/{sheetId}/marks", keeper, new
        {
            cells = new[] { new { userId = nurseId, date = "2027-03-08", half = "Morning", code = "ZZ" } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.Contains("ZZ", bad.ToString(), StringComparison.Ordinal);
        // Bảng của khoa khác theo mã bảng: như không có (không lộ bảng của khoa khác).
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/sheets/{sheetId}/marks", otherKeeper, new
        {
            cells = new[] { new { userId = nurseId, date = "2027-03-08", half = "Morning", code = "X" } },
        })).Status);

        // Gửi Phòng TCCB; khoa không sửa được nữa; Phòng TCCB duyệt rồi trả lại kèm lý do.
        var (submitted, afterSubmit) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/sheets/{sheetId}/submit", keeper);
        Assert.Equal(HttpStatusCode.OK, submitted);
        Assert.Equal("Submitted", afterSubmit.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/sheets/{sheetId}/marks", keeper, new
        {
            cells = new[] { new { userId = nurseId, date = "2027-03-08", half = "Morning", code = "X" } },
        })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/sheets/{sheetId}/approve", keeper)).Status);

        var (_, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/sheets?year=2027&month=3", hr);
        Assert.Equal("Submitted", list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("departmentId").GetString() == wardId).GetProperty("status").GetString());
        var (approved, afterApprove) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/sheets/{sheetId}/approve", hr);
        Assert.True(approved == HttpStatusCode.OK, afterApprove.ToString());
        Assert.Equal("Approved", afterApprove.GetProperty("status").GetString());
        Assert.Equal("T1", CellCode(afterApprove, nurseId, 13, 0));

        var (returned, afterReturn) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/sheets/{sheetId}/return", hr, new { reason = "Thiếu công trực (giả lập)" });
        Assert.Equal(HttpStatusCode.OK, returned);
        Assert.Equal("Draft", afterReturn.GetProperty("status").GetString());
        Assert.Equal("Thiếu công trực (giả lập)", afterReturn.GetProperty("returnReason").GetString());
        var (_, again) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/sheets/{wardId}/2027/3", keeper);
        Assert.True(again.GetProperty("canEdit").GetBoolean());

        // Tải Excel theo mẫu: người chấm công tải bảng của khoa; Phòng TCCB tải toàn viện; nhân viên, khoa khác không tải được.
        using (var file = await DownloadAsync($"/api/v1/attendance/sheets/{wardId}/2027/3/export", keeper))
        {
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.Content.Headers.ContentType?.MediaType);
            Assert.Equal("bang-cham-cong-2027-03-ccnoi.xlsx", file.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(file.Headers.CacheControl?.NoStore);
            var bytes = await file.Content.ReadAsByteArrayAsync();
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));
        }

        using (var forbidden = await DownloadAsync($"/api/v1/attendance/sheets/{wardId}/2027/3/export", nurse))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        using (var otherDepartment = await DownloadAsync($"/api/v1/attendance/sheets/{wardId}/2027/3/export", otherKeeper))
        {
            Assert.Equal(HttpStatusCode.Forbidden, otherDepartment.StatusCode);
        }

        using (var hospital = await DownloadAsync("/api/v1/attendance/sheets/export?year=2027&month=3", hr))
        {
            Assert.Equal(HttpStatusCode.OK, hospital.StatusCode);
            Assert.Equal("bang-cham-cong-2027-03.xlsx", hospital.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        }

        using (var empty = await DownloadAsync("/api/v1/attendance/sheets/export?year=2027&month=4", hr))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
        }
    }

    [Fact]
    public async Task Me_ConfirmDay_CorrectionApprovedByKeeperIntoSheet_OtherDepartmentCannotSeeOrDecide()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var (_, ward) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "CCHOISUC", name = "Khoa Hồi sức chấm công (giả lập)" });
        var (_, other) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "CCSAN", name = "Khoa Sản chấm công (giả lập)" });
        var wardId = ward.GetProperty("id").GetString();
        var (keeper, keeperId) = await CreateUserAsync(admin, roles, "chamcong.hoisuc", "ATTENDANCE_KEEPER", wardId);
        var (nurse, nurseId) = await CreateUserAsync(admin, roles, "dieuduong.hoisuc", "NURSE", wardId);
        var (hr, _) = await CreateUserAsync(admin, roles, "tccb.xacnhan", "ATTENDANCE_HR", null);
        var (otherKeeper, _) = await CreateUserAsync(admin, roles, "chamcong.san", "ATTENDANCE_KEEPER", other.GetProperty("id").GetString());

        // Người chấm công tìm nhân viên (mọi khoa) để thêm vào bảng; nhân viên không tìm được.
        var (staffStatus, staff) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/staff?search=hoisuc", keeper);
        Assert.True(staffStatus == HttpStatusCode.OK, staff.ToString());
        Assert.Contains(staff.EnumerateArray(), s => s.GetProperty("userId").GetString() == nurseId && s.GetProperty("departmentName").GetString() == "Khoa Hồi sức chấm công (giả lập)");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/staff?search=hoisuc", nurse)).Status);

        // Kỳ chấm công theo tháng dương lịch; ngày làm việc gần nhất đến hôm nay (giờ Việt Nam; CSDL test chưa có ngày lễ).
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/attendance/settings", hr, new { periodStartDay = 1 })).Status);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            day = day.AddDays(-1);
        }

        var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static JsonElement Day(JsonElement me, string date) =>
            me.GetProperty("days").EnumerateArray().Single(d => d.GetProperty("date").GetString() == date);

        var (meStatus, me) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/me?year={day.Year}&month={day.Month}", nurse);
        Assert.True(meStatus == HttpStatusCode.OK, me.ToString());
        Assert.Equal(wardId, me.GetProperty("departmentId").GetString());
        Assert.Equal(("X", true), (Day(me, date).GetProperty("morning").GetString(), Day(me, date).GetProperty("needsConfirmation").GetBoolean()));

        var (confirmed, afterConfirm) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/confirmations", nurse, new { date });
        Assert.True(confirmed == HttpStatusCode.OK, afterConfirm.ToString());
        Assert.Equal(JsonValueKind.String, Day(afterConfirm, date).GetProperty("confirmedAtUtc").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/confirmations", nurse, new { date })).Status);

        // Đề nghị sửa công; chỉ người chấm công của khoa thấy và duyệt.
        var (requested, correction) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/corrections", nurse, new
        {
            date,
            part = "Morning",
            code = "ct",
            reason = "Đi công tác (giả lập)",
        });
        Assert.True(requested == HttpStatusCode.OK, correction.ToString());
        Assert.Equal(("CT", "Pending"), (correction.GetProperty("requestedCode").GetString(), correction.GetProperty("status").GetString()));
        var id = correction.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/corrections", nurse)).Status);
        var (_, otherList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/corrections?status=Pending", otherKeeper);
        Assert.Equal(0, otherList.GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/corrections/{id}/approve", otherKeeper, new { note = (string?)null })).Status);

        // Chưa có bảng chấm công của tháng: tạo bảng rồi duyệt; ô buổi sáng thành CT.
        var (noSheet, noSheetBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/corrections/{id}/approve", keeper, new { note = (string?)null });
        Assert.True(noSheet == HttpStatusCode.UnprocessableEntity, noSheetBody.ToString());
        var (_, sheet) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/sheets", keeper, new { departmentId = wardId, year = day.Year, month = day.Month });
        var (_, keeperList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/corrections?status=Pending", keeper);
        Assert.True(keeperList.EnumerateArray().Single().GetProperty("canDecide").GetBoolean());
        var (approved, afterApprove) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/corrections/{id}/approve", keeper, new { note = "Đúng lịch công tác (giả lập)" });
        Assert.True(approved == HttpStatusCode.OK, afterApprove.ToString());
        Assert.Equal("Approved", afterApprove.GetProperty("status").GetString());

        var (_, after) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/sheets/{wardId}/{day.Year}/{day.Month}", keeper);
        Assert.Equal("CT", CellCode(after, nurseId, day.Day - 1, 0));
        var summary = after.GetProperty("confirmations").EnumerateArray().Single(c => c.GetProperty("userId").GetString() == nurseId);
        Assert.Equal(1, summary.GetProperty("confirmed").GetInt32() + summary.GetProperty("late").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/corrections/{id}/cancel", nurse)).Status);
        Assert.Equal(sheet.GetProperty("id").GetString(), after.GetProperty("id").GetString());

        // Quyết định 88: người chấm công không tự duyệt đề nghị của mình; Phòng TCCB duyệt, ký hiệu ghi vào bảng của khoa.
        var (ownRequested, own) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/corrections", keeper, new
        {
            date,
            part = "Afternoon",
            code = "ct",
            reason = "Đi công tác (giả lập)",
        });
        Assert.True(ownRequested == HttpStatusCode.OK, own.ToString());
        Assert.False(own.GetProperty("canDecide").GetBoolean());
        var ownId = own.GetProperty("id").GetString();
        var (selfStatus, self) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/corrections/{ownId}/approve", keeper, new { note = (string?)null });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "attendance.correction.own"), (selfStatus, self.GetProperty("code").GetString()));
        var (_, hrList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/corrections?status=Pending", hr);
        Assert.True(hrList.EnumerateArray().Single(c => c.GetProperty("id").GetString() == ownId).GetProperty("canDecide").GetBoolean());
        var (hrApproved, hrBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/corrections/{ownId}/approve", hr, new { note = (string?)null });
        Assert.True(hrApproved == HttpStatusCode.OK, hrBody.ToString());
        var (_, afterHr) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/attendance/sheets/{wardId}/{day.Year}/{day.Month}", keeper);
        Assert.Equal("CT", CellCode(afterHr, keeperId, day.Day - 1, 1));
    }

    /// <summary>
    /// Vai trò Quản trị hệ thống có mọi quyền, kể cả quyền màn hình: người có vai trò này, khoa chính là khoa, vẫn có tên trên bảng chấm
    /// công khi tạo bảng, khi bấm "Cập nhật nhân viên của khoa" và trong ô tìm "Thêm nhân viên" (trước đây bị coi nhầm là tài khoản màn
    /// hình); nhân viên được gán thêm vai trò màn hình cũng vậy. Tài khoản chỉ có quyền màn hình (màn hình điểm danh, màn hình phòng họp)
    /// và tài khoản ngưng sử dụng thì không. Câu truy vấn chạy trên SQL Server thật.
    /// </summary>
    [Fact]
    public async Task Staff_AdministratorAndStaffWithScreenRole_OnSheetRefreshSearch_ScreenOnlyAccountsAreNot()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var (_, ward) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code = "CCCNTT", name = "Phòng CNTT chấm công (giả lập)" });
        var wardId = ward.GetProperty("id").GetString();
        var (keeper, keeperId) = await CreateUserAsync(admin, roles, "chamcong.cntt", "ATTENDANCE_KEEPER", wardId);
        var adminId = await AddAccountAsync(admin, roles, "quantri.cntt", wardId, "ADMIN");
        var technicianId = await AddAccountAsync(admin, roles, "kythuat.cntt", wardId, "IT_TECHNICIAN", "ATTENDANCE_STATION");
        var stationId = await AddAccountAsync(admin, roles, "diemdanh.cntt", wardId, "ATTENDANCE_STATION");
        var meetingScreenId = await AddAccountAsync(admin, roles, "phonghop.cntt", wardId, "MEETING_SCREEN");
        var lockedId = await AddAccountAsync(admin, roles, "quantri.nghi.cntt", wardId, "ADMIN");
        var (locked, lockedBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/users/{lockedId}/lock", admin);
        Assert.True(locked is HttpStatusCode.OK or HttpStatusCode.NoContent, lockedBody.ToString());
        static string[] Rows(JsonElement sheet) =>
            [.. sheet.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("userId").GetString()!).Order(StringComparer.Ordinal)];

        var (created, sheet) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/sheets", keeper, new { departmentId = wardId, year = 2027, month = 5 });
        Assert.True(created == HttpStatusCode.OK, sheet.ToString());
        Assert.Equal(new[] { keeperId, adminId, technicianId }.Order(StringComparer.Ordinal), Rows(sheet));

        // Tài khoản Quản trị hệ thống chuyển về khoa sau khi đã có bảng: "Cập nhật nhân viên của khoa" thêm vào.
        var laterAdminId = await AddAccountAsync(admin, roles, "quantri2.cntt", wardId, "ADMIN");
        var (refreshed, afterRefresh) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/attendance/sheets/{sheet.GetProperty("id").GetString()}/members/refresh", keeper);
        Assert.True(refreshed == HttpStatusCode.OK, afterRefresh.ToString());
        Assert.Equal(new[] { keeperId, adminId, technicianId, laterAdminId }.Order(StringComparer.Ordinal), Rows(afterRefresh));

        // Ô tìm "Thêm nhân viên": thấy người có vai trò Quản trị hệ thống, không thấy tài khoản màn hình.
        var (found, staff) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/staff?search=cntt", keeper);
        Assert.True(found == HttpStatusCode.OK, staff.ToString());
        var ids = staff.EnumerateArray().Select(s => s.GetProperty("userId").GetString()).ToList();
        Assert.Contains(adminId, ids);
        Assert.Contains(technicianId, ids);
        Assert.DoesNotContain(stationId, ids);
        Assert.DoesNotContain(meetingScreenId, ids);
        Assert.DoesNotContain(lockedId, ids);
    }
}
