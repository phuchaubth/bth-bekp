using System.Globalization;
using System.Text;

namespace Consent.Application.ConsentForms;

/// <summary>
/// So họ tên khi gợi ý lượt tiếp nhận theo họ tên và năm sinh (quyết định 126), cùng quy tắc với API thông tin người bệnh (HIS
/// có thể lưu chữ in hoa, hoặc không dấu).
/// </summary>
internal static class EncounterNameMatch
{
    /// <summary>Họ tên dài nhất được tra (bằng giới hạn của API thông tin người bệnh).</summary>
    public const int MaxLength = 100;

    /// <summary>Bỏ khoảng trắng đầu, cuối và khoảng trắng thừa giữa các chữ, đưa về dạng Unicode NFC; rỗng thì null.</summary>
    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : string.Join(' ', value.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Cùng một họ tên: không phân biệt chữ hoa, chữ thường và khoảng trắng thừa; có phân biệt dấu (Dung khác Dũng), trừ khi một
    /// bên viết hoàn toàn không dấu thì so khi đã bỏ dấu cả hai bên (đ như d).
    /// </summary>
    public static bool Same(string? left, string? right)
    {
        if (Normalize(left)?.ToLowerInvariant() is not { } a || Normalize(right)?.ToLowerInvariant() is not { } b)
        {
            return false;
        }

        if (a == b)
        {
            return true;
        }

        var (plainA, plainB) = (WithoutMarks(a), WithoutMarks(b));
        return (plainA == a || plainB == b) && plainA == plainB;
    }

    /// <summary>Bỏ dấu thanh, dấu mũ, dấu móc; đ thành d (chuỗi đã viết thường).</summary>
    private static string WithoutMarks(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c == 'đ' ? 'd' : c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
