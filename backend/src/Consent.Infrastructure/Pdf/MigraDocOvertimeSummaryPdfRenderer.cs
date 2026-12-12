using System.Globalization;
using Consent.Application.Attendance;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In bảng tổng hợp làm thêm giờ (quyết định 81d), A4 ngang: đầu trang có logo, cơ quan chủ quản, tên bệnh viện, quốc hiệu; bảng mỗi người
/// một dòng, giờ thanh toán theo ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết (mỗi loại ban ngày, ban đêm), cộng thanh toán, nghỉ bù,
/// tổng cộng, ghi chú; dòng cộng; bảng chưa chốt in chữ đỏ; ghi chú cách tính; cuối trang chỗ ký của các chức danh.
/// </summary>
internal sealed class MigraDocOvertimeSummaryPdfRenderer : IOvertimeSummaryPdfRenderer
{
    /// <summary>Bề rộng vùng in: A4 ngang (297 mm) trừ lề trái, phải 12 mm.</summary>
    internal const double ContentWidthMm = 273;

    internal const double NumberMm = 9;

    internal const double NameMm = 44;

    internal const double TitleMm = 26;

    internal const double NoteMm = 34;

    /// <summary>Số cột giờ: 6 loại, cộng thanh toán, nghỉ bù, tổng cộng.</summary>
    internal const int HourColumns = 9;

    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color Draft = new(0xB4, 0x23, 0x18);
    private static readonly Color HeaderFill = new(0xEE, 0xF2, 0xF2);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    public MigraDocOvertimeSummaryPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public byte[] Render(OvertimeSummaryDocument document)
    {
        var renderer = new PdfDocumentRenderer { Document = Build(document) };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Độ rộng các cột (mm): số thứ tự, họ tên, chức danh, 9 cột giờ, ghi chú; tổng bằng bề rộng vùng in.</summary>
    internal static double[] ColumnsMm()
    {
        var hour = (ContentWidthMm - NumberMm - NameMm - TitleMm - NoteMm) / HourColumns;
        return [NumberMm, NameMm, TitleMm, .. Enumerable.Repeat(hour, HourColumns), NoteMm];
    }

    /// <summary>Bố cục bảng tổng hợp (MigraDoc) trước khi in; test xem được từng phần.</summary>
    internal static Document Build(OvertimeSummaryDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pdf = new Document();
        pdf.Info.Title = $"{document.Title} – {document.Subtitle}";
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 10.5;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        var section = pdf.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.TopMargin = Unit.FromMillimeter(10);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(14);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(12);
        section.PageSetup.RightMargin = Unit.FromMillimeter(12);
        section.PageSetup.FooterDistance = Unit.FromMillimeter(6);
        AddFooter(section, document.PrintedText);
        AddHead(section, document);
        AddTitle(section, document);
        AddTable(section, document);
        AddNotes(section, document.Notes);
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
    private static void AddHead(Section section, OvertimeSummaryDocument document)
    {
        const double LogoMm = 22;
        const double UnitMm = 96;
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

    private static void AddTitle(Section section, OvertimeSummaryDocument document)
    {
        var heading = section.AddParagraph();
        heading.Format.Alignment = ParagraphAlignment.Center;
        heading.Format.SpaceBefore = Unit.FromMillimeter(5);
        heading.Format.SpaceAfter = Unit.FromMillimeter(1);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 15;
        heading.AddText(document.Title);
        heading.AddLineBreak();
        var subtitle = heading.AddFormattedText(document.Subtitle);
        subtitle.Size = 11.5;

        if (document.StatusText is { Length: > 0 } status)
        {
            var paragraph = section.AddParagraph(status);
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.SpaceAfter = Unit.FromMillimeter(1);
            paragraph.Format.Font.Bold = true;
            paragraph.Format.Font.Color = Draft;
        }

        var unit = section.AddParagraph("Đơn vị tính: giờ (2,75 là 2 giờ 45 phút)");
        unit.Format.Alignment = ParagraphAlignment.Right;
        unit.Format.Font.Size = 8.5;
        unit.Format.Font.Italic = true;
        unit.Format.Font.Color = Muted;
    }

    private static void AddTable(Section section, OvertimeSummaryDocument document)
    {
        var widths = ColumnsMm();
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = Colors.Black;
        table.Format.Font.Size = 9;
        table.LeftPadding = Unit.FromMillimeter(1);
        table.RightPadding = Unit.FromMillimeter(1);
        table.TopPadding = Unit.FromMillimeter(0.7);
        table.BottomPadding = Unit.FromMillimeter(0.7);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromMillimeter(width));
        }

        AddHeader(table);
        var last = widths.Length - 1;
        if (document.Rows.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = last;
            var paragraph = empty.Cells[0].AddParagraph("Chưa có đề nghị làm thêm giờ được duyệt trong kỳ.");
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.Font.Color = Muted;
        }

        foreach (var data in document.Rows)
        {
            AddDataRow(table, data, bold: false);
        }

        var totals = AddDataRow(table, document.Totals, bold: true);
        totals.Shading.Color = HeaderFill;
        totals.Cells[0].MergeRight = 2;
        totals.Cells[0].Elements.Clear();
        var label = totals.Cells[0].AddParagraph();
        label.Format.Alignment = ParagraphAlignment.Center;
        label.AddFormattedText(document.Totals.FullName, TextFormat.Bold);
    }

    /// <summary>
    /// Ba dòng tiêu đề: STT, Họ và tên, Chức danh, Nghỉ bù, Tổng cộng, Ghi chú gộp dọc; "Thanh toán" gộp ngang 7 cột; dưới đó ba loại ngày
    /// (mỗi loại gộp 2 cột ban ngày, ban đêm) và cột Cộng.
    /// </summary>
    private static void AddHeader(Table table)
    {
        var first = table.AddRow();
        var second = table.AddRow();
        var third = table.AddRow();
        foreach (var row in new[] { first, second, third })
        {
            row.HeadingFormat = true;
            row.Shading.Color = HeaderFill;
            row.VerticalAlignment = VerticalAlignment.Center;
        }

        void Head(Row row, int column, string text, int mergeDown = 0, int mergeRight = 0)
        {
            var cell = row.Cells[column];
            cell.MergeDown = mergeDown;
            cell.MergeRight = mergeRight;
            var paragraph = cell.AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.AddFormattedText(text, TextFormat.Bold);
        }

        Head(first, 0, "STT", mergeDown: 2);
        Head(first, 1, "Họ và tên", mergeDown: 2);
        Head(first, 2, "Chức danh", mergeDown: 2);
        Head(first, 3, "Làm thêm giờ được thanh toán", mergeRight: 6);
        Head(first, 10, "Nghỉ bù", mergeDown: 2);
        Head(first, 11, "Tổng cộng", mergeDown: 2);
        Head(first, 12, "Ghi chú", mergeDown: 2);
        Head(second, 3, "Ngày thường", mergeRight: 1);
        Head(second, 5, "Ngày nghỉ hằng tuần", mergeRight: 1);
        Head(second, 7, "Ngày lễ, Tết", mergeRight: 1);
        Head(second, 9, "Cộng", mergeDown: 1);
        for (var i = 0; i < 3; i++)
        {
            Head(third, 3 + (2 * i), "Ban ngày");
            Head(third, 4 + (2 * i), "Ban đêm");
        }
    }

    private static Row AddDataRow(Table table, OvertimeSummaryDocumentRow data, bool bold)
    {
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Center;
        var number = row.Cells[0].AddParagraph(data.Number);
        number.Format.Alignment = ParagraphAlignment.Center;
        row.Cells[1].AddParagraph(data.FullName);
        row.Cells[2].AddParagraph(data.Title ?? string.Empty);
        for (var i = 0; i < HourColumns; i++)
        {
            var paragraph = row.Cells[3 + i].AddParagraph(i < data.Hours.Count ? HourText(data.Hours[i]) : string.Empty);
            paragraph.Format.Alignment = ParagraphAlignment.Right;
            if (bold || i == HourColumns - 1)
            {
                paragraph.Format.Font.Bold = true;
            }
        }

        var note = row.Cells[3 + HourColumns].AddParagraph(data.Note ?? string.Empty);
        note.Format.Font.Size = 8;
        return row;
    }

    /// <summary>Số giờ thập phân kiểu Việt Nam ("2,75"); trống khi không có giờ.</summary>
    internal static string HourText(decimal? hours) => hours?.ToString("0.##", Vietnamese) ?? string.Empty;

    private static void AddNotes(Section section, IReadOnlyList<string> notes)
    {
        for (var i = 0; i < notes.Count; i++)
        {
            var paragraph = section.AddParagraph(notes[i]);
            paragraph.Format.Font.Size = 8.5;
            paragraph.Format.Font.Color = Muted;
            if (i == 0)
            {
                paragraph.Format.SpaceBefore = Unit.FromMillimeter(2);
            }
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
        spacer.Format.SpaceBefore = Unit.FromMillimeter(5);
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
            space.Format.SpaceBefore = Unit.FromMillimeter(20);
        }
    }
}
