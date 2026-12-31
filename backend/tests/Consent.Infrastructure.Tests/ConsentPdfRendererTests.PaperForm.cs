using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Settings;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>Phiếu đăng ký khám bệnh ngoại trú in theo bản giấy trình duyệt (QT-KNGT/BM03, quyết định 203).</summary>
public sealed partial class ConsentPdfRendererTests
{
    private const string TwoLineAddress =
        "Số 123/45/6 Đường Thử Nghiệm Kéo Dài, Khu phố 3, Phường Mẫu Rất Dài, Thành phố Giả Lập, Tỉnh Giả Lập";

    private static ConsentPdfDocument OutpatientRegistrationWith(Action<JsonObject> change)
    {
        var document = SignedOutpatientRegistration();
        var data = (JsonObject)document.Data.DeepClone();
        change(data);
        return document with { Data = data };
    }

    private static List<string> PatientLines(Mdom.Document layout) =>
    [
        .. BodyLines(layout).SkipWhile(l => l != "PHẦN I. ĐĂNG KÝ THÔNG TIN").Skip(1)
            .TakeWhile(l => !l.StartsWith("PHẦN II", StringComparison.Ordinal)),
    ];

    /// <summary>Đầu phiếu: logo (chưa tải thì tên đơn vị) bên trái, mã tài liệu bên phải, không có quốc hiệu; tên phiếu một dòng, đen, cỡ 16.</summary>
    [Fact]
    public void PaperForm_HeadFollowsThePaperForm()
    {
        var document = SignedOutpatientRegistration();
        var withLogo = MigraDocConsentPdfRenderer.Build(document with { Logo = LogoImage.Read(Convert.FromBase64String(TestLogos.Png64))! });

        Assert.Equal("\nMã số: QT-KNGT/BM03\nLần ban hành: 08\nNgày hiệu lực: ", HeadText(withLogo));
        Assert.Contains("BỆNH VIỆN", HeadText(MigraDocConsentPdfRenderer.Build(document)), StringComparison.Ordinal);
        foreach (var section in withLogo.Sections.Cast<Mdom.Section>())
        {
            var title = section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>()
                .First(p => TextOf(p.Elements) is "PHIẾU ĐĂNG KÝ KHÁM BỆNH NGOẠI TRÚ" or "OUTPATIENT MEDICAL EXAMINATION REGISTRATION FORM");
            Assert.Equal(16, title.Format.Font.Size.Point);
            Assert.True(title.Format.Font.Color.IsEmpty);
        }
    }

    /// <summary>Phần I như bản giấy: 17 mục đánh số, ô lựa chọn thẳng cột, chỗ trống kẻ chấm; ba dòng về người liên hệ khẩn cấp chữ nghiêng.</summary>
    [Fact]
    public void PaperForm_PrintsTheSeventeenAdministrativeItems()
    {
        var layout = MigraDocConsentPdfRenderer.Build(OutpatientRegistrationWith(data =>
        {
            data["familyIsEmergencyContact"] = "no";
            data["emergencyName"] = "Phạm Thị Em (giả lập)";
            data["emergencyRelationship"] = "Em gái";
            data["emergencyPhone"] = "0900000888";
        }));

        Assert.Equal(
            [
                "1.\tHọ và Tên (*): PHẠM THỊ DUNG (GIẢ LẬP)",
                "2.\tGiới tính (*): \t☐\u00A0Nam\t☒\u00A0Nữ",
                "3.\tNgày sinh (*): 05/04/1988",
                "4.\tDân tộc (*): \t☒\u00A0Kinh\t☐\u00A0Khác, ghi rõ: \t",
                "5.\tQuốc tịch (*): \t☒\u00A0Việt Nam\t☐\u00A0Khác, ghi rõ: \t",
                "6.\tTôn giáo (*): \t☐\u00A0Phật giáo\t☒\u00A0Không\n\t☐\u00A0Thiên chúa giáo\t☐\u00A0Khác: \t",
                "7.\tTrình độ văn hóa (*): 12/12",
                "8.\tSố Căn cước/mã số định danh cá nhân/số hộ chiếu: 036188000125",
                "9.\tMã thẻ Bảo hiểm y tế: GD4790000000125",
                "10.\tNghề nghiệp (*): Nhân viên văn phòng",
                "11.\tĐịa chỉ thường trú (*): Số 9 Đường Thử Nghiệm, Phường Mẫu",
                "12.\tChỗ ở hiện nay: Số 9 Đường Thử Nghiệm, Phường Mẫu",
                "13.\tSố điện thoại liên lạc (*): 0900000125",
                "14.\tHọ và Tên người nhà: Phạm Văn Chồng (giả lập)",
                "15.\tQuan hệ với người bệnh: Chồng",
                "16.\tSố điện thoại: 0900000777",
                "17.\tĐây có phải là thông tin của người liên hệ khẩn cấp không? \n☐\u00A0Có\n☒\u00A0Không, điền thêm thông tin dưới đây",
                "Họ và Tên người liên hệ khẩn cấp: Phạm Thị Em (giả lập)",
                "Quan hệ với người bệnh: Em gái",
                "Số điện thoại: 0900000888",
            ],
            PatientLines(layout));

        // Nhãn của ba dòng phụ in nghiêng, giá trị chữ đứng.
        var emergency = BodyParagraphs(layout).Single(p => TextOf(p.Elements).StartsWith("Họ và Tên người liên hệ", StringComparison.Ordinal));
        var parts = emergency.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>().ToList();
        Assert.True(emergency.Format.Font.Italic || parts.Single(t => TextOf(t.Elements).StartsWith("Họ và Tên", StringComparison.Ordinal)).Italic);
        Assert.Contains(parts, t => TextOf(t.Elements) == "Phạm Thị Em (giả lập)" && !t.Italic);
    }

