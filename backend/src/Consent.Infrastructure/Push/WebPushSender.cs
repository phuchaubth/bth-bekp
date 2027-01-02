using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Consent.Application.Notifications;
using Consent.Domain.Notifications;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Push;

/// <summary>HttpClient riêng cho thông báo đẩy: không tự theo chuyển hướng (chỉ gửi tới đúng địa chỉ đã kiểm tra).</summary>
public sealed class WebPushHttp(HttpMessageHandler handler) : IDisposable
{
    public HttpClient Client { get; } = new(handler, disposeHandler: true);

    public static WebPushHttp CreateDefault() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });

    public void Dispose() => Client.Dispose();
}

/// <summary>
/// Gửi thông báo đẩy chuẩn Web Push (RFC 8030) tới dịch vụ thông báo của trình duyệt (quyết định 98). Nội dung mã hóa đầu-cuối (RFC 8291):
/// Google, Apple chỉ chuyển tiếp, không đọc được. Kết quả nguy cấp gửi với <c>Urgency: high</c> để điện thoại nhận ngay.
/// </summary>
public sealed class WebPushSender : IPushSender, IDisposable
{
    public const int TitleMaxLength = 100;
    public const int BodyMaxLength = 300;

    /// <summary>Thời gian dịch vụ thông báo giữ thông báo khi điện thoại tắt máy, mất mạng.</summary>
    public static readonly TimeSpan TimeToLive = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly WebPushOptions _options;
    private readonly WebPushHttp _http;
    private readonly TimeProvider _time;
    private readonly ECDsa _signingKey;
    private readonly IReadOnlyList<string> _allowedHosts;

    public WebPushSender(IOptions<WebPushOptions> options, WebPushHttp http, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _http = http;
        _time = time;
        _signingKey = WebPushCrypto.ImportVapidKey(_options.PublicKey!, _options.PrivateKey!);
        _allowedHosts = _options.EffectiveAllowedHosts;
        PublicKey = _options.PublicKey!.Trim().TrimEnd('=');
    }

    public bool IsEnabled => true;

    public string? PublicKey { get; }

    public bool IsAllowedEndpoint(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort
            || !string.IsNullOrEmpty(uri.UserInfo) || uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        var host = uri.IdnHost.ToLowerInvariant();
        return _allowedHosts.Any(allowed => host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal));
    }

    public async Task<PushSendStatus> SendAsync(PushTarget target, PushPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(payload);
        if (!IsAllowedEndpoint(target.Endpoint)
            || !Base64Url.TryDecode(target.P256dh, out var userAgentKey)
            || !Base64Url.TryDecode(target.Auth, out var authSecret))
        {
            return PushSendStatus.Gone;
        }

        var endpoint = new Uri(target.Endpoint);
        byte[] body;
        try
        {
            body = WebPushCrypto.Encrypt(Serialize(payload), userAgentKey, authSecret);
        }
        catch (CryptographicException)
        {
            // Khóa của trình duyệt hỏng (không phải điểm P-256 hợp lệ): đăng ký này không bao giờ nhận được, xóa đi.
            return PushSendStatus.Gone;
        }

        var audience = endpoint.GetLeftPart(UriPartial.Authority);
        var token = WebPushCrypto.VapidToken(audience, _options.Subject!, _time.GetUtcNow().AddHours(12), _signingKey);

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("Authorization", $"vapid t={token}, k={PublicKey}");
        request.Headers.TryAddWithoutValidation("TTL", ((int)TimeToLive.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation("Urgency", payload.Urgent || payload.Topic == PushTopics.Chat ? "high" : "normal");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        try
        {
            using var response = await _http.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            return Classify(response.StatusCode);
        }
        catch (HttpRequestException)
        {
            return PushSendStatus.Failed;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PushSendStatus.Failed;
        }
    }

    /// <summary>2xx đã nhận; 404, 410 địa chỉ nhận không còn; còn lại (400, 403 sai khóa VAPID, 413, 429, 5xx…) là lỗi.</summary>
    public static PushSendStatus Classify(HttpStatusCode status) => (int)status switch
    {
        >= 200 and < 300 => PushSendStatus.Sent,
        404 or 410 => PushSendStatus.Gone,
        _ => PushSendStatus.Failed,
    };

    /// <summary>Nội dung JSON trình duyệt nhận (service worker hiện thông báo): tiêu đề, nội dung, đường dẫn, tag, loại.</summary>
    public static byte[] Serialize(PushPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var url = payload.Url.StartsWith('/') && !payload.Url.StartsWith("//", StringComparison.Ordinal) ? payload.Url : "/";
        return JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                title = Truncate(payload.Title, TitleMaxLength),
                body = Truncate(payload.Body, BodyMaxLength),
                url,
                tag = Truncate(payload.Tag, 64),
                topic = PushSubscriptionService.TopicList(payload.Topic).FirstOrDefault() ?? "critical",
                urgent = payload.Urgent,
                badge = payload.Badge,
            },
            Json);
    }

    public void Dispose() => _signingKey.Dispose();

    private static string Truncate(string value, int max) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= max ? value : value[..(max - 1)] + "…";
}
