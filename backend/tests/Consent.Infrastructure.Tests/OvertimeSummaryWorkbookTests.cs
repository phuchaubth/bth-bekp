using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Consent.Application.Attendance;
using Consent.Infrastructure.Exports;
using Style = Consent.Infrastructure.Exports.XlsxOvertimeSummaryWriter.Style;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// File Excel bảng tổng hợp làm thêm giờ của một khoa/phòng (quyết định 81d): cùng khung bản in PDF (đầu trang, tên bảng, chữ đỏ khi chưa
/// chốt, ba dòng tiêu đề gộp ô và in lặp mỗi trang, mỗi người một dòng, dòng cộng, ghi chú, chỗ ký các chức danh); giờ ghi dạng số để
/// Phòng Tài chính – Kế toán tính tiếp; chữ ghi dạng văn bản (không thành công thức). Dữ liệu giả lập.
/// </summary>
public sealed class OvertimeSummaryWorkbookTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static OvertimeSummaryDocument Summary(IReadOnlyList<OvertimeSummaryDocumentRow>? rows = null, string? status = "Chưa chốt: còn 1 đề nghị chờ duyệt (chưa có trong bảng).") => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        null,
        "BẢNG TỔNG HỢP LÀM THÊM GIỜ",
        "Khoa Nội (giả lập) · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)",
        status,
        rows ??
        [
            new("1", "Điều dưỡng A (giả lập)", "Điều dưỡng", [2.75m, null, null, null, null, null, 2.75m, null, 2.75m], null),
            new("2", "Bác sĩ B (giả lập)", "Bác sĩ", [1.5m, 0.5m, 4m, null, null, null, 6m, 3m, 9m], "Vượt 40 giờ/kỳ"),
        ],
        new(string.Empty, "Cộng", null, [4.25m, 0.5m, 4m, null, null, null, 8.75m, 3m, 11.75m], null),
        ["Giờ làm thêm tính theo điểm danh (giả lập).", "Mức cảnh báo: 4 giờ mỗi ngày thường (giả lập)."],
        ["NGƯỜI LẬP", "TRƯỞNG KHOA/PHÒNG", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"],
        "In lúc 09:00 03/12/2026 · Người chấm công (giả lập)");

    private static XlsxOvertimeSummaryWriter.Row RowAt(IReadOnlyList<XlsxOvertimeSummaryWriter.Row> rows, int number) => rows.Single(r => r.Number == number);

    private static object? Value(IReadOnlyList<XlsxOvertimeSummaryWriter.Row> rows, int row, int column) =>
        RowAt(rows, row).Cells.SingleOrDefault(c => c.Column == column)?.Value;

    private static Style StyleAt(IReadOnlyList<XlsxOvertimeSummaryWriter.Row> rows, int row, int column) =>
        RowAt(rows, row).Cells.Single(c => c.Column == column).Style;

    private static string? Text(IReadOnlyList<XlsxOvertimeSummaryWriter.Row> rows, int row, int column) => Value(rows, row, column) as string;

    private static object?[] Values(IReadOnlyList<XlsxOvertimeSummaryWriter.Row> rows, int row) =>
        [.. Enumerable.Range(0, XlsxOvertimeSummaryWriter.LastColumn + 1).Select(c => Value(rows, row, c))];

    /// <summary>Vùng gộp bắt đầu ở các dòng từ <paramref name="from"/> đến <paramref name="to"/>, theo thứ tự ghi.</summary>
    private static List<string> MergesFrom(IReadOnlyList<string> merges, int from, int to) =>
        [.. merges.Where(m => StartRow(m) >= from && StartRow(m) <= to)];

    private static int StartRow(string range) =>
        int.Parse(string.Concat(range.Split(':')[0].SkipWhile(char.IsLetter)), CultureInfo.InvariantCulture);

    [Fact]
    public void Layout_FollowsPrintedSummary_HeadStatusHeaderRowsTotalsNotesSigners()
    {
        var (rows, merges) = XlsxOvertimeSummaryWriter.Layout(Summary());

        // Đầu trang, tên bảng, chữ đỏ khi chưa chốt, đơn vị tính.
        Assert.Equal(("SỞ Y TẾ GIẢ LẬP", "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM"), (Text(rows, 1, 0), Text(rows, 1, 7)));
        Assert.Equal(("BỆNH VIỆN GIẢ LẬP", "Độc lập - Tự do - Hạnh phúc"), (Text(rows, 2, 0), Text(rows, 2, 7)));
        Assert.Equal(["A1:E1", "H1:M1", "A2:E2", "H2:M2"], MergesFrom(merges, 1, 2));
        Assert.Equal(("BẢNG TỔNG HỢP LÀM THÊM GIỜ", Style.Title), (Text(rows, 4, 0), StyleAt(rows, 4, 0)));
        Assert.Equal("Khoa Nội (giả lập) · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)", Text(rows, 5, 0));
        Assert.Equal(("Chưa chốt: còn 1 đề nghị chờ duyệt (chưa có trong bảng).", Style.Status), (Text(rows, 6, 0), StyleAt(rows, 6, 0)));
        Assert.Equal("Đơn vị tính: giờ (2,75 là 2 giờ 45 phút)", Text(rows, 7, 0));
        Assert.Equal(["A4:M4", "A5:M5", "A6:M6", "A7:M7"], MergesFrom(merges, 4, 7));

        // Ba dòng tiêu đề như bản PDF; mọi ô kẻ viền để ô gộp đủ khung.
        Assert.Equal<object?>(
            ["STT", "Họ và tên", "Chức danh", "Làm thêm giờ được thanh toán", null, null, null, null, null, null, "Nghỉ bù", "Tổng cộng", "Ghi chú"],
            Values(rows, 8));
        Assert.Equal<object?>([null, null, null, "Ngày thường", null, "Ngày nghỉ hằng tuần", null, "Ngày lễ, Tết", null, "Cộng", null, null, null], Values(rows, 9));
        Assert.Equal<object?>([null, null, null, "Ban ngày", "Ban đêm", "Ban ngày", "Ban đêm", "Ban ngày", "Ban đêm", null, null, null, null], Values(rows, 10));
        Assert.All(new[] { 8, 9, 10 }, r => Assert.All(RowAt(rows, r).Cells, c => Assert.Equal(Style.Header, c.Style)));
        Assert.All(new[] { 8, 9, 10 }, r => Assert.Equal(XlsxOvertimeSummaryWriter.LastColumn + 1, RowAt(rows, r).Cells.Count));
        Assert.Equal(
            ["A8:A10", "B8:B10", "C8:C10", "D8:J8", "K8:K10", "L8:L10", "M8:M10", "D9:E9", "F9:G9", "H9:I9", "J9:J10"],
            MergesFrom(merges, 8, 10));

        // Mỗi người một dòng: số thứ tự và giờ là số, giờ trống để trống, cột Tổng cộng in đậm.
        Assert.Equal<object?>([1, "Điều dưỡng A (giả lập)", "Điều dưỡng", 2.75m, null, null, null, null, null, 2.75m, null, 2.75m, null], Values(rows, 11));
        Assert.Equal<object?>([2, "Bác sĩ B (giả lập)", "Bác sĩ", 1.5m, 0.5m, 4m, null, null, null, 6m, 3m, 9m, "Vượt 40 giờ/kỳ"], Values(rows, 12));
        Assert.Equal<Style>(
            [Style.Number, Style.Text, Style.Text, Style.Hours, Style.Hours, Style.Hours, Style.Hours, Style.Hours, Style.Hours, Style.Hours, Style.Hours, Style.HoursBold, Style.RowNote],
            RowAt(rows, 12).Cells.Select(c => c.Style));
        Assert.Empty(MergesFrom(merges, 11, 12));

        // Dòng cộng: "Cộng" gộp ba cột đầu.
        Assert.Equal<object?>(["Cộng", null, null, 4.25m, 0.5m, 4m, null, null, null, 8.75m, 3m, 11.75m, null], Values(rows, 13));
        Assert.Equal((Style.TotalLabel, Style.TotalHours, Style.TotalBlank), (StyleAt(rows, 13, 0), StyleAt(rows, 13, 3), StyleAt(rows, 13, 12)));
        Assert.Equal(["A13:C13"], MergesFrom(merges, 13, 14));

        // Ghi chú cách tính sau một dòng trống, mỗi ghi chú gộp cả bề ngang.
        Assert.Equal(("Giờ làm thêm tính theo điểm danh (giả lập).", Style.Note), (Text(rows, 15, 0), StyleAt(rows, 15, 0)));
        Assert.Equal("Mức cảnh báo: 4 giờ mỗi ngày thường (giả lập).", Text(rows, 16, 0));
        Assert.Equal(["A15:M15", "A16:M16"], MergesFrom(merges, 15, 17));

        // Chỗ ký: bốn chức danh chia đều bề ngang, dòng "(Ký, ghi rõ họ tên)", dòng trống cao để ký.
        Assert.Equal<object?>(
            ["NGƯỜI LẬP", null, "TRƯỞNG KHOA/PHÒNG", null, null, null, "PHÒNG TỔ CHỨC CÁN BỘ", null, null, null, "GIÁM ĐỐC", null, null],
            Values(rows, 18));
        Assert.All(RowAt(rows, 19).Cells, c => Assert.Equal(("(Ký, ghi rõ họ tên)", Style.SignHint), (c.Value as string, c.Style)));
        Assert.Equal([0, 2, 6, 10], RowAt(rows, 19).Cells.Select(c => c.Column));
        Assert.Equal(XlsxOvertimeSummaryWriter.SignatureSpace, RowAt(rows, 20).Height);
        Assert.Equal(20, rows.Max(r => r.Number));
        Assert.Equal(
            ["A18:B18", "A19:B19", "C18:F18", "C19:F19", "G18:J18", "G19:J19", "K18:M18", "K19:M19"],
            MergesFrom(merges, 18, 20));

        // Không ô gộp nào chồng lên nhau (Excel báo file hỏng).
        var cells = merges.SelectMany(Cells).ToList();
        Assert.Equal(cells.Count, cells.Distinct().Count());
    }

    [Fact]
    public void Layout_NoRows_SaysNoApprovedOvertime_TotalsFollow_NoStatusWhenFinal()
    {
        var (rows, merges) = XlsxOvertimeSummaryWriter.Layout(Summary(rows: [], status: null));

        Assert.Empty(RowAt(rows, 6).Cells);
        Assert.Equal(("Chưa có đề nghị làm thêm giờ được duyệt trong kỳ.", Style.Empty), (Text(rows, 11, 0), StyleAt(rows, 11, 0)));
        Assert.Equal(XlsxOvertimeSummaryWriter.LastColumn + 1, RowAt(rows, 11).Cells.Count);
        Assert.Equal(["A11:M11", "A12:C12"], MergesFrom(merges, 11, 12));
        Assert.Equal("Cộng", Text(rows, 12, 0));
    }

    [Fact]
    public void Layout_LongNoteOrName_RaisesRowHeight_ShortHourListLeavesEmptyCells()
    {
        var note = string.Join("; ", Enumerable.Repeat("Vượt 4 giờ ngày 01/12", 8));
        var (rows, _) = XlsxOvertimeSummaryWriter.Layout(Summary(rows:
        [
            new("1", "Hộ lý C (giả lập)", null, [1m], null),
            new("2", "Điều dưỡng D (giả lập)", "Điều dưỡng", [1m], note),
        ]));

        Assert.Equal<object?>([1, "Hộ lý C (giả lập)", null, 1m, null, null, null, null, null, null, null, null, null], Values(rows, 11));
        Assert.Equal(18, RowAt(rows, 11).Height);
        Assert.True(RowAt(rows, 12).Height > 40, $"Dòng ghi chú dài chỉ cao {RowAt(rows, 12).Height}.");
    }

    [Fact]
    public void SignerGroups_ContiguousNearlyEqualWidths_CoverAllColumns()
    {
        Assert.Equal([(0, 12)], XlsxOvertimeSummaryWriter.SignerGroups(1));
        Assert.Equal([(0, 5), (6, 12)], XlsxOvertimeSummaryWriter.SignerGroups(2));
        Assert.Equal([(0, 1), (2, 5), (6, 9), (10, 12)], XlsxOvertimeSummaryWriter.SignerGroups(4));
        for (var count = 1; count <= XlsxOvertimeSummaryWriter.LastColumn + 1; count++)
        {
            var groups = XlsxOvertimeSummaryWriter.SignerGroups(count);
            Assert.Equal(count, groups.Count);
            Assert.Equal(0, groups[0].First);
            Assert.Equal(XlsxOvertimeSummaryWriter.LastColumn, groups[^1].Last);
            Assert.All(groups, g => Assert.True(g.Last >= g.First));
            Assert.All(groups.Zip(groups.Skip(1)), pair => Assert.Equal(pair.First.Last + 1, pair.Second.First));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => XlsxOvertimeSummaryWriter.SignerGroups(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => XlsxOvertimeSummaryWriter.SignerGroups(XlsxOvertimeSummaryWriter.LastColumn + 2));
    }

    [Fact]
    public void Write_OneLandscapeSheet_PrintTitlesRepeatHeader_NumbersAsNumbers_FooterWithPrintedTextAndPages()
    {
        var bytes = new XlsxOvertimeSummaryWriter().Write(Summary());

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var workbook = XDocument.Load(zip.GetEntry("xl/workbook.xml")!.Open());
        Assert.Equal(["Tổng hợp làm thêm giờ"], workbook.Descendants(Main + "sheet").Select(s => (string)s.Attribute("name")!));
        Assert.Equal(["'Tổng hợp làm thêm giờ'!$8:$10"], workbook.Descendants(Main + "definedName").Select(d => d.Value));

        var sheet = XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        Assert.Equal("0", (string)sheet.Descendants(Main + "sheetView").Single().Attribute("showGridLines")!);
        var setup = sheet.Descendants(Main + "pageSetup").Single();
        Assert.Equal(("9", "landscape", "1", "0"), ((string)setup.Attribute("paperSize")!, (string)setup.Attribute("orientation")!, (string)setup.Attribute("fitToWidth")!, (string)setup.Attribute("fitToHeight")!));
        Assert.Equal("&LIn lúc 09:00 03/12/2026 · Người chấm công (giả lập)&RTrang &P/&N", sheet.Descendants(Main + "oddFooter").Single().Value);
        XElement Cell(string reference) => sheet.Descendants(Main + "c").Single(c => (string)c.Attribute("r")! == reference);
        Assert.Equal(("2.75", (string?)null), (Cell("D11").Value, (string?)Cell("D11").Attribute("t")));
        Assert.Equal(("1", (string?)null), (Cell("A11").Value, (string?)Cell("A11").Attribute("t")));
        Assert.Equal(("Điều dưỡng A (giả lập)", (string?)"inlineStr"), (Cell("B11").Value, (string?)Cell("B11").Attribute("t")));
        Assert.Empty(Cell("E11").Elements());
        Assert.Equal(
            XlsxOvertimeSummaryWriter.Layout(Summary()).Merges,
            sheet.Descendants(Main + "mergeCell").Select(m => (string)m.Attribute("ref")!));
        Assert.Equal(
            sheet.Descendants(Main + "mergeCell").Count().ToString(CultureInfo.InvariantCulture),
            (string)sheet.Descendants(Main + "mergeCells").Single().Attribute("count")!);

        // Kiểu ô: số kiểu khai báo đúng bằng số kiểu dùng; phông Times New Roman; nền tiêu đề như bản PDF.
        var styles = XDocument.Load(zip.GetEntry("xl/styles.xml")!.Open());
        foreach (var name in new[] { "fonts", "fills", "borders", "cellXfs" })
        {
            var element = styles.Descendants(Main + name).Single();
            Assert.Equal(element.Elements().Count().ToString(CultureInfo.InvariantCulture), (string)element.Attribute("count")!);
        }

        Assert.Equal(Enum.GetValues<Style>().Length, styles.Descendants(Main + "cellXfs").Single().Elements().Count());
        Assert.All(styles.Descendants(Main + "name"), n => Assert.Equal("Times New Roman", (string)n.Attribute("val")!));
        Assert.Contains(styles.Descendants(Main + "fgColor"), c => (string?)c.Attribute("rgb") == "FFEEF2F2");
        Assert.Contains("/xl/worksheets/sheet1.xml", new StreamReader(zip.GetEntry("[Content_Types].xml")!.Open()).ReadToEnd(), StringComparison.Ordinal);

        // Đọc lại bằng bộ đọc Excel của phần mềm: giờ là số.
        var read = new XlsxTableReader().ReadXlsx(bytes, null, 100);
        var nurse = read.Rows.Single(r => Equals(r.Cells.ElementAtOrDefault(1), "Điều dưỡng A (giả lập)"));
        Assert.Equal<object?>([1d, 2.75d, 2.75d], new[] { nurse.Cells[0], nurse.Cells[3], nurse.Cells[11] });

        // Xem bằng mắt khi cần: đặt biến môi trường CONSENT_PDF_OUT là thư mục đích.
        if (Environment.GetEnvironmentVariable("CONSENT_PDF_OUT") is { Length: > 0 } output)
        {
            File.WriteAllBytes(Path.Combine(output, "lam-them-gio.xlsx"), bytes);
            var many = Enumerable.Range(1, 90)
                .Select(i => new OvertimeSummaryDocumentRow(
                    i.ToString(CultureInfo.InvariantCulture), $"Nhân viên {i} (giả lập)", "Điều dưỡng",
                    [10.25m, 2m, 8m, 1.5m, null, null, 21.75m, 4m, 25.75m], i % 5 == 0 ? "Vượt 40 giờ/kỳ; vượt 4 giờ ngày 01/12" : null))
                .ToList();
            File.WriteAllBytes(Path.Combine(output, "lam-them-gio-nhieu-trang.xlsx"), new XlsxOvertimeSummaryWriter().Write(Summary(many)));
        }
    }

    [Fact]
    public void Write_TextThatLooksLikeAFormula_StaysText()
    {
        var bytes = new XlsxOvertimeSummaryWriter().Write(Summary(rows: [new("1", "=HYPERLINK(\"http://x\")", "+1", [1m], "@SUM(A1)")]));

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var sheet = XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        Assert.Empty(sheet.Descendants(Main + "f"));
        foreach (var reference in new[] { "B11", "C11", "M11" })
        {
            Assert.Equal("inlineStr", (string?)sheet.Descendants(Main + "c").Single(c => (string)c.Attribute("r")! == reference).Attribute("t"));
        }
    }

    [Theory]
    [InlineData("In lúc 09:00 · A & B (giả lập)", "&LIn lúc 09:00 · A && B (giả lập)&RTrang &P/&N")]
    [InlineData("", "&L&RTrang &P/&N")]
    public void Footer_EscapesAmpersand(string printed, string expected) =>
        Assert.Equal(expected, XlsxOvertimeSummaryWriter.Footer(printed));

    [Fact]
    public void Footer_LongPrintedText_IsCutToFitExcelLimit() =>
        Assert.True(XlsxOvertimeSummaryWriter.Footer(new string('x', 400)).Length <= 255);

    /// <summary>Các ô của vùng gộp "A8:C10".</summary>
    private static IEnumerable<string> Cells(string range)
    {
        var parts = range.Split(':');
        var (fromColumn, fromRow) = Split(parts[0]);
        var (toColumn, toRow) = Split(parts[1]);
        for (var row = fromRow; row <= toRow; row++)
        {
            for (var column = fromColumn; column <= toColumn; column++)
            {
                yield return $"{column}:{row}";
            }
        }

        static (char Column, int Row) Split(string cell) => (cell[0], int.Parse(cell[1..], CultureInfo.InvariantCulture));
    }
}
