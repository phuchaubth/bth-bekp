using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.Settings;
using Consent.Domain.ConsentForms;
using Consent.Infrastructure.Pdf;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Quyết định 130: người bệnh điểm chỉ thay chữ ký tại kiosk. PDF in nguyên ảnh xám của máy đọc (không tô màu mực, không ghép
/// khung chữ ký, đủ điểm ảnh) vào đúng chỗ một chữ ký chiếm; dưới họ tên ghi ngón tay và thời điểm thay cho "Ký lúc".
/// Ảnh điểm chỉ trong test là ảnh tổng hợp (giả lập), không phải vân tay thật.
/// </summary>
public sealed partial class ConsentPdfRendererTests
{
    private static readonly DateTimeOffset FingerprintAt = new(2026, 11, 11, 9, 30, 0, TimeSpan.FromHours(7));

    /// <summary>Ảnh điểm chỉ tổng hợp 300 × 400 (giả lập), đã qua kiểm tra như khi kiosk gửi lên.</summary>
    private static byte[] FingerprintPng()
    {
        var result = FingerprintImage.Normalize(TestPng.Fingerprint());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static ConsentPdfSignature FingerprintSignature(byte[] png) => new(png, FingerprintAt) { Finger = FingerPosition.RightIndex };

    /// <summary>Khung chữ ký giả lập 400 × 300 (ô "logo" ở góc trên bên trái), như các test khung chữ ký khác.</summary>
    private static LogoImage TestFrame() => LogoImage.Read(TestPng.Rgba(400, 300, (x, y) => x < 100 && y < 60, whiteBackground: true))!;

    [Theory]
    [InlineData(FingerPosition.RightThumb, "ngón cái phải", "right thumb")]
    [InlineData(FingerPosition.RightIndex, "ngón trỏ phải", "right index finger")]
    [InlineData(FingerPosition.RightMiddle, "ngón giữa phải", "right middle finger")]
    [InlineData(FingerPosition.RightRing, "ngón áp út phải", "right ring finger")]
    [InlineData(FingerPosition.RightLittle, "ngón út phải", "right little finger")]
    [InlineData(FingerPosition.LeftThumb, "ngón cái trái", "left thumb")]
    [InlineData(FingerPosition.LeftIndex, "ngón trỏ trái", "left index finger")]
    [InlineData(FingerPosition.LeftMiddle, "ngón giữa trái", "left middle finger")]
    [InlineData(FingerPosition.LeftRing, "ngón áp út trái", "left ring finger")]
    [InlineData(FingerPosition.LeftLittle, "ngón út trái", "left little finger")]
    public void FingerNames_ArePrintedInVietnameseAndEnglish(FingerPosition finger, string vietnamese, string english)
    {
        Assert.Equal(vietnamese, VietnameseLabels.Finger(finger));
        Assert.Equal(english, EnglishLabels.Finger(finger));
        Assert.Equal($"Điểm chỉ ({vietnamese})", VietnameseLabels.FingerprintLine(finger));
        Assert.Equal($"Fingerprint ({english})", EnglishLabels.FingerprintLine(finger));
        Assert.Equal("Lúc 09:30, 11/11/2026", VietnameseLabels.FingerprintTime(FingerprintAt));
        Assert.Equal("At 09:30, 11/11/2026", EnglishLabels.FingerprintTime(FingerprintAt));
    }

    [Fact]
    public void FingerNames_CoverEveryFinger()
    {
        var fingers = Enum.GetValues<FingerPosition>();

        Assert.Equal(10, fingers.Length);
        Assert.Equal(10, fingers.Select(VietnameseLabels.Finger).Distinct().Count());
        Assert.Equal(10, fingers.Select(EnglishLabels.Finger).Distinct().Count());
        Assert.All(fingers, f => Assert.NotEqual(f.ToString(), VietnameseLabels.Finger(f)));
        Assert.All(fingers, f => Assert.NotEqual(f.ToString(), EnglishLabels.Finger(f)));
    }

    /// <summary>Phiếu tiếng Việt: dưới họ tên in "Điểm chỉ (ngón …)" và "Lúc …" thay cho "Ký lúc …"; ô nhân viên không đổi.</summary>
    [Fact]
    public void Fingerprint_VietnameseForm_PrintsFingerAndTime_InsteadOfSignedAt()
    {
        var document = SignedOutpatientRegistration() with { PatientSignature = FingerprintSignature(FingerprintPng()) };

        var section = Assert.Single(MigraDocConsentPdfRenderer.Build(document).Sections.Cast<Mdom.Section>());

        Assert.Equal([Patient.FullName, "Điểm chỉ (ngón trỏ phải)", "Lúc 09:30, 11/11/2026"], PatientSignerLines(section));
        var text = SectionText(section);
        Assert.DoesNotContain("Ký lúc", text, StringComparison.Ordinal);
        Assert.Contains("Xác nhận lúc 09:32, 11/11/2026", text, StringComparison.Ordinal);
    }

    /// <summary>Phiếu in bản tiếng Anh (quốc tịch khác): dòng ngón tay và thời điểm bằng tiếng Anh.</summary>
    [Fact]
    public void Fingerprint_EnglishForm_PrintsFingerAndTimeInEnglish()
    {
        var document = SignedOutpatientRegistration() with { PatientSignature = FingerprintSignature(FingerprintPng()) };
        var foreign = (JsonObject)document.Data.DeepClone();
        foreign["nationality"] = "other";
        foreign["nationalityOther"] = "Nhật Bản (giả lập)";

        var section = Assert.Single(MigraDocConsentPdfRenderer.Build(document with { Data = foreign }).Sections.Cast<Mdom.Section>());

        Assert.Equal([Patient.FullName, "Fingerprint (right index finger)", "At 09:30, 11/11/2026"], PatientSignerLines(section));
        var text = SectionText(section);
        Assert.DoesNotContain("Signed at", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ký lúc", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Điểm chỉ", text, StringComparison.Ordinal);
        Assert.Contains("Confirmed at 09:32, 11/11/2026", text, StringComparison.Ordinal);
    }

    /// <summary>Mẫu song ngữ (TTNB) in phần hệ thống tự ghi bằng tiếng Việt, như "Ký lúc" trước đây.</summary>
    [Fact]
    public void Fingerprint_BilingualForm_PrintsTheVietnameseLines()
    {
        var document = HospitalDocument("TTNB-NGOAITRU") with { PatientSignature = FingerprintSignature(FingerprintPng()) };

        var layout = MigraDocConsentPdfRenderer.Build(document);

        Assert.True(document.Definition.Bilingual);
        Assert.Equal([Patient.FullName, "Điểm chỉ (ngón trỏ phải)", "Lúc 09:30, 11/11/2026"], PatientSignerLines(layout.Sections[0]));
    }

    /// <summary>Tên ô ký, ghi chú "(Ký, ghi rõ họ tên)", lời xác nhận và họ tên giữ nguyên như khi ký tay.</summary>
    [Fact]
    public void Fingerprint_KeepsTheSignatureTitleHintStatementAndName()
    {
        var statement = "Tôi đã nghe, hiểu và đồng ý";
        var handwritten = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = ConsentDecision.Agreed,
            PatientSignature = new ConsentPdfSignature(SignatureImage.Normalize(TestPng.Signature()).Png!, FingerprintAt, statement),
        };
        var fingerprint = handwritten with { PatientSignature = FingerprintSignature(FingerprintPng()) with { Statement = statement } };

        var handwrittenLayout = MigraDocConsentPdfRenderer.Build(handwritten);
        var fingerprintLayout = MigraDocConsentPdfRenderer.Build(fingerprint);
        var column = PatientColumn(SignatureTable(fingerprintLayout));

        Assert.Contains("(Ký, ghi rõ họ tên)", SignatureCell(fingerprintLayout, column));
        Assert.Contains(SignatureCell(fingerprintLayout, column), line => line.Contains(statement, StringComparison.Ordinal));
        for (var c = 0; c < SignatureRoles(fingerprintLayout).Cells.Count; c++)
        {
            Assert.Equal(SignatureCell(handwrittenLayout, c), SignatureCell(fingerprintLayout, c));
        }

        Assert.Equal([Patient.FullName, "Ký lúc 09:30, 11/11/2026"], PatientSignerLines(handwrittenLayout.Sections[0]));
        Assert.Equal([Patient.FullName, "Điểm chỉ (ngón trỏ phải)", "Lúc 09:30, 11/11/2026"], PatientSignerLines(fingerprintLayout.Sections[0]));
    }

    /// <summary>
    /// Điểm chỉ chung cho cả bộ phiếu: dòng "Điểm chỉ chung một lần cho N phiếu" in sau thời điểm; gạch nối trong số phiếu in
    /// bằng gạch nối không ngắt dòng (U+2011) để ô ký hẹp không cắt đôi số phiếu (xem ConsentPdfRendererTests.SignedTogether.cs).
    /// </summary>
    [Fact]
    public void Fingerprint_SignedTogetherLine_FollowsTheTime()
    {
        var together = "Điểm chỉ chung một lần cho 3 phiếu: PDT-2026-000101, PDT-2026-000102, PDT-2026-000103";
        var document = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = ConsentDecision.Agreed,
            PatientSignature = FingerprintSignature(FingerprintPng()) with { SignedTogether = together },
        };

        var layout = MigraDocConsentPdfRenderer.Build(document);

        Assert.Equal(
            [Patient.FullName, "Điểm chỉ (ngón trỏ phải)", "Lúc 09:30, 11/11/2026", together.Replace('-', '\u2011')],
            PatientSignerLines(layout.Sections[0]));
    }

    /// <summary>
    /// Ảnh điểm chỉ in nguyên ảnh đã lưu (không tô màu mực như chữ ký tay, không ghép vào khung), thu vừa chỗ một chữ ký
    /// chiếm giữ đúng tỉ lệ: 9 × 12 mm khi không có khung, 27 × 36 mm (cao bằng khung) khi mẫu có khung 400 × 300; dòng ký
    /// cao như khi ký tay nên bố cục phiếu không đổi. Ô nhân viên chưa ký vẫn in khung trống.
    /// </summary>
    [Theory]
    [InlineData(false, 9.0, 12.0, 14.0)]
    [InlineData(true, 27.0, 36.0, 38.0)]
    public void Fingerprint_IsPrintedAsStored_InTheSpaceOfASignature(bool withFrame, double width, double height, double rowHeight)
    {
        var png = FingerprintPng();
        var signature = SignatureImage.Normalize(TestPng.Signature()).Png!;
        var handwritten = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = ConsentDecision.Agreed,
            PatientSignature = new ConsentPdfSignature(signature, FingerprintAt),
            SignatureFrame = withFrame ? TestFrame() : null,
        };
        var fingerprint = handwritten with { PatientSignature = FingerprintSignature(png) };

        var fingerprintTable = SignatureTable(MigraDocConsentPdfRenderer.Build(fingerprint));
        var handwrittenTable = SignatureTable(MigraDocConsentPdfRenderer.Build(handwritten));
        var column = PatientColumn(fingerprintTable);

        var image = Assert.Single(CellImages(fingerprintTable.Rows[1].Cells[column]));
        Assert.Equal("base64:" + Convert.ToBase64String(png), image.Name);
        Assert.Equal(width, image.Width.Millimeter, 3);
        Assert.Equal(height, image.Height.Millimeter, 3);
        // Chữ ký tay vẫn in bằng mực xanh (hoặc trong khung): ảnh in khác ảnh lưu.
        Assert.NotEqual("base64:" + Convert.ToBase64String(signature), Assert.Single(CellImages(handwrittenTable.Rows[1].Cells[column])).Name);
        Assert.Equal(rowHeight, fingerprintTable.Rows[1].Height.Millimeter, 3);
        Assert.Equal(handwrittenTable.Rows[1].Height.Millimeter, fingerprintTable.Rows[1].Height.Millimeter, 3);

        var others = Enumerable.Range(0, fingerprintTable.Rows[1].Cells.Count).Where(c => c != column)
            .SelectMany(c => CellImages(fingerprintTable.Rows[1].Cells[c])).ToList();
        if (withFrame)
        {
            Assert.Equal(48, Assert.Single(others).Width.Millimeter, 3);
        }
        else
        {
            Assert.Empty(others);
        }
    }

    /// <summary>
    /// Ảnh điểm chỉ nằm ngang (máy chủ nhận mọi cạnh 100–1000 điểm ảnh) không tràn ra ngoài cột chữ ký: mẫu có khung
    /// 400 × 300 thì rộng tối đa 48 mm như chữ ký trong khung (ảnh 1000 × 200 in 48 × 9,6 mm), không khung thì vừa 70 × 12 mm
    /// (in 60 × 12 mm); dòng ký cao như khi ký tay.
    /// </summary>
    [Theory]
    [InlineData(true, 48.0, 9.6, 38.0)]
    [InlineData(false, 60.0, 12.0, 14.0)]
    public void LandscapeFingerprint_StaysWithinTheSignatureColumn(bool withFrame, double width, double height, double rowHeight)
    {
        var normalized = FingerprintImage.Normalize(TestPng.Fingerprint(1000, 200));
        Assert.True(normalized.IsSuccess, normalized.Error?.Message);
        var document = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = ConsentDecision.Agreed,
            PatientSignature = FingerprintSignature(normalized.Value),
            SignatureFrame = withFrame ? TestFrame() : null,
        };

        var table = SignatureTable(MigraDocConsentPdfRenderer.Build(document));

        var image = Assert.Single(CellImages(table.Rows[1].Cells[PatientColumn(table)]));
        Assert.Equal("base64:" + Convert.ToBase64String(normalized.Value), image.Name);
        Assert.Equal(width, image.Width.Millimeter, 3);
        Assert.Equal(height, image.Height.Millimeter, 3);
        Assert.Equal(rowHeight, table.Rows[1].Height.Millimeter, 3);
    }

    /// <summary>
    /// File PDF giữ đủ điểm ảnh của máy đọc (300 × 400, xám 8 bit, không lớp trong suốt) để phóng to khi xem. Có khung chữ ký
    /// thì chỉ ô nhân viên chưa ký in khung trống (một ảnh 400 × 300). Số trang như khi ký tay; không khung thì gọn một trang.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fingerprint_IsEmbeddedInThePdf_AtFullResolutionInGrey(bool withFrame)
    {
        var handwritten = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = ConsentDecision.Agreed,
            PatientSignature = new ConsentPdfSignature(SignatureImage.Normalize(TestPng.Signature()).Png!, FingerprintAt),
            SignatureFrame = withFrame ? TestFrame() : null,
        };
        var renderer = new MigraDocConsentPdfRenderer();

        var bytes = renderer.Render(handwritten with { PatientSignature = FingerprintSignature(FingerprintPng()) });
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, $"CK-01-fingerprint{(withFrame ? "-framed" : string.Empty)}.pdf"), bytes);
        }

        var images = PdfImages(bytes);
        Assert.Equal(new PdfImage(300, 400, "/DeviceGray", 8, HasMask: false), Assert.Single(images, i => i.Width == 300));
        Assert.Equal(withFrame ? 2 : 1, images.Count);
        Assert.Equal(withFrame ? 1 : 0, images.Count(i => i is { Width: 400, Height: 300 }));
        Assert.Equal(PageCount(renderer.Render(handwritten)), PageCount(bytes));
        if (!withFrame)
        {
            Assert.Equal(1, PageCount(bytes));
        }
    }

    /// <summary>Bản giấy TTNB là một trang: điểm chỉ kèm lời xác nhận, có logo và khung chữ ký vẫn vừa một trang.</summary>
    [Fact]
    public void OutpatientInformation_WithFingerprintAndFrame_FitsOnOnePage()
    {
        var document = HospitalDocument("TTNB-NGOAITRU") with
        {
            Logo = LogoImage.Read(TestPng.Rgba(400, 200, (x, y) => true, whiteBackground: true)),
            SignatureFrame = TestFrame(),
            PatientSignature = FingerprintSignature(FingerprintPng()) with { Statement = "Tôi xác nhận các thông tin trên là đúng sự thật" },
            HospitalConfirmation = new ConsentPdfConfirmation("Nhân viên giả lập", "Tiếp đón", FingerprintAt.AddMinutes(2))
            {
                ImagePng = SignatureImage.Normalize(TestPng.Signature()).Png,
            },
        };

        var bytes = new MigraDocConsentPdfRenderer().Render(document);
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "TTNB-NGOAITRU-fingerprint.pdf"), bytes);
        }

        Assert.Equal(1, PageCount(bytes));
        // Chữ ký nhân viên vẫn ghép vào khung (ảnh 400 × 300); ảnh điểm chỉ thì không. Logo là ảnh 400 × 200.
        var images = PdfImages(bytes);
        Assert.Single(images, i => i is { Width: 400, Height: 300 });
        Assert.Single(images, i => i is { Width: 300, Height: 400, ColorSpace: "/DeviceGray" });
        Assert.Equal(3, images.Count);
    }

    /// <summary>Mẫu ký cuối từng phần (BM10): ô người bệnh cuối phần 1 in ảnh điểm chỉ và dòng ngón tay, thời điểm.</summary>
    [Fact]
    public void Fingerprint_SectionSigner_PrintsTheFingerprint()
    {
        var png = FingerprintPng();
        var document = HospitalDocument("QT-KNGT-BM10") with { PatientSignature = FingerprintSignature(png) };

        var layout = MigraDocConsentPdfRenderer.Build(document);

        var signer = SectionSigners(layout)[0];
        Assert.Equal("Người bệnh (Patient)", signer.Title);
        Assert.Equal("Ngày (Day) 11 tháng (month) 11 năm (year) 2026", signer.Date);
        Assert.Equal(
            [Patient.FullName, "Điểm chỉ (ngón trỏ phải)", "Lúc 09:30, 11/11/2026"],
            Paragraphs(signer.Table.Rows[3].Cells[1].Elements));
        var image = Assert.Single(CellImages(signer.Table.Rows[2].Cells[1]));
        Assert.Equal("base64:" + Convert.ToBase64String(png), image.Name);
        Assert.Equal(12, image.Height.Millimeter, 3);
    }

    /// <summary>Bảng chữ ký cuối phiếu: hàng tên ô ký, hàng chữ ký, hàng họ tên.</summary>
    private static Mdom.Tables.Table SignatureTable(Mdom.Document layout) =>
        layout.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().Last();

    /// <summary>Cột ô ký của người bệnh: cột có họ tên người bệnh ở hàng họ tên.</summary>
    private static int PatientColumn(Mdom.Tables.Table table) =>
        Enumerable.Range(0, table.Rows[2].Cells.Count).Single(c => Paragraphs(table.Rows[2].Cells[c].Elements).FirstOrDefault() == Patient.FullName);

    /// <summary>Các dòng dưới chữ ký người bệnh: ô có họ tên người bệnh ở dòng đầu.</summary>
    private static List<string> PatientSignerLines(Mdom.Section section) =>
        section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>()
            .SelectMany(table => table.Rows.Cast<Mdom.Tables.Row>())
            .SelectMany(row => Enumerable.Range(0, row.Cells.Count).Select(c => Paragraphs(row.Cells[c].Elements).ToList()))
            .Single(lines => lines.FirstOrDefault() == Patient.FullName);

    private static List<Mdom.Shapes.Image> CellImages(Mdom.Tables.Cell cell) =>
        cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>()
            .SelectMany(p => p.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Shapes.Image>())
            .ToList();

    private sealed record PdfImage(int Width, int Height, string ColorSpace, int BitsPerComponent, bool HasMask);

    /// <summary>Các ảnh (XObject /Image) mà trang PDF dùng, mỗi ảnh một lần.</summary>
    private static List<PdfImage> PdfImages(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        var seen = new HashSet<PdfObjectID>();
        var images = new List<PdfImage>();
        foreach (var page in document.Pages.Cast<PdfPage>())
        {
            if (page.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject") is not { } objects)
            {
                continue;
            }

            foreach (var key in objects.Elements.Keys)
            {
                if (objects.Elements[key] is PdfReference { Value: PdfDictionary image } reference
                    && image.Elements.GetName("/Subtype") == "/Image"
                    && seen.Add(reference.ObjectID))
                {
                    images.Add(new PdfImage(
                        image.Elements.GetInteger("/Width"),
                        image.Elements.GetInteger("/Height"),
                        image.Elements.GetName("/ColorSpace"),
                        image.Elements.GetInteger("/BitsPerComponent"),
                        image.Elements.ContainsKey("/SMask") || image.Elements.ContainsKey("/Mask")));
                }
            }
        }

        return images;
    }
}
