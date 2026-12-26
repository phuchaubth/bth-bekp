using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Domain.Meetings;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Điểm danh họp (quyết định 85b) trên SQL Server thật, cả pipeline: Phòng HCQT gán tài khoản màn hình cho phòng họp; màn hình hiện mã của
/// cuộc họp đang mở điểm danh (họp kín chỉ "Họp kín"); người dự quét mã bằng điện thoại đã đăng ký, đã duyệt, trong mạng bệnh viện
/// (X-Forwarded-For như IIS); thư ký mở mã, quét mã cá nhân (thêm người chưa có tên), điểm danh trên danh sách; người dự chỉ thấy điểm danh
/// của mình. Cuộc họp bắt đầu sau giờ chạy test 10 phút để đang trong giờ điểm danh. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MeetingCheckInApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Inside = "192.168.4.20";
    private const string Outside = "203.0.113.7";
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "DiemDanhHop@2026";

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

    /// <summary>Mã xác thực như máy chủ tính (HMAC-SHA256 bằng khóa chỉ mục mù, 20 ký tự hex đầu).</summary>
    private static string Hmac(string payload) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Convert.FromBase64String(TestSettings.BlindIndexKey), Encoding.UTF8.GetBytes(payload)))[..20];

    private static string Iso(DateTimeOffset value) =>
        value.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private static string RoleId(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;

    private async Task<T> ScalarAsync<T>(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task<(string Token, string Id)> CreateUserAndLoginAsync(string admin, JsonElement roles, string userName, string roleCode, string fullName)
    {
        var (status, user) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName,
            roleIds = new[] { RoleId(roles, roleCode) },
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());
        var login = await _inside.LoginAsync(userName, TemporaryPassword);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = TemporaryPassword, newPassword = NewPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _inside.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await _inside.LoginAsync(userName, NewPassword)).AccessToken!, user.GetProperty("id").GetString()!);
    }

    private async Task<string> Demo(string userName) => (await _inside.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> OkAsync(HttpClient client, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<string> PersonIdAsync(string token, string userName)
    {
        var people = await OkAsync(_inside, HttpMethod.Get, $"/api/v1/meetings/people?search={userName}", token);
        return people.EnumerateArray().Single(p => p.GetProperty("userName").GetString() == userName).GetProperty("userId").GetString()!;
    }

    private static JsonElement Invitee(JsonElement meeting, string userId) =>
        meeting.GetProperty("invitees").EnumerateArray().Single(i => i.GetProperty("userId").GetString() == userId);

    [Fact]
    public async Task ScreenShowsCode_PhoneCheckIn_PersonalCode_SecretaryMarks_AttendanceVisibleToLeadsOnly()
    {
        var admin = await _inside.LoginAsAdministratorAsync();
        var (_, roles) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Equal(
            ["meetings.screen"],
            roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "MEETING_SCREEN")
                .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
        await OkAsync(_inside, HttpMethod.Put, "/api/v1/settings/network-access", admin, new { enabled = false, networks = new[] { "192.168.0.0/16" } });

        var (hcqt, _) = await CreateUserAndLoginAsync(admin, roles, "hcqt.diemdanh", "MEETING_ROOMS", "Phòng HCQT (giả lập)");
        var (screen, screenId) = await CreateUserAndLoginAsync(admin, roles, "manhinh.phonghop", "MEETING_SCREEN", "Màn hình phòng họp A (giả lập)");
        var (walkIn, walkInId) = await CreateUserAndLoginAsync(admin, roles, "ktv.dienhop", "NURSE", "Kỹ thuật viên dự họp (giả lập)");
        var secretary = await Demo("truongkhoa.demo");
        var nurse = await Demo("dieuduong.demo");
        var reception = await Demo("tiepdon.demo");
        var doctor = await Demo("bacsi.demo");
        var nurseId = await PersonIdAsync(secretary, "dieuduong.demo");
        var receptionId = await PersonIdAsync(secretary, "tiepdon.demo");
        var secretaryId = await PersonIdAsync(secretary, "truongkhoa.demo");
        var doctorId = await PersonIdAsync(secretary, "bacsi.demo");

        // Phòng HCQT gán tài khoản màn hình cho phòng: chỉ tài khoản màn hình phòng họp, mỗi tài khoản một phòng.
        var room = await OkAsync(_inside, HttpMethod.Post, "/api/v1/meetings/rooms", hcqt, new { name = "Phòng họp điểm danh (giả lập)", capacity = 30 });
        var roomId = room.GetProperty("id").GetString()!;
        var accounts = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/screen-accounts", hcqt);
        Assert.Equal([screenId], accounts.EnumerateArray().Select(a => a.GetProperty("userId").GetString()));
        var (notScreen, notScreenBody) = await _inside.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/meetings/rooms/{roomId}", hcqt, new { name = "Phòng họp điểm danh (giả lập)", capacity = 30, isActive = true, screenUserId = nurseId });
        Assert.Equal(HttpStatusCode.BadRequest, notScreen);
        Assert.Contains("screenUserId", notScreenBody.ToString(), StringComparison.Ordinal);
        room = await OkAsync(_inside, HttpMethod.Put, $"/api/v1/meetings/rooms/{roomId}", hcqt, new
        {
            name = "Phòng họp điểm danh (giả lập)", capacity = 30, isActive = true, screenUserId = screenId,
        });
        Assert.Equal(screenId, room.GetProperty("screenUserId").GetString());
        var (taken, _) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/rooms", hcqt, new { name = "Phòng họp B (giả lập)", screenUserId = screenId });
        Assert.Equal(HttpStatusCode.BadRequest, taken);
        var (nurseAccounts, _) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/screen-accounts", nurse);
        Assert.Equal(HttpStatusCode.Forbidden, nurseAccounts);

        // Màn hình chưa có cuộc họp; nhân viên không mở được trang màn hình.
        var idle = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/screen", screen);
        Assert.Equal(roomId, idle.GetProperty("roomId").GetString());
        Assert.Equal(JsonValueKind.Null, idle.GetProperty("current").ValueKind);
        var (nurseScreen, _) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/screen", nurse);
        Assert.Equal(HttpStatusCode.Forbidden, nurseScreen);

        // Họp kín bắt đầu sau 10 phút (đã mở điểm danh), đi trễ sau 5 phút; Phòng HCQT duyệt phòng.
        var start = DateTimeOffset.UtcNow.AddMinutes(10);
        var created = await OkAsync(_inside, HttpMethod.Post, "/api/v1/meetings", secretary, new
        {
            title = "Họp hội đồng điểm danh (giả lập)",
            kind = "Invited",
            isConfidential = true,
            startsAt = Iso(start),
            endsAt = Iso(start.AddHours(1)),
            roomId,
            chairUserId = doctorId,
            secretaryUserId = secretaryId,
            lateAfterMinutes = 5,
            invitees = new { userIds = new[] { nurseId, receptionId } },
        });
        var meetingId = created.GetProperty("summary").GetProperty("id").GetString()!;
        Assert.Equal(5, created.GetProperty("checkIn").GetProperty("lateAfterMinutes").GetInt32());
        Assert.True(created.GetProperty("checkIn").GetProperty("open").GetBoolean());
        Assert.True(created.GetProperty("actions").GetProperty("checkInCode").GetBoolean());
        Assert.True(created.GetProperty("actions").GetProperty("markAttendance").GetBoolean());
        Assert.Equal(0, created.GetProperty("checkIn").GetProperty("present").GetInt32());
        var pendingScreen = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/screen", screen);
        Assert.Equal(JsonValueKind.Null, pendingScreen.GetProperty("current").ValueKind);
        await OkAsync(_inside, HttpMethod.Post, $"/api/v1/meetings/{meetingId}/room-decision", hcqt, new { approve = true });

        var live = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/screen", screen);
        var current = live.GetProperty("current");
        Assert.Equal(meetingId, current.GetProperty("meetingId").GetString());
        Assert.Equal("Họp kín", current.GetProperty("title").GetString());
        Assert.True(current.GetProperty("hidden").GetBoolean());
        Assert.True(current.GetProperty("open").GetBoolean());
        Assert.Equal(4, current.GetProperty("expected").GetInt32());
        // Danh sách chỉ có cuộc họp của hôm nay (giờ Việt Nam): test chạy sau 23:50 thì cuộc họp đã sang ngày hôm sau.
        var vietnam = TimeSpan.FromHours(7);
        var startsToday = start.ToOffset(vietnam).Date == start.AddMinutes(-10).ToOffset(vietnam).Date;
        Assert.Equal(
            startsToday ? ["Họp kín"] : Array.Empty<string?>(),
            live.GetProperty("today").EnumerateArray().Select(m => m.GetProperty("title").GetString()));
        var step = current.GetProperty("step").GetInt64();
        var code = current.GetProperty("code").GetString()!;
        Assert.Equal(Hmac(MeetingQr.MeetingPayload(Guid.Parse(meetingId), step, 0)), code);

        // Mã máy chiếu: người tổ chức, thư ký; người dự không mở được.
        var projector = await OkAsync(_inside, HttpMethod.Get, $"/api/v1/meetings/{meetingId}/checkin-code", secretary);
        Assert.Equal("Họp hội đồng điểm danh (giả lập)", projector.GetProperty("title").GetString());
        var (nurseCode, _) = await _inside.SendJsonAsync(HttpMethod.Get, $"/api/v1/meetings/{meetingId}/checkin-code", nurse);
        Assert.Equal(HttpStatusCode.Forbidden, nurseCode);

        // Quét mã: ngoài bệnh viện, điện thoại chưa đăng ký đều bị chặn; điện thoại đã duyệt quét được.
        var scan = new { meetingId, step, code };
        var (outsideScan, outsideBody) = await _outside.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/checkin", nurse, scan);
        Assert.Equal(HttpStatusCode.Forbidden, outsideScan);
        Assert.Equal("attendance.punch.outside_network", outsideBody.GetProperty("code").GetString());
        var (noPhone, noPhoneBody) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/checkin", nurse, scan);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noPhone);
        Assert.Equal("attendance.punch.device_unregistered", noPhoneBody.GetProperty("code").GetString());
        var registration = await OkAsync(_inside, HttpMethod.Post, "/api/v1/attendance/me/device", nurse, new { name = "Android · Chrome" });
        await OkAsync(_inside, HttpMethod.Post, $"/api/v1/attendance/devices/{registration.GetProperty("device").GetProperty("id").GetString()}/approve", admin);
        using var phone = Client(Inside, registration.GetProperty("token").GetString());

        var (wrong, wrongBody) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/checkin", nurse, new { meetingId, step, code = new string('a', 20) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong);
        Assert.Equal("meetings.checkin.qr_invalid", wrongBody.GetProperty("code").GetString());
        var old = step - 10;
        var (expired, expiredBody) = await phone.SendJsonAsync(
            HttpMethod.Post, "/api/v1/meetings/checkin", nurse, new { meetingId, step = old, code = Hmac(MeetingQr.MeetingPayload(Guid.Parse(meetingId), old, 0)) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, expired);
        Assert.Equal("meetings.checkin.qr_expired", expiredBody.GetProperty("code").GetString());
        var otherMeeting = Guid.NewGuid();
        var (forged, _) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/checkin", nurse, new { meetingId = otherMeeting, step, code });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, forged);

        var checkedIn = await OkAsync(phone, HttpMethod.Post, "/api/v1/meetings/checkin", nurse, scan);
        Assert.False(checkedIn.GetProperty("duplicate").GetBoolean());
        Assert.Equal(0, checkedIn.GetProperty("lateMinutes").GetInt32());
        Assert.Equal("Present", checkedIn.GetProperty("meeting").GetProperty("me").GetProperty("attendance").GetString());
        // Mã dùng một lần (quyết định 94): mã vừa quét bị khóa, màn hình hiện ngay mã khác.
        var (reused, reusedBody) = await phone.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/checkin", nurse, scan);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused);
        Assert.Equal("meetings.checkin.qr_used", reusedBody.GetProperty("code").GetString());
        Assert.Equal(1, await ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.AttendanceQrUses WHERE Kind = 'Meeting' AND ScopeId = '{meetingId}' AND Step = {step} AND Seq = 0"));
        var fresh = (await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/screen", screen)).GetProperty("current");
        var freshStep = fresh.GetProperty("step").GetInt64();
        var freshSeq = fresh.GetProperty("seq").GetInt32();
        Assert.Equal(freshStep == step ? 1 : 0, freshSeq);
        var freshCode = fresh.GetProperty("code").GetString()!;
        Assert.Equal(Hmac(MeetingQr.MeetingPayload(Guid.Parse(meetingId), freshStep, freshSeq)), freshCode);
        var freshScan = new { meetingId, step = freshStep, code = freshCode, seq = freshSeq };
        var again = await OkAsync(phone, HttpMethod.Post, "/api/v1/meetings/checkin", nurse, freshScan);
        Assert.True(again.GetProperty("duplicate").GetBoolean());
        // Quét lại khi đã điểm danh không khóa mã của người kế tiếp.
        Assert.Equal(0, await ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.AttendanceQrUses WHERE Kind = 'Meeting' AND ScopeId = '{meetingId}' AND Step = {freshStep} AND Seq = {freshSeq}"));
        // Chỉ mục không trùng trên CSDL chặn ghi hai lần cùng một mã (hai người quét cùng lúc).
        var duplicateUse = await Assert.ThrowsAsync<SqlException>(() => ScalarAsync<int>(
            $"INSERT INTO dbo.AttendanceQrUses (Id, Kind, ScopeId, Step, Seq, UsedByUserId, UsedAtUtc) VALUES (NEWID(), 'Meeting', '{meetingId}', {step}, 0, '{nurseId}', SYSDATETIMEOFFSET()); SELECT 1"));
        Assert.Equal(2601, duplicateUse.Number);

        // Người không có tên quét mã tại phòng: báo thư ký. Thư ký quét mã cá nhân thì được thêm vào danh sách.
        var walkInRegistration = await OkAsync(_inside, HttpMethod.Post, "/api/v1/attendance/me/device", walkIn, new { name = "iPhone · Safari" });
        await OkAsync(_inside, HttpMethod.Post, $"/api/v1/attendance/devices/{walkInRegistration.GetProperty("device").GetProperty("id").GetString()}/approve", admin);
        using var walkInPhone = Client(Inside, walkInRegistration.GetProperty("token").GetString());
        var (stranger, strangerBody) = await walkInPhone.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/checkin", walkIn, freshScan);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stranger);
        Assert.StartsWith("Bạn không có tên trong cuộc họp này", strangerBody.GetProperty("title").GetString(), StringComparison.Ordinal);

        var personal = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/my-code", walkIn);
        Assert.Equal(walkInId, personal.GetProperty("userId").GetString());
        var personalStep = personal.GetProperty("step").GetInt64();
        var personalCode = personal.GetProperty("code").GetString()!;
        Assert.Equal(Hmac(MeetingQr.PersonPayload(Guid.Parse(walkInId), personalStep, 0)), personalCode);
        var (tampered, tamperedBody) = await _inside.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/meetings/{meetingId}/attendance/scan", secretary, new { userId = nurseId, step = personalStep, code = personalCode });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tampered);
        Assert.Equal("meetings.checkin.personal_invalid", tamperedBody.GetProperty("code").GetString());
        var (nurseScans, _) = await _inside.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/meetings/{meetingId}/attendance/scan", nurse, new { userId = walkInId, step = personalStep, code = personalCode });
        Assert.Equal(HttpStatusCode.Forbidden, nurseScans);
        var scanned = await OkAsync(_inside, HttpMethod.Post, $"/api/v1/meetings/{meetingId}/attendance/scan", secretary, new { userId = walkInId, step = personalStep, code = personalCode });
        Assert.True(scanned.GetProperty("added").GetBoolean());
        var (personalReused, personalReusedBody) = await _inside.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/meetings/{meetingId}/attendance/scan", secretary, new { userId = walkInId, step = personalStep, code = personalCode });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, personalReused);
        Assert.Equal("meetings.checkin.qr_used", personalReusedBody.GetProperty("code").GetString());
        var nextPersonal = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/my-code", walkIn);
        Assert.NotEqual(personalCode, nextPersonal.GetProperty("code").GetString());
        Assert.Equal("Kỹ thuật viên dự họp (giả lập)", scanned.GetProperty("fullName").GetString());
        var walkInRow = Invitee(scanned.GetProperty("meeting"), walkInId);
        Assert.Equal("WalkIn", walkInRow.GetProperty("source").GetString());
        Assert.Equal("PersonalCode", walkInRow.GetProperty("attendance").GetProperty("method").GetString());

        // Thư ký ghi trên danh sách: vắng có ghi chú, rồi sửa thành có mặt với giờ đến.
        var receptionRow = Invitee(scanned.GetProperty("meeting"), receptionId).GetProperty("id").GetString();
        var absent = await OkAsync(_inside, HttpMethod.Put, $"/api/v1/meetings/{meetingId}/invitees/{receptionRow}/attendance", secretary, new
        {
            attendance = "Absent", note = "Có phép (giả lập)",
        });
        Assert.Equal("Absent", Invitee(absent, receptionId).GetProperty("attendance").GetProperty("status").GetString());
        Assert.Equal(1, absent.GetProperty("checkIn").GetProperty("absent").GetInt32());
        var (future, futureBody) = await _inside.SendJsonAsync(HttpMethod.Put, $"/api/v1/meetings/{meetingId}/invitees/{receptionRow}/attendance", secretary, new
        {
            attendance = "Present", arrivedAt = Iso(DateTimeOffset.UtcNow.AddMinutes(5)),
        });
        Assert.Equal(HttpStatusCode.BadRequest, future);
        Assert.Contains("arrivedAt", futureBody.ToString(), StringComparison.Ordinal);
        var present = await OkAsync(_inside, HttpMethod.Put, $"/api/v1/meetings/{meetingId}/invitees/{receptionRow}/attendance", secretary, new
        {
            attendance = "Present", arrivedAt = Iso(DateTimeOffset.UtcNow.AddMinutes(-1)),
        });
        var receptionAttendance = Invitee(present, receptionId).GetProperty("attendance");
        Assert.Equal("Secretary", receptionAttendance.GetProperty("method").GetString());
        Assert.Equal("Trưởng khoa Demo", receptionAttendance.GetProperty("byName").GetString());
        Assert.Equal(3, present.GetProperty("checkIn").GetProperty("present").GetInt32());
        Assert.Equal(0, present.GetProperty("checkIn").GetProperty("absent").GetInt32());
        var (nurseMarks, _) = await _inside.SendJsonAsync(HttpMethod.Put, $"/api/v1/meetings/{meetingId}/invitees/{receptionRow}/attendance", nurse, new { attendance = "Absent" });
        Assert.Equal(HttpStatusCode.Forbidden, nurseMarks);

        // Chủ trì thấy điểm danh của mọi người; người dự chỉ thấy của mình.
        var chairView = await OkAsync(_inside, HttpMethod.Get, $"/api/v1/meetings/{meetingId}", doctor);
        Assert.Equal("Present", Invitee(chairView, nurseId).GetProperty("attendance").GetProperty("status").GetString());
        Assert.Equal(3, chairView.GetProperty("checkIn").GetProperty("present").GetInt32());
        Assert.False(chairView.GetProperty("actions").GetProperty("markAttendance").GetBoolean());
        var nurseView = await OkAsync(_inside, HttpMethod.Get, $"/api/v1/meetings/{meetingId}", nurse);
        Assert.Equal(JsonValueKind.Null, Invitee(nurseView, receptionId).GetProperty("attendance").ValueKind);
        Assert.Equal("Present", Invitee(nurseView, nurseId).GetProperty("attendance").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, nurseView.GetProperty("checkIn").GetProperty("present").ValueKind);
        Assert.False(nurseView.GetProperty("actions").GetProperty("checkInCode").GetBoolean());

        // Người đã có mặt không báo vắng được.
        var (decline, declineBody) = await _inside.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/answer", nurse, new { response = "Declined", note = "Về sớm (giả lập)" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, decline);
        Assert.Equal("Bạn đã điểm danh có mặt, không báo vắng được.", declineBody.GetProperty("title").GetString());

        var counted = await OkAsync(_inside, HttpMethod.Get, "/api/v1/meetings/screen", screen);
        Assert.Equal(3, counted.GetProperty("current").GetProperty("present").GetInt32());
        Assert.Equal(3, await ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.MeetingInvitees WHERE MeetingId = '{meetingId}' AND Attendance = 'Present'"));
        Assert.Equal("RoomCode", await ScalarAsync<string>($"SELECT CheckInMethod FROM dbo.MeetingInvitees WHERE MeetingId = '{meetingId}' AND UserId = '{nurseId}'"));

        // Cuộc họp chưa đến giờ điểm danh: mã máy chiếu chưa có; tài khoản màn hình không gán phòng thì báo.
        var later = DateTimeOffset.UtcNow.AddHours(3);
        var laterMeeting = await OkAsync(_inside, HttpMethod.Post, "/api/v1/meetings", secretary, new
        {
            title = "Họp chiều (giả lập)", kind = "Invited", isConfidential = false, startsAt = Iso(later), endsAt = Iso(later.AddHours(1)),
            location = "Hội trường ngoài (giả lập)", chairUserId = doctorId, secretaryUserId = secretaryId,
        });
        Assert.Equal(10, laterMeeting.GetProperty("checkIn").GetProperty("lateAfterMinutes").GetInt32());
        var notYet = await OkAsync(_inside, HttpMethod.Get, $"/api/v1/meetings/{laterMeeting.GetProperty("summary").GetProperty("id").GetString()}/checkin-code", secretary);
        Assert.False(notYet.GetProperty("open").GetBoolean());
        Assert.Equal(JsonValueKind.Null, notYet.GetProperty("code").ValueKind);
        await OkAsync(_inside, HttpMethod.Put, $"/api/v1/meetings/rooms/{roomId}", hcqt, new { name = "Phòng họp điểm danh (giả lập)", capacity = 30, isActive = true });
        var (unassigned, unassignedBody) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/screen", screen);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unassigned);
        Assert.Equal("meetings.screen.no_room", unassignedBody.GetProperty("code").GetString());

    }
}
