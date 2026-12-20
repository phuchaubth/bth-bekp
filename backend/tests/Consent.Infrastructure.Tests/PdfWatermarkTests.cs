using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Consent.Application.ConsentForms;
using Consent.Application.Exports;
using Consent.Infrastructure.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;

namespace Consent.Infrastructure.Tests;

/// <summary>Watermark trên PDF xuất (quyết định 115), đóng bằng PDFsharp lên PDF thật.</summary>
public sealed class PdfWatermarkTests
{
    private const string Hash = "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789";
    private static readonly string[] Lines = ["Báo cáo Demo · baocao.demo", "Xuất PDF 12/12/2026 10:05"];

    [Fact]
    public void Apply_StampsEveryPage_AboveTheContent_AndKeepsThePages()
    {
        var original = TwoPagePdf();

        var stamped = new PdfSharpWatermarker().Apply(original, new PdfWatermark(Lines, Hash));

        using var input = new MemoryStream(original);
        using var before = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        using var output = new MemoryStream(stamped);
        using var after = PdfReader.Open(output, PdfDocumentOpenMode.Import);
        Assert.Equal(2, after.PageCount);
        for (var i = 0; i < after.PageCount; i++)
        {
            var page = after.Pages[i];
            Assert.Equal((before.Pages[i].Width.Point, before.Pages[i].Height.Point), (page.Width.Point, page.Height.Point));
            var tiles = PdfSharpWatermarker.TileCenters(page.Width.Point, page.Height.Point).Count();
            var texts = PageTexts(page);
            // Nội dung cũ còn nguyên, watermark vẽ sau (nằm trên) nội dung đó, mỗi ô đủ hai dòng.
            Assert.Equal($"Nội dung trang {i + 1} (giả lập)", texts[0]);
            Assert.Equal(tiles, texts.Count(t => t == Lines[0]));
            Assert.Equal(tiles, texts.Count(t => t == Lines[1]));
            Assert.Equal(1 + (2 * tiles), texts.Count);
            Assert.InRange(tiles, 12, 40);
        }

        // Chữ trong suốt (độ mờ 56/255).
        Assert.Matches(@"/ca\s+0\.219", Encoding.Latin1.GetString(stamped));
    }

    [Fact]
    public void Apply_RecordsTheSignedPdfHash_AsPlainLowercaseText()
    {
        var stamped = new PdfSharpWatermarker().Apply(TwoPagePdf(), new PdfWatermark(Lines, Hash));

        // Trình duyệt tìm đúng chuỗi này trong file để nhận ra file đã xuất của cùng phiếu (folderExport.ts, pdfIdentity).
        var match = Assert.Single(Regex.Matches(Encoding.Latin1.GetString(stamped), @"/ConsentSignedPdfSha256\s*\(([0-9a-f]{64})\)"));
        Assert.Equal(Hash.ToLowerInvariant(), match.Groups[1].Value);
    }

    [Fact]
    public void Apply_ToASignedConsentPdf_KeepsItReadable()
    {
        var signature = SignatureImage.Normalize(TestPng.Signature());
        var document = ConsentPdfRendererTests.Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = Consent.Domain.ConsentForms.ConsentDecision.Agreed,
            PatientSignature = new ConsentPdfSignature(signature.Png!, new DateTimeOffset(2026, 12, 12, 9, 30, 0, TimeSpan.FromHours(7))),
        };
        var signed = new MigraDocConsentPdfRenderer().Render(document);

