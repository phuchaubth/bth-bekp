using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Settings;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>Giấy cam kết nhập viện nội trú in theo bản giấy mã số 40/BV2 (quyết định 202).</summary>
public sealed partial class ConsentPdfRendererTests
{
    private static JsonObject InpatientData() => new()
    {
        ["ethnicity"] = "Kinh",
        ["nationality"] = "vietnam",
        ["religion"] = "buddhism",
        ["educationLevel"] = "12/12",
        ["healthInsuranceNumber"] = "GD4790000000125",
        ["occupation"] = "Nhân viên văn phòng",
        ["permanentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
        ["contactPhone"] = "0900000125",
        ["familyName"] = "Phạm Văn Chồng (giả lập)",
        ["familyRelationship"] = "Chồng",
        ["familyPhone"] = "0900000777",
        ["familyIsEmergencyContact"] = "yes",
        ["submittedId"] = "yes",
        ["submittedInsuranceCard"] = "yes",
        ["submittedReferral"] = "no",
        ["examType"] = "insurance",
    };

    private static ConsentPdfDocument InpatientDocument(JsonObject? data = null, bool isFinal = true)
    {
        var definition = TemplateDefinitionValidator.Parse(
            DefaultConsentTemplates.All.Single(t => t.Code == DefaultConsentTemplates.InpatientAdmissionCode).ContentJson).Definition!;
        var evaluation = FormDataEvaluator.Evaluate(definition, data ?? InpatientData());
        return new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Cấp cứu", DefaultConsentTemplates.InpatientAdmissionCode, 1, "PDT-2026-000202", definition,
            evaluation.Data, evaluation.Scores, Patient, null, new DateOnly(2026, 12, 31), isFinal);
    }

    private static ConsentPdfDocument SignedInpatientForm(JsonObject? data = null)
    {
        var signature = SignatureImage.Normalize(TestPng.Signature());
        var vietnam = TimeSpan.FromHours(7);
        return InpatientDocument(data) with
        {
            PatientSignature = new ConsentPdfSignature(signature.Png!, new DateTimeOffset(2026, 12, 31, 9, 30, 0, vietnam)),
            HospitalConfirmation = new ConsentPdfConfirmation(
                "Điều dưỡng giả lập", "Điều dưỡng", new DateTimeOffset(2026, 12, 31, 9, 32, 0, vietnam)) { ImagePng = signature.Png },
        };
    }

    /// <summary>Phiếu khai "Khác", địa chỉ và giấy tờ dài, người liên hệ khẩn cấp là người khác: nhiều chữ nhất ở phần I.</summary>
    private static JsonObject LongInpatientData()
    {
        var data = InpatientData();
        data["ethnicity"] = "Ê Đê";
        data["nationality"] = "other";
        data["nationalityOther"] = "Lào (giả lập)";
        data["religion"] = "other";
        data["religionOther"] = "Tin Lành (giả lập)";
        data["familyIsEmergencyContact"] = "no";
        data["emergencyName"] = "Phạm Thị Em (giả lập)";
        data["emergencyRelationship"] = "Em gái ruột của người bệnh";
        data["emergencyPhone"] = "0900000888";
        data["submittedOther"] = "Giấy ra viện, kết quả xét nghiệm của bệnh viện tuyến trước, phim X-quang (giả lập)";
        data["examType"] = "onDemandInsurance";
        return data;
    }

    /// <summary>Đầu phiếu: khoa bên trái (bỏ chữ "Khoa" lặp), quốc hiệu hai thứ tiếng ở giữa, mã số bên phải; có logo thì không in tên đơn vị.</summary>
    [Fact]
    public void InpatientForm_HeadFollowsThePaperForm()
    {
        var logo = LogoImage.Read(Convert.FromBase64String(TestLogos.Png64))!;

        var withLogo = MigraDocConsentPdfRenderer.Build(InpatientDocument() with { Logo = logo });
        var withoutLogo = MigraDocConsentPdfRenderer.Build(InpatientDocument());

        Assert.Equal(
            "\nKhoa (Department): Cấp cứu\n"
            + "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM\nĐộc lập - Tự do - Hạnh phúc\n"
            + "SOCIALIST REPUBLIC OF VIETNAM\nIndependence – Freedom – Happiness\n\n"
            + "MS: 40/BV2",
            HeadText(withLogo));
        Assert.Contains("BỆNH VIỆN", HeadText(withoutLogo), StringComparison.Ordinal);
        Assert.All(
            HeadTexts(withLogo).Where(t => Plain(t) is "SOCIALIST REPUBLIC OF VIETNAM" or "Independence – Freedom – Happiness"),
            t => Assert.Equal(MigraDocConsentPdfRenderer.RecordEnglish, t.Color));
    }

