using System.Globalization;
using Consent.Application.SampleRegistrations;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In PDF danh sách phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 119), A4 ngang: đầu trang có tên
/// đơn vị chủ quản và bệnh viện, tên danh sách, bộ lọc đã chọn; một bảng, mỗi đơn vị gửi mẫu một dòng tên đơn vị (kèm số phiếu) rồi
/// các phiếu của đơn vị, số thứ tự đếm lại theo đơn vị; dòng tiêu đề cột lặp lại ở mỗi trang; cuối bảng có dòng tổng cộng; chân trang
/// ghi giờ xuất, người xuất, số trang. Không có chỗ ký (danh sách để đối chiếu).
/// </summary>
internal sealed class MigraDocSampleRegistrationListPdfRenderer : ISampleRegistrationListPdfRenderer
{
    /// <summary>Bề rộng vùng in: A4 ngang (297 mm) trừ lề trái, phải 12 mm.</summary>
    internal const double ContentWidthMm = 273;

    private const double FontSize = 8;
    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color HeaderFill = new(0xEE, 0xF2, 0xF2);
    private static readonly Color GroupFill = new(0xF6, 0xF8, 0xF8);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    public MigraDocSampleRegistrationListPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    /// <summary>Tiêu đề và độ rộng (mm) các cột; tổng bằng bề rộng vùng in.</summary>
    internal static IReadOnlyList<(string Header, double WidthMm)> Columns { get; } =
    [
        ("STT", 9),
        ("Số phiếu", 25),
        ("Họ và tên", 38),
        ("Giới tính", 9),
        ("Ngày sinh", 17),
        ("Số căn cước/ hộ chiếu", 23),
        ("Mã thẻ BHYT", 27),
        ("Điện thoại", 19),
        ("Địa chỉ thường trú", 44),
        ("Lập lúc", 18),
        ("Tình trạng", 44),
    ];

    public byte[] Render(SampleRegistrationListPdfDocument document)
    {
        var renderer = new PdfDocumentRenderer { Document = Build(document) };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Bố cục danh sách (MigraDoc) trước khi in; test xem được từng phần.</summary>
    internal static Document Build(SampleRegistrationListPdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Groups.Count == 0)
        {
            throw new ArgumentException("Không có phiếu để xuất danh sách.", nameof(document));
        }

        var pdf = new Document();
        pdf.Info.Title = document.Title;
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 10;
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
        AddTable(section, document);

        var summary = section.AddParagraph();
        summary.Format.SpaceBefore = Unit.FromMillimeter(3);
        summary.AddFormattedText(document.SummaryText, TextFormat.Bold);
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

    /// <summary>Tên đơn vị chủ quản và bệnh viện ở góc trái; tên danh sách và các điều kiện lọc ở giữa.</summary>
    private static void AddHead(Section section, SampleRegistrationListPdfDocument document)
    {
        const double UnitMm = 100;
        var table = section.AddTable();
        table.AddColumn(Unit.FromMillimeter(UnitMm));
        var unit = table.AddRow().Cells[0].AddParagraph();
        unit.Format.Alignment = ParagraphAlignment.Center;
        unit.AddText(document.ParentAgency.ToUpper(Vietnamese));
        unit.AddLineBreak();
        unit.AddFormattedText(document.HospitalName.ToUpper(Vietnamese), TextFormat.Bold);

        var title = section.AddParagraph();
        title.Format.Alignment = ParagraphAlignment.Center;
        title.Format.SpaceBefore = Unit.FromMillimeter(4);
        title.Format.SpaceAfter = Unit.FromMillimeter(1);
        title.Format.Font.Bold = true;
        title.Format.Font.Size = 14;
        title.AddText(document.Title);

        var filters = section.AddParagraph(string.Join(" · ", document.FilterLines));
        filters.Format.Alignment = ParagraphAlignment.Center;
        filters.Format.SpaceAfter = Unit.FromMillimeter(3);
        filters.Format.Font.Size = 9.5;
        filters.Format.Font.Italic = true;
    }

    private static void AddTable(Section section, SampleRegistrationListPdfDocument document)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = Colors.Black;
        table.Format.Font.Size = FontSize;
        table.LeftPadding = Unit.FromMillimeter(0.8);
        table.RightPadding = Unit.FromMillimeter(0.8);
        table.TopPadding = Unit.FromMillimeter(0.6);
        table.BottomPadding = Unit.FromMillimeter(0.6);
        foreach (var (_, width) in Columns)
        {
            table.AddColumn(Unit.FromMillimeter(width));
        }

        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = HeaderFill;
        header.VerticalAlignment = VerticalAlignment.Center;
        for (var i = 0; i < Columns.Count; i++)
        {
            var paragraph = header.Cells[i].AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.AddFormattedText(Columns[i].Header, TextFormat.Bold);
        }

        foreach (var group in document.Groups)
        {
            var heading = table.AddRow();
            heading.Shading.Color = GroupFill;
            // Tên đơn vị không nằm một mình ở cuối trang.
            heading.KeepWith = group.Rows.Count > 0 ? 1 : 0;
            heading.Cells[0].MergeRight = Columns.Count - 1;
            var name = heading.Cells[0].AddParagraph();
            name.Format.Font.Size = FontSize + 1;
            name.AddFormattedText(group.UnitText, TextFormat.Bold);
            name.AddText($" · {group.CountText}");

            foreach (var data in group.Rows)
            {
                AddDataRow(table, data);
            }
        }
    }

    private static void AddDataRow(Table table, SampleRegistrationListPdfRow data)
    {
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        Cell(row, 0, data.Index.ToString(CultureInfo.InvariantCulture), ParagraphAlignment.Center);
        Cell(row, 1, data.Number);
        Cell(row, 2, data.FullName);
        Cell(row, 3, data.GenderText, ParagraphAlignment.Center);
        Cell(row, 4, data.DateOfBirthText, ParagraphAlignment.Center);
        Cell(row, 5, data.CitizenId);
        Cell(row, 6, data.HealthInsuranceNumber);
        Cell(row, 7, data.PhoneNumber);
        Cell(row, 8, data.PermanentAddress);
        Cell(row, 9, data.CreatedText, ParagraphAlignment.Center);
        Cell(row, 10, data.StatusText);
    }

    private static void Cell(Row row, int column, string? text, ParagraphAlignment alignment = ParagraphAlignment.Left)
    {
        var paragraph = row.Cells[column].AddParagraph(text ?? string.Empty);
        paragraph.Format.Alignment = alignment;
    }
}
