using System.Globalization;
using Consent.Application.SampleRegistrations;
using Consent.Domain.Patients;
using Consent.Domain.SampleRegistrations;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In PDF "Phiếu đăng ký thông tin người bệnh" của đơn vị gửi mẫu cận lâm sàng (quyết định 118) theo bản giấy QT-KNGT/BM03 lần 08:
/// A4 đứng, mỗi phiếu một trang; đầu phiếu có logo, tên đơn vị chủ quản và bệnh viện, ô mã số – lần ban hành – ngày hiệu lực; 12 mục
/// đánh số như bản giấy, giới tính, dân tộc, tôn giáo in ô ☒/☐. Dưới tên phiếu có đơn vị gửi mẫu, số phiếu và dòng tình trạng (hạn
/// nhận mẫu, hoặc đã nhận mẫu; quyết định 119); phiếu đã thu hồi, đã quá hạn thêm dòng đỏ; cuối phiếu ghi người lập.
/// </summary>
internal sealed class MigraDocSampleRegistrationPdfRenderer : ISampleRegistrationPdfRenderer
{
    /// <summary>Bề rộng vùng in: A4 đứng (210 mm) trừ lề trái, phải 15 mm.</summary>
    internal const double ContentWidthMm = 180;

    /// <summary>Chữ của mục bắt đầu sau số thứ tự (mm).</summary>
    internal const double ItemIndentMm = 8;

    /// <summary>Hai cột lựa chọn của giới tính, dân tộc, tôn giáo (mm tính từ lề trái), như hai cột ô của bản giấy.</summary>
    internal const double FirstOptionMm = 48;

    internal const double SecondOptionMm = 100;

    private const double FontSize = 12;
    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color Alert = new(0xB4, 0x23, 0x18);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    public MigraDocSampleRegistrationPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public byte[] Render(SampleRegistrationPdfDocument document)
    {
        var renderer = new PdfDocumentRenderer { Document = Build(document) };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Bố cục phiếu (MigraDoc) trước khi in, mỗi phiếu một section (sang trang mới); test xem được từng phần.</summary>
    internal static Document Build(SampleRegistrationPdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Pages.Count == 0)
        {
            throw new ArgumentException("Không có phiếu để in.", nameof(document));
        }

        var pdf = new Document();
        pdf.Info.Title = document.Pages.Count == 1
            ? $"{SampleRegistrationForm.Title} {document.Pages[0].Number}"
            : SampleRegistrationForm.Title;
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = FontSize;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        foreach (var page in document.Pages)
        {
            var section = pdf.AddSection();
            section.PageSetup.PageFormat = PageFormat.A4;
            section.PageSetup.Orientation = Orientation.Portrait;
            section.PageSetup.TopMargin = Unit.FromMillimeter(12);
            section.PageSetup.BottomMargin = Unit.FromMillimeter(16);
            section.PageSetup.LeftMargin = Unit.FromMillimeter(15);
            section.PageSetup.RightMargin = Unit.FromMillimeter(15);
            section.PageSetup.FooterDistance = Unit.FromMillimeter(7);
            AddFooter(section, document.PrintedText);
            AddHead(section, document);
            AddTitle(section, page);
            AddItems(section, page);
            AddRecord(section, page);
        }

        return pdf;
    }

    private static void AddFooter(Section section, string printedText)
    {
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 8;
        footer.Format.Font.Color = Muted;
        footer.Format.TabStops.AddTabStop(Unit.FromMillimeter(ContentWidthMm), TabAlignment.Right);
        footer.AddText(printedText);
        footer.AddTab();
        footer.AddText("Trang ");
        footer.AddPageField();
        footer.AddText("/");
        footer.AddNumPagesField();
    }

