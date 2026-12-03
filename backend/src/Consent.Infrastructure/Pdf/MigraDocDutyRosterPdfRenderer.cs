using System.Globalization;
using Consent.Application.Attendance;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In lịch trực (quyết định 81c), A4 dọc: đầu trang có logo, cơ quan chủ quản, tên bệnh viện, quốc hiệu; bảng theo ngày (cuối tuần, ngày
/// lễ tô nền), người trực kèm ký hiệu, người nghỉ bù; lịch trực toàn viện có thêm cột lịch (mỗi lịch một dòng trong ngày);
/// lịch chưa duyệt in chữ đỏ; cuối trang chỗ ký của các chức danh.
/// </summary>
internal sealed class MigraDocDutyRosterPdfRenderer : IDutyRosterPdfRenderer
{
    /// <summary>Bề rộng vùng in: A4 dọc (210 mm) trừ lề trái 15 mm, phải 12 mm.</summary>
    internal const double ContentWidthMm = 183;

    internal const double DateMm = 14;

    internal const double WeekdayMm = 17;

    internal const double GroupMm = 46;

    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color Draft = new(0xB4, 0x23, 0x18);
    private static readonly Color HeaderFill = new(0xEE, 0xF2, 0xF2);
    internal static readonly Color OffDayFill = new(0xF1, 0xF1, 0xF1);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    public MigraDocDutyRosterPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public byte[] Render(DutyRosterDocument document)
    {
        var renderer = new PdfDocumentRenderer { Document = Build(document) };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Độ rộng các cột (mm): ngày, thứ, [lịch], người trực, [nghỉ bù]; tổng bằng bề rộng vùng in.</summary>
    internal static double[] ColumnsMm(bool showGroup, bool showRest)
    {
        var fixedMm = DateMm + WeekdayMm + (showGroup ? GroupMm : 0);
        var free = ContentWidthMm - fixedMm;
        var rest = showRest ? Math.Round(free * 0.38, 1) : 0;
        List<double> columns = [DateMm, WeekdayMm];
        if (showGroup)
        {
            columns.Add(GroupMm);
        }

        columns.Add(free - rest);
        if (showRest)
        {
            columns.Add(rest);
        }

        return [.. columns];
    }

    /// <summary>Bố cục lịch trực (MigraDoc) trước khi in; test xem được từng phần.</summary>
    internal static Document Build(DutyRosterDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pdf = new Document();
        pdf.Info.Title = $"{document.Title} – {document.Subtitle}";
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 11;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        var section = pdf.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Portrait;
        section.PageSetup.TopMargin = Unit.FromMillimeter(12);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(16);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(15);
        section.PageSetup.RightMargin = Unit.FromMillimeter(12);
        section.PageSetup.FooterDistance = Unit.FromMillimeter(7);
        AddFooter(section, document.PrintedText);
        AddHead(section, document);
        AddTitle(section, document);
        AddTable(section, document);

        if (document.ApprovalText is { Length: > 0 } approval)
        {
            var paragraph = section.AddParagraph(approval);
            paragraph.Format.SpaceBefore = Unit.FromMillimeter(2);
            paragraph.Format.Font.Size = 9.5;
            paragraph.Format.Font.Color = Muted;
        }

        AddSignatures(section, document.Signers);
        return pdf;
    }

    private static void AddFooter(Section section, string printedText)
    {
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Muted;
        footer.Format.TabStops.AddTabStop(Unit.FromMillimeter(ContentWidthMm), TabAlignment.Right);
        footer.AddText(printedText);
        footer.AddTab();
        footer.AddText("Trang ");
        footer.AddPageField();
        footer.AddText("/");
        footer.AddNumPagesField();
    }

    /// <summary>Đầu trang: logo, cơ quan chủ quản và tên bệnh viện bên trái; quốc hiệu, tiêu ngữ bên phải.</summary>
    private static void AddHead(Section section, DutyRosterDocument document)
    {
        const double LogoMm = 22;
        const double UnitMm = 72;
        var table = section.AddTable();
        table.Format.Font.Size = 10.5;
        table.AddColumn(Unit.FromMillimeter(LogoMm));
        table.AddColumn(Unit.FromMillimeter(UnitMm));
        table.AddColumn(Unit.FromMillimeter(ContentWidthMm - LogoMm - UnitMm));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        if (document.Logo is { } logo && MigraDocConsentPdfRenderer.CanDecode(logo))
        {
            MigraDocConsentPdfRenderer.AddLogo(row.Cells[0], logo, LogoMm - 4, 16, alignWithTextOfSize: 10.5);
        }

        var unit = row.Cells[1].AddParagraph();
        unit.Format.Alignment = ParagraphAlignment.Center;
        unit.AddText(document.ParentAgency.ToUpper(Vietnamese));
        unit.AddLineBreak();
        unit.AddFormattedText(document.HospitalName.ToUpper(Vietnamese), TextFormat.Bold);

        var nation = row.Cells[2].AddParagraph();
        nation.Format.Alignment = ParagraphAlignment.Center;
        nation.AddFormattedText("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", TextFormat.Bold);
        nation.AddLineBreak();
        nation.AddFormattedText("Độc lập - Tự do - Hạnh phúc", TextFormat.Bold);
    }

    private static void AddTitle(Section section, DutyRosterDocument document)
    {
        var heading = section.AddParagraph();
        heading.Format.Alignment = ParagraphAlignment.Center;
        heading.Format.SpaceBefore = Unit.FromMillimeter(6);
        heading.Format.SpaceAfter = Unit.FromMillimeter(2);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 15;
        heading.AddText(document.Title);
        heading.AddLineBreak();
        var subtitle = heading.AddFormattedText(document.Subtitle);
        subtitle.Size = 12;

        if (document.StatusText is { Length: > 0 } status)
        {
            var paragraph = section.AddParagraph(status);
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.SpaceAfter = Unit.FromMillimeter(1);
            paragraph.Format.Font.Bold = true;
            paragraph.Format.Font.Color = Draft;
        }
    }

    private static void AddTable(Section section, DutyRosterDocument document)
    {
        var widths = ColumnsMm(document.ShowGroup, document.ShowRest);
        var spacer = section.AddParagraph();
        spacer.Format.SpaceBefore = Unit.FromMillimeter(2);
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = Colors.Black;
        table.Format.Font.Size = 9.5;
        table.LeftPadding = Unit.FromMillimeter(1.2);
        table.RightPadding = Unit.FromMillimeter(1.2);
        table.TopPadding = Unit.FromMillimeter(0.8);
        table.BottomPadding = Unit.FromMillimeter(0.8);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromMillimeter(width));
        }

        List<string> headers = ["Ngày", "Thứ"];
        if (document.ShowGroup)
        {
            headers.Add("Lịch trực");
        }

        headers.Add("Người trực (ký hiệu)");
        if (document.ShowRest)
        {
            headers.Add("Nghỉ bù");
        }

        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Shading.Color = HeaderFill;
        head.VerticalAlignment = VerticalAlignment.Center;
        for (var i = 0; i < headers.Count; i++)
        {
            var paragraph = head.Cells[i].AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.AddFormattedText(headers[i], TextFormat.Bold);
        }

        if (document.Rows.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = headers.Count - 1;
            var paragraph = empty.Cells[0].AddParagraph("Chưa có lịch trực.");
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.Font.Color = Muted;
            return;
        }

        // Lịch toàn viện: mỗi lịch một dòng trong ngày. Không gộp ô ngày (khối ô gộp không sang trang được, ngày có nhiều lịch sẽ tràn
        // trang): dòng đầu của ngày in ngày, thứ; các dòng sau của cùng ngày in mờ, nhỏ (sang trang vẫn biết dòng thuộc ngày nào).
        for (var i = 0; i < document.Rows.Count; i++)
        {
            var data = document.Rows[i];
            var first = i == 0 || document.Rows[i - 1].DateText != data.DateText;
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            if (data.OffDay)
            {
                row.Shading.Color = OffDayFill;
            }

            foreach (var (cell, text) in new[] { (row.Cells[0], data.DateText), (row.Cells[1], data.WeekdayText) })
            {
                var paragraph = cell.AddParagraph(text);
                paragraph.Format.Alignment = ParagraphAlignment.Center;
                if (!first)
                {
                    paragraph.Format.Font.Size = 8;
                    paragraph.Format.Font.Color = Muted;
                }
                else if (data.OffDay)
                {
                    paragraph.Format.Font.Bold = true;
                }
            }

            var column = 2;
            if (document.ShowGroup)
            {
                row.Cells[column++].AddParagraph(data.Group ?? string.Empty);
            }

            AddLines(row.Cells[column++], data.Duty);
            if (document.ShowRest)
            {
                AddLines(row.Cells[column], data.Rest ?? string.Empty);
            }
        }
    }

    /// <summary>Mỗi người một dòng trong ô.</summary>
    private static void AddLines(Cell cell, string text)
    {
        var paragraph = cell.AddParagraph();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                paragraph.AddLineBreak();
            }

            paragraph.AddText(lines[i]);
        }
    }

    /// <summary>Chỗ ký các chức danh chia đều bề ngang: chức danh in đậm, "(Ký, ghi rõ họ tên)", khoảng trống ký.</summary>
    private static void AddSignatures(Section section, IReadOnlyList<string> signers)
    {
        if (signers.Count == 0)
        {
            return;
        }

        var spacer = section.AddParagraph();
        spacer.Format.SpaceBefore = Unit.FromMillimeter(6);
        var table = section.AddTable();
        foreach (var _ in signers)
        {
            table.AddColumn(Unit.FromMillimeter(ContentWidthMm / signers.Count));
        }

        var row = table.AddRow();
        row.KeepWith = 0;
        for (var i = 0; i < signers.Count; i++)
        {
            var title = row.Cells[i].AddParagraph();
            title.Format.Alignment = ParagraphAlignment.Center;
            title.AddFormattedText(signers[i], TextFormat.Bold);
            title.AddLineBreak();
            title.AddFormattedText("(Ký, ghi rõ họ tên)", TextFormat.Italic);
            var space = row.Cells[i].AddParagraph();
            space.Format.SpaceBefore = Unit.FromMillimeter(22);
        }
    }
}
