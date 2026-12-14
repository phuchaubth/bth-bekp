using System.Globalization;
using System.Text;

namespace PatientInfo.Api;

/// <summary>Họ tên người bệnh khi tra lượt tiếp nhận theo họ tên và năm sinh (quyết định 126).</summary>
public static class PersonName
{
    /// <summary>Họ tên dài nhất được tra.</summary>
    public const int MaxLength = 100;

    /// <summary>Bỏ khoảng trắng đầu, cuối và khoảng trắng thừa giữa các chữ, đưa về dạng Unicode NFC; rỗng thì null.</summary>
    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : string.Join(' ', value.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Cùng một họ tên: không phân biệt chữ hoa, chữ thường và khoảng trắng thừa; có phân biệt dấu (Dung khác Dũng), trừ khi một
    /// bên viết hoàn toàn không dấu (HIS cũ, nhập không có bộ gõ tiếng Việt) thì so khi đã bỏ dấu cả hai bên (đ như d). Câu truy
    /// vấn của bệnh viện lọc trước; đây là lớp lọc lại để câu truy vấn viết rộng (ví dụ LIKE) không trả lượt của người khác tên.
    /// </summary>
    public static bool SameName(string? left, string? right)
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
