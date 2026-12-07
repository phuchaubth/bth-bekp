using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Infrastructure.DigitalSigning;
using Consent.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Ký số biên bản họp (quyết định 96) trên SQL Server thật, dịch vụ EasySign giả lập theo tài liệu nhà cung cấp: thư ký ký khi gửi chủ trì
/// duyệt, chủ trì ký tiếp trên chính bản đó khi duyệt; sai PIN, sai chứng thư, mất kết nối thì biên bản giữ nguyên trạng thái; trả lại,
/// mở lại bỏ bản đã ký; người dự tải về đúng bản PDF đã ký. Địa chỉ dịch vụ chỉ nằm trong cấu hình. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MeetingMinutesSigningApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeEasySign _easySign = new();
    private DatabaseApiFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new DatabaseApiFactory(
            sql,
            new Dictionary<string, string?>
            {
                ["DigitalSigning:Provider"] = "EasySign",
                ["DigitalSigning:BaseUrl"] = "https://kyso.gia-lap.local/",
                ["DigitalSigning:Username"] = FakeEasySign.Username,
                ["DigitalSigning:Password"] = FakeEasySign.Password,
            },
            services => services.Replace(ServiceDescriptor.Singleton(new DigitalSigningHttp(_easySign))));
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static string Iso(DateTimeOffset value) =>
        value.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private async Task<string> Demo(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task AssertFailsAsync(HttpStatusCode expected, string contains, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        var text = json.ValueKind == JsonValueKind.Undefined ? string.Empty : json.ToString();
        Assert.True(status == expected, $"{method} {path}: {(int)status} {text}");
        Assert.Contains(contains, text, StringComparison.Ordinal);
    }

    private async Task<byte[]> PdfAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync();
    }

    private async Task<string> PersonIdAsync(string token, string userName)
    {
        var people = await OkAsync(HttpMethod.Get, $"/api/v1/meetings/people?search={userName}", token);
        return people.EnumerateArray().Single(p => p.GetProperty("userName").GetString() == userName).GetProperty("userId").GetString()!;
    }

    /// <summary>Cuộc họp đã diễn ra (giờ lùi trong CSDL), có biên bản nháp đủ nội dung, kết luận.</summary>
    private async Task<string> HeldMeetingWithDraftAsync(string organizer, string chairId, string secretaryId, string writer, string[] invitees)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(30);
        var created = await OkAsync(HttpMethod.Post, "/api/v1/meetings", organizer, new
        {
            title = "Giao ban ký số (giả lập)",
            kind = "Invited",
            isConfidential = false,
            startsAt = Iso(start),
            endsAt = Iso(start.AddHours(1)),
            location = "Phòng giao ban (giả lập)",
            chairUserId = chairId,
            secretaryUserId = secretaryId,
            invitees = new { userIds = invitees },
        });
        var meetingId = created.GetProperty("summary").GetProperty("id").GetString()!;
        await using (var connection = new SqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand(
                "UPDATE dbo.Meetings SET StartsAtUtc = DATEADD(MINUTE, -150, StartsAtUtc), EndsAtUtc = DATEADD(MINUTE, -150, EndsAtUtc) WHERE Id = @id",
                connection);
            command.Parameters.AddWithValue("@id", Guid.Parse(meetingId));
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        await OkAsync(HttpMethod.Put, $"/api/v1/meetings/{meetingId}/minutes", writer, new { body = "1. Báo cáo tháng (giả lập)", conclusion = "Thống nhất (giả lập)" });
        return meetingId;
    }

    private async Task<int> SignedFilesAsync(string meetingId)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM dbo.MeetingMinutesSignedFiles f JOIN dbo.MeetingMinutes m ON m.Id = f.MinutesId WHERE m.MeetingId = @id", connection);
        command.Parameters.AddWithValue("@id", Guid.Parse(meetingId));
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static string Text(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    private static object Sign(string serial, string pin = FakeEasySign.Pin) => new { serial, pin };

    [Fact]
    public async Task SecretarySignsOnSubmit_ChairSignsTheSameFileOnApprove_ParticipantsDownloadTheSignedPdf()
    {
        var secretary = await Demo("truongkhoa.demo");
        var chair = await Demo("bacsi.demo");
        var nurse = await Demo("dieuduong.demo");
        var secretaryId = await PersonIdAsync(secretary, "truongkhoa.demo");
        var chairId = await PersonIdAsync(secretary, "bacsi.demo");
        var nurseId = await PersonIdAsync(secretary, "dieuduong.demo");
        var meetingId = await HeldMeetingWithDraftAsync(secretary, chairId, secretaryId, secretary, [nurseId]);
        var path = $"/api/v1/meetings/{meetingId}";

        // Đã cấu hình ký số: giao diện biết để hỏi serial, PIN.
        var draft = await OkAsync(HttpMethod.Get, path, secretary);
        Assert.True(draft.GetProperty("minutes").GetProperty("signingEnabled").GetBoolean());
        Assert.True(draft.GetProperty("actions").GetProperty("minutesSigning").GetBoolean());

        // Thiếu serial, PIN; sai PIN; chứng thư hết hạn; mất kết nối: không gửi duyệt, không lưu gì.
        await AssertFailsAsync(HttpStatusCode.BadRequest, "serial", HttpMethod.Post, $"{path}/minutes/submit", secretary);
        await AssertFailsAsync(HttpStatusCode.BadRequest, "serial", HttpMethod.Post, $"{path}/minutes/submit", secretary, Sign("54 01 AA"));
        var signRequestsBefore = _easySign.SignRequests.Count;
        await AssertFailsAsync(HttpStatusCode.BadRequest, "pin", HttpMethod.Post, $"{path}/minutes/submit", secretary, Sign(FakeEasySign.SecretarySerial, ""));
        Assert.Equal(signRequestsBefore, _easySign.SignRequests.Count); // PIN trống bị chặn ở máy chủ, không gửi sang dịch vụ ký số.
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "Mã PIN chứng thư số không đúng.", HttpMethod.Post, $"{path}/minutes/submit", secretary,
            Sign(FakeEasySign.SecretarySerial, "000000"));
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "Không ký được bằng chứng thư số này", HttpMethod.Post, $"{path}/minutes/submit", secretary,
            Sign(FakeEasySign.ExpiredSerial));
        _easySign.Unreachable = true;
        await AssertFailsAsync(
            HttpStatusCode.ServiceUnavailable, "Không kết nối được dịch vụ ký số", HttpMethod.Post, $"{path}/minutes/submit", secretary,
            Sign(FakeEasySign.SecretarySerial));
        _easySign.Unreachable = false;
        Assert.Equal("Draft", (await OkAsync(HttpMethod.Get, path, secretary)).GetProperty("minutes").GetProperty("status").GetString());
        Assert.Equal(0, await SignedFilesAsync(meetingId));

        // Thư ký ký khi gửi duyệt: ô ký bên trái, trên trang có chỗ ký; bản in để ký không có chữ "Bản nháp".
        var submitted = (await OkAsync(HttpMethod.Post, $"{path}/minutes/submit", secretary, Sign(FakeEasySign.SecretarySerial)))
            .GetProperty("minutes");
        Assert.Equal("Submitted", submitted.GetProperty("status").GetString());
        Assert.Equal("Trưởng khoa Demo", submitted.GetProperty("secretarySignedByName").GetString());
        Assert.Equal(JsonValueKind.Null, submitted.GetProperty("chairSignedAtUtc").ValueKind);
        var first = _easySign.SignRequests[^1];
        var secretaryBox = first["signingRequestContents"]![0]!["location"]!;
        Assert.Equal(FakeEasySign.SecretarySerial, first["tokenInfo"]!["serial"]!.GetValue<string>());
        Assert.Equal(1, await SignedFilesAsync(meetingId));

        // Chủ trì: thiếu PIN thì không duyệt; ký tiếp trên bản thư ký đã ký, ô bên phải cùng hàng.
        await AssertFailsAsync(HttpStatusCode.BadRequest, "serial", HttpMethod.Post, $"{path}/minutes/approve", chair);
        var approved = (await OkAsync(HttpMethod.Post, $"{path}/minutes/approve", chair, Sign(FakeEasySign.ChairSerial))).GetProperty("minutes");
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Equal("Bác sĩ Demo", approved.GetProperty("chairSignedByName").GetString());
        var second = _easySign.SignRequests[^1];
        var chairBox = second["signingRequestContents"]![0]!["location"]!;
        Assert.Equal(secretaryBox["visibleY"]!.GetValue<int>(), chairBox["visibleY"]!.GetValue<int>());
        Assert.True(chairBox["visibleX"]!.GetValue<int>() > secretaryBox["visibleX"]!.GetValue<int>() + 170);
        var page = first["signingRequestContents"]![0]!["extraInfo"]!["pageNum"]!.GetValue<int>();
        Assert.Equal(page, second["signingRequestContents"]![0]!["extraInfo"]!["pageNum"]!.GetValue<int>());

        // Người dự tải biên bản: đúng bản PDF có cả hai chữ ký (thư ký trước, chủ trì sau).
        var pdf = Text(await PdfAsync($"{path}/minutes/pdf", nurse));
        var secretaryMark = FakeEasySign.Marker(
            FakeEasySign.SecretarySerial, page, secretaryBox["visibleX"]!.GetValue<int>(), secretaryBox["visibleY"]!.GetValue<int>());
        var chairMark = FakeEasySign.Marker(FakeEasySign.ChairSerial, page, chairBox["visibleX"]!.GetValue<int>(), chairBox["visibleY"]!.GetValue<int>());
        Assert.StartsWith("%PDF", pdf, StringComparison.Ordinal);
        Assert.True(pdf.IndexOf(secretaryMark, StringComparison.Ordinal) is var s && s > 0 && pdf.IndexOf(chairMark, StringComparison.Ordinal) > s, pdf[^200..]);
        Assert.DoesNotContain("BẢN NHÁP", pdf, StringComparison.Ordinal);

        // Mở lại: bỏ bản đã ký, bản in trở lại bản nháp; gửi duyệt lại phải ký lại.
        var reopened = (await OkAsync(HttpMethod.Post, $"{path}/minutes/reopen", chair, new { note = "Sửa tên (giả lập)" })).GetProperty("minutes");
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("secretarySignedByName").ValueKind);
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("chairSignedByName").ValueKind);
        Assert.Equal(0, await SignedFilesAsync(meetingId));
        Assert.DoesNotContain("%FakeEasySign", Text(await PdfAsync($"{path}/minutes/pdf", secretary)), StringComparison.Ordinal);

        // Trả lại sau khi thư ký đã ký: bỏ bản đã ký.
        await OkAsync(HttpMethod.Post, $"{path}/minutes/submit", secretary, Sign(FakeEasySign.SecretarySerial));
        Assert.Equal(1, await SignedFilesAsync(meetingId));
        await OkAsync(HttpMethod.Post, $"{path}/minutes/return", chair, new { note = "Bổ sung (giả lập)" });
        Assert.Equal(0, await SignedFilesAsync(meetingId));

        // Không gửi mã PIN, mật khẩu kết nối ra phản hồi.
        var view = (await OkAsync(HttpMethod.Get, path, secretary)).ToString();
        Assert.DoesNotContain(FakeEasySign.Pin, view, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeEasySign.Password, view, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyTheSecretarySignsOnSubmit_AndAFailedChairSignatureLeavesTheMinutesWaiting()
    {
        var chair = await Demo("bacsi.demo");
        var secretary = await Demo("truongkhoa.demo");
        var secretaryId = await PersonIdAsync(chair, "truongkhoa.demo");
        var chairId = await PersonIdAsync(chair, "bacsi.demo");

        // Chủ trì tự tổ chức cuộc họp: người tổ chức ghi được biên bản nhưng chỉ thư ký gửi duyệt (ký bằng chứng thư của thư ký).
        var meetingId = await HeldMeetingWithDraftAsync(chair, chairId, secretaryId, chair, []);
        var path = $"/api/v1/meetings/{meetingId}";
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "meetings.sign_secretary_only", HttpMethod.Post, $"{path}/minutes/submit", chair, Sign(FakeEasySign.ChairSerial));
        await OkAsync(HttpMethod.Post, $"{path}/minutes/submit", secretary, Sign(FakeEasySign.SecretarySerial));

        // Dịch vụ ký số báo lỗi khi chủ trì ký: biên bản vẫn chờ duyệt, bản đã ký của thư ký giữ nguyên.
        _easySign.ForcedStatus = 10;
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "Dịch vụ ký số báo lỗi khi ký", HttpMethod.Post, $"{path}/minutes/approve", chair, Sign(FakeEasySign.ChairSerial));
        _easySign.ForcedStatus = null;
        var waiting = (await OkAsync(HttpMethod.Get, path, chair)).GetProperty("minutes");
        Assert.Equal("Submitted", waiting.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, waiting.GetProperty("chairSignedAtUtc").ValueKind);
        Assert.Equal(1, await SignedFilesAsync(meetingId));
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "Mã PIN chứng thư số không đúng.", HttpMethod.Post, $"{path}/minutes/approve", chair,
            Sign(FakeEasySign.ChairSerial, "135790"));

        var approved = (await OkAsync(HttpMethod.Post, $"{path}/minutes/approve", chair, Sign(FakeEasySign.ChairSerial))).GetProperty("minutes");
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Contains(FakeEasySign.ChairSerial, Text(await PdfAsync($"{path}/minutes/pdf", secretary)), StringComparison.Ordinal);
    }
}
