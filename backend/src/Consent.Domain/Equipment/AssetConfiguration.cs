using System.Net;
using System.Net.Sockets;
using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>
/// Cấu hình hiện tại của thiết bị (tên máy, địa chỉ mạng, phần cứng, phần mềm). Thay cấu hình thì ghi lịch sử các trường đổi.
/// Mọi trường đều tùy chọn: thiết bị không phải máy tính (máy in, UPS…) thường chỉ có địa chỉ IP hoặc để trống.
/// </summary>
public sealed class AssetConfiguration : IEquatable<AssetConfiguration>
{
    public const int HostnameMaxLength = 63;
    public const int IpAddressMaxLength = 45;
    public const int MacAddressMaxLength = 17;
    public const int CpuMaxLength = 150;
    public const int RamMaxLength = 50;
    public const int StorageMaxLength = 150;
    public const int OperatingSystemMaxLength = 100;
    public const int LicenseMaxLength = 100;
    public const int SoftwareMaxLength = 500;

    /// <summary>Chi tiết cấu hình (quyết định 72): vừa cột nvarchar(4000); báo cáo của công cụ lấy cấu hình máy khoảng 1.000–3.000 ký tự.</summary>
    public const int DetailMaxLength = 4000;

    private AssetConfiguration()
    {
    }

    public string? Hostname { get; private set; }

    public string? IpAddress { get; private set; }

    /// <summary>Địa chỉ MAC viết hoa, cách nhau bằng dấu hai chấm (<c>AA:BB:CC:DD:EE:FF</c>).</summary>
    public string? MacAddress { get; private set; }

    public string? Cpu { get; private set; }

    public string? Ram { get; private set; }

    public string? Storage { get; private set; }

    public string? OperatingSystem { get; private set; }

    /// <summary>Bản quyền hệ điều hành, Office.</summary>
    public string? License { get; private set; }

    /// <summary>Phần mềm đã cài (ghi tóm tắt).</summary>
    public string? Software { get; private set; }

    /// <summary>
    /// Chi tiết cấu hình nhiều dòng (quyết định 72): bo mạch, BIOS, từng thanh RAM, từng ổ, card màn hình, các card mạng…, nhập tay
    /// hoặc dán từ công cụ lấy cấu hình máy.
    /// </summary>
    public string? Detail { get; private set; }

    /// <summary>Cấu hình trống (mỗi lần một đối tượng mới: EF lưu cấu hình theo từng tài sản).</summary>
    public static AssetConfiguration Empty => new();

    /// <summary>Tên hiển thị các trường, theo thứ tự hiện trên màn hình (dùng khi ghi lịch sử thay đổi).</summary>
    public static IReadOnlyList<(string Key, string Label)> Fields { get; } =
    [
        (nameof(Hostname), "Tên máy"),
        (nameof(IpAddress), "Địa chỉ IP"),
        (nameof(MacAddress), "Địa chỉ MAC"),
        (nameof(Cpu), "CPU"),
        (nameof(Ram), "RAM"),
        (nameof(Storage), "Ổ cứng"),
        (nameof(OperatingSystem), "Hệ điều hành"),
        (nameof(License), "Bản quyền HĐH/Office"),
        (nameof(Software), "Phần mềm cài đặt"),
        (nameof(Detail), "Chi tiết cấu hình"),
    ];

