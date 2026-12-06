using System.IO.Compression;
using System.Xml.Linq;
using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Infrastructure.Exports;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;
using Style = Consent.Infrastructure.Exports.XlsxAttendanceWorkbookWriter.Style;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// File Excel và PDF bảng thu nhập tăng thêm (quyết định 81e): mỗi trang TH1, TH2 một trang tính A4 dọc, vùng in B–I, hai cột mã ẩn, cột J
/// ghi Mã TCKT; mỗi nhóm có dòng tên nhóm, dòng tiêu đề, số thứ tự đánh lại từ 1; mức hưởng và số ngày ghi dạng số; dòng tổng hợp; chỗ ký
/// Người lập, Phòng TCCB, Giám đốc; chữ đỏ khi chưa chốt. File bảng chấm công toàn viện thêm hai trang tính này. Dữ liệu giả lập.
/// </summary>
public sealed class BonusWorkbookWriterTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static BonusDocument Document(string? status = null, bool emptySecondPage = false) => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        null,
        2027,
        3,
        new DateOnly(2027, 2, 21),
        new DateOnly(2027, 3, 20),
        status,
        [
            new(
                BonusPage.Th1,
                "TH1",
                "BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG 03/2027 (TH1)",
                [
                    new("Khối lâm sàng (giả lập)",
                    [
                        new(1, "Điều dưỡng A (giả lập)", "Khoa Nội (giả lập)", "NV-101", "TC-101", 1m, 1.5m, "Nghỉ không hưởng lương 1,5 ngày"),
                        new(2, "Bác sĩ B (giả lập)", "Khoa Nội (giả lập)", null, null, 0.7m, 0m, null),
                    ]),
                    new("Khối cận lâm sàng (giả lập)",
                    [
                        new(1, "Kỹ thuật viên C (giả lập)", "Khoa Xét nghiệm (giả lập)", "NV-103", "TC-103", 0.5m, 0m, "Nghỉ thai sản hưởng BHXH cả kỳ"),
                    ]),
                ],
                [new("Tổng số người", 3, Bold: true), new("Số người hưởng mức 100%", 1), new("Tổng số ngày không tính thu nhập tăng thêm", 1.5m)]),
            new(
                BonusPage.Th2,
                "TH2",
                "BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG 03/2027 (TH2)",
                emptySecondPage ? [] : [new("Nhân viên hợp đồng (giả lập)", [new(1, "Hộ lý D (giả lập)", "Khoa Nội (giả lập)", "NV-104", null, 1m, 0m, null)])],
                [new("Tổng số người", emptySecondPage ? 0 : 1, Bold: true)]),
        ],
        ["Ghi chú một (giả lập).", "Ghi chú hai (giả lập)."],
        ["NGƯỜI LẬP", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"],
        "In lúc 09:00 06/12/2026 · Phòng TCCB (giả lập)");

    private static object? Value(XlsxAttendanceWorkbookWriter.SheetModel sheet, int row, int column) => sheet.Get(row, column)?.Value;

    private static Style? StyleOf(XlsxAttendanceWorkbookWriter.SheetModel sheet, int row, int column) => sheet.Get(row, column)?.Style;

    private static XDocument Part(ZipArchive zip, string name)
    {
        using var stream = zip.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }

    [Fact]
    public void Layout_FirstPage_HeadGroupsRowsSummaryNotesAndSignatures()
    {
        var document = Document();
        var (sheet, last) = XlsxBonusWorkbookWriter.Layout(document, document.Pages[0]);

        Assert.Equal(("BỆNH VIỆN GIẢ LẬP", Style.BonusUnit), (Value(sheet, 1, 1), StyleOf(sheet, 1, 1)));
        Assert.Equal("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", Value(sheet, 1, 6));
        Assert.Equal(("PHÒNG TỔ CHỨC CÁN BỘ", "Độc lập - Tự do - Hạnh phúc"), (Value(sheet, 2, 1), Value(sheet, 2, 6)));
        Assert.Equal(("BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG 03/2027 (TH1)", Style.BonusTitle), (Value(sheet, 4, 1), StyleOf(sheet, 4, 1)));
        Assert.Equal("Kỳ chấm công từ ngày 21/02/2027 đến ngày 20/03/2027", Value(sheet, 5, 1));
        Assert.Null(sheet.Get(6, 1));
        foreach (var range in new[] { "B1:F1", "G1:I1", "B2:F2", "G2:I2", "B4:I4", "B5:I5", "B8:I8", "B12:I12" })
        {
            Assert.Contains(range, sheet.Merges);
        }

        // Nhóm 1: dòng 8 tên nhóm, dòng 9 tiêu đề, dòng 10–11 người; nhóm 2: dòng 12, 13, 14 (số thứ tự lại từ 1).
        Assert.Equal(("Khối lâm sàng (giả lập)", Style.BonusGroup), (Value(sheet, 8, 1), StyleOf(sheet, 8, 1)));
        Assert.Equal(
            ["STT", "Mã nhân viên", "Mã nhân viên", "HỌ VÀ TÊN", "KHOA/PHÒNG", "MỨC HƯỞNG", "SỐ NGÀY KHÔNG TÍNH TNTT", "GHI CHÚ", "Mã TCKT"],
            Enumerable.Range(1, 9).Select(c => Value(sheet, 9, c)));
        Assert.Equal(Style.BonusHeader, StyleOf(sheet, 9, 8));
        Assert.Equal(Style.BonusHeaderPlain, StyleOf(sheet, 9, 9));
        Assert.Equal(
            [1, "NV-101", "NV-101", "Điều dưỡng A (giả lập)", "Khoa Nội (giả lập)", 1m, 1.5m, "Nghỉ không hưởng lương 1,5 ngày", "TC-101"],
            Enumerable.Range(1, 9).Select(c => Value(sheet, 10, c)));
        Assert.Equal(
            [Style.BonusStt, Style.BonusText, Style.BonusText, Style.BonusText, Style.BonusCenter, Style.BonusRate, Style.BonusDays, Style.BonusText, Style.BonusPlain],
            Enumerable.Range(1, 9).Select(c => StyleOf(sheet, 10, c)!.Value));
        Assert.Equal([2, null, null, "Bác sĩ B (giả lập)", "Khoa Nội (giả lập)", 0.7m, 0m, null, null], Enumerable.Range(1, 9).Select(c => Value(sheet, 11, c)));
        Assert.Equal("Khối cận lâm sàng (giả lập)", Value(sheet, 12, 1));
        Assert.Equal("STT", Value(sheet, 13, 1));
        Assert.Equal((1, "Kỹ thuật viên C (giả lập)", 0.5m), (Value(sheet, 14, 1), Value(sheet, 14, 4), Value(sheet, 14, 6)));

        // Dòng 15 trống; tổng hợp 16–18: nội dung gộp B–G, số ở H.
        Assert.Null(sheet.Get(15, 1));
        Assert.Equal(("Tổng số người", 3m, Style.BonusSummaryValueBold), (Value(sheet, 16, 1), Value(sheet, 16, 7), StyleOf(sheet, 16, 7)));
        Assert.Equal(("Số người hưởng mức 100%", 1m, Style.BonusSummaryValue), (Value(sheet, 17, 1), Value(sheet, 17, 7), StyleOf(sheet, 17, 7)));
        Assert.Equal(1.5m, Value(sheet, 18, 7));
        Assert.Contains("B16:G16", sheet.Merges);

        // Ghi chú 20–21; ngày tháng 23 ở cột I; chức danh ký 24, gợi ý 25, chỗ ký 26.
        Assert.Equal(("Ghi chú một (giả lập).", "Ghi chú hai (giả lập)."), (Value(sheet, 20, 1), Value(sheet, 21, 1)));
        Assert.Equal(("Ngày ...... tháng ...... năm ............", Style.BonusDate), (Value(sheet, 23, 8), StyleOf(sheet, 23, 8)));
        Assert.Equal(("NGƯỜI LẬP", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"), (Value(sheet, 24, 1), Value(sheet, 24, 5), Value(sheet, 24, 8)));
        Assert.Equal(("(Ký, ghi rõ họ tên)", Style.SignNote), (Value(sheet, 25, 5), StyleOf(sheet, 25, 5)));
        Assert.Contains("B24:E24", sheet.Merges);
        Assert.Contains("F24:H24", sheet.Merges);
        Assert.Equal(XlsxBonusWorkbookWriter.SignatureSpace, sheet.Heights[26]);
        Assert.Equal(26, last);

        Assert.Equal([2, 3], sheet.HiddenColumns.Order());
        Assert.True(sheet.HideGridLines);
        Assert.Equal("&LIn lúc 09:00 06/12/2026 · Phòng TCCB (giả lập)&RTrang &P/&N", sheet.Footer);
    }

    [Fact]
    public void Layout_DraftShowsRedStatus_EmptyPageSaysSo_LongTextMakesRowTaller()
    {
        var document = Document("BẢN CHƯA CHỐT (giả lập).", emptySecondPage: true);
        var (first, _) = XlsxBonusWorkbookWriter.Layout(document, document.Pages[0]);
        Assert.Equal(("BẢN CHƯA CHỐT (giả lập).", Style.BonusStatus), (Value(first, 6, 1), StyleOf(first, 6, 1)));
        Assert.Contains("B6:I6", first.Merges);

        var (second, last) = XlsxBonusWorkbookWriter.Layout(document, document.Pages[1]);
        Assert.Equal(("Tháng này không có người thuộc trang này.", Style.BonusEmpty), (Value(second, 8, 1), StyleOf(second, 8, 1)));
        Assert.Equal(("Tổng số người", 0m), (Value(second, 10, 1), Value(second, 10, 7)));
        Assert.Equal(18, last);

        // Dòng thường cao 19,9; ghi chú 80 ký tự trong cột rộng 36 thành 3 dòng: 15 × 3 + 4.
        Assert.Equal(19.9, first.Heights[11]);
        var page = document.Pages[0] with
        {
            Groups = [new("Nhóm (giả lập)", [new(1, "A (giả lập)", "Khoa (giả lập)", null, null, 1m, 0m, new string('x', 80))])],
        };
        Assert.Equal(49, XlsxBonusWorkbookWriter.Layout(document, page).Sheet.Heights[10]);
    }

    [Theory]
    [InlineData(1, "8-8")]
    [InlineData(2, "1-5|6-8")]
    [InlineData(3, "1-4|5-7|8-8")]
    [InlineData(4, "1-4|5-5|6-7|8-8")]
    public void SignerColumns_SplitPrintedColumns(int count, string expected) =>
        Assert.Equal(expected, string.Join('|', XlsxBonusWorkbookWriter.SignerColumns(count).Select(g => $"{g.First}-{g.Last}")));

    [Fact]
    public void Write_TwoPortraitSheets_PrintAreaHiddenColumnsNumberFormats()
    {
        var bytes = new XlsxBonusWorkbookWriter().Write(Document());
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);

        var workbook = Part(zip, "xl/workbook.xml");
        Assert.Equal(["TH1", "TH2"], workbook.Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value));
        Assert.Equal(
            ["_xlnm.Print_Area|0|'TH1'!$B$1:$I$26", "_xlnm.Print_Area|1|'TH2'!$B$1:$I$20"],
            workbook.Descendants(Main + "definedName").Select(d => $"{d.Attribute("name")!.Value}|{d.Attribute("localSheetId")!.Value}|{d.Value}"));
        Assert.Equal(
            ["xl/worksheets/sheet1.xml", "xl/worksheets/sheet2.xml"],
            zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("xl/worksheets/", StringComparison.Ordinal)));
        Assert.Equal(3, Part(zip, "xl/_rels/workbook.xml.rels").Root!.Elements().Count());

        var sheet = Part(zip, "xl/worksheets/sheet1.xml");
        Assert.Equal("0", sheet.Descendants(Main + "sheetView").Single().Attribute("showGridLines")!.Value);
        Assert.Equal(["3", "4"], sheet.Descendants(Main + "col").Where(c => c.Attribute("hidden")?.Value == "1").Select(c => c.Attribute("min")!.Value));
        var setup = sheet.Descendants(Main + "pageSetup").Single();
        Assert.Equal(("9", "portrait", "1", "0"), (setup.Attribute("paperSize")!.Value, setup.Attribute("orientation")!.Value, setup.Attribute("fitToWidth")!.Value, setup.Attribute("fitToHeight")!.Value));
        Assert.Equal("0.39", sheet.Descendants(Main + "pageMargins").Single().Attribute("left")!.Value);
        Assert.Contains("Trang &P/&N", sheet.Descendants(Main + "oddFooter").Single().Value, StringComparison.Ordinal);
        XElement CellAt(string reference) => sheet.Descendants(Main + "c").Single(c => c.Attribute("r")!.Value == reference);
        Assert.Equal(("0.7", ((int)Style.BonusRate).ToString(System.Globalization.CultureInfo.InvariantCulture)), (CellAt("G11").Element(Main + "v")!.Value, CellAt("G11").Attribute("s")!.Value));
        Assert.Equal("1.5", CellAt("H10").Element(Main + "v")!.Value);
        Assert.Equal("inlineStr", CellAt("E10").Attribute("t")!.Value);

        // Bảng kiểu ô: mỗi kiểu của enum có một dòng; mức hưởng dùng định dạng phần trăm có sẵn (9), số ngày dùng định dạng 165 của mẫu.
        var styles = Part(zip, "xl/styles.xml");
        var xfs = styles.Root!.Element(Main + "cellXfs")!.Elements(Main + "xf").ToList();
        Assert.Equal(Enum.GetValues<Style>().Length, xfs.Count);
        Assert.Equal(xfs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), styles.Root.Element(Main + "cellXfs")!.Attribute("count")!.Value);
        Assert.Equal("9", xfs[(int)Style.BonusRate].Attribute("numFmtId")!.Value);
        Assert.Equal("165", xfs[(int)Style.BonusDays].Attribute("numFmtId")!.Value);
        Assert.Equal(
            XlsxAttendanceWorkbookWriter.BonusDaysFormat,
            styles.Descendants(Main + "numFmt").Single(f => f.Attribute("numFmtId")!.Value == "165").Attribute("formatCode")!.Value);
        var fonts = styles.Root.Element(Main + "fonts")!.Elements(Main + "font").ToList();
        Assert.All(xfs, xf => Assert.InRange(int.Parse(xf.Attribute("fontId")!.Value, System.Globalization.CultureInfo.InvariantCulture), 0, fonts.Count - 1));
        var statusFont = fonts[int.Parse(xfs[(int)Style.BonusStatus].Attribute("fontId")!.Value, System.Globalization.CultureInfo.InvariantCulture)];
        Assert.Equal("FFB42318", statusFont.Element(Main + "color")!.Attribute("rgb")!.Value);
    }

    [Fact]
    public void Write_NoPage_Throws() =>
        Assert.Throws<ArgumentException>(() => new XlsxBonusWorkbookWriter().Write(Document() with { Pages = [] }));

    [Fact]
    public void AttendanceWorkbook_WithLockedBonus_AppendsTh1Th2AfterSymbolSheet()
    {
        var symbols = AttendanceSymbol.CreateDefaults(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));
        var catalog = new AttendanceSymbolCatalog(symbols);
        var days = AttendanceCalendar.Days(new DateOnly(2027, 2, 21), new DateOnly(2027, 3, 20))
            .Select(d => new AttendanceDayDto(d, AttendanceDayKind.Weekday)).ToList();
        var cells = days.SelectMany(_ => new string?[] { "X", "X" }).ToArray();
        AttendanceWorkbookBlock Block(string name) =>
            new(name, AttendanceSheetStatus.Approved, days, [new AttendanceWorkbookRow("Điều dưỡng A (giả lập)", cells, catalog.Totals(cells))]);
        var workbook = new AttendanceWorkbook(
            "Bệnh viện Giả Lập",
            2027,
            3,
            [Block("Khoa Nội (giả lập)")],
            [.. symbols.Select(s => new AttendanceWorkbookSymbol(s.Code, s.Name, s.Category, s.Hazard, s.IsActive))]);
        var writer = new XlsxAttendanceWorkbookWriter();

        using (var plain = new ZipArchive(new MemoryStream(writer.Write(workbook)), ZipArchiveMode.Read))
        {
            Assert.Equal(["Bảng chấm công", "Ký hiệu"], Part(plain, "xl/workbook.xml").Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value));
        }

        using var zip = new ZipArchive(new MemoryStream(writer.Write(workbook with { Bonus = Document() })), ZipArchiveMode.Read);
        var book = Part(zip, "xl/workbook.xml");
        Assert.Equal(["Bảng chấm công", "Ký hiệu", "TH1", "TH2"], book.Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value));
        Assert.Equal(
            ["_xlnm.Print_Titles|0", "_xlnm.Print_Area|2", "_xlnm.Print_Area|3"],
            book.Descendants(Main + "definedName").Select(d => $"{d.Attribute("name")!.Value}|{d.Attribute("localSheetId")!.Value}"));
        Assert.Equal(5, Part(zip, "xl/_rels/workbook.xml.rels").Root!.Elements().Count());
        Assert.Equal(4, Part(zip, "[Content_Types].xml").Root!.Elements().Count(e => e.Attribute("PartName")?.Value.StartsWith("/xl/worksheets/", StringComparison.Ordinal) == true));
        Assert.Equal("landscape", Part(zip, "xl/worksheets/sheet1.xml").Descendants(Main + "pageSetup").Single().Attribute("orientation")!.Value);
        Assert.Equal("portrait", Part(zip, "xl/worksheets/sheet4.xml").Descendants(Main + "pageSetup").Single().Attribute("orientation")!.Value);
        Assert.Contains(Part(zip, "xl/worksheets/sheet4.xml").Descendants(Main + "t"), t => t.Value == "Hộ lý D (giả lập)");
    }

    // ----- PDF -----

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            _ => string.Empty,
        }));

    private static string CellText(Mdom.Tables.Cell cell) =>
        string.Join('\n', cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements))).TrimEnd('\n');

    private static string[] RowText(Mdom.Tables.Table table, int row) =>
        [.. Enumerable.Range(0, table.Columns.Count).Select(c => CellText(table.Rows[row].Cells[c]))];

    [Fact]
    public void Pdf_Build_OneSectionPerPage_GroupTablesSummarySignatures()
    {
        var pdf = MigraDocBonusPdfRenderer.Build(Document("BẢN CHƯA CHỐT (giả lập)."));

        Assert.Equal(2, pdf.Sections.Count);
        Assert.Equal(185, MigraDocBonusPdfRenderer.ColumnsMm.Sum());
        var section = pdf.Sections[0];
        Assert.Equal(Mdom.Orientation.Portrait, section.PageSetup.Orientation);
        var body = section.Elements.Cast<Mdom.DocumentObject>().ToList();
        var paragraphs = body.OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)).ToList();
        Assert.Contains("BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG 03/2027 (TH1)\nKỳ chấm công từ ngày 21/02/2027 đến ngày 20/03/2027", paragraphs);
        var status = body.OfType<Mdom.Paragraph>().Single(p => TextOf(p.Elements) == "BẢN CHƯA CHỐT (giả lập).");
        Assert.Equal(new Mdom.Color(0xB4, 0x23, 0x18), status.Format.Font.Color);
        Assert.Contains("Ngày ...... tháng ...... năm ............", paragraphs);

        // Bảng: đầu trang, hai nhóm, tổng hợp, chỗ ký.
        var tables = body.OfType<Mdom.Tables.Table>().ToList();
        Assert.Equal(5, tables.Count);
        Assert.Contains("SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP", RowText(tables[0], 0));
        Assert.Equal("Khối lâm sàng (giả lập)", RowText(tables[1], 0)[0]);
        Assert.True(tables[1].Rows[0].HeadingFormat && tables[1].Rows[1].HeadingFormat);
        Assert.Equal(MigraDocBonusPdfRenderer.Headers, RowText(tables[1], 1));
        Assert.Equal(["1", "Điều dưỡng A (giả lập)", "Khoa Nội (giả lập)", "100%", "1,5", "Nghỉ không hưởng lương 1,5 ngày"], RowText(tables[1], 2));
        Assert.Equal(["2", "Bác sĩ B (giả lập)", "Khoa Nội (giả lập)", "70%", "-", string.Empty], RowText(tables[1], 3));
        Assert.Equal(["1", "Kỹ thuật viên C (giả lập)", "Khoa Xét nghiệm (giả lập)", "50%", "-", "Nghỉ thai sản hưởng BHXH cả kỳ"], RowText(tables[2], 2));
        Assert.Equal([["Tổng số người", "3"], ["Số người hưởng mức 100%", "1"], ["Tổng số ngày không tính thu nhập tăng thêm", "1,5"]], Enumerable.Range(0, 3).Select(r => RowText(tables[3], r)));
        Assert.Equal(
            ["NGƯỜI LẬP\n(Ký, ghi rõ họ tên)", "PHÒNG TỔ CHỨC CÁN BỘ\n(Ký, ghi rõ họ tên)", "GIÁM ĐỐC\n(Ký, ghi rõ họ tên)"],
            RowText(tables[4], 0));

        var empty = MigraDocBonusPdfRenderer.Build(Document(emptySecondPage: true)).Sections[1].Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>();
        Assert.Contains(empty, p => TextOf(p.Elements) == "Tháng này không có người thuộc trang này.");
    }

    [Fact]
    public void Pdf_Render_ProducesPdf()
    {
        var bytes = new MigraDocBonusPdfRenderer().Render(Document());
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
        Assert.True(bytes.Length > 5000);
    }
}
