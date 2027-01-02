using Consent.Application.Exports;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// Đóng watermark lên PDF bằng PDFsharp (quyết định 115): mở file, vẽ thêm lên trên nội dung mỗi trang các ô chữ xoay chéo, lặp
/// so le khắp trang (cắt một góc trang không bỏ được watermark), chữ xám trong suốt để vẫn đọc rõ phiếu; ghi mã băm PDF gốc vào
/// thông tin file (khóa <see cref="SourceKey"/>, chuỗi chữ thường không nén) để trình duyệt nhận ra file của cùng phiếu.
/// </summary>
internal sealed class PdfSharpWatermarker : IPdfWatermarker
{
    /// <summary>Khóa trong thông tin file (Info) giữ mã băm PDF gốc.</summary>
    internal const string SourceKey = "/ConsentSignedPdfSha256";

    /// <summary>Cỡ chữ (điểm), khoảng cách dòng.</summary>
    internal const double FontSize = 12;
    internal const double LineHeight = FontSize * 1.35;

    /// <summary>Góc xoay (độ, ngược chiều kim đồng hồ): chữ chạy chéo lên từ trái sang phải.</summary>
    internal const double Angle = -30;

    /// <summary>Khoảng cách tâm các ô theo chiều ngang, chiều dọc (điểm); hàng lẻ lệch nửa ô.</summary>
    internal const double ColumnGap = 230;
    internal const double RowGap = 150;

    /// <summary>Xám trong suốt: alpha 56/255 ≈ 22 %, trên nền trắng như xám rất nhạt.</summary>
    internal static readonly XColor Ink = XColor.FromArgb(56, 96, 96, 96);

    public PdfSharpWatermarker() => MigraDocConsentPdfRenderer.EnsureFontResolver();

    public byte[] Apply(byte[] pdf, PdfWatermark watermark)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(watermark);
        try
        {
            using var input = new MemoryStream(pdf, writable: false);
            using var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
            var font = new XFont(EmbeddedFontResolver.FamilyName, FontSize, XFontStyleEx.Regular);
            var brush = new XSolidBrush(Ink);
            foreach (var page in document.Pages)
            {
                using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                foreach (var center in TileCenters(page.Width.Point, page.Height.Point))
                {
                    var state = graphics.Save();
                    graphics.RotateAtTransform(Angle, center);
                    for (var i = 0; i < watermark.Lines.Count; i++)
                    {
                        var y = center.Y + ((i - ((watermark.Lines.Count - 1) / 2.0)) * LineHeight);
                        graphics.DrawString(watermark.Lines[i], font, brush, new XPoint(center.X, y), XStringFormats.Center);
                    }

                    graphics.Restore(state);
                }
            }

            document.Info.Elements.SetString(SourceKey, watermark.SourceSha256.ToLowerInvariant());
            using var output = new MemoryStream();
            document.Save(output, false);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not PdfWatermarkException)
        {
            throw new PdfWatermarkException("Không đọc được PDF để đóng watermark.", ex);
        }
    }

    /// <summary>
    /// Tâm các ô watermark phủ kín trang rộng <paramref name="width"/>, cao <paramref name="height"/> (điểm): lưới so le, thêm một hàng,
    /// một cột ra ngoài mép để ô xoay vẫn phủ tới góc trang.
    /// </summary>
    internal static IEnumerable<XPoint> TileCenters(double width, double height)
    {
        var row = 0;
        for (var y = RowGap / 2; y < height + (RowGap / 2); y += RowGap, row++)
        {
            var shift = row % 2 == 0 ? 0 : ColumnGap / 2;
            for (var x = shift - (ColumnGap / 2); x < width + (ColumnGap / 2); x += ColumnGap)
            {
                yield return new XPoint(x, y);
            }
        }
    }
}
