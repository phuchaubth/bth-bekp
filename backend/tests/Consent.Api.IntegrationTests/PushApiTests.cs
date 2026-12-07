using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Notifications;
using Consent.Domain.Notifications;
using Consent.Infrastructure.Push;
using Microsoft.Data.SqlClient;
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

    private sealed record PushRequest(string Uri, string? ContentEncoding, string? Urgency, string Authorization);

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
                request.Headers.GetValues("Authorization").Single()));
            _arrived.Release();
            return Task.FromResult(new HttpResponseMessage(Status.TryGetValue(uri, out var status) ? status : HttpStatusCode.Created));
        }
    }
}
