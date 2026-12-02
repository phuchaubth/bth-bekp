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
    }
}
