using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// Kiểu tờ phiếu giấy của quy trình TTNB (<c>paperFormStyle</c>, quyết định 203), theo bản giấy QT-KNGT/BM03 lần 08: logo bên trái, mã tài
/// liệu bên phải, tên phiếu trên dòng riêng; dòng thông tin, ô lựa chọn, đoạn văn dùng chung cách in với kiểu tờ hồ sơ bệnh án (file
/// MedicalRecord), chỉ khác số đo. Các mẫu khác không dùng phần này.
/// </summary>
internal sealed partial class MigraDocConsentPdfRenderer
{
    /// <summary>Độ khít của tờ phiếu: khoảng cách giữa các dòng (pt), cỡ ô đánh dấu, có sang trang ở phần <c>newPage</c> không.</summary>
    internal sealed record PaperFormFit(double SpaceAfter, double BoxSize, bool PageBreaks = true);

    /// <summary>
    /// Các mức in của tờ phiếu, thưa trước, khít sau. Mức đầu đủ chỗ cho phiếu có hai địa chỉ dài hai dòng; phiếu khai dài hơn thì lùi dần
    /// tới mức mà phần đầu nằm gọn trang một như bản giấy; vẫn không gọn thì mức cuối in thưa và cho phần sau nối tiếp ngay, không sang trang.
    /// </summary>
    internal static readonly PaperFormFit[] PaperFormFits =
    [
        new(3, 14),
        new(1, 12),
        new(0, 11),
        new(2, 13, PageBreaks: false),
    ];

    /// <summary>Độ khít đang dùng khi in mẫu kiểu tờ phiếu giấy; <c>null</c>: mẫu kiểu khác (như <see cref="englishOnly"/>).</summary>
    [ThreadStatic]
    private static PaperFormFit? paperForm;

    /// <summary>Đang in một trong hai kiểu trình bày như tờ giấy (tờ hồ sơ bệnh án hoặc tờ phiếu TTNB): cùng khổ chữ, cùng cách in dòng.</summary>
    private static bool PaperPage => recordStyle || paperForm is not null;

    /// <summary>Bề ngang phần chữ của trang (mm).</summary>
    private static double PageWidthMm => PaperPage ? RecordWidthMm : 167;

    // Lề trang của bản giấy; bề ngang phần chữ bằng tờ hồ sơ bệnh án (177,5 mm).
    private const double PaperFormLeftMarginMm = 17;
    private const double PaperFormTopMarginMm = 12;
    private const double PaperFormBottomMarginMm = 17;

    /// <summary>Hai cột của các ô lựa chọn trên dòng thông tin, tính từ lề trái; nhãn dài hơn cột đầu thì mỗi ô một dòng bên dưới.</summary>
    private static readonly double[] PaperFormOptionColumnsMm = [40, 92];

    /// <summary>Chỗ của các lựa chọn dưới câu hỏi ở phần tư vấn, và của các mục trong danh sách.</summary>
    private const double PaperFormOptionIndentMm = 19;
    private const double PaperFormListIndentMm = 11;

    /// <summary>Thụt đầu dòng của đoạn văn.</summary>
    private const double PaperFormFirstLineMm = 10;

    private const double PaperFormTitleSize = 16;
    private const double PaperFormCodeSize = 10;

    /// <summary>Cột ký bên phải rộng hơn để ghi chú "Nếu không phải người bệnh, …" nằm trên một dòng như bản giấy.</summary>
    private const double PaperFormSignerColumnMm = 98.5;

    /// <summary>Màu ô vuông của bản giấy TTNB.</summary>
    internal static readonly Color PaperFormBox = new(0x00, 0x20, 0x60);

    /// <summary>
    /// Dàn trang mẫu kiểu tờ phiếu giấy: mỗi bản (tiếng Việt, tiếng Anh) một trang, thêm một trang cho mỗi phần <c>newPage</c>; nhiều trang
    /// hơn thì in khít dần (<see cref="PaperFormFits"/>). Không mức nào đủ thì lấy mức thưa nhất mà phần đầu vẫn gọn trong một trang (phần
    /// <c>newPage</c> dài hơn một trang); phần đầu dài quá một trang thì mới dùng mức cuối. Mẫu không có phần <c>newPage</c> thì in một mức,
    /// dài bao nhiêu trang cũng được.
    /// </summary>
    internal static (PdfDocumentRenderer Renderer, PaperFormFit Fit) LayOutPaperForm(ConsentPdfDocument document)
    {
        var versions = document.Definition.PrintedVersions(document.Data);
        var breaks = versions.Sum(version => version.Sections.Count(part => part.NewPage));
        (PdfDocumentRenderer Renderer, PaperFormFit Fit)? longer = null;
        foreach (var fit in PaperFormFits.Where(fit => fit.PageBreaks))
        {
            var layout = LayOut(fit);
            if (breaks == 0 || layout.Renderer.PageCount <= versions.Count + breaks)
            {
                return layout;
            }

            if (longer is null && FirstPartFitsOnePage(layout.Renderer))
            {
                longer = layout;
            }
        }

        return longer ?? LayOut(PaperFormFits[^1]);

        (PdfDocumentRenderer Renderer, PaperFormFit Fit) LayOut(PaperFormFit fit)
        {
            // Chỉ dàn trang để đếm số trang; mức được chọn mới vẽ ra PDF.
            var renderer = new PdfDocumentRenderer { Document = Build(document, fit) };
            renderer.PrepareRenderPages();
            return (renderer, fit);
        }
    }