    [Theory]
    [InlineData("Khoa Cấp cứu", "Khoa (Department): Cấp cứu")]
    [InlineData("KHOA A (giả lập)", "Khoa (Department): A (giả lập)")]
    [InlineData("Phòng khám Cấp cứu", "Khoa (Department): Phòng khám Cấp cứu")]
    [InlineData("Khoa", "Khoa (Department): Khoa")]
    public void InpatientForm_DepartmentLine_DoesNotRepeatTheWordKhoa(string department, string printed)
    {
        var head = HeadText(MigraDocConsentPdfRenderer.Build(InpatientDocument() with { DepartmentName = department }));

        Assert.Contains($"\n{printed}\n", head, StringComparison.Ordinal);
        var hidden = InpatientDocument() with { DepartmentName = department };
        Assert.DoesNotContain(
            "Department",
            HeadText(MigraDocConsentPdfRenderer.Build(hidden with { Definition = hidden.Definition with { HideDepartment = true } })),
            StringComparison.Ordinal);
    }

    /// <summary>Phần I như bản giấy: 17 mục đánh số, ô lựa chọn hai ô một hàng, dòng phụ thụt vào, chỗ trống kẻ chấm.</summary>
    [Fact]
    public void InpatientForm_PrintsTheSeventeenAdministrativeItems()
    {
        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(InpatientDocument()));

