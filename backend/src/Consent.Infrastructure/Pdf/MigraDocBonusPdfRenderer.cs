using System.Globalization;
using Consent.Application.Attendance;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In bảng thu nhập tăng thêm (quyết định 81e), A4 dọc, mỗi trang TH1, TH2 bắt đầu ở một trang giấy mới: đầu trang có logo, cơ quan chủ
/// quản, tên bệnh viện, quốc hiệu; tên bảng, kỳ chấm công, chữ đỏ khi bảng chưa chốt; mỗi nhóm một bảng (tên nhóm, tiêu đề cột in lặp khi
/// sang trang, mỗi người một dòng); các dòng tổng hợp; ghi chú; chỗ ký của các chức danh.
/// </summary>
internal sealed class MigraDocBonusPdfRenderer : IBonusPdfRenderer
{
    /// <summary>Bề rộng vùng in: A4 dọc (210 mm) trừ lề trái 15 mm, phải 10 mm.</summary>
    internal const double ContentWidthMm = 185;

    /// <summary>Độ rộng cột (mm): STT, họ và tên, khoa/phòng, mức hưởng, số ngày không tính, ghi chú.</summary>
    internal static readonly double[] ColumnsMm = [10, 48, 38, 17, 22, 50];

    internal static readonly string[] Headers = ["STT", "Họ và tên", "Khoa/phòng", "Mức hưởng", "Số ngày không tính TNTT", "Ghi chú"];

    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color Draft = new(0xB4, 0x23, 0x18);
    private static readonly Color HeaderFill = new(0xEE, 0xF2, 0xF2);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    public MigraDocBonusPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public byte[] Render(BonusDocument document)
    {
        var renderer = new PdfDocumentRenderer { Document = Build(document) };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Bố cục (MigraDoc) trước khi in: mỗi trang TH1, TH2 một phần; test xem được từng phần.</summary>
    internal static Document Build(BonusDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pdf = new Document();
        pdf.Info.Title = string.Create(CultureInfo.InvariantCulture, $"Thu nhập tăng thêm tháng {document.Month:D2}/{document.Year}");
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 11;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        foreach (var page in document.Pages)
        {
            var section = pdf.AddSection();
            section.PageSetup.PageFormat = PageFormat.A4;
            section.PageSetup.Orientation = Orientation.Portrait;
            section.PageSetup.TopMargin = Unit.FromMillimeter(12);
            section.PageSetup.BottomMargin = Unit.FromMillimeter(14);
            section.PageSetup.LeftMargin = Unit.FromMillimeter(15);
            section.PageSetup.RightMargin = Unit.FromMillimeter(10);
            section.PageSetup.FooterDistance = Unit.FromMillimeter(6);
            AddFooter(section, document.PrintedText, page.SheetName);
            AddHead(section, document);
            AddTitle(section, document, page);
            AddGroups(section, page);
            AddSummary(section, page.Summary);
            AddNotes(section, document.Notes);
            AddSignatures(section, document.Signers);
        }

        return pdf;
    }

    private static void AddFooter(Section section, string printedText, string pageName)
    {
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Muted;
        footer.Format.TabStops.AddTabStop(Unit.FromMillimeter(ContentWidthMm), TabAlignment.Right);
        footer.AddText(printedText);
        footer.AddTab();
        footer.AddText($"{pageName} · Trang ");
        footer.AddPageField();
        footer.AddText("/");
        footer.AddNumPagesField();
    }

    /// <summary>Đầu trang: logo, cơ quan chủ quản và tên bệnh viện bên trái; quốc hiệu, tiêu ngữ bên phải.</summary>
    private static void AddHead(Section section, BonusDocument document)
    {
        const double LogoMm = 20;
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

    private static void AddTitle(Section section, BonusDocument document, BonusDocumentPage page)
    {
        var heading = section.AddParagraph();
        heading.Format.Alignment = ParagraphAlignment.Center;
        heading.Format.SpaceBefore = Unit.FromMillimeter(6);
        heading.Format.SpaceAfter = Unit.FromMillimeter(1);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 14;
        heading.AddText(page.Title);
        heading.AddLineBreak();
        var period = heading.AddFormattedText(
            $"Kỳ chấm công từ ngày {Date(document.FromDate)} đến ngày {Date(document.ToDate)}");
        period.Size = 11;
        period.Bold = false;

        if (document.StatusText is { Length: > 0 } status)
        {
            var paragraph = section.AddParagraph(status);
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.SpaceAfter = Unit.FromMillimeter(1);
            paragraph.Format.Font.Bold = true;
            paragraph.Format.Font.Color = Draft;
        }
    }

    /// <summary>Mỗi nhóm một bảng: dòng tên nhóm và dòng tiêu đề cột in lặp khi bảng sang trang.</summary>
    private static void AddGroups(Section section, BonusDocumentPage page)
    {
        if (page.Groups.Count == 0)
        {
            var empty = section.AddParagraph("Tháng này không có người thuộc trang này.");
            empty.Format.Alignment = ParagraphAlignment.Center;
            empty.Format.SpaceBefore = Unit.FromMillimeter(3);
            empty.Format.Font.Italic = true;
            empty.Format.Font.Color = Muted;
            return;
        }

        foreach (var group in page.Groups)
        {
            var spacer = section.AddParagraph();
            spacer.Format.Font.Size = 4;
            var table = NewTable(section, ColumnsMm);
            var name = table.AddRow();
            name.HeadingFormat = true;
            name.Cells[0].MergeRight = ColumnsMm.Length - 1;
            name.Cells[0].AddParagraph().AddFormattedText(group.Name, TextFormat.Bold);
            name.Format.Font.Size = 11.5;
            var header = table.AddRow();
            header.HeadingFormat = true;
            header.Shading.Color = HeaderFill;
            header.VerticalAlignment = VerticalAlignment.Center;
            for (var i = 0; i < Headers.Length; i++)
            {
                var paragraph = header.Cells[i].AddParagraph();
                paragraph.Format.Alignment = ParagraphAlignment.Center;
                paragraph.AddFormattedText(Headers[i], TextFormat.Bold);
            }

            foreach (var person in group.Rows)
            {
                var row = table.AddRow();
                row.VerticalAlignment = VerticalAlignment.Center;
                Centered(row.Cells[0], person.Number.ToString(CultureInfo.InvariantCulture));
                row.Cells[1].AddParagraph(person.FullName);
                Centered(row.Cells[2], person.DepartmentName);
                Centered(row.Cells[3], BonusService.RateText(person.Rate));
                Centered(row.Cells[4], DaysText(person.ExcludedDays));
                row.Cells[5].AddParagraph(person.Note ?? string.Empty).Format.Font.Size = 9;
            }
        }
    }

    private static void AddSummary(Section section, IReadOnlyList<BonusDocumentSummaryLine> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var spacer = section.AddParagraph();
        spacer.Format.Font.Size = 6;
        const double ValueMm = 30;
        var table = NewTable(section, [ContentWidthMm - ValueMm - 50, ValueMm]);
        foreach (var line in lines)
        {
            var row = table.AddRow();

            // Cả bảng tổng hợp nằm trên một trang (dòng đầu giữ các dòng sau đi cùng).
            row.KeepWith = table.Rows.Count == 1 ? lines.Count - 1 : 0;
            row.Cells[0].AddParagraph(line.Label);
            var value = row.Cells[1].AddParagraph();
            value.Format.Alignment = ParagraphAlignment.Center;
            value.AddFormattedText(line.Value.ToString("0.##", Vietnamese), line.Bold ? TextFormat.Bold : TextFormat.NotBold);
        }
    }

    private static Table NewTable(Section section, IReadOnlyList<double> widths)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = Colors.Black;
        table.Format.Font.Size = 10;
        table.LeftPadding = Unit.FromMillimeter(1);
        table.RightPadding = Unit.FromMillimeter(1);
        table.TopPadding = Unit.FromMillimeter(0.8);
        table.BottomPadding = Unit.FromMillimeter(0.8);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromMillimeter(width));
        }