        var stamped = new PdfSharpWatermarker().Apply(signed, new PdfWatermark(Lines, Hash));
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, "CK-01-watermark.pdf"), stamped);
        }

        using var output = new MemoryStream(stamped);
        using var after = PdfReader.Open(output, PdfDocumentOpenMode.Import);
        using var input = new MemoryStream(signed);
        using var before = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        Assert.Equal(before.PageCount, after.PageCount);
        Assert.All(after.Pages.Cast<PdfPage>(), page => Assert.Contains(Lines[0], PageTexts(page)));
        // Ảnh chữ ký vẫn còn trong file.
        Assert.Matches(@"/Subtype\s*/Image", Encoding.Latin1.GetString(stamped));
    }

    [Fact]
    public void Apply_ToAFileThatIsNotAPdf_Fails()
    {
        var error = Assert.Throws<PdfWatermarkException>(() =>
            new PdfSharpWatermarker().Apply("không phải PDF"u8.ToArray(), new PdfWatermark(Lines, Hash)));

        Assert.NotNull(error.InnerException);
    }

    [Theory]
    [InlineData(595.0, 842.0)]
    [InlineData(842.0, 595.0)]
    public void Tiles_CoverTheWholePage_IncludingTheCorners(double width, double height)
    {
        var centers = PdfSharpWatermarker.TileCenters(width, height).ToList();

        foreach (var (x, y) in new[] { (0.0, 0.0), (width, 0.0), (0.0, height), (width, height), (width / 2, height / 2) })
        {
            Assert.Contains(centers, c => Math.Abs(c.X - x) <= PdfSharpWatermarker.ColumnGap / 2 && Math.Abs(c.Y - y) <= PdfSharpWatermarker.RowGap);
        }
    }

    /// <summary>PDF hai trang (dọc, ngang), mỗi trang một dòng chữ.</summary>
    private static byte[] TwoPagePdf()
    {
        MigraDocConsentPdfRenderer.EnsureFontResolver();
        using var document = new PdfDocument();
        var font = new XFont(EmbeddedFontResolver.FamilyName, 12, XFontStyleEx.Regular);
        for (var i = 1; i <= 2; i++)
        {
            var page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            page.Orientation = i == 1 ? PdfSharp.PageOrientation.Portrait : PdfSharp.PageOrientation.Landscape;
            using var graphics = XGraphics.FromPdfPage(page);
            graphics.DrawString($"Nội dung trang {i} (giả lập)", font, XBrushes.Black, new XPoint(72, 72));
        }

        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>
    /// Các chuỗi chữ trên trang theo thứ tự vẽ: đọc toán tử <c>Tj</c>/<c>TJ</c>, giải mã bằng bảng <c>ToUnicode</c> của font
    /// (font Unicode của PDFsharp ghi mã glyph 2 byte), font không có bảng thì đọc từng byte như Latin-1.
    /// </summary>
    private static List<string> PageTexts(PdfPage page)
    {
        var fonts = page.Resources.Elements.GetDictionary("/Font")!;
        var maps = new Dictionary<string, (Dictionary<int, string>? Map, int Width)>(StringComparer.Ordinal);
        var texts = new List<string>();
        string? current = null;
        Walk(ContentReader.ReadContent(page));
        return texts;

        void Walk(CSequence sequence)
        {
            foreach (var item in sequence)
            {
                switch (item)
                {
                    case COperator { OpCode.Name: "Tf" } op:
                        current = ((CName)op.Operands[0]).Name;
                        break;
                    case COperator { OpCode.Name: "Tj" } op:
                        texts.Add(Decode(((CString)op.Operands[0]).Value));
                        break;
                    case COperator { OpCode.Name: "TJ" } op:
                        texts.Add(string.Concat(((CArray)op.Operands[0]).OfType<CString>().Select(s => Decode(s.Value))));
                        break;
                    case CSequence inner:
                        Walk(inner);
                        break;
                }
            }
        }

        string Decode(string raw)
        {
            if (!maps.TryGetValue(current!, out var font))
            {
                var dictionary = fonts.Elements.GetDictionary(current!)!;
                var unicode = dictionary.Elements.GetDictionary("/ToUnicode");
                var width = dictionary.Elements.GetName("/Subtype") == "/Type0" ? 2 : 1;
                font = (unicode is null ? null : ReadCMap(Encoding.Latin1.GetString(unicode.Stream.UnfilteredValue)), width);
                maps[current!] = font;
            }

            var builder = new StringBuilder();
            for (var i = 0; i + font.Width <= raw.Length; i += font.Width)
            {
                var code = font.Width == 2 ? (raw[i] << 8) | raw[i + 1] : raw[i];
                builder.Append(font.Map is not null && font.Map.TryGetValue(code, out var text)
                    ? text
                    : Encoding.Latin1.GetString([(byte)code]));
            }

            return builder.ToString();
        }
    }

    /// <summary>Bảng mã → chữ của CMap <c>ToUnicode</c> (mục <c>bfchar</c> và <c>bfrange</c>).</summary>
    internal static Dictionary<int, string> ReadCMap(string cmap)
    {
        var map = new Dictionary<int, string>();
        foreach (Match block in Regex.Matches(cmap, @"beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
        {
            foreach (Match entry in Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                map[Hex(entry.Groups[1].Value)] = Utf16(entry.Groups[2].Value);
            }
        }

        foreach (Match block in Regex.Matches(cmap, @"beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
        {
            foreach (Match entry in Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                var (from, to, first) = (Hex(entry.Groups[1].Value), Hex(entry.Groups[2].Value), Hex(entry.Groups[3].Value));
                for (var code = from; code <= to; code++)
                {
                    map[code] = char.ConvertFromUtf32(first + (code - from));
                }
            }
        }

        return map;

        static int Hex(string value) => int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        static string Utf16(string value) =>
            Encoding.BigEndianUnicode.GetString(Convert.FromHexString(value.Length % 4 == 0 ? value : value.PadLeft(4, '0')));
    }
}
