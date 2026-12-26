using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Consent.Application.Notifications;
using Consent.Domain.Notifications;
using Consent.Infrastructure.Push;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Thông báo đẩy (quyết định 98): mã hóa RFC 8291 khớp từng byte với thư viện tham chiếu (http_ece của Mozilla), mã VAPID ký đúng,
/// chỉ gửi tới dịch vụ thông báo được phép, phân loại phản hồi. Khóa, địa chỉ đều giả lập.
/// </summary>
public sealed class WebPushTests
{
    // Bộ dữ liệu mẫu sinh bằng thư viện http_ece 1.2.0 (aes128gcm, rs 4096) với khóa và salt cố định, giả lập.
    private const string UaPub = "BAIX5hfwtkQ5KCePlpmeaaI6TywVK99tbN9m5bgCgtTtGUp968uXcS0t2jyoWqh2Wlb0X8dYWZZS8ol8ZTBuV5Q";
    private const string AsPriv = "IiIiIiIiIiIiIiIiIiIiIiIiIiIiIiIiIiIiIiIiIiI";
    private const string AsPub = "BNZak5d8qj0bCBhS_1ennkZfFmBXcwS66tUF3TpIWJzzUBheiVNy32Ih6joTdVfkc_3bZ1XwW9UHw8Uz_OnJEoU";
    private const string AuthSecret = "MzMzMzMzMzMzMzMzMzMzMw";
    private const string Salt = "RERERERERERERERERERERA";
    private const string Plaintext = "{\"title\":\"Thông báo thử\",\"body\":\"Nội dung giả lập\"}";
    private const string ExpectedBody =
        "RERERERERERERERERERERAAAEABBBNZak5d8qj0bCBhS_1ennkZfFmBXcwS66tUF3TpIWJzzUBheiVNy32Ih6joTdVfkc_3bZ1XwW9UHw8Uz_OnJEoU" +
        "6yQQesaFLBCKKPXtIkZjQbOsewoh8_3ehYEC2O52SgwAPTdNXO061tz-njFqqDVM_dGC7kCEz-AXM-cMZj7WC72X1is2hlZDtU9XIG88";

    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/gia-lap-123";

