namespace Consent.Application.Emr;

/// <summary>Lý do ngắn khi nối HIS không được (quyết định 200), để người dùng báo Phòng CNTT mà không phải mở nhật ký máy chủ.</summary>
internal static class EmrReason
{
    /// <summary>Đặt sau câu báo: <c> (mã HTTP 404)</c>; không có lý do thì trống.</summary>
    public static string InBrackets(string? reason) => string.IsNullOrEmpty(reason) ? string.Empty : $" ({reason})";
}
