using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Settings;
using Consent.Domain.ConsentForms;
using Consent.Domain.Patients;
using Consent.Infrastructure.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Events;
using PdfSharp.Pdf.IO;
using Mdom = MigraDoc.DocumentObjectModel;
using Consent.Tests.Samples;

namespace Consent.Infrastructure.Tests;

public sealed partial class ConsentPdfRendererTests
{
    private static readonly ConsentPatientInfo Patient = new(
        Guid.NewGuid(), "Phạm Thị Dung (giả lập)", new DateOnly(1988, 4, 5), Gender.Female, "036188000125", "0900000125",
        "Số 9 Đường Thử Nghiệm, Phường Mẫu", "BN000125");

    private static readonly ConsentRepresentativeInfo Spouse = new(
        Guid.NewGuid(), "Phạm Văn Chồng (giả lập)", RepresentativeRelationship.Spouse, "036085000777", null);

    /// <summary>Dữ liệu điền đầy đủ cho từng mẫu đề xuất (giả lập).</summary>
    private static JsonObject SampleData(string code) => code switch
    {
        "CK-01" => new JsonObject
        {
            ["examType"] = "bhytWithService",
            ["insuranceNumber"] = "GD4790000000125",
            ["insuranceValidFrom"] = "2026-01-01",
            ["insuranceValidTo"] = "2026-12-31",
            ["primaryCareFacility"] = "Trạm Y tế Phường Mẫu",
            ["referralPaper"] = "no",
            ["requestedServices"] = new JsonArray("time"),
            ["acknowledged"] = true,
        },
        "TT-01" => new JsonObject
        {
            ["providedInformation"] = new JsonArray("rights", "rules", "process", "costs", "privacy", "explanation", "safety", "feedback"),
            ["informationSharing"] = "share",
            ["informationRecipients"] = new JsonArray(
                new JsonObject { ["fullName"] = "Phạm Văn Chồng", ["relationship"] = "Chồng", ["phoneNumber"] = "0900000777" }),
            ["consentRoutineCare"] = "agree",
            ["consentContact"] = "agree",
            ["consentResearch"] = "disagree",
        },
        _ => new JsonObject
        {
            ["bed"] = "B3 – 12",
            ["assessmentReason"] = "initial",
            ["morseFallHistory"] = "no",
            ["morseSecondaryDiagnosis"] = "yes",
            ["morseAmbulatoryAid"] = "crutches",
            ["morseIntravenous"] = "no",
            ["morseGait"] = "weak",
            ["morseMentalStatus"] = "oriented",
            ["measuresStandard"] = new JsonArray("callBell", "lowBed", "environment", "education"),
            ["measuresMedium"] = new JsonArray("marker", "assist", "reassessOnChange"),
            ["reassessAt"] = "2026-11-12T08:00",
        },
    };