    /// <summary>Đầu phiếu như bản giấy: logo bên trái, ô mã số – lần ban hành – ngày hiệu lực có khung bên phải; giữa là tên đơn vị.</summary>
    private static void AddHead(Section section, SampleRegistrationPdfDocument document)
    {
        const double LogoMm = 30;
        const double CodeMm = 50;
        var table = section.AddTable();
        table.Format.Font.Size = 10;
        table.AddColumn(Unit.FromMillimeter(LogoMm));
        table.AddColumn(Unit.FromMillimeter(ContentWidthMm - LogoMm - CodeMm));
        table.AddColumn(Unit.FromMillimeter(CodeMm));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Center;
        if (document.Logo is { } logo && MigraDocConsentPdfRenderer.CanDecode(logo))
        {
            MigraDocConsentPdfRenderer.AddLogo(row.Cells[0], logo, LogoMm - 3, 16, alignWithTextOfSize: 10);
        }

        var unit = row.Cells[1].AddParagraph();
        unit.Format.Alignment = ParagraphAlignment.Center;
        unit.AddText(document.ParentAgency.ToUpper(Vietnamese));
        unit.AddLineBreak();
        unit.AddFormattedText(document.HospitalName.ToUpper(Vietnamese), TextFormat.Bold);

        var codeCell = row.Cells[2];
        codeCell.Borders.Width = 0.5;
        codeCell.Borders.Color = Colors.Black;
        var code = codeCell.AddParagraph();
        code.Format.LeftIndent = Unit.FromMillimeter(1.5);
        code.Format.SpaceBefore = Unit.FromMillimeter(1);
        code.Format.SpaceAfter = Unit.FromMillimeter(1);
        code.AddText($"Mã số: {SampleRegistrationForm.Code}");
        code.AddLineBreak();
        code.AddText($"Lần ban hành: {SampleRegistrationForm.Issue}");
        code.AddLineBreak();
        code.AddText($"Ngày hiệu lực: {SampleRegistrationForm.EffectiveDate}");
    }

    /// <summary>
    /// Tên phiếu, đơn vị gửi mẫu, số phiếu, dòng tình trạng; phiếu đã thu hồi, đã quá hạn có dòng đỏ đậm ngay dưới để không bị nhầm là
    /// phiếu còn giá trị nhận mẫu.
    /// </summary>
    private static void AddTitle(Section section, SampleRegistrationPdfPage page)
    {
        var title = section.AddParagraph();
        title.Format.Alignment = ParagraphAlignment.Center;
        title.Format.SpaceBefore = Unit.FromMillimeter(7);
        title.Format.SpaceAfter = Unit.FromMillimeter(2);
        title.Format.Font.Bold = true;
        title.Format.Font.Size = 16;
        title.AddText(SampleRegistrationForm.Title);

        var info = section.AddParagraph();
        info.Format.Alignment = ParagraphAlignment.Center;
        info.Format.Font.Size = 10.5;
        info.AddText("Đơn vị gửi mẫu: ");
        info.AddFormattedText(page.UnitText, TextFormat.Bold);
        info.AddLineBreak();
        info.AddText("Số phiếu: ");
        info.AddFormattedText(page.Number, TextFormat.Bold);
        if (page.StatusText is { Length: > 0 } status)
        {
            info.AddLineBreak();
            info.AddText(status);
        }

        if (page.AlertText is { Length: > 0 } cancelled)
        {
            var note = section.AddParagraph();
            note.Format.Alignment = ParagraphAlignment.Center;
            note.Format.SpaceBefore = Unit.FromMillimeter(1.5);
            note.Format.Font.Size = 10.5;
            note.Format.Font.Bold = true;
            note.Format.Font.Color = Alert;
            note.AddText(cancelled);
        }
    }

