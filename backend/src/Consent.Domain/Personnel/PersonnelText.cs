using System.Globalization;
using Consent.Domain.Common;

namespace Consent.Domain.Personnel;

/// <summary>Kiểm tra chữ nhập của phân hệ nhân sự (hồ sơ nhân viên, nghỉ phép): bỏ khoảng trắng hai đầu, giới hạn độ dài.</summary>
internal static class PersonnelText
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    public static string Required(string? value, int maxLength, string name) =>
        Optional(value, maxLength, name) ?? throw new DomainException($"Nhập {LowerFirst(name)}.");

    /// <summary>Chữ một dòng: trống thì <c>null</c>; không nhận ký tự điều khiển.</summary>
    public static string? Optional(string? value, int maxLength, string name)
    {
        var text = Trim(value, maxLength, name);
        return text is not null && text.Any(char.IsControl) ? throw new DomainException($"{name} chỉ được một dòng.") : text;
    }

    /// <summary>Chữ nhiều dòng (ý kiến, lý do): nhận xuống dòng và tab, không nhận ký tự điều khiển khác.</summary>
    public static string? Multiline(string? value, int maxLength, string name)
    {
        var text = Trim(value, maxLength, name);
        return text is not null && text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))
            ? throw new DomainException($"{name} có ký tự không hợp lệ.")
            : text;
    }

    public static string RequiredMultiline(string? value, int maxLength, string name) =>
        Multiline(value, maxLength, name) ?? throw new DomainException($"Nhập {LowerFirst(name)}.");

    public static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>Số ngày kiểu Việt Nam: 2, 1,5.</summary>
    public static string Days(decimal days) => days.ToString("0.#", Vietnamese);

    public static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string Clip(string value, int maxLength)
    {
        var text = value.Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string? Trim(string? value, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length <= maxLength ? text : throw new DomainException($"{name} tối đa {maxLength} ký tự.");
    }
}
