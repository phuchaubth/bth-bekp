using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Phòng họp (quyết định 85) qua API với SQL Server thật: Phòng HCQT quản lý phòng họp, nhóm mời và duyệt đặt phòng; nhân viên tạo cuộc
/// họp, mời theo người, khoa/phòng, nhóm, vai trò; phòng trùng giờ bị chặn; trả lời, cử người thay (chủ trì duyệt); họp kín chỉ hiện "Họp
/// kín" với người ngoài; họp định kỳ; họp mở đăng ký có giới hạn chỗ. Dữ liệu giả lập; giờ họp đặt ở lần tới của tháng ghi trong test để
/// không phụ thuộc ngày chạy.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MeetingApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "PhongHop@DaDoi2026";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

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

    /// <summary>
    /// Năm của lần tới tháng này (tháng đang chạy thì là năm sau): dù test chạy ngày nào, ngày họp vẫn ở phía trước và không quá 400 ngày,
    /// khoảng mà phần mềm đếm lời mời và liệt kê họp mở.
    /// </summary>
    private static int YearOf(int month) => month > Today.Month ? Today.Year : Today.Year + 1;

    /// <summary>Giờ Việt Nam (UTC+7) của ngày trong lần tới tháng đó.</summary>
    private static string At(int month, int day, int hour, int minute = 0) =>
        new DateTimeOffset(YearOf(month), month, day, hour, minute, 0, TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private static string Date(int month, int day) => new DateOnly(YearOf(month), month, day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string[] PermissionsOf(JsonElement roles, string code) =>
    [
        .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
    ];

    private static string RoleId(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;

    private async Task<string> CreateUserAndLoginAsync(string admin, JsonElement roles, string userName, string roleCode)
    {
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"Nhân viên {userName} (giả lập)",
            title = "Chuyên viên",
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
        return (await _client.LoginAsync(userName, NewPassword)).AccessToken!;
    }

    private async Task<string> Demo(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    /// <summary>Nhân viên tìm được theo tên đăng nhập (người dùng được phòng họp).</summary>
    private async Task<JsonElement> PersonAsync(string token, string userName)
    {
        var (status, people) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/meetings/people?search={userName}", token);
        Assert.True(status == HttpStatusCode.OK, people.ToString());
        return people.EnumerateArray().Single(p => p.GetProperty("userName").GetString() == userName);
    }

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private static JsonElement Invitee(JsonElement meeting, string userId) =>
        meeting.GetProperty("invitees").EnumerateArray().Single(i => i.GetProperty("userId").GetString() == userId);

    [Fact]
    public async Task Meetings_RoomsBooking_Invitations_Responses_Substitute_Confidential_Cancel()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Equal(["attendance.self", "documents.use", "leave.request", "meetings.manage", "meetings.use"], PermissionsOf(roles, "MEETING_ROOMS"));
        Assert.Contains("meetings.use", PermissionsOf(roles, "NURSE"));
        Assert.Contains("meetings.use", PermissionsOf(roles, "DEPARTMENT_HEAD"));
        Assert.DoesNotContain("meetings.use", PermissionsOf(roles, "CRITICAL_DISPLAY"));
        Assert.DoesNotContain("meetings.manage", PermissionsOf(roles, "DEPARTMENT_HEAD"));

        var hcqt = await CreateUserAndLoginAsync(admin, roles, "hcqt.phonghop", "MEETING_ROOMS");
        var nurse = await Demo("dieuduong.demo");
        var head = await Demo("truongkhoa.demo");
        var doctor = await Demo("bacsi.demo");
        var reception = await Demo("tiepdon.demo");

        // Danh mục phòng họp: chỉ Phòng HCQT thêm, sửa; tên không trùng.
        var (forbidden, _) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/rooms", nurse, new { name = "Phòng họp (giả lập)" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden);
        var room = await OkAsync(HttpMethod.Post, "/api/v1/meetings/rooms", hcqt, new
        {
            name = " Phòng họp tầng 3 (giả lập) ", location = "Cơ sở 1, nhà A", capacity = 20, equipment = "Máy chiếu, loa",
        });
        Assert.Equal("Phòng họp tầng 3 (giả lập)", room.GetProperty("name").GetString());
        var roomId = room.GetProperty("id").GetString()!;
        var (duplicate, duplicateBody) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/rooms", hcqt, new { name = "phòng họp tầng 3 (giả lập)" });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate);
        Assert.StartsWith("Đã có phòng họp tên", duplicateBody.GetProperty("errors").GetProperty("name")[0].GetString(), StringComparison.Ordinal);

        // Tìm người để mời: mọi nhân viên, không có tài khoản màn hình (màn hình theo dõi KQNC; quyết định 95).
        var (_, everyone) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/people?search=demo", nurse);
        var names = everyone.EnumerateArray().Select(p => p.GetProperty("userName").GetString()).ToList();
        Assert.Contains("truongkhoa.demo", names);
        Assert.DoesNotContain("manhinh.demo", names);
        var chair = await PersonAsync(nurse, "truongkhoa.demo");
        var me = await PersonAsync(nurse, "dieuduong.demo");
        var doc = await PersonAsync(nurse, "bacsi.demo");
        var receptionist = await PersonAsync(nurse, "tiepdon.demo");
        var chairId = chair.GetProperty("userId").GetString()!;
        var nurseId = me.GetProperty("userId").GetString()!;
        var doctorId = doc.GetProperty("userId").GetString()!;
        var receptionId = receptionist.GetProperty("userId").GetString()!;
        var ward = me.GetProperty("departmentId").GetString()!;

        // Điều dưỡng (thư ký) tạo cuộc họp, mời bác sĩ và cả khoa Nội; đặt phòng chờ duyệt.
        var meeting = await OkAsync(HttpMethod.Post, "/api/v1/meetings", nurse, new
        {
            title = "Giao ban khoa Nội (giả lập)",
            content = "Nội dung giao ban (giả lập)",
            kind = "Invited",
            startsAt = At(3, 2, 9),
            endsAt = At(3, 2, 10),
            roomId,
            chairUserId = chairId,
            secretaryUserId = nurseId,
            invitees = new { userIds = new[] { doctorId }, departmentIds = new[] { ward } },
        });
        var meetingId = meeting.GetProperty("summary").GetProperty("id").GetString()!;
        Assert.Equal("Pending", meeting.GetProperty("summary").GetProperty("roomStatus").GetString());
        Assert.Equal("Phòng họp tầng 3 (giả lập)", meeting.GetProperty("summary").GetProperty("roomName").GetString());
        Assert.Equal("Individual", Invitee(meeting, doctorId).GetProperty("source").GetString());
        Assert.True(Invitee(meeting, chairId).GetProperty("isChair").GetBoolean());
        Assert.Equal("Accepted", Invitee(meeting, chairId).GetProperty("response").GetString());
        Assert.True(meeting.GetProperty("actions").GetProperty("edit").GetBoolean());

        // Trùng giờ phòng: bị chặn, báo cuộc họp đang giữ phòng; liền giờ (10:00–11:00) thì được.
        var (busy, busyBody) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings", doctor, new
        {
            title = "Họp nhóm (giả lập)", kind = "Invited", startsAt = At(3, 2, 9, 30), endsAt = At(3, 2, 10, 30), roomId,
            chairUserId = doctorId, secretaryUserId = doctorId,
        });
        Assert.Equal(HttpStatusCode.BadRequest, busy);
        Assert.Equal(
            $"Phòng Phòng họp tầng 3 (giả lập) đã có cuộc họp: 09:00–10:00 ngày 02/03/{YearOf(3)} (Giao ban khoa Nội (giả lập)).",
            busyBody.GetProperty("errors").GetProperty("roomId")[0].GetString());
        var next = await OkAsync(HttpMethod.Post, "/api/v1/meetings", doctor, new
        {
            title = "Họp nhóm (giả lập)", kind = "Invited", startsAt = At(3, 2, 10), endsAt = At(3, 2, 11), roomId,
            chairUserId = doctorId, secretaryUserId = doctorId,
        });
        var nextId = next.GetProperty("summary").GetProperty("id").GetString()!;

        // Phòng HCQT duyệt; không duyệt phải ghi lý do. Người không có quyền không xem được danh sách chờ duyệt.
        var (notHcqt, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/room-requests", nurse);
        Assert.Equal(HttpStatusCode.Forbidden, notHcqt);
        var requests = await OkAsync(HttpMethod.Get, "/api/v1/meetings/room-requests", hcqt);
        Assert.Equal(2, requests.GetArrayLength());
        Assert.True((await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", hcqt)).GetProperty("roomRequests").GetInt32() >= 2);
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/room-decision", hcqt, new { approve = true });
        var (noNote, noNoteBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{nextId}/room-decision", hcqt, new { approve = false });
        Assert.Equal(HttpStatusCode.BadRequest, noNote);
        Assert.Equal("Nhập lý do không duyệt.", noNoteBody.GetProperty("errors").GetProperty("note")[0].GetString());
        var rejected = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{nextId}/room-decision", hcqt, new { approve = false, note = "Phòng có lịch tiếp đoàn (giả lập)" });
        Assert.Equal("Rejected", rejected.GetProperty("summary").GetProperty("roomStatus").GetString());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", doctor)).GetProperty("roomsRejected").GetInt32());

        // Bác sĩ trả lời: vắng phải ghi lý do, rồi đề nghị cử người thay; chỉ chủ trì, thư ký duyệt.
        Assert.True((await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", doctor)).GetProperty("pendingInvitations").GetInt32() >= 1);
        var (noReason, noReasonBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/answer", doctor, new { response = "Declined" });
        Assert.Equal(HttpStatusCode.BadRequest, noReason);
        Assert.Equal("Nhập lý do vắng.", noReasonBody.GetProperty("errors").GetProperty("note")[0].GetString());
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/answer", doctor, new { response = "Declined", note = "Trực cấp cứu (giả lập)" });
        var asked = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/substitute", doctor, new { substituteUserId = receptionId, note = "Đi học (giả lập)" });
        var doctorRow = Invitee(asked, doctorId);
        Assert.Equal("Pending", doctorRow.GetProperty("substituteStatus").GetString());
        var inviteeId = doctorRow.GetProperty("id").GetString()!;
        var (notLead, _) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/meetings/{meetingId}/invitees/{inviteeId}/substitute-decision", doctor, new { approve = true });
        Assert.Equal(HttpStatusCode.Forbidden, notLead);
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", head)).GetProperty("substitutesToDecide").GetInt32());
        var approved = await OkAsync(
            HttpMethod.Post, $"/api/v1/meetings/{meetingId}/invitees/{inviteeId}/substitute-decision", head, new { approve = true });
        Assert.Equal("Replaced", Invitee(approved, doctorId).GetProperty("response").GetString());
        var substitute = Invitee(approved, receptionId);
        Assert.Equal("Substitute", substitute.GetProperty("source").GetString());
        Assert.Equal("Accepted", substitute.GetProperty("response").GetString());
        Assert.Equal(inviteeId, substitute.GetProperty("substituteForInviteeId").GetString());

        // Họp kín: người ngoài cuộc họp chỉ thấy "Họp kín" trên lịch phòng, không mở được; Phòng HCQT mở được nhưng không thấy tên, nội dung.
        var secret = await OkAsync(HttpMethod.Post, "/api/v1/meetings", head, new
        {
            title = "Họp chi bộ (giả lập)", content = "Nội dung kín (giả lập)", kind = "Invited", isConfidential = true,
            startsAt = At(3, 2, 14), endsAt = At(3, 2, 15), roomId, chairUserId = chairId, secretaryUserId = chairId,
        });
        var secretId = secret.GetProperty("summary").GetProperty("id").GetString()!;
        var outside = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/rooms/schedule?from={Date(3, 2)}&to={Date(3, 2)}", doctor);
        var hiddenBooking = outside.GetProperty("bookings").EnumerateArray().Single(b => b.GetProperty("meetingId").GetString() == secretId);
        Assert.Equal("Họp kín", hiddenBooking.GetProperty("title").GetString());
        Assert.True(hiddenBooking.GetProperty("hidden").GetBoolean());
        Assert.Equal(JsonValueKind.Null, hiddenBooking.GetProperty("organizerName").ValueKind);
        var inside = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/rooms/schedule?from={Date(3, 2)}&to={Date(3, 2)}", head);
        Assert.Equal("Họp chi bộ (giả lập)", inside.GetProperty("bookings").EnumerateArray()
            .Single(b => b.GetProperty("meetingId").GetString() == secretId).GetProperty("title").GetString());
        var (stranger, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/meetings/{secretId}", doctor);
        Assert.Equal(HttpStatusCode.Forbidden, stranger);
        var masked = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{secretId}", hcqt);
        Assert.Equal("Họp kín", masked.GetProperty("summary").GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, masked.GetProperty("content").ValueKind);
        Assert.Equal(0, masked.GetProperty("invitees").GetArrayLength());
        Assert.True(masked.GetProperty("actions").GetProperty("decideRoom").GetBoolean());

        // Thư ký đổi giờ: đặt phòng chờ duyệt lại, chủ trì thấy cuộc họp có thay đổi cho đến khi xem.
        var (doctorEdit, _) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/meetings/{meetingId}", doctor, new
        {
            title = "Giao ban khoa Nội (giả lập)", kind = "Invited", startsAt = At(3, 2, 8), endsAt = At(3, 2, 9), roomId,
            chairUserId = chairId, secretaryUserId = nurseId,
        });
        Assert.Equal(HttpStatusCode.Forbidden, doctorEdit);
        var moved = await OkAsync(HttpMethod.Put, $"/api/v1/meetings/{meetingId}", nurse, new
        {
            title = "Giao ban khoa Nội (giả lập)", content = "Nội dung giao ban (giả lập)", kind = "Invited", startsAt = At(3, 2, 8),
            endsAt = At(3, 2, 9), roomId, chairUserId = chairId, secretaryUserId = nurseId,
        });
        Assert.Equal("Pending", moved.GetProperty("summary").GetProperty("roomStatus").GetString());
        var headMine = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={Date(3, 1)}&to={Date(3, 3)}", head);
        Assert.True(headMine.EnumerateArray().Single(m => m.GetProperty("id").GetString() == meetingId).GetProperty("changed").GetBoolean());
        Assert.True((await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", head)).GetProperty("changed").GetInt32() >= 1);
        var (seen, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/seen", head);
        Assert.Equal(HttpStatusCode.NoContent, seen);
        headMine = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={Date(3, 1)}&to={Date(3, 3)}", head);
        Assert.False(headMine.EnumerateArray().Single(m => m.GetProperty("id").GetString() == meetingId).GetProperty("changed").GetBoolean());

        // Hủy: phải ghi lý do; người được mời không hủy được.
        var (doctorCancel, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/cancel", reception, new { reason = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, doctorCancel);
        var cancelled = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/cancel", nurse, new { reason = "Trùng giao ban viện (giả lập)" });
        Assert.Equal("Cancelled", cancelled.GetProperty("summary").GetProperty("status").GetString());
        Assert.False(cancelled.GetProperty("actions").GetProperty("edit").GetBoolean());
        var schedule = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/rooms/schedule?from={Date(3, 2)}&to={Date(3, 2)}", nurse);
        Assert.DoesNotContain(schedule.GetProperty("bookings").EnumerateArray(), b => b.GetProperty("meetingId").GetString() == meetingId);
    }

    [Fact]
    public async Task Meetings_Recurring_Groups_Roles_OpenRegistration()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var hcqt = await CreateUserAndLoginAsync(admin, roles, "hcqt.lich", "MEETING_ROOMS");
        var head = await Demo("truongkhoa.demo");
        var doctor = await Demo("bacsi.demo");
        var reception = await Demo("tiepdon.demo");
        var chairId = (await PersonAsync(head, "truongkhoa.demo")).GetProperty("userId").GetString()!;
        var doctorId = (await PersonAsync(head, "bacsi.demo")).GetProperty("userId").GetString()!;
        var nurseId = (await PersonAsync(head, "dieuduong.demo")).GetProperty("userId").GetString()!;
        var receptionId = (await PersonAsync(head, "tiepdon.demo")).GetProperty("userId").GetString()!;
        var roomId = (await OkAsync(HttpMethod.Post, "/api/v1/meetings/rooms", hcqt, new { name = "Hội trường B (giả lập)", capacity = 100 }))
            .GetProperty("id").GetString()!;

        // Nhóm mời: chỉ Phòng HCQT lập.
        var (groupForbidden, _) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings/groups", head, new
        {
            name = "Nhóm (giả lập)", memberIds = new[] { doctorId },
        });
        Assert.Equal(HttpStatusCode.Forbidden, groupForbidden);
        var group = await OkAsync(HttpMethod.Post, "/api/v1/meetings/groups", hcqt, new
        {
            name = "Giao ban trưởng khoa (giả lập)", memberIds = new[] { doctorId, nurseId },
        });
        Assert.Equal(2, group.GetProperty("members").GetArrayLength());

        // Họp định kỳ hằng tuần 4 buổi; Phòng HCQT duyệt cả chuỗi một lần.
        var series = await OkAsync(HttpMethod.Post, "/api/v1/meetings", head, new
        {
            title = "Giao ban tuần (giả lập)", kind = "Invited", startsAt = At(4, 5, 7, 30), endsAt = At(4, 5, 8, 30), roomId,
            chairUserId = chairId, secretaryUserId = chairId, repeat = "Weekly", repeatInterval = 1, repeatUntil = Date(4, 26),
            invitees = new { groupIds = new[] { group.GetProperty("id").GetString() } },
        });
        Assert.Equal(1, series.GetProperty("seriesIndex").GetInt32());
        Assert.Equal(4, series.GetProperty("seriesTotal").GetInt32());
        Assert.StartsWith("Hằng tuần, ", series.GetProperty("summary").GetProperty("seriesRule").GetString(), StringComparison.Ordinal);
        Assert.Equal("Group", Invitee(series, doctorId).GetProperty("source").GetString());
        Assert.Equal("Giao ban trưởng khoa (giả lập)", Invitee(series, doctorId).GetProperty("sourceName").GetString());
        var seriesId = series.GetProperty("summary").GetProperty("seriesId").GetString()!;
        var requests = await OkAsync(HttpMethod.Get, "/api/v1/meetings/room-requests", hcqt);
        Assert.All(requests.EnumerateArray(), r => Assert.Equal(4, r.GetProperty("seriesPending").GetInt32()));
        var decided = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/series/{seriesId}/room-decision", hcqt, new { approve = true });
        Assert.Equal(4, decided.GetProperty("count").GetInt32());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/room-requests", hcqt)).GetArrayLength());

        // Buổi thứ ba trùng một cuộc họp khác: báo đúng buổi.
        var (clash, clashBody) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings", doctor, new
        {
            title = "Họp riêng (giả lập)", kind = "Invited", startsAt = At(4, 19, 8), endsAt = At(4, 19, 9), roomId,
            chairUserId = doctorId, secretaryUserId = doctorId,
        });
        Assert.Equal(HttpStatusCode.BadRequest, clash);
        Assert.Contains($"07:30–08:30 ngày 19/04/{YearOf(4)}", clashBody.GetProperty("errors").GetProperty("roomId")[0].GetString(), StringComparison.Ordinal);

        // Hủy từ buổi thứ ba trở đi.
        var mine = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={Date(4, 1)}&to={Date(4, 30)}", head);
        var third = mine.EnumerateArray().Where(m => m.GetProperty("seriesId").GetString() == seriesId)
            .OrderBy(m => m.GetProperty("startsAtUtc").GetString(), StringComparer.Ordinal).ElementAt(2).GetProperty("id").GetString()!;
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/series/{seriesId}/cancel", head, new { fromMeetingId = third, reason = "Đổi lịch giao ban (giả lập)" });
        mine = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={Date(4, 1)}&to={Date(4, 30)}", head);
        Assert.Equal(
            ["Scheduled", "Scheduled", "Cancelled", "Cancelled"],
            mine.EnumerateArray().Where(m => m.GetProperty("seriesId").GetString() == seriesId)
                .OrderBy(m => m.GetProperty("startsAtUtc").GetString(), StringComparer.Ordinal)
                .Select(m => m.GetProperty("status").GetString()));

        // Mời theo vai trò: mời thêm vai trò Tiếp đón.
        var first = mine.EnumerateArray().First(m => m.GetProperty("seriesId").GetString() == seriesId).GetProperty("id").GetString()!;
        var byRole = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{first}/invitees", head, new { roleIds = new[] { RoleId(roles, "RECEPTIONIST") } });
        Assert.Equal("Role", Invitee(byRole, receptionId).GetProperty("source").GetString());

        // Họp mở 3 chỗ (chủ trì, thư ký chiếm 2): đăng ký đến khi đủ chỗ; bỏ đăng ký thì người khác đăng ký được.
        var open = await OkAsync(HttpMethod.Post, "/api/v1/meetings", head, new
        {
            title = "Sinh hoạt khoa học (giả lập)", kind = "Open", capacity = 3, startsAt = At(5, 10, 14), endsAt = At(5, 10, 16),
            location = "Hội trường ngoài (giả lập)", chairUserId = chairId, secretaryUserId = nurseId,
        });
        var openId = open.GetProperty("summary").GetProperty("id").GetString()!;
        Assert.Equal("None", open.GetProperty("summary").GetProperty("roomStatus").GetString());
        var listed = await OkAsync(HttpMethod.Get, "/api/v1/meetings/open", reception);
        Assert.Contains(listed.EnumerateArray(), m => m.GetProperty("id").GetString() == openId);
        var preview = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{openId}", reception);
        Assert.Equal(0, preview.GetProperty("invitees").GetArrayLength());
        Assert.True(preview.GetProperty("actions").GetProperty("register").GetBoolean());
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{openId}/registration", doctor);
        var (full, fullBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{openId}/registration", reception);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, full);
        Assert.Equal("Họp đã đủ 3 chỗ.", fullBody.GetProperty("title").GetString());
        Assert.Equal("meetings.rule", fullBody.GetProperty("code").GetString());
        var (unregistered, _) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/meetings/{openId}/registration", doctor);
        Assert.Equal(HttpStatusCode.OK, unregistered);
        var registered = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{openId}/registration", reception);
        Assert.Equal("SelfRegistered", Invitee(registered, receptionId).GetProperty("source").GetString());
        Assert.True(registered.GetProperty("actions").GetProperty("unregister").GetBoolean());
    }

    /// <summary>
    /// Quyết định 95: chủ trì, thư ký, người được mời chọn được trong mọi nhân viên (cả vai trò chưa có quyền dùng phòng họp), không có
    /// tài khoản màn hình; mở ô chọn chưa gõ vẫn có danh sách. Nhân viên chưa có quyền dùng phòng họp thấy, trả lời cuộc họp mình được mời,
    /// làm thư ký thì sửa được cuộc họp, nhưng không tạo cuộc họp, không xem lịch phòng, họp mở.
    /// </summary>
    [Fact]
    public async Task Meetings_AnyStaff_CanBeChosen_And_TakePart_WithoutMeetingsUse()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (created, role) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/roles", admin, new
        {
            name = "Nhân viên chỉ nghỉ phép (giả lập)",
            permissions = new[] { "leave.request" },
        });
        Assert.True(created == HttpStatusCode.Created, role.ToString());
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var plain = await CreateUserAndLoginAsync(admin, roles, "nhanvien.thuong", role.GetProperty("code").GetString()!);
        var nurse = await Demo("dieuduong.demo");

        // Mở ô chọn (chưa gõ): có danh sách; có nhân viên mới, không có tài khoản màn hình.
        var listed = await OkAsync(HttpMethod.Get, "/api/v1/meetings/people", nurse);
        Assert.InRange(listed.GetArrayLength(), 1, 50);
        var names = (await OkAsync(HttpMethod.Get, "/api/v1/meetings/people?search=nhanvien.thuong", nurse)).EnumerateArray()
            .Select(p => p.GetProperty("userName").GetString()).ToList();
        Assert.Equal(["nhanvien.thuong"], names);
        var demo = (await OkAsync(HttpMethod.Get, "/api/v1/meetings/people?search=demo", nurse)).EnumerateArray()
            .Select(p => p.GetProperty("userName").GetString()).ToList();
        Assert.Contains("dieuduong.demo", demo);
        Assert.DoesNotContain("manhinh.demo", demo);
        Assert.Contains(
            role.GetProperty("id").GetString(),
            (await OkAsync(HttpMethod.Get, "/api/v1/meetings/roles", nurse)).EnumerateArray().Select(r => r.GetProperty("id").GetString()));

        // Tài khoản màn hình không tìm người.
        var screen = await Demo("manhinh.demo");
        var (screenPeople, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/people", screen);
        Assert.Equal(HttpStatusCode.Forbidden, screenPeople);

        // Nhân viên thường tìm được người, xem phòng (để sửa cuộc họp mình làm thư ký) nhưng không tạo cuộc họp, không xem lịch phòng, họp mở.
        var plainId = (await PersonAsync(plain, "nhanvien.thuong")).GetProperty("userId").GetString()!;
        var nurseId = (await PersonAsync(plain, "dieuduong.demo")).GetProperty("userId").GetString()!;
        await OkAsync(HttpMethod.Get, "/api/v1/meetings/rooms", plain);
        var (createForbidden, _) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/meetings", plain, new
        {
            title = "Tự tạo (giả lập)", kind = "Invited", startsAt = At(5, 4, 9), endsAt = At(5, 4, 10), location = "Hội trường (giả lập)",
            chairUserId = plainId, secretaryUserId = plainId,
        });
        Assert.Equal(HttpStatusCode.Forbidden, createForbidden);
        var (openForbidden, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/meetings/open", plain);
        Assert.Equal(HttpStatusCode.Forbidden, openForbidden);

        // Điều dưỡng tạo cuộc họp, nhân viên thường làm thư ký: thấy trong Cuộc họp của tôi, xem, sửa được.
        var meeting = await OkAsync(HttpMethod.Post, "/api/v1/meetings", nurse, new
        {
            title = "Họp tổ (giả lập)", kind = "Invited", startsAt = At(5, 4, 9), endsAt = At(5, 4, 10), location = "Hội trường (giả lập)",
            chairUserId = nurseId, secretaryUserId = plainId,
        });
        var meetingId = meeting.GetProperty("summary").GetProperty("id").GetString()!;
        var mine = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={Date(5, 1)}&to={Date(5, 31)}", plain);
        Assert.Contains(meetingId, mine.EnumerateArray().Select(m => m.GetProperty("id").GetString()));
        var seen = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{meetingId}", plain);
        Assert.True(seen.GetProperty("actions").GetProperty("edit").GetBoolean());
        Assert.True((await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", plain)).GetProperty("pendingInvitations").GetInt32() >= 0);

        // Mời nhân viên thường vào cuộc họp khác: trả lời được.
        var other = await OkAsync(HttpMethod.Post, "/api/v1/meetings", nurse, new
        {
            title = "Họp khoa (giả lập)", kind = "Invited", startsAt = At(5, 5, 9), endsAt = At(5, 5, 10), location = "Hội trường (giả lập)",
            chairUserId = nurseId, secretaryUserId = nurseId, invitees = new { userIds = new[] { plainId } },
        });
        var otherId = other.GetProperty("summary").GetProperty("id").GetString()!;
        var answered = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{otherId}/answer", plain, new { response = "Accepted" });
        Assert.Equal("Accepted", Invitee(answered, plainId).GetProperty("response").GetString());
    }

    private static string Iso(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    /// <summary>
    /// Quyết định 95: thư ký bấm Bắt đầu (chưa bấm là "Chờ bắt đầu", không ai đi trễ), Kết thúc (giờ kết thúc thành lúc bấm); người tổ
    /// chức, thư ký đổi giờ mọi lúc trước khi kết thúc, phải ghi lý do, vẫn kiểm tra trùng phòng; người được mời thấy có thay đổi.
    /// </summary>
    [Fact]
    public async Task Meetings_StartEnd_Reschedule()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = await Demo("dieuduong.demo");
        var doctor = await Demo("bacsi.demo");
        var nurseId = (await PersonAsync(nurse, "dieuduong.demo")).GetProperty("userId").GetString()!;
        var doctorId = (await PersonAsync(nurse, "bacsi.demo")).GetProperty("userId").GetString()!;
        var room = await OkAsync(HttpMethod.Post, "/api/v1/meetings/rooms", admin, new { name = "Phòng họp đổi giờ (giả lập)", capacity = 10 });
        var roomId = room.GetProperty("id").GetString()!;

        // Cuộc họp bắt đầu sau 10 phút (đã mở điểm danh): điều dưỡng là thư ký, bác sĩ được mời.
        var start = DateTimeOffset.UtcNow.AddMinutes(10);
        var meeting = await OkAsync(HttpMethod.Post, "/api/v1/meetings", nurse, new
        {
            title = "Họp bắt đầu, kết thúc (giả lập)", kind = "Invited", startsAt = Iso(start), endsAt = Iso(start.AddHours(1)), roomId,
            chairUserId = nurseId, secretaryUserId = nurseId, invitees = new { userIds = new[] { doctorId } },
        });
        var id = meeting.GetProperty("summary").GetProperty("id").GetString()!;
        Assert.True(meeting.GetProperty("actions").GetProperty("start").GetBoolean());
        Assert.False(meeting.GetProperty("actions").GetProperty("end").GetBoolean());
        Assert.True(meeting.GetProperty("actions").GetProperty("reschedule").GetBoolean());
        Assert.Equal(JsonValueKind.Null, meeting.GetProperty("progress").GetProperty("startedAtUtc").ValueKind);
        var doctorView = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{id}", doctor);
        Assert.False(doctorView.GetProperty("actions").GetProperty("start").GetBoolean());
        var (doctorStart, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/start", doctor);
        Assert.Equal(HttpStatusCode.Forbidden, doctorStart);

        // Cuộc họp khác cùng phòng ngay sau: đổi giờ chồng lên bị chặn, báo ở ô giờ bắt đầu.
        await OkAsync(HttpMethod.Post, "/api/v1/meetings", doctor, new
        {
            title = "Họp nối tiếp (giả lập)", kind = "Invited", startsAt = Iso(start.AddHours(2)), endsAt = Iso(start.AddHours(3)), roomId,
            chairUserId = doctorId, secretaryUserId = doctorId,
        });
        var (noReason, noReasonBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/reschedule", nurse, new
        {
            startsAt = Iso(start), endsAt = Iso(start.AddMinutes(90)),
        });
        Assert.Equal(HttpStatusCode.BadRequest, noReason);
        Assert.Equal("Nhập lý do đổi giờ.", noReasonBody.GetProperty("errors").GetProperty("reason")[0].GetString());
        var (clash, clashBody) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/reschedule", nurse, new
        {
            startsAt = Iso(start), endsAt = Iso(start.AddMinutes(150)), reason = "Kéo dài (giả lập)",
        });
        Assert.Equal(HttpStatusCode.BadRequest, clash);
        Assert.StartsWith("Phòng Phòng họp đổi giờ (giả lập) đã có cuộc họp", clashBody.GetProperty("errors").GetProperty("startsAt")[0].GetString(), StringComparison.Ordinal);

        // Bắt đầu: đi trễ tính từ lúc này; rồi kéo dài 30 phút có lý do, bác sĩ thấy có thay đổi và lý do.
        await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{id}", doctor);
        var started = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/start", nurse);
        Assert.NotEqual(JsonValueKind.Null, started.GetProperty("summary").GetProperty("startedAtUtc").ValueKind);
        Assert.Equal("Điều dưỡng Demo", started.GetProperty("progress").GetProperty("startedByName").GetString());
        Assert.False(started.GetProperty("actions").GetProperty("start").GetBoolean());
        Assert.True(started.GetProperty("actions").GetProperty("end").GetBoolean());
        // Màn hình mã điểm danh biết lúc bắt đầu để ghi giờ tính đi trễ.
        Assert.NotEqual(
            JsonValueKind.Null,
            (await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{id}/checkin-code", nurse)).GetProperty("startedAtUtc").ValueKind);
        var (again, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/start", nurse);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again);
        var extended = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/reschedule", nurse, new
        {
            startsAt = Iso(start), endsAt = Iso(start.AddMinutes(90)), reason = "Kéo dài thảo luận (giả lập)",
        });
        Assert.Equal("Kéo dài thảo luận (giả lập)", extended.GetProperty("progress").GetProperty("rescheduleNote").GetString());
        var seen = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={DateOnly.FromDateTime(start.AddHours(7).UtcDateTime):yyyy-MM-dd}&to={DateOnly.FromDateTime(start.AddHours(8).UtcDateTime):yyyy-MM-dd}", doctor);
        Assert.True(seen.EnumerateArray().Single(m => m.GetProperty("id").GetString() == id).GetProperty("changed").GetBoolean());
        Assert.Equal("Kéo dài thảo luận (giả lập)", (await OkAsync(HttpMethod.Get, $"/api/v1/meetings/{id}", doctor)).GetProperty("progress").GetProperty("rescheduleNote").GetString());

        // Kết thúc: giờ kết thúc là lúc bấm, điểm danh đóng, không đổi giờ được nữa; chốt điểm danh được ngay.
        var ended = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/end", nurse);
        Assert.True(ended.GetProperty("summary").GetProperty("ended").GetBoolean());
        Assert.True(DateTimeOffset.Parse(ended.GetProperty("summary").GetProperty("endsAtUtc").GetString()!, CultureInfo.InvariantCulture) <= DateTimeOffset.UtcNow);
        Assert.False(ended.GetProperty("checkIn").GetProperty("open").GetBoolean());
        Assert.True(ended.GetProperty("actions").GetProperty("lockAttendance").GetBoolean());
        Assert.False(ended.GetProperty("actions").GetProperty("reschedule").GetBoolean());
        var (late, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/meetings/{id}/reschedule", nurse, new
        {
            startsAt = Iso(start), endsAt = Iso(start.AddHours(2)), reason = "Muộn (giả lập)",
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, late);
    }
}
