using System.Text;

namespace Consent.Application.Chat;

/// <summary>So chữ khi tìm tin nhắn (quyết định 154): bỏ dấu, không phân biệt hoa thường, gõ "da nhan" thấy "Đã nhận".</summary>
public static class ChatTextSearch
{
    /// <summary>Dạng dựng sẵn: mỗi chữ có dấu là một ký tự. Chữ hỏng (nửa biểu tượng cảm xúc) thì giữ nguyên.</summary>
    public static string Compose(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    /// <summary>Mỗi ký tự đổi thành đúng một ký tự, nên vị trí tìm thấy cũng là vị trí trong chữ gốc.</summary>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = Fold(source[i]);
            }
        });
    }

    private static char Fold(char c)
    {
        if (char.IsAscii(c))
        {
            return char.ToLowerInvariant(c);
        }

        if (c is 'đ' or 'Đ')
        {
            return 'd';
        }

        return char.IsLetter(c) ? char.ToLowerInvariant(c.ToString().Normalize(NormalizationForm.FormD)[0]) : c;
    }
}
