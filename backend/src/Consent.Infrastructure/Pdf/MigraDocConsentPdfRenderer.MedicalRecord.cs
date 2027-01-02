using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Events;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// Kiểu tờ song ngữ trong hồ sơ bệnh án (<c>medicalRecordStyle</c>, quyết định 202), theo bản giấy mã số 40/BV2: lề trang của bản giấy,
/// đầu phiếu ba cột (logo và khoa, quốc hiệu hai thứ tiếng, mã số), tên phần trên dải nền xám, ô lựa chọn thẳng cột, chỗ trống kẻ chấm
/// tới lề phải. Cách in dòng thông tin, đoạn văn, tiêu đề dùng chung với kiểu tờ phiếu giấy TTNB (<c>paperFormStyle</c>, file PaperForm);
/// các mẫu khác không dùng phần này.
/// </summary>
internal sealed partial class MigraDocConsentPdfRenderer
{
    /// <summary>Đang in mẫu kiểu tờ hồ sơ bệnh án (như <see cref="englishOnly"/>: mỗi luồng dựng một phiếu tại một thời điểm).</summary>
    [ThreadStatic]
    private static bool recordStyle;

    // Lề trang của bản giấy: chữ cỡ 12 xuống dòng ở cùng chỗ với bản giấy.
    private const double RecordLeftMarginMm = 20;
    private const double RecordRightMarginMm = 12.5;
    private const double RecordWidthMm = 210 - RecordLeftMarginMm - RecordRightMarginMm;

    private const double RecordLogoColumnMm = 56;
    private const double RecordCodeColumnMm = 30;
    private const double RecordMottoRuleMm = 45;

    /// <summary>Cột của các ô lựa chọn trên dòng thông tin, tính từ lề trái; nhãn dài hơn cột đầu thì ô bắt đầu ở cột sau.</summary>
    private static readonly double[] RecordOptionColumnsMm = [50, 105, 137];

    /// <summary>Cột của mục thứ hai trên một dòng, ví dụ "Quan hệ với người bệnh: … Số điện thoại: …".</summary>
    private const double RecordSecondItemMm = 117;

    /// <summary>Cột của ô ký cuối phần: rộng hơn các mẫu khác để tên ô ký hai thứ tiếng nằm trên một dòng như bản giấy.</summary>
    private const double RecordSignerColumnMm = 100;

    /// <summary>
    /// Các mức giãn dòng, thưa trước, khít sau: bản giấy giãn 1,5; ở đây giãn vừa đủ để phiếu gọn trong <see cref="RecordPages"/> trang. Mức
    /// cuối là mức của mọi mẫu khác.
    /// </summary>
    private static readonly double[] RecordLineSpacings = [1.15, 1.05, 1.0];

    /// <summary>Số trang của bản giấy: hai tờ in hai mặt.</summary>
    private const int RecordPages = 4;

    /// <summary>Cỡ ô đánh dấu, to hơn chữ như ô vuông của bản giấy.</summary>
    private const double RecordBoxSize = 13;

    /// <summary>Màu chữ tiếng Anh của bản giấy 40/BV2.</summary>
    internal static readonly Color RecordEnglish = new(0x02, 0x41, 0x82);

    private static Color EnglishColor => recordStyle ? RecordEnglish : English;

    /// <summary>
    /// Dàn trang tờ hồ sơ bệnh án ở mức giãn dòng thưa nhất mà vừa số trang của bản giấy: phiếu khai nhiều, có khung chữ ký, ký chung với
    /// phiếu khác, hay lập theo phiên bản cũ của mẫu thì chữ khít lại. Không mức nào vừa thì lấy mức ít trang nhất.
    /// </summary>
    internal static (PdfDocumentRenderer Renderer, double LineSpacing) LayOutMedicalRecord(ConsentPdfDocument document)
    {
        var pages = RecordPages * document.Definition.PrintedVersions(document.Data).Count;
        var best = LayOut(RecordLineSpacings[0]);
        foreach (var lineSpacing in RecordLineSpacings.Skip(1))
        {
            if (best.Renderer.PageCount <= pages)
            {
                break;
            }

            var tighter = LayOut(lineSpacing);
            if (tighter.Renderer.PageCount < best.Renderer.PageCount)
            {
                best = tighter;
            }
        }

        return best;

        (PdfDocumentRenderer Renderer, double LineSpacing) LayOut(double lineSpacing)
        {
            var renderer = new PdfDocumentRenderer { Document = Build(document, recordLineSpacing: lineSpacing) };
            renderer.PrepareRenderPages();
            return (renderer, lineSpacing);
        }
    }

