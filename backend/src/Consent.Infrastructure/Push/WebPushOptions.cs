using System.Security.Cryptography;
using Consent.Domain.Notifications;

namespace Consent.Infrastructure.Push;

/// <summary>
/// Thông báo đẩy (mục <c>WebPush</c>, quyết định 98). Mặc định tắt. Bật: đặt cặp khóa VAPID (tạo bằng lệnh
/// <c>dotnet Consent.Api.dll --tao-khoa-thong-bao</c>) và địa chỉ liên hệ qua biến môi trường <c>WebPush__PublicKey</c>,
/// <c>WebPush__PrivateKey</c>, <c>WebPush__Subject</c>. Máy chủ phải ra được Internet tới các dịch vụ thông báo trong
/// <see cref="AllowedHosts"/> (HTTPS, cổng 443).
/// </summary>
public sealed class WebPushOptions
{
    public const string SectionName = "WebPush";

    /// <summary>Dịch vụ thông báo của Google (Chrome, Android), Apple (Safari, iPhone), Mozilla (Firefox), Microsoft (Edge).</summary>
    public static readonly IReadOnlyList<string> DefaultAllowedHosts =
        ["fcm.googleapis.com", "push.apple.com", "push.services.mozilla.com", "notify.windows.com"];

    /// <summary>Khóa công khai P-256 dạng không nén (65 byte), Base64url.</summary>
    public string? PublicKey { get; set; }

    /// <summary>Khóa bí mật P-256 (32 byte), Base64url. Chỉ đặt bằng biến môi trường.</summary>
    public string? PrivateKey { get; set; }

    /// <summary>Địa chỉ liên hệ gửi kèm cho dịch vụ thông báo: <c>mailto:…</c> hoặc <c>https://…</c> (RFC 8292).</summary>
    public string? Subject { get; set; }

    /// <summary>Tên miền dịch vụ thông báo được phép (đúng tên hoặc tên miền con). Để trống là dùng <see cref="DefaultAllowedHosts"/>.</summary>
    public List<string> AllowedHosts { get; set; } = [];

    public int TimeoutSeconds { get; set; } = 15;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(PublicKey) || !string.IsNullOrWhiteSpace(PrivateKey);

    public IReadOnlyList<string> EffectiveAllowedHosts =>
        AllowedHosts is { Count: > 0 }
            ? [.. AllowedHosts.Select(h => h.Trim().TrimStart('.').ToLowerInvariant()).Where(h => h.Length > 0)]
            : DefaultAllowedHosts;

    /// <summary>Cặp khóa đúng định dạng và khóa công khai đúng là của khóa bí mật (dán nhầm khóa báo ngay lúc khởi động).</summary>
    public bool HasValidKeys
    {
        get
        {
            if (string.IsNullOrWhiteSpace(PublicKey) || string.IsNullOrWhiteSpace(PrivateKey))
            {
                return false;
            }

            try
            {
                using var key = WebPushCrypto.ImportVapidKey(PublicKey, PrivateKey);
                return true;
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }

    public bool HasValidSubject =>
        Subject is { } s
        && (s.StartsWith("mailto:", StringComparison.Ordinal) && s.Length > 8
            || Uri.TryCreate(s, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps);

    public bool HasValidTimeout => TimeoutSeconds is >= 3 and <= 120;
}
