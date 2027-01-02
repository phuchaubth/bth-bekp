using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace KioskFingerprint.Helper;

/// <summary>
/// Chuẩn hóa địa chỉ trang kiosk khai khi cài (<c>Helper:AllowedOrigin</c>) về đúng dạng trình duyệt gửi trong header Origin
/// (ISS-16): <c>https://host[:port]</c>, host chữ thường, bỏ cổng mặc định :443, tên miền tiếng Việt đổi sang punycode. Từ chối
/// đường dẫn, dấu ?, dấu #, tên đăng nhập, ký tự đại diện. Origin của yêu cầu so khớp từng ký tự với giá trị đã chuẩn hóa này.
/// D16: nhận đúng những địa chỉ hàm ConvertTo-DiaChiKiosk của script cài (deploy/kiosk/cai-dat-diem-chi.ps1) nhận và cho cùng
/// kết quả: mỗi bước dưới đây làm như một bước của hàm đó, bằng cùng hàm .NET, cùng biểu thức chính quy. Giá trị khác bị từ
/// chối (cấu hình sai, mã thoát 2); không bao giờ ném lỗi. Môi trường Development nhận thêm http cho localhost, 127.0.0.1,
/// [::1] (trang chạy bằng Vite, máy đọc giả lập trên máy phát triển) theo quy tắc cũ.
/// </summary>
internal static partial class OriginNormalizer
{
    public const string MissingMessage =
        "Thiếu Helper:AllowedOrigin: địa chỉ trang kiosk khai khi cài (ví dụ https://phieudongthuan.benhvien.example). Chạy lại script cài trên kiosk.";

    public const string InvalidMessage =
        "Helper:AllowedOrigin không hợp lệ: chỉ ghi https://tên-máy-chủ hoặc https://tên-máy-chủ:cổng, không có đường dẫn, dấu ?, dấu #, tên đăng nhập hay ký tự đại diện.";

    public const string HttpsMessage =
        "Helper:AllowedOrigin phải dùng https. Địa chỉ http chỉ dùng trên máy phát triển (môi trường Development, localhost hoặc 127.0.0.1).";

    /// <summary>
    /// Chuẩn hóa <paramref name="value"/>. <paramref name="development"/>: nhận thêm http cho localhost/127.0.0.1 (trang chạy
    /// bằng Vite trên máy phát triển).
    /// </summary>
    public static bool TryNormalize(string? value, bool development, out string origin, out string error)
    {
        origin = string.Empty;
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            error = MissingMessage;
            return false;
        }

        var parts = SchemeAndRest().Match(text);
        var scheme = parts.Success ? parts.Groups["scheme"].Value.ToLowerInvariant() : string.Empty;
        if (scheme == Uri.UriSchemeHttp)
        {
            if (development)
            {
                return TryNormalizeLocalHttp(text, out origin, out error);
            }

            error = HttpsMessage;
            return false;
        }

        if (scheme != Uri.UriSchemeHttps || NormalizeAuthority(parts.Groups["rest"].Value) is not { } authority)
        {
            error = InvalidMessage;
            return false;
        }

        origin = Uri.UriSchemeHttps + "://" + authority;
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Phần sau "https://" thành tên máy chủ (punycode chữ thường, IPv4 a.b.c.d hoặc [IPv6] như .NET viết) và cổng nếu khác 443;
    /// null nếu sai.
    /// </summary>
    private static string? NormalizeAuthority(string rest)
    {
        // Sau tên máy chủ chỉ được có một dấu "/" hoặc không có gì, xét trên chuỗi gốc (Uri tự rút gọn "/./", "/%2e%2e/" thành
        // "/"). So từng ký tự (Ordinal) như script ([string]::Equals với Ordinal): dấu "/" theo sau là bất kỳ ký tự nào, kể cả ký
        // tự mà phép so theo văn hóa bỏ qua (U+00AD, U+200B...), đều bị từ chối.
        var authority = rest;
        var cut = rest.AsSpan().IndexOfAny("/?#\\");
        if (cut >= 0)
        {
            if (!string.Equals(rest[cut..], "/", StringComparison.Ordinal))
            {
                return null;
            }

            authority = rest[..cut];
        }

        // Từ chối thêm: ký tự trình duyệt và .NET có thể đổi khác nhau (ß, ς, ký tự nối vô hình, dấu chấm không phải ASCII).
        if (authority.Length == 0 || UnsafeHostCharacter().IsMatch(authority))
        {
            return null;
        }

        string host;
        Group port;
        var ipv6 = Ipv6Authority().Match(authority);
        var named = NamedAuthority().Match(authority);
        if (ipv6.Success)
        {
            // IPv6 chỉ nhận dạng số thập lục phân và không phải địa chỉ IPv4 viết dạng IPv6 (::ffff:192.0.2.1): trình duyệt và
            // .NET viết lại các địa chỉ đó mỗi bên một kiểu.
            if (!IPAddress.TryParse(ipv6.Groups["ip"].Value, out var address) || address.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return null;
            }

            var written = address.ToString();
            if (written.Contains('.', StringComparison.Ordinal))
            {
                return null;
            }

            host = "[" + written + "]";
            port = ipv6.Groups["port"];
        }
        else if (named.Success)
        {
            if (ToAscii(named.Groups["name"].Value) is not { } name || !IsHostName(name))
            {
                return null;
            }

            host = name;
            port = named.Groups["port"];
        }
        else
        {
            return null;
        }

        return port.Success ? WithPort(host, port.Value) : host;
    }

