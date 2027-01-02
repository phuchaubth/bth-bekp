using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace KioskFingerprint.Helper;

/// <summary>
/// Kiểm tra mọi yêu cầu (kể cả GET /v1/status và OPTIONS) TRƯỚC khi chạm vào máy đọc, theo thứ tự:
/// <list type="number">
/// <item>Host phải đúng <c>127.0.0.1:18130</c>: chặn DNS rebinding (trang lạ trỏ tên miền của nó về 127.0.0.1).</item>
/// <item>Phải có Origin và Origin phải đúng từng ký tự địa chỉ trang kiosk khai khi cài. Origin do trình duyệt đặt, trang khác
/// không giả được.</item>
/// <item>Yêu cầu dò trước (preflight) chỉ cho GET, POST và header Content-Type.</item>
/// </list>
/// Sai điều nào thì trả 403 không kèm header CORS (trình duyệt thấy như lỗi mạng). Không bao giờ gửi
/// Access-Control-Allow-Credentials hay Origin "*". Không có mã ghép nối (quyết định 130).
/// </summary>
internal sealed class RequestGuard(RequestDelegate next, IOptions<HelperSettings> settings, RejectedRequestLog rejections)
{
    public const string RequestPrivateNetworkHeader = "Access-Control-Request-Private-Network";

    public const string AllowPrivateNetworkHeader = "Access-Control-Allow-Private-Network";

    private readonly string _allowedOrigin = settings.Value.AllowedOrigin;

    public Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var headers = context.Response.Headers;
        headers.CacheControl = "no-store";
        headers.XContentTypeOptions = "nosniff";

        if (!string.Equals(request.Host.Value, KioskFingerprintHelperProgram.ListenHost, StringComparison.Ordinal))
        {
            return RejectAsync(context, "host", request.Host.Value);
        }

        var origin = request.Headers.Origin;
        if (origin.Count != 1 || !string.Equals(origin[0], _allowedOrigin, StringComparison.Ordinal))
        {
            return RejectAsync(context, "origin", origin.Count == 0 ? null : origin.ToString());
        }

        if (HttpMethods.IsOptions(request.Method))
        {
            return PreflightAsync(context);
        }

        headers.AccessControlAllowOrigin = _allowedOrigin;
        headers.Vary = HeaderNames.Origin;
        return next(context);
    }

    private Task PreflightAsync(HttpContext context)
    {
        var request = context.Request;
        var method = request.Headers.AccessControlRequestMethod;
        if (method.Count != 1 || (method[0] != HttpMethods.Get && method[0] != HttpMethods.Post)
            || !OnlyContentType(request.Headers.AccessControlRequestHeaders))
        {
            return RejectAsync(context, "preflight", $"{method} [{request.Headers.AccessControlRequestHeaders}]");
        }

        var headers = context.Response.Headers;
        headers.AccessControlAllowOrigin = _allowedOrigin;
        headers.AccessControlAllowMethods = "GET, POST";
        headers.AccessControlAllowHeaders = HeaderNames.ContentType;
        headers.AccessControlMaxAge = "600";
        headers.Vary = HeaderNames.Origin;

        // Private Network Access (Chrome cũ): chỉ trả lời khi trình duyệt hỏi.
        if (string.Equals(request.Headers[RequestPrivateNetworkHeader].ToString(), "true", StringComparison.OrdinalIgnoreCase))
        {
            headers[AllowPrivateNetworkHeader] = "true";
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
        return Task.CompletedTask;
    }

    /// <summary>Danh sách header trang muốn gửi chỉ gồm Content-Type (hoặc rỗng).</summary>
    private static bool OnlyContentType(StringValues values)
    {
        foreach (var value in values)
        {
            foreach (var name in (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!string.Equals(name, HeaderNames.ContentType, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private Task RejectAsync(HttpContext context, string reason, string? value)
    {
        rejections.Record(reason, value);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new HelperErrorResponse(reason));
    }
}

/// <summary>
/// Đếm yêu cầu bị từ chối, ghi nhật ký nhiều nhất mỗi phút một lần (kèm lý do và Host/Origin gần nhất, đã lọc ký tự lạ) để CNTT
/// nhận ra kiosk cài sai địa chỉ trang (ví dụ cài UAT nhưng mở trang PROD) mà nhật ký không bị tràn.
/// </summary>
internal sealed class RejectedRequestLog(ILogger<RejectedRequestLog> logger, TimeProvider time) : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private const int MaxValueLength = 120;

    private readonly Lock _lock = new();
    private long _pending;
    private string _lastReason = string.Empty;
    private string _lastValue = string.Empty;
    private DateTimeOffset? _lastLoggedAt;

    public void Record(string reason, string? value)
    {
        long count;
        var shown = Sanitize(value);
        lock (_lock)
        {
            _pending++;
            _lastReason = reason;
            _lastValue = shown;
            var now = time.GetUtcNow();
            if (_lastLoggedAt is { } last && now - last < Interval)
            {
                return;
            }

            count = _pending;
            _pending = 0;
            _lastLoggedAt = now;
        }

        Write(count, reason, shown);
    }

    /// <summary>Khi dừng chương trình: ghi nốt số yêu cầu bị từ chối chưa kịp ghi.</summary>
    public void Dispose()
    {
        long count;
        string reason;
        string value;
        lock (_lock)
        {
            count = _pending;
            reason = _lastReason;
            value = _lastValue;
            _pending = 0;
        }

        if (count > 0)
        {
            Write(count, reason, value);
        }
    }

    /// <summary>Chỉ giữ ký tự ASCII in được, tối đa 120 ký tự: header do bên ngoài gửi không được làm vỡ dòng nhật ký.</summary>
    internal static string Sanitize(string? value)
    {
        if (value is null)
        {
            return "(không có)";
        }

        var text = new StringBuilder(Math.Min(value.Length, MaxValueLength));
        foreach (var c in value.AsSpan(0, Math.Min(value.Length, MaxValueLength)))
        {
            text.Append(c is >= ' ' and <= '~' ? c : '?');
        }

        return value.Length > MaxValueLength ? text.Append('…').ToString() : text.ToString();
    }

    private void Write(long count, string reason, string value) =>
        logger.LogWarning(
            "BTH-DOP DiemChi: đã từ chối {Count} yêu cầu không đúng Host 127.0.0.1:18130 hoặc không đúng địa chỉ trang kiosk; lần gần nhất: {Reason} = {Value}.",
            count,
            reason,
            value);
}
