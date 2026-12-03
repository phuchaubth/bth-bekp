using Consent.Application.Attendance;
using Consent.Application.Settings;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// PDF bảng tổng hợp làm thêm giờ (quyết định 81d), A4 ngang: đầu trang có quốc hiệu, tên bảng, kỳ chấm công, chữ đỏ khi chưa chốt; bảng
/// ba dòng tiêu đề (giờ thanh toán theo ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết, mỗi loại ban ngày, ban đêm; cộng; nghỉ bù; tổng
/// cộng; ghi chú); dòng cộng; ghi chú cách tính; chỗ ký Người lập, Trưởng khoa/phòng, Phòng TCCB, Giám đốc. Dòng lấy sẵn từ tầng nghiệp vụ;
/// PDF chỉ dàn trang. Dữ liệu giả lập.
/// </summary>
public sealed class OvertimeSummaryPdfTests
{
    private static readonly Mdom.Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Mdom.Color Draft = new(0xB4, 0x23, 0x18);
    private static readonly Mdom.Color HeaderFill = new(0xEE, 0xF2, 0xF2);

    private static OvertimeSummaryDocument Summary(
        IReadOnlyList<OvertimeSummaryDocumentRow>? rows = null, string? status = "Chưa chốt: còn 1 đề nghị chờ duyệt (chưa có trong bảng).", LogoImage? logo = null) => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        logo,
        "BẢNG TỔNG HỢP LÀM THÊM GIỜ",
        "Khoa Nội (giả lập) · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)",
        status,
        rows ??
        [
            new("1", "Điều dưỡng A (giả lập)", "Điều dưỡng", [2.75m, null, null, null, null, null, 2.75m, null, 2.75m], null),
            new("2", "Bác sĩ B (giả lập)", "Bác sĩ", [1.5m, 0.5m, 4m, null, null, null, 6m, 3m, 9m], "Vượt 40 giờ/kỳ"),
        ],
        new(string.Empty, "Cộng", null, [4.25m, 0.5m, 4m, null, null, null, 8.75m, 3m, 11.75m], null),
        [
            "Giờ làm thêm tính theo điểm danh trong khoảng giờ được duyệt (giả lập).",
            "Mức cảnh báo: 4 giờ mỗi ngày thường (giả lập).",
        ],
        ["NGƯỜI LẬP", "TRƯỞNG KHOA/PHÒNG", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"],
        "In lúc 09:00 03/12/2026 · Người chấm công (giả lập)");

