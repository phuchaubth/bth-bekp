using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Sau họp (quyết định 85c) trên SQL Server thật, cả pipeline: chốt, mở lại điểm danh; in danh sách dự họp (PDF có cột ký tên), xuất Excel;
/// biên bản (thư ký ghi, chủ trì duyệt, trả lại, mở lại; người dự chỉ xem bản đã duyệt); file đính kèm tải theo từng phần (kiểm tra chữ ký
/// đầu file, lưu mã hóa); giao việc cho người trong và ngoài cuộc họp (họp kín: người ngoài chỉ thấy "Họp kín"), tiến độ, báo xong, trả
/// lại, xác nhận, hủy; số trên menu. Cuộc họp tạo cho 30 phút sau rồi lùi giờ trong CSDL để "đã diễn ra". Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MeetingAfterApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int ChunkBytes = 768 * 1024;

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

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Iso(DateTimeOffset value) =>
        value.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private async Task<string> Demo(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        return (status, json.ValueKind == JsonValueKind.Undefined ? string.Empty : json.ToString());
    }

    private async Task AssertFailsAsync(HttpStatusCode expected, string contains, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, text) = await SendAsync(method, path, token, body);
        Assert.True(status == expected, $"{method} {path}: {(int)status} {text}");
        Assert.Contains(contains, text, StringComparison.Ordinal);
    }

    private async Task<(HttpStatusCode Status, string? ContentType, string? FileName, byte[] Content)> GetFileAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        var disposition = response.Content.Headers.ContentDisposition;
        return (
            response.StatusCode,
            response.Content.Headers.ContentType?.MediaType,
            disposition?.FileNameStar ?? disposition?.FileName?.Trim('"'),
            await response.Content.ReadAsByteArrayAsync());
    }

    private async Task<string> PersonIdAsync(string token, string userName)
    {
        var people = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/people?search={userName}", token);
        return people.EnumerateArray().Single(p => p.GetProperty("userName").GetString() == userName).GetProperty("userId").GetString()!;
    }

    private static JsonElement Invitee(JsonElement meeting, string userId) =>
        meeting.GetProperty("invitees").EnumerateArray().Single(i => i.GetProperty("userId").GetString() == userId);

    private static bool Action(JsonElement meeting, string name) => meeting.GetProperty("actions").GetProperty(name).GetBoolean();

    /// <summary>Dòng của cuộc họp trong "Cuộc họp của tôi" (hôm qua đến ngày mai theo giờ Việt Nam).</summary>
    private async Task<JsonElement> MineItemAsync(string token, string meetingId) =>
        (await OkAsync(HttpMethod.Get, $"/api/v1/meetings/mine?from={Day(Today.AddDays(-1))}&to={Day(Today.AddDays(1))}", token))
            .EnumerateArray().Single(m => m.GetProperty("id").GetString() == meetingId);

    private async Task<string> CreateMeetingAsync(
        string organizer, string title, string chairId, string secretaryId, string[] invitees, bool confidential)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(30);
        var created = await OkAsync(HttpMethod.Post, "/api/v1/meetings", organizer, new
        {
            title,
            kind = "Invited",
            isConfidential = confidential,
            startsAt = Iso(start),
            endsAt = Iso(start.AddHours(1)),
            location = "Phòng giao ban (giả lập)",
            chairUserId = chairId,
            secretaryUserId = secretaryId,
            invitees = new { userIds = invitees },
        });
        return created.GetProperty("summary").GetProperty("id").GetString()!;
    }

    /// <summary>Dời giờ họp trong CSDL (cuộc họp "đã diễn ra" mà không phải chờ).</summary>
    private async Task ShiftAsync(string meetingId, TimeSpan by)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE dbo.Meetings SET StartsAtUtc = DATEADD(MINUTE, @minutes, StartsAtUtc), EndsAtUtc = DATEADD(MINUTE, @minutes, EndsAtUtc) WHERE Id = @id",
            connection);
        command.Parameters.AddWithValue("@minutes", (int)by.TotalMinutes);
        command.Parameters.AddWithValue("@id", Guid.Parse(meetingId));
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private async Task<T> ScalarAsync<T>(string sqlText, Guid id)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        command.Parameters.AddWithValue("@id", id);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Tải file theo từng phần như giao diện: bắt đầu, gửi từng phần (Base64), hoàn tất.</summary>
    private async Task<JsonElement> UploadAsync(string token, string meetingId, string fileName, byte[] content, string? taskId = null)
    {
        var started = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/uploads", token, new { fileName, size = content.Length, taskId });
        var uploadId = started.GetProperty("uploadId").GetString()!;
        var chunk = started.GetProperty("chunkBytes").GetInt32();
        for (var i = 0; i < started.GetProperty("chunkCount").GetInt32(); i++)
        {
            var part = content.AsSpan(i * chunk, Math.Min(chunk, content.Length - (i * chunk))).ToArray();
            await OkAsync(HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/{i}", token, new { content = Convert.ToBase64String(part) });
        }

        return await OkAsync(HttpMethod.Post, $"/api/v1/meetings/uploads/{uploadId}/complete", token);
    }

    /// <summary>File PDF giả lập đúng chữ ký đầu file, kích thước tùy ý.</summary>
    private static byte[] FakePdf(int size)
    {
        var content = new byte[size];
        for (var i = 0; i < size; i++)
        {
            content[i] = (byte)('a' + (i % 26));
        }

        "%PDF-1.7\n"u8.CopyTo(content);
        return content;
    }

    /// <summary>Toàn bộ chữ trong các phần XML của file xlsx.</summary>
    private static string XlsxText(byte[] xlsx)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        var text = new StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            text.Append(reader.ReadToEnd());
        }

        return text.ToString();
    }

    [Fact]
    public async Task AttendanceLock_Exports_Minutes_Files_ByRole()
    {
        var secretary = await Demo("truongkhoa.demo");
        var chair = await Demo("bacsi.demo");
        var nurse = await Demo("dieuduong.demo");
        var outsider = await Demo("qlcl.demo");
        var lab = await Demo("hsh.demo");
        var secretaryId = await PersonIdAsync(secretary, "truongkhoa.demo");
        var chairId = await PersonIdAsync(secretary, "bacsi.demo");
        var nurseId = await PersonIdAsync(secretary, "dieuduong.demo");
        var receptionId = await PersonIdAsync(secretary, "tiepdon.demo");
        var labId = await PersonIdAsync(secretary, "hsh.demo");
        var meetingId = await CreateMeetingAsync(
            secretary, "Giao ban sau họp (giả lập)", chairId, secretaryId, [nurseId, receptionId, labId], confidential: false);
        var path = $"/api/v1/meetings/{meetingId}";
        await OkAsync(HttpMethod.Post, $"{path}/answer", lab, new { response = "Declined", note = "Trực cấp cứu (giả lập)" });

        // Chưa đến giờ họp: chưa ghi biên bản, chưa chốt; danh sách in trước để lấy chữ ký (người tổ chức, chủ trì, thư ký).
        var before = await OkAsync(HttpMethod.Get, path, secretary);
        Assert.False(Action(before, "writeMinutes"));
        Assert.False(Action(before, "lockAttendance"));
        Assert.False(Action(before, "assignTasks"));
        Assert.True(Action(before, "exportAttendance"));
        Assert.Equal(JsonValueKind.Null, before.GetProperty("minutes").ValueKind);
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Chưa đến giờ họp: ghi biên bản từ giờ bắt đầu cuộc họp.",
            HttpMethod.Put, $"{path}/minutes", secretary, new { body = "Nội dung (giả lập)", conclusion = "Kết luận (giả lập)" });
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Cuộc họp chưa kết thúc: chốt điểm danh sau giờ kết thúc.",
            HttpMethod.Post, $"{path}/attendance/lock", secretary);
        var signSheet = await GetFileAsync($"{path}/attendance/pdf", chair);
        Assert.Equal(HttpStatusCode.OK, signSheet.Status);
        Assert.Equal("application/pdf", signSheet.ContentType);
        Assert.StartsWith("danh-sach-du-hop-", signSheet.FileName, StringComparison.Ordinal);
        Assert.Equal("%PDF"u8.ToArray(), signSheet.Content[..4]);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetFileAsync($"{path}/attendance/pdf", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetFileAsync($"{path}/attendance/excel", nurse)).Status);

        // Cuộc họp đã diễn ra (bắt đầu 2 giờ trước, kết thúc 1 giờ trước); thư ký ghi điều dưỡng có mặt.
        await ShiftAsync(meetingId, TimeSpan.FromMinutes(-150));
        var held = await OkAsync(HttpMethod.Get, path, secretary);
        var startsAt = held.GetProperty("summary").GetProperty("startsAtUtc").GetDateTimeOffset();
        Assert.True(Action(held, "lockAttendance"));
        Assert.True(Action(held, "writeMinutes"));
        // Chưa cấu hình ký số (mặc định): gửi duyệt, duyệt không hỏi serial, PIN.
        Assert.False(Action(held, "minutesSigning"));
        Assert.True(Action(held, "assignTasks"));
        Assert.False(Action(held, "reopenAttendance"));
        var nurseRow = Invitee(held, nurseId).GetProperty("id").GetString()!;
        await OkAsync(HttpMethod.Put, $"{path}/invitees/{nurseRow}/attendance", secretary, new
        {
            attendance = "Present", arrivedAt = Iso(startsAt.AddMinutes(3)), note = (string?)null,
        });
        var chairView = await OkAsync(HttpMethod.Get, path, chair);
        Assert.False(Action(chairView, "lockAttendance"));
        Assert.True(Action(chairView, "exportAttendance"));
        var nurseView = await OkAsync(HttpMethod.Get, path, nurse);
        Assert.False(Action(nurseView, "lockAttendance"));
        Assert.False(Action(nurseView, "exportAttendance"));
        Assert.False(Action(nurseView, "writeMinutes"));
        Assert.False(Action(nurseView, "assignTasks"));

        // Chốt: người tổ chức, thư ký (số nhắc "chưa chốt điểm danh" trên menu); người chưa điểm danh thành vắng ("Không điểm danh").
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", secretary)).GetProperty("attendanceToLock").GetInt32());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", chair)).GetProperty("attendanceToLock").GetInt32());
        var listed = await MineItemAsync(secretary, meetingId);
        Assert.False(listed.GetProperty("attendanceLocked").GetBoolean());
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("minutesStatus").ValueKind);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.", HttpMethod.Post, $"{path}/attendance/lock", chair);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.", HttpMethod.Post, $"{path}/attendance/lock", nurse);
        var locked = await OkAsync(HttpMethod.Post, $"{path}/attendance/lock", secretary);
        Assert.True(locked.GetProperty("checkIn").GetProperty("locked").GetBoolean());
        Assert.Equal("Trưởng khoa Demo", locked.GetProperty("checkIn").GetProperty("lockedByName").GetString());
        Assert.False(Action(locked, "lockAttendance"));
        Assert.False(Action(locked, "markAttendance"));
        Assert.True(Action(locked, "reopenAttendance"));
        var reception = Invitee(locked, receptionId).GetProperty("attendance");
        Assert.Equal("Absent", reception.GetProperty("status").GetString());
        Assert.Equal("Không điểm danh", reception.GetProperty("note").GetString());
        Assert.Equal("Present", Invitee(locked, nurseId).GetProperty("attendance").GetProperty("status").GetString());
        Assert.Equal("Đã báo vắng: Trực cấp cứu (giả lập)", Invitee(locked, labId).GetProperty("attendance").GetProperty("note").GetString());

        // Số người như danh sách dự họp: tổng là mọi người có tên, kể cả người đã báo vắng (có mặt + vắng = tổng sau khi chốt).
        var tally = locked.GetProperty("checkIn");
        Assert.Equal(5, tally.GetProperty("expected").GetInt32());
        Assert.Equal(1, tally.GetProperty("present").GetInt32());
        Assert.Equal(4, tally.GetProperty("absent").GetInt32());
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Điểm danh đã chốt",
            HttpMethod.Put, $"{path}/invitees/{Invitee(locked, receptionId).GetProperty("id").GetString()}/attendance", secretary,
            new { attendance = "Present", arrivedAt = Iso(startsAt.AddMinutes(5)), note = (string?)null });
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", secretary)).GetProperty("attendanceToLock").GetInt32());
        Assert.True((await MineItemAsync(secretary, meetingId)).GetProperty("attendanceLocked").GetBoolean());
        Assert.True((await MineItemAsync(nurse, meetingId)).GetProperty("attendanceLocked").GetBoolean());

        // Mở lại phải có lý do (chủ trì cũng mở được); người dự không thấy lý do mở lại.
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"{path}/attendance/reopen", chair, new { note = " " });
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.", HttpMethod.Post, $"{path}/attendance/reopen", nurse, new { note = "Lý do (giả lập)" });
        var reopened = await OkAsync(HttpMethod.Post, $"{path}/attendance/reopen", chair, new { note = "Ghi sót người có mặt (giả lập)" });
        Assert.False(reopened.GetProperty("checkIn").GetProperty("locked").GetBoolean());
        Assert.Equal("Ghi sót người có mặt (giả lập)", reopened.GetProperty("checkIn").GetProperty("reopenNote").GetString());
        Assert.Equal("Bác sĩ Demo", reopened.GetProperty("checkIn").GetProperty("reopenedByName").GetString());
        Assert.Equal(JsonValueKind.Null, (await OkAsync(HttpMethod.Get, path, nurse)).GetProperty("checkIn").GetProperty("reopenNote").ValueKind);
        await OkAsync(HttpMethod.Post, $"{path}/attendance/lock", secretary);

        // Excel danh sách dự họp: thông tin cuộc họp, từng người, cách điểm danh, ghi chú.
        var excel = await GetFileAsync($"{path}/attendance/excel", secretary);
        Assert.Equal(HttpStatusCode.OK, excel.Status);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.ContentType);
        Assert.EndsWith(".xlsx", excel.FileName, StringComparison.Ordinal);
        var sheet = XlsxText(excel.Content);
        foreach (var expected in new[]
        {
            "Giao ban sau họp (giả lập)", "Phòng giao ban (giả lập)", "Điều dưỡng Demo", "Tiếp đón Demo", "Có mặt", "Vắng",
            "Không điểm danh", "Thư ký ghi", "Đã chốt điểm danh lúc", "Cách điểm danh",
        })
        {
            Assert.Contains(expected, sheet, StringComparison.Ordinal);
        }

        // Cột "Mời theo" ghi riêng Chủ trì, Thư ký (hai người khác nhau), không gộp "Chủ trì, thư ký".
        Assert.DoesNotContain("Chủ trì, thư ký", sheet, StringComparison.Ordinal);

        // Biên bản: người dự không ghi được; thư ký lưu nháp (chủ trì xem được, người dự chưa thấy).
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.", HttpMethod.Put, $"{path}/minutes", nurse, new { body = "x", conclusion = "y" });
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.", HttpMethod.Put, $"{path}/minutes", chair, new { body = "x", conclusion = "y" });
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "Cuộc họp chưa có biên bản.", HttpMethod.Post, $"{path}/minutes/submit", secretary);
        var draft = await OkAsync(HttpMethod.Put, $"{path}/minutes", secretary, new { body = "1. Báo cáo tháng (giả lập)\n2. Thảo luận (giả lập)", conclusion = " " });
        Assert.Equal("Draft", draft.GetProperty("minutes").GetProperty("status").GetString());
        Assert.Equal("Trưởng khoa Demo", draft.GetProperty("minutes").GetProperty("writtenByName").GetString());
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("minutes").GetProperty("conclusion").ValueKind);
        Assert.Equal("1. Báo cáo tháng (giả lập)\n2. Thảo luận (giả lập)", (await OkAsync(HttpMethod.Get, path, chair)).GetProperty("minutes").GetProperty("body").GetString());
        nurseView = await OkAsync(HttpMethod.Get, path, nurse);
        Assert.Equal(JsonValueKind.Null, nurseView.GetProperty("minutes").ValueKind);
        Assert.False(Action(nurseView, "printMinutes"));
        Assert.Equal(HttpStatusCode.NotFound, (await GetFileAsync($"{path}/minutes/pdf", nurse)).Status);
        var draftPdf = await GetFileAsync($"{path}/minutes/pdf", chair);
        Assert.Equal(HttpStatusCode.OK, draftPdf.Status);
        Assert.StartsWith("bien-ban-hop-", draftPdf.FileName, StringComparison.Ordinal);

        // File kèm biên bản: 1,5 MB tải 2 phần; sai phần, chưa đủ phần, sai loại đều bị chặn; nội dung lưu mã hóa.
        var original = FakePdf(ChunkBytes + 700_000);
        var started = await OkAsync(HttpMethod.Post, $"{path}/uploads", secretary, new { fileName = "To-trinh (giả lập).pdf", size = original.Length });
        Assert.Equal(ChunkBytes, started.GetProperty("chunkBytes").GetInt32());
        Assert.Equal(2, started.GetProperty("chunkCount").GetInt32());
        var uploadId = started.GetProperty("uploadId").GetString()!;
        await AssertFailsAsync(
            HttpStatusCode.NotFound, "Không tìm thấy lượt tải file",
            HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/0", nurse, new { content = Convert.ToBase64String(original[..ChunkBytes]) });
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Phần file không đúng kích thước",
            HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/0", secretary, new { content = Convert.ToBase64String(original[..1000]) });
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Phần file không hợp lệ",
            HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/0", secretary, new { content = "không phải base64" });
        await OkAsync(HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/0", secretary, new { content = Convert.ToBase64String(original[..ChunkBytes]) });
        await OkAsync(HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/0", secretary, new { content = Convert.ToBase64String(original[..ChunkBytes]) });
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "File chưa tải đủ", HttpMethod.Post, $"/api/v1/meetings/uploads/{uploadId}/complete", secretary);
        await OkAsync(HttpMethod.Put, $"/api/v1/meetings/uploads/{uploadId}/chunks/1", secretary, new { content = Convert.ToBase64String(original[ChunkBytes..]) });
        var file = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/uploads/{uploadId}/complete", secretary);
        var fileId = file.GetProperty("id").GetString()!;
        Assert.Equal("To-trinh (giả lập).pdf", file.GetProperty("fileName").GetString());
        Assert.Equal("application/pdf", file.GetProperty("contentType").GetString());
        Assert.Equal(original.Length, file.GetProperty("sizeBytes").GetInt64());
        Assert.True(file.GetProperty("canDelete").GetBoolean());
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.MeetingUploads WHERE Id = @id", Guid.Parse(uploadId)));
        var storageKey = await ScalarAsync<string>("SELECT StorageKey FROM dbo.MeetingFiles WHERE Id = @id", Guid.Parse(fileId));
        var stored = await File.ReadAllBytesAsync(Path.Combine(_factory.DocumentsPath, storageKey));
        Assert.NotEqual("%PDF"u8.ToArray(), stored[..4]);
        Assert.Equal(-1, stored.AsSpan().IndexOf("abcdefghijklmnopqrstuvwxyz"u8));
        var downloaded = await GetFileAsync($"/api/v1/meetings/files/{fileId}", secretary);
        Assert.Equal(HttpStatusCode.OK, downloaded.Status);
        Assert.Equal("To-trinh (giả lập).pdf", downloaded.FileName);
        Assert.Equal(original, downloaded.Content);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetFileAsync($"/api/v1/meetings/files/{fileId}", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetFileAsync($"/api/v1/meetings/files/{fileId}", outsider)).Status);

        // Chủ trì xem, tải được file của biên bản nháp nhưng không bỏ được (người tổ chức, thư ký mới bỏ được).
        var chairFile = Assert.Single((await OkAsync(HttpMethod.Get, path, chair)).GetProperty("files").EnumerateArray());
        Assert.False(chairFile.GetProperty("canDelete").GetBoolean());
        Assert.Equal(original, (await GetFileAsync($"/api/v1/meetings/files/{fileId}", chair)).Content);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.file_delete_forbidden", HttpMethod.Delete, $"/api/v1/meetings/files/{fileId}", chair);

        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "fileName", HttpMethod.Post, $"{path}/uploads", secretary, new { fileName = "chay-ngay.exe", size = 100 });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "File tối đa 10 MB.", HttpMethod.Post, $"{path}/uploads", secretary, new { fileName = "lon.pdf", size = (10 * 1024 * 1024) + 1 });
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "meetings.", HttpMethod.Post, $"{path}/uploads", nurse, new { fileName = "a.pdf", size = 100 });
        var fake = await OkAsync(HttpMethod.Post, $"{path}/uploads", secretary, new { fileName = "gia-mao.pdf", size = 64 });
        var fakeId = fake.GetProperty("uploadId").GetString()!;
        var notPdf = new byte[64];
        "MZ"u8.CopyTo(notPdf);
        await OkAsync(HttpMethod.Put, $"/api/v1/meetings/uploads/{fakeId}/chunks/0", secretary, new { content = Convert.ToBase64String(notPdf) });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "Nội dung không đúng loại file", HttpMethod.Post, $"/api/v1/meetings/uploads/{fakeId}/complete", secretary);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.MeetingUploads WHERE Id = @id", Guid.Parse(fakeId)));

        // Gửi duyệt: phải có kết luận; khi chờ duyệt thư ký không sửa, không thêm file; chỉ chủ trì duyệt, trả lại (có lý do).
        await AssertFailsAsync(HttpStatusCode.BadRequest, "conclusion", HttpMethod.Post, $"{path}/minutes/submit", secretary);
        await OkAsync(HttpMethod.Put, $"{path}/minutes", secretary, new { body = "1. Báo cáo tháng (giả lập)", conclusion = "Thống nhất kế hoạch (giả lập)" });
        var submitted = await OkAsync(HttpMethod.Post, $"{path}/minutes/submit", secretary);
        Assert.Equal("Submitted", submitted.GetProperty("minutes").GetProperty("status").GetString());
        Assert.False(Action(submitted, "writeMinutes"));
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", chair)).GetProperty("minutesToApprove").GetInt32());
        Assert.Equal("Submitted", (await MineItemAsync(chair, meetingId)).GetProperty("minutesStatus").GetString());
        Assert.Equal(JsonValueKind.Null, (await MineItemAsync(nurse, meetingId)).GetProperty("minutesStatus").ValueKind);
        Assert.True(Action(await OkAsync(HttpMethod.Get, path, chair), "decideMinutes"));
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "Biên bản đang chờ chủ trì duyệt", HttpMethod.Put, $"{path}/minutes", secretary, new { body = "x", conclusion = "y" });
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "Biên bản đang chờ chủ trì duyệt", HttpMethod.Post, $"{path}/uploads", secretary, new { fileName = "b.pdf", size = 100 });
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_chair", HttpMethod.Post, $"{path}/minutes/approve", secretary);
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"{path}/minutes/return", chair, new { note = "" });
        var returned = await OkAsync(HttpMethod.Post, $"{path}/minutes/return", chair, new { note = "Bổ sung ý kiến (giả lập)" });
        Assert.Equal("Draft", returned.GetProperty("minutes").GetProperty("status").GetString());
        Assert.Equal("Bổ sung ý kiến (giả lập)", returned.GetProperty("minutes").GetProperty("returnNote").GetString());
        await OkAsync(HttpMethod.Post, $"{path}/minutes/submit", secretary);
        var approved = await OkAsync(HttpMethod.Post, $"{path}/minutes/approve", chair);
        Assert.Equal("Approved", approved.GetProperty("minutes").GetProperty("status").GetString());
        Assert.Equal("Bác sĩ Demo", approved.GetProperty("minutes").GetProperty("approvedByName").GetString());
        Assert.True(Action(approved, "reopenMinutes"));
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", chair)).GetProperty("minutesToApprove").GetInt32());
        Assert.Equal("Approved", (await MineItemAsync(nurse, meetingId)).GetProperty("minutesStatus").GetString());

        // Đã duyệt: người dự xem, in biên bản, tải file kèm; không ai bỏ file được; người ngoài cuộc họp không xem được.
        nurseView = await OkAsync(HttpMethod.Get, path, nurse);
        Assert.Equal("Approved", nurseView.GetProperty("minutes").GetProperty("status").GetString());
        Assert.True(Action(nurseView, "printMinutes"));
        var attached = Assert.Single(nurseView.GetProperty("files").EnumerateArray());
        Assert.False(attached.GetProperty("canDelete").GetBoolean());
        var nursePdf = await GetFileAsync($"{path}/minutes/pdf", nurse);
        Assert.Equal(HttpStatusCode.OK, nursePdf.Status);
        Assert.Equal("%PDF"u8.ToArray(), nursePdf.Content[..4]);
        Assert.Equal(original, (await GetFileAsync($"/api/v1/meetings/files/{fileId}", nurse)).Content);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetFileAsync($"/api/v1/meetings/files/{fileId}", outsider)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await GetFileAsync($"{path}/minutes/pdf", outsider)).Status);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.file_delete_forbidden", HttpMethod.Delete, $"/api/v1/meetings/files/{fileId}", secretary);

        // Chủ trì mở lại (có lý do): biên bản về nháp, người dự không thấy nữa; thư ký bỏ được file.
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_chair", HttpMethod.Post, $"{path}/minutes/reopen", secretary, new { note = "x" });
        var reopenedMinutes = await OkAsync(HttpMethod.Post, $"{path}/minutes/reopen", chair, new { note = "Sửa tên người dự (giả lập)" });
        Assert.Equal("Draft", reopenedMinutes.GetProperty("minutes").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, reopenedMinutes.GetProperty("minutes").GetProperty("approvedByName").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await OkAsync(HttpMethod.Get, path, nurse)).GetProperty("minutes").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await MineItemAsync(nurse, meetingId)).GetProperty("minutesStatus").ValueKind);
        Assert.Equal("Draft", (await MineItemAsync(secretary, meetingId)).GetProperty("minutesStatus").GetString());
        var (deleted, _) = await SendAsync(HttpMethod.Delete, $"/api/v1/meetings/files/{fileId}", secretary);
        Assert.Equal(HttpStatusCode.NoContent, deleted);
        Assert.Equal(JsonValueKind.Array, (await OkAsync(HttpMethod.Get, path, secretary)).GetProperty("files").ValueKind);
        Assert.Empty((await OkAsync(HttpMethod.Get, path, secretary)).GetProperty("files").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await GetFileAsync($"/api/v1/meetings/files/{fileId}", secretary)).Status);
    }

    [Fact]
    public async Task Tasks_AssignToInsideAndOutside_ProgressReportReturnConfirmCancel_Counts()
    {
        var secretary = await Demo("truongkhoa.demo");
        var chair = await Demo("bacsi.demo");
        var nurse = await Demo("dieuduong.demo");
        var reception = await Demo("tiepdon.demo");
        var outsider = await Demo("qlcl.demo");
        var secretaryId = await PersonIdAsync(secretary, "truongkhoa.demo");
        var chairId = await PersonIdAsync(secretary, "bacsi.demo");
        var nurseId = await PersonIdAsync(secretary, "dieuduong.demo");
        var receptionId = await PersonIdAsync(secretary, "tiepdon.demo");
        var meetingId = await CreateMeetingAsync(
            secretary, "Họp hội đồng giao việc (giả lập)", chairId, secretaryId, [nurseId], confidential: true);
        var path = $"/api/v1/meetings/{meetingId}";
        var due = Day(Today.AddDays(5));
        var assign = new { title = "Rà soát quy trình bàn giao (giả lập)", detail = "Báo cáo bằng văn bản (giả lập)", assigneeUserIds = new[] { nurseId, receptionId }, dueDate = due };

        // Chưa đến giờ họp: chưa giao việc được.
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Chưa đến giờ họp: giao việc từ giờ bắt đầu cuộc họp.", HttpMethod.Post, $"{path}/tasks", secretary, assign);
        await ShiftAsync(meetingId, TimeSpan.FromMinutes(-40));

        // Người dự không giao việc; kiểm tra người nhận, hạn.
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_overseer", HttpMethod.Post, $"{path}/tasks", nurse, assign);
        await AssertFailsAsync(HttpStatusCode.BadRequest, "assigneeUserIds", HttpMethod.Post, $"{path}/tasks", secretary, assign with { assigneeUserIds = Array.Empty<string>() });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "Người thực hiện phải là nhân viên", HttpMethod.Post, $"{path}/tasks", secretary,
            assign with { assigneeUserIds = new[] { Guid.NewGuid().ToString() } });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "Hạn hoàn thành không được trước hôm nay.", HttpMethod.Post, $"{path}/tasks", secretary,
            assign with { dueDate = Day(Today.AddDays(-1)) });
        await AssertFailsAsync(HttpStatusCode.BadRequest, "title", HttpMethod.Post, $"{path}/tasks", secretary, assign with { title = " " });

        // Chủ trì giao cho điều dưỡng (trong cuộc họp) và tiếp đón (ngoài cuộc họp): mỗi người một việc.
        var created = await OkAsync(HttpMethod.Post, $"{path}/tasks", chair, assign);
        Assert.Equal(2, created.GetArrayLength());
        var receptionTask = created.EnumerateArray().Single(t => t.GetProperty("assigneeUserId").GetString() == receptionId);
        var nurseTask = created.EnumerateArray().Single(t => t.GetProperty("assigneeUserId").GetString() == nurseId);
        var receptionTaskId = receptionTask.GetProperty("id").GetString()!;
        var nurseTaskId = nurseTask.GetProperty("id").GetString()!;
        Assert.Equal("Assigned", receptionTask.GetProperty("status").GetString());
        Assert.Equal("Bác sĩ Demo", receptionTask.GetProperty("assignedByName").GetString());
        Assert.Equal(due, receptionTask.GetProperty("dueDate").GetString());
        Assert.True(receptionTask.GetProperty("unseen").GetBoolean());

        // Người nhận ngoài cuộc họp kín: thấy việc của mình, tên cuộc họp là "Họp kín"; không mở được cuộc họp, việc của người khác.
        var receptionCounts = await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", reception);
        Assert.Equal(1, receptionCounts.GetProperty("tasksToDo").GetInt32());
        var mine = Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/meetings/tasks?assigned=false", reception)).EnumerateArray());
        Assert.Equal(receptionTaskId, mine.GetProperty("id").GetString());
        Assert.Equal("Họp kín", mine.GetProperty("meetingTitle").GetString());
        Assert.True(mine.GetProperty("meetingHidden").GetBoolean());
        Assert.True(mine.GetProperty("actions").GetProperty("progress").GetBoolean());
        Assert.False(mine.GetProperty("actions").GetProperty("confirm").GetBoolean());
        Assert.NotEqual(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, path, reception)).Status);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.task_forbidden", HttpMethod.Get, $"/api/v1/meetings/tasks/{nurseTaskId}", reception);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.task_forbidden", HttpMethod.Get, $"/api/v1/meetings/tasks/{receptionTaskId}", outsider);

        // Mở việc: hết "việc mới"; hạn còn 5 ngày nên không còn cần chú ý.
        var seen = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/seen", reception);
        Assert.False(seen.GetProperty("unseen").GetBoolean());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", reception)).GetProperty("tasksToDo").GetInt32());
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_assignee", HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/seen", secretary);

        // Tiến độ, file của việc (người nhận tải lên, người giao và người trong cuộc họp tải về), báo xong.
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/progress", reception, new { note = "" });
        var progress = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/progress", reception, new { note = "Đã rà 3/5 quy trình (giả lập)" });
        Assert.Equal("InProgress", progress.GetProperty("status").GetString());
        Assert.Equal("Đã rà 3/5 quy trình (giả lập)", progress.GetProperty("lastNote").GetString());
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_task_lead", HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/confirm", reception, new { note = (string?)null });
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_assignee", HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/report", nurse, new { note = "x" });
        var report = TestPngBytes();
        var taskFile = await UploadAsync(reception, meetingId, "ket-qua.png", report, receptionTaskId);
        Assert.Equal(receptionTaskId, taskFile.GetProperty("taskId").GetString());
        Assert.Equal("image/png", taskFile.GetProperty("contentType").GetString());
        var taskFileId = taskFile.GetProperty("id").GetString()!;
        Assert.Equal(report, (await GetFileAsync($"/api/v1/meetings/files/{taskFileId}", secretary)).Content);
        Assert.Equal(report, (await GetFileAsync($"/api/v1/meetings/files/{taskFileId}", nurse)).Content);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetFileAsync($"/api/v1/meetings/files/{taskFileId}", outsider)).Status);
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "meetings.task_upload_forbidden", HttpMethod.Post, $"{path}/uploads", nurse,
            new { fileName = "a.png", size = 100, taskId = receptionTaskId });

        var reported = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/report", reception, new { note = "Đã rà xong (giả lập)" });
        Assert.Equal("Reported", reported.GetProperty("status").GetString());
        Assert.False(reported.GetProperty("actions").GetProperty("report").GetBoolean());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", secretary)).GetProperty("tasksToConfirm").GetInt32());
        var led = await OkAsync(HttpMethod.Get, "/api/v1/meetings/tasks?assigned=true", secretary);
        Assert.Equal(2, led.EnumerateArray().Count(t => t.GetProperty("meetingId").GetString() == meetingId));
        Assert.Equal("Họp hội đồng giao việc (giả lập)", led.EnumerateArray().First(t => t.GetProperty("meetingId").GetString() == meetingId).GetProperty("meetingTitle").GetString());

        // Trả lại (có lý do) rồi báo lại; chủ trì xác nhận hoàn thành; việc xong thì khóa.
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/return", secretary, new { note = " " });
        var back = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/return", secretary, new { note = "Thiếu biên bản kiểm tra (giả lập)" });
        Assert.Equal("InProgress", back.GetProperty("status").GetString());
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/report", reception, new { note = "Đã bổ sung (giả lập)" });
        var done = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/confirm", chair, new { note = (string?)null });
        Assert.Equal("Done", done.GetProperty("status").GetString());
        Assert.Equal("Bác sĩ Demo", done.GetProperty("confirmedByName").GetString());
        Assert.Equal(
            new[] { "Assigned", "Progress", "Reported", "Returned", "Reported", "Confirmed" },
            done.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("kind").GetString()!).ToArray());
        Assert.False(Assert.Single(done.GetProperty("files").EnumerateArray()).GetProperty("canDelete").GetBoolean());
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "Việc đã xong hoặc đã hủy", HttpMethod.Post, $"/api/v1/meetings/tasks/{receptionTaskId}/progress", reception, new { note = "x" });
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Việc đã hoàn thành, không đính kèm file được.", HttpMethod.Post, $"{path}/uploads", reception,
            new { fileName = "a.png", size = 100, taskId = receptionTaskId });
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.file_delete_forbidden", HttpMethod.Delete, $"/api/v1/meetings/files/{taskFileId}", reception);
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", secretary)).GetProperty("tasksToConfirm").GetInt32());

        // Người giao sửa hạn (ghi lịch sử), hủy việc (có lý do); người dự thấy các việc của cuộc họp.
        var edited = await OkAsync(HttpMethod.Put, $"/api/v1/meetings/tasks/{nurseTaskId}", secretary, new
        {
            title = "Rà soát quy trình bàn giao ca (giả lập)", detail = (string?)null, dueDate = Day(Today.AddDays(1)),
        });
        Assert.True(edited.GetProperty("dueSoon").GetBoolean());
        Assert.Equal(
            $"Đổi hạn từ {Today.AddDays(5):dd/MM/yyyy} sang {Today.AddDays(1):dd/MM/yyyy}",
            edited.GetProperty("events").EnumerateArray().Last().GetProperty("note").GetString());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", nurse)).GetProperty("tasksToDo").GetInt32());
        await AssertFailsAsync(HttpStatusCode.Forbidden, "meetings.not_task_lead", HttpMethod.Put, $"/api/v1/meetings/tasks/{nurseTaskId}", nurse, new { title = "x", dueDate = due });
        var nurseView = await OkAsync(HttpMethod.Get, path, nurse);
        Assert.Equal(2, nurseView.GetProperty("tasks").GetArrayLength());
        Assert.False(Action(nurseView, "assignTasks"));
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"/api/v1/meetings/tasks/{nurseTaskId}/cancel", secretary, new { note = (string?)null });
        var cancelled = await OkAsync(HttpMethod.Post, $"/api/v1/meetings/tasks/{nurseTaskId}/cancel", secretary, new { note = "Gộp vào việc khác (giả lập)" });
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.False(cancelled.GetProperty("actions").GetProperty("edit").GetBoolean());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/meetings/counts", nurse)).GetProperty("tasksToDo").GetInt32());

        // Biên bản in danh sách việc giao (trừ việc đã hủy).
        await OkAsync(HttpMethod.Put, $"{path}/minutes", secretary, new { body = "Nội dung (giả lập)", conclusion = "Kết luận (giả lập)" });
        var minutesPdf = await GetFileAsync($"{path}/minutes/pdf", secretary);
        Assert.Equal(HttpStatusCode.OK, minutesPdf.Status);
        Assert.Equal("%PDF"u8.ToArray(), minutesPdf.Content[..4]);
    }

    /// <summary>Ảnh PNG nhỏ hợp lệ (giả lập).</summary>
    private static byte[] TestPngBytes() => TestPng.Signature(120, 40);
}