    /// <summary>Chữ ghi thêm ở ô "Khác" không đủ chỗ trên hàng thì ô đó xuống hàng riêng.</summary>
    [Fact]
    public void PaperForm_LongAnswerOfOther_MovesToItsOwnRow()
    {
        var lines = PatientLines(MigraDocConsentPdfRenderer.Build(OutpatientRegistrationWith(data =>
        {
            data["ethnicity"] = "Ê Đê";
            data["nationality"] = "other";
            data["nationalityOther"] = "Cộng hòa Dân chủ Nhân dân Lào (dữ liệu giả lập để thử)";
        })));

        Assert.Contains("4.\tDân tộc (*): \t☐\u00A0Kinh\t☒\u00A0Khác, ghi rõ: Ê Đê", lines);
        Assert.Contains(
            "5.\tQuốc tịch (*): \t☐\u00A0Việt Nam\n\t☒\u00A0Khác, ghi rõ: Cộng hòa Dân chủ Nhân dân Lào (dữ liệu giả lập để thử)", lines);
    }

    /// <summary>
    /// Hai chế độ khám dùng thẻ BHYT có dấu đỏ, cao; dưới câu hỏi là ghi chú "(*)" màu đen rồi hai ghi chú chi phí màu đỏ, chữ 10 nghiêng. Phần
    /// cổng thông tin sang trang mới.
    /// </summary>
    [Theory]
    [InlineData(0, "Khám Bảo hiểm y tế", "Khám theo yêu cầu (có sử dụng thẻ BHYT)", "2.\tCổng thông tin chính thức của bệnh viện")]
    [InlineData(1, "Health Insurance examination", "On-demand examination (with Health Insurance card)",
        "2.\tCounseling on official hospital information channels")]
    public void PaperForm_PrintsTheCostNotesUnderTheQuestion(int version, string insurance, string onDemand, string secondPage)
    {
        var document = SignedOutpatientRegistration();
        var definition = version == 0 ? document.Definition : document.Definition.English!;
        var paragraphs = MigraDocConsentPdfRenderer.Build(document).Sections[version].Elements.Cast<Mdom.DocumentObject>()
            .OfType<Mdom.Paragraph>().ToList();
        var lines = paragraphs.Select(p => TextOf(p.Elements)).ToList();

        Assert.Contains($"☒ {insurance}\u00A0(**)", lines);
        Assert.Contains($"☐ {onDemand}\u00A0(***)", lines);
        var marks = paragraphs.SelectMany(p => p.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>())
            .Where(t => Plain(t) is "(**)" or "(***)").ToList();
        Assert.Equal(2, marks.Count);
        Assert.All(marks, mark =>
        {
            Assert.True(mark.Superscript);
            Assert.Equal(MigraDocConsentPdfRenderer.Note, mark.Color);
        });

        var options = definition.InputBlocks.Single(b => b.Key == "examType").Options!;
        var first = lines.FindIndex(l => l.StartsWith("(*): ", StringComparison.Ordinal));
        Assert.Equal([$"(**): {options[0].Note}", $"(***): {options[1].Note}"], lines.Skip(first + 1).Take(2));
        Assert.All(paragraphs.Skip(first).Take(3), note =>
        {
            Assert.Equal(10, note.Format.Font.Size.Point);
            Assert.True(note.Format.Font.Italic);
        });
        Assert.True(paragraphs[first].Format.Font.Color.IsEmpty);
        Assert.All(paragraphs.Skip(first + 1).Take(2), note => Assert.Equal(MigraDocConsentPdfRenderer.Note, note.Format.Font.Color));
        Assert.True(paragraphs[first - 1].Format.Borders.Bottom.Width > 0);

        Assert.Contains(secondPage, lines.Skip(first + 3));
    }