    private static List<Mdom.DocumentObject> Body(Mdom.Document document) =>
        [.. document.Sections[0].Elements.Cast<Mdom.DocumentObject>()];

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            Mdom.Character { SymbolName: Mdom.SymbolName.Tab } => "\t",
            _ => string.Empty,
        }));

    private static List<Mdom.Paragraph> CellParagraphs(Mdom.Tables.Cell cell) =>
        [.. cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>()];

    private static string CellText(Mdom.Tables.Cell cell) => string.Join('\n', CellParagraphs(cell).Select(p => TextOf(p.Elements))).TrimEnd('\n');

    private static string[] RowText(Mdom.Tables.Table table, int row) =>
        [.. Enumerable.Range(0, table.Columns.Count).Select(c => CellText(table.Rows[row].Cells[c]))];

    private static List<string> Paragraphs(Mdom.Document document) =>
        [.. Body(document).OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)).Where(t => t.Length > 0)];

    private static double WidthMm(Mdom.Tables.Table table) => table.Columns.Cast<Mdom.Tables.Column>().Sum(c => c.Width.Millimeter);

    /// <summary>Ô được gộp: (dòng, cột) → (gộp xuống, gộp sang phải); ô không gộp không có trong danh sách.</summary>
    private static Dictionary<(int Row, int Column), (int Down, int Right)> Merges(Mdom.Tables.Table table, int rows) =>
        Enumerable.Range(0, rows)
            .SelectMany(r => Enumerable.Range(0, table.Columns.Count).Select(c => (r, c, Cell: table.Rows[r].Cells[c])))
            .Where(x => x.Cell.MergeDown > 0 || x.Cell.MergeRight > 0)
            .ToDictionary(x => (x.r, x.c), x => (x.Cell.MergeDown, x.Cell.MergeRight));

    [Fact]
    public void Columns_FillTheLandscapePage_NineEqualHourColumns()
    {
        var columns = MigraDocOvertimeSummaryPdfRenderer.ColumnsMm();

        Assert.Equal(13, columns.Length);
        Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.ContentWidthMm, columns.Sum(), 3);
        Assert.Equal(
            [MigraDocOvertimeSummaryPdfRenderer.NumberMm, MigraDocOvertimeSummaryPdfRenderer.NameMm, MigraDocOvertimeSummaryPdfRenderer.TitleMm],
            columns[..3]);
        Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.NoteMm, columns[^1]);
        var hours = columns[3..^1];
        Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.HourColumns, hours.Length);
        Assert.All(hours, width => Assert.Equal(hours[0], width, 6));

        // Cột giờ đủ rộng cho "200,75" cỡ chữ 9.
        Assert.True(hours[0] >= 15, $"Cột giờ chỉ rộng {hours[0]:0.0} mm.");
    }

    [Fact]
    public void Summary_HeadTitleDraftMark_ThreeHeaderRowsMerged_RowsAndTotals_NotesFourSigners()
    {
        var document = MigraDocOvertimeSummaryPdfRenderer.Build(Summary());

        Assert.Equal(Mdom.Orientation.Landscape, document.Sections[0].PageSetup.Orientation);
        var tables = Body(document).OfType<Mdom.Tables.Table>().ToList();
        Assert.Equal(3, tables.Count);
        Assert.Equal(
            ["", "SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP", "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM\nĐộc lập - Tự do - Hạnh phúc"],
            RowText(tables[0], 0));
        Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.ContentWidthMm, WidthMm(tables[0]), 3);

        var paragraphs = Paragraphs(document);
        Assert.Equal(
            "BẢNG TỔNG HỢP LÀM THÊM GIỜ\nKhoa Nội (giả lập) · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)", paragraphs[0]);
        Assert.Equal("Chưa chốt: còn 1 đề nghị chờ duyệt (chưa có trong bảng).", paragraphs[1]);
        var mark = Body(document).OfType<Mdom.Paragraph>().Single(p => TextOf(p.Elements).StartsWith("Chưa chốt", StringComparison.Ordinal));
        Assert.Equal((Draft.RGB, true), (mark.Format.Font.Color.RGB, mark.Format.Font.Bold));
        Assert.Equal("Đơn vị tính: giờ (2,75 là 2 giờ 45 phút)", paragraphs[2]);

        // Ba dòng tiêu đề lặp lại mỗi trang, tô nền; ô gộp đúng khung mẫu.
        var table = tables[1];
        Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.ContentWidthMm, WidthMm(table), 3);
        Assert.All(Enumerable.Range(0, 3), r => Assert.Equal((true, HeaderFill.RGB), (table.Rows[r].HeadingFormat, table.Rows[r].Shading.Color.RGB)));
        Assert.False(table.Rows[3].HeadingFormat);
        Assert.Equal(
            ["STT", "Họ và tên", "Chức danh", "Làm thêm giờ được thanh toán", "", "", "", "", "", "", "Nghỉ bù", "Tổng cộng", "Ghi chú"],
            RowText(table, 0));
        Assert.Equal(["", "", "", "Ngày thường", "", "Ngày nghỉ hằng tuần", "", "Ngày lễ, Tết", "", "Cộng", "", "", ""], RowText(table, 1));
        Assert.Equal(["", "", "", "Ban ngày", "Ban đêm", "Ban ngày", "Ban đêm", "Ban ngày", "Ban đêm", "", "", "", ""], RowText(table, 2));
        Assert.Equal(
            new Dictionary<(int Row, int Column), (int Down, int Right)>
            {
                [(0, 0)] = (2, 0), [(0, 1)] = (2, 0), [(0, 2)] = (2, 0), [(0, 3)] = (0, 6), [(0, 10)] = (2, 0), [(0, 11)] = (2, 0), [(0, 12)] = (2, 0),
                [(1, 3)] = (0, 1), [(1, 5)] = (0, 1), [(1, 7)] = (0, 1), [(1, 9)] = (1, 0),
            },
            Merges(table, 3));

        // Mỗi người một dòng; cột Tổng cộng in đậm; ghi chú chữ nhỏ.
        Assert.Equal(6, table.Rows.Count);
        Assert.Equal(["1", "Điều dưỡng A (giả lập)", "Điều dưỡng", "2,75", "", "", "", "", "", "2,75", "", "2,75", ""], RowText(table, 3));
        Assert.Equal(["2", "Bác sĩ B (giả lập)", "Bác sĩ", "1,5", "0,5", "4", "", "", "", "6", "3", "9", "Vượt 40 giờ/kỳ"], RowText(table, 4));
        var bold = Enumerable.Range(3, 9).Select(c => CellParagraphs(table.Rows[4].Cells[c]).Single().Format.Font.Bold).ToList();
        Assert.Equal([false, false, false, false, false, false, false, false, true], bold);
        Assert.Equal(8.0, CellParagraphs(table.Rows[4].Cells[12]).Single().Format.Font.Size.Point);
        Assert.Equal(Mdom.ParagraphAlignment.Right, CellParagraphs(table.Rows[4].Cells[3]).Single().Format.Alignment);

        // Dòng cộng: "Cộng" gộp ba cột đầu, tô nền, giờ in đậm.
        var totals = table.Rows[5];
        Assert.Equal((2, "Cộng", HeaderFill.RGB), (totals.Cells[0].MergeRight, CellText(totals.Cells[0]), totals.Shading.Color.RGB));
        Assert.Equal(
            ["4,25", "0,5", "4", "", "", "", "8,75", "3", "11,75"],
            Enumerable.Range(3, 9).Select(c => CellText(totals.Cells[c])));
        Assert.All(Enumerable.Range(3, 9), c => Assert.True(CellParagraphs(totals.Cells[c]).Single().Format.Font.Bold));

        // Ghi chú cách tính chữ nhỏ, mờ.
        var notes = Body(document).OfType<Mdom.Paragraph>().Where(p => TextOf(p.Elements).EndsWith("(giả lập).", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.Equal((8.5, Muted.RGB), (note.Format.Font.Size.Point, note.Format.Font.Color.RGB)));

        // Chỗ ký: bốn chức danh chia đều bề ngang.
        Assert.Equal(
            ["NGƯỜI LẬP\n(Ký, ghi rõ họ tên)", "TRƯỞNG KHOA/PHÒNG\n(Ký, ghi rõ họ tên)", "PHÒNG TỔ CHỨC CÁN BỘ\n(Ký, ghi rõ họ tên)", "GIÁM ĐỐC\n(Ký, ghi rõ họ tên)"],
            RowText(tables[2], 0));
        Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.ContentWidthMm, WidthMm(tables[2]), 3);
        Assert.All(tables[2].Columns.Cast<Mdom.Tables.Column>(), c => Assert.Equal(MigraDocOvertimeSummaryPdfRenderer.ContentWidthMm / 4, c.Width.Millimeter, 3));

        var footer = TextOf(document.Sections[0].Footers.Primary.Elements.Cast<Mdom.Paragraph>().Single().Elements);
        Assert.StartsWith("In lúc 09:00 03/12/2026 · Người chấm công (giả lập)\tTrang ", footer, StringComparison.Ordinal);
        Assert.Equal("BẢNG TỔNG HỢP LÀM THÊM GIỜ – Khoa Nội (giả lập) · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)", document.Info.Title);
    }

    [Fact]
    public void NoRows_SaysNoApprovedOvertime_TotalsStillPrinted_NoDraftMarkWhenFinal()
    {
        var document = MigraDocOvertimeSummaryPdfRenderer.Build(Summary(rows: [], status: null));

        Assert.DoesNotContain(Paragraphs(document), p => p.StartsWith("Chưa chốt", StringComparison.Ordinal));
        var table = Body(document).OfType<Mdom.Tables.Table>().ElementAt(1);
        Assert.Equal(5, table.Rows.Count);
        Assert.Equal("Chưa có đề nghị làm thêm giờ được duyệt trong kỳ.", CellText(table.Rows[3].Cells[0]));
        Assert.Equal(table.Columns.Count - 1, table.Rows[3].Cells[0].MergeRight);
        Assert.Equal("Cộng", CellText(table.Rows[4].Cells[0]));
    }

    [Fact]
    public void ShortHourList_LeavesMissingColumnsEmpty()
    {
        var document = MigraDocOvertimeSummaryPdfRenderer.Build(Summary(rows: [new("1", "Hộ lý C (giả lập)", null, [1m], null)]));

        var table = Body(document).OfType<Mdom.Tables.Table>().ElementAt(1);
        Assert.Equal(["1", "Hộ lý C (giả lập)", "", "1", "", "", "", "", "", "", "", "", ""], RowText(table, 3));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("0", "0")]
    [InlineData("2.75", "2,75")]
    [InlineData("12.5", "12,5")]
    [InlineData("200", "200")]
    public void HourText_VietnameseDecimal_EmptyWhenNoHours(string? hours, string expected) =>
        Assert.Equal(
            expected,
            MigraDocOvertimeSummaryPdfRenderer.HourText(hours is null ? null : decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Render_ProducesPdfs_WithOrWithoutLogo()
    {
        var renderer = new MigraDocOvertimeSummaryPdfRenderer();
        foreach (var pdf in new[] { renderer.Render(Summary()), renderer.Render(Summary(logo: Logo())), renderer.Render(Summary(rows: [], status: null)) })
        {
            Assert.True(pdf.Length > 1000);
            Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        }
    }

    [Fact]
    public void ManyPeople_RendersOnSeveralLandscapePages()
    {
        var rows = Enumerable.Range(1, 90)
            .Select(i => new OvertimeSummaryDocumentRow(
                i.ToString(System.Globalization.CultureInfo.InvariantCulture), $"Nhân viên {i} (giả lập)", "Điều dưỡng",
                [10.25m, 2m, 8m, 1.5m, null, null, 21.75m, 4m, 25.75m], i % 5 == 0 ? "Vượt 40 giờ/kỳ; vượt 4 giờ ngày 01/12" : null))
            .ToList();

        var pdf = new MigraDocOvertimeSummaryPdfRenderer().Render(Summary(rows));

        using var stream = new MemoryStream(pdf);
        var opened = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(opened.PageCount >= 3, $"Chỉ có {opened.PageCount} trang.");
        Assert.True(opened.Pages[0].Width.Millimeter > opened.Pages[0].Height.Millimeter);

        // Xem bằng mắt khi cần: đặt biến môi trường CONSENT_PDF_OUT là thư mục đích.
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "lam-them-gio-nhieu-trang.pdf"), pdf);
            File.WriteAllBytes(Path.Combine(output, "lam-them-gio.pdf"), new MigraDocOvertimeSummaryPdfRenderer().Render(Summary(logo: Logo())));
        }
    }

    private static LogoImage Logo() => LogoImage.Read(Convert.FromBase64String(TestLogos.Png64))!;
}
