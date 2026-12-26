using System.Net;
using System.Text.Json;
using Consent.Api.Infrastructure;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Chat;
using Consent.Domain.Attendance;
using Consent.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Api.IntegrationTests;

/// <summary>Chat nội bộ (quyết định 145) qua API, với SQL Server thật. Dữ liệu giả lập.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ChatApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/chat";

    private readonly DatabaseApiFactory _factory = new(sql, new Dictionary<string, string?> { ["RateLimiting:ChatPermitLimit"] = "40" });
    private HttpClient _client = null!;
    private string _admin = null!;
    private string _nurse = null!;
    private string _doctor = null!;
    private string _clerk = null!;

    public async Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        _admin = await _client.LoginAsAdministratorAsync();
        _nurse = await TokenAsync("dieuduong.demo");
        _doctor = await TokenAsync("bacsi.demo");
        _clerk = await TokenAsync("tiepdon.demo");
        await EnableAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<string> TokenAsync(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private Task EnableAsync(bool enabled = true, int days = 90, string? domain = null) =>
        OkAsync(HttpMethod.Put, "/api/v1/settings/chat", _admin, new { enabled, retentionDays = days, teamsDomain = domain });

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True((int)status is 200 or 204, $"{method} {path}: {status} {json}");
        return json;
    }

    private async Task<(HttpStatusCode Status, string? Code)> FailAsync(HttpMethod method, string path, string? token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        return (status, json.ValueKind == JsonValueKind.Object && json.TryGetProperty("code", out var code) ? code.GetString() : null);
    }

    private async Task<Guid> PersonAsync(string token, string name) =>
        (await OkAsync(HttpMethod.Get, $"{Base}/people?search={Uri.EscapeDataString(name)}", token)).EnumerateArray()
            .Single(p => p.GetProperty("fullName").GetString() == name).GetProperty("id").GetGuid();

    private async Task<Guid> DirectAsync(string token, string name) =>
        (await OkAsync(HttpMethod.Post, $"{Base}/direct/{await PersonAsync(token, name)}", token)).GetProperty("id").GetGuid();

    private Task<JsonElement> SendAsync(string token, Guid id, string? text, string? image = null, Guid? clientId = null) =>
        OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages", token, new { clientId = clientId ?? Guid.NewGuid(), text, image });

    private Task<JsonElement> ThreadAsync(string token, Guid id, string query = "") =>
        OkAsync(HttpMethod.Get, $"{Base}/conversations/{id}/messages{query}", token);

    private async Task<int> UnreadAsync(string token) => (await OkAsync(HttpMethod.Get, $"{Base}/status", token)).GetProperty("unread").GetInt32();

    private static List<string?> Texts(JsonElement thread) =>
        [.. thread.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString())];

    private async Task<HttpStatusCode> ImageStatusAsync(string token, Guid image)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/images/{image}");
        request.Headers.Authorization = new("Bearer", token);
        using var response = await _client.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public async Task OffByDefault_AndOutsidersNeverGetIn()
    {
        await using var fresh = new DatabaseApiFactory(sql);
        using var client = fresh.CreateHttpsClient();
        var nurse = (await client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        Assert.False((await client.SendJsonAsync(HttpMethod.Get, $"{Base}/status", nurse)).Body.GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendJsonAsync(HttpMethod.Get, $"{Base}/conversations", nurse)).Status);

        var unit = await TokenAsync("donvi.demo");
        var screen = await TokenAsync("manhinh.demo");
        foreach (var path in new[] { "status", "people", "conversations" })
        {
            Assert.Equal((HttpStatusCode.Unauthorized, null), (await FailAsync(HttpMethod.Get, $"{Base}/{path}", null)) with { Code = null });
            Assert.Equal((HttpStatusCode.Forbidden, SampleUnitAccessMiddleware.ErrorCode), await FailAsync(HttpMethod.Get, $"{Base}/{path}", unit));
            Assert.Equal((HttpStatusCode.Forbidden, "chat.forbidden"), await FailAsync(HttpMethod.Get, $"{Base}/{path}", screen));
        }

        // Không ai tìm thấy, không nhắn được, không thêm vào nhóm được tài khoản ngoài và tài khoản màn hình.
        var found = (await OkAsync(HttpMethod.Get, $"{Base}/people?search=Demo", _admin)).EnumerateArray().Select(p => p.GetProperty("fullName").GetString()!).ToList();
        Assert.Contains("Điều dưỡng Demo", found);
        Assert.DoesNotContain(found, n => n.StartsWith("Màn hình", StringComparison.Ordinal));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        var outsiders = await db.Users.Where(u => u.UserName == "donvi.demo" || u.UserName == "manhinh.demo").Select(u => new { u.Id, u.FullName }).ToListAsync();
        Assert.Equal(2, outsiders.Count);
        foreach (var outsider in outsiders)
        {
            Assert.DoesNotContain(outsider.FullName, found);
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, $"{Base}/direct/{outsider.Id}", _nurse)).Status);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await FailAsync(HttpMethod.Post, $"{Base}/groups", _nurse, new { name = "Nhóm", memberIds = new[] { outsider.Id } })).Status);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await FailAsync(HttpMethod.Put, "/api/v1/settings/chat", _nurse, new { enabled = true, retentionDays = 90 })).Status);
    }

    [Fact]
    public async Task Direct_EncryptedUnreadReadRecallAndPrivate()
    {
        var id = await DirectAsync(_nurse, "Bác sĩ Demo");
        Assert.Equal(id, await DirectAsync(_doctor, "Điều dưỡng Demo"));
        // Chưa ai nhắn: bên kia chưa thấy gì.
        Assert.DoesNotContain((await OkAsync(HttpMethod.Get, $"{Base}/conversations", _doctor)).EnumerateArray(), c => c.GetProperty("id").GetGuid() == id);

        var clientId = Guid.NewGuid();
        await SendAsync(_nurse, id, "Chào bác sĩ 🐻 (giả lập)", clientId: clientId);
        await SendAsync(_nurse, id, "Chào bác sĩ 🐻 (giả lập)", clientId: clientId);
        await SendAsync(_nurse, id, null, Convert.ToBase64String(TestPng.Signature()));
        Assert.Equal((2, 0), (await UnreadAsync(_doctor), await UnreadAsync(_nurse)));
        var row = (await OkAsync(HttpMethod.Get, $"{Base}/conversations", _doctor)).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == id);
        Assert.Equal(("Điều dưỡng Demo", "[Hình ảnh]", 2), (row.GetProperty("title").GetString(), row.GetProperty("lastText").GetString(), row.GetProperty("unread").GetInt32()));

        var thread = await ThreadAsync(_doctor, id);
        Assert.Equal(["Chào bác sĩ 🐻 (giả lập)", null], Texts(thread));
        var version = thread.GetProperty("version").GetInt64();
        Assert.Equal(JsonValueKind.Null, (await ThreadAsync(_doctor, id, $"?version={version}")).GetProperty("messages").ValueKind);

        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/read", _doctor, new { sequence = 999 });
        Assert.Equal(0, await UnreadAsync(_doctor));
        Assert.Equal(2, (await ThreadAsync(_nurse, id)).GetProperty("readers")[0].GetProperty("lastReadSequence").GetInt64());

        // Người khác, kể cả quản trị, không đọc, không gửi, không xem hình được.
        var image = thread.GetProperty("messages")[1].GetProperty("imageId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, await ImageStatusAsync(_doctor, image));
        foreach (var other in new[] { _admin, _clerk })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{Base}/conversations/{id}/messages", other)).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{Base}/conversations/{id}/members", other)).Status);
            Assert.Equal(HttpStatusCode.NotFound,
                (await FailAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages", other, new { clientId = Guid.NewGuid(), text = "x" })).Status);
            Assert.Equal(HttpStatusCode.NotFound, await ImageStatusAsync(other, image));
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        var stored = await db.Database.SqlQuery<string>(
            $"SELECT TextEncrypted AS Value FROM dbo.ChatMessages WHERE TextEncrypted IS NOT NULL UNION ALL SELECT ContentEncrypted FROM dbo.ChatImages").ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, value => Assert.StartsWith("v1:", value, StringComparison.Ordinal));

        // Chỉ người gửi thu hồi được; thu hồi thì nội dung, hình mất hẳn trong CSDL.
        var messageIds = thread.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages/{messageIds[0]}/recall", _doctor)).Status);
        foreach (var messageId in messageIds)
        {
            await OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages/{messageId}/recall", _nurse);
        }

        var after = await ThreadAsync(_doctor, id, $"?version={version}");
        Assert.All(after.GetProperty("messages").EnumerateArray(), m => Assert.True(m.GetProperty("recalled").GetBoolean()));
        Assert.Equal([null, null], Texts(after));
        Assert.Equal(HttpStatusCode.NotFound, await ImageStatusAsync(_doctor, image));
        Assert.Equal(0, await db.ChatImages.CountAsync());
        Assert.False(await db.ChatMessages.AnyAsync(m => m.Text != null || m.ImageId != null));

        var audits = await db.AuditLogs.Where(a => a.Action.StartsWith("Chat")).ToListAsync();
        Assert.Equal(2, audits.Count);
        Assert.All(audits, a => Assert.DoesNotContain("Chào", a.Details ?? string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Group_NewcomerSeesOnlyFromJoining_AdminManages()
    {
        var doctor = await PersonAsync(_nurse, "Bác sĩ Demo");
        var clerk = await PersonAsync(_nurse, "Tiếp đón Demo");
        var group = (await OkAsync(HttpMethod.Post, $"{Base}/groups", _nurse, new { name = " Nhóm thử ", memberIds = new[] { doctor } })).GetProperty("id").GetGuid();
        await SendAsync(_nurse, group, "Tin cũ", Convert.ToBase64String(TestPng.Signature()));
        var image = (await ThreadAsync(_nurse, group)).GetProperty("messages")[0].GetProperty("imageId").GetGuid();

        Assert.Equal((HttpStatusCode.Forbidden, "chat.not_admin"),
            await FailAsync(HttpMethod.Post, $"{Base}/groups/{group}/members", _doctor, new { memberIds = new[] { clerk } }));
        await OkAsync(HttpMethod.Post, $"{Base}/groups/{group}/members", _nurse, new { memberIds = new[] { clerk, doctor } });
        await OkAsync(HttpMethod.Put, $"{Base}/groups/{group}", _nurse, new { name = "Tên mới" });
        await SendAsync(_doctor, group, "Tin mới");
        Assert.Equal(["Tin mới"], Texts(await ThreadAsync(_clerk, group)));
        Assert.Equal(1, await UnreadAsync(_clerk));
        Assert.Equal(HttpStatusCode.NotFound, await ImageStatusAsync(_clerk, image));
        Assert.Equal(["Tin cũ", "Tin mới"], Texts(await ThreadAsync(_doctor, group)));
        Assert.Equal("Bác sĩ Demo: Tin mới", (await OkAsync(HttpMethod.Get, $"{Base}/conversations", _clerk)).EnumerateArray()
            .Single(c => c.GetProperty("title").GetString() == "Tên mới").GetProperty("lastText").GetString());

        // Bớt người: mất quyền xem ngay. Người quản lý rời thì người còn lại quản lý thay.
        await OkAsync(HttpMethod.Delete, $"{Base}/groups/{group}/members/{clerk}", _nurse);
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{Base}/conversations/{group}/messages", _clerk)).Status);
        var nurse = await PersonAsync(_doctor, "Điều dưỡng Demo");
        Assert.Equal(HttpStatusCode.Forbidden, (await FailAsync(HttpMethod.Delete, $"{Base}/groups/{group}/members/{nurse}", _doctor)).Status);
        await OkAsync(HttpMethod.Delete, $"{Base}/groups/{group}/members/{nurse}", _nurse);
        await OkAsync(HttpMethod.Put, $"{Base}/groups/{group}", _doctor, new { name = "Bác sĩ quản lý" });
    }

    [Fact]
    public async Task Department_FollowsAccountDepartment()
    {
        await UnreadAsync(_doctor);
        var rows = (await OkAsync(HttpMethod.Get, $"{Base}/conversations", _nurse)).EnumerateArray().Where(c => c.GetProperty("kind").GetString() == "Department").ToList();
        var id = Assert.Single(rows).GetProperty("id").GetGuid();
        await SendAsync(_nurse, id, "Chào cả khoa");
        Assert.Equal((1, 0), (await UnreadAsync(_doctor), await UnreadAsync(_clerk)));
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{Base}/conversations/{id}/messages", _clerk)).Status);
        var members = (await OkAsync(HttpMethod.Get, $"{Base}/conversations/{id}/members", _nurse)).EnumerateArray()
            .Select(m => m.GetProperty("person").GetProperty("fullName").GetString()).ToList();
        Assert.Contains("Bác sĩ Demo", members);
        Assert.DoesNotContain("Màn hình Khoa Nội Demo", members);
        Assert.Equal(HttpStatusCode.Forbidden, (await FailAsync(HttpMethod.Put, $"{Base}/groups/{id}", _nurse, new { name = "x" })).Status);

        // Bác sĩ chuyển khoa: mất nhóm khoa cũ ngay, dù phiên đăng nhập còn hạn.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        var other = await db.Departments.Where(d => d.Code == "KKB").Select(d => d.Id).SingleAsync();
        await db.Users.Where(u => u.UserName == "bacsi.demo").ExecuteUpdateAsync(s => s.SetProperty(u => u.DepartmentId, other));
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{Base}/conversations/{id}/messages", _doctor)).Status);
        Assert.Equal(0, await UnreadAsync(_doctor));
    }

    [Fact]
    public async Task ConcurrentSends_KeepOrder_ThenRateLimited()
    {
        var id = await DirectAsync(_nurse, "Bác sĩ Demo");
        await Task.WhenAll(Enumerable.Range(0, 30).Select(i => SendAsync(i % 2 == 0 ? _nurse : _doctor, id, $"Tin {i}")));
        var thread = await ThreadAsync(_nurse, id, "?take=20");
        Assert.True(thread.GetProperty("hasMore").GetBoolean());
        Assert.Equal(Enumerable.Range(11, 20).Select(i => (long)i), thread.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("sequence").GetInt64()));
        Assert.Equal(30, (await ThreadAsync(_nurse, id)).GetProperty("messages").GetArrayLength());

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 30; i++)
        {
            statuses.Add((await FailAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages", _nurse, new { clientId = Guid.NewGuid(), text = "Dồn dập" })).Status);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/status", _nurse)).Status);
    }

    [Fact]
    public async Task Settings_TeamsEmailOnlyForHospitalDomain_AndRetentionDeletes()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        await db.Users.Where(u => u.UserName == "bacsi.demo").ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "bacsi.demo@benhvien.example"));
        await db.Users.Where(u => u.UserName == "tiepdon.demo").ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "rieng@thu.example"));
        async Task<string?> TeamsAsync(string name) => (await OkAsync(HttpMethod.Get, $"{Base}/people?search={Uri.EscapeDataString(name)}", _nurse))[0]
            .GetProperty("teamsEmail").GetString();
        Assert.Null(await TeamsAsync("Bác sĩ Demo"));
        await EnableAsync(domain: "@BenhVien.example");
        Assert.Equal("bacsi.demo@benhvien.example", await TeamsAsync("Bác sĩ Demo"));
        Assert.Null(await TeamsAsync("Tiếp đón Demo"));
        foreach (var bad in new object[] { new { enabled = true, retentionDays = 6 }, new { enabled = true, retentionDays = 366 }, new { enabled = true, retentionDays = 90, teamsDomain = "a b/c" } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Put, "/api/v1/settings/chat", _admin, bad)).Status);
        }

        var id = await DirectAsync(_nurse, "Bác sĩ Demo");
        await SendAsync(_nurse, id, "Tin cũ", Convert.ToBase64String(TestPng.Signature()));
        await db.ChatMessages.ExecuteUpdateAsync(s => s.SetProperty(m => m.SentAtUtc, DateTimeOffset.UtcNow.AddDays(-8)));
        await db.ChatImages.ExecuteUpdateAsync(s => s.SetProperty(m => m.SentAtUtc, DateTimeOffset.UtcNow.AddDays(-8)));
        await SendAsync(_nurse, id, "Tin mới");
        // Mỗi lần dọn là một phạm vi riêng, như tiến trình nền: cấu hình vừa đổi có hiệu lực ngay.
        async Task<int> PurgeAsync()
        {
            using var once = _factory.Services.CreateScope();
            return await once.ServiceProvider.GetRequiredService<ChatService>().PurgeExpiredAsync(CancellationToken.None);
        }

        Assert.Equal(0, await PurgeAsync());
        await EnableAsync(enabled: false, days: 7);
        Assert.Equal(1, await PurgeAsync());
        Assert.Equal((1, 0), (await db.ChatMessages.CountAsync(), await db.ChatImages.CountAsync()));
        Assert.Equal((HttpStatusCode.Forbidden, "chat.disabled"), await FailAsync(HttpMethod.Get, $"{Base}/conversations", _nurse));

        // Tài khoản ngưng sử dụng: không nhắn cho được nữa.
        await EnableAsync();
        await db.Users.Where(u => u.UserName == "bacsi.demo").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        Assert.Equal("chat.recipient_inactive",
            (await FailAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages", _nurse, new { clientId = Guid.NewGuid(), text = "x" })).Code);
    }

    [Fact]
    public async Task Priority_ReadCount_Forward()
    {
        var doctor = await PersonAsync(_nurse, "Bác sĩ Demo");
        var clerk = await PersonAsync(_nurse, "Tiếp đón Demo");
        var group = (await OkAsync(HttpMethod.Post, $"{Base}/groups", _nurse, new { name = "Nhóm", memberIds = new[] { doctor } })).GetProperty("id").GetGuid();
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{group}/messages", _nurse,
            new { clientId = Guid.NewGuid(), text = "Cần gấp (giả lập)", image = Convert.ToBase64String(TestPng.Signature()), priority = true });
        var status = await OkAsync(HttpMethod.Get, $"{Base}/status", _doctor);
        Assert.Equal((1, 1), (status.GetProperty("unread").GetInt32(), status.GetProperty("priority").GetInt32()));
        async Task<bool> UrgentAsync() => (await OkAsync(HttpMethod.Get, $"{Base}/conversations", _doctor)).EnumerateArray()
            .Single(c => c.GetProperty("id").GetGuid() == group).GetProperty("hasPriority").GetBoolean();
        Assert.True(await UrgentAsync());

        // Người vào sau: máy trạm biết để không tính vào "đã đọc" của tin cũ.
        await OkAsync(HttpMethod.Post, $"{Base}/groups/{group}/members", _nurse, new { memberIds = new[] { clerk } });
        var readers = (await ThreadAsync(_nurse, group)).GetProperty("readers").EnumerateArray()
            .ToDictionary(r => r.GetProperty("userId").GetGuid(), r => (r.GetProperty("lastReadSequence").GetInt64(), r.GetProperty("fromSequence").GetInt64()));
        Assert.Equal(((0L, 0L), (1L, 1L)), (readers[doctor], readers[clerk]));
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{group}/read", _doctor, new { sequence = 1 });
        Assert.False(await UrgentAsync());

        // Chuyển tiếp: chép cả chữ và hình, không còn ưu tiên; chỉ chuyển được tin mình xem được, tới nơi mình có tham gia.
        var message = (await ThreadAsync(_doctor, group)).GetProperty("messages")[0];
        var path = $"{Base}/conversations/{group}/messages/{message.GetProperty("id").GetGuid()}/forward";
        var target = await DirectAsync(_doctor, "Tiếp đón Demo");
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, path, _clerk, new { clientId = Guid.NewGuid(), targetId = target })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, path, _nurse, new { clientId = Guid.NewGuid(), targetId = target })).Status);
        await OkAsync(HttpMethod.Post, path, _doctor, new { clientId = Guid.NewGuid(), targetId = target });
        var copy = (await ThreadAsync(_clerk, target)).GetProperty("messages")[0];
        Assert.Equal(("Cần gấp (giả lập)", true, false),
            (copy.GetProperty("text").GetString(), copy.GetProperty("forwarded").GetBoolean(), copy.GetProperty("priority").GetBoolean()));
        Assert.Equal(HttpStatusCode.OK, await ImageStatusAsync(_clerk, copy.GetProperty("imageId").GetGuid()));

        // Thu hồi tin gốc thì không chuyển tiếp được nữa.
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{group}/messages/{message.GetProperty("id").GetGuid()}/recall", _nurse);
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, path, _doctor, new { clientId = Guid.NewGuid(), targetId = target })).Status);
    }

    [Fact]
    public async Task Reply_QuotesTheOriginal_FollowsRecall_HidesFromNewcomer()
    {
        var group = (await OkAsync(HttpMethod.Post, $"{Base}/groups", _nurse,
            new { name = "Nhóm trích dẫn (giả lập)", memberIds = new[] { await PersonAsync(_nurse, "Bác sĩ Demo") } })).GetProperty("id").GetGuid();
        await SendAsync(_nurse, group, "Máy số 2\nđang bảo trì (giả lập)");
        var original = (await ThreadAsync(_doctor, group)).GetProperty("messages")[0].GetProperty("id").GetGuid();
        Task<JsonElement> ReplyAsync(string token, Guid id, Guid to, string text) =>
            OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages", token, new { clientId = Guid.NewGuid(), text, replyToId = to });
        await ReplyAsync(_doctor, group, original, "Đã rõ");
        await OkAsync(HttpMethod.Post, $"{Base}/groups/{group}/members", _nurse, new { memberIds = new[] { await PersonAsync(_nurse, "Tiếp đón Demo") } });
        await ReplyAsync(_doctor, group, original, "Người mới vào nhóm");

        var seen = (await ThreadAsync(_nurse, group)).GetProperty("messages");
        Assert.Equal(JsonValueKind.Null, seen[0].GetProperty("replyTo").ValueKind);
        Assert.Equal(
            (1L, "Điều dưỡng Demo", "Máy số 2 đang bảo trì (giả lập)"),
            (seen[1].GetProperty("replyTo").GetProperty("sequence").GetInt64(), seen[1].GetProperty("replyTo").GetProperty("senderName").GetString(),
                seen[1].GetProperty("replyTo").GetProperty("text").GetString()));

        // Người vào nhóm sau: không thấy đoạn trích, tên người gửi của tin trước đó, không trả lời được tin đó.
        var newcomer = Assert.Single((await ThreadAsync(_clerk, group)).GetProperty("messages").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, newcomer.GetProperty("replyTo").GetProperty("sequence").ValueKind);
        Assert.Equal(JsonValueKind.Null, newcomer.GetProperty("replyTo").GetProperty("senderName").ValueKind);
        Assert.DoesNotContain("Máy số 2", newcomer.GetRawText(), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.NotFound, "chat.message_not_found"), await FailAsync(
            HttpMethod.Post, $"{Base}/conversations/{group}/messages", _clerk, new { clientId = Guid.NewGuid(), text = "x", replyToId = original }));

        // Không trích được tin của cuộc trò chuyện khác.
        var direct = await DirectAsync(_nurse, "Bác sĩ Demo");
        Assert.Equal((HttpStatusCode.NotFound, "chat.message_not_found"), await FailAsync(
            HttpMethod.Post, $"{Base}/conversations/{direct}/messages", _nurse, new { clientId = Guid.NewGuid(), text = "x", replyToId = original }));

        // Thu hồi tin gốc: đoạn trích mất theo, không trả lời được nữa.
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{group}/messages/{original}/recall", _nurse);
        var after = await ThreadAsync(_doctor, group);
        Assert.Equal("Tin nhắn đã thu hồi", after.GetProperty("messages")[1].GetProperty("replyTo").GetProperty("text").GetString());
        Assert.DoesNotContain("Máy số 2", after.GetRawText(), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.NotFound, "chat.message_not_found"), await FailAsync(
            HttpMethod.Post, $"{Base}/conversations/{group}/messages", _doctor, new { clientId = Guid.NewGuid(), text = "x", replyToId = original }));
    }

    [Fact]
    public async Task Search_IgnoresMarks_OnlyWhatThePersonMaySee()
    {
        var group = (await OkAsync(HttpMethod.Post, $"{Base}/groups", _nurse,
            new { name = "Nhóm tìm tin (giả lập)", memberIds = new[] { await PersonAsync(_nurse, "Bác sĩ Demo") } })).GetProperty("id").GetGuid();
        async Task<JsonElement> SearchAsync(string token, string text) =>
            await OkAsync(HttpMethod.Post, $"{Base}/conversations/{group}/search", token, new { text });
        static List<string?> Found(JsonElement result) => [.. result.GetProperty("items").EnumerateArray().Select(m => m.GetProperty("text").GetString())];

        await SendAsync(_nurse, group, "Họp giao ban lúc 7 giờ");
        await SendAsync(_doctor, group, "Dời giao ban sang 8 giờ 🐻");
        await SendAsync(_doctor, group, "Giao ban đã thu hồi");
        await SendAsync(_doctor, group, "Việc khác");
        var recalled = (await ThreadAsync(_doctor, group)).GetProperty("messages")[2].GetProperty("id").GetGuid();
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{group}/messages/{recalled}/recall", _doctor);

        var result = await SearchAsync(_nurse, "  GIAO bán ");
        Assert.Equal(["Dời giao ban sang 8 giờ 🐻", "Họp giao ban lúc 7 giờ"], Found(result));
        Assert.Equal((false, true), (result.GetProperty("hasMore").GetBoolean(), result.GetProperty("complete").GetBoolean()));
        var first = result.GetProperty("items")[0];
        Assert.Equal(
            (2L, 4, "Bác sĩ Demo", 3),
            (first.GetProperty("sequence").GetInt64(), first.GetProperty("matchAt").GetInt32(), first.GetProperty("senderName").GetString(), first.GetProperty("openTake").GetInt32()));
        Assert.Empty(Found(await SearchAsync(_nurse, "giao_ban")));

        // Người vào nhóm sau không tìm ra tin cũ; người ngoài nhóm không tìm được gì.
        var path = $"{Base}/conversations/{group}/search";
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, path, _clerk, new { text = "giao ban" })).Status);
        await OkAsync(HttpMethod.Post, $"{Base}/groups/{group}/members", _nurse, new { memberIds = new[] { await PersonAsync(_nurse, "Tiếp đón Demo") } });
        Assert.Empty(Found(await SearchAsync(_clerk, "giao ban")));
        foreach (var text in new[] { null, " a ", new string('a', 101) })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, path, _nurse, new { text })).Status);
        }
    }

    [Fact]
    public async Task Reveal_NeedsOwnPassword_LoggedAndExpires()
    {
        var masked = Convert.ToBase64String(TestPng.Signature());
        // Hình gốc khác hình đã che: thêm byte sau khối cuối của file PNG.
        var original = Convert.ToBase64String([.. TestPng.Signature(), 1, 2, 3]);
        var id = await DirectAsync(_nurse, "Bác sĩ Demo");
        object Body() => new { clientId = Guid.NewGuid(), text = "Hình (giả lập)", image = masked, original };
        var messages = $"{Base}/conversations/{id}/messages";

        // Mặc định tắt: không nhận hình gốc.
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "chat.reveal_disabled"), await FailAsync(HttpMethod.Post, messages, _nurse, Body()));
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", _admin, new { enabled = true, retentionDays = 90, allowReveal = true });
        Assert.True((await OkAsync(HttpMethod.Get, $"{Base}/status", _nurse)).GetProperty("allowReveal").GetBoolean());
        await OkAsync(HttpMethod.Post, messages, _nurse, Body());
        var message = (await ThreadAsync(_doctor, id)).GetProperty("messages")[0];
        Assert.Equal(JsonValueKind.String, message.GetProperty("revealUntilUtc").ValueKind);
        var path = $"{messages}/{message.GetProperty("id").GetGuid()}";
        var right = new { password = TestSettings.DemoPassword };

        // Đường xem hình thường chỉ có hình đã che; người ngoài, kể cả quản trị, không mở được.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/images/{message.GetProperty("imageId").GetGuid()}");
        request.Headers.Authorization = new("Bearer", _doctor);
        using var response = await _client.SendAsync(request);
        Assert.Equal(masked, Convert.ToBase64String(await response.Content.ReadAsByteArrayAsync()));
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, $"{path}/reveal", _admin, right)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, $"{path}/reveal", _clerk, right)).Status);

        Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, $"{path}/reveal", _doctor, new { password = "sai" })).Status);
        Assert.Equal($"data:image/png;base64,{original}", (await OkAsync(HttpMethod.Post, $"{path}/reveal", _doctor, right)).GetProperty("image").GetString());
        var opened = Assert.Single((await OkAsync(HttpMethod.Get, $"{path}/reveals", _nurse)).EnumerateArray());
        Assert.Equal(("Bác sĩ Demo", 1), (opened.GetProperty("fullName").GetString(), opened.GetProperty("count").GetInt32()));
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{path}/reveals", _doctor)).Status);

        // Sai 5 lần thì đúng mật khẩu cũng không mở được; tài khoản vẫn dùng bình thường.
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, $"{path}/reveal", _doctor, new { password = "sai" })).Status);
        }

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "chat.reveal_locked"), await FailAsync(HttpMethod.Post, $"{path}/reveal", _doctor, right));
        await TokenAsync("bacsi.demo");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        Assert.StartsWith("v1:", (await db.Database.SqlQuery<string>($"SELECT ContentEncrypted AS Value FROM dbo.ChatImageOriginals").ToListAsync()).Single(), StringComparison.Ordinal);
        Assert.Equal((1, 6), (await db.AuditLogs.CountAsync(a => a.Action == "Chat.ImageRevealed"), await db.AuditLogs.CountAsync(a => a.Action == "Chat.ImageRevealFailed")));

        // Chuyển tiếp chỉ có hình đã che.
        var target = await DirectAsync(_doctor, "Tiếp đón Demo");
        await OkAsync(HttpMethod.Post, $"{path}/forward", _doctor, new { clientId = Guid.NewGuid(), targetId = target });
        Assert.Equal(JsonValueKind.Null, (await ThreadAsync(_clerk, target)).GetProperty("messages")[0].GetProperty("revealUntilUtc").ValueKind);

        // Tắt công tắc thì không mở được nữa; hết hạn thì hình gốc bị xóa, hình đã che vẫn còn.
        await EnableAsync();
        Assert.Equal("chat.reveal_disabled", (await FailAsync(HttpMethod.Post, $"{path}/reveal", _nurse, right)).Code);
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", _admin, new { enabled = true, retentionDays = 90, allowReveal = true });
        await db.ChatMessages.ExecuteUpdateAsync(s => s.SetProperty(m => m.RevealUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Equal("chat.original_not_found", (await FailAsync(HttpMethod.Post, $"{path}/reveal", _nurse, right)).Code);
        await db.ChatImageOriginals.ExecuteUpdateAsync(s => s.SetProperty(o => o.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        using (var once = _factory.Services.CreateScope())
        {
            await once.ServiceProvider.GetRequiredService<ChatService>().PurgeExpiredAsync(CancellationToken.None);
        }

        Assert.Equal((0, 2), (await db.ChatImageOriginals.CountAsync(), await db.ChatImages.CountAsync()));

        // Thu hồi thì hình gốc mất cùng hình đã che.
        await OkAsync(HttpMethod.Post, messages, _nurse, Body());
        var last = (await ThreadAsync(_nurse, id)).GetProperty("messages").EnumerateArray().Last().GetProperty("id").GetGuid();
        Assert.Equal(1, await db.ChatImageOriginals.CountAsync());
        await OkAsync(HttpMethod.Post, $"{messages}/{last}/recall", _nurse);
        Assert.Equal(0, await db.ChatImageOriginals.CountAsync());
    }

    [Fact]
    public async Task Preferences_BusyShownToOthers_QuickRepliesPrivate()
    {
        var mine = await OkAsync(HttpMethod.Get, $"{Base}/preferences", _doctor);
        Assert.Equal((JsonValueKind.Null, 5), (mine.GetProperty("busyUntilUtc").ValueKind, mine.GetProperty("quickReplies").GetArrayLength()));
        foreach (var hours in new[] { 0, 25 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Put, $"{Base}/preferences/busy", _doctor, new { hours })).Status);
        }

        async Task<JsonValueKind> BusyAsync() => (await OkAsync(HttpMethod.Get, $"{Base}/people?search={Uri.EscapeDataString("Bác sĩ Demo")}", _nurse))[0]
            .GetProperty("busyUntilUtc").ValueKind;
        await OkAsync(HttpMethod.Put, $"{Base}/preferences/busy", _doctor, new { hours = 4 });
        Assert.Equal(JsonValueKind.String, await BusyAsync());
        await OkAsync(HttpMethod.Put, $"{Base}/preferences/busy", _doctor, new { hours = (int?)null });
        Assert.Equal(JsonValueKind.Null, await BusyAsync());

        foreach (var bad in new[] { [], ["1", "2", "3", "4", "5", "6"], new[] { new string('x', 101) } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Put, $"{Base}/preferences/quick-replies", _doctor, new { replies = bad })).Status);
        }

        var saved = await OkAsync(HttpMethod.Put, $"{Base}/preferences/quick-replies", _doctor, new { replies = new[] { " Tới ngay ", "", "Gọi\nlại" } });
        Assert.Equal(["Tới ngay", "Gọi lại"], saved.GetProperty("quickReplies").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(5, (await OkAsync(HttpMethod.Get, $"{Base}/preferences", _nurse)).GetProperty("quickReplies").GetArrayLength());
        Assert.Equal(5, (await OkAsync(HttpMethod.Put, $"{Base}/preferences/quick-replies", _doctor, new { })).GetProperty("quickReplies").GetArrayLength());
    }

    /// <summary>Lịch trực đã duyệt của khoa điều dưỡng demo, trực 24 giờ hôm qua và hôm nay: giờ nào chạy test cũng đang trực.</summary>
    private async Task RosterAsync(params string[] userNames)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        var staff = await db.Users.Where(u => userNames.Contains(u.UserName)).Select(u => u.Id).ToListAsync();
        Assert.Equal(userNames.Length, staff.Count);
        var department = (await db.Users.SingleAsync(u => u.UserName == userNames[0])).DepartmentId!.Value;
        var actor = new AttendanceActor(staff[0], "Người lập (giả lập)");
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
        foreach (var month in new[] { today.AddDays(-1), today }.GroupBy(d => (d.Year, d.Month)))
        {
            var roster = DutyRoster.CreateForDepartment(department, month.Key.Year, month.Key.Month, staff, now);
            foreach (var (user, day) in staff.SelectMany(u => month.Select(d => (u, d))))
            {
                roster.SetEntry(user, day, "T", actor, now);
            }

            roster.Submit(actor, now);
            roster.Approve(actor, now);
            db.DutyRosters.Add(roster);
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Như đã qua thêm từng ấy phút kể từ lúc gửi, lúc chuyển; rồi chạy tiến trình tự chuyển.</summary>
    private async Task AfterAsync(int minutes)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
        await db.Database.ExecuteSqlAsync(
            $"UPDATE dbo.ChatMessages SET SentAtUtc = DATEADD(minute, -{minutes}, SentAtUtc), EscalatedAtUtc = DATEADD(minute, -{minutes}, EscalatedAtUtc)");
        await scope.ServiceProvider.GetRequiredService<ChatEscalator>().RunAsync(CancellationToken.None);
    }

    private async Task<(int Step, string[] People)?> EscalationAsync(string token, Guid id)
    {
        var items = (await ThreadAsync(token, id)).GetProperty("escalations").EnumerateArray().ToList();
        return items.Count == 0 ? null : (items[0].GetProperty("step").GetInt32(),
            [.. items[0].GetProperty("people").EnumerateArray().Select(p => $"{p.GetProperty("fullName").GetString()}:{p.GetProperty("step").GetInt32()}:{p.GetProperty("read").GetBoolean()}")]);
    }

    private Task<JsonElement> UrgentAsync(string token, Guid id, string text) =>
        OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages", token, new { clientId = Guid.NewGuid(), text, priority = true });

    [Fact]
    public async Task OnDuty_FromApprovedRoster_UnreadPriorityMovesOn_StopsWhenRead()
    {
        Assert.Empty((await OkAsync(HttpMethod.Get, $"{Base}/on-duty", _clerk)).EnumerateArray());
        await RosterAsync("dieuduong.demo", "bacsi.demo");
        var group = (await OkAsync(HttpMethod.Get, $"{Base}/on-duty", _clerk)).EnumerateArray().Single();
        Assert.False(group.GetProperty("isHospital").GetBoolean());
        Assert.Equal(
            ["Bác sĩ Demo", "Điều dưỡng Demo"],
            group.GetProperty("people").EnumerateArray().Select(p => p.GetProperty("person").GetProperty("fullName").GetString()!).Order(StringComparer.Ordinal));

        // Tin thường không bao giờ chuyển; tin ưu tiên chưa đủ 5 phút thì chưa chuyển.
        var id = await DirectAsync(_clerk, "Điều dưỡng Demo");
        await SendAsync(_clerk, id, "Tin thường (giả lập)");
        await UrgentAsync(_clerk, id, "Cần người hỗ trợ (giả lập)");
        await AfterAsync(4);
        Assert.Null(await EscalationAsync(_clerk, id));

        // Đủ 5 phút: chuyển cho người trực còn lại, chạy lại không chuyển trùng. Người nhận đầu không thấy tin đã chuyển cho ai.
        await AfterAsync(2);
        await AfterAsync(0);
        var moved = await EscalationAsync(_clerk, id);
        Assert.Equal(1, moved!.Value.Step);
        Assert.Equal(["Bác sĩ Demo:1:False"], moved.Value.People);
        Assert.Null(await EscalationAsync(_nurse, id));
        var copyId = await DirectAsync(_doctor, "Tiếp đón Demo");
        var copy = Assert.Single((await ThreadAsync(_doctor, copyId)).GetProperty("messages").EnumerateArray());
        Assert.Equal(("Cần người hỗ trợ (giả lập)", true, true),
            (copy.GetProperty("text").GetString(), copy.GetProperty("priority").GetBoolean(), copy.GetProperty("escalated").GetBoolean()));

        // Thêm 5 phút vẫn chưa ai đọc: tới Trưởng khoa, rồi hết bước. Bản chuyển không tự chuyển tiếp.
        await AfterAsync(6);
        await AfterAsync(6);
        moved = await EscalationAsync(_clerk, id);
        Assert.Equal(2, moved!.Value.Step);
        Assert.Equal(["Bác sĩ Demo:1:False", "Trưởng khoa Demo:2:False"], moved.Value.People);

        // Thu hồi tin gốc thì bản đã chuyển cũng mất nội dung.
        var original = (await ThreadAsync(_clerk, id)).GetProperty("messages").EnumerateArray().Last().GetProperty("id").GetGuid();
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/messages/{original}/recall", _clerk);
        Assert.Equal([null], Texts(await ThreadAsync(_doctor, copyId)));

        // Người được chuyển đã đọc thì dừng, không tới Trưởng khoa; người nhận đầu đọc rồi thì không chuyển.
        await UrgentAsync(_clerk, id, "Lần hai (giả lập)");
        await AfterAsync(6);
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{copyId}/read", _doctor, new { sequence = 99 });
        await AfterAsync(6);
        moved = await EscalationAsync(_clerk, id);
        Assert.Equal(1, moved!.Value.Step);
        Assert.Equal(["Bác sĩ Demo:1:True"], moved.Value.People);
        await UrgentAsync(_clerk, id, "Lần ba (giả lập)");
        await OkAsync(HttpMethod.Post, $"{Base}/conversations/{id}/read", _nurse, new { sequence = 99 });
        await AfterAsync(6);
        Assert.Single((await ThreadAsync(_clerk, id)).GetProperty("escalations").EnumerateArray());

        // Không ai khác trực, không có Trưởng khoa: người gửi biết là không chuyển được cho ai. Đặt 0 phút là tắt.
        var other = await DirectAsync(_nurse, "Tiếp đón Demo");
        await UrgentAsync(_nurse, other, "Không có ai (giả lập)");
        await AfterAsync(6);
        moved = await EscalationAsync(_nurse, other);
        Assert.Equal(2, moved!.Value.Step);
        Assert.Empty(moved.Value.People);
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", _admin, new { enabled = true, retentionDays = 90, escalateMinutes = 0 });
        await UrgentAsync(_nurse, other, "Đã tắt (giả lập)");
        await AfterAsync(6);
        Assert.Single((await ThreadAsync(_nurse, other)).GetProperty("escalations").EnumerateArray());
        foreach (var bad in new object[]
        {
            new { enabled = true, retentionDays = 90, escalateMinutes = 31 }, new { enabled = true, retentionDays = 90, dayShiftStart = "19:00" },
            new { enabled = true, retentionDays = 90, nightShiftStart = "7:00" },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Put, "/api/v1/settings/chat", _admin, bad)).Status);
        }
    }

    [Fact]
    public async Task Emergency_AdminManagesTeams_AnyStaffCalls_OncePerPress()
    {
        var teams = $"{Base}/emergency-teams";
        var doctor = await PersonAsync(_clerk, "Bác sĩ Demo");
        var nurse = await PersonAsync(_clerk, "Điều dưỡng Demo");
        var body = new { name = "Cấp cứu nội viện (giả lập)", memberIds = new[] { doctor, nurse } };
        Assert.Equal(HttpStatusCode.Forbidden, (await FailAsync(HttpMethod.Post, teams, _nurse, body)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await FailAsync(HttpMethod.Get, $"{teams}/manage", _nurse)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, teams, _admin, new { name = "A", memberIds = Array.Empty<Guid>() })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, teams, _admin, new { name = "A", memberIds = new[] { Guid.NewGuid() } })).Status);
        var team = (await OkAsync(HttpMethod.Post, teams, _admin, body)).GetProperty("id").GetGuid();
        Assert.Equal(2, (await OkAsync(HttpMethod.Get, teams, _clerk)).EnumerateArray().Single().GetProperty("memberCount").GetInt32());

        // Người ngoài nhóm gọi được; bấm lại cùng mã thì vẫn một lần gọi, một tin.
        Assert.Equal(HttpStatusCode.BadRequest, (await FailAsync(HttpMethod.Post, $"{teams}/{team}/call", _clerk, new { clientId = Guid.NewGuid(), place = " " })).Status);
        var call = new { clientId = Guid.NewGuid(), place = "Phòng 101 (giả lập)" };
        var id = (await OkAsync(HttpMethod.Post, $"{teams}/{team}/call", _clerk, call)).GetProperty("id").GetGuid();
        Assert.Equal(id, (await OkAsync(HttpMethod.Post, $"{teams}/{team}/call", _clerk, call)).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Conflict, (await FailAsync(HttpMethod.Post, $"{teams}/{team}/call", _admin, call)).Status);
        Assert.Equal(["GỌI CẤP CỨU. Nơi cần hỗ trợ: Phòng 101 (giả lập)"], Texts(await ThreadAsync(_doctor, id)));
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, $"{Base}/status", _nurse)).GetProperty("priority").GetInt32());
        Assert.True((await OkAsync(HttpMethod.Get, $"{Base}/conversations", _doctor)).EnumerateArray()
            .Single(c => c.GetProperty("id").GetGuid() == id).GetProperty("isEmergency").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Get, $"{Base}/conversations/{id}/messages", _admin)).Status);

        using (var scope = _factory.Services.CreateScope())
        {
            var audits = await scope.ServiceProvider.GetRequiredService<ConsentDbContext>().AuditLogs.Where(a => a.Action == "Chat.EmergencyCalled").ToListAsync();
            Assert.Equal("tiepdon.demo", Assert.Single(audits).UserName);
            Assert.DoesNotContain("101", audits[0].Details!, StringComparison.Ordinal);
        }

        // Sửa, xóa nhóm không đụng tới lần đã gọi; hết hạn lưu thì cả cuộc trò chuyện của lần gọi bị xóa.
        await OkAsync(HttpMethod.Put, $"{teams}/{team}", _admin, new { name = "Nhóm mới (giả lập)", memberIds = new[] { doctor } });
        var detail = (await OkAsync(HttpMethod.Get, $"{teams}/manage", _admin)).EnumerateArray().Single();
        Assert.Equal(("Nhóm mới (giả lập)", 1), (detail.GetProperty("name").GetString(), detail.GetProperty("members").GetArrayLength()));
        await OkAsync(HttpMethod.Delete, $"{teams}/{team}", _admin);
        Assert.Equal(HttpStatusCode.NotFound, (await FailAsync(HttpMethod.Post, $"{teams}/{team}/call", _clerk, new { clientId = Guid.NewGuid(), place = "x" })).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/conversations/{id}/read", _nurse, new { sequence = 1 })).Status);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE dbo.ChatConversations SET LastActivityAtUtc = DATEADD(day, -100, LastActivityAtUtc) WHERE Id = {id}");
            await db.Database.ExecuteSqlAsync($"UPDATE dbo.ChatMessages SET SentAtUtc = DATEADD(day, -100, SentAtUtc) WHERE ConversationId = {id}");
            await scope.ServiceProvider.GetRequiredService<ChatService>().PurgeExpiredAsync(CancellationToken.None);
            Assert.False(await db.ChatConversations.AnyAsync(c => c.Id == id));
        }
    }
}
