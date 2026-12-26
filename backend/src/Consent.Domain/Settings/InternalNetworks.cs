using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Consent.Domain.Settings;

/// <summary>
/// Dải địa chỉ mạng của bệnh viện (quyết định 80): máy có địa chỉ trong các dải này là máy trong bệnh viện. Quản trị nhập mỗi dải
/// một dòng: cả dải (<c>192.168.0.0/16</c>, <c>10.10.5.0/24</c>, IPv6 <c>fd00:1::/64</c>) hoặc một máy (<c>10.10.5.7</c>).
/// Ghi địa chỉ có phần máy khác 0 (<c>192.168.1.5/24</c>) thì hiểu là cả dải chứa nó (<c>192.168.1.0/24</c>).
/// </summary>
public static class InternalNetworks
{
    /// <summary>Số dải tối đa (gộp các dải liền nhau thành dải lớn hơn nếu cần nhiều hơn).</summary>
    public const int MaxEntries = 20;

    /// <summary>Độ dài tối đa của một dòng quản trị nhập (dài nhất là IPv6 đầy đủ kèm /128).</summary>
    public const int MaxEntryLength = 50;

    /// <summary>Phân tách các dải khi lưu vào một dòng cấu hình.</summary>
    public const char Separator = ',';

    /// <summary>
    /// Đọc từng dòng quản trị nhập (bỏ dòng trống, bỏ dải trùng, giữ thứ tự). Lỗi ghi theo số thứ tự dòng (tính cả dòng trống) để
    /// quản trị sửa đúng chỗ.
    /// </summary>
    public static (IReadOnlyList<IPNetwork> Networks, IReadOnlyList<string> Errors) Parse(IEnumerable<string?> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var networks = new List<IPNetwork>();
        var errors = new List<string>();
        var line = 0;
        foreach (var raw in entries)
        {
            line++;
            var entry = raw?.Trim() ?? string.Empty;
            if (entry.Length == 0)
            {
                continue;
            }

            if (TryParse(entry, out var network, out var error))
            {
                if (!networks.Contains(network))
                {
                    networks.Add(network);
                }
            }
            else
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"Dòng {line} “{Shorten(entry)}”: {error}"));
            }
        }

        if (errors.Count == 0 && networks.Count > MaxEntries)
        {
            errors.Add($"Tối đa {MaxEntries} dải: gộp các dải liền nhau thành dải lớn hơn (ví dụ 10.10.0.0/16 thay cho các dải 10.10.x.0/24).");
        }

        return (networks, errors);
    }

    /// <summary>Một dải hoặc một địa chỉ; <paramref name="error"/> là lý do (tiếng Việt) khi không đọc được.</summary>
    public static bool TryParse(string? entry, out IPNetwork network, out string? error)
    {
        network = default;
        var text = entry?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > MaxEntryLength)
        {
            error = "không phải địa chỉ hoặc dải địa chỉ IP.";
            return false;
        }

        if (text.Any(c => c is ',' or ';' || char.IsWhiteSpace(c)))
        {
            error = "mỗi dòng chỉ ghi một dải (xuống dòng để thêm dải khác).";
            return false;
        }

        var slash = text.IndexOf('/', StringComparison.Ordinal);
        var addressText = slash < 0 ? text : text[..slash];
        if (!TryParseAddress(addressText, out var address))
        {
            error = "không phải địa chỉ IP (IPv4 ghi đủ 4 số, ví dụ 192.168.1.0/24).";
            return false;
        }

        var maxPrefix = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        var prefix = maxPrefix;
        if (slash >= 0)
        {
            var prefixText = text[(slash + 1)..];
            if (prefixText.Length is 0 or > 3 || !prefixText.All(char.IsAsciiDigit)
                || !int.TryParse(prefixText, NumberStyles.None, CultureInfo.InvariantCulture, out prefix) || prefix > maxPrefix)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"số sau dấu “/” phải từ 1 đến {maxPrefix}.");
                return false;
            }
        }

        if (prefix == 0)
        {
            error = "dải /0 là mọi địa chỉ trên Internet, không phải mạng của bệnh viện.";
            return false;
        }

        if (IPAddress.IsLoopback(address))
        {
            error = "địa chỉ máy chủ tự gọi chính nó (127.x.x.x, ::1) không dùng được: nếu IIS chưa chuyển địa chỉ máy người dùng thì "
                + "mọi người đều có địa chỉ này và giới hạn không còn tác dụng.";
            return false;
        }

        network = new IPNetwork(Mask(address, prefix), prefix);
        error = null;
        return true;
    }

    /// <summary>Dạng lưu và hiển thị: một máy ghi địa chỉ (không có /32, /128), cả dải ghi địa chỉ dải/số bit.</summary>
    public static string Format(IPNetwork network)
    {
        var full = network.BaseAddress.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        return network.PrefixLength == full ? network.BaseAddress.ToString() : network.ToString();
    }

    /// <summary>Dạng lưu trong một dòng cấu hình: các dải nối bằng dấu phẩy.</summary>
    public static string Join(IEnumerable<IPNetwork> networks) => string.Join(Separator, networks.Select(Format));

    /// <summary>Đọc dòng cấu hình đã lưu (dải hỏng, nếu ai sửa tay trong CSDL, thì bỏ qua).</summary>
    public static IReadOnlyList<IPNetwork> ReadStored(string? stored)
    {
        var result = new List<IPNetwork>();
        foreach (var part in (stored ?? string.Empty).Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParse(part, out var network, out _) && !result.Contains(network))
            {
                result.Add(network);
            }
        }

        return result;
    }

    /// <summary>
    /// Địa chỉ có thuộc một trong các dải không. Địa chỉ IPv4 viết dạng IPv6 (<c>::ffff:10.0.0.5</c>, khi máy chủ nhận kết nối IPv6)
    /// được đổi về IPv4 trước khi so. Không biết địa chỉ thì coi như ngoài bệnh viện.
    /// </summary>
    public static bool Contains(IEnumerable<IPNetwork> networks, IPAddress? address)
    {
        ArgumentNullException.ThrowIfNull(networks);
        if (address is null)
        {
            return false;
        }

        var normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return networks.Any(n => n.Contains(normalized));
    }

    /// <summary>
    /// IPv4 phải đủ 4 số thập phân (IPAddress.TryParse nhận cả "10.1" là 10.0.0.1, dễ nhầm); IPv6 không có phần zone (<c>%eth0</c>).
    /// </summary>
    private static bool TryParseAddress(string text, out IPAddress address)
    {
        address = IPAddress.None;
        if (text.Contains(':', StringComparison.Ordinal))
        {
            if (text.Contains('%', StringComparison.Ordinal) || !IPAddress.TryParse(text, out var v6)
                || v6.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return false;
            }

            address = v6.IsIPv4MappedToIPv6 ? v6.MapToIPv4() : v6;
            return true;
        }

        var parts = text.Split('.');
        if (parts.Length != 4 || parts.Any(p => p.Length is 0 or > 3 || !p.All(char.IsAsciiDigit)
            || int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture) > 255))
        {
            return false;
        }

        address = IPAddress.Parse(text);
        return true;
    }

    /// <summary>Xóa phần máy (các bit sau <paramref name="prefix"/>) để được địa chỉ đầu dải.</summary>
    private static IPAddress Mask(IPAddress address, int prefix)
    {
        var bytes = address.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++)
        {
            var keep = Math.Clamp(prefix - (i * 8), 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - keep));
        }

        return new IPAddress(bytes);
    }

    private static string Shorten(string entry) => entry.Length <= MaxEntryLength ? entry : entry[..MaxEntryLength] + "…";
}
