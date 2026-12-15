using System.Text.RegularExpressions;
using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Kiểm tra chữ dùng chung của phân hệ thiết bị: bỏ khoảng trắng đầu cuối, giới hạn độ dài, chuẩn hóa mã.</summary>
public static partial class EquipmentText
{
    /// <summary>
    /// Tên nơi của tài sản chưa giao khoa nào (khoa sử dụng trống): kho của phòng quản lý thiết bị (Phòng CNTT với thiết bị CNTT,
    /// Phòng Vật tư – Thiết bị y tế với thiết bị y tế; quyết định 74). Trước quyết định 74 gọi là "Kho Phòng CNTT".
    /// </summary>
    public const string Warehouse = "Kho thiết bị";

    public static string Required(string? value, int maxLength, string name) =>
        Optional(value, maxLength, name) ?? throw new DomainException($"Nhập {LowerFirst(name)}.");

    /// <summary>Chữ một dòng: trống thì <c>null</c>; không nhận ký tự điều khiển (xuống dòng, tab…).</summary>
    public static string? Optional(string? value, int maxLength, string name)
    {
        var text = Trim(value, maxLength, name);
        return text is not null && text.Any(char.IsControl) ? throw new DomainException($"{name} chỉ được một dòng.") : text;
    }

    /// <summary>Chữ nhiều dòng (ghi chú, mô tả): nhận xuống dòng và tab, không nhận ký tự điều khiển khác.</summary>
    public static string? Multiline(string? value, int maxLength, string name)
    {
        var text = Trim(value, maxLength, name);
        return text is not null && text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))
            ? throw new DomainException($"{name} có ký tự không hợp lệ.")
            : text;
    }

    public static string RequiredMultiline(string? value, int maxLength, string name) =>
        Multiline(value, maxLength, name) ?? throw new DomainException($"Nhập {LowerFirst(name)}.");

    /// <summary>Mã tài sản: chữ in hoa, số và các dấu <c>- _ . /</c>, bắt đầu bằng chữ hoặc số, tối đa 40 ký tự.</summary>
    public static bool IsAssetCode(string? value) => value is not null && AssetCodePattern().IsMatch(value);

    /// <summary>Mã loại thiết bị: chữ in hoa và số, tối đa 10 ký tự (dùng trong mã tài sản tự sinh).</summary>
    public static bool IsTypeCode(string? value) => value is not null && TypeCodePattern().IsMatch(value);

    /// <summary>Chuẩn hóa mã do người dùng gõ: bỏ khoảng trắng đầu cuối, chuyển chữ in hoa.</summary>
    public static string NormalizeCode(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();

    private static string? Trim(string? value, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length <= maxLength ? text : throw new DomainException($"{name} tối đa {maxLength} ký tự.");
    }

    /// <summary>
    /// Hạ chữ cái đầu để ghép nhãn vào giữa câu ("Tự sửa (Phòng CNTT)" thành "tự sửa (Phòng CNTT)"); giữ nguyên phần còn lại để
    /// chữ viết tắt như CNTT không bị viết thường.
    /// </summary>
    public static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._/-]{0,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex AssetCodePattern();

    [GeneratedRegex("^[A-Z0-9]{1,10}$", RegexOptions.CultureInvariant)]
    private static partial Regex TypeCodePattern();
}