        Assert.Equal(
            [
                "1.\tHọ và Tên (theo Chứng minh/Căn cước) (Full name, as on ID/Passport): PHẠM THỊ DUNG (GIẢ LẬP)",
                "2.\tGiới tính (Gender): \t☐\u00A0Nam (Male)\t☒\u00A0Nữ (Female)",
                "3.\tNgày sinh (theo Chứng minh/Căn cước) (Date of birth, as on ID/Passport): 05/04/1988",
                "4.\tDân tộc (Ethnicity): \t☒\u00A0Kinh\t☐\u00A0Khác, ghi rõ (Other, specify): \t",
                "5.\tQuốc tịch (Nationality): \t☒\u00A0Việt Nam (Vietnamese)\t☐\u00A0Khác, ghi rõ (Other, specify): \t",
                "6.\tTôn giáo (Religion): \t☒\u00A0Phật giáo (Buddhism)\t☐\u00A0Thiên chúa giáo (Catholicism)"
                    + "\n\t☐\u00A0Không (None)\t☐\u00A0Khác (Other, specify): \t",
                "7.\tTrình độ văn hóa (Education level): 12/12",
                "8.\tSố Chứng minh/Căn cước/mã số định danh cá nhân/số hộ chiếu (Personal ID/Passport number): 036188000125",
                "9.\tMã thẻ Bảo hiểm y tế (Health Insurance Card Number): GD4790000000125",
                "10.\tNghề nghiệp (Occupation): Nhân viên văn phòng",
                "11.\tĐịa chỉ thường trú (theo hộ khẩu) (Permanent residence, as on household registration): Số 9 Đường Thử Nghiệm, Phường Mẫu",
                "12.\tChỗ ở hiện nay (Current residence): Số 9 Đường Thử Nghiệm, Phường Mẫu",
                "13.\tSố điện thoại liên lạc (Contact phone number): 0900000125",
                "14.\tHọ và Tên người nhà (Relative of patient's full name): Phạm Văn Chồng (giả lập)",
                "15.\tQuan hệ với người bệnh (Relationship to the patient): Chồng\tSố điện thoại (Phone): 0900000777",
                "16.\tĐây có phải là thông tin của người liên hệ khẩn cấp không? (Is this person the emergency contact?) "
                    + "\n☒\u00A0Có (Yes)\t☐\u00A0Không, điền thêm thông tin dưới đây (No, please provide)",
                "Họ và Tên người liên hệ khẩn cấp (Emergency contact name): \t",
                "Quan hệ với người bệnh (Relationship to the patient): \tSố điện thoại (Phone): \t",
                "17.\tCác giấy tờ người bệnh/thân nhân nộp khi nhập viện (Documents submitted upon admission): ",
                "- Bản sao căn cước/hộ chiếu (Copy of ID/passport): \t☒\u00A0Có (Yes)\t☐\u00A0Không (No)",
                "- Thẻ Bảo hiểm y tế (Health insurance card): \t☒\u00A0Có (Yes)\t☐\u00A0Không (No)",
                "- Giấy chuyển viện (Referral letter): \t☐\u00A0Có (Yes)\t☒\u00A0Không (No)",
                "- Khác (Others): \t",
            ],
            lines.SkipWhile(l => l != "I. Thông tin hành chính (Administrative Information)").Skip(1).TakeWhile(l => !l.StartsWith("II.", StringComparison.Ordinal)));
    }

    /// <summary>Ô "Khác" được chọn đứng riêng một hàng cho đủ chỗ ghi; mục đầu dài thì mục thứ hai xuống dòng thay vì chen ra lề.</summary>
    [Fact]
    public void InpatientForm_LongAnswers_MoveToTheirOwnLine()
    {
        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(InpatientDocument(LongInpatientData())));

        Assert.Contains("4.\tDân tộc (Ethnicity): \t☐\u00A0Kinh\n\t☒\u00A0Khác, ghi rõ (Other, specify): Ê Đê", lines);
        Assert.Contains(
            "5.\tQuốc tịch (Nationality): \t☐\u00A0Việt Nam (Vietnamese)\n\t☒\u00A0Khác, ghi rõ (Other, specify): Lào (giả lập)", lines);
        Assert.Contains(
            "Quan hệ với người bệnh (Relationship to the patient): Em gái ruột của người bệnh\nSố điện thoại (Phone): 0900000888", lines);
        Assert.Contains(
            "- Khác (Others): Giấy ra viện, kết quả xét nghiệm của bệnh viện tuyến trước, phim X-quang (giả lập)", lines);
    }

    /// <summary>Số điện thoại viết liền thì đứng cùng dòng với quan hệ; viết cách, có +84 thì cả nhãn và số xuống dòng, không tách số ra hai dòng.</summary>
    [Theory]
    [InlineData("0900000777", "\t")]
    [InlineData("0900 000 777", "\n")]
    [InlineData("+84900000777", "\n")]
    public void InpatientForm_KeepsThePhoneNumberWithItsLabel(string phone, string separator)
    {
        var data = InpatientData();
        data["familyPhone"] = phone;
        data["familyIsEmergencyContact"] = "no";
        data["emergencyName"] = "Phạm Thị Em (giả lập)";
        data["emergencyRelationship"] = "Mẹ";
        data["emergencyPhone"] = phone;

        var lines = BodyLines(MigraDocConsentPdfRenderer.Build(InpatientDocument(data)));

        Assert.Contains($"15.\tQuan hệ với người bệnh (Relationship to the patient): Chồng{separator}Số điện thoại (Phone): {phone}", lines);
        Assert.Contains($"Quan hệ với người bệnh (Relationship to the patient): Mẹ{separator}Số điện thoại (Phone): {phone}", lines);
    }

    /// <summary>
    /// Phần II–IV: tên phần trên dải nền xám, tiếng Anh không đậm; mỗi thứ tiếng một đoạn (dòng cuối của phần tiếng Việt không bị kéo giãn),
    /// các đoạn của một mục đi cùng nhau.
    /// </summary>
    [Fact]
    public void InpatientForm_BodyFollowsThePaperForm()
    {
        var layout = MigraDocConsentPdfRenderer.Build(InpatientDocument());
        var paragraphs = BodyParagraphs(layout).ToList();
        var lines = paragraphs.Select(p => TextOf(p.Elements)).ToList();

        string[] titles =
        [
            "I. Thông tin hành chính (Administrative Information)", "II. Tư vấn (Counseling)",
            "III. Cam kết của cơ sở khám bệnh, chữa bệnh (Hospital's Commitments)", "IV. Cam kết của người bệnh (Patient's Commitment)",
        ];
        Assert.All(titles, title =>
        {
            var paragraph = paragraphs[lines.IndexOf(title)];
            Assert.Equal(MigraDocConsentPdfRenderer.BoxFill, paragraph.Format.Shading.Color);
            var english = paragraph.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.FormattedText>().Last();
            Assert.False(english.Bold);
            Assert.True(english.Italic);
            Assert.Equal(MigraDocConsentPdfRenderer.RecordEnglish, english.Color);
        });

        Assert.Contains("1.\tLựa chọn hình thức khám bệnh (Selection of Examination Type)", lines);
        Assert.Contains("☒ Khám Bảo hiểm y tế/ Health Insurance examination", lines);
        Assert.Contains("☐ Khám theo yêu cầu (không có thẻ BHYT)/ On-demand examination (without Health Insurance card)", lines);
        // Đoạn canh đều hai lề không có dấu xuống dòng ở giữa (dòng trước dấu đó sẽ bị kéo giãn ra hết bề ngang).
        Assert.All(
            paragraphs.Where(p => p.Format.Alignment == Mdom.ParagraphAlignment.Justify),
            p => Assert.DoesNotContain("\n", TextOf(p.Elements), StringComparison.Ordinal));
        Assert.Contains("1.\tNgười bệnh được thông tin", string.Join('\n', paragraphs
            .Where(p => p.Format.Alignment == Mdom.ParagraphAlignment.Justify).Select(p => TextOf(p.Elements))), StringComparison.Ordinal);
        var statement = lines.IndexOf("3.\tTôi tin rằng người bệnh/thân nhân hiểu những điều đã giải thích.");
        Assert.Equal("(I believe that the patient/guardian understands what I have explained.)", lines[statement + 1]);
        // Cả hai đoạn đi cùng ô ký phía sau; thẳng cột với nhau.
        Assert.True(paragraphs[statement].Format.KeepWithNext);
        Assert.True(paragraphs[statement + 1].Format.KeepWithNext);
        Assert.Equal(paragraphs[statement].Format.LeftIndent.Point, paragraphs[statement + 1].Format.LeftIndent.Point);
    }

    /// <summary>
    /// Phiếu thường gọn trong bốn trang (hai tờ in hai mặt), kể cả khi khai nhiều; khai nhiều và có khung chữ ký thì có thể sang trang
    /// năm, nhất là khi thân nhân ký thay. Người cung cấp thông tin ký ngay dưới phần III, người bệnh ký ngay dưới phần IV.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InpatientForm_IsSignedAfterEachCommitment_OnFourPages(bool longAnswers)
    {
        var signed = SignedInpatientForm(longAnswers ? LongInpatientData() : null);
        var logo = LogoImage.Read(TestPng.Rgba(800, 280, (x, y) => (x / 40 + y / 40) % 2 == 0, whiteBackground: true));

        var bytes = new MigraDocConsentPdfRenderer().Render(signed with { Logo = logo });
        var text = SectionText(MigraDocConsentPdfRenderer.Build(signed).Sections[0]);

        Assert.Equal(4, PageCount(bytes));
        Assert.Equal(4, PageCount(new MigraDocConsentPdfRenderer().Render(signed with { SignatureFrame = TestFrame() })));
        Assert.Equal(4, PageCount(new MigraDocConsentPdfRenderer().Render(signed with { Representative = Spouse })));
        Assert.InRange(
            PageCount(new MigraDocConsentPdfRenderer().Render(signed with { SignatureFrame = TestFrame(), Representative = Spouse })), 4, 5);
        var order = new[]
        {
            "III. Cam kết của cơ sở", "Người cung cấp thông tin (Information provider)", "Điều dưỡng giả lập",
            "IV. Cam kết của người bệnh", "Người bệnh/thân nhân (Patient/Representative)", "Phạm Thị Dung (giả lập)",
        }.Select(part => text.IndexOf(part, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);

        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            var name = longAnswers ? "40-BV2-long" : "40-BV2";
            File.WriteAllBytes(Path.Combine(output, $"{name}.pdf"), bytes);
            File.WriteAllBytes(Path.Combine(output, $"{name}-framed.pdf"), new MigraDocConsentPdfRenderer().Render(signed with { SignatureFrame = TestFrame() }));
            File.WriteAllBytes(
                Path.Combine(output, $"{name}-representative.pdf"), new MigraDocConsentPdfRenderer().Render(signed with { Representative = Spouse }));
            File.WriteAllBytes(
                Path.Combine(output, "40-BV2-blank.pdf"), new MigraDocConsentPdfRenderer().Render(InpatientDocument([], isFinal: false)));
        }
    }

    /// <summary>Chỉ mẫu khai "medicalRecordStyle" in kiểu này: in mẫu nhập viện trước không đổi bản in của mẫu khác sau đó.</summary>
    [Fact]
    public void InpatientForm_DoesNotChangeHowOtherFormsPrint()
    {
        var outpatient = HospitalDocument("TTNB-NGOAITRU");
        var before = Layout(MigraDocConsentPdfRenderer.Build(outpatient));

        MigraDocConsentPdfRenderer.Build(InpatientDocument());

        Assert.Equal(before, Layout(MigraDocConsentPdfRenderer.Build(outpatient)));

        static string Layout(Mdom.Document document) => MigraDoc.DocumentObjectModel.IO.DdlWriter.WriteToString(document);
    }
}
