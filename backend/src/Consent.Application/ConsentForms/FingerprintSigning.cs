using Consent.Application.Kiosk;
using Consent.Domain.ConsentForms;
using Consent.Shared;

namespace Consent.Application.ConsentForms;

/// <summary>
/// Các kiểm tra điểm chỉ dùng chung cho kiosk (quyết định 130) và chế độ ký trên máy của nhân viên (quyết định 132). Mỗi nơi
/// tự kiểm tra công tắc của mình và có mã lỗi riêng; phần chung ở đây chỉ là các kiểm tra giống hệt nhau.
/// </summary>
internal static class FingerprintSigning
{
    /// <summary>Mười tên ngón tay API nhận, so đúng từng chữ, phân biệt hoa thường: <c>RightThumb</c>…</summary>
    private static readonly Dictionary<string, FingerPosition> FingerNames =
        Enum.GetValues<FingerPosition>().ToDictionary(finger => finger.ToString(), StringComparer.Ordinal);

    /// <summary>Gửi cả ảnh chữ ký tay lẫn điểm chỉ: lỗi của trường <c>image</c>.</summary>
    public static Error BothSent => Error.ValidationField("image", BothSentMessage);

    public const string BothSentMessage = "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.";

    /// <summary>
    /// Ngón tay hợp lệ rồi câu đồng ý đúng phiên bản đang dùng, theo thứ tự đó. Chỉ nhận đúng một trong mười tên ngón tay
    /// (không nhận số, chữ thường hay nhiều tên cách nhau dấu phẩy như cách đọc enum chung); phiên bản khác phiên bản đang dùng
    /// thì trả <paramref name="outdated"/> (mỗi nơi một mã lỗi và lời hướng dẫn riêng).
    /// </summary>
    public static Result<FingerprintMark> Mark(string? finger, string? consentVersion, Error outdated)
    {
        if (finger is null || !FingerNames.TryGetValue(finger, out var position))
        {
            return Error.ValidationField("fingerprint.finger", "Ngón tay không hợp lệ.");
        }

        var current = FingerprintConsentTexts.Current.Version;
        return string.Equals(consentVersion, current, StringComparison.Ordinal) ? new FingerprintMark(position, current) : outdated;
    }
}
