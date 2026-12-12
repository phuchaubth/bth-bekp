using System.Globalization;
using Consent.Application.Equipment;
using Consent.Application.Settings;
using Consent.Domain.Equipment;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In bảng tính hao mòn tài sản cố định một năm (A4 ngang) và thẻ tài sản cố định (A4 dọc) theo quyết định 91: đầu trang có logo, cơ
/// quan chủ quản, tên bệnh viện, quốc hiệu; bảng tính xếp theo nhóm tài sản, cộng từng nhóm, tổng cộng, cộng theo khoa/phòng, chữ đỏ khi
/// năm chưa chốt; thẻ có thông tin chung, các lần thay đổi nguyên giá, hao mòn qua các năm; cuối mỗi bản in có chỗ ký.
/// </summary>
internal sealed class MigraDocDepreciationPdfRenderer : IDepreciationPdfRenderer
{
    /// <summary>Bề rộng vùng in bảng tính: A4 ngang (297 mm) trừ lề trái, phải 10 mm.</summary>
    internal const double YearWidthMm = 277;

    /// <summary>Bề rộng vùng in thẻ: A4 dọc (210 mm) trừ lề trái 15 mm, phải 10 mm.</summary>
    internal const double CardWidthMm = 180;

    /// <summary>Độ rộng cột bảng tính (mm): STT, mã, tên, khoa/phòng, loại tài sản, năm bắt đầu, thời gian, tỷ lệ, 5 cột tiền.</summary>
    internal static readonly double[] YearColumnsMm = [8, 22, 46, 28, 30, 11, 9, 12, 22, 22, 22, 22, 22];

    internal static readonly string[] YearHeaders =
    [
        "STT", "Mã tài sản", "Tên tài sản", "Khoa/phòng", "Loại tài sản", "Năm bắt đầu", "Số năm", "Tỷ lệ (%)", "Nguyên giá", "Hao mòn lũy kế đầu năm",
        "Hao mòn trong năm", "Hao mòn lũy kế cuối năm", "Giá trị còn lại",
    ];

    internal static readonly double[] DepartmentColumnsMm = [92, 20, 34, 34, 32, 34, 31];

    internal static readonly string[] DepartmentHeaders =
    [
        "Khoa/phòng", "Số tài sản", "Nguyên giá", "Hao mòn lũy kế đầu năm", "Hao mòn trong năm", "Hao mòn lũy kế cuối năm", "Giá trị còn lại",
    ];

    internal static readonly double[] ChangeColumnsMm = [24, 58, 32, 32, 34];
    internal static readonly string[] ChangeHeaders = ["Ngày", "Lý do", "Tăng (+), giảm (−)", "Nguyên giá sau thay đổi", "Số chứng từ"];
    internal static readonly double[] CardYearColumnsMm = [18, 35, 33, 35, 35, 24];
    internal static readonly string[] CardYearHeaders = ["Năm", "Nguyên giá cuối năm", "Hao mòn trong năm", "Hao mòn lũy kế", "Giá trị còn lại", "Ghi chú"];

    private const int FirstMoneyColumn = 8;

    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color Draft = new(0xB4, 0x23, 0x18);
    private static readonly Color HeaderFill = new(0xEE, 0xF2, 0xF2);
    private static readonly Color GroupFill = new(0xF7, 0xF9, 0xF9);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    public MigraDocDepreciationPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public byte[] RenderYear(DepreciationYearDocument document) => Render(BuildYear(document));

    public byte[] RenderCard(AssetCardDocument document) => Render(BuildCard(document));