    /// <summary>Tên máy chủ chữ thường đổi sang punycode (IdnMapping mặc định, như script); null nếu IdnMapping từ chối.</summary>
    private static string? ToAscii(string name)
    {
        try
        {
            return new IdnMapping().GetAscii(name.ToLowerInvariant()).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            // Nhãn rỗng, nhãn quá dài, punycode sai, ký tự nối vô hình sai chỗ...: Uri.IdnHost ném lỗi với các tên này.
            return null;
        }
    }

    /// <summary>
    /// Nhãn cuối là số (10, 0x7f) thì trình duyệt và .NET coi tên máy chủ là địa chỉ IPv4: chỉ nhận dạng a.b.c.d chuẩn (0–255,
    /// không có số 0 ở đầu), không nhận dạng viết gọn, bát phân hay thập lục phân (mỗi bên đổi một kiểu). Còn lại là tên miền:
    /// nhãn chỉ có chữ thường, số và dấu gạch (không ở đầu hay cuối nhãn), mỗi nhãn tối đa 63 ký tự, cả tên tối đa 253 ký tự,
    /// không có nhãn rỗng hay dấu chấm ở cuối.
    /// </summary>
    private static bool IsHostName(string name)
    {
        var lastLabel = name[(name.LastIndexOf('.') + 1)..];
        return NumericLabel().IsMatch(lastLabel) ? DottedQuad().IsMatch(name) : DnsName().IsMatch(name);
    }

    /// <summary>Cổng 1–65535 (số 0 ở đầu được, tối đa 10 chữ số); bỏ :443.</summary>
    private static string? WithPort(string host, string digits)
    {
        if (digits.Length > 10)
        {
            return null;
        }

        var number = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        return number switch
        {
            < 1 or > 65535 => null,
            443 => host,
            _ => host + ":" + number.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// Development: http chỉ cho localhost, 127.0.0.1, [::1] (trang chạy bằng Vite, máy đọc giả lập trên máy phát triển). Quy tắc
    /// cũ dựa trên <see cref="Uri"/>, giữ nguyên.
    /// </summary>
    private static bool TryNormalizeLocalHttp(string text, out string origin, out string error)
    {
        origin = string.Empty;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
            || uri.Port is < 1 or > 65535
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || HasPath(text))
        {
            error = InvalidMessage;
            return false;
        }

        if (!uri.IsLoopback)
        {
            error = HttpsMessage;
            return false;
        }

        string host;
        try
        {
            // Uri đã đổi scheme, host sang chữ thường; IdnHost là punycode (IPv6 giữ dấu ngoặc vuông như trình duyệt gửi).
            host = uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost.ToLowerInvariant();
        }
        catch (UriFormatException)
        {
            error = InvalidMessage;
            return false;
        }

        origin = uri.IsDefaultPort ? $"{uri.Scheme}://{host}" : $"{uri.Scheme}://{host}:{uri.Port}";
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Sau phần tên máy chủ chỉ được có một dấu "/" hoặc không có gì: Uri tự rút gọn "/./", "/%2e%2e/" thành "/" nên phải xem
    /// trên chuỗi gốc.
    /// </summary>
    private static bool HasPath(string text)
    {
        var start = text.IndexOf("://", StringComparison.Ordinal);
        if (start < 0)
        {
            return true;
        }

        var rest = text.AsSpan(start + 3);
        var cut = rest.IndexOfAny("/?#\\");
        return cut >= 0 && !rest[cut..].SequenceEqual("/");
    }

    // Các biểu thức chính quy chép nguyên từ ConvertTo-DiaChiKiosk. Toán tử -match của PowerShell không phân biệt hoa thường
    // (ẞ cũng bị từ chối như ß); [regex]::Match, -cmatch, -cnotmatch phân biệt hoa thường.
    [GeneratedRegex(@"^(?<scheme>[A-Za-z][A-Za-z0-9+.\-]*)://(?<rest>.*)\z", RegexOptions.Singleline)]
    private static partial Regex SchemeAndRest();

    [GeneratedRegex(@"[@%*\s\x00-\x1F\x7F\u00DF\u03C2\u200C\u200D\u3002\uFF0E\uFF61]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeHostCharacter();

    [GeneratedRegex(@"^\[(?<ip>[0-9A-Fa-f:]+)\](:(?<port>[0-9]+))?\z")]
    private static partial Regex Ipv6Authority();

    [GeneratedRegex(@"^(?<name>[^:\[\]]+)(:(?<port>[0-9]+))?\z")]
    private static partial Regex NamedAuthority();

    [GeneratedRegex(@"^([0-9]+|0x[0-9a-f]*)\z")]
    private static partial Regex NumericLabel();

    [GeneratedRegex(@"^((25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])\.){3}(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])\z")]
    private static partial Regex DottedQuad();

    [GeneratedRegex(@"^(?=.{1,253}\z)[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*\z")]
    private static partial Regex DnsName();
}