    /// <summary>
    /// Mỗi bản đúng hai trang như bản giấy, kể cả khi địa chỉ dài, thân nhân ký thay, có khung chữ ký. Khai dài hơn chỗ của trang một thì phần
    /// cổng thông tin nối tiếp ngay, không để trống nửa trang.
    /// </summary>
    [Fact]
    public void PaperForm_EachVersionTakesTwoPages()
    {
        var logo = LogoImage.Read(TestPng.Rgba(800, 420, (x, y) => (x / 40 + y / 40) % 2 == 0, whiteBackground: true));
        var normal = SignedOutpatientRegistration() with { Logo = logo };
        var twoLine = OutpatientRegistrationWith(data =>
        {
            data["permanentAddress"] = TwoLineAddress;
            data["currentAddress"] = TwoLineAddress;
        }) with { Logo = logo };
        var longest = string.Join(' ', Enumerable.Repeat("Đường Thử Nghiệm Kéo Dài", 20));
        var tooLong = OutpatientRegistrationWith(data =>
        {
            data["permanentAddress"] = longest[..300];
            data["currentAddress"] = longest[..300];
            data["ethnicity"] = "Người nước ngoài (Foreigner)";
            data["nationality"] = "other";
            data["nationalityOther"] = longest[..100];
            data["religion"] = "other";
            data["religionOther"] = longest[..100];
            data["educationLevel"] = longest[..100];
            data["occupation"] = longest[..100];
            data["familyName"] = longest[..200];
            data["emergencyName"] = longest[..200];
        }) with { Logo = logo };

        // Phiếu thường in ở mức thưa nhất; phần cổng thông tin sang trang hai, trừ phiếu khai quá dài.
        Assert.Equal((4, MigraDocConsentPdfRenderer.PaperFormFits[0]), Layout(normal));
        Assert.Equal((4, true), PagesAndBreak(twoLine));
        Assert.Equal((4, true), PagesAndBreak(twoLine with { SignatureFrame = TestFrame(), Representative = Spouse }));
        Assert.Equal((4, false), PagesAndBreak(tooLong));
        Assert.Equal(4, PageCount(new MigraDocConsentPdfRenderer().Render(normal)));
        Assert.Equal(4, PageCount(new MigraDocConsentPdfRenderer().Render(tooLong)));
        Assert.Equal(
            [true, true, true, false],
            MigraDocConsentPdfRenderer.PaperFormFits.Select(fit => MigraDocConsentPdfRenderer.Build(tooLong, fit).Sections[0].Elements
                .Cast<Mdom.DocumentObject>().OfType<Mdom.PageBreak>().Any()));

        // Bệnh viện viết thêm vào phần cổng thông tin cho dài hơn một trang: phần này vẫn bắt đầu ở trang hai, in thêm trang ba. Thêm một
        // phần sang trang nữa thì phần đó sang trang bốn.
        var longer = WithLongerSecondPage(normal.Definition, copies: 1);
        Assert.Equal((6, MigraDocConsentPdfRenderer.PaperFormFits[0]), Layout(normal with { Definition = longer }));
        Assert.False(Layout(tooLong with { Definition = longer }).Fit.PageBreaks);
        var twoLonger = WithLongerSecondPage(normal.Definition, copies: 2);
        Assert.Equal((10, MigraDocConsentPdfRenderer.PaperFormFits[0]), Layout(normal with { Definition = twoLonger }));

        static (int Pages, MigraDocConsentPdfRenderer.PaperFormFit Fit) Layout(ConsentPdfDocument document)
        {
            var (renderer, fit) = MigraDocConsentPdfRenderer.LayOutPaperForm(document);
            return (renderer.PageCount, fit);
        }

        static (int Pages, bool Break) PagesAndBreak(ConsentPdfDocument document) => (Layout(document).Pages, Layout(document).Fit.PageBreaks);

        TemplateDefinition WithLongerSecondPage(TemplateDefinition definition, int copies) => definition with
        {
            Sections =
            [
                .. definition.Sections.Where(part => !part.NewPage),
                .. Enumerable.Repeat(definition.Sections.Single(part => part.NewPage), copies).Select(part => part with
                {
                    Blocks = [.. part.Blocks, .. Enumerable.Repeat(new TemplateBlock { Type = BlockTypes.Paragraph, Text = longest }, 6)],
                }),
            ],
            English = definition.English is { } english ? WithLongerSecondPage(english, copies) : null,
        };
    }