    /// <summary>Phần đứng trước chỗ sang trang đầu tiên của mỗi bản có nằm gọn trong một trang không.</summary>
    /// <remarks>MigraDoc xếp chỗ sang trang vào đầu trang mới, nên chỗ đầu tiên phải mở đầu trang thứ hai của bản; -1: bản không sang trang.</remarks>
    private static bool FirstPartFitsOnePage(PdfDocumentRenderer renderer) => Enumerable.Range(1, renderer.PageCount)
        .Select(page => renderer.DocumentRenderer.GetDocumentObjectsFromPage(page)?.FirstOrDefault())
        .GroupBy(first => first?.Section)
        .All(version => version.ToList().FindIndex(first => first is PageBreak) is -1 or 1);

    /// <summary>Đầu phiếu của bản giấy TTNB: logo (chưa tải thì tên đơn vị) bên trái, mã số – lần ban hành – ngày hiệu lực bên phải.</summary>
    private static void AddPaperFormHead(Section section, ConsentPdfDocument document, TemplateDocumentControl control)
    {
        string[] code =
        [
            $"{control.CodeLabel ?? TemplateDocumentControl.DefaultCodeLabel}: {control.Code}",
            $"{control.IssueNoLabel ?? TemplateDocumentControl.DefaultIssueNoLabel}: {control.IssueNo}",
            $"{control.EffectiveDateLabel ?? TemplateDocumentControl.DefaultEffectiveDateLabel}: {control.EffectiveDate}",
        ];
        // Ô mã tài liệu rộng vừa dòng dài nhất, sát lề phải như bản giấy.
        var codeColumn = Math.Clamp(code.Max(line => WidthMm(line, PaperFormCodeSize)) + 4, 30, 80);
        var table = section.AddTable();
        table.AddColumn(Unit.FromMillimeter(60));
        table.AddColumn(Unit.FromMillimeter(RecordWidthMm - 60 - codeColumn));
        table.AddColumn(Unit.FromMillimeter(codeColumn));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        if (document.Logo is { } logo && CanDecode(logo))
        {
            AddLogo(row.Cells[0], logo, 50, LogoMaxHeightMm, alignWithTextOfSize: PaperFormCodeSize);
        }
        else
        {
            AddUnitName(row.Cells[0], document);
        }

        var box = row.Cells[2].AddParagraph();
        box.Format.Font.Size = PaperFormCodeSize;
        box.Format.SpaceAfter = 0;
        for (var i = 0; i < code.Length; i++)
        {
            if (i > 0)
            {
                box.AddLineBreak();
            }

            AddBilingual(box, code[i]);
        }
    }

    /// <summary>
    /// Câu hỏi có ô lựa chọn: hai ô mỗi hàng, thẳng cột; nhãn dài quá cột đầu ("Đây có phải là thông tin của người liên hệ khẩn cấp
    /// không?") thì mỗi ô một dòng bên dưới. Chữ ghi thêm ở ô "Khác" không đủ chỗ trên hàng thì ô đó xuống hàng; để trống thì kẻ chấm tới
    /// lề phải.
    /// </summary>
    private static void AddPaperFormOptions(Paragraph line, LineOptions options)
    {
        foreach (var column in PaperFormOptionColumnsMm)
        {
            line.Format.TabStops.AddTabStop(Unit.FromMillimeter(column));
        }

        line.Format.TabStops.AddTabStop(Unit.FromMillimeter(RecordWidthMm), TabAlignment.Right, TabLeader.Dots);
        var label = LabelWithSeparator(options.Label);
        AddBilingual(line, label);
        var below = LineNumberColumnMm + WidthMm(label) > PaperFormOptionColumnsMm[0];
        for (var i = 0; i < options.Boxes.Count; i++)
        {
            var secondColumn = !below && i % 2 == 1;
            if (secondColumn && i == options.Boxes.Count - 1 && !string.IsNullOrWhiteSpace(options.Other))
            {
                var needed = PaperFormOptionColumnsMm[1] + PaperFormBoxMm + WidthMm($"{options.Boxes[i].Label}: {options.Other}");
                secondColumn = needed <= RecordWidthMm;
            }

            if (below || (i > 0 && !secondColumn))
            {
                line.AddLineBreak();
            }

            if (!below)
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
    /// Phần sang trang riêng (<c>newPage</c>) còn nhiều chỗ trống: chữ giãn rộng như trang hai của bản giấy, các mục của một danh sách vẫn
    /// đứng sát nhau.
    /// </summary>
    private static void LoosenParagraphs(Section section, int first)
    {
        for (var i = first; i < section.Elements.Count; i++)
        {
            if (section.Elements[i] is not Paragraph paragraph)
            {
                continue;
            }

            paragraph.Format.LineSpacingRule = LineSpacingRule.Multiple;
            paragraph.Format.LineSpacing = PaperFormLooseLineSpacing;
            var sameList = Hangs(paragraph) && i + 1 < section.Elements.Count && section.Elements[i + 1] is Paragraph next && Hangs(next);
            paragraph.Format.SpaceAfter = Unit.FromPoint(sameList ? 1 : 6);
        }

        static bool Hangs(Paragraph paragraph) => paragraph.Format.FirstLineIndent.Point < 0;
    }

    private const double PaperFormLooseLineSpacing = 1.25;

    /// <summary>Bề ngang một ô đánh dấu và dấu cách sau ô.</summary>
    private const double PaperFormBoxMm = 5.5;

    /// <summary>Cỡ chữ tên phiếu: 16 như bản giấy, tên dài (bản tiếng Anh) thu nhỏ để không ngắt dòng.</summary>
    private static double PaperFormTitleFontSize(TemplateDefinition definition) => FitFontSize(
        [.. definition.Title.Split('\n').Select(line => line.Trim()).Where(line => !IsTitleSubLine(line))
            .Select(line => (line.ToUpper(Vietnamese), XFontStyleEx.Bold))],
        RecordWidthMm,
        PaperFormTitleSize,
        10);
}
