using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Consent.Domain.Equipment;

/// <summary>
/// Mẫu mã tài sản tự sinh (quyết định 70), như ứng dụng Quản lý trang thiết bị CNTT: <c>{LOAI}</c> mã loại thiết bị,
/// <c>{KHOA}</c> tên viết tắt (hoặc mã) khoa sử dụng, <c>KHO</c> nếu trong kho, <c>{NAM}</c> năm 4 chữ số, <c>{NAM2}</c> năm 2 chữ
/// số, <c>{STT:n}</c> số thứ tự n chữ số (bắt buộc, 3 đến 8). Số thứ tự tăng dần chung cho mọi tài sản nên mã không bao giờ trùng.
/// </summary>
public static partial class AssetCodeFormat
{
    public const string DefaultPattern = "{LOAI}-{KHOA}-{NAM}-{STT:5}";
    public const int PatternMaxLength = 60;
    public const string WarehouseToken = "KHO";

    /// <summary>Độ dài tối đa của phần <c>{KHOA}</c> và <c>{LOAI}</c> sau khi chuẩn hóa.</summary>
    public const int TokenMaxLength = 10;

    /// <summary>Lỗi của mẫu (tiếng Việt), hoặc <c>null</c> nếu hợp lệ.</summary>
    public static string? Validate(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > PatternMaxLength)
        {
            return $"Mẫu mã tài sản: 1 đến {PatternMaxLength} ký tự.";
        }

        var numbers = NumberToken().Matches(pattern);
        if (numbers.Count != 1)
        {
            return "Mẫu mã phải có đúng một {STT:n} (n từ 3 đến 8), ví dụ {STT:5}.";
        }

        var width = int.Parse(numbers[0].Groups[1].Value, CultureInfo.InvariantCulture);
        if (width is < 3 or > 8)
        {
            return "Số chữ số của {STT:n} từ 3 đến 8.";
        }

        var literal = AnyToken().Replace(pattern, string.Empty);
        if (literal.Any(c => !(c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_' or '.' or '/')))
        {
            return "Ngoài các phần {…}, mẫu mã chỉ dùng chữ in hoa không dấu, chữ số và - _ . /";
        }

        var longest = Format(pattern, new string('X', TokenMaxLength), new string('X', TokenMaxLength), 2026, (long)Math.Pow(10, width) - 1);
        if (longest.Length > Asset.CodeMaxLength)
        {
            return $"Mã sinh ra có thể dài hơn {Asset.CodeMaxLength} ký tự: bớt phần chữ cố định hoặc số chữ số của {{STT}}.";
        }

        return EquipmentText.IsAssetCode(Format(pattern, "PC", "KHO", 2026, 1)) ? null : "Mã sinh ra phải bắt đầu bằng chữ hoặc số.";
    }

    /// <summary>Sinh mã theo mẫu (đã kiểm tra bằng <see cref="Validate"/>).</summary>
    public static string Format(string pattern, string typeCode, string departmentToken, int year, long number)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        var withNumber = NumberToken().Replace(
            pattern,
            m => number.ToString(CultureInfo.InvariantCulture).PadLeft(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), '0'));
        return withNumber
            .Replace("{LOAI}", typeCode, StringComparison.Ordinal)
            .Replace("{KHOA}", departmentToken, StringComparison.Ordinal)
            .Replace("{NAM2}", (year % 100).ToString("00", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{NAM}", year.ToString("0000", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>
    /// Phần <c>{KHOA}</c>: tên viết tắt của khoa (không có thì mã khoa), bỏ dấu, chỉ giữ chữ và số, tối đa 10 ký tự; thiết bị trong
    /// kho là <c>KHO</c>.
    /// </summary>
    public static string DepartmentToken(string? shortName, string? code)
    {
        foreach (var candidate in new[] { shortName, code })
        {
            var token = Clean(candidate);
            if (token.Length > 0)
            {
                return token;
            }
        }

        return WarehouseToken;
    }

    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            var mapped = c switch
            {
                'đ' or 'Đ' => 'D',
                _ => char.ToUpperInvariant(c),
            };
            if (mapped is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
            {
                builder.Append(mapped);
            }
        }

        var text = builder.ToString();
        return text.Length <= TokenMaxLength ? text : text[..TokenMaxLength];
    }

    [GeneratedRegex(@"\{STT:(\d+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex NumberToken();

    [GeneratedRegex(@"\{LOAI\}|\{KHOA\}|\{NAM2\}|\{NAM\}|\{STT:\d+\}", RegexOptions.CultureInvariant)]
    private static partial Regex AnyToken();
}
