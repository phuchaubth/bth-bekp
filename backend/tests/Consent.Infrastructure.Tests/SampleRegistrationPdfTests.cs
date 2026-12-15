using Consent.Application.SampleRegistrations;
using Consent.Domain.Patients;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// PDF "Phiếu đăng ký thông tin người bệnh" của đơn vị gửi mẫu (quyết định 118) theo bản giấy QT-KNGT/BM03 lần 08: mỗi phiếu một
/// trang A4 đứng, 12 mục đánh số, ô ☒/☐ cho giới tính, dân tộc, tôn giáo; dòng tình trạng và dòng đỏ của phiếu đã thu hồi, đã quá hạn
/// (quyết định 119). Dữ liệu giả lập.
/// </summary>
public sealed class SampleRegistrationPdfTests
{
    private static SampleRegistrationPdfPage Page(
        string number = "CLS-2026-000001",
        Gender gender = Gender.Male,
        string ethnicity = "Kinh",
        string religion = "Không",
        string? alert = null,
        string? citizenId = "001085000123",
        string? status = "Hạn nhận mẫu: 09:00 13/12/2026 (24 giờ kể từ lúc lập phiếu)") => new(
        number,
        "DV01 – Phòng khám Demo (giả lập)",
        "Nguyễn Văn Mẫu (giả lập)",
        gender,
        new DateOnly(1985, 3, 12),
        ethnicity,
        religion,
        "12/12",
        citizenId,
        "DN4790000000123",
        "Kỹ sư",
        "Số 1 Đường Thử Nghiệm (giả lập)",
        null,
        "0900000123",
        "Người lập: Nhân viên đơn vị Demo, lúc 09:00 12/12/2026",
        alert,
        status);

