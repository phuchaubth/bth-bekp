using Consent.Application.Attendance;
using Consent.Application.Settings;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// PDF lịch trực (quyết định 81c), A4 dọc: đầu trang có quốc hiệu, tên lịch, chữ đỏ khi chưa duyệt; bảng theo ngày (cuối tuần, ngày lễ
/// tô nền; mỗi người một dòng trong ô); lịch trực toàn viện có cột lịch, các dòng sau của cùng ngày in ngày mờ (không gộp ô để sang trang
/// được); chỗ ký các chức danh. Dòng lấy sẵn từ tầng nghiệp vụ; PDF chỉ dàn trang. Dữ liệu giả lập.
/// </summary>
public sealed class DutyRosterPdfTests
{
    private static readonly Mdom.Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Mdom.Color Draft = new(0xB4, 0x23, 0x18);

    private static DutyRosterDocument Department(LogoImage? logo = null) => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        logo,
        "LỊCH TRỰC THÁNG 12/2026",
        "Khoa/phòng: Khoa Nội (giả lập)",
        "BẢN NHÁP – CHƯA DUYỆT",
        ShowGroup: false,
        ShowRest: true,
        [
            new("01/12", "Thứ Ba", false, null, "Điều dưỡng A (giả lập) (N)\nBác sĩ B (giả lập) (Đ)", "Điều dưỡng C (giả lập) (B1)"),
            new("05/12", "Thứ Bảy", true, null, "Điều dưỡng A (giả lập) (T1)", null),
            new("06/12", "Chủ nhật", true, null, string.Empty, null),
        ],
        ApprovalText: null,
        ["NGƯỜI LẬP LỊCH", "TRƯỞNG KHOA/PHÒNG", "PHÒNG KẾ HOẠCH TỔNG HỢP"],
        "In lúc 09:00 01/12/2026 · Người lập lịch (giả lập)");

    private static DutyRosterDocument Hospital(IReadOnlyList<DutyRosterDocumentRow>? rows = null) => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        null,
        "LỊCH TRỰC TOÀN VIỆN THÁNG 12/2026",
        "Gồm 2 lịch trực đã được Phòng Kế hoạch tổng hợp duyệt",
        StatusText: null,
        ShowGroup: true,
        ShowRest: true,
        rows ??
        [
            new("03/12", "Thứ Năm", false, "Trực lãnh đạo (giả lập)", "Trưởng khoa (giả lập) (T)", string.Empty),
            new("03/12", "Thứ Năm", false, "Khoa Nội (giả lập)", "Điều dưỡng A (giả lập) (N)", "Điều dưỡng C (giả lập) (B1)"),
            new("04/12", "Thứ Sáu", false, string.Empty, string.Empty, string.Empty),
        ],
        "Phòng Kế hoạch tổng hợp duyệt lúc 10:00 01/12/2026: Phòng KHTH (giả lập).",
        ["PHÒNG KẾ HOẠCH TỔNG HỢP", "GIÁM ĐỐC"],
        "In lúc 10:05 01/12/2026 · Phòng KHTH (giả lập)");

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

    private static List<string[]> Rows(Mdom.Tables.Table table) =>
        [.. Enumerable.Range(0, table.Rows.Count).Select(r => Enumerable.Range(0, table.Columns.Count).Select(c => CellText(table.Rows[r].Cells[c])).ToArray())];

    private static List<string> Paragraphs(Mdom.Document document) =>
        [.. Body(document).OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)).Where(t => t.Length > 0)];

    private static double WidthMm(Mdom.Tables.Table table) => table.Columns.Cast<Mdom.Tables.Column>().Sum(c => c.Width.Millimeter);

    [Theory]
    [InlineData(false, false, 3)]
    [InlineData(false, true, 4)]
    [InlineData(true, false, 4)]
    [InlineData(true, true, 5)]
    public void Columns_FillThePortraitPage_GroupAndRestOnlyWhenShown(bool showGroup, bool showRest, int count)
    {
        var columns = MigraDocDutyRosterPdfRenderer.ColumnsMm(showGroup, showRest);

        Assert.Equal(count, columns.Length);
        Assert.Equal(MigraDocDutyRosterPdfRenderer.ContentWidthMm, columns.Sum(), 3);
        Assert.Equal([MigraDocDutyRosterPdfRenderer.DateMm, MigraDocDutyRosterPdfRenderer.WeekdayMm], columns[..2]);
        if (showGroup)
        {
            Assert.Equal(MigraDocDutyRosterPdfRenderer.GroupMm, columns[2]);
        }

        // Cột người trực rộng hơn cột nghỉ bù.
        Assert.True(!showRest || columns[^2] > columns[^1]);
    }

    [Fact]
    public void Department_HeadTitleDraftMark_TableByDay_OffDayShaded_OnePersonPerLine_ThreeSigners()
    {
        var document = MigraDocDutyRosterPdfRenderer.Build(Department());

        Assert.Equal(Mdom.Orientation.Portrait, document.Sections[0].PageSetup.Orientation);
        var tables = Body(document).OfType<Mdom.Tables.Table>().ToList();
        Assert.Equal(3, tables.Count);
        Assert.Equal(
            ["", "SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP", "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM\nĐộc lập - Tự do - Hạnh phúc"],
            Rows(tables[0])[0]);
        Assert.Equal(MigraDocDutyRosterPdfRenderer.ContentWidthMm, WidthMm(tables[0]), 3);

        var paragraphs = Paragraphs(document);
        Assert.Equal("LỊCH TRỰC THÁNG 12/2026\nKhoa/phòng: Khoa Nội (giả lập)", paragraphs[0]);
        Assert.Equal("BẢN NHÁP – CHƯA DUYỆT", paragraphs[1]);
        var mark = Body(document).OfType<Mdom.Paragraph>().Single(p => TextOf(p.Elements) == "BẢN NHÁP – CHƯA DUYỆT");
        Assert.Equal(Draft.RGB, mark.Format.Font.Color.RGB);

        var table = tables[1];
        Assert.Equal(MigraDocDutyRosterPdfRenderer.ContentWidthMm, WidthMm(table), 3);
        Assert.True(table.Rows[0].HeadingFormat);
        Assert.Equal(
            [
                ["Ngày", "Thứ", "Người trực (ký hiệu)", "Nghỉ bù"],
                ["01/12", "Thứ Ba", "Điều dưỡng A (giả lập) (N)\nBác sĩ B (giả lập) (Đ)", "Điều dưỡng C (giả lập) (B1)"],
                ["05/12", "Thứ Bảy", "Điều dưỡng A (giả lập) (T1)", ""],
                ["06/12", "Chủ nhật", "", ""],
            ],
            Rows(table));

        // Cuối tuần, ngày lễ: tô nền, ngày in đậm; ngày thường không tô.
        Assert.True(table.Rows[1].Shading.Color.IsEmpty);
        Assert.Equal(MigraDocDutyRosterPdfRenderer.OffDayFill.RGB, table.Rows[2].Shading.Color.RGB);
        Assert.Equal(MigraDocDutyRosterPdfRenderer.OffDayFill.RGB, table.Rows[3].Shading.Color.RGB);
        Assert.True(CellParagraphs(table.Rows[2].Cells[0]).Single().Format.Font.Bold);
        Assert.False(CellParagraphs(table.Rows[1].Cells[0]).Single().Format.Font.Bold);

        Assert.Equal(
            ["NGƯỜI LẬP LỊCH\n(Ký, ghi rõ họ tên)", "TRƯỞNG KHOA/PHÒNG\n(Ký, ghi rõ họ tên)", "PHÒNG KẾ HOẠCH TỔNG HỢP\n(Ký, ghi rõ họ tên)"],
            Rows(tables[2])[0]);
        Assert.Equal(MigraDocDutyRosterPdfRenderer.ContentWidthMm, WidthMm(tables[2]), 3);

        var footer = TextOf(document.Sections[0].Footers.Primary.Elements.Cast<Mdom.Paragraph>().Single().Elements);
        Assert.StartsWith("In lúc 09:00 01/12/2026 · Người lập lịch (giả lập)\tTrang ", footer, StringComparison.Ordinal);
    }

    [Fact]
    public void Hospital_GroupColumn_SameDayRowsRepeatDateMuted_NoMergedCells_ApprovalLine_TwoSigners()
    {
        var document = MigraDocDutyRosterPdfRenderer.Build(Hospital());

        var paragraphs = Paragraphs(document);
        Assert.Equal("LỊCH TRỰC TOÀN VIỆN THÁNG 12/2026\nGồm 2 lịch trực đã được Phòng Kế hoạch tổng hợp duyệt", paragraphs[0]);
        Assert.DoesNotContain(paragraphs, p => p.Contains("CHƯA DUYỆT", StringComparison.Ordinal));
        Assert.Equal("Phòng Kế hoạch tổng hợp duyệt lúc 10:00 01/12/2026: Phòng KHTH (giả lập).", paragraphs[^1]);

        var tables = Body(document).OfType<Mdom.Tables.Table>().ToList();
        var table = tables[1];
        Assert.Equal(
            [
                ["Ngày", "Thứ", "Lịch trực", "Người trực (ký hiệu)", "Nghỉ bù"],
                ["03/12", "Thứ Năm", "Trực lãnh đạo (giả lập)", "Trưởng khoa (giả lập) (T)", ""],
                ["03/12", "Thứ Năm", "Khoa Nội (giả lập)", "Điều dưỡng A (giả lập) (N)", "Điều dưỡng C (giả lập) (B1)"],
                ["04/12", "Thứ Sáu", "", "", ""],
            ],
            Rows(table));
        Assert.Equal(MigraDocDutyRosterPdfRenderer.ContentWidthMm, WidthMm(table), 3);

        // Dòng sau của cùng ngày: ngày, thứ in nhỏ, mờ; không gộp ô (gộp ô thì ngày nhiều lịch không sang trang được).
        var again = CellParagraphs(table.Rows[2].Cells[0]).Single();
        Assert.Equal((8.0, Muted.RGB), (again.Format.Font.Size.Point, again.Format.Font.Color.RGB));
        Assert.Equal(8.0, CellParagraphs(table.Rows[2].Cells[1]).Single().Format.Font.Size.Point);
        Assert.NotEqual(8.0, CellParagraphs(table.Rows[1].Cells[0]).Single().Format.Font.Size.Point);
        Assert.NotEqual(8.0, CellParagraphs(table.Rows[3].Cells[0]).Single().Format.Font.Size.Point);
        Assert.All(
            Enumerable.Range(0, table.Rows.Count).SelectMany(r => Enumerable.Range(0, table.Columns.Count).Select(c => table.Rows[r].Cells[c])),
            cell => Assert.Equal(0, cell.MergeDown));

        Assert.Equal(["PHÒNG KẾ HOẠCH TỔNG HỢP\n(Ký, ghi rõ họ tên)", "GIÁM ĐỐC\n(Ký, ghi rõ họ tên)"], Rows(tables[2])[0]);
    }

    [Fact]
    public void NoRows_SaysNoRosterYet()
    {
        var document = MigraDocDutyRosterPdfRenderer.Build(Hospital(rows: []));

        var table = Body(document).OfType<Mdom.Tables.Table>().ElementAt(1);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("Chưa có lịch trực.", CellText(table.Rows[1].Cells[0]));
        Assert.Equal(table.Columns.Count - 1, table.Rows[1].Cells[0].MergeRight);
    }

    [Fact]
    public void Render_ProducesPdfs_WithOrWithoutLogo()
    {
        var renderer = new MigraDocDutyRosterPdfRenderer();
        foreach (var pdf in new[] { renderer.Render(Department()), renderer.Render(Department(Logo())), renderer.Render(Hospital()) })
        {
            Assert.True(pdf.Length > 1000);
            Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        }
    }

    [Fact]
    public void Hospital_FullMonthManyRosters_RendersOnSeveralPages()
    {
        var people = string.Join('\n', Enumerable.Range(1, 4).Select(i => $"Nhân viên {i} (giả lập) (T)"));
        var rows = Enumerable.Range(1, 31)
            .SelectMany(day => Enumerable.Range(1, 6).Select(group =>
                new DutyRosterDocumentRow($"{day:D2}/12", "Thứ Hai", day % 7 == 0, $"Khoa {group} (giả lập)", people, "Nhân viên 9 (giả lập) (B)")))
            .ToList();

        var pdf = new MigraDocDutyRosterPdfRenderer().Render(Hospital(rows));

        using var stream = new MemoryStream(pdf);
        Assert.True(PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import).PageCount >= 5);
    }

    private static LogoImage Logo() => LogoImage.Read(Convert.FromBase64String(TestLogos.Png64))!;
}