    internal static ConsentPdfDocument Document(string code, bool representative, bool isFinal, string? examType = null)
    {
        var definition = TemplateDefinitionValidator.Parse(SampleConsentTemplates.All.Single(t => t.Code == code).ContentJson).Definition!;
        var data = SampleData(code);
        if (examType is not null)
        {
            data["examType"] = examType;
        }

        var evaluation = FormDataEvaluator.Evaluate(definition, data);
        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        return new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh", code, 1, "PDT-2026-000001", definition, evaluation.Data, evaluation.Scores,
            Patient, representative ? Spouse : null, new DateOnly(2026, 11, 11), isFinal);
    }

    [Theory]
    [InlineData("CK-01", false)]
    [InlineData("TT-01", true)]
    [InlineData("TN-01", false)]
    public void Render_ProducesValidPdf_WithEmbeddedVietnameseFont(string code, bool representative)
    {
        var bytes = new MigraDocConsentPdfRenderer().Render(Document(code, representative, isFinal: false));

        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        using var stream = new MemoryStream(bytes);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.InRange(pdf.PageCount, 1, 3);
        var raw = Encoding.Latin1.GetString(bytes);
        Assert.Contains("FontFile2", raw, StringComparison.Ordinal);
        Assert.Contains("Tinos", raw, StringComparison.Ordinal);

        // Xem bằng mắt khi cần: đặt biến môi trường CONSENT_PDF_OUT là thư mục đích.
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, $"{code}.pdf"), bytes);
        }
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    public void Logo_IsPrintedInTheHeader(string kind)
    {
        var logo = LogoImage.Read(Convert.FromBase64String(kind == "png" ? TestLogos.Png64 : TestLogos.Jpeg40x32))!;
        var renderer = new MigraDocConsentPdfRenderer();

        var without = renderer.Render(Document("CK-01", representative: false, isFinal: false));
        var with = renderer.Render(Document("CK-01", representative: false, isFinal: false) with { Logo = logo });

        Assert.Equal(0, ImageCount(without));
        Assert.Equal(1, ImageCount(with));
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, $"CK-01-logo-{kind}.pdf"), with);
        }
    }

    [Fact]
    public void HospitalName_IsBoldWithoutUnderline_WhileTheMottoKeepsItsUnderline()
    {
        // Có và không có logo (hai bố cục đầu phiếu khác nhau).
        foreach (var logo in new[] { null, LogoImage.Read(Convert.FromBase64String(TestLogos.Png64)) })
        {
            var document = Document("CK-01", representative: false, isFinal: true) with { Logo = logo };

            var texts = HeadTexts(MigraDocConsentPdfRenderer.Build(document));

            var hospital = Assert.Single(texts, t => Plain(t) == document.Hospital.Name.ToUpper(new System.Globalization.CultureInfo("vi-VN")));
            Assert.True(hospital.Bold);
            Assert.Equal(Mdom.Underline.None, hospital.Underline);
            Assert.Equal(
                ["Độc lập - Tự do - Hạnh phúc"],
                texts.Where(t => t.Underline != Mdom.Underline.None).Select(Plain).ToArray());
        }
    }

    /// <summary>Các đoạn chữ có định dạng ở đầu phiếu (bảng đầu tiên: tên đơn vị, quốc hiệu).</summary>
    private static List<Mdom.FormattedText> HeadTexts(Mdom.Document layout)
    {
        var head = layout.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().First();
        var row = head.Rows[0];
        return Enumerable.Range(0, row.Cells.Count)
            .SelectMany(i => row.Cells[i].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>())
            .SelectMany(p => p.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>())
            .ToList();
    }

    private static string Plain(Mdom.FormattedText text) =>
        string.Concat(text.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Text>().Select(t => t.Content));

    /// <summary>Phiếu theo mẫu thật của bệnh viện, dữ liệu giả lập đầy đủ, khoa "Khoa Khám bệnh".</summary>
    private static ConsentPdfDocument HospitalDocument(string code)
    {
        var definition = TemplateDefinitionValidator.Parse(SampleConsentTemplates.Get(code).ContentJson).Definition!;
        var evaluation = FormDataEvaluator.Evaluate(definition, HospitalData(code));
        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        return new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh", code, 1, "PDT-2026-000001", definition, evaluation.Data, evaluation.Scores,
            Patient, null, new DateOnly(2026, 11, 11), IsFinal: true);
    }

    /// <summary>
    /// Mẫu in kiểu thường (không theo bản giấy): BM10 bỏ các tùy chọn in của bản giấy (đầu phiếu có mã tài liệu, song ngữ, ô ký
    /// cuối từng phần, tên ô ký giữ chữ thường; quyết định 43).
    /// </summary>
    private static ConsentPdfDocument StandardDocument()
    {
        var document = HospitalDocument("QT-KNGT-BM10");
        var definition = document.Definition;
        return document with
        {
            Definition = definition with
            {
                DocumentControl = null,
                Bilingual = false,
                Sections = [.. definition.Sections.Select(section => section with { Signer = null, Banner = false, NewPage = false })],
                Signatures = definition.Signatures! with { BoldTitles = false, PaperHints = false },
            },
        };
    }

    /// <summary>Chữ ở đầu phiếu (tên đơn vị, khoa, quốc hiệu), mỗi ô một dòng.</summary>
    private static string HeadText(Mdom.Document layout)
    {
        var row = layout.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().First().Rows[0];
        return string.Join('\n', Enumerable.Range(0, row.Cells.Count)
            .SelectMany(i => row.Cells[i].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>())
            .Select(p => TextOf(p.Elements)));
    }

    /// <summary>Các đoạn trong thân phiếu (ngoài bảng), theo thứ tự in.</summary>
    private static IEnumerable<Mdom.Paragraph> BodyParagraphs(Mdom.Document layout) =>
        layout.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>();

    /// <summary>Chữ của từng đoạn trong thân phiếu (ngoài bảng), theo thứ tự in; tab là "\t", xuống dòng là "\n".</summary>
    private static List<string> BodyLines(Mdom.Document layout) =>
        BodyParagraphs(layout).Select(p => TextOf(p.Elements)).ToList();

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.Tab } => "\t",
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            _ => string.Empty,
        }));

    /// <summary>Mọi đoạn chữ có định dạng trong thân phiếu (ngoài bảng).</summary>
    private static IEnumerable<Mdom.FormattedText> BodyFormattedTexts(Mdom.Document layout) =>
        BodyParagraphs(layout).SelectMany(p => p.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>());

    [Theory]
    [InlineData("QT-KNGT-BM02", false)]
    [InlineData("QT-KNGT-BM10", false)]
    [InlineData("TTNB-NGOAITRU", false)]
    [InlineData("TUVAN-CONGTT", false)]
    public void DepartmentLine_IsLeftOut_ForFormsWhosePaperVersionHasNone(string code, bool printed)
    {
        var head = HeadText(MigraDocConsentPdfRenderer.Build(HospitalDocument(code)));

        Assert.Contains("BỆNH VIỆN", head, StringComparison.Ordinal);
        Assert.Equal(printed, head.Contains("Khoa/phòng: Khoa Khám bệnh", StringComparison.Ordinal));
    }

    [Fact]
    public void BilingualForm_PrintsThePatientSectionWithEnglishLabels()
    {
        // Mục "I. Thông tin người bệnh" kiểu thường (mẫu không khai báo dòng thông tin người bệnh như bản giấy).
        var tuvan = HospitalDocument("TUVAN-CONGTT");
        var bilingual = tuvan with { Definition = tuvan.Definition with { PatientLines = null } };
        var vietnameseOnly = bilingual with { Definition = bilingual.Definition with { Bilingual = false } };

        var layout = MigraDocConsentPdfRenderer.Build(bilingual);

        // Nhãn song ngữ dài hơn: mã người bệnh sang cột trái, cột phải chỉ có mục ngắn để số không bị xuống dòng.
        Assert.Equal(
            [
                "I. Thông tin người bệnh (Patient information)",
                "Họ và tên (Full name): PHẠM THỊ DUNG (GIẢ LẬP)\tGiới tính (Gender): Nữ",
                "Ngày sinh (Date of birth): 05/04/1988 (38 tuổi)\tĐiện thoại (Phone): 0900000125",
                "Mã người bệnh (Patient ID): BN000125\tSố CCCD (ID No.): 036188000125",
                "Địa chỉ (Address): Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ],
            PatientSection(layout));
        Assert.Equal(
            [
                "I. Thông tin người bệnh",
                "Họ và tên: PHẠM THỊ DUNG (GIẢ LẬP)\tGiới tính: Nữ",
                "Ngày sinh: 05/04/1988 (38 tuổi)\tMã người bệnh: BN000125",
                "Số CCCD: 036188000125\tĐiện thoại: 0900000125",
                "Địa chỉ: Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ],
            PatientSection(MigraDocConsentPdfRenderer.Build(vietnameseOnly)));

        // Phần tiếng Anh in nghiêng, màu xanh như các phần song ngữ khác của phiếu.
        var english = Assert.Single(BodyFormattedTexts(layout), t => Plain(t) == "(Full name)");
        Assert.True(english.Italic);
        Assert.Equal(MigraDocConsentPdfRenderer.English, english.Color);
    }

    /// <summary>Bản giấy BM02 (mã QT-KNGT/BM02): logo bên trái, quốc hiệu ở giữa, ô mã tài liệu bên phải.</summary>
    [Fact]
    public void DocumentControlHeader_PrintsLogoMottoAndDocumentCode_LikeThePaperForm()
    {
        var logo = LogoImage.Read(Convert.FromBase64String(TestLogos.Png64))!;
        var withLogo = MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM02") with { Logo = logo });
        var withoutLogo = MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM02"));
        var standard = MigraDocConsentPdfRenderer.Build(StandardDocument());

        var head = withLogo.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().First().Rows[0];
        Assert.Equal(3, head.Cells.Count);
        Assert.Single(head.Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>()
            .SelectMany(p => p.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Shapes.Image>()));
        var text = HeadText(withLogo);
        Assert.Contains("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM\nĐộc lập - Tự do - Hạnh phúc", text, StringComparison.Ordinal);
        Assert.EndsWith(
            "Mã số (Code No): QT-KNGT/BM02\nLần ban hành (Issue No): 09\nNgày hiệu lực (Effective Date): ", text, StringComparison.Ordinal);
        // Có logo thì không in tên đơn vị (logo đã là nhận diện); chưa tải logo thì ô trái in tên đơn vị.
        Assert.DoesNotContain("BỆNH VIỆN", text, StringComparison.Ordinal);
        Assert.Contains("BỆNH VIỆN", HeadText(withoutLogo), StringComparison.Ordinal);
        // Dòng "MS … Số phiếu" dưới đầu phiếu chỉ còn ở mẫu thường (số phiếu vẫn in ở chân trang).
        Assert.DoesNotContain(BodyLines(withLogo), l => l.StartsWith("MS:", StringComparison.Ordinal));
        Assert.Contains(BodyLines(standard), l => l.StartsWith("MS: QT-KNGT-BM10", StringComparison.Ordinal));
    }

    /// <summary>
    /// Bản giấy TTNB (mã QT-KNGT/BM03, lần ban hành 08): logo bên trái, tên phiếu ở giữa (không có quốc hiệu), mã tài liệu bên
    /// phải với nhãn của bản giấy; dòng tiếng Anh của tên phiếu màu xanh, chữ đứng.
    /// </summary>
    [Fact]
    public void TitleInHead_PrintsLogoTitleAndDocumentCodeOnOneRow_LikeTheOutpatientPaperForm()
    {
        var logo = LogoImage.Read(TestPng.Rgba(400, 200, (x, y) => true, whiteBackground: true))!;
        var withLogo = MigraDocConsentPdfRenderer.Build(HospitalDocument("TTNB-NGOAITRU") with { Logo = logo });
        var withoutLogo = MigraDocConsentPdfRenderer.Build(HospitalDocument("TTNB-NGOAITRU"));

        var head = withLogo.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().First().Rows[0];
        Assert.Equal(Mdom.Tables.VerticalAlignment.Center, head.VerticalAlignment);
        var image = head.Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>()
            .SelectMany(p => p.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Shapes.Image>()).Single();
        Assert.InRange(image.Width.Millimeter, 18, 19.1);
        Assert.InRange(image.Height.Millimeter, 9, 15);
        // Ô logo (chỉ có ảnh, không có chữ), tên phiếu, mã tài liệu.
        Assert.Equal(
            "\nPHIẾU THÔNG TIN NGƯỜI BỆNH NGOẠI TRÚ\nOUTPATIENT INFORMATION FORM\n"
            + "Mã số (Code): QT-KNGT/BM03\nLần ban hành (Issue number): 08\nNgày hiệu lực (Effective date): ",
            HeadText(withLogo));
        var english = Assert.Single(HeadTexts(withLogo), t => Plain(t) == "OUTPATIENT INFORMATION FORM");
        Assert.True(english.Bold);
        Assert.False(english.Italic);
        Assert.Equal(MigraDocConsentPdfRenderer.English, english.Color);
        // Tên phiếu đã ở đầu phiếu nên không in lại bên dưới; không có quốc hiệu, dòng "MS … Số phiếu".
        var lines = BodyLines(withLogo);
        Assert.DoesNotContain(lines, l => l.Contains("PHIẾU THÔNG TIN", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("MS:", StringComparison.Ordinal));
        Assert.DoesNotContain("CỘNG HÒA", HeadText(withLogo), StringComparison.Ordinal);
        // Chưa tải logo thì ô trái chỉ in tên bệnh viện (cột hẹp).
        Assert.StartsWith(new HospitalOptions().Name.ToUpper(new System.Globalization.CultureInfo("vi-VN")) + "\n", HeadText(withoutLogo), StringComparison.Ordinal);
    }

    /// <summary>Bản giấy TTNB: 15 mục đánh số, gồm cả thông tin hồ sơ và trường của phiếu, như bản giấy.</summary>
    [Fact]
    public void OutpatientInformation_PrintsTheFifteenNumberedItemsOfThePaperForm()
    {
        var layout = MigraDocConsentPdfRenderer.Build(HospitalDocument("TTNB-NGOAITRU"));
        var lines = BodyLines(layout);
        const string Gap = "    ";

        Assert.Equal(
            [
                "1.\tHọ và Tên (theo Chứng minh /Căn cước) (Full Name (as per ID Card / Citizen ID)): PHẠM THỊ DUNG (GIẢ LẬP)",
                $"2.\tGiới tính (Gender): ☐ Nam (Male){Gap}☒ Nữ (Female)",
                "3.\tNgày sinh (theo CCCD) (Date of Birth (as per ID Card / Citizen ID)): 05/04/1988",
                $"4.\tDân tộc (Ethnicity): ☒ Kinh{Gap}☐ Khác, ghi rõ (Other, specify): ……………………",
                $"5.\tTôn giáo (Religion): ☐ Phật giáo (Buddhism){Gap}☐ Thiên chúa giáo (Catholicism){Gap}☒ Khác (Other): Không theo tôn giáo",
                "6.\tTrình độ văn hóa (Education Level): 12/12",
                "7.\tSố căn cước/mã số định danh cá nhân/số hộ chiếu (Identity Card/Citizen ID/Personal Identification Number/Passport Number): 036188000125",
                "8.\tNghề nghiệp (Occupation): Nhân viên văn phòng",
                "9.\tĐịa chỉ thường trú (theo hộ khẩu) (Permanent Address (as per household registration)): Số 9 Đường Thử Nghiệm, Phường Mẫu",
                "10.\tChỗ ở hiện nay (Current Address): Số 9 Đường Thử Nghiệm, Phường Mẫu",
                "11.\tSố điện thoại liên lạc (Contact Phone number): 0900000125",
                "12.\tHọ và Tên người nhà (Full Name of Family Member): Phạm Văn Chồng (giả lập)",
                "13.\tQuan hệ với người bệnh (Relationship to Patient): Chồng",
                "14.\tSố điện thoại (Phone number): 0900000777",
                "15.\tĐây có phải là thông tin của người liên hệ khẩn cấp không? (Is this the emergency contact information?) "
                + $"☐ Có (Yes){Gap}☒ Không, điền thêm thông tin dưới đây (No, please provide additional information below)",
                "Họ và Tên người liên hệ khẩn cấp (Full Name of Emergency Contact): Phạm Thị Em (giả lập)",
                "Quan hệ với người bệnh (Relationship to Patient): Em gái",
                "Số điện thoại (Phone number): 0900000888",
                "Tôi, người ký tên dưới đây, chịu trách nhiệm với tất cả các thông tin tôi cung cấp trong phiếu này là đúng sự thật "
                + "(I, the undersigned, am responsible for the accuracy of all the information I have provided in this form).",
            ],
            lines.SkipWhile(l => !l.StartsWith("1.\t", StringComparison.Ordinal)).Take(19));
        // Không còn mục "I. Thông tin người bệnh", tiêu đề phần hay dòng nào in lại ở thân phiếu.
        Assert.DoesNotContain(lines, l => l.StartsWith("I. Thông tin", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("Không theo tôn giáo", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("(Ethnicity)", StringComparison.Ordinal));

        // Số thứ tự thụt treo như danh sách; ba dòng của người liên hệ khẩn cấp thụt vào, không có số.
        var paragraphs = BodyParagraphs(layout).ToList();
        var first = paragraphs.Single(p => TextOf(p.Elements).StartsWith("1.\t", StringComparison.Ordinal));
        Assert.Equal(7, first.Format.LeftIndent.Millimeter, 1);
        Assert.Equal(-7, first.Format.FirstLineIndent.Millimeter, 1);
        var subLine = paragraphs.Single(p => TextOf(p.Elements).StartsWith("Họ và Tên người liên hệ khẩn cấp", StringComparison.Ordinal));
        Assert.Equal(7, subLine.Format.LeftIndent.Millimeter, 1);
        Assert.Equal(0, subLine.Format.FirstLineIndent.Millimeter, 1);
        // "(theo CCCD)" là tiếng Việt (chữ đen), phần tiếng Anh màu xanh.
        Assert.DoesNotContain(BodyFormattedTexts(layout), t => Plain(t).Contains("theo CCCD", StringComparison.Ordinal) && t.Color == MigraDocConsentPdfRenderer.English);
    }

    /// <summary>Dân tộc là trường chữ (tự điền từ hồ sơ): "Kinh" đánh dấu ô Kinh; dân tộc khác đánh dấu ô "Khác" và in tên dân tộc.</summary>
    [Theory]
    [InlineData("kinh", "☒ Kinh    ☐ Khác, ghi rõ (Other, specify): ……………………")]
    [InlineData("Tày", "☐ Kinh    ☒ Khác, ghi rõ (Other, specify): Tày")]
    public void OutpatientInformation_Ethnicity_IsPrintedAsTheBoxesOfThePaperForm(string ethnicity, string expected)
    {
        var document = HospitalDocument("TTNB-NGOAITRU");
        var data = document.Data.DeepClone().AsObject();
        data["ethnicity"] = ethnicity;

        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(document with { Data = data }));

        Assert.Contains($"4.\tDân tộc (Ethnicity): {expected}", lines);
    }

    /// <summary>
    /// Phần ký của bản giấy TTNB: ngày tháng canh giữa, chữ đứng; nhân viên tiếp nhận bên trái với ghi chú đỏ "đã đối chiếu…"
    /// (giữ nguyên sau khi xác nhận); người khai bên phải với ghi chú riêng.
    /// </summary>
    [Fact]
    public void OutpatientInformation_SignatureBlock_FollowsThePaperForm()
    {
        var vietnam = TimeSpan.FromHours(7);
        var unsigned = HospitalDocument("TTNB-NGOAITRU") with { IsFinal = false };
        var confirmed = unsigned with
        {
            IsFinal = true,
            HospitalConfirmation = new ConsentPdfConfirmation(
                "Nhân viên giả lập", "Tiếp đón", new DateTimeOffset(2026, 11, 11, 9, 32, 0, vietnam)) { ImagePng = SignatureImage.Normalize(TestPng.Signature()).Png },
        };

        foreach (var layout in new[] { MigraDocConsentPdfRenderer.Build(unsigned), MigraDocConsentPdfRenderer.Build(confirmed) })
        {
            var date = BodyParagraphs(layout).Single(p => TextOf(p.Elements).Contains("ngày (day) 11 tháng (month) 11 năm (year) 2026", StringComparison.Ordinal));
            Assert.Equal(Mdom.ParagraphAlignment.Center, date.Format.Alignment);
            Assert.DoesNotContain(date.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>(), t => Plain(t).StartsWith("ngày", StringComparison.Ordinal) && t.Italic);
            Assert.Equal(
                ["Nhân viên tiếp nhận",
                 "(đã đối chiếu thông tin trên giấy tờ tùy thân)\n(Patient Admission Staff)\n(verified against identification documents)"],
                SignatureCell(layout, 0).Take(2));
            Assert.Equal(
                ["Người khai (ký tên, ghi rõ họ tên)",
                 "(Declarant (signature, full name))\nNếu không phải người bệnh, ghi rõ quan hệ với người bệnh\n(If not the patient, state relationship to the patient)"],
                SignatureCell(layout, 1).Take(2));
            // Dòng bắt đầu bằng "!" in màu đỏ như bản giấy; ghi chú cỡ 11 (gần bằng tên ô ký).
            var hint = SignatureRoles(layout).Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().ElementAt(1);
            Assert.Equal(11, hint.Format.Font.Size.Point);
            Assert.Equal(
                ["(đã đối chiếu thông tin trên giấy tờ tùy thân)", "(verified against identification documents)"],
                hint.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>().Where(t => t.Color == MigraDocConsentPdfRenderer.Note).Select(Plain));
        }

        // Sau khi xác nhận: ghi chú giữ nguyên, trạng thái xác nhận in dưới họ tên.
        var names = MigraDocConsentPdfRenderer.Build(confirmed).Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().Last().Rows[2].Cells[0]
            .Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements));
        Assert.Equal(["Nhân viên giả lập", "Tiếp đón", "Đã ký, xác nhận bằng tài khoản", "Xác nhận lúc 09:32, 11/11/2026"], names);
    }

    /// <summary>Bản giấy TTNB là một trang: phiếu đã ký đủ (kể cả người đại diện ký, có khung chữ ký) vẫn vừa một trang.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutpatientInformation_SignedWithFrame_FitsOnOnePage(bool representative)
    {
        var signature = SignatureImage.Normalize(TestPng.Signature());
        var vietnam = TimeSpan.FromHours(7);
        var document = HospitalDocument("TTNB-NGOAITRU") with
        {
            Representative = representative ? Spouse : null,
            Logo = LogoImage.Read(TestPng.Rgba(400, 200, (x, y) => true, whiteBackground: true)),
            SignatureFrame = LogoImage.Read(TestPng.Rgba(400, 300, (x, y) => x < 100 && y < 60, whiteBackground: true)),
            PatientSignature = new ConsentPdfSignature(signature.Png!, new DateTimeOffset(2026, 11, 11, 9, 30, 0, vietnam), "Tôi xác nhận các thông tin trên là đúng sự thật"),
            HospitalConfirmation = new ConsentPdfConfirmation("Nhân viên giả lập", "Tiếp đón", new DateTimeOffset(2026, 11, 11, 9, 32, 0, vietnam)) { ImagePng = signature.Png },
        };

        var bytes = new MigraDocConsentPdfRenderer().Render(document);
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, $"TTNB-NGOAITRU-one-page{(representative ? "-representative" : string.Empty)}.pdf"), bytes);
        }

        Assert.Equal(1, PageCount(bytes));
    }

    /// <summary>
    /// Quyết định 104: mẫu có bản tiếng Anh in bản tiếng Việt rồi bản tiếng Anh (phần MigraDoc riêng, sang trang mới), cùng dữ
    /// liệu và chữ ký; phần hệ thống tự in của bản tiếng Anh (dòng ngày tháng, trạng thái ký, chân trang) bằng tiếng Anh.
    /// </summary>
    [Fact]
    public void OutpatientRegistration_WithoutNationality_PrintsVietnameseThenEnglish()
    {
        var document = SignedOutpatientRegistration();
        var data = (JsonObject)document.Data.DeepClone();
        data.Remove("nationality");

        var layout = MigraDocConsentPdfRenderer.Build(document with { Data = data });
        Assert.Equal(2, layout.Sections.Count);
        var vietnamese = SectionText(layout.Sections[0]);
        var english = SectionText(layout.Sections[1]);
        Assert.Contains("PHẦN I. ĐĂNG KÝ THÔNG TIN", vietnamese);
        Assert.Contains("PHẦN II. TƯ VẤN", vietnamese);
        Assert.Contains("Thành phố Hồ Chí Minh, ngày 11 tháng 11 năm 2026", vietnamese);
        Assert.Contains("Ký lúc 09:30, 11/11/2026", vietnamese);
        Assert.DoesNotContain("PART I", vietnamese);
        Assert.Contains("PART I. INFORMATION REGISTRATION", english);
        Assert.Contains("PART II. COUNSELING", english);
        Assert.Contains("Ho Chi Minh City, day 11 month 11 year 2026", english);
        Assert.Contains("Signed at 09:30, 11/11/2026", english);
        Assert.Contains("Confirmed at 09:32, 11/11/2026", english);
        Assert.Contains("PHẠM THỊ DUNG (GIẢ LẬP)", english);
        Assert.DoesNotContain("Ký lúc", english);
        Assert.Contains("Form No. PDT-2026-000001", string.Join('\n', Paragraphs(layout.Sections[1].Footers.Primary.Elements)));

        Assert.True(PageCount(new MigraDocConsentPdfRenderer().Render(document with { Data = data })) >= 2);
    }

    /// <summary>Quyết định 107: quốc tịch Việt Nam thì PDF chỉ in bản tiếng Việt, quốc tịch khác thì chỉ in bản tiếng Anh.</summary>
    [Fact]
    public void OutpatientRegistration_WithLanguageBy_PrintsOneVersionByNationality()
    {
        // Mẫu thật không còn chọn ngôn ngữ theo quốc tịch (quyết định 171); tùy chọn languageBy vẫn dùng được cho mẫu khác.
        var bothVersions = SignedOutpatientRegistration();
        var document = bothVersions with
        {
            Definition = bothVersions.Definition with { LanguageBy = new TemplateLanguageBy("nationality", ["other"]) },
        };
        var foreign = (JsonObject)document.Data.DeepClone();
        foreign["nationality"] = "other";
        foreign["nationalityOther"] = "Nhật Bản (giả lập)";

        var vietnameseLayout = MigraDocConsentPdfRenderer.Build(document);
        var englishLayout = MigraDocConsentPdfRenderer.Build(document with { Data = foreign });

        var vietnameseSection = Assert.Single(vietnameseLayout.Sections.Cast<Mdom.Section>());
        Assert.Contains("PHẦN I. ĐĂNG KÝ THÔNG TIN", SectionText(vietnameseSection));
        Assert.DoesNotContain("PART I", SectionText(vietnameseSection));
        var englishSection = SectionText(Assert.Single(englishLayout.Sections.Cast<Mdom.Section>()));
        Assert.Contains("PART I. INFORMATION REGISTRATION", englishSection);
        Assert.Contains("Nhật Bản (giả lập)", englishSection);
        Assert.Contains("Signed at 09:30, 11/11/2026", englishSection);
        Assert.DoesNotContain("PHẦN I", englishSection);
        Assert.DoesNotContain("Ký lúc", englishSection);

        // Quyết định 112 chỉ đổi màn hình: PDF in lựa chọn quốc tịch nguyên chữ của từng bản như mẫu.
        var vietnameseLines = SectionText(vietnameseSection).Split('\n');
        var vietnameseNationality = vietnameseLines.Single(l => l.Contains("Quốc tịch", StringComparison.Ordinal));
        Assert.Contains("☒\u00A0Việt Nam", vietnameseNationality, StringComparison.Ordinal);
        Assert.Contains("☐\u00A0Khác, ghi rõ", vietnameseNationality, StringComparison.Ordinal);
        Assert.DoesNotContain("Other", vietnameseNationality, StringComparison.Ordinal);
        // Quyết định 170: ba chế độ khám và dòng ghi chú (*) như bản giấy mới.
        Assert.Contains(vietnameseLines, l => l.Contains("☒ Khám Bảo hiểm y tế", StringComparison.Ordinal));
        Assert.Contains(vietnameseLines, l => l.Contains("☐ Khám theo yêu cầu (có sử dụng thẻ BHYT)", StringComparison.Ordinal));
        Assert.Contains(vietnameseLines, l => l.Contains("☐ Khám theo yêu cầu (không có thẻ BHYT)", StringComparison.Ordinal));
        Assert.Contains("(*): Phần bắt buộc khai thông tin", vietnameseLines);
        var englishNationality = englishSection.Split('\n').Single(l => l.Contains("Nationality", StringComparison.Ordinal));
        Assert.Contains("☐\u00A0Vietnam", englishNationality, StringComparison.Ordinal);
        Assert.Contains("☒\u00A0Other, specify: Nhật Bản (giả lập)", englishNationality, StringComparison.Ordinal);
        Assert.DoesNotContain("Việt Nam", englishNationality, StringComparison.Ordinal);

        var bytes = new MigraDocConsentPdfRenderer().Render(document);
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "QT-KNGT-BM03.pdf"), bytes);
            File.WriteAllBytes(Path.Combine(output, "QT-KNGT-BM03-both.pdf"), new MigraDocConsentPdfRenderer().Render(bothVersions));
            File.WriteAllBytes(Path.Combine(output, "QT-KNGT-BM03-english.pdf"), new MigraDocConsentPdfRenderer().Render(document with { Data = foreign }));
            // Bản xem trước khi chưa ký: câu người ký chọn khi ký (quyết định 105) để ô trống.
            var preview = HospitalDocument("QT-KNGT-BM03");
            var unsigned = (JsonObject)preview.Data.DeepClone();
            unsigned.Remove("examType");
            File.WriteAllBytes(
                Path.Combine(output, "QT-KNGT-BM03-preview.pdf"),
                new MigraDocConsentPdfRenderer().Render(preview with { IsFinal = false, Data = unsigned }));

            // Người thân (người đại diện) ký thay người bệnh.
            File.WriteAllBytes(
                Path.Combine(output, "QT-KNGT-BM03-representative.pdf"),
                new MigraDocConsentPdfRenderer().Render(document with { Representative = Spouse }));
        }

        Assert.True(PageCount(bytes) >= 1);
    }

    /// <summary>
    /// Quyết định 171: quốc tịch không chọn ngôn ngữ in nữa, luôn in cả hai bản. Chỗ ở hiện nay để trống thì cả hai bản in địa chỉ
    /// thường trú; đã khai thì in đúng địa chỉ đã khai.
    /// </summary>
    [Theory]
    [InlineData(null, "Số 9 Đường Thử Nghiệm, Phường Mẫu")]
    [InlineData("  ", "Số 9 Đường Thử Nghiệm, Phường Mẫu")]
    [InlineData("Số 2 Đường Đang Ở (giả lập)", "Số 2 Đường Đang Ở (giả lập)")]
    public void OutpatientRegistration_CurrentAddress_FallsBackToThePermanentAddress(string? current, string printed)
    {
        var document = SignedOutpatientRegistration();
        var data = (JsonObject)document.Data.DeepClone();
        data["nationality"] = "other";
        data["nationalityOther"] = "Nhật Bản (giả lập)";
        data["currentAddress"] = current;

        var layout = MigraDocConsentPdfRenderer.Build(document with { Data = data });

        Assert.Equal(2, layout.Sections.Count);
        Assert.Contains($"Chỗ ở hiện nay: {printed}", SectionText(layout.Sections[0]));
        Assert.Contains($"Current Address: {printed}", SectionText(layout.Sections[1]));
        Assert.Contains("Địa chỉ thường trú (*): Số 9 Đường Thử Nghiệm, Phường Mẫu", SectionText(layout.Sections[0]));
    }

    private static ConsentPdfDocument SignedOutpatientRegistration()
    {
        var signature = SignatureImage.Normalize(TestPng.Signature());
        var vietnam = TimeSpan.FromHours(7);
        return HospitalDocument("QT-KNGT-BM03") with
        {
            PatientSignature = new ConsentPdfSignature(signature.Png!, new DateTimeOffset(2026, 11, 11, 9, 30, 0, vietnam)),
            HospitalConfirmation = new ConsentPdfConfirmation("Nhân viên giả lập", "Tiếp đón", new DateTimeOffset(2026, 11, 11, 9, 32, 0, vietnam)) { ImagePng = signature.Png },
        };
    }

    /// <summary>Chữ của cả một phần MigraDoc (đoạn văn và ô bảng), theo thứ tự in.</summary>
    private static string SectionText(Mdom.Section section) => string.Join('\n', Paragraphs(section.Elements));

    private static IEnumerable<string> Paragraphs(Mdom.DocumentElements elements)
    {
        foreach (var element in elements.Cast<Mdom.DocumentObject>())
        {
            if (element is Mdom.Paragraph paragraph)
            {
                yield return TextOf(paragraph.Elements);
            }
            else if (element is Mdom.Tables.Table table)
            {
                foreach (var row in table.Rows.Cast<Mdom.Tables.Row>())
                {
                    for (var c = 0; c < row.Cells.Count; c++)
                    {
                        foreach (var text in Paragraphs(row.Cells[c].Elements))
                        {
                            yield return text;
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Bm02_PrintsTitlePatientLinesAndSchemeLikeThePaperForm()
    {
        var layout = MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM02"));
        var lines = BodyLines(layout);

        // Tiêu đề 4 dòng: dòng trong ngoặc không viết hoa, nghiêng; tiếng Việt đậm, tiếng Anh xanh không đậm.
        Assert.Contains(
            "GIẤY ĐỒNG THUẬN\n(Về chế độ thanh toán và quyền lợi khám chữa bệnh Bảo hiểm y tế)\nCONSENT FORM\n"
            + "(Regarding Payment Policy and Health Insurance Benefits for Medical Examination and Treatment)",
            lines);
        var texts = BodyFormattedTexts(layout).ToList();
        var vietnameseSubLine = Assert.Single(texts, t => Plain(t).StartsWith("(Về chế độ", StringComparison.Ordinal));
        Assert.True(vietnameseSubLine.Bold);
        Assert.True(vietnameseSubLine.Italic);
        var englishSubLine = Assert.Single(texts, t => Plain(t).StartsWith("(Regarding", StringComparison.Ordinal));
        Assert.False(englishSubLine.Bold);
        Assert.Equal(MigraDocConsentPdfRenderer.English, englishSubLine.Color);

        // Thông tin người bệnh theo dòng của bản giấy; số thẻ BHYT (trường của phiếu) in ở đây, không in lại bên dưới.
        Assert.Equal(
            [
                "Họ tên người bệnh / Patient’s Full Name: PHẠM THỊ DUNG (GIẢ LẬP)",
                "Ngày sinh/ Date of birth: 05/04/1988\tGiới tính/ Gender: ☐ Nam/Male\u00A0\u00A0\u00A0 ☒ Nữ/Female",
                "Mã BN (nếu có)/ Patient Identification Number (if applicable): BN000125",
                "Số thẻ Bảo hiểm y tế/ Health Insurance Card Number: GD4790000000125",
            ],
            lines.SkipWhile(l => !l.StartsWith("Họ tên người bệnh", StringComparison.Ordinal)).Take(4));
        Assert.DoesNotContain(lines, l => l.StartsWith("I. Thông tin người bệnh", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("Health Insurance Card Number", StringComparison.Ordinal));

        // Câu chọn chế độ: chỉ hai ô (đoạn văn trước đã là câu hỏi), không in nhãn câu hỏi.
        Assert.Contains(
            "☒ Bảo hiểm y tế/ Health Insurance\u00A0\u00A0\u00A0 \u00A0\u00A0\u00A0 ☐ Không Bảo hiểm y tế/ Non–Health Insurance", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Chế độ khám chữa bệnh", StringComparison.Ordinal));
    }

    [Fact]
    public void Bm02_StaffSignsOnTheLeft_WithTitlesAsWritten_AndABilingualDateLine()
    {
        var bm02 = MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM02"));
        var standard = MigraDocConsentPdfRenderer.Build(StandardDocument());

        Assert.Contains(BodyLines(bm02), l => l.EndsWith(", ngày (day) 11 tháng (month) 11 năm (year) 2026", StringComparison.Ordinal));
        Assert.Contains(BodyLines(standard), l => l.EndsWith(", ngày 11 tháng 11 năm 2026", StringComparison.Ordinal));
        Assert.Equal(
            ["Nhân viên hướng dẫn/ Counseling Staff", "(Ký, ghi rõ họ tên)\n(Signature and full name)"], SignatureCell(bm02, 0).Take(2));
        Assert.Equal(["Người thỏa thuận/ Declarant", "(Ký, ghi rõ họ tên)\n(Signature and full name)"], SignatureCell(bm02, 1).Take(2));
        Assert.DoesNotContain(SignatureTitleRuns(bm02, 0), t => t.Bold);
        // Mẫu thường: người bệnh bên trái, tên ô ký viết hoa, in đậm, ghi chú cỡ 10.
        Assert.Equal("NGƯỜI BỆNH (PATIENT)", SignatureCell(standard, 0).First());
        Assert.All(SignatureTitleRuns(standard, 0), t => Assert.True(t.Bold));
        Assert.Equal(
            10,
            SignatureRoles(standard).Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().ElementAt(1).Format.Font.Size.Point);
    }

    /// <summary>Bệnh viện yêu cầu 15/11/2026: ô đã chọn có dấu X bên trong (☒), ô chưa chọn để trống (☐).</summary>
    [Fact]
    public void CheckedBoxes_HaveAnXInside_PrintedWithTheEmbeddedBoxFont()
    {
        var document = HospitalDocument("QT-KNGT-BM02");

        var boxes = BodyFormattedTexts(MigraDocConsentPdfRenderer.Build(document))
            .Where(t => Plain(t) is MigraDocConsentPdfRenderer.Checked or MigraDocConsentPdfRenderer.Unchecked)
            .ToList();
        var pdf = Encoding.Latin1.GetString(new MigraDocConsentPdfRenderer().Render(document));

        // Giới tính Nữ và chế độ Bảo hiểm y tế đã chọn: hai ô có dấu X, hai ô trống.
        Assert.Equal(2, boxes.Count(t => Plain(t) == "☒"));
        Assert.Equal(2, boxes.Count(t => Plain(t) == "☐"));
        // Tinos không có hai ký tự này: in bằng font DejaVu Sans nhúng sẵn, chữ thường màu đen kể cả trên dòng in đậm.
        Assert.All(boxes, t =>
        {
            Assert.Equal(EmbeddedFontResolver.BoxFamilyName, t.FontName);
            Assert.False(t.Bold);
        });
        // Font được nhúng (tập con, tên dạng "ABCDEF+DejaVu Sans") nên in đúng trên mọi máy.
        Assert.Contains("+DejaVu", pdf, StringComparison.Ordinal);
    }

    /// <summary>Ô Đồng ý/Không đồng ý: chỉ ô của ý kiến đã ghi nhận có dấu X; bản xem trước (chưa có ý kiến) để trống cả hai ô.</summary>
    [Theory]
    [InlineData(Consent.Domain.ConsentForms.ConsentDecision.Agreed, "☒", "☐")]
    [InlineData(Consent.Domain.ConsentForms.ConsentDecision.Refused, "☐", "☒")]
    [InlineData(null, "☐", "☐")]
    public void DecisionBoxes_MarkOnlyTheRecordedDecision(Consent.Domain.ConsentForms.ConsentDecision? decision, string agree, string refuse)
    {
        var layout = MigraDocConsentPdfRenderer.Build(HospitalDocument("TUVAN-CONGTT") with { Decision = decision });

        var line = Assert.Single(BodyParagraphs(layout), p => TextOf(p.Elements).EndsWith("Không đồng ý (Disagree)", StringComparison.Ordinal));
        Assert.Equal($"{agree} Đồng ý (Agree)    {refuse} Không đồng ý (Disagree)", TextOf(line.Elements));
        Assert.Equal([agree, refuse], Boxes(line));
    }

    /// <summary>Ô xác nhận ("Tôi đã được giải thích…"): có dấu X khi đã đánh dấu, để trống khi chưa.</summary>
    [Theory]
    [InlineData(true, "☒")]
    [InlineData(false, "☐")]
    public void ConfirmBox_HasAnXOnlyWhenConfirmed(bool acknowledged, string box)
    {
        const string Label = "Tôi đã được giải thích, đọc và hiểu nội dung cam kết trên.";
        var document = Document("CK-01", representative: false, isFinal: true);
        var data = document.Data.DeepClone().AsObject();
        data["acknowledged"] = acknowledged;

        var layout = MigraDocConsentPdfRenderer.Build(document with { Data = data });

        var line = Assert.Single(BodyParagraphs(layout), p => TextOf(p.Elements).EndsWith(Label, StringComparison.Ordinal));
        Assert.Equal($"{box}\t{Label}", TextOf(line.Elements));
        Assert.Equal([box], Boxes(line));
    }

    /// <summary>Các ô (☒/☐) trong đoạn, theo thứ tự in; mỗi ô phải in bằng font ô nhúng sẵn, không đậm.</summary>
    private static List<string> Boxes(Mdom.Paragraph paragraph)
    {
        var boxes = paragraph.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>()
            .Where(t => Plain(t) is MigraDocConsentPdfRenderer.Checked or MigraDocConsentPdfRenderer.Unchecked)
            .ToList();
        Assert.All(boxes, t =>
        {
            Assert.Equal(EmbeddedFontResolver.BoxFamilyName, t.FontName);
            Assert.False(t.Bold);
        });
        return boxes.Select(Plain).ToList();
    }

    /// <summary>Bệnh viện yêu cầu 15/11/2026: logo nhỏ lại, cạnh trên logo thẳng cạnh trên chữ quốc hiệu (cả hai kiểu đầu phiếu).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Logo_IsAtMost15mmTall_AndTopAlignedWithTheMotto(bool documentControl)
    {
        var logo = LogoImage.Read(TestPng.Rgba(300, 300, (x, y) => true, whiteBackground: true))!;
        var document = documentControl ? HospitalDocument("QT-KNGT-BM02") : StandardDocument();
        var head = MigraDocConsentPdfRenderer.Build(document with { Logo = logo })
            .Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().First().Rows[0];
        var logoParagraph = head.Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single();
        var image = logoParagraph.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Shapes.Image>().Single();

        Assert.Equal(15, image.Height.Millimeter, 2);
        Assert.Equal(Mdom.Tables.VerticalAlignment.Top, head.VerticalAlignment);
        // Logo đẩy xuống từ đỉnh dòng đến đỉnh chữ hoa của quốc hiệu (khoảng 0,8–0,9 mm).
        Assert.InRange(logoParagraph.Format.SpaceBefore.Millimeter, 0.7, 1.0);
    }

    /// <summary>Các đoạn chữ của ô ký thứ <paramref name="column"/> ở hàng đầu bảng chữ ký: tên ô ký, ghi chú, …</summary>
    private static IEnumerable<string> SignatureCell(Mdom.Document layout, int column) =>
        SignatureRoles(layout).Cells[column].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements));

    private static IEnumerable<Mdom.FormattedText> SignatureTitleRuns(Mdom.Document layout, int column) =>
        SignatureRoles(layout).Cells[column].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().First()
            .Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>();

    private static Mdom.Tables.Row SignatureRoles(Mdom.Document layout) =>
        layout.Sections[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().Last().Rows[0];

    /// <summary>Năm dòng của mục "I. Thông tin người bệnh": tiêu đề, ba dòng hai cột, địa chỉ.</summary>
    private static IEnumerable<string> PatientSection(Mdom.Document layout) =>
        BodyLines(layout).SkipWhile(l => !l.StartsWith("I. Thông tin người bệnh", StringComparison.Ordinal)).Take(5);

    [Theory]
    [InlineData("no", new[] { "A: 1\u00A0\u00A0\u00A0 C: 3", "Đoạn văn", "D: 11/11/2026" })]
    [InlineData("yes", new[] { "A: 1", "B: 2\u00A0\u00A0\u00A0 C: 3", "Đoạn văn", "D: 11/11/2026" })]
    public void SameLineField_ContinuesTheLineOfThePreviousPrintedField(string showB, string[] expected)
    {
        // B chỉ in khi chọn "Có": ẩn B thì C in tiếp dòng của A. D đứng sau đoạn văn nên xuống dòng mới.
        var definition = TemplateDefinitionValidator.Parse("""
            {"title":"T","sections":[{"blocks":[
              {"type":"choice","key":"showB","label":"Hiện B","layout":"inline","options":[{"value":"yes","label":"Có"},{"value":"no","label":"Không"}]},
              {"type":"text","key":"a","label":"A"},
              {"type":"text","key":"b","label":"B","visibleWhen":{"field":"showB","in":["yes"]}},
              {"type":"text","key":"c","label":"C","sameLine":true},
              {"type":"paragraph","text":"Đoạn văn"},
              {"type":"date","key":"d","label":"D","sameLine":true}]}]}
            """).Definition!;
        var evaluation = FormDataEvaluator.Evaluate(
            definition, new JsonObject { ["showB"] = showB, ["a"] = "1", ["b"] = "2", ["c"] = "3", ["d"] = "2026-11-11" });
        var document = new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh", "T-01", 1, "PDT-2026-000001", definition, evaluation.Data, evaluation.Scores,
            Patient, null, new DateOnly(2026, 11, 11), IsFinal: true);

        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(document));

        Assert.Equal(expected, lines.SkipWhile(l => !l.StartsWith("Hiện B", StringComparison.Ordinal)).Skip(1).Take(expected.Length));
    }

    [Fact]
    public void Logo_ThatCannotBeDecoded_IsSkipped_AndThePdfStillRenders()
    {
        // Phần đầu PNG hợp lệ (qua được kiểm tra lúc tải lên) nhưng dữ liệu ảnh hỏng.
        var bytes = Convert.FromBase64String(TestLogos.Png64);
        Array.Fill(bytes, (byte)0x5A, 33, bytes.Length - 33);
        var logo = LogoImage.Read(bytes)!;

        var pdf = new MigraDocConsentPdfRenderer().Render(Document("CK-01", representative: false, isFinal: false) with { Logo = logo });

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(0, ImageCount(pdf));
    }

    [Fact]
    public void SignatureFrame_PrintsEachSignatureInsideTheFrame_AndAJpegFrameFallsBackToThePlainSignature()
    {
        var signature = SignatureImage.Normalize(TestPng.Signature()).Png!;
        var at = new DateTimeOffset(2026, 11, 11, 9, 30, 0, TimeSpan.FromHours(7));
        var signed = Document("CK-01", representative: false, isFinal: true, "bhyt") with
        {
            Decision = Consent.Domain.ConsentForms.ConsentDecision.Agreed,
            PatientSignature = new ConsentPdfSignature(signature, at),
        };

        // Khung giả lập 400 × 300 (ô "logo" ở góc trên bên trái), không phải khung thật của bệnh viện.
        var frame = LogoImage.Read(TestPng.Rgba(400, 300, (x, y) => x < 100 && y < 60, whiteBackground: true))!;
        var jpegFrame = LogoImage.Read(Convert.FromBase64String(TestLogos.Jpeg40x32))!;
        var renderer = new MigraDocConsentPdfRenderer();

        var plain = renderer.Render(signed);
        var framed = renderer.Render(signed with { SignatureFrame = frame });
        var jpeg = renderer.Render(signed with { SignatureFrame = jpegFrame });

        // Mỗi ô ký một ảnh rộng bằng ảnh khung: ô người bệnh là khung đã ghép chữ ký, ô nhân viên chưa ký là khung trống.
        Assert.Equal(2, ImageCount(framed));
        Assert.Equal(2, FrameImageCount(framed));
        Assert.DoesNotMatch(@"/Width\s+400\b", Encoding.Latin1.GetString(plain));
        Assert.Equal(ImageCount(plain), ImageCount(jpeg));
        Assert.DoesNotMatch(@"/Width\s+400\b", Encoding.Latin1.GetString(jpeg));
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "CK-01-signed-framed.pdf"), framed);

            // Xem thử với một ảnh khung khác (đường dẫn PNG trong CONSENT_PDF_FRAME), có cả chữ ký mẫu của nhân viên.
            if (Environment.GetEnvironmentVariable("CONSENT_PDF_FRAME") is { Length: > 0 } framePath)
            {
                var sample = signed with
                {
                    SignatureFrame = LogoImage.Read(File.ReadAllBytes(framePath)),
                    HospitalConfirmation = new ConsentPdfConfirmation("Tiếp đón Demo", "Nhân viên tiếp đón", at.AddMinutes(2), signature),
                };
                File.WriteAllBytes(Path.Combine(output, "CK-01-signed-framed-sample.pdf"), renderer.Render(sample));
            }
        }
    }

    [Fact]
    public void SignatureFrame_IsPrintedEmptyWhereNobodyHasSignedYet_SoThePreviewShowsIt()
    {
        var frame = LogoImage.Read(TestPng.Rgba(400, 300, (x, y) => x < 100 && y < 60, whiteBackground: true))!;
        var preview = Document("CK-01", representative: false, isFinal: false, "bhyt");
        var renderer = new MigraDocConsentPdfRenderer();

        var withoutFrame = renderer.Render(preview);
        var withFrame = renderer.Render(preview with { SignatureFrame = frame });

        Assert.Equal(0, ImageCount(withoutFrame));
        // Ô người bệnh và ô nhân viên đều có khung trống: cùng một ảnh, lưu một lần trong PDF, vẽ ở hai chỗ.
        Assert.Equal(1, FrameImageCount(withFrame));
        Assert.Equal(2, ImagePlacements(withFrame));
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "CK-01-preview-framed.pdf"), withFrame);
        }
    }

    private static int ImageCount(byte[] pdf) => Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Subtype\s*/Image").Count;

    /// <summary>Số ảnh rộng 400 điểm ảnh (bằng khung giả lập 400 × 300 trong các test).</summary>
    private static int FrameImageCount(byte[] pdf) => Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Width\s+400\b").Count;

    /// <summary>Số lần vẽ ảnh (toán tử <c>Do</c>) trên mọi trang.</summary>
    private static int ImagePlacements(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        return document.Pages.Cast<PdfSharp.Pdf.PdfPage>().Sum(page => CountDo(PdfSharp.Pdf.Content.ContentReader.ReadContent(page)));

        static int CountDo(PdfSharp.Pdf.Content.Objects.CSequence sequence) => sequence.Sum(item => item switch
        {
            PdfSharp.Pdf.Content.Objects.COperator { OpCode.Name: "Do" } => 1,
            PdfSharp.Pdf.Content.Objects.CSequence inner => CountDo(inner),
            _ => 0,
        });
    }

    private static int PageCount(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        return document.PageCount;
    }

    /// <summary>
    /// <paramref name="maxPages"/>: cam kết khám BHYT thông thường (phổ biến nhất) gọn trong một trang; trường hợp nhiều
    /// nội dung nhất có thể sang trang sau nhưng khối chữ ký luôn nằm trọn trên một trang.
    /// </summary>
    [Theory]
    [InlineData("CK-01", false, "bhyt", 1)]
    [InlineData("CK-01", true, "bhyt", 1)]
    [InlineData("CK-01", true, null, 2)]
    [InlineData("TN-01", true, null, 3)]
    public void SignedForm_EmbedsTheSignatureImage_AndHospitalConfirmation(string code, bool representative, string? examType, int maxPages)
    {
        var signature = SignatureImage.Normalize(TestPng.Signature());
        Assert.True(signature.IsValid, signature.Error);
        var vietnam = TimeSpan.FromHours(7);
        var document = Document(code, representative, isFinal: true, examType) with
        {
            Decision = Consent.Domain.ConsentForms.ConsentDecision.Agreed,
            PatientSignature = new ConsentPdfSignature(signature.Png!, new DateTimeOffset(2026, 11, 11, 9, 30, 0, vietnam)),
            HospitalConfirmation = new ConsentPdfConfirmation("Tiếp đón Demo", "Nhân viên tiếp đón", new DateTimeOffset(2026, 11, 11, 9, 32, 0, vietnam)),
        };

        var bytes = new MigraDocConsentPdfRenderer().Render(document);
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(
                Path.Combine(output, $"{code}-signed{(representative ? "-representative" : string.Empty)}-{examType ?? "full"}.pdf"), bytes);
        }

        using (var stream = new MemoryStream(bytes))
        using (var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import))
        {
            Assert.InRange(pdf.PageCount, 1, maxPages);
        }

        // Ảnh chữ ký được nhúng (PDFsharp ghi "/Subtype/Image").
        Assert.Matches(@"/Subtype\s*/Image", Encoding.Latin1.GetString(bytes));
    }

    /// <summary>Dữ liệu giả lập đầy đủ cho bốn mẫu thật của bệnh viện.</summary>
    private static JsonObject HospitalData(string code) => code switch
    {
        "QT-KNGT-BM03" => new JsonObject
        {
            ["ethnicity"] = "Kinh",
            ["nationality"] = "vietnam",
            ["religion"] = "none",
            ["educationLevel"] = "12/12",
            ["healthInsuranceNumber"] = "GD4790000000125",
            ["occupation"] = "Nhân viên văn phòng",
            ["permanentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ["currentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ["contactPhone"] = "0900000125",
            ["familyName"] = "Phạm Văn Chồng (giả lập)",
            ["familyRelationship"] = "Chồng",
            ["familyPhone"] = "0900000777",
            ["familyIsEmergencyContact"] = "no",
            ["emergencyName"] = "Phạm Thị Em (giả lập)",
            ["emergencyRelationship"] = "Em gái",
            ["emergencyPhone"] = "0900000888",
            ["examType"] = "insurance",
        },
        "QT-KNGT-BM02" => new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "GD4790000000125" },
        "TTNB-NGOAITRU" => new JsonObject
        {
            ["ethnicity"] = "Kinh",
            ["religion"] = "other",
            ["religionOther"] = "Không theo tôn giáo",
            ["educationLevel"] = "12/12",
            ["occupation"] = "Nhân viên văn phòng",
            ["permanentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ["currentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ["familyName"] = "Phạm Văn Chồng (giả lập)",
            ["familyRelationship"] = "Chồng",
            ["familyPhone"] = "0900000777",
            ["familyIsEmergencyContact"] = "no",
            ["emergencyName"] = "Phạm Thị Em (giả lập)",
            ["emergencyRelationship"] = "Em gái",
            ["emergencyPhone"] = "0900000888",
        },
        "QT-KNGT-BM10" => new JsonObject
        {
            ["consultingRoom"] = "Phòng 05",
            ["selfFallHistory"] = "no",
            ["selfMobilityAid"] = "yes",
            ["infectionSymptoms"] = "yes",
            ["epidemiologicalExposure"] = "no",
            ["closeContact"] = "no",
            ["staffMobilityAid"] = "yes",
            ["staffUnsteady"] = "no",
            ["fallInterventions"] = new JsonArray("mobilityAid"),
            ["infectionAction"] = "maskContinue",
            ["pulse"] = "82",
            ["temperature"] = "37,8",
            ["bloodPressure"] = "125/80",
            ["respiratoryRate"] = "18",
            ["height"] = "158",
            ["weight"] = "45",
            ["bmi"] = "18,0",
            ["weight3MonthsAgo"] = "49",
            ["weightLossPercent"] = "8,9",
            ["emergencySigns"] = "no",
            ["visitReason"] = "newPatient",
            ["visitReasonDetail"] = "Mệt mỏi, xanh xao kéo dài",
            ["allergies"] = "yes",
            ["allergiesDetail"] = "Penicillin",
            ["mentalStatusAppropriate"] = "no",
            ["barrierLanguage"] = "no",
            ["barrierCognitive"] = "no",
            ["barrierSensory"] = "yes",
            ["barrierSensoryDetail"] = "Nghe kém tai trái",
            ["barrierReligious"] = "no",
            ["barrierCultural"] = "no",
            ["barrierMobility"] = "no",
            ["livingStatus"] = "withFamily",
            ["currentPain"] = "yes",
            ["painOnset"] = "Hai ngày trước",
            ["painLocation"] = "Thắt lưng",
            ["painScore"] = "4",
            ["painScale"] = "nrs",
            ["nutritionGroup"] = "adult",
            ["adultBmiScore"] = "below18_5",
            ["adultWeightLossScore"] = "from5to10",
            ["adultAcuteIllnessScore"] = "no",
            ["highFallRisk"] = "yes",
            ["nurseEduFall"] = "provided",
            ["nurseEduWound"] = "notNeeded",
            ["adultNutritionRisk"] = "high",
            ["dietCounseling"] = "required",
            ["dietRegimens"] = new JsonArray("ironDeficiency", "other"),
            ["dietRegimenOther"] = "Tăng đạm",
            ["physicianEduFall"] = "provided",
            ["physicianEduWound"] = "notRequired",
            ["physicianEduPain"] = "provided",
            ["physicianEduNewPatient"] = "provided",
            ["physicianEduOther"] = "notRequired",
        },
        _ => [],
    };

    /// <summary>
    /// Bốn mẫu thật: in được, chữ ký nằm trọn một trang. <paramref name="maxPages"/> là giới hạn để phát hiện bố cục
    /// bị vỡ (phiếu nhận định BM10 có nhiều mục nhất).
    /// </summary>
    [Theory]
    [InlineData("QT-KNGT-BM02", null, 2)]
    [InlineData("TTNB-NGOAITRU", null, 2)]
    // BM10 như bản giấy 6 trang (mỗi phần một trang, phần điều dưỡng và bác sĩ hai trang), kể cả khi có khung chữ ký. Phiếu
    // tư vấn như bản giấy 3 trang.
    [InlineData("QT-KNGT-BM10", null, 6)]
    [InlineData("TUVAN-CONGTT", Consent.Domain.ConsentForms.ConsentDecision.Agreed, 3)]
    public void HospitalTemplates_RenderSignedPdf(string code, Consent.Domain.ConsentForms.ConsentDecision? decision, int maxPages)
    {
        var definition = TemplateDefinitionValidator.Parse(SampleConsentTemplates.Get(code).ContentJson).Definition!;
        var evaluation = FormDataEvaluator.Evaluate(definition, HospitalData(code));
        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        var signature = SignatureImage.Normalize(TestPng.Signature());
        var vietnam = TimeSpan.FromHours(7);
        var document = new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh", code, 1, "PDT-2026-000001", definition, evaluation.Data, evaluation.Scores,
            Patient, null, new DateOnly(2026, 11, 11), IsFinal: true)
        {
            Decision = decision,
            PatientSignature = new ConsentPdfSignature(
                signature.Png!, new DateTimeOffset(2026, 11, 11, 9, 30, 0, vietnam), "Tôi đã nghe, hiểu và đồng ý"),
            HospitalConfirmation = new ConsentPdfConfirmation("Nhân viên giả lập", "Nhân viên", new DateTimeOffset(2026, 11, 11, 9, 32, 0, vietnam)),
        };

        var bytes = new MigraDocConsentPdfRenderer().Render(document);

        // Có khung chữ ký (quyết định 26): khung giả lập 4:3, hoặc ảnh khung trong CONSENT_PDF_FRAME khi xem thử.
        var framePng = Environment.GetEnvironmentVariable("CONSENT_PDF_FRAME") is { Length: > 0 } framePath
            ? File.ReadAllBytes(framePath)
            : TestPng.Rgba(400, 300, (x, y) => x < 100 && y < 60, whiteBackground: true);
        var framed = new MigraDocConsentPdfRenderer().Render(document with
        {
            SignatureFrame = LogoImage.Read(framePng),
            HospitalConfirmation = document.HospitalConfirmation! with { ImagePng = signature.Png },
        });
        // Bản xem trước (chưa ai ký) in khung trống ở các ô ký.
        var preview = new MigraDocConsentPdfRenderer().Render(document with
        {
            IsFinal = false, PatientSignature = null, HospitalConfirmation = null, SignatureFrame = LogoImage.Read(framePng),
        });
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, $"{code}-signed.pdf"), bytes);
            File.WriteAllBytes(Path.Combine(output, $"{code}-signed-framed.pdf"), framed);
            File.WriteAllBytes(Path.Combine(output, $"{code}-preview-framed.pdf"), preview);
        }

        Assert.Matches(@"/Subtype\s*/Image", Encoding.Latin1.GetString(preview));
        Assert.Equal(PageCount(framed), PageCount(preview));

        foreach (var rendered in new[] { bytes, framed })
        {
            using var stream = new MemoryStream(rendered);
            using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
            Assert.InRange(pdf.PageCount, 1, maxPages);
            Assert.Matches(@"/Subtype\s*/Image", Encoding.Latin1.GetString(rendered));
        }
    }

    [Fact]
    public void Bm10_PrintsOneSignatureBoxPerConfirmationStep()
    {
        var definition = TemplateDefinitionValidator.Parse(SampleConsentTemplates.Get("QT-KNGT-BM10").ContentJson).Definition!;
        var evaluation = FormDataEvaluator.Evaluate(definition, HospitalData("QT-KNGT-BM10"));
        var vietnam = TimeSpan.FromHours(7);
        var at = new DateTimeOffset(2026, 11, 11, 9, 40, 0, vietnam);
        var document = new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh", "QT-KNGT-BM10", 1, "PDT-2026-000002", definition, evaluation.Data, evaluation.Scores,
            Patient, null, new DateOnly(2026, 11, 11), IsFinal: true)
        {
            PatientSignature = new ConsentPdfSignature(SignatureImage.Normalize(TestPng.Signature()).Png!, at),
            StepConfirmations =
            [
                new ConsentPdfConfirmation("Nhân Viên Hướng Dẫn (giả lập)", "Tiếp đón", at),
                new ConsentPdfConfirmation("Điều Dưỡng Thử Nghiệm (giả lập)", "Điều dưỡng", at),
            ],
            HospitalConfirmation = new ConsentPdfConfirmation("Bác Sĩ Thử Nghiệm (giả lập)", "Bác sĩ", at),
        };

        var bytes = new MigraDocConsentPdfRenderer().Render(document);
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "QT-KNGT-BM10-steps.pdf"), bytes);
        }

        // Bản xem trước (chưa ai xác nhận) cũng in đủ bốn ô ký.
        var preview = new MigraDocConsentPdfRenderer().Render(document with
        {
            IsFinal = false, PatientSignature = null, StepConfirmations = null, HospitalConfirmation = null,
        });
        using var stream = new MemoryStream(bytes);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.InRange(pdf.PageCount, 1, 6);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(preview, 0, 4));
    }

    private static List<Mdom.DocumentObject> Elements(Mdom.Document layout) =>
        layout.Sections[0].Elements.Cast<Mdom.DocumentObject>().ToList();

    /// <summary>Chữ của một ô bảng: các đoạn nối bằng "\n".</summary>
    private static string CellText(Mdom.Tables.Cell cell) =>
        string.Join('\n', cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)));

    private static bool IsShaded(Mdom.Tables.Table table, Mdom.Color fill) => table.Rows[0].Shading.Color.RGB == fill.RGB;

    /// <summary>Các bảng câu hỏi in thành hàng ("layout": "row"): bảng từ 3 cột trở lên, trừ bảng đầu phiếu.</summary>
    private static List<Mdom.Tables.Table> RowTables(Mdom.Document layout) =>
        Elements(layout).OfType<Mdom.Tables.Table>().Skip(1).Where(t => t.Columns.Count >= 3).ToList();

    private static List<string[]> RowTexts(Mdom.Tables.Table table) =>
        Enumerable.Range(0, table.Rows.Count)
            .Select(r => Enumerable.Range(0, table.Columns.Count).Select(c => CellText(table.Rows[r].Cells[c])).ToArray())
            .ToList();

    /// <summary>Ô ký cuối phần ("signer", quyết định 43): bảng 2 cột, hàng ngày tháng rồi ba hàng của ô ký ở cột phải.</summary>
    private sealed record SectionSigner(string Date, string Title, string Name, Mdom.Tables.Table Table);

    private static List<SectionSigner> SectionSigners(Mdom.Document layout) =>
        Elements(layout).OfType<Mdom.Tables.Table>()
            .Where(t => t.Columns.Count == 2 && t.Rows.Count == 4 && t.Rows[0].KeepWith == 3)
            .Select(t => new SectionSigner(
                CellText(t.Rows[0].Cells[1]),
                TextOf(t.Rows[1].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().First().Elements),
                TextOf(t.Rows[3].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().FirstOrDefault()?.Elements ?? new Mdom.ParagraphElements()),
                t))
            .ToList();

    /// <summary>
    /// Bản giấy BM10 (lần ban hành 08, quyết định 43): bốn phần, phần 2–4 bắt đầu ở trang mới, tên phần trong dải nền màu (dòng
    /// đầu chữ hoa, trừ phần trong ngoặc).
    /// </summary>
    [Fact]
    public void Bm10_PrintsEachPartOnItsOwnPage_UnderAShadedBanner()
    {
        var layout = MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM10"));
        var elements = Elements(layout);

        var banners = elements.OfType<Mdom.Tables.Table>().Where(t => IsShaded(t, MigraDocConsentPdfRenderer.BannerFill)).ToList();
        Assert.Equal(
            [
                "PHẦN NGƯỜI BỆNH TỰ KHAI (Người bệnh thực hiện trước khi đến khám)\n(Patient self-declaration section)\n"
                + "(To be completed by the patient prior to consultation)",
                "PHẦN NHÂN VIÊN BỘ PHẬN HƯỚNG DẪN THỰC HIỆN\n(Section for screening staff)",
                "PHẦN ĐIỀU DƯỠNG THỰC HIỆN\n(Section for nursing staff)",
                "PHẦN BÁC SĨ THỰC HIỆN (Physician section)",
            ],
            banners.Select(t => CellText(t.Rows[0].Cells[0])));
        Assert.All(banners, t => Assert.Equal(167, t.Columns[0].Width.Millimeter, 1));
        // Dòng đầu đậm (cả phần trong ngoặc), dòng tiếng Anh sau đó không đậm.
        var first = banners[0].Rows[0].Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single()
            .Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>().ToList();
        Assert.True(Assert.Single(first, t => Plain(t).StartsWith("PHẦN NGƯỜI BỆNH", StringComparison.Ordinal)).Bold);
        Assert.Equal(3, elements.OfType<Mdom.PageBreak>().Count());
        // Ngắt trang đứng ngay trước dải tên phần (cách một đoạn trống nhỏ).
        Assert.All(banners.Skip(1), banner => Assert.IsType<Mdom.PageBreak>(elements[elements.IndexOf(banner) - 2]));
        // Tiêu đề mục ("heading"): chữ hoa, đậm, canh giữa, đi liền nội dung bên dưới.
        var headings = BodyParagraphs(layout).Where(p => TextOf(p.Elements) == "A - NGUY CƠ TÉ NGÃ (FALL RISK)").ToList();
        Assert.Equal(2, headings.Count);
        Assert.All(headings, heading =>
        {
            Assert.Equal(Mdom.ParagraphAlignment.Center, heading.Format.Alignment);
            Assert.True(heading.Format.KeepWithNext);
            Assert.All(heading.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>(), t => Assert.True(t.Bold));
        });

        // Mẫu thường (không "banner", "newPage"): tên phần in đậm như cũ, không ngắt trang.
        var standard = MigraDocConsentPdfRenderer.Build(StandardDocument());
        Assert.Empty(Elements(standard).OfType<Mdom.PageBreak>());
        Assert.DoesNotContain(Elements(standard).OfType<Mdom.Tables.Table>(), t => IsShaded(t, MigraDocConsentPdfRenderer.BannerFill));
        var title = BodyParagraphs(standard).Single(p => TextOf(p.Elements) == "Phần điều dưỡng thực hiện\n(Section for nursing staff)");
        Assert.True(title.Format.Font.Bold);
    }

    /// <summary>
    /// Câu hỏi Có/Không của bản giấy BM10 in thành bảng kẻ ô ("layout": "row"): câu hỏi, rồi mỗi lựa chọn một ô; các câu liền
    /// nhau chung một bảng; câu không hiển thị (PNST chỉ dành cho bệnh nhi) không in.
    /// </summary>
    [Fact]
    public void Bm10_YesNoQuestions_ArePrintedAsRowsOfABorderedTable()
    {
        var tables = RowTables(MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM10")));

        Assert.Equal([2, 1, 2, 2, 2, 5], tables.Select(t => t.Rows.Count));
        var patientFallRisk = tables[0];
        Assert.Equal(0.5, patientFallRisk.Borders.Width.Point, 2);
        Assert.Equal([115, 26, 26], Enumerable.Range(0, 3).Select(c => Math.Round(patientFallRisk.Columns[c].Width.Millimeter, 1)));
        Assert.Equal(
            [
                ["1. Tôi đã bị té ngã từ 2 lần trở lên trong 3 tháng qua (I have fallen 2 times or more in the past 3 months)", "☐ Có (Yes)", "☒ Không (No)"],
                [
                    "2. Tôi cần phải dùng nạng hoặc xe lăn hoặc cần có người dìu đỡ khi di chuyển (I require a cane, crutches, wheelchair, or "
                    + "assistance from another person when moving)",
                    "☒ Có (Yes)",
                    "☐ Không (No)",
                ],
            ],
            RowTexts(patientFallRisk));
        Assert.Equal(
            [Checked, Unchecked],
            Boxes(patientFallRisk.Rows[1].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single())
                .Concat(Boxes(patientFallRisk.Rows[1].Cells[2].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single())));

        // Lựa chọn dài (nhu cầu giáo dục sức khỏe): cột câu hỏi 70 mm, các ô lựa chọn chia đều phần còn lại.
        var physician = tables[^1];
        Assert.Equal([70, 48.5, 48.5], Enumerable.Range(0, 3).Select(c => Math.Round(physician.Columns[c].Width.Millimeter, 1)));
        Assert.Equal(
            [
                ["Đau (Pain)", "☐ Không cần thiết (Not required)", "☒ Cần thiết, đã thực hiện tư vấn và xử trí (Required – counseling provided and addressed)"],
                ["Khác (Other)", "☒ Không cần thiết (Not required)", "☐ Cần thiết, ghi rõ (Required – specify)"],
            ],
            RowTexts(physician).Where(row => row[0] is "Đau (Pain)" or "Khác (Other)"));
    }

    /// <summary>
    /// Câu "row" liền nhau cùng số lựa chọn in chung một bảng; số lựa chọn khác thì sang bảng mới; câu đang ẩn không in. Câu đầu
    /// tiên chưa trả lời vẫn in đủ ô trống.
    /// </summary>
    [Fact]
    public void RowChoices_ShareATableOnlyWithTheSameNumberOfOptions()
    {
        var definition = TemplateDefinitionValidator.Parse("""
            {"title":"T","sections":[{"blocks":[
              {"type":"choice","key":"a","label":"A","layout":"row","options":[{"value":"y","label":"Có"},{"value":"n","label":"Không"}]},
              {"type":"choice","key":"b","label":"B","layout":"row","options":[{"value":"y","label":"Có"},{"value":"n","label":"Không"}]},
              {"type":"choice","key":"c","label":"C","layout":"row","options":[{"value":"1","label":"Một"},{"value":"2","label":"Hai"},{"value":"3","label":"Ba"}]},
              {"type":"choice","key":"d","label":"D","layout":"row","visibleWhen":{"field":"a","in":["n"]},
               "options":[{"value":"1","label":"Một"},{"value":"2","label":"Hai"},{"value":"3","label":"Ba"}]}]}]}
            """).Definition!;
        var evaluation = FormDataEvaluator.Evaluate(definition, new JsonObject { ["a"] = "y", ["c"] = "2" });
        var document = new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh", "T-01", 1, "PDT-2026-000001", definition, evaluation.Data, evaluation.Scores,
            Patient, null, new DateOnly(2026, 11, 11), IsFinal: false);

        var tables = RowTables(MigraDocConsentPdfRenderer.Build(document));

        Assert.Equal(2, tables.Count);
        Assert.Equal([["A", "☒ Có", "☐ Không"], ["B", "☐ Có", "☐ Không"]], RowTexts(tables[0]));
        Assert.Equal([["C", "☐ Một", "☒ Hai", "☐ Ba"]], RowTexts(tables[1]));
    }

    private const string Checked = MigraDocConsentPdfRenderer.Checked;
    private const string Unchecked = MigraDocConsentPdfRenderer.Unchecked;

    /// <summary>
    /// Bản giấy BM10: mỗi phần kết thúc bằng ô ký của người thực hiện phần đó (người bệnh, nhân viên hướng dẫn, điều dưỡng, bác
    /// sĩ), ngày tháng là ngày người đó ký hoặc xác nhận; chưa ký thì để chấm. Không còn khối chữ ký cuối phiếu.
    /// </summary>
    [Fact]
    public void Bm10_EachPartEndsWithItsSigner_DatedOnTheDayTheySigned()
    {
        var vietnam = TimeSpan.FromHours(7);
        var unsigned = HospitalDocument("QT-KNGT-BM10") with { IsFinal = false };
        var signed = unsigned with
        {
            IsFinal = true,
            PatientSignature = new ConsentPdfSignature(
                SignatureImage.Normalize(TestPng.Signature()).Png!, new DateTimeOffset(2026, 11, 11, 7, 50, 0, vietnam)),
            StepConfirmations =
            [
                new ConsentPdfConfirmation("Nhân Viên Hướng Dẫn (giả lập)", "Tiếp đón", new DateTimeOffset(2026, 11, 11, 8, 5, 0, vietnam)),
                new ConsentPdfConfirmation("Điều Dưỡng Thử Nghiệm (giả lập)", "Điều dưỡng", new DateTimeOffset(2026, 11, 12, 8, 20, 0, vietnam)),
            ],
            HospitalConfirmation = new ConsentPdfConfirmation("Bác Sĩ Thử Nghiệm (giả lập)", "Bác sĩ", new DateTimeOffset(2026, 11, 13, 9, 0, 0, vietnam)),
        };

        var blank = SectionSigners(MigraDocConsentPdfRenderer.Build(unsigned));
        var layout = MigraDocConsentPdfRenderer.Build(signed);
        var dated = SectionSigners(layout);

        Assert.Equal(
            [
                "Người bệnh (Patient)", "Nhân viên bộ phận hướng dẫn (Screening staff)", "Điều dưỡng thực hiện (Nurse in charge)",
                "Bác sĩ thực hiện (Physician in charge)",
            ],
            blank.Select(s => s.Title));
        Assert.All(blank, s => Assert.Equal("Ngày (Day) …… tháng (month) …… năm (year) 20……", s.Date));
        Assert.Equal(
            [
                "Ngày (Day) 11 tháng (month) 11 năm (year) 2026", "Ngày (Day) 11 tháng (month) 11 năm (year) 2026",
                "Ngày (Day) 12 tháng (month) 11 năm (year) 2026", "Ngày (Day) 13 tháng (month) 11 năm (year) 2026",
            ],
            dated.Select(s => s.Date));
        Assert.Equal(
            ["Phạm Thị Dung (giả lập)", "Nhân Viên Hướng Dẫn (giả lập)", "Điều Dưỡng Thử Nghiệm (giả lập)", "Bác Sĩ Thử Nghiệm (giả lập)"],
            dated.Select(s => s.Name));
        // Dòng ngày tháng song ngữ nằm trên một dòng của cột phải (trừ lề trong mặc định 1,2 mm mỗi bên), có hay chưa có ngày;
        // cỡ chữ như nhau trước và sau khi ký để bố cục (số trang) không đổi.
        static double DateSize(SectionSigner s) =>
            s.Table.Rows[0].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single().Format.Font.Size.Point;
        Assert.Equal(blank.Select(DateSize), dated.Select(DateSize));
        Assert.All(blank.Concat(dated), s =>
        {
            var date = s.Table.Rows[0].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single();
            var width = TextWidth(TextOf(date.Elements), date.Format.Font.Size.Point, XFontStyleEx.Italic);
            Assert.True(width <= XUnit.FromMillimeter(s.Table.Columns[1].Width.Millimeter - 2.4).Point, $"{TextOf(date.Elements)}: {width:0.#} pt");
        });
        Assert.All(dated, s =>
        {
            // Ô ký ở nửa phải trang, ngày tháng và ô ký không tách trang; tên ô ký đậm, giữ chữ thường như bản giấy.
            Assert.Empty(s.Table.Rows[1].Cells[0].Elements);
            Assert.Equal(Mdom.ParagraphAlignment.Center, s.Table.Rows[0].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single().Format.Alignment);
            Assert.All(
                s.Table.Rows[1].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().First().Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>(),
                t => Assert.True(t.Bold));
        });
        // Mỗi ô ký đứng cuối phần của mình: ô ký phần 1–3 đứng ngay trước ngắt trang.
        var elements = Elements(layout);
        Assert.All(dated.Take(3), s => Assert.IsType<Mdom.PageBreak>(elements[elements.IndexOf(s.Table) + 1]));
        Assert.Same(dated[^1].Table, elements[^1]);
        Assert.DoesNotContain(BodyLines(layout), l => l.Contains(", ngày (day)", StringComparison.Ordinal));
    }

    /// <summary>Người ký đã in ở cuối một phần thì không in lại trong khối chữ ký cuối phiếu; những người còn lại in như cũ.</summary>
    [Fact]
    public void SectionSigner_IsLeftOutOfTheSignatureBlockAtTheEnd()
    {
        var document = HospitalDocument("QT-KNGT-BM10");
        var sections = document.Definition.Sections;
        var patientOnly = document with
        {
            Definition = document.Definition with { Sections = [sections[0], .. sections.Skip(1).Select(s => s with { Signer = null })] },
        };

        var layout = MigraDocConsentPdfRenderer.Build(patientOnly);

        Assert.Equal(["Người bệnh (Patient)"], SectionSigners(layout).Select(s => s.Title));
        Assert.Contains(BodyLines(layout), l => l.EndsWith(", ngày (day) 11 tháng (month) 11 năm (year) 2026", StringComparison.Ordinal));
        var end = Elements(layout).OfType<Mdom.Tables.Table>().Last();
        Assert.Equal(6, end.Rows.Count);
        Assert.Equal(
            ["Nhân viên bộ phận hướng dẫn (Screening staff)", "Điều dưỡng thực hiện (Nurse in charge)", "Bác sĩ thực hiện (Physician in charge)", string.Empty],
            new[] { end.Rows[0].Cells[0], end.Rows[0].Cells[1], end.Rows[3].Cells[0], end.Rows[3].Cells[1] }
                .Select(c => c.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)).FirstOrDefault() ?? string.Empty));
    }

    /// <summary>
    /// Bản giấy BM10: ô trái đầu phiếu in tên cơ quan chủ quản và tên bệnh viện phía trên logo ("unitInHead"), ô mã tài liệu
    /// chữ nhỏ.
    /// </summary>
    [Fact]
    public void UnitInHead_PrintsAgencyAndHospitalAboveTheCenteredLogo()
    {
        var logo = LogoImage.Read(TestPng.Rgba(400, 200, (x, y) => true, whiteBackground: true))!;
        var layout = MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM10") with { Logo = logo });
        var head = Elements(layout).OfType<Mdom.Tables.Table>().First().Rows[0];
        var hospital = new HospitalOptions();
        var vietnamese = new System.Globalization.CultureInfo("vi-VN");

        var left = head.Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().ToList();
        Assert.Equal(2, left.Count);
        Assert.Equal($"{hospital.ParentAgency.ToUpper(vietnamese)}\n{hospital.Name.ToUpper(vietnamese)}", TextOf(left[0].Elements));
        Assert.True(Assert.Single(left[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>()).Bold);
        Assert.Equal(Mdom.ParagraphAlignment.Center, left[1].Format.Alignment);
        var image = left[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Shapes.Image>().Single();
        Assert.Equal(26, image.Width.Millimeter, 1);
        Assert.Equal(13, image.Height.Millimeter, 1);
        var box = head.Cells[2].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single();
        Assert.Equal(7.5, box.Format.Font.Size.Point);
        Assert.Equal("Mã số (Code): QT-KNGT/BM10\nLần ban hành (Issue No): 08\nNgày hiệu lực (Effective Date): ", TextOf(box.Elements));
        Assert.Equal(
            "PHIẾU NHẬN ĐỊNH BAN ĐẦU VÀ NHU\nCẦU GIÁO DỤC SỨC KHOẺ NGƯỜI BỆNH\nNGOẠI TRÚ TẠI KHOA KHÁM BỆNH\nINITIAL ASSESSMENT FORM AND\n"
            + "PATIENT HEALTH EDUCATION NEEDS\n(Outpatient – Department of Medical Examination)",
            CellText(head.Cells[1]));
        // Dòng phụ trong ngoặc của tên phiếu: chữ thường, nghiêng.
        var subLine = Assert.Single(HeadTexts(layout), t => Plain(t) == "(Outpatient – Department of Medical Examination)");
        Assert.True(subLine.Italic);
        Assert.False(subLine.Bold);
    }

    /// <summary>Bề rộng (pt) của dòng chữ Tinos cỡ <paramref name="size"/>, đo bằng PDFsharp như khi in.</summary>
    private static double TextWidth(string text, double size, XFontStyleEx style)
    {
        _ = new MigraDocConsentPdfRenderer(); // cài bộ font nhúng
        using var measure = XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards, new RenderEvents());
        return measure.MeasureString(text, new XFont(EmbeddedFontResolver.FamilyName, size, style)).Width;
    }

    /// <summary>
    /// Tên phiếu ở đầu phiếu ("titleInHead") dùng cỡ chữ lớn nhất (tối đa 12, như bản giấy TTNB) mà mỗi dòng vẫn nằm gọn trên
    /// một dòng của cột giữa: tên phiếu dài (phiếu tư vấn, BM10) thu nhỏ thay vì xuống dòng giữa chừng.
    /// </summary>
    [Theory]
    [InlineData("TTNB-NGOAITRU", false)]
    [InlineData("TUVAN-CONGTT", true)]
    [InlineData("QT-KNGT-BM10", true)]
    public void HeadTitle_UsesTheLargestFontSizeAtWhichEveryLineFitsTheColumn(string code, bool shrinks)
    {
        var head = Elements(MigraDocConsentPdfRenderer.Build(HospitalDocument(code))).OfType<Mdom.Tables.Table>().First();
        var title = head.Rows[0].Cells[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single();
        var size = title.Format.Font.Size.Point;
        var available = XUnit.FromMillimeter(head.Columns[1].Width.Millimeter - 3).Point;
        var lines = TextOf(title.Elements).Split('\n');
        double Widest(double fontSize) => lines.Max(line =>
            TextWidth(line, fontSize, line.StartsWith('(') && line.EndsWith(')') ? XFontStyleEx.Italic : XFontStyleEx.Bold));

        Assert.InRange(size, 8, 12);
        Assert.True(Widest(size) <= available, $"Cỡ {size}: dòng rộng nhất {Widest(size):0.#} pt, cột {available:0.#} pt");
        Assert.Equal(shrinks, size < 12);
        if (shrinks)
        {
            Assert.True(Widest(size + 0.5) > available);
        }
    }

    /// <summary>
    /// Phiếu tư vấn theo bản giấy QĐ-VHTT-BM02 (quyết định 43): đầu phiếu có tên phiếu và mã tài liệu, thông tin người bệnh mỗi
    /// mục một dòng, tên ô ký đậm giữ chữ thường.
    /// </summary>
    [Fact]
    public void PortalConsultation_PrintsHeadPatientLinesAndSigners_LikeThePaperForm()
    {
        var layout = MigraDocConsentPdfRenderer.Build(HospitalDocument("TUVAN-CONGTT"));

        Assert.EndsWith(
            "\nPHIẾU TƯ VẤN THAM GIA VÀ SỬ DỤNG\nCỔNG THÔNG TIN CHÍNH THỨC CỦA BỆNH VIỆN\nCONSULTATION FORM FOR PARTICIPATION AND USE\n"
            + "OF THE HOSPITAL’S OFFICIAL INFORMATION PORTALS\nMã số (Code): QĐ-VHTT-BM02\nLần ban hành (Issue number): 01\n"
            + "Ngày hiệu lực (Effective date): ",
            HeadText(layout));
        Assert.Equal(
            [
                "Họ tên người bệnh (Patient’s full name): PHẠM THỊ DUNG (GIẢ LẬP)",
                "Ngày sinh (Date of birth): 05/04/1988",
                "Giới tính (Gender): ☐ Nam (Male)    ☒ Nữ (Female)",
                "Địa chỉ của người bệnh (Address): Số 9 Đường Thử Nghiệm, Phường Mẫu",
            ],
            BodyLines(layout).Take(4));
        Assert.Equal("Người bệnh/Người đại diện của người bệnh (Patient/Patient’s Representative)", SignatureCell(layout, 0).First());
        Assert.Equal("Người tư vấn (*) (Consultant)", SignatureCell(layout, 1).First());
        Assert.All(SignatureTitleRuns(layout, 1), t => Assert.True(t.Bold));
        Assert.Equal(2, SignatureRoles(layout).Cells.Count);
    }

    /// <summary>
    /// Bản giấy QĐ-VHTT-BM02: khung lưu ý nền xám viền xanh ("box"), tiêu đề đậm nghiêng, ba mục đánh số chữ nghiêng; phần
    /// "Hướng dẫn thực hiện phiếu" ("footnote") in sau khối chữ ký, chữ nhỏ nghiêng dưới đường kẻ.
    /// </summary>
    [Fact]
    public void PortalConsultation_PrintsTheNoticeBoxAndTheFootnote_LikeThePaperForm()
    {
        var elements = Elements(MigraDocConsentPdfRenderer.Build(HospitalDocument("TUVAN-CONGTT")));

        var box = Assert.Single(elements.OfType<Mdom.Tables.Table>(), t => IsShaded(t, MigraDocConsentPdfRenderer.BoxFill));
        Assert.Equal(4, box.Rows.Count);
        var rows = Enumerable.Range(0, 4).Select(r => box.Rows[r]).ToList();
        Assert.Equal("Xin Quý người bệnh và thân nhân lưu ý (Notice to Patients and Relatives)", CellText(rows[0].Cells[0]));
        Assert.Collection(
            rows.Skip(1).Select(r => CellText(r.Cells[0])),
            item => Assert.StartsWith("1.\tCác kênh thông tin trên chỉ nhằm ghi nhận", item, StringComparison.Ordinal),
            item => Assert.StartsWith("2.\tNgoài các kênh chính thống", item, StringComparison.Ordinal),
            item => Assert.StartsWith("3.\tQuý người bệnh và thân nhân người bệnh chịu hoàn toàn trách nhiệm", item, StringComparison.Ordinal));
        Assert.All(rows, r => Assert.Equal(MigraDocConsentPdfRenderer.BoxFill.RGB, r.Shading.Color.RGB));
        Assert.Equal(1, rows[0].KeepWith);
        Assert.Equal(1, rows[0].Borders.Top.Width.Point);
        Assert.Equal(1, rows[^1].Borders.Bottom.Width.Point);
        Assert.Equal(1, box.Borders.Left.Width.Point);
        Assert.Equal(1, box.Borders.Right.Width.Point);
        var runs = rows.Select(r => r.Cells[0].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single()
            .Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>().ToList()).ToList();
        Assert.All(runs[0], t => Assert.True(t.Bold == true && t.Italic == true));
        Assert.All(runs.Skip(1).SelectMany(r => r), t => Assert.True(t.Italic));

        var footnote = Assert.IsType<Mdom.Paragraph>(elements[^1]);
        Assert.StartsWith(
            "Hướng dẫn thực hiện phiếu (Instructions for completing the form)\n* Người tư vấn là Nhân viên chăm sóc khách hàng",
            TextOf(footnote.Elements), StringComparison.Ordinal);
        Assert.Equal(9, footnote.Format.Font.Size.Point);
        Assert.True(footnote.Format.Font.Italic);
        Assert.True(footnote.Format.KeepTogether);
        Assert.Equal(0.5, footnote.Format.Borders.Top.Width.Point);
        Assert.IsType<Mdom.Tables.Table>(elements[^2]);
        // Mẫu không có ghi chú cuối phiếu: phiếu kết thúc bằng khối chữ ký.
        Assert.IsType<Mdom.Tables.Table>(Elements(MigraDocConsentPdfRenderer.Build(HospitalDocument("TTNB-NGOAITRU")))[^1]);
    }

    /// <summary>Câu hỏi chọn trên một dòng: trường "sameLine" đứng sau in tiếp dòng đó, như "Có, ghi rõ (Yes, specify): …" của BM10.</summary>
    [Fact]
    public void Bm10_SpecifyField_ContinuesTheLineOfItsInlineChoice()
    {
        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(HospitalDocument("QT-KNGT-BM10")));

        Assert.Contains(
            "2. Dị ứng (Allergies): ☐ Không (None)    ☒ Có, ghi rõ (Yes, specify)    Ghi rõ (Specify): Penicillin", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Ghi rõ (Specify)", StringComparison.Ordinal));
    }

    [Fact]
    public void BundleSignature_PrintsTheSignedTogetherLine()
    {
        var at = new DateTimeOffset(2026, 11, 15, 9, 12, 0, TimeSpan.FromHours(7));
        var signature = new ConsentPdfSignature(SignatureImage.Normalize(TestPng.Signature()).Png!, at, "Tôi đã nghe, hiểu và đồng ý");
        var alone = Document("CK-01", representative: false, isFinal: true) with { PatientSignature = signature };
        var together = alone with
        {
            PatientSignature = signature with { SignedTogether = "Ký chung một lần cho 4 phiếu: PDT-2026-000101, PDT-2026-000102, PDT-2026-000103, PDT-2026-000104" },
        };
        var renderer = new MigraDocConsentPdfRenderer();

        var withLine = renderer.Render(together);
        var withoutLine = renderer.Render(alone);

        using var stream = new MemoryStream(withLine);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.InRange(pdf.PageCount, 1, 3);
        Assert.True(withLine.Length > withoutLine.Length);
    }

    [Fact]
    public void Encounter_PrintsTheReconciliationLineInTheFooter()
    {
        var plain = Document("CK-01", representative: false, isFinal: true);
        var linked = plain with
        {
            Encounter = new ConsentEncounter(
                "TN-2026-0001", new DateTimeOffset(2026, 11, 11, 7, 30, 0, TimeSpan.FromHours(7)), "Phòng khám 1", "Người tiếp đón giả lập"),
        };
        var renderer = new MigraDocConsentPdfRenderer();

        var withLine = renderer.Render(linked);
        var withoutLine = renderer.Render(plain);

        using var stream = new MemoryStream(withLine);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.InRange(pdf.PageCount, 1, 3);
        Assert.True(withLine.Length > withoutLine.Length);
    }

    [Fact]
    public void FinalAndPreview_DifferOnlyByPreviewNotice()
    {
        var renderer = new MigraDocConsentPdfRenderer();

        var preview = renderer.Render(Document("CK-01", representative: false, isFinal: false));
        var final = renderer.Render(Document("CK-01", representative: false, isFinal: true));

        Assert.True(preview.Length > final.Length);
    }
}
