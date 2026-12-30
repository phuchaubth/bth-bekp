using Consent.Domain.Common;

namespace Consent.Domain.Emr;

/// <summary>Kiểm tra chữ lấy từ HIS trước khi lưu: bỏ khoảng trắng hai đầu, không trống, không quá độ dài cột.</summary>
internal static class EmrText
{
    public static string Required(string? value, int maxLength, string label)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new DomainException($"{label} không được trống.");
        }

        return text.Length > maxLength ? throw new DomainException($"{label} tối đa {maxLength} ký tự.") : text;
    }
}