        return table;
    }

    private static void Centered(Cell cell, string text) => cell.AddParagraph(text).Format.Alignment = ParagraphAlignment.Center;

    /// <summary>Số ngày kiểu Việt Nam ("1,5"); không có ngày nào in dấu gạch như file Excel.</summary>
    internal static string DaysText(decimal days) => days == 0 ? "-" : days.ToString("0.##", Vietnamese);

    private static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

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

    /// <summary>Dòng ngày tháng bên phải; chỗ ký các chức danh chia đều bề ngang, không tách khỏi nhau khi sang trang.</summary>
    private static void AddSignatures(Section section, IReadOnlyList<string> signers)
    {
        if (signers.Count == 0)
        {
            return;
        }

        var date = section.AddParagraph("Ngày ...... tháng ...... năm ............");
        date.Format.Alignment = ParagraphAlignment.Right;
        date.Format.SpaceBefore = Unit.FromMillimeter(5);
        date.Format.SpaceAfter = Unit.FromMillimeter(1);
        date.Format.Font.Italic = true;
        date.Format.KeepWithNext = true;
        var table = section.AddTable();
        foreach (var _ in signers)
        {
            table.AddColumn(Unit.FromMillimeter(ContentWidthMm / signers.Count));
        }

        var row = table.AddRow();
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
