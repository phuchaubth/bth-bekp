using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Chat;
using Consent.Application.Notifications;
using Consent.Domain.Notifications;
using Consent.Infrastructure.Push;
using Consent.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Thông báo đẩy (quyết định 98) trên SQL Server thật: mỗi người bật trên điện thoại của mình, chọn loại, gửi thử, tắt; tài khoản màn hình
/// không bật được; tiến trình nền gửi các thông báo đã xếp hàng tới dịch vụ thông báo (giả lập), mã hóa, có VAPID. Khóa, địa chỉ giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PushApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string P256dh = "BAIX5hfwtkQ5KCePlpmeaaI6TywVK99tbN9m5bgCgtTtGUp968uXcS0t2jyoWqh2Wlb0X8dYWZZS8ol8ZTBuV5Q";
    private const string Auth = "MzMzMzMzMzMzMzMzMzMzMw";

    private readonly FakePushService _push = new();
    private DatabaseApiFactory _factory = null!;
    private HttpClient _client = null!;

    private static string Endpoint(string id) => $"https://fcm.push.gia-lap.example/send/{id}";

    public Task InitializeAsync()
    {
        var (publicKey, privateKey) = WebPushCrypto.GenerateVapidKeys();
        _factory = new DatabaseApiFactory(
            sql,
            new Dictionary<string, string?>
            {
                ["WebPush:PublicKey"] = publicKey,
                ["WebPush:PrivateKey"] = privateKey,
                ["WebPush:Subject"] = "mailto:quantri@example.org",
                ["WebPush:AllowedHosts:0"] = "push.gia-lap.example",
            },
            services => services.Replace(ServiceDescriptor.Singleton(new WebPushHttp(_push))));
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<string> Demo(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task RemoveAsync(string token, string endpoint)
    {
        var (status, _) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/push/subscriptions/remove", token, new { endpoint });
        Assert.Equal(HttpStatusCode.NoContent, status);
    }

    private Task<JsonElement> SubscribeAsync(string token, string id, params string[] topics) =>
        OkAsync(HttpMethod.Post, "/api/v1/push/subscriptions", token, new { endpoint = Endpoint(id), p256dh = P256dh, auth = Auth, deviceName = "Android · Chrome", topics });

    private async Task<int> RowsAsync()
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.PushSubscriptions", connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task Subscribe_ChooseTopics_Test_AndRemove()
    {
        var nurse = await Demo("dieuduong.demo");

        var status = await OkAsync(HttpMethod.Get, "/api/v1/push", nurse);
        Assert.True(status.GetProperty("enabled").GetBoolean());
        Assert.Equal(65, Base64Url.Decode(status.GetProperty("publicKey").GetString()!).Length);
        Assert.Equal(0, status.GetProperty("devices").GetArrayLength());

        var device = await SubscribeAsync(nurse, "a", "meetings", "personnel");
        Assert.Equal(["critical", "meetings", "personnel"], device.GetProperty("topics").EnumerateArray().Select(t => t.GetString()));

        var updated = await OkAsync(HttpMethod.Put, "/api/v1/push/subscriptions/topics", nurse, new { endpoint = Endpoint("a"), topics = new[] { "work" } });
        Assert.Equal(["critical", "work"], updated.GetProperty("topics").EnumerateArray().Select(t => t.GetString()));

        var test = await OkAsync(HttpMethod.Post, "/api/v1/push/subscriptions/test", nurse, new { endpoint = Endpoint("a") });
        Assert.Equal("sent", test.GetProperty("status").GetString());
        var sent = Assert.Single(_push.Requests);
        Assert.Equal(Endpoint("a"), sent.Uri);
        Assert.Equal("aes128gcm", sent.ContentEncoding);
        Assert.StartsWith("vapid t=", sent.Authorization, StringComparison.Ordinal);

        status = await OkAsync(HttpMethod.Get, "/api/v1/push", nurse);
        Assert.Equal(Endpoint("a"), status.GetProperty("devices")[0].GetProperty("endpoint").GetString());

        await RemoveAsync(nurse, Endpoint("a"));
        await RemoveAsync(nurse, Endpoint("a"));
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task Test_WhenThePushServiceSaysGone_RemovesTheBrowser()
    {
        var nurse = await Demo("dieuduong.demo");
        await SubscribeAs(nurse, "gone");
        _push.Status[Endpoint("gone")] = HttpStatusCode.Gone;

        var test = await OkAsync(HttpMethod.Post, "/api/v1/push/subscriptions/test", nurse, new { endpoint = Endpoint("gone") });

        Assert.Equal("gone", test.GetProperty("status").GetString());
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task OthersBrowsers_AreInvisible_AndUntouchable()
    {
        var nurse = await Demo("dieuduong.demo");
        var doctor = await Demo("bacsi.demo");
        await SubscribeAs(nurse, "cua-dieu-duong");

        var status = await OkAsync(HttpMethod.Get, "/api/v1/push", doctor);
        Assert.Equal(0, status.GetProperty("devices").GetArrayLength());
        var (topics, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/push/subscriptions/topics", doctor, new { endpoint = Endpoint("cua-dieu-duong"), topics = Array.Empty<string>() });
        var (test, _) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/push/subscriptions/test", doctor, new { endpoint = Endpoint("cua-dieu-duong") });
        await RemoveAsync(doctor, Endpoint("cua-dieu-duong"));

        Assert.Equal(HttpStatusCode.NotFound, topics);
        Assert.Equal(HttpStatusCode.NotFound, test);
        Assert.Equal(1, await RowsAsync());
        Assert.Empty(_push.Requests);
    }

    [Fact]
    public async Task Rejects_UnknownPushServices_ScreenAccounts_AndAnonymousCalls()
    {
        var nurse = await Demo("dieuduong.demo");
        var screen = await Demo("manhinh.demo");

        var (foreign, foreignBody) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/push/subscriptions", nurse,
            new { endpoint = "https://attacker.example.org/x", p256dh = P256dh, auth = Auth, deviceName = "x", topics = Array.Empty<string>() });
        var (screenStatus, _) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/push/subscriptions", screen,
            new { endpoint = Endpoint("tv"), p256dh = P256dh, auth = Auth, deviceName = "TV", topics = Array.Empty<string>() });
        var (anonymous, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/push", null);

        Assert.Equal(HttpStatusCode.BadRequest, foreign);
        Assert.Contains("endpoint", foreignBody.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Forbidden, screenStatus);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous);
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task BackgroundWorker_SendsQueuedNotifications_ToChosenTopicsOnly()
    {
        var nurse = await Demo("dieuduong.demo");
        var doctor = await Demo("bacsi.demo");
        await SubscribeAs(nurse, "dd", "meetings");
        await SubscribeAs(doctor, "bs");
        var ids = await UserIdsAsync("dieuduong.demo", "bacsi.demo");
        var queue = _factory.Services.GetRequiredService<PushQueue>();

        Assert.True(queue.TryEnqueue(new PushDispatch(ids, new PushPayload(PushTopics.Meetings, "Lịch họp mới", "Phòng họp 1 (giả lập)", "/phong-hop", "m1"))));
        await _push.WaitForAsync(1);
        Assert.True(queue.TryEnqueue(new PushDispatch(ids, new PushPayload(PushTopics.Critical, "Kết quả nguy cấp", "Khoa Nội (giả lập)", "/", "c1", Urgent: true))));
        await _push.WaitForAsync(3);

        var requests = _push.Requests.ToList();
        Assert.Equal(Endpoint("dd"), requests[0].Uri);
        Assert.Equal("normal", requests[0].Urgency);
        Assert.Equal([Endpoint("bs"), Endpoint("dd")], requests.Skip(1).Select(r => r.Uri).Order());
        Assert.All(requests.Skip(1), r => Assert.Equal("high", r.Urgency));
    }

    [Fact]
    public void Startup_WithMismatchedVapidKeys_Fails()
    {
        var (publicKey, _) = WebPushCrypto.GenerateVapidKeys();
        var (_, otherPrivate) = WebPushCrypto.GenerateVapidKeys();
        using var factory = new DatabaseApiFactory(sql, new Dictionary<string, string?>
        {
            ["WebPush:PublicKey"] = publicKey,
            ["WebPush:PrivateKey"] = otherPrivate,
            ["WebPush:Subject"] = "mailto:quantri@example.org",
        });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.IsType<OptionsValidationException>(exception.GetBaseException());
    }

    [Fact]
    public async Task Meetings_NotifyPeopleInvolved_AndHideConfidentialTitles()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var hcqt = await CreateUserAndLoginAsync(admin, roles, "hcqt.thongbao", "MEETING_ROOMS");
        var nurse = await Demo("dieuduong.demo");
        var head = await Demo("truongkhoa.demo");
        var doctor = await Demo("bacsi.demo");
        var phones = new Dictionary<string, Phone>
        {
            ["hcqt"] = await PhoneAsync(hcqt, "hcqt", "meetings"),
            ["nurse"] = await PhoneAsync(nurse, "nurse", "meetings", "work"),
            ["head"] = await PhoneAsync(head, "head", "meetings"),
            ["doctor"] = await PhoneAsync(doctor, "doctor"),
        };
        var room = await OkAsync(HttpMethod.Post, "/api/v1/meetings/rooms", hcqt, new { name = "Phòng họp thông báo (giả lập)", capacity = 20 });
        var roomId = room.GetProperty("id").GetString()!;
        var ids = await UserIdsAsync("truongkhoa.demo", "dieuduong.demo", "bacsi.demo");
        var (headId, nurseId, doctorId) = (ids[0].ToString(), ids[1].ToString(), ids[2].ToString());

        // Thư ký tạo cuộc họp có phòng, mời bác sĩ: chủ trì và bác sĩ nhận lời mời (bác sĩ chưa chọn loại Phòng họp nên không nhận),
        // Phòng HCQT nhận đặt phòng chờ duyệt; người tạo không tự nhận.
        var meeting = await OkAsync(HttpMethod.Post, "/api/v1/meetings", nurse, new
        {
            title = "Giao ban thông báo (giả lập)", kind = "Invited", startsAt = At(5, 4, 9), endsAt = At(5, 4, 10), roomId,
            chairUserId = headId, secretaryUserId = nurseId, invitees = new { userIds = new[] { doctorId } },
        });
        var meetingId = meeting.GetProperty("summary").GetProperty("id").GetString()!;
        var created = await ReceivedAsync(phones, 2);
        Assert.Equal("Lời mời họp", created["head"].Single().Title);
        Assert.Equal($"\"Giao ban thông báo (giả lập)\" lúc 09:00 ngày 04/05. Mở phần mềm để trả lời.", created["head"].Single().Body);
        Assert.Equal($"/phong-hop/cua-toi/{meetingId}", created["head"].Single().Url);
        Assert.Equal("Đặt phòng họp chờ duyệt", created["hcqt"].Single().Title);
        Assert.Equal("Cuộc họp lúc 09:00 ngày 04/05 chờ duyệt phòng.", created["hcqt"].Single().Body);
        Assert.Equal("/phong-hop/duyet-phong", created["hcqt"].Single().Url);

        // HCQT duyệt phòng: người tổ chức (thư ký) nhận kết quả.
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/room-decision", hcqt, new { approve = true });
        var decided = await ReceivedAsync(phones, 1);
        Assert.Equal("Phòng họp đã được duyệt", decided["nurse"].Single().Title);

        // Hủy họp: mọi người có tên trong cuộc họp (trừ người hủy) nhận.
        await OkAsync(HttpMethod.Post, $"/api/v1/meetings/{meetingId}/cancel", nurse, new { reason = "Đổi lịch (giả lập)" });
        var cancelled = await ReceivedAsync(phones, 1);
        Assert.Equal("Cuộc họp bị hủy", cancelled["head"].Single().Title);

        // Họp kín: lời mời và đặt phòng không có tên cuộc họp.
        await OkAsync(HttpMethod.Post, "/api/v1/meetings", nurse, new
        {
            title = "Họp kín thông báo (giả lập)", content = "Nội dung kín (giả lập)", kind = "Invited", isConfidential = true,
            startsAt = At(5, 5, 14), endsAt = At(5, 5, 15), roomId, chairUserId = headId, secretaryUserId = nurseId,
        });
        var secret = await ReceivedAsync(phones, 2);
        Assert.Equal("Một cuộc họp kín lúc 14:00 ngày 05/05. Mở phần mềm để trả lời.", secret["head"].Single().Body);
        Assert.All(secret.Values.SelectMany(m => m), m => Assert.DoesNotContain("Họp kín thông báo", m.Title + m.Body, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Documents_NotifyWhoMustActNow_WithCodeOnly()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var clerk = await CreateUserAndLoginAsync(admin, roles, "vanthu.thongbao", "DOC_CLERK");
        var head = await Demo("truongkhoa.demo");
        var nurse = await Demo("dieuduong.demo");
        var phones = new Dictionary<string, Phone>
        {
            ["clerk"] = await PhoneAsync(clerk, "clerk-doc", "work"),
            ["head"] = await PhoneAsync(head, "head-doc", "work"),
            ["nurse"] = await PhoneAsync(nurse, "nurse-doc", "work"),
        };
        var ids = await UserIdsAsync("truongkhoa.demo", "dieuduong.demo");
        const string title = "Kế hoạch thông báo trình ký (giả lập)";

        // Trưởng khoa giao điều dưỡng soạn: điều dưỡng nhận việc mới.
        var created = await OkAsync(HttpMethod.Post, "/api/v1/documents", head, new
        {
            title, docType = "Plan", dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            drafterUserId = ids[1],
        });
        var id = created.GetProperty("info").GetProperty("id").GetString()!;
        var code = created.GetProperty("info").GetProperty("code").GetString()!;
        var assigned = await ReceivedAsync(phones, 1);
        Assert.Equal("Việc soạn văn bản mới", assigned["nurse"].Single().Title);
        Assert.Equal($"/trinh-ky/{id}", assigned["nurse"].Single().Url);
        Assert.Equal("work", assigned["nurse"].Single().Topic);

        // Nhận việc, thêm bản thảo không báo ai; trình trưởng khoa: trưởng khoa nhận "chờ ký".
        await OkAsync(HttpMethod.Post, $"/api/v1/documents/{id}/accept", nurse);
        await UploadDraftAsync(nurse, id);
        await OkAsync(HttpMethod.Post, $"/api/v1/documents/{id}/submit", nurse, new { signerUserIds = new[] { ids[0] } });
        var submitted = await ReceivedAsync(phones, 1);
        Assert.Equal("Văn bản chờ ký", submitted["head"].Single().Title);
        Assert.Contains(code, submitted["head"].Single().Body, StringComparison.Ordinal);

        // Trưởng khoa trả lại: người soạn nhận (người giao là chính trưởng khoa, không tự nhận).
        await OkAsync(HttpMethod.Post, $"/api/v1/documents/{id}/return", head, new { note = "Sửa mục 2 (giả lập)" });
        var returned = await ReceivedAsync(phones, 1);
        Assert.Equal("Văn bản bị trả lại", returned["nurse"].Single().Title);

        // Trình lại, ký duyệt đủ: người soạn nhận kết quả, văn thư nhận hồ sơ chờ ban hành.
        await OkAsync(HttpMethod.Post, $"/api/v1/documents/{id}/submit", nurse, new { signerUserIds = new[] { ids[0] } });
        await ReceivedAsync(phones, 1);
        await OkAsync(HttpMethod.Post, $"/api/v1/documents/{id}/approve", head, new { note = (string?)null });
        var approved = await ReceivedAsync(phones, 2);
        Assert.Equal("Văn bản đã ký duyệt", approved["nurse"].Single().Title);
        Assert.Equal("Văn bản chờ ban hành", approved["clerk"].Single().Title);

        // Không thông báo nào có tên văn bản.
        Assert.All(
            _push.Requests.Select(r => phones.Values.FirstOrDefault(p => p.Endpoint == r.Uri) is { } phone ? Read(Decrypt(r.Body, phone)) : null).OfType<Message>(),
            m => Assert.DoesNotContain("Kế hoạch thông báo", m.Title + m.Body, StringComparison.Ordinal));
    }

    private async Task UploadDraftAsync(string token, string docId)
    {
        var content = new byte[2000];
        Array.Fill(content, (byte)'a');
        "%PDF-1.7\n"u8.CopyTo(content);
        var started = await OkAsync(
            HttpMethod.Post, $"/api/v1/documents/{docId}/uploads", token, new { fileName = "ban-thao.pdf", size = content.Length, kind = "Draft" });
        var uploadId = started.GetProperty("uploadId").GetString()!;
        await OkAsync(HttpMethod.Put, $"/api/v1/documents/uploads/{uploadId}/chunks/0", token, new { content = Convert.ToBase64String(content) });
        await OkAsync(HttpMethod.Post, $"/api/v1/documents/uploads/{uploadId}/complete", token);
    }

    private sealed record Phone(ECDiffieHellman Key, byte[] Auth, string Endpoint);

    private sealed record Message(string Title, string Body, string Url, string Topic, int? Badge);

    /// <summary>Quyết định 182: có Trao đổi nội bộ thì người duyệt chỉ nhận một thông báo như tin thường; tắt thì vẫn báo việc cần làm như trước.</summary>
    [Fact]
    public async Task SigningTime_ApproverGetsOneNormalChatPush_AndWorkPushWhenChatIsOff()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        await OkAsync(HttpMethod.Put, "/api/v1/settings/encounters", admin, new { enabled = false });
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", admin, new { enabled = true, retentionDays = 90 });
        var role = (await OkAsync(HttpMethod.Get, "/api/v1/roles", admin)).EnumerateArray().Single(r => r.GetProperty("code").GetString() == "NURSE");
        string[] permissions = [.. role.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!), "signingtime.propose"];
        await OkAsync(HttpMethod.Put, $"/api/v1/roles/{role.GetProperty("id").GetString()}/permissions", admin, new { permissions });
        var nurse = await Demo("dieuduong.demo");
        var phones = new Dictionary<string, Phone> { ["head"] = await PhoneAsync(await Demo("truongkhoa.demo"), "head", "chat", "work") };
        var patientId = (await OkAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", nurse)).GetProperty("items")[0].GetProperty("id").GetString();
        var form = await OkAsync(HttpMethod.Post, "/api/v1/outpatient-assessments", nurse, new { patientId });
        Task<JsonElement> ProposeAsync() => OkAsync(HttpMethod.Post, "/api/v1/signing-times", nurse, new
        {
            subject = "Assessment", subjectId = form.GetProperty("id").GetString(), proposedAt = form.GetProperty("createdAtUtc").GetString(), reason = "Quên ký (giả lập)",
        });

        var proposal = await ProposeAsync();
        var chat = (await ReceivedAsync(phones, 1))["head"].Single();
        Assert.Equal(("Trao đổi nội bộ", "Bạn có tin nhắn mới.", "/?chat=1", 1), (chat.Title, chat.Body, chat.Url, chat.Badge));

        await OkAsync(HttpMethod.Post, $"/api/v1/signing-times/{proposal.GetProperty("id").GetString()}/withdraw", nurse);
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", admin, new { enabled = false, retentionDays = 90 });
        await ProposeAsync();
        Assert.Equal(("work", "/duyet-thoi-gian-ky"), (await ReceivedAsync(phones, 1))["head"].Select(m => (m.Topic, m.Url)).Single());
    }

    /// <summary>Một điện thoại giả lập có khóa thật để đọc được nội dung thông báo đã mã hóa.</summary>
    [Fact]
    public async Task Chat_NotifiesEveryMessageWithUnreadCount_PriorityPassesBusyAndRepeats()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", admin, new { enabled = true, retentionDays = 90 });
        var nurse = await Demo("dieuduong.demo");
        var doctor = await Demo("bacsi.demo");
        var phones = new Dictionary<string, Phone> { ["doctor"] = await PhoneAsync(doctor, "doctor", "chat"), ["nurse"] = await PhoneAsync(nurse, "nurse", "chat") };
        var doctorId = (await UserIdsAsync("bacsi.demo"))[0];
        var id = (await OkAsync(HttpMethod.Post, $"/api/v1/chat/direct/{doctorId}", nurse)).GetProperty("id").GetGuid();
        var path = $"/api/v1/chat/conversations/{id}";
        async Task PostAsync(string token, string url, object body) =>
            Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Post, url, token, body)).Status);
        Task SendAsync(bool priority = false) =>
            PostAsync(nurse, $"{path}/messages", new { clientId = Guid.NewGuid(), text = "Nội dung riêng (giả lập)", priority });

        // Tin nào cũng báo, kể cả khi còn tin chưa đọc, kèm số tin chưa đọc; không ghi người gửi, nội dung.
        await SendAsync();
        var first = (await ReceivedAsync(phones, 1))["doctor"].Single();
        Assert.Equal(1, first.Badge);
        await SendAsync();
        Assert.Equal(2, (await ReceivedAsync(phones, 1))["doctor"].Single().Badge);
        Assert.Equal(("Trao đổi nội bộ", "Bạn có tin nhắn mới.", "/?chat=1"), (first.Title, first.Body, first.Url));

        // Đang mở cuộc trò chuyện thì không báo đẩy. Đang Không làm phiền thì chỉ tin ưu tiên báo.
        await OkAsync(HttpMethod.Get, $"{path}/messages", doctor);
        await PostAsync(doctor, $"{path}/read", new { sequence = 2 });
        await SendAsync();
        await PostAsync(doctor, $"{path}/read", new { sequence = 3 });
        _factory.Services.GetRequiredService<ChatPresence>().Seen(doctorId, Guid.NewGuid(), DateTimeOffset.UtcNow);
        await OkAsync(HttpMethod.Put, "/api/v1/chat/preferences/busy", doctor, new { hours = 1 });
        await SendAsync();
        await SendAsync(priority: true);
        var urgent = (await ReceivedAsync(phones, 1))["doctor"].Single();
        Assert.Equal(("Bạn có tin nhắn ưu tiên chưa đọc.", 2), (urgent.Body, urgent.Badge));

        // Nhắc lại tới khi đọc; quá 20 phút thì thôi.
        async Task RemindAsync(int minutesAgo)
        {
            using var scope = _factory.Services.CreateScope();
            var sentAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
            await scope.ServiceProvider.GetRequiredService<ConsentDbContext>().ChatMessages.Where(m => m.IsPriority)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.SentAtUtc, sentAt));
            await scope.ServiceProvider.GetRequiredService<ChatService>().RemindPriorityAsync(CancellationToken.None);
        }

        await RemindAsync(0);
        await RemindAsync(21);
        await RemindAsync(3);
        Assert.Single((await ReceivedAsync(phones, 1))["doctor"]);
        await PostAsync(doctor, $"{path}/read", new { sequence = 5 });
        await RemindAsync(3);
        await ReceivedAsync(phones, 0);
    }

    private async Task<Phone> PhoneAsync(string token, string id, params string[] topics)
    {
        var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var auth = RandomNumberGenerator.GetBytes(16);
        await OkAsync(HttpMethod.Post, "/api/v1/push/subscriptions", token, new
        {
            endpoint = Endpoint(id), p256dh = Base64Url.Encode(WebPushCrypto.ExportPublicKey(key)), auth = Base64Url.Encode(auth),
            deviceName = "Android · Chrome", topics,
        });
        return new Phone(key, auth, Endpoint(id));
    }

    /// <summary>Chờ thêm <paramref name="count"/> thông báo, giải mã theo từng điện thoại.</summary>
    private async Task<Dictionary<string, List<Message>>> ReceivedAsync(Dictionary<string, Phone> phones, int count)
    {
        await _push.WaitForAsync(_seen + count);
        await Task.Delay(300);
        var fresh = _push.Requests.Skip(_seen).ToList();
        _seen += fresh.Count;
        Assert.Equal(count, fresh.Count);
        return phones.ToDictionary(
            p => p.Key,
            p => fresh.Where(r => r.Uri == p.Value.Endpoint).Select(r => Read(Decrypt(r.Body, p.Value))).ToList());
    }

    private int _seen;

    private static Message Read(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new Message(
            root.GetProperty("title").GetString()!, root.GetProperty("body").GetString()!, root.GetProperty("url").GetString()!, root.GetProperty("topic").GetString()!,
            root.GetProperty("badge") is { ValueKind: JsonValueKind.Number } badge ? badge.GetInt32() : null);
    }

    /// <summary>Giải mã aes128gcm (RFC 8291, RFC 8188) như trình duyệt.</summary>
    private static byte[] Decrypt(byte[] body, Phone phone)
    {
        var salt = body[..16];
        var idLength = body[20];
        var serverPublic = body[21..(21 + idLength)];
        var record = body[(21 + idLength)..];
        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = serverPublic[1..33], Y = serverPublic[33..65] },
        });
        var secret = phone.Key.DeriveRawSecretAgreement(server.PublicKey);
        var info = Encoding.ASCII.GetBytes("WebPush: info\0").Concat(WebPushCrypto.ExportPublicKey(phone.Key)).Concat(serverPublic).ToArray();
        var ikm = HKDF.Expand(HashAlgorithmName.SHA256, HKDF.Extract(HashAlgorithmName.SHA256, secret, phone.Auth), 32, info);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));
        var plain = new byte[record.Length - 16];
        using (var aes = new AesGcm(cek, 16))
        {
            aes.Decrypt(nonce, record[..^16], record[^16..], plain);
        }

        var end = Array.LastIndexOf(plain, (byte)0x02);
        return plain[..end];
    }

    private static readonly int Year = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).Year + 1;

    private static string At(int month, int day, int hour) =>
        new DateTimeOffset(Year, month, day, hour, 0, 0, TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private async Task<string> CreateUserAndLoginAsync(string admin, JsonElement roles, string userName, string roleCode)
    {
        const string temporary = "TamThoi@ThongBao2026";
        const string changed = "ThongBao@DaDoi2026";
        var roleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == roleCode).GetProperty("id").GetString()!;
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName, fullName = $"Nhân viên {userName} (giả lập)", title = "Chuyên viên", roleIds = new[] { roleId }, password = temporary,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());
        var login = await _client.LoginAsync(userName, temporary);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = temporary, newPassword = changed }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await _client.LoginAsync(userName, changed)).AccessToken!;
    }

    private async Task SubscribeAs(string token, string id, params string[] topics) => await SubscribeAsync(token, id, topics);

    private async Task<Guid[]> UserIdsAsync(params string[] userNames)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        var ids = new List<Guid>();
        foreach (var userName in userNames)
        {
            await using var command = new SqlCommand("SELECT Id FROM dbo.Users WHERE UserName = @u", connection);
            command.Parameters.AddWithValue("@u", userName);
            ids.Add((Guid)(await command.ExecuteScalarAsync())!);
        }

        return [.. ids];
    }

    private sealed record PushRequest(string Uri, string? ContentEncoding, string? Urgency, string Authorization, byte[] Body);

    /// <summary>Dịch vụ thông báo giả lập: ghi lại yêu cầu, trả 201 hoặc mã đặt trước theo địa chỉ.</summary>
    private sealed class FakePushService : HttpMessageHandler
    {
        private readonly ConcurrentQueue<PushRequest> _requests = new();
        private readonly SemaphoreSlim _arrived = new(0);

        public ConcurrentDictionary<string, HttpStatusCode> Status { get; } = new();

        public IReadOnlyCollection<PushRequest> Requests => _requests;

        public async Task WaitForAsync(int count)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (_requests.Count < count)
            {
                await _arrived.WaitAsync(timeout.Token);
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!.ToString();
            _requests.Enqueue(new PushRequest(
                uri,
                request.Content?.Headers.ContentEncoding.SingleOrDefault(),
                request.Headers.TryGetValues("Urgency", out var urgency) ? urgency.Single() : null,
                request.Headers.GetValues("Authorization").Single(),
                request.Content?.ReadAsByteArrayAsync(cancellationToken).GetAwaiter().GetResult() ?? []));
            _arrived.Release();
            return Task.FromResult(new HttpResponseMessage(Status.TryGetValue(uri, out var status) ? status : HttpStatusCode.Created));
        }
    }
}