    /// <summary>12 mục của bản giấy; mục có (*) là bắt buộc như bản giấy. Giá trị in đậm để phân biệt với nhãn.</summary>
    private static void AddItems(Section section, SampleRegistrationPdfPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var first = true;
        foreach (var (number, write) in Items(page))
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.LeftIndent = Unit.FromMillimeter(ItemIndentMm);
            paragraph.Format.FirstLineIndent = Unit.FromMillimeter(-ItemIndentMm);
            paragraph.Format.SpaceBefore = Unit.FromMillimeter(first ? 6 : 3.2);
            paragraph.Format.TabStops.AddTabStop(Unit.FromMillimeter(ItemIndentMm));
            paragraph.Format.TabStops.AddTabStop(Unit.FromMillimeter(FirstOptionMm));
            paragraph.Format.TabStops.AddTabStop(Unit.FromMillimeter(SecondOptionMm));
            paragraph.AddText($"{number}.");
            paragraph.AddTab();
            write(paragraph);
            first = false;
        }
    }

    private static IEnumerable<(int Number, Action<Paragraph> Write)> Items(SampleRegistrationPdfPage page)
    {
        yield return (1, p => Labeled(p, "Họ và Tên (*): ", page.FullName));
        yield return (2, p =>
        {
            p.AddText("Giới tính (*):");
            Option(p, page.Gender == Gender.Male, "Nam");
            Option(p, page.Gender == Gender.Female, "Nữ");
        });
        yield return (3, p => Labeled(p, "Ngày sinh (*): ", page.DateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)));
        yield return (4, p =>
        {
            var kinh = string.Equals(page.Ethnicity, SampleRegistration.KinhEthnicity, StringComparison.Ordinal);
            p.AddText("Dân tộc (*):");
            Option(p, kinh, "Kinh");
            Option(p, !kinh, "Khác, ghi rõ: ", kinh ? null : page.Ethnicity);
        });
        yield return (5, p =>
        {
            var listed = SampleRegistration.ListedReligions.Contains(page.Religion, StringComparer.Ordinal);
            p.AddText("Tôn giáo (*):");
            Option(p, page.Religion == SampleRegistration.ListedReligions[0], SampleRegistration.ListedReligions[0]);
            Option(p, page.Religion == SampleRegistration.ListedReligions[1], SampleRegistration.ListedReligions[1]);
            p.AddLineBreak();
            Option(p, page.Religion == SampleRegistration.ListedReligions[2], SampleRegistration.ListedReligions[2]);
            Option(p, !listed, "Khác: ", listed ? null : page.Religion);
        });
        yield return (6, p => Labeled(p, "Trình độ văn hóa: ", page.EducationLevel));
        yield return (7, p => Labeled(p, "Số Căn cước/mã số định danh cá nhân/số hộ chiếu: ", page.CitizenId));
        yield return (8, p => Labeled(p, "Mã thẻ Bảo hiểm y tế: ", page.HealthInsuranceNumber));
        yield return (9, p => Labeled(p, "Nghề nghiệp: ", page.Occupation));
        yield return (10, p => Labeled(p, "Địa chỉ thường trú (*): ", page.PermanentAddress));
        yield return (11, p => Labeled(p, "Chỗ ở hiện nay: ", page.CurrentAddress));
        yield return (12, p => Labeled(p, "Số điện thoại liên lạc (*): ", page.PhoneNumber));
    }

    private static void Labeled(Paragraph paragraph, string label, string? value)
    {
        paragraph.AddText(label);
        if (!string.IsNullOrWhiteSpace(value))
        {
            paragraph.AddFormattedText(value, TextFormat.Bold);
        }
    }

    /// <summary>Một ô lựa chọn ở cột kế tiếp (tab): ô ☒/☐, nhãn, phần ghi rõ (in đậm) nếu có.</summary>
    private static void Option(Paragraph paragraph, bool selected, string label, string? detail = null)
    {
        paragraph.AddTab();
        AddBox(paragraph, selected);
        paragraph.AddText($" {label}");
        if (!string.IsNullOrWhiteSpace(detail))
        {
            paragraph.AddFormattedText(detail, TextFormat.Bold);
        }
    }

    /// <summary>Ô ☒/☐ in bằng phông DejaVu Sans nhúng sẵn (Tinos không có hai ký tự này), cỡ như ô của phiếu đồng thuận.</summary>
    private static void AddBox(Paragraph paragraph, bool selected)
    {
        var box = paragraph.AddFormattedText(selected ? MigraDocConsentPdfRenderer.Checked : MigraDocConsentPdfRenderer.Unchecked);
        box.FontName = EmbeddedFontResolver.BoxFamilyName;
        box.Size = 10;
        box.Bold = false;
        box.Italic = false;
        box.Color = Colors.Black;
    }

    private static void AddRecord(Section section, SampleRegistrationPdfPage page)
    {
        var record = section.AddParagraph();
        record.Format.SpaceBefore = Unit.FromMillimeter(8);
        record.Format.Font.Size = 9.5;
        record.Format.Font.Italic = true;
        record.Format.Font.Color = Muted;
        record.AddText(page.CreatedText);
    }
}