    private static SampleRegistrationPdfDocument Document(params SampleRegistrationPdfPage[] pages) => new(
        "Sở Y tế Giả Lập", "Bệnh viện Giả Lập", null, pages.Length == 0 ? [Page()] : pages, "In lúc 10:00 12/12/2026 · Nhận mẫu Demo");

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            Mdom.Character { SymbolName: Mdom.SymbolName.Tab } => "\t",
            Mdom.Character { SymbolName: Mdom.SymbolName.Blank } => " ",
            _ => string.Empty,
        }));

    private static List<string> Paragraphs(Mdom.Section section) =>
        [.. section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements))];

    private static string HeadText(Mdom.Section section, int cell)
    {
        var table = section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>().First();
        return string.Join('\n', table.Rows[0].Cells[cell].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)));
    }

    [Fact]
    public void OnePortraitA4Page_PerForm_WithTheHeadOfThePaperForm()
    {
        var document = MigraDocSampleRegistrationPdfRenderer.Build(Document(Page(), Page("CLS-2026-000002")));

        Assert.Equal(2, document.Sections.Count);
        var section = document.Sections[0];
        Assert.Equal(Mdom.Orientation.Portrait, section.PageSetup.Orientation);
        Assert.Equal(Mdom.PageFormat.A4, section.PageSetup.PageFormat);
        Assert.Equal("SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP", HeadText(section, 1));
        Assert.Equal("Mã số: QT-KNGT/BM03\nLần ban hành: 08\nNgày hiệu lực: ", HeadText(section, 2));
        var paragraphs = Paragraphs(section);
        Assert.Equal("PHIẾU ĐĂNG KÝ THÔNG TIN NGƯỜI BỆNH", paragraphs[0]);
        Assert.Equal(
            "Đơn vị gửi mẫu: DV01 – Phòng khám Demo (giả lập)\nSố phiếu: CLS-2026-000001\nHạn nhận mẫu: 09:00 13/12/2026 (24 giờ kể từ lúc lập phiếu)",
            paragraphs[1]);
        Assert.Contains("Số phiếu: CLS-2026-000002", Paragraphs(document.Sections[1])[1], StringComparison.Ordinal);
    }

    [Fact]
    public void TwelveNumberedItems_AsOnThePaperForm()
    {
        var paragraphs = Paragraphs(MigraDocSampleRegistrationPdfRenderer.Build(Document()).Sections[0]);
        var items = paragraphs.Where(p => p.Length > 2 && char.IsAsciiDigit(p[0]) && p.Contains(".\t", StringComparison.Ordinal)).ToList();

        Assert.Equal(12, items.Count);
        Assert.Equal("1.\tHọ và Tên (*): Nguyễn Văn Mẫu (giả lập)", items[0]);
        Assert.Equal("2.\tGiới tính (*):\t☒ Nam\t☐ Nữ", items[1]);
        Assert.Equal("3.\tNgày sinh (*): 12/03/1985", items[2]);
        Assert.Equal("4.\tDân tộc (*):\t☒ Kinh\t☐ Khác, ghi rõ: ", items[3]);
        Assert.Equal("5.\tTôn giáo (*):\t☐ Phật giáo\t☒ Không\n\t☐ Thiên chúa giáo\t☐ Khác: ", items[4]);
        Assert.Equal("6.\tTrình độ văn hóa: 12/12", items[5]);
        Assert.Equal("7.\tSố Căn cước/mã số định danh cá nhân/số hộ chiếu: 001085000123", items[6]);
        Assert.Equal("8.\tMã thẻ Bảo hiểm y tế: DN4790000000123", items[7]);
        Assert.Equal("9.\tNghề nghiệp: Kỹ sư", items[8]);
        Assert.Equal("10.\tĐịa chỉ thường trú (*): Số 1 Đường Thử Nghiệm (giả lập)", items[9]);
        Assert.Equal("11.\tChỗ ở hiện nay: ", items[10]);
        Assert.Equal("12.\tSố điện thoại liên lạc (*): 0900000123", items[11]);
        Assert.Equal("Người lập: Nhân viên đơn vị Demo, lúc 09:00 12/12/2026", paragraphs[^1]);
    }

    [Fact]
    public void OtherEthnicityAndReligion_TickKhac_AndWriteItOut()
    {
        var paragraphs = Paragraphs(MigraDocSampleRegistrationPdfRenderer.Build(
            Document(Page(gender: Gender.Female, ethnicity: "Tày", religion: "Hòa Hảo"))).Sections[0]);

        Assert.Contains("2.\tGiới tính (*):\t☐ Nam\t☒ Nữ", paragraphs);
        Assert.Contains("4.\tDân tộc (*):\t☐ Kinh\t☒ Khác, ghi rõ: Tày", paragraphs);
        Assert.Contains("5.\tTôn giáo (*):\t☐ Phật giáo\t☐ Không\n\t☐ Thiên chúa giáo\t☒ Khác: Hòa Hảo", paragraphs);

        var listed = Paragraphs(MigraDocSampleRegistrationPdfRenderer.Build(Document(Page(religion: "Thiên chúa giáo"))).Sections[0]);
        Assert.Contains("5.\tTôn giáo (*):\t☐ Phật giáo\t☐ Không\n\t☒ Thiên chúa giáo\t☐ Khác: ", listed);
    }

    [Fact]
    public void WithdrawnOrExpiredForm_SaysSoInRedUnderTheTitle_WithoutAStatusLine()
    {
        var section = MigraDocSampleRegistrationPdfRenderer.Build(
            Document(Page(alert: "ĐÃ THU HỒI lúc 10:00 12/12/2026 (Nhận mẫu Demo): Lập trùng phiếu", status: null))).Sections[0];
        var paragraphs = Paragraphs(section);

        Assert.Equal("Đơn vị gửi mẫu: DV01 – Phòng khám Demo (giả lập)\nSố phiếu: CLS-2026-000001", paragraphs[1]);
        Assert.Equal("ĐÃ THU HỒI lúc 10:00 12/12/2026 (Nhận mẫu Demo): Lập trùng phiếu", paragraphs[2]);
        var note = section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().ElementAt(2);
        Assert.True(note.Format.Font.Bold);
        Assert.Equal(new Mdom.Color(0xB4, 0x23, 0x18).Argb, note.Format.Font.Color.Argb);
        // Phiếu còn giá trị không có dòng đỏ: mục 1 nằm ngay sau dòng số phiếu.
        Assert.StartsWith("1.\t", Paragraphs(MigraDocSampleRegistrationPdfRenderer.Build(Document()).Sections[0])[2], StringComparison.Ordinal);
    }

    [Fact]
    public void ReceivedForm_SaysWhoReceivedTheSample()
    {
        var paragraphs = Paragraphs(MigraDocSampleRegistrationPdfRenderer.Build(
            Document(Page(status: "Bệnh viện đã nhận mẫu lúc 10:30 12/12/2026 (Nhận mẫu Demo)"))).Sections[0]);

        Assert.EndsWith("\nBệnh viện đã nhận mẫu lúc 10:30 12/12/2026 (Nhận mẫu Demo)", paragraphs[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ProducesAPdf_WithOnePagePerForm()
    {
        var bytes = new MigraDocSampleRegistrationPdfRenderer().Render(Document(
            Page(),
            Page("CLS-2026-000002", citizenId: null, status: null, alert: "ĐÃ QUÁ HẠN NHẬN MẪU từ 09:00 13/12/2026: phiếu không còn giá trị nhận mẫu")));

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        using var stream = new MemoryStream(bytes);
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
    }

    [Fact]
    public void NoForm_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => MigraDocSampleRegistrationPdfRenderer.Build(
            new SampleRegistrationPdfDocument("Sở", "Bệnh viện", null, [], "In")));
    }
}
