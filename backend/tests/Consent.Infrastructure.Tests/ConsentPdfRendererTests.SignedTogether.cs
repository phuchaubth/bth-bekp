using System.Text;
using Consent.Application.ConsentForms;
using Consent.Domain.ConsentForms;
using Consent.Infrastructure.Pdf;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Dòng ký chung của bộ phiếu ("Ký chung một lần cho N phiếu: …", "Điểm chỉ chung một lần cho N phiếu: …") trên file PDF thật:
/// ô ký hẹp chỉ xuống dòng ở dấu cách, không cắt đôi một số phiếu (lần chạy thật của quyết định 130 thấy "PDT-2026-" ở cuối dòng
/// và "000007" ở dòng sau).
/// </summary>
public sealed partial class ConsentPdfRendererTests
{
    /// <summary>
    /// Ô người bệnh của bảng chữ ký (nửa trái trang) hẹp hơn dòng ký chung nên dòng này xuống dòng; mỗi số phiếu vẫn nằm trọn trên
    /// một dòng của chữ đọc ra từ PDF, với cả "Ký" và "Điểm chỉ". Trước khi sửa, "Điểm chỉ" với 2 hoặc 3 số phiếu và "Ký" với 4
    /// số phiếu bị cắt đôi một số phiếu. Các số phiếu khác số phiếu in ở chân trang (PDT-2026-000001), để chân trang không che lỗi.
    /// </summary>
    [Theory]
    [InlineData(false, 2)]
    [InlineData(false, 3)]
    [InlineData(false, 4)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    public void SignedTogetherLine_InANarrowSignatureColumn_KeepsEveryFormNumberOnOneLine(bool fingerprint, int count)
    {
        var verb = fingerprint ? "Điểm chỉ" : "Ký";
        var numbers = Enumerable.Range(7, count).Select(n => $"PDT-2026-{n:000000}").ToList();
        var signature = fingerprint
            ? FingerprintSignature(FingerprintPng())
            : new ConsentPdfSignature(SignatureImage.Normalize(TestPng.Signature()).Png!, FingerprintAt);
        var document = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = ConsentDecision.Agreed,
            PatientSignature = signature with { SignedTogether = $"{verb} chung một lần cho {count} phiếu: {string.Join(", ", numbers)}" },
        };

        var bytes = new MigraDocConsentPdfRenderer().Render(document);
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, $"CK-01-signed-together-{(fingerprint ? "fingerprint" : "handwritten")}-{count}.pdf"), bytes);
        }

        var lines = PdfLines(bytes);
        // Ô hẹp: dòng ký chung xuống dòng, số phiếu cuối không nằm trên dòng đầu.
        var start = $"{verb} chung một lần cho {count} phiếu:".Replace(" ", string.Empty, StringComparison.Ordinal);
        var first = Assert.Single(lines, line => line.Contains(start, StringComparison.Ordinal));
        Assert.DoesNotContain(numbers[^1], first, StringComparison.Ordinal);
        // Mỗi số phiếu nằm trọn trên đúng một dòng (số bị cắt đôi thì không dòng nào có đủ số đó).
        var whole = numbers.Where(number => lines.Count(line => line.Contains(number, StringComparison.Ordinal)) == 1).ToList();
        Assert.Equal(numbers, whole);
    }

    /// <summary>
    /// Chữ đọc ra từ file PDF theo dòng, từng trang từ trên xuống: các chữ (toán tử <c>Tj</c>/<c>TJ</c>) cùng một đường chân chữ là
    /// một dòng, xếp từ trái sang phải, nối liền nhau (MigraDoc vẽ riêng từng từ và không vẽ dấu cách, nên dòng đọc ra không có dấu
    /// cách). Giải mã như <see cref="PdfWatermarkTests"/>: bảng <c>ToUnicode</c> của font (font Unicode của PDFsharp ghi mã glyph
    /// 2 byte), font không có bảng thì đọc từng byte như Latin-1. Gạch nối không ngắt dòng (U+2011) đọc là "-".
    /// </summary>
    private static List<string> PdfLines(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        var lines = new List<string>();
        foreach (var page in document.Pages.Cast<PdfPage>())
        {
            var fonts = page.Resources.Elements.GetDictionary("/Font")!;
            var maps = new Dictionary<string, (Dictionary<int, string>? Map, int Width)>(StringComparer.Ordinal);
            var runs = new List<(double X, double Y, string Text)>();
            string? font = null;
            double x = 0, y = 0;
            Walk(ContentReader.ReadContent(page));
            lines.AddRange(runs
                .GroupBy(run => Math.Round(run.Y, 1))
                .OrderByDescending(line => line.Key)
                .Select(line => string.Concat(line.OrderBy(run => run.X).Select(run => run.Text)).Replace('\u2011', '-')));

            void Walk(CSequence sequence)
            {
                foreach (var item in sequence)
                {
                    switch (item)
                    {
                        // Điểm đầu dòng chữ: BT đặt lại, Td/TD dời đi một khoảng, Tm đặt chỗ mới (PDFsharp dùng BT và Td).
                        case COperator { OpCode.Name: "BT" }:
                            (x, y) = (0, 0);
                            break;
                        case COperator { OpCode.Name: "Td" or "TD" } op:
                            (x, y) = (x + Number(op.Operands[0]), y + Number(op.Operands[1]));
                            break;
                        case COperator { OpCode.Name: "Tm" } op:
                            (x, y) = (Number(op.Operands[4]), Number(op.Operands[5]));
                            break;
                        case COperator { OpCode.Name: "Tf" } op:
                            font = ((CName)op.Operands[0]).Name;
                            break;
                        case COperator { OpCode.Name: "Tj" } op:
                            runs.Add((x, y, Decode(((CString)op.Operands[0]).Value)));
                            break;
                        case COperator { OpCode.Name: "TJ" } op:
                            runs.Add((x, y, string.Concat(((CArray)op.Operands[0]).OfType<CString>().Select(s => Decode(s.Value)))));
                            break;
                        case CSequence inner:
                            Walk(inner);
                            break;
                    }
                }
            }

            string Decode(string raw)
            {
                if (!maps.TryGetValue(font!, out var entry))
                {
                    var dictionary = fonts.Elements.GetDictionary(font!)!;
                    var unicode = dictionary.Elements.GetDictionary("/ToUnicode");
                    entry = (
                        unicode is null ? null : PdfWatermarkTests.ReadCMap(Encoding.Latin1.GetString(unicode.Stream.UnfilteredValue)),
                        dictionary.Elements.GetName("/Subtype") == "/Type0" ? 2 : 1);
                    maps[font!] = entry;
                }

                var text = new StringBuilder();
                for (var i = 0; i + entry.Width <= raw.Length; i += entry.Width)
                {
                    var code = entry.Width == 2 ? (raw[i] << 8) | raw[i + 1] : raw[i];
                    text.Append(entry.Map is not null && entry.Map.TryGetValue(code, out var value)
                        ? value
                        : Encoding.Latin1.GetString([(byte)code]));
                }

                return text.ToString();
            }
        }

        return lines;

        static double Number(CObject value) => value switch
        {
            CInteger integer => integer.Value,
            CReal real => real.Value,
            _ => throw new InvalidOperationException($"Toán hạng không phải số: {value}"),
        };
    }
}