    /// <summary>
    /// Đầu phiếu của bản giấy: logo (chưa tải thì tên đơn vị) và dòng khoa bên trái, quốc hiệu tiếng Việt rồi tiếng Anh ở giữa, mã số
    /// bên phải. Lần ban hành, ngày hiệu lực chỉ in khi mẫu có ghi.
    /// </summary>
    private static void AddMedicalRecordHead(Section section, ConsentPdfDocument document, TemplateDocumentControl control)
    {
        const double mottoColumn = RecordWidthMm - RecordLogoColumnMm - RecordCodeColumnMm;
        var table = section.AddTable();
        table.AddColumn(Unit.FromMillimeter(RecordLogoColumnMm));
        table.AddColumn(Unit.FromMillimeter(mottoColumn));
        table.AddColumn(Unit.FromMillimeter(RecordCodeColumnMm));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;

        if (document.Logo is { } logo && CanDecode(logo))
        {
            AddLogo(row.Cells[0], logo, RecordLogoColumnMm - 4, LogoMaxHeightMm, alignWithTextOfSize: 12, center: true);
        }
        else
        {
            AddUnitName(row.Cells[0], document);
        }

        if (!document.Definition.HideDepartment)
        {
            var department = row.Cells[0].AddParagraph();
            department.Format.SpaceBefore = Unit.FromPoint(4);
            department.Format.Font.Size = 11;
            AddLabelValue(department, "Khoa (Department): ", WithoutDepartmentWord(document.DepartmentName));
        }

        const string country = "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM";
        var motto = row.Cells[1].AddParagraph();
        motto.Format.Alignment = ParagraphAlignment.Center;
        motto.Format.SpaceAfter = Unit.FromPoint(3);
        motto.Format.Font.Size = FitFontSize([(country, XFontStyleEx.Bold)], mottoColumn, 12, 10);
        motto.AddFormattedText(country, TextFormat.Bold);
        motto.AddLineBreak();
        motto.AddText("Độc lập - Tự do - Hạnh phúc");
        motto.AddLineBreak();
        motto.AddFormattedText("SOCIALIST REPUBLIC OF VIETNAM", TextFormat.Bold).Color = EnglishColor;
        motto.AddLineBreak();
        motto.AddFormattedText("Independence – Freedom – Happiness").Color = EnglishColor;

        // Đường kẻ ngắn dưới quốc hiệu.
        var rule = row.Cells[1].AddParagraph();
        rule.Format.Font.Size = 2;
        rule.Format.SpaceAfter = 0;
        rule.Format.LeftIndent = Unit.FromMillimeter((mottoColumn - RecordMottoRuleMm) / 2);
        rule.Format.RightIndent = rule.Format.LeftIndent;
        rule.Format.Borders.Top.Width = 0.75;

        var code = row.Cells[2].AddParagraph();
        code.Format.Alignment = ParagraphAlignment.Right;
        AddBilingual(code, $"{control.CodeLabel ?? TemplateDocumentControl.DefaultCodeLabel}: {control.Code}");
        foreach (var (label, value) in new[]
                 {
                     (control.IssueNoLabel ?? TemplateDocumentControl.DefaultIssueNoLabel, control.IssueNo),
                     (control.EffectiveDateLabel ?? TemplateDocumentControl.DefaultEffectiveDateLabel, control.EffectiveDate),
                 })
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                code.AddLineBreak();
                AddBilingual(code, $"{label}: {value}");
            }
        }
    }

    /// <summary>Tên khoa in sau chữ "Khoa (Department):" nên bỏ chữ "Khoa" đầu tên.</summary>
    private static string WithoutDepartmentWord(string? name)
    {
        const string word = "Khoa ";
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.StartsWith(word, StringComparison.OrdinalIgnoreCase) ? trimmed[word.Length..].TrimStart() : trimmed;
    }

    /// <summary>Dòng thông tin hành chính: số thứ tự treo, dòng phụ thụt vào, ô lựa chọn thẳng cột, chỗ trống kẻ chấm tới lề phải.</summary>
    private static void AddRecordLines(Section section, ConsentPdfDocument document, IReadOnlyList<IReadOnlyList<PatientLineItem>> lines)
    {
        var number = 0;
        foreach (var items in lines)
        {
            var line = section.AddParagraph();
            line.Format.SpaceAfter = Unit.FromPoint(paperForm?.SpaceAfter ?? 3);
            line.Format.LeftIndent = Unit.FromMillimeter(LineNumberColumnMm);
            // Bản giấy TTNB in nghiêng các dòng phụ (họ tên, quan hệ, số điện thoại người liên hệ khẩn cấp).
            line.Format.Font.Italic = paperForm is not null && items[0].Indent;
            if (document.Definition.NumberedPatientLines && !items[0].Indent)
            {
                AddHangingNumber(line, $"{++number}.");
            }

            if (items is [var single] && PatientLineOptions(single, document) is { } options)
            {
                AddRecordOptions(line, options);
            }
            else if (items.All(item => !item.IsLabelOnly && PatientLineOptions(item, document) is null))
            {
                AddRecordValues(line, [.. items.Select(item => PatientLineValue(item, document))]);
            }
            else
            {
                for (var i = 0; i < items.Count; i++)
                {
                    if (i > 0)
                    {
                        line.AddText(InlineGap);
                    }

                    AddPatientLineItem(line, items[i], document);
                }
            }
        }
    }

    /// <summary>Số thứ tự đứng ở lề trái, chữ (cả các dòng sau) thẳng cột <see cref="LineNumberColumnMm"/>.</summary>
    private static void AddHangingNumber(Paragraph paragraph, string number, TextFormat format = TextFormat.NotBold)
    {
        paragraph.Format.LeftIndent = Unit.FromMillimeter(LineNumberColumnMm);
        paragraph.Format.FirstLineIndent = Unit.FromMillimeter(-LineNumberColumnMm);
        paragraph.Format.TabStops.AddTabStop(Unit.FromMillimeter(LineNumberColumnMm));
        paragraph.AddFormattedText(number, format);
        paragraph.AddTab();
    }

    /// <summary>
    /// Câu hỏi có ô lựa chọn: mỗi hàng hai ô thẳng cột. Câu dài thì các ô xuống hàng dưới. Ô "Khác" được chọn đứng riêng một hàng để chữ
    /// ghi thêm có đủ chỗ; để trống thì kẻ chấm tới lề phải.
    /// </summary>
    private static void AddRecordOptions(Paragraph line, LineOptions options)
    {
        if (paperForm is not null)
        {
            AddPaperFormOptions(line, options);
            return;
        }

        foreach (var column in RecordOptionColumnsMm)
        {
            line.Format.TabStops.AddTabStop(Unit.FromMillimeter(column));
        }

        line.Format.TabStops.AddTabStop(Unit.FromMillimeter(RecordWidthMm), TabAlignment.Right, TabLeader.Dots);
        var label = LabelWithSeparator(options.Label);
        AddBilingual(line, label);
        var optionsBelow = LineNumberColumnMm + WidthMm(label) > RecordOptionColumnsMm[1];
        if (optionsBelow)
        {
            line.AddLineBreak();
        }

        for (var i = 0; i < options.Boxes.Count; i++)
        {
            var withText = i == options.Boxes.Count - 1 && !string.IsNullOrWhiteSpace(options.Other);
            if (i > 0 && (i % 2 == 0 || withText))
            {
                line.AddLineBreak();
            }

            if (i > 0 || !optionsBelow)
            {
                line.AddTab();
            }

            AddBox(line, options.Boxes[i].Selected);
            line.AddText("\u00A0");
            AddBilingual(line, options.Boxes[i].Label);
        }

        if (options.HasOther)
        {
            AddBilingual(line, ": ");
            AddRecordValue(line, options.Other, bold: false);
        }
    }

    /// <summary>
    /// Dòng "nhãn: giá trị" một hoặc hai mục. Mục thứ hai ở cột <see cref="RecordSecondItemMm"/>; mục đầu dài quá cột đó, hoặc mục thứ hai
    /// không đủ chỗ tới lề phải (số điện thoại có dấu cách, có +84), thì cả mục thứ hai xuống dòng để nhãn và giá trị không rời nhau.
    /// </summary>
    private static void AddRecordValues(Paragraph line, IReadOnlyList<LineValue> values)
    {
        var first = values[0];
        var sameLine = values.Count > 1
            && LineNumberColumnMm + WidthMm(first.Label) + WidthMm(first.Text ?? string.Empty) < RecordSecondItemMm - 2
            && RecordSecondItemMm + WidthMm(values[1].Label) + WidthMm(values[1].Text ?? string.Empty) <= RecordWidthMm;
        if (sameLine)
        {
            line.Format.TabStops.AddTabStop(
                Unit.FromMillimeter(RecordSecondItemMm),
                TabAlignment.Left,
                string.IsNullOrWhiteSpace(first.Text) ? TabLeader.Dots : TabLeader.Spaces);
        }

        line.Format.TabStops.AddTabStop(Unit.FromMillimeter(RecordWidthMm), TabAlignment.Right, TabLeader.Dots);
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0 && !sameLine)
            {
                line.AddLineBreak();
            }

            AddBilingual(line, values[i].Label);
            AddRecordValue(line, values[i].Text, values[i].Bold);
            if (i == 0 && sameLine && !string.IsNullOrWhiteSpace(first.Text))
            {
                line.AddTab();
            }
        }
    }

    /// <summary>Giá trị; để trống thì một dấu tab kẻ chấm tới mục kế tiếp hoặc tới lề phải.</summary>
    private static void AddRecordValue(Paragraph line, string? value, bool bold)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            line.AddTab();
        }
        else
        {
            line.AddFormattedText(value, (bold ? TextFormat.Bold : TextFormat.NotBold) | TextFormat.NotItalic);
        }
    }

    /// <summary>Bề rộng (mm) của chữ song ngữ trên trang.</summary>
    private static double WidthMm(string text, double size = 12)
    {
        EnsureFontResolver();
        using var measure = XGraphics.CreateMeasureContext(
            new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards, new RenderEvents());
        return XUnit.FromPoint(BilingualText.Split(text).Sum(segment => measure.MeasureString(
            segment.Text,
            new XFont(EmbeddedFontResolver.FamilyName, size, segment.IsEnglish ? XFontStyleEx.Italic : XFontStyleEx.Regular)).Width)).Millimeter;
    }

    /// <summary>
    /// In một khối chữ của phần (tiêu đề mục, đoạn văn, danh sách) kiểu bản giấy; khối khác (trường nhập liệu) trả về <c>false</c> để in
    /// như mọi mẫu. <paramref name="inTextColumn"/>: nội dung thụt vào thẳng cột chữ của các mục đánh số, như khi đứng dưới một tiêu đề mục
    /// có số ("1. Lựa chọn …"). Đoạn văn dẫn một danh sách đi cùng trang với mục đầu của danh sách. Tờ phiếu giấy TTNB: đoạn văn thụt đầu
    /// dòng, danh sách thụt vào, không thụt cả khối theo tiêu đề mục.
    /// </summary>
    private static bool AddRecordBlock(Section section, TemplateBlock block, TemplateBlock? next, ref bool inTextColumn)
    {
        if (block is { Type: BlockTypes.Paragraph, Heading: true, Layout: TemplateBlock.LayoutStart })
        {
            inTextColumn = AddRecordHeading(section, block.Text ?? string.Empty) && paperForm is null;
            return true;
        }

        var first = section.Elements.Count;
        switch (block)
        {
            case { Type: BlockTypes.Paragraph, Heading: false }:
                AddRecordText(section, block.Text ?? string.Empty, keepWithNext: next?.Type == BlockTypes.List);
                if (paperForm is not null)
                {
                    ((Paragraph)section.Elements[first]!).Format.FirstLineIndent = Unit.FromMillimeter(PaperFormFirstLineMm);
                }

                break;
            case { Type: BlockTypes.List, Box: false }:
                var items = block.Items ?? [];
                var bullet = paperForm is null ? "–" : "-";
                for (var i = 0; i < items.Count; i++)
                {
                    AddRecordText(section, items[i], marker: block.Layout == TemplateBlock.LayoutOrdered ? $"{i + 1}." : bullet);
                }

                if (paperForm is not null)
                {
                    IndentParagraphs(section, first, PaperFormListIndentMm);
                }

                break;
            default:
                return false;
        }

        if (inTextColumn)
        {
            IndentParagraphs(section, first, LineNumberColumnMm);
        }

        return true;
    }

    /// <summary>
    /// Chữ song ngữ canh đều hai lề. Mỗi dòng của chữ mẫu (tiếng Việt, rồi tiếng Anh) là một đoạn riêng, để dòng cuối của phần tiếng
    /// Việt không bị kéo giãn ra hết bề ngang; các đoạn của cùng một mục đứng liền nhau, không tách sang hai trang.
    /// </summary>
    private static void AddRecordText(Section section, string text, string? marker = null, bool keepWithNext = false)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Justify;
            paragraph.Format.KeepTogether = true;
            paragraph.Format.KeepWithNext = keepWithNext || i < lines.Length - 1;
            if (i < lines.Length - 1)
            {
                paragraph.Format.SpaceAfter = 0;
            }

            if (marker is not null && i == 0)
            {
                AddHangingNumber(paragraph, marker);
            }
            else if (marker is not null)
            {
                paragraph.Format.LeftIndent = Unit.FromMillimeter(LineNumberColumnMm);
            }

            AddBilingual(paragraph, lines[i]);
        }
    }

    /// <summary>
    /// Tiêu đề mục trong phần: tiếng Việt đậm như bản giấy, tiếng Anh nghiêng không đậm (bộ chữ nhúng không có kiểu đậm nghiêng). Tiêu
    /// đề có số ("1. Lựa chọn …") thì số treo ở lề trái và trả về <c>true</c>; không có số thì chữ đứng thẳng cột chữ của các mục đánh số.
    /// </summary>
    private static bool AddRecordHeading(Section section, string text)
    {
        var paragraph = section.AddParagraph();
        paragraph.Format.SpaceBefore = Unit.FromPoint(3);
        paragraph.Format.KeepWithNext = true;
        var space = text.IndexOf(' ', StringComparison.Ordinal);
        var numbered = space is 2 or 3 && text[space - 1] == '.' && text[..(space - 1)].All(char.IsAsciiDigit);
        if (numbered)
        {
            AddHangingNumber(paragraph, text[..space], TextFormat.Bold);
        }
        else
        {
            paragraph.Format.LeftIndent = Unit.FromMillimeter(LineNumberColumnMm);
        }

        AddBilingual(paragraph, numbered ? text[(space + 1)..] : text, TextFormat.Bold, lightEnglish: true);
        return numbered;
    }

    /// <summary>Thụt các đoạn văn từ phần tử <paramref name="first"/> của trang vào thêm <paramref name="widthMm"/>.</summary>
    private static void IndentParagraphs(Section section, int first, double widthMm)
    {
        for (var i = first; i < section.Elements.Count; i++)
        {
            if (section.Elements[i] is Paragraph paragraph)
            {
                paragraph.Format.LeftIndent = Unit.FromMillimeter(paragraph.Format.LeftIndent.Millimeter + widthMm);
                if (paragraph.Format.FirstLineIndent.Millimeter < 0)
                {
                    paragraph.Format.TabStops.AddTabStop(paragraph.Format.LeftIndent);
                }
            }
        }
    }
}
