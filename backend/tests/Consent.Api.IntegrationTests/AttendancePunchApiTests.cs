using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Điểm danh vào/ra (quyết định 81b) trên SQL Server thật, cả pipeline: địa chỉ điện thoại đến qua X-Forwarded-For như IIS (ARR),
/// khóa điện thoại trong header <c>X-Attendance-Device</c>, mã QR tính bằng khóa chỉ mục mù của cấu hình. Điện thoại trong bệnh viện
/// 192.168.4.20, ngoài bệnh viện 203.0.113.7 (dải dành cho tài liệu). Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AttendancePunchApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Inside = "192.168.4.20";
    private const string Outside = "203.0.113.7";
    private DatabaseApiFactory _factory = null!;
    private HttpClient _inside = null!;
    private HttpClient _outside = null!;

    public Task InitializeAsync()
    {
        _factory = new DatabaseApiFactory(
            sql,
            testServices: services => services.Replace(ServiceDescriptor.Singleton(new NetworkAccessStateCache(TimeSpan.Zero))));
        _inside = Client(Inside);
        _outside = Client(Outside);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _inside.Dispose();
        _outside.Dispose();
        await _factory.DisposeAsync();
    }

    private HttpClient Client(string address, string? deviceToken = null)
    {
        var client = _factory.CreateHttpsClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        if (deviceToken is not null)
        {
            client.DefaultRequestHeaders.Add("X-Attendance-Device", deviceToken);
        }

        return client;
    }

    private async Task<T> ScalarAsync<T>(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Mã QR như màn hình điểm danh của khoa hiện (HMAC-SHA256 bằng khóa chỉ mục mù, 20 ký tự hex đầu).</summary>
    private static string QrCode(Guid departmentId, long step, int seq = 0) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(
            Convert.FromBase64String(TestSettings.BlindIndexKey), Encoding.UTF8.GetBytes(AttendanceQr.Payload(departmentId, step, seq))))[..20];

    [Fact]
    public async Task RegisterOnHospitalNetwork_HrApproves_PunchByQrOnlyFromRegisteredPhone_TokenHashedAndMaskedInAudit()
    {
        var admin = await _inside.LoginAsAdministratorAsync();

        // Quản trị khai báo dải mạng của bệnh viện (không cần bật giới hạn truy cập theo mạng).
        var (saved, networks) = await _inside.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/network-access", admin, new { enabled = false, networks = new[] { "192.168.0.0/16" } });
        Assert.True(saved == HttpStatusCode.OK, networks.ToString());

        var nurse = (await _inside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var (_, me) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", nurse);
        var ward = Guid.Parse(me.GetProperty("departmentId").GetString()!);

        // Đăng ký từ ngoài bệnh viện: không được.
        var (outside, outsideBody) = await _outside.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/device", nurse, new { name = "Android · Chrome" });
        Assert.Equal(HttpStatusCode.Forbidden, outside);
        Assert.Equal("attendance.punch.outside_network", outsideBody.GetProperty("code").GetString());

        var (registered, registration) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/device", nurse, new { name = "Android · Chrome" });
        Assert.True(registered == HttpStatusCode.OK, registration.ToString());
        var token = registration.GetProperty("token").GetString()!;
        var deviceId = registration.GetProperty("device").GetProperty("id").GetString()!;
        Assert.Equal("Pending", registration.GetProperty("device").GetProperty("status").GetString());
        Assert.Equal(Inside, registration.GetProperty("device").GetProperty("registeredFromAddress").GetString());

        // CSDL chỉ có mã băm; nhật ký che mã băm.
        Assert.Equal(0, await ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.AttendanceDevices WHERE TokenHash = '{token}'"));
        Assert.Equal(64, await ScalarAsync<int>($"SELECT LEN(TokenHash) FROM dbo.AttendanceDevices WHERE Id = '{deviceId}'"));
        var audit = await ScalarAsync<string>($"SELECT TOP 1 Details FROM dbo.AuditLogs WHERE EntityType = 'AttendanceDevice' AND EntityId = '{deviceId}'");
        Assert.Contains("\"TokenHash\":\"***\"", audit, StringComparison.Ordinal);

        using var phone = Client(Inside, token);
        using var phoneOutside = Client(Outside, token);
        var (pending, pendingBody) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, new { });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, pending);
        Assert.Equal("attendance.punch.device_pending", pendingBody.GetProperty("code").GetString());

        // Phòng TCCB (quản trị có đủ quyền) duyệt.
        var (_, waiting) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/devices?status=Pending", admin);
        Assert.Equal([deviceId], waiting.EnumerateArray().Select(d => d.GetProperty("id").GetString()));
        var (approved, _) = await _inside.SendJsonAsync(HttpMethod.Post, $"/api/v1/attendance/devices/{deviceId}/approve", admin);
        Assert.Equal(HttpStatusCode.OK, approved);
        var (_, page) = await phone.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/me/punch", nurse);
        Assert.True(page.GetProperty("canPunch").GetBoolean());
        Assert.Equal("Cơ sở 1", page.GetProperty("campusName").GetString());
        Assert.Equal("07:30", page.GetProperty("morningStart").GetString());

        // Quét mã QR tại khoa: đúng điện thoại, trong bệnh viện.
        var step = AttendanceQr.Step(DateTimeOffset.UtcNow);
        var qr = new { qr = new { departmentId = ward, step, code = QrCode(ward, step) } };
        var (blocked, blockedBody) = await phoneOutside.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, qr);
        Assert.Equal(HttpStatusCode.Forbidden, blocked);
        Assert.Equal("attendance.punch.outside_network", blockedBody.GetProperty("code").GetString());
        var (wrongPhone, wrongBody) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, qr);
        Assert.Equal("attendance.punch.device_unregistered", wrongBody.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongPhone);
        var (punched, punch) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, qr);
        Assert.True(punched == HttpStatusCode.OK, punch.ToString());
        Assert.Equal("Qr", punch.GetProperty("punch").GetProperty("method").GetString());
        Assert.False(punch.GetProperty("duplicate").GetBoolean());
        var (_, again) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, new { });
        Assert.True(again.GetProperty("duplicate").GetBoolean());
        // Mã dùng một lần (quyết định 94): mã đã quét bị từ chối, lượt dùng ghi trong bảng có chỉ mục không trùng.
        var (reused, reusedBody) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, qr);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused);
        Assert.Equal("attendance.punch.qr_used", reusedBody.GetProperty("code").GetString());
        Assert.Equal(1, await ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.AttendanceQrUses WHERE Kind = 'Station' AND ScopeId = '{ward}' AND Step = {step} AND Seq = 0"));
        var (_, nextSeq) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/me/punch", nurse, new { qr = new { departmentId = ward, step, code = QrCode(ward, step, 1), seq = 1 } });
        Assert.True(nextSeq.GetProperty("duplicate").GetBoolean());

        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.AttendancePunches"));
        Assert.Equal(Inside, await ScalarAsync<string>("SELECT ClientAddress FROM dbo.AttendancePunches"));
        Assert.Equal(ward, await ScalarAsync<Guid>("SELECT DepartmentId FROM dbo.AttendancePunches"));
        Assert.Equal(Guid.Parse(deviceId), await ScalarAsync<Guid>("SELECT DeviceId FROM dbo.AttendancePunches"));
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        Assert.Equal(today.ToDateTime(TimeOnly.MinValue), await ScalarAsync<DateTime>("SELECT CAST([Date] AS datetime2) FROM dbo.AttendancePunches"));

        // Phòng TCCB đặt ngày tính công theo điểm danh là hôm nay; khoa Nội làm sáng thứ Bảy.
        var (settings, settingsBody) = await _inside.SendJsonAsync(HttpMethod.Put, "/api/v1/attendance/punch-settings", admin,
            new { punchFromDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        Assert.True(settings == HttpStatusCode.OK, settingsBody.ToString());
        Assert.True(settingsBody.GetProperty("networksConfigured").GetBoolean());
        var (rule, ruleBody) = await _inside.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/departments/{ward}", admin, new { campusId = (Guid?)null, saturday = "Morning" });
        Assert.True(rule == HttpStatusCode.OK, ruleBody.ToString());
        Assert.Equal("Morning", await ScalarAsync<string>($"SELECT Saturday FROM dbo.AttendanceDepartmentRules WHERE DepartmentId = '{ward}'"));
        var (_, mine) = await phone.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/me/punch", nurse);
        Assert.Equal(1, mine.GetProperty("punches").GetArrayLength());

        // Màn hình điểm danh: tài khoản phải có khoa/phòng chính (quản trị không có).
        var (station, stationBody) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/station/code", admin);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, station);
        Assert.Equal("attendance.station.no_department", stationBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Migration_SeedsDefaultCampus_CampusInUseCannotBeDeleted_ExplanationOncePerDayAndKind()
    {
        var admin = await _inside.LoginAsAdministratorAsync();
        var (_, campuses) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/campuses", admin);
        var campus = campuses.EnumerateArray().Single();
        Assert.Equal(
            (AttendanceCampus.DefaultId.ToString(), "Cơ sở 1", "07:30", "11:30", "13:30", "17:00", 5),
            (campus.GetProperty("id").GetString(), campus.GetProperty("name").GetString(), campus.GetProperty("morningStart").GetString(),
             campus.GetProperty("morningEnd").GetString(), campus.GetProperty("afternoonStart").GetString(), campus.GetProperty("afternoonEnd").GetString(),
             campus.GetProperty("graceMinutes").GetInt32()));

        var (created, second) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/attendance/campuses", admin, new
        {
            name = "Cơ sở 2 (giả lập)", morningStart = "07:00", morningEnd = "11:00", afternoonStart = "13:00", afternoonEnd = "16:30", graceMinutes = 10, sortOrder = 2,
        });
        Assert.True(created == HttpStatusCode.OK, second.ToString());
        Assert.Equal(new TimeSpan(16, 30, 0), await ScalarAsync<TimeSpan>("SELECT AfternoonEnd FROM dbo.AttendanceCampuses WHERE SortOrder = 2"));

        var (_, departments) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/attendance/departments", admin);
        var department = departments.EnumerateArray().First().GetProperty("departmentId").GetString();
        await _inside.SendJsonAsync(HttpMethod.Put, $"/api/v1/attendance/departments/{department}", admin, new { campusId = second.GetProperty("id").GetString(), saturday = "FullDay" });
        var (inUse, inUseBody) = await _inside.SendJsonAsync(HttpMethod.Delete, $"/api/v1/attendance/campuses/{second.GetProperty("id").GetString()}", admin);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, inUse);
        Assert.Equal("attendance.campus.in_use", inUseBody.GetProperty("code").GetString());

        // Mỗi người mỗi ngày mỗi loại giải trình một lần (chỉ mục không trùng trong CSDL).
        var userId = await ScalarAsync<Guid>("SELECT Id FROM dbo.Users WHERE UserName = 'dieuduong.demo'");
        var departmentId = Guid.Parse(department!);
        var insert = $"""
            INSERT INTO dbo.AttendanceExplanations (Id, UserId, RequestedByName, DepartmentId, [Date], Kind, Minutes, Reason, Status, CreatedAtUtc)
            VALUES (NEWID(), '{userId}', N'Điều dưỡng (giả lập)', '{departmentId}', '2026-10-13', 'Late', 20, N'Lý do (giả lập)', 'Pending', SYSUTCDATETIME())
            """;
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using (var first = new SqlCommand(insert, connection))
        {
            await first.ExecuteNonQueryAsync();
        }

        await using var duplicate = new SqlCommand(insert, connection);
        await Assert.ThrowsAsync<SqlException>(() => duplicate.ExecuteNonQueryAsync());
    }
}