    /// <summary>Ghi chú của lựa chọn dùng được ở mẫu in kiểu thường: dấu đỏ ở lựa chọn, ghi chú ngay dưới câu hỏi, trước câu sau.</summary>
    [Fact]
    public void OptionNotes_PrintUnderTheQuestion_OnStandardForms()
    {
        var definition = new TemplateDefinition("Phiếu thử", null, [new TemplateSection("Phần A", [
            new TemplateBlock
            {
                Type = BlockTypes.Choice, Key = "scheme", Label = "Chế độ",
                Options = [new TemplateOption("a", "Gói A", Mark: "(1)", Note: "Trả một phần"), new TemplateOption("b", "Gói B")],
            },
            // Khối không phải câu hỏi chọn thì "options" không có tác dụng, kể cả khi ghi sai.
            new TemplateBlock { Type = BlockTypes.Text, Key = "after", Label = "Câu sau", Options = [null!] },
        ])]);
        Assert.Empty(TemplateDefinitionValidator.Validate(definition));
        var data = FormDataEvaluator.Evaluate(definition, new JsonObject { ["scheme"] = "b", ["after"] = "Trả lời" });
        var document = SignedOutpatientRegistration() with { Definition = definition, Data = data.Data, Scores = data.Scores };

        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(document)).Where(l => l.Length > 0).ToList();

        var question = lines.FindIndex(l => l.StartsWith("Chế độ", StringComparison.Ordinal));
        Assert.Equal(["☐ Gói A\u00A0(1)", "☒ Gói B", "(1): Trả một phần"], lines.Skip(question + 1).Take(3));
        Assert.StartsWith("Câu sau", lines[question + 4], StringComparison.Ordinal);
    }

    /// <summary>In phiếu này trước không đổi bản in của mẫu khác sau đó.</summary>
    [Fact]
    public void PaperForm_DoesNotChangeHowOtherFormsPrint()
    {
        // Phiếu nhận định in theo đường riêng, không tự đặt lại kiểu in, nên quên trả lại kiểu in là lộ ở phiếu này.
        var others = new[] { StandardDocument(), AssessmentDocument(completed: true), HospitalDocument("TTNB-NGOAITRU"), InpatientDocument() };
        var before = others.Select(Layout).ToList();

        Assert.All(others.Zip(before), other =>
        {
            new MigraDocConsentPdfRenderer().Render(SignedOutpatientRegistration());
            Assert.Equal(other.Second, Layout(other.First));
        });

        static string Layout(ConsentPdfDocument document) =>
            MigraDoc.DocumentObjectModel.IO.DdlWriter.WriteToString(MigraDocConsentPdfRenderer.Build(document));
    }
}