    public static AssetConfiguration Create(
        string? hostname,
        string? ipAddress,
        string? macAddress,
        string? cpu,
        string? ram,
        string? storage,
        string? operatingSystem,
        string? license,
        string? software,
        string? detail = null)
    {
        var ip = EquipmentText.Optional(ipAddress, IpAddressMaxLength, "Địa chỉ IP");
        if (ip is not null && !IsIpAddress(ip))
        {
            throw new DomainException("Địa chỉ IP không đúng dạng (ví dụ 192.168.1.20).");
        }

        return new AssetConfiguration
        {
            Hostname = EquipmentText.Optional(hostname, HostnameMaxLength, "Tên máy"),
            IpAddress = ip,
            MacAddress = NormalizeMac(EquipmentText.Optional(macAddress, MacAddressMaxLength, "Địa chỉ MAC")),
            Cpu = EquipmentText.Optional(cpu, CpuMaxLength, "CPU"),
            Ram = EquipmentText.Optional(ram, RamMaxLength, "RAM"),
            Storage = EquipmentText.Optional(storage, StorageMaxLength, "Ổ cứng"),
            OperatingSystem = EquipmentText.Optional(operatingSystem, OperatingSystemMaxLength, "Hệ điều hành"),
            License = EquipmentText.Optional(license, LicenseMaxLength, "Bản quyền"),
            Software = EquipmentText.Multiline(software, SoftwareMaxLength, "Phần mềm cài đặt"),
            Detail = EquipmentText.Multiline(detail, DetailMaxLength, "Chi tiết cấu hình"),
        };
    }

    public string? ValueOf(string key) => key switch
    {
        nameof(Hostname) => Hostname,
        nameof(IpAddress) => IpAddress,
        nameof(MacAddress) => MacAddress,
        nameof(Cpu) => Cpu,
        nameof(Ram) => Ram,
        nameof(Storage) => Storage,
        nameof(OperatingSystem) => OperatingSystem,
        nameof(License) => License,
        nameof(Software) => Software,
        nameof(Detail) => Detail,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Trường cấu hình không có."),
    };

    /// <summary>Các trường khác nhau giữa hai cấu hình: (tên hiển thị, giá trị cũ, giá trị mới).</summary>
    public IReadOnlyList<FieldChange> Compare(AssetConfiguration other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return
        [
            .. Fields
                .Where(f => !string.Equals(ValueOf(f.Key), other.ValueOf(f.Key), StringComparison.Ordinal))
                .Select(f => new FieldChange(f.Key, f.Label, ValueOf(f.Key), other.ValueOf(f.Key))),
        ];
    }

    public bool Equals(AssetConfiguration? other) => other is not null && Compare(other).Count == 0;

    public override bool Equals(object? obj) => Equals(obj as AssetConfiguration);

    public override int GetHashCode() => HashCode.Combine(Hostname, IpAddress, MacAddress, Cpu, Ram, Storage, OperatingSystem, License);

    /// <summary>Địa chỉ IPv4 đủ 4 phần (192.168.1.20) hoặc IPv6.</summary>
    public static bool IsIpAddress(string value) =>
        IPAddress.TryParse(value, out var address)
        && (address.AddressFamily == AddressFamily.InterNetworkV6 || value.Count(c => c == '.') == 3);

    /// <summary>Địa chỉ MAC đủ 12 chữ số hệ 16, cách nhau bằng <c>: - .</c> hoặc liền nhau.</summary>
    public static bool IsMacAddress(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var hex = MacDigits(value);
        return hex.Length == 12 && hex.All(Uri.IsHexDigit);
    }

    /// <summary>Nhận <c>aa-bb-cc-dd-ee-ff</c>, <c>aabb.ccdd.eeff</c>, <c>aabbccddeeff</c>; trả về dạng <c>AA:BB:CC:DD:EE:FF</c>.</summary>
    private static string? NormalizeMac(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (!IsMacAddress(value))
        {
            throw new DomainException("Địa chỉ MAC phải có 12 chữ số hệ 16 (ví dụ AA:BB:CC:DD:EE:FF).");
        }

        var hex = MacDigits(value);
        return string.Join(':', Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    private static string MacDigits(string value) => new string([.. value.Where(c => c is not (':' or '-' or '.' or ' '))]).ToUpperInvariant();
}

/// <summary>Một trường thay đổi khi sửa hồ sơ: khóa, tên hiển thị, giá trị cũ và mới (chưa định dạng).</summary>
public sealed record FieldChange(string Key, string Label, string? Before, string? After);