    private static byte[] Render(Document document)
    {
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Bố cục bảng tính hao mòn năm trước khi in (test xem được từng bảng).</summary>
    internal static Document BuildYear(DepreciationYearDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pdf = NewDocument(string.Create(CultureInfo.InvariantCulture, $"Bảng tính hao mòn tài sản cố định năm {document.Year}"), 9);
        var section = AddSection(pdf, Orientation.Landscape, 10, YearWidthMm, document.PrintedText, "Bảng tính hao mòn");
        AddHead(section, document.ParentAgency, document.HospitalName, document.Logo, YearWidthMm);
        AddTitle(
            section,
            string.Create(CultureInfo.InvariantCulture, $"BẢNG TÍNH HAO MÒN TÀI SẢN CỐ ĐỊNH NĂM {document.Year}"),
            document.RegulationName.Length > 0 ? $"Theo {document.RegulationName}" : null,
            document.StatusText);
        AddLines(section, document);
        AddDepartments(section, document.ByDepartment);
        AddNotes(section, document.Notes);
        AddSignatures(section, document.Signers, YearWidthMm);
        return pdf;
    }

    /// <summary>Bố cục thẻ tài sản cố định trước khi in.</summary>
    internal static Document BuildCard(AssetCardDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pdf = NewDocument($"Thẻ tài sản cố định {document.AssetCode}", 10.5);
        var section = AddSection(pdf, Orientation.Portrait, 15, CardWidthMm, document.PrintedText, $"Thẻ tài sản {document.AssetCode}");
        AddHead(section, document.ParentAgency, document.HospitalName, document.Logo, CardWidthMm);
        AddTitle(section, "THẺ TÀI SẢN CỐ ĐỊNH", $"{document.AssetCode} - {document.AssetName}", null);

        var fields = NewTable(section, [60, CardWidthMm - 60], 10.5);
        foreach (var field in document.Fields)
        {
            var row = fields.AddRow();
            row.Cells[0].AddParagraph(field.Label);
            row.Cells[1].AddParagraph().AddFormattedText(field.Value, TextFormat.Bold);
        }

        AddHeading(section, "Thay đổi nguyên giá");
        if (document.Changes.Count == 0)
        {
            AddEmpty(section, "Chưa có lần thay đổi nguyên giá nào.");
        }
        else
        {
            var changes = NewTable(section, ChangeColumnsMm, 10);
            AddHeader(changes, ChangeHeaders);
            foreach (var change in document.Changes)
            {
                var row = changes.AddRow();
                Centered(row.Cells[0], change.ChangedOn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                row.Cells[1].AddParagraph(change.Reason);
                Right(row.Cells[2], (change.Amount > 0 ? "+" : string.Empty) + Money(change.Amount));
                Right(row.Cells[3], Money(change.CostAfter));
                row.Cells[4].AddParagraph(change.DocumentNumber ?? string.Empty);
            }
        }

        AddHeading(section, "Hao mòn qua các năm");
        if (document.Years.Count == 0)
        {
            AddEmpty(section, "Chưa có năm nào tính hao mòn.");
        }
        else
        {
            var years = NewTable(section, CardYearColumnsMm, 10);
            AddHeader(years, CardYearHeaders);
            foreach (var year in document.Years)
            {
                var row = years.AddRow();
                Centered(row.Cells[0], year.Year.ToString(CultureInfo.InvariantCulture));
                Right(row.Cells[1], Money(year.Cost));
                Right(row.Cells[2], Money(year.Amount));
                Right(row.Cells[3], Money(year.ClosingAccumulated));
                Right(row.Cells[4], Money(year.RemainingValue));
                Centered(row.Cells[5], year.Note);
            }
        }

        AddSignatures(section, document.Signers, CardWidthMm);
        return pdf;
    }

    /// <summary>Một bảng cho cả năm: tiêu đề cột in lặp ở mỗi trang; mỗi nhóm có dòng tên nhóm, các tài sản, dòng cộng; cuối là tổng cộng.</summary>
    private static void AddLines(Section section, DepreciationYearDocument document)
    {
        if (document.Groups.Count == 0)
        {
            AddEmpty(section, "Năm này không có tài sản cố định nào trên sổ.");
            return;
        }

        var table = NewTable(section, YearColumnsMm, 8);
        AddHeader(table, YearHeaders);
        var number = 0;
        foreach (var group in document.Groups)
        {
            var name = table.AddRow();
            name.Shading.Color = GroupFill;
            name.Cells[0].MergeRight = YearColumnsMm.Length - 1;
            name.Cells[0].AddParagraph().AddFormattedText(group.Name, TextFormat.Bold);
            name.KeepWith = 1;
            foreach (var line in group.Lines)
            {
                var row = table.AddRow();
                row.VerticalAlignment = VerticalAlignment.Center;
                Centered(row.Cells[0], (++number).ToString(CultureInfo.InvariantCulture));
                row.Cells[1].AddParagraph(line.AssetCode);
                var asset = row.Cells[2].AddParagraph(line.AssetName);
                if (Remark(line) is { } remark)
                {
                    asset.AddLineBreak();
                    var note = asset.AddFormattedText(remark, TextFormat.Italic);
                    note.Color = Muted;
                    note.Size = 7;
                }

                row.Cells[3].AddParagraph(line.DepartmentName);
                row.Cells[4].AddParagraph(line.CategoryName ?? string.Empty);
                Centered(row.Cells[5], line.StartYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
                Centered(row.Cells[6], line.LifeYears?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
                Centered(row.Cells[7], line.RatePercent?.ToString("0.##", Vietnamese) ?? string.Empty);
                AddMoney(row, FirstMoneyColumn, line.Basis == DepreciationBasis.Disposed ? 0 : line.Cost, line.OpeningAccumulated, line.Amount, line.ClosingAccumulated, line.RemainingValue);
            }

            AddTotal(table, $"Cộng {group.Name}", group.Total, bold: false);
        }

        AddTotal(table, "TỔNG CỘNG", document.Total, bold: true);
    }

    /// <summary>Ghi chú dưới tên tài sản khi dòng không tính theo cách thường (đặc thù, thanh lý, thiếu thông tin…).</summary>
    internal static string? Remark(DepreciationLineDto line) => line.Basis switch
    {
        DepreciationBasis.Rate or DepreciationBasis.Transition => null,
        DepreciationBasis.Missing => "Thiếu thông tin: " + line.Issue,
        _ => DepreciationLabels.Basis(line.Basis),
    };

    private static void AddTotal(Table table, string label, DepreciationTotalDto total, bool bold)
    {
        var row = table.AddRow();
        row.Cells[0].MergeRight = FirstMoneyColumn - 1;
        var paragraph = row.Cells[0].AddParagraph();
        paragraph.Format.Alignment = ParagraphAlignment.Right;
        paragraph.AddFormattedText($"{label} ({total.Count.ToString("N0", Vietnamese)} tài sản)", bold ? TextFormat.Bold : TextFormat.Italic);
        AddMoney(row, FirstMoneyColumn, total.Cost, total.OpeningAccumulated, total.Amount, total.ClosingAccumulated, total.RemainingValue);
        if (bold)
        {
            row.Format.Font.Bold = true;
            row.Shading.Color = HeaderFill;
        }
    }

    private static void AddDepartments(Section section, IReadOnlyList<DepreciationTotalDto> departments)
    {
        if (departments.Count == 0)
        {
            return;
        }

        AddHeading(section, "Cộng theo khoa/phòng");
        var table = NewTable(section, DepartmentColumnsMm, 8.5);
        AddHeader(table, DepartmentHeaders);
        foreach (var department in departments)
        {
            var row = table.AddRow();
            row.Cells[0].AddParagraph(department.Name);
            Centered(row.Cells[1], department.Count.ToString("N0", Vietnamese));
            AddMoney(row, 2, department.Cost, department.OpeningAccumulated, department.Amount, department.ClosingAccumulated, department.RemainingValue);
        }
    }

    private static void AddMoney(Row row, int first, params decimal[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            Right(row.Cells[first + i], Money(values[i]));
        }
    }

    private static Document NewDocument(string title, double fontSize)
    {
        var pdf = new Document();
        pdf.Info.Title = title;
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = fontSize;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;
        return pdf;
    }

    private static Section AddSection(Document pdf, Orientation orientation, double marginMm, double widthMm, string printedText, string pageName)
    {
        var section = pdf.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = orientation;
        section.PageSetup.TopMargin = Unit.FromMillimeter(12);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(14);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(marginMm);
        section.PageSetup.RightMargin = Unit.FromMillimeter(marginMm);
        section.PageSetup.FooterDistance = Unit.FromMillimeter(6);
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Muted;
        footer.Format.TabStops.AddTabStop(Unit.FromMillimeter(widthMm), TabAlignment.Right);
        footer.AddText(printedText);
        footer.AddTab();
        footer.AddText($"{pageName} · Trang ");
        footer.AddPageField();
        footer.AddText("/");
        footer.AddNumPagesField();
        return section;
    }

    /// <summary>Đầu trang: logo, cơ quan chủ quản và tên bệnh viện bên trái; quốc hiệu, tiêu ngữ bên phải.</summary>
    private static void AddHead(Section section, string parentAgency, string hospitalName, LogoImage? logo, double widthMm)
    {
        const double LogoMm = 20;
        const double UnitMm = 72;
        var table = section.AddTable();
        table.Format.Font.Size = 10.5;
        table.AddColumn(Unit.FromMillimeter(LogoMm));
        table.AddColumn(Unit.FromMillimeter(UnitMm));
        table.AddColumn(Unit.FromMillimeter(widthMm - LogoMm - UnitMm));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        if (logo is not null && MigraDocConsentPdfRenderer.CanDecode(logo))
        {
            MigraDocConsentPdfRenderer.AddLogo(row.Cells[0], logo, LogoMm - 4, 16, alignWithTextOfSize: 10.5);
        }

        var unit = row.Cells[1].AddParagraph();
        unit.Format.Alignment = ParagraphAlignment.Center;
        unit.AddText(parentAgency.ToUpper(Vietnamese));
        unit.AddLineBreak();
        unit.AddFormattedText(hospitalName.ToUpper(Vietnamese), TextFormat.Bold);

        var nation = row.Cells[2].AddParagraph();
        nation.Format.Alignment = ParagraphAlignment.Center;
        nation.AddFormattedText("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", TextFormat.Bold);
        nation.AddLineBreak();
        nation.AddFormattedText("Độc lập - Tự do - Hạnh phúc", TextFormat.Bold);
    }

    private static void AddTitle(Section section, string title, string? subtitle, string? status)
    {
        var heading = section.AddParagraph();
        heading.Format.Alignment = ParagraphAlignment.Center;
        heading.Format.SpaceBefore = Unit.FromMillimeter(5);
        heading.Format.SpaceAfter = Unit.FromMillimeter(2);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 14;
        heading.AddText(title);
        if (subtitle is { Length: > 0 })
        {
            heading.AddLineBreak();
            var text = heading.AddFormattedText(subtitle);
            text.Size = 11;
            text.Bold = false;
        }

        if (status is { Length: > 0 })
        {
            var paragraph = section.AddParagraph(status);
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.SpaceAfter = Unit.FromMillimeter(2);
            paragraph.Format.Font.Bold = true;
            paragraph.Format.Font.Size = 10.5;
            paragraph.Format.Font.Color = Draft;
        }
    }

    private static void AddHeading(Section section, string text)
    {
        var paragraph = section.AddParagraph();
        paragraph.Format.SpaceBefore = Unit.FromMillimeter(4);
        paragraph.Format.SpaceAfter = Unit.FromMillimeter(1.5);
        paragraph.Format.KeepWithNext = true;
        paragraph.Format.Font.Size = 10.5;
        paragraph.AddFormattedText(text, TextFormat.Bold);
    }

    private static void AddEmpty(Section section, string text)
    {
        var empty = section.AddParagraph(text);
        empty.Format.SpaceBefore = Unit.FromMillimeter(1);
        empty.Format.Font.Italic = true;
        empty.Format.Font.Color = Muted;
    }

    private static Table NewTable(Section section, IReadOnlyList<double> widths, double fontSize)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = Colors.Black;
        table.Format.Font.Size = fontSize;
        table.LeftPadding = Unit.FromMillimeter(1);
        table.RightPadding = Unit.FromMillimeter(1);
        table.TopPadding = Unit.FromMillimeter(0.7);
        table.BottomPadding = Unit.FromMillimeter(0.7);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromMillimeter(width));
        }

        return table;
    }

    private static void AddHeader(Table table, IReadOnlyList<string> headers)
    {
        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = HeaderFill;
        header.VerticalAlignment = VerticalAlignment.Center;
        for (var i = 0; i < headers.Count; i++)
        {
            var paragraph = header.Cells[i].AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.AddFormattedText(headers[i], TextFormat.Bold);
        }
    }

    private static void AddNotes(Section section, IReadOnlyList<string> notes)
    {
        for (var i = 0; i < notes.Count; i++)
        {
            var paragraph = section.AddParagraph(notes[i]);
            paragraph.Format.Font.Size = 8;
            paragraph.Format.Font.Color = Muted;
            if (i == 0)
            {
                paragraph.Format.SpaceBefore = Unit.FromMillimeter(2);
            }
        }
    }

    /// <summary>Dòng ngày tháng bên phải; chỗ ký các chức danh chia đều bề ngang, không tách khỏi nhau khi sang trang.</summary>
    private static void AddSignatures(Section section, IReadOnlyList<string> signers, double widthMm)
    {
        if (signers.Count == 0)
        {
            return;
        }

        var date = section.AddParagraph("Ngày ...... tháng ...... năm ............");
        date.Format.Alignment = ParagraphAlignment.Right;
        date.Format.SpaceBefore = Unit.FromMillimeter(5);
        date.Format.SpaceAfter = Unit.FromMillimeter(1);
        date.Format.Font.Size = 10.5;
        date.Format.Font.Italic = true;
        date.Format.KeepWithNext = true;
        var table = section.AddTable();
        table.Format.Font.Size = 10.5;
        foreach (var _ in signers)
        {
            table.AddColumn(Unit.FromMillimeter(widthMm / signers.Count));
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

    private static void Centered(Cell cell, string text) => cell.AddParagraph(text).Format.Alignment = ParagraphAlignment.Center;

    private static void Right(Cell cell, string text) => cell.AddParagraph(text).Format.Alignment = ParagraphAlignment.Right;

    /// <summary>Số tiền kiểu Việt Nam: 12.345.678.</summary>
    internal static string Money(decimal value) => value.ToString("#,0", Vietnamese);
}