    private static ECDiffieHellman ServerKey()
    {
        var pub = Base64Url.Decode(AsPub);
        return ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Base64Url.Decode(AsPriv),
            Q = new ECPoint { X = pub[1..33], Y = pub[33..65] },
        });
    }

    [Fact]
    public void Encrypt_MatchesReferenceImplementation_ByteForByte()
    {
        using var serverKey = ServerKey();

        var body = WebPushCrypto.Encrypt(Encoding.UTF8.GetBytes(Plaintext), Base64Url.Decode(UaPub), Base64Url.Decode(AuthSecret), serverKey, Base64Url.Decode(Salt));

        Assert.Equal(ExpectedBody, Base64Url.Encode(body));
    }

    [Fact]
    public void Encrypt_UsesFreshKeyAndSalt_EachTime()
    {
        var ua = Base64Url.Decode(UaPub);
        var auth = Base64Url.Decode(AuthSecret);

        var first = WebPushCrypto.Encrypt("a"u8, ua, auth);
        var second = WebPushCrypto.Encrypt("a"u8, ua, auth);

        Assert.Equal(86 + 1 + 1 + 16, first.Length);
        Assert.Equal(WebPushCrypto.RecordSize, (int)BinaryPrimitives.ReadUInt32BigEndian(first.AsSpan(16, 4)));
        Assert.Equal(65, first[20]);
        Assert.False(first.AsSpan(0, 16).SequenceEqual(second.AsSpan(0, 16)));
        Assert.False(first.AsSpan(21, 65).SequenceEqual(second.AsSpan(21, 65)));
    }

    [Fact]
    public void Encrypt_RejectsBadKeys_AndTooLongContent()
    {
        var ua = Base64Url.Decode(UaPub);
        var auth = Base64Url.Decode(AuthSecret);

        Assert.Throws<CryptographicException>(() => WebPushCrypto.Encrypt("a"u8, ua[..64], auth));
        Assert.Throws<CryptographicException>(() => WebPushCrypto.Encrypt("a"u8, ua, auth[..15]));
        Assert.Throws<CryptographicException>(() => WebPushCrypto.Encrypt(new byte[WebPushCrypto.MaxPlaintextLength + 1], ua, auth));
        _ = WebPushCrypto.Encrypt(new byte[WebPushCrypto.MaxPlaintextLength], ua, auth);
    }

    [Fact]
    public void VapidToken_IsEs256Jwt_SignedByTheVapidKey()
    {
        var (publicKey, privateKey) = WebPushCrypto.GenerateVapidKeys();
        using var key = WebPushCrypto.ImportVapidKey(publicKey, privateKey);
        var expires = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

        var token = WebPushCrypto.VapidToken("https://fcm.googleapis.com", "mailto:quantri@example.org", expires, key);

        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        using var header = JsonDocument.Parse(Base64Url.Decode(parts[0]));
        Assert.Equal("ES256", header.RootElement.GetProperty("alg").GetString());
        using var claims = JsonDocument.Parse(Base64Url.Decode(parts[1]));
        Assert.Equal("https://fcm.googleapis.com", claims.RootElement.GetProperty("aud").GetString());
        Assert.Equal(expires.ToUnixTimeSeconds(), claims.RootElement.GetProperty("exp").GetInt64());
        Assert.Equal("mailto:quantri@example.org", claims.RootElement.GetProperty("sub").GetString());

        var pub = Base64Url.Decode(publicKey);
        using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = pub[1..33], Y = pub[33..65] } });
        var signature = Base64Url.Decode(parts[2]);
        Assert.Equal(64, signature.Length);
        Assert.True(verifier.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Fact]
    public void ImportVapidKey_RejectsMismatchedPair()
    {
        var (publicKey, _) = WebPushCrypto.GenerateVapidKeys();
        var (_, otherPrivate) = WebPushCrypto.GenerateVapidKeys();

        Assert.ThrowsAny<CryptographicException>(() => WebPushCrypto.ImportVapidKey(publicKey, otherPrivate));
        Assert.ThrowsAny<CryptographicException>(() => WebPushCrypto.ImportVapidKey(publicKey[..20], otherPrivate));
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://web.push.apple.com/QGx", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/x", true)]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=x", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/abc", false)]
    [InlineData("https://user@fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://evilfcm.googleapis.com.example.org/x", false)]
    [InlineData("https://notfcm.googleapis.com/x", false)]
    [InlineData("https://192.168.1.20/x", false)]
    [InlineData("https://localhost/x", false)]
    [InlineData("/relative", false)]
    public void OnlyKnownPushServices_AreAllowed(string endpoint, bool allowed)
    {
        using var sender = Create(new RecordingHandler(HttpStatusCode.Created));

        Assert.Equal(allowed, sender.IsAllowedEndpoint(endpoint));
    }

    [Fact]
    public void ConfiguredHosts_ReplaceTheDefaults()
    {
        var options = Settings();
        options.AllowedHosts = [" .push.example.org "];
        using var sender = Create(new RecordingHandler(HttpStatusCode.Created), options);

        Assert.True(sender.IsAllowedEndpoint("https://a.push.example.org/x"));
        Assert.False(sender.IsAllowedEndpoint(Endpoint));
    }

    [Fact]
    public async Task Send_PostsEncryptedBody_WithVapidAndUrgencyHeaders()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        using var sender = Create(handler);
        var payload = new PushPayload(PushTopics.Critical, "Kết quả nguy cấp mới", "Khoa Nội (giả lập)", "/ket-qua-nguy-cap", "critical-1", Urgent: true);

        var status = await sender.SendAsync(Target(), payload, CancellationToken.None);

        Assert.Equal(PushSendStatus.Sent, status);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(Endpoint, request.Uri);
        Assert.Equal("aes128gcm", request.ContentEncoding);
        Assert.Equal("high", request.Urgency);
        Assert.Equal("86400", request.Ttl);
        Assert.StartsWith("vapid t=", request.Authorization, StringComparison.Ordinal);
        Assert.EndsWith($", k={sender.PublicKey}", request.Authorization, StringComparison.Ordinal);
        var plaintextLength = WebPushSender.Serialize(payload).Length;
        Assert.Equal(86 + plaintextLength + 1 + 16, request.Body.Length);
        Assert.DoesNotContain("Khoa", Encoding.UTF8.GetString(request.Body), StringComparison.Ordinal);

        var token = request.Authorization["vapid t=".Length..request.Authorization.IndexOf(',', StringComparison.Ordinal)];
        using var claims = JsonDocument.Parse(Base64Url.Decode(token.Split('.')[1]));
        Assert.Equal("https://fcm.googleapis.com", claims.RootElement.GetProperty("aud").GetString());
        Assert.Equal(Now.AddHours(12).ToUnixTimeSeconds(), claims.RootElement.GetProperty("exp").GetInt64());
    }

    [Fact]
    public async Task Send_NormalUrgency_WhenNotUrgent()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK);
        using var sender = Create(handler);

        await sender.SendAsync(Target(), Payload(), CancellationToken.None);

        Assert.Equal("normal", Assert.Single(handler.Requests).Urgency);
    }

    /// <summary>Tin nhắn thường không rung dài, nhưng phải tới ngay cả khi điện thoại Android đang ngủ (quyết định 152).</summary>
    [Fact]
    public async Task Send_ChatIsHighUrgency_EvenWhenNotUrgent()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK);
        using var sender = Create(handler);

        await sender.SendAsync(Target(), Payload() with { Topic = PushTopics.Chat }, CancellationToken.None);

        Assert.Equal("high", Assert.Single(handler.Requests).Urgency);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, PushSendStatus.Sent)]
    [InlineData(HttpStatusCode.NotFound, PushSendStatus.Gone)]
    [InlineData(HttpStatusCode.Gone, PushSendStatus.Gone)]
    [InlineData(HttpStatusCode.BadRequest, PushSendStatus.Failed)]
    [InlineData(HttpStatusCode.Forbidden, PushSendStatus.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, PushSendStatus.Failed)]
    [InlineData(HttpStatusCode.Redirect, PushSendStatus.Failed)]
    [InlineData(HttpStatusCode.InternalServerError, PushSendStatus.Failed)]
    public async Task Send_ClassifiesResponses(HttpStatusCode response, PushSendStatus expected)
    {
        using var sender = Create(new RecordingHandler(response));

        Assert.Equal(expected, await sender.SendAsync(Target(), Payload(), CancellationToken.None));
    }

    [Fact]
    public async Task Send_NetworkErrorAndTimeout_AreFailed_NotThrown()
    {
        using var broken = Create(new RecordingHandler(HttpStatusCode.OK) { Throw = new HttpRequestException("mất mạng (giả lập)") });
        Assert.Equal(PushSendStatus.Failed, await broken.SendAsync(Target(), Payload(), CancellationToken.None));

        var options = Settings();
        options.TimeoutSeconds = 3;
        using var slow = Create(new RecordingHandler(HttpStatusCode.OK) { Delay = TimeSpan.FromSeconds(30) }, options);
        Assert.Equal(PushSendStatus.Failed, await slow.SendAsync(Target(), Payload(), CancellationToken.None));
    }

    [Fact]
    public async Task Send_CallerCancellation_IsNotSwallowed()
    {
        using var sender = Create(new RecordingHandler(HttpStatusCode.OK) { Delay = TimeSpan.FromSeconds(30) });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sender.SendAsync(Target(), Payload(), cts.Token));
    }

    [Fact]
    public async Task Send_NeverContactsUnknownHosts_OrBrokenKeys()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        using var sender = Create(handler);
        var offCurve = Base64Url.Encode([0x04, .. new byte[64]]);

        Assert.Equal(PushSendStatus.Gone, await sender.SendAsync(Target("https://attacker.example.org/x"), Payload(), CancellationToken.None));
        Assert.Equal(PushSendStatus.Gone, await sender.SendAsync(Target(p256dh: "khong-phai-base64!"), Payload(), CancellationToken.None));
        Assert.Equal(PushSendStatus.Gone, await sender.SendAsync(Target(p256dh: offCurve), Payload(), CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Serialize_TruncatesLongText_AndKeepsOnlyLocalPaths()
    {
        var payload = new PushPayload(PushTopics.Meetings, new string('T', 300), new string('B', 1000), "https://attacker.example.org", "tag", false);

        using var json = JsonDocument.Parse(WebPushSender.Serialize(payload));

        Assert.Equal(WebPushSender.TitleMaxLength, json.RootElement.GetProperty("title").GetString()!.Length);
        Assert.Equal(WebPushSender.BodyMaxLength, json.RootElement.GetProperty("body").GetString()!.Length);
        Assert.Equal("/", json.RootElement.GetProperty("url").GetString());
        Assert.Equal("meetings", json.RootElement.GetProperty("topic").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("badge").ValueKind);
        Assert.Equal(7, JsonDocument.Parse(WebPushSender.Serialize(payload with { Badge = 7 })).RootElement.GetProperty("badge").GetInt32());
        Assert.Equal("/", JsonDocument.Parse(WebPushSender.Serialize(payload with { Url = "//attacker.example.org" })).RootElement.GetProperty("url").GetString());
        Assert.Equal("/phong-hop", JsonDocument.Parse(WebPushSender.Serialize(payload with { Url = "/phong-hop" })).RootElement.GetProperty("url").GetString());
    }

    [Theory]
    [InlineData(null, null, "mailto:a@example.org", 15, true, false)]
    [InlineData("ok", "ok", "mailto:a@example.org", 15, true, true)]
    [InlineData("ok", "ok", "mailto:", 15, false, true)]
    [InlineData("ok", "ok", "http://example.org", 15, false, true)]
    [InlineData("ok", "ok", "https://example.org", 2, true, true)]
    public void Options_Validation(string? pub, string? priv, string subject, int timeout, bool validSubject, bool enabled)
    {
        var (publicKey, privateKey) = WebPushCrypto.GenerateVapidKeys();
        var options = new WebPushOptions
        {
            PublicKey = pub is null ? null : publicKey,
            PrivateKey = priv is null ? null : privateKey,
            Subject = subject,
            TimeoutSeconds = timeout,
        };

        Assert.Equal(enabled, options.IsEnabled);
        Assert.Equal(validSubject, options.HasValidSubject);
        Assert.Equal(timeout is >= 3 and <= 120, options.HasValidTimeout);
        Assert.Equal(enabled, options.HasValidKeys);
        Assert.False(new WebPushOptions { PublicKey = publicKey, PrivateKey = publicKey }.HasValidKeys);
        Assert.False(new WebPushOptions { PublicKey = publicKey, PrivateKey = WebPushCrypto.GenerateVapidKeys().PrivateKey }.HasValidKeys);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private static WebPushOptions Settings()
    {
        var (publicKey, privateKey) = WebPushCrypto.GenerateVapidKeys();
        return new WebPushOptions { PublicKey = publicKey, PrivateKey = privateKey, Subject = "mailto:quantri@example.org" };
    }

    private static WebPushSender Create(HttpMessageHandler handler, WebPushOptions? options = null) =>
        new(Options.Create(options ?? Settings()), new WebPushHttp(handler), new FixedTime(Now));

    private static PushTarget Target(string endpoint = Endpoint, string p256dh = UaPub) => new(endpoint, p256dh, AuthSecret);

    private static PushPayload Payload() => new(PushTopics.Personnel, "Đơn nghỉ phép chờ duyệt", "Khoa Nội (giả lập)", "/nghi-phep", "leave-1");

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed record Sent(HttpMethod Method, string Uri, string? ContentEncoding, string? Urgency, string? Ttl, string Authorization, byte[] Body);

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public List<Sent> Requests { get; } = [];

        public Exception? Throw { get; init; }

        public TimeSpan Delay { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Throw is not null)
            {
                throw Throw;
            }

            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            Requests.Add(new Sent(
                request.Method,
                request.RequestUri!.ToString(),
                request.Content!.Headers.ContentEncoding.SingleOrDefault(),
                request.Headers.TryGetValues("Urgency", out var u) ? u.Single() : null,
                request.Headers.TryGetValues("TTL", out var t) ? t.Single() : null,
                request.Headers.GetValues("Authorization").Single(),
                await request.Content.ReadAsByteArrayAsync(cancellationToken)));
            return new HttpResponseMessage(status);
        }
    }
}
