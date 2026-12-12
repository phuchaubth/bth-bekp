using System.Globalization;
using Consent.Application.ConsentForms;

namespace Consent.Application.Exports;

/// <summary>
/// Watermark đóng lên mọi trang PDF phiếu khi xuất PDF (quyết định 115): các dòng chữ lặp chéo khắp trang, màu xám nhạt, để PDF đã
/// xuất ra khỏi phần mềm luôn ghi ai xuất và lúc nào. <see cref="SourceSha256"/> là mã băm của PDF đã ký gốc, được ghi vào thông
/// tin của file đã đóng watermark để lần xuất sau nhận ra file của cùng phiếu (file đã đóng watermark khác nội dung PDF gốc).
/// </summary>
public sealed record PdfWatermark(IReadOnlyList<string> Lines, string SourceSha256)
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Watermark khi xuất PDF: họ tên và tên đăng nhập của người xuất, thời điểm xuất (giờ Việt Nam).</summary>
    public static PdfWatermark ForExport(string fullName, string userName, DateTimeOffset exportedAtUtc, string sourceSha256) => new(
        [
            $"{fullName.Trim()} · {userName.Trim()}",
            $"Xuất PDF {exportedAtUtc.ToOffset(ConsentFormService.VietnamOffset).ToString("dd/MM/yyyy HH:mm", Vietnamese)}",
        ],
        sourceSha256);
}

/// <summary>Đóng watermark lên PDF (cài đặt ở tầng Infrastructure).</summary>
public interface IPdfWatermarker
{
    /// <summary>
    /// Đóng <paramref name="watermark"/> lên mọi trang của <paramref name="pdf"/>, ghi mã băm PDF gốc vào thông tin file; trả file mới.
    /// Không đọc được PDF thì ném <see cref="PdfWatermarkException"/>.
    /// </summary>
    byte[] Apply(byte[] pdf, PdfWatermark watermark);
}

/// <summary>Không đóng được watermark lên PDF (file không đọc được).</summary>
public sealed class PdfWatermarkException : Exception
{
    public PdfWatermarkException()
    {
    }

    public PdfWatermarkException(string message)
        : base(message)
    {
    }

    public PdfWatermarkException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
