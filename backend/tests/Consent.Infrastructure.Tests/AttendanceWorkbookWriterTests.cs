using System.IO.Compression;
using System.Xml.Linq;
using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Infrastructure.Exports;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// File Excel bảng chấm công (quyết định 81a): khối mỗi khoa/phòng ở đúng vị trí như trang Link của mẫu Phòng TCCB (tháng B4, năm B5,
/// tiêu đề C5, ngày từ cột C, nhân viên từ dòng 10, cột tổng BK..BX khi kỳ 30 ngày) với công thức COUNTIF theo nhóm ký hiệu của danh mục và
/// giá trị tính sẵn; nhiều khoa xếp liên tiếp, mỗi khoa sang trang in mới; trang Ký hiệu. Dữ liệu giả lập.
/// </summary>
public sealed class AttendanceWorkbookWriterTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static readonly IReadOnlyList<AttendanceSymbol> Symbols = AttendanceSymbol.CreateDefaults(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));

    private static readonly AttendanceSymbolCatalog Catalog = new(Symbols);

    private static readonly IReadOnlyList<AttendanceWorkbookSymbol> WorkbookSymbols =
        [.. Symbols.Select(s => new AttendanceWorkbookSymbol(s.Code, s.Name, s.Category, s.Hazard, s.IsActive))];

    /// <summary>Ngày của kỳ; thứ Bảy, Chủ nhật là cuối tuần.</summary>
    private static List<AttendanceDayDto> Days(DateOnly from, DateOnly to) =>
        [.. AttendanceCalendar.Days(from, to).Select(d => new AttendanceDayDto(
            d, d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? AttendanceDayKind.Weekend : AttendanceDayKind.Weekday))];

    /// <summary>Ô mặc định (X ngày thường, trống cuối tuần) và các ô thay theo chỉ số nửa ngày.</summary>
    private static AttendanceWorkbookRow Row(string name, IReadOnlyList<AttendanceDayDto> days, params (int Half, string Code)[] marks)
    {
        var cells = days.SelectMany(d => d.Kind == AttendanceDayKind.Weekday ? new string?[] { "X", "X" } : [null, null]).ToArray();
        foreach (var (half, code) in marks)
        {
            cells[half] = code;
        }

        return new AttendanceWorkbookRow(name, cells, Catalog.Totals(cells));
    }

    private static AttendanceWorkbookBlock Block(string department, IReadOnlyList<AttendanceDayDto> days, params AttendanceWorkbookRow[] rows) =>
        new(department, AttendanceSheetStatus.Approved, days, rows);

    private static AttendanceWorkbook Workbook(params AttendanceWorkbookBlock[] blocks) =>
        new("Bệnh viện Đa khoa (giả lập)", 2026, 10, blocks, WorkbookSymbols);

    private static object? Value(XlsxAttendanceWorkbookWriter.SheetModel sheet, string reference)
    {
        var (row, column) = Parse(reference);
        return sheet.Get(row, column)?.Value;
    }

    private static XlsxAttendanceWorkbookWriter.Style? StyleOf(XlsxAttendanceWorkbookWriter.SheetModel sheet, string reference)
    {
        var (row, column) = Parse(reference);
        return sheet.Get(row, column)?.Style;
    }

    private static (int Row, int Column) Parse(string reference)
    {
        var letters = new string([.. reference.TakeWhile(char.IsLetter)]);
        var column = letters.Aggregate(0, (n, c) => (n * 26) + (c - 'A' + 1)) - 1;
        return (int.Parse(reference[letters.Length..], System.Globalization.CultureInfo.InvariantCulture), column);
    }

    [Fact]
    public void Layout_FirstBlockAtTemplatePositions_HeaderDaysTotalsStaffAndSignatures()
    {
        var days = Days(new DateOnly(2026, 9, 21), new DateOnly(2026, 10, 20));
        // Thứ Hai 21/09: sáng ĐH; thứ Ba 22/09: trực 24 giờ cả ngày; thứ Tư 23/09: nghỉ bù 12/24 cả ngày; Thứ Bảy 26/09: trực ca 1 sáng.
        var nurse = Row("Điều dưỡng A (giả lập)", days, (0, "ĐH"), (2, "T"), (3, "T"), (4, "B1"), (5, "B1"), (10, "N1"));
        var doctor = Row("Bác sĩ B (giả lập)", days, (6, "NKL"), (7, "O"));
        var (sheet, positions) = XlsxAttendanceWorkbookWriter.Layout(Workbook(Block("Khoa Nội (giả lập)", days, nurse, doctor)));

        Assert.Equal(new XlsxAttendanceWorkbookWriter.BlockPosition(2, 10, 62, 61), positions.Single());
        Assert.Equal("BỆNH VIỆN ĐA KHOA (GIẢ LẬP)", Value(sheet, "C2"));
        Assert.Equal("KHOA NỘI (GIẢ LẬP)", Value(sheet, "C3"));
        Assert.Equal(10, Value(sheet, "B4"));
        Assert.Equal("Kỳ chấm công: 21/09/2026 – 20/10/2026. Tình trạng: Phòng TCCB đã duyệt.", Value(sheet, "C4"));
        Assert.Equal(2026, Value(sheet, "B5"));
        Assert.Equal("BẢNG CHẤM CÔNG THÁNG 10 NĂM 2026", Value(sheet, "C5"));
        Assert.Equal(("Stt", "Họ tên"), (Value(sheet, "A6"), Value(sheet, "B6")));

        // Mỗi ngày hai cột: ngày (gộp), thứ (gộp), S/C, ngày từng cột; thứ Bảy 26/09 ở cột M, N tô nền.
        Assert.Equal((new DateOnly(2026, 9, 21), "T2", "S", "C", new DateOnly(2026, 9, 21)), (Value(sheet, "C6"), Value(sheet, "C7"), Value(sheet, "C8"), Value(sheet, "D8"), Value(sheet, "D9")));
        Assert.Equal((new DateOnly(2026, 9, 26), "T7", XlsxAttendanceWorkbookWriter.Style.DayDateOff), (Value(sheet, "M6"), Value(sheet, "M7"), StyleOf(sheet, "M6")));
        Assert.Equal(("CN", new DateOnly(2026, 10, 20)), (Value(sheet, "O7"), Value(sheet, "BJ9")));
        Assert.Equal(XlsxAttendanceWorkbookWriter.Style.DayDate, StyleOf(sheet, "C6"));

        // Cột tổng như mẫu.
        Assert.Equal("Tổng ngày công hưởng lương", Value(sheet, "BK5"));
        Assert.Equal("Ngày công hưởng lương", Value(sheet, "BL5"));
        Assert.Equal("Ngày công không hưởng lương, TNTT", Value(sheet, "BS5"));
        Assert.Equal(
            [
                "Ngày công hưởng lương thời gian", "Số ngày công trực 24/24", "Số ngày công trực ca 1,2", "Số ngày nghỉ bù, bù lễ (B) 24/24",
                "Nghỉ việc riêng hưởng nguyên lương (TN,C,Đg,T,...)", "Số ngày hội nghị, công tác, ngày lễ, ngày học tham gia công tác",
                "Số ngày đi học không làm việc", "Tổng ngày công nghỉ không lương", "Công nghỉ việc riêng không lương",
                "Công nghỉ việc hưởng BHXH (TS, DS, ỐM,C.ỐM, KT..), ĐT.covid",
            ],
            new[] { "BL6", "BM6", "BN6", "BO6", "BP6", "BQ6", "BR6", "BS6", "BT6", "BU6" }.Select(r => Value(sheet, r)));
        Assert.Equal(
            ["Tổng ngày công không tính TNTT", "Ngày công hưởng phụ cấp cơm, xăng xe", "Ngày công hưởng phụ cấp độc hại Hiện vật"],
            new[] { "BV5", "BW5", "BX5" }.Select(r => Value(sheet, r)));
        foreach (var range in new[]
                 {
                     "C2:BJ2", "C3:BJ3", "C4:BJ4", "C5:BJ5", "A6:A9", "B6:B9", "C6:D6", "C7:D7", "BI6:BJ6", "BK5:BK8", "BL5:BR5", "BS5:BU5",
                     "BL6:BL8", "BU6:BU8", "BV5:BV8", "BW5:BW8", "BX5:BX8",
                 })
        {
            Assert.Contains(range, sheet.Merges);
        }

        // Dòng nhân viên từ dòng 10: số thứ tự, họ tên, ký hiệu, cột tổng bằng công thức với giá trị tính sẵn.
        Assert.Equal((1, "Điều dưỡng A (giả lập)", "ĐH", "X", "T", "B1"), (Value(sheet, "A10"), Value(sheet, "B10"), Value(sheet, "C10"), Value(sheet, "D10"), Value(sheet, "E10"), Value(sheet, "G10")));
        Assert.Equal(("N1", XlsxAttendanceWorkbookWriter.Style.CodeOff), (Value(sheet, "M10"), StyleOf(sheet, "M10")));
        Assert.Null(Value(sheet, "N10"));
        Assert.Equal(2, Value(sheet, "A11"));

        var dutyShift = string.Join('+', new[] { "N", "N1", "N2", "Đ", "Đ1", "Đ2", "HC", "HC1", "T16" }.Select(c => $"COUNTIF($C10:$BJ10,\"{c}\")/2"));
        Assert.Equal(
            [
                new XlsxAttendanceWorkbookWriter.Formula("SUM(BL10:BR10)", 22.5m),
                new XlsxAttendanceWorkbookWriter.Formula("COUNTIF($C10:$BJ10,\"X\")/2+COUNTIF($C10:$BJ10,\"ĐH\")/2", 20m),
                new XlsxAttendanceWorkbookWriter.Formula("COUNTIF($C10:$BJ10,\"T\")/2+COUNTIF($C10:$BJ10,\"T1\")/2+COUNTIF($C10:$BJ10,\"T2\")/2", 1m),
                new XlsxAttendanceWorkbookWriter.Formula(dutyShift, 0.5m),
                new XlsxAttendanceWorkbookWriter.Formula("COUNTIF($C10:$BJ10,\"B\")/2+COUNTIF($C10:$BJ10,\"B1\")/2+COUNTIF($C10:$BJ10,\"BL\")/2", 1m),
            ],
            new[] { "BK10", "BL10", "BM10", "BN10", "BO10" }.Select(r => Value(sheet, r)));
        Assert.Equal(
            [
                new XlsxAttendanceWorkbookWriter.Formula("BT10+BU10", 0m),
                new XlsxAttendanceWorkbookWriter.Formula("COUNTIF($C10:$BJ10,\"NKL\")/2", 0m),
                new XlsxAttendanceWorkbookWriter.Formula("BR10+BS10", 0m),
                new XlsxAttendanceWorkbookWriter.Formula("IF(BK10<BS10,BK10,SUM(BL10:BO10))", 22.5m),
                new XlsxAttendanceWorkbookWriter.Formula("COUNTIF($C10:$BJ10,\"ĐH\")/2", 0.5m),
            ],
            new[] { "BS10", "BT10", "BV10", "BW10", "BX10" }.Select(r => Value(sheet, r)));
        Assert.Equal(XlsxAttendanceWorkbookWriter.Style.Total, StyleOf(sheet, "BK10"));

        // Bác sĩ: nửa ngày nghỉ không lương, nửa ngày ốm hưởng BHXH.
        Assert.Equal(
            [21m, 0.5m, 0.5m, 1m, 1m, 21m, 0m],
            new[] { "BK11", "BT11", "BU11", "BS11", "BV11", "BW11", "BX11" }.Select(r => ((XlsxAttendanceWorkbookWriter.Formula)Value(sheet, r)!).Value));
        Assert.Equal("IF(BK11<BS11,BK11,SUM(BL11:BO11))", ((XlsxAttendanceWorkbookWriter.Formula)Value(sheet, "BW11")!).Text);

        // Chỗ ký sau dòng nhân viên cuối và một dòng trống.
        Assert.Equal("Ngày ....... tháng ....... năm ............", Value(sheet, "AU13"));
        Assert.Equal(("NGƯỜI CHẤM CÔNG", "TRƯỞNG KHOA/PHÒNG"), (Value(sheet, "C14"), Value(sheet, "AU14")));
        Assert.Equal(("(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)"), (Value(sheet, "C15"), Value(sheet, "AU15")));
        Assert.Contains("C14:R14", sheet.Merges);
        Assert.Contains("AU14:BJ14", sheet.Merges);
        Assert.Empty(sheet.PageBreaks);
    }

    [Fact]
    public void Layout_31DayPeriod_TotalsStartAtBM_FormulasCountC_ToBL()
    {
        var days = Days(new DateOnly(2026, 12, 21), new DateOnly(2027, 1, 20));
        var workbook = new AttendanceWorkbook(
            "Bệnh viện (giả lập)", 2027, 1, [Block("Khoa Sản (giả lập)", days, Row("Hộ sinh C (giả lập)", days))], WorkbookSymbols);

        var (sheet, positions) = XlsxAttendanceWorkbookWriter.Layout(workbook);

        Assert.Equal(new XlsxAttendanceWorkbookWriter.BlockPosition(2, 10, 64, 63), positions.Single());
        Assert.Equal("BẢNG CHẤM CÔNG THÁNG 1 NĂM 2027", Value(sheet, "C5"));
        Assert.Equal((new DateOnly(2027, 1, 20), "Tổng ngày công hưởng lương"), (Value(sheet, "BK6"), Value(sheet, "BM5")));
        Assert.Contains("C5:BL5", sheet.Merges);
        var timeWork = (XlsxAttendanceWorkbookWriter.Formula)Value(sheet, "BN10")!;
        Assert.Equal("COUNTIF($C10:$BL10,\"X\")/2+COUNTIF($C10:$BL10,\"ĐH\")/2", timeWork.Text);
        Assert.Equal(23m, timeWork.Value); // 23 ngày thứ Hai–thứ Sáu từ 21/12/2026 đến 20/01/2027.
        Assert.Equal("SUM(BN10:BT10)", ((XlsxAttendanceWorkbookWriter.Formula)Value(sheet, "BM10")!).Text);
        Assert.Equal(2 + 62 + 14, sheet.Widths.Length);
    }

    [Fact]
    public void Layout_SeveralDepartments_BlocksOneAfterAnother_EachOnNewPage()
    {
        var days = Days(new DateOnly(2026, 9, 21), new DateOnly(2026, 10, 20));
        var workbook = Workbook(
            Block("Khoa Nội (giả lập)", days, Row("Điều dưỡng A (giả lập)", days), Row("Bác sĩ B (giả lập)", days)),
            new AttendanceWorkbookBlock("Khoa Ngoại (giả lập)", AttendanceSheetStatus.Draft, days, [Row("Điều dưỡng D (giả lập)", days)]));

        var (sheet, positions) = XlsxAttendanceWorkbookWriter.Layout(workbook);

        Assert.Equal([2, 20], positions.Select(p => p.Top));
        Assert.Equal([20], sheet.PageBreaks);
        Assert.Equal(("KHOA NGOẠI (GIẢ LẬP)", 10, 2026), (Value(sheet, "C21"), Value(sheet, "B22"), Value(sheet, "B23")));
        Assert.Equal("Kỳ chấm công: 21/09/2026 – 20/10/2026. Tình trạng: khoa/phòng chưa gửi Phòng TCCB.", Value(sheet, "C22"));
        Assert.Equal(("Stt", 1, "Điều dưỡng D (giả lập)"), (Value(sheet, "A24"), Value(sheet, "A28"), Value(sheet, "B28")));
        Assert.Equal("SUM(BL28:BR28)", ((XlsxAttendanceWorkbookWriter.Formula)Value(sheet, "BK28")!).Text);
        Assert.Contains("BK23:BK26", sheet.Merges);
    }

    [Fact]
    public void SymbolLayout_ActiveSymbolsAndInactiveOnesInUse_WithTotalColumn()
    {
        var days = Days(new DateOnly(2026, 9, 21), new DateOnly(2026, 10, 20));
        var symbols = WorkbookSymbols
            .Append(new AttendanceWorkbookSymbol("TQ", "Trực thay (giả lập)", AttendanceCategory.DutyShift, false, false))
            .Append(new AttendanceWorkbookSymbol("Z1", "Ký hiệu cũ (giả lập)", AttendanceCategory.PaidOther, false, false))
            .ToList();
        var row = Row("Điều dưỡng A (giả lập)", days, (0, "Z1"));
        var workbook = new AttendanceWorkbook("Bệnh viện (giả lập)", 2026, 10, [Block("Khoa Nội (giả lập)", days, row)], symbols);

        var sheet = XlsxAttendanceWorkbookWriter.SymbolLayout(workbook);

        Assert.Equal("KÝ HIỆU CHẤM CÔNG", Value(sheet, "A1"));
        Assert.Equal(("Ký hiệu", "Nội dung", "Tính vào cột tổng"), (Value(sheet, "A2"), Value(sheet, "B2"), Value(sheet, "C2")));
        var rows = sheet.Rows.Where(r => r.Key >= 3).Select(r => (Code: r.Value[0].Value, Name: r.Value[1].Value, Column: r.Value[2].Value)).ToList();
        Assert.Equal(34, rows.Count);
        Assert.Contains(("X", "Đi làm hành chính ngày thường", "Ngày công hưởng lương thời gian"), rows);
        Assert.Contains(("ĐH", "Làm việc có độc hại (không thường xuyên)", "Ngày công hưởng lương thời gian; Ngày công hưởng phụ cấp độc hại Hiện vật"), rows);
        Assert.Contains(("CK", "Chuyển khoa", "Không tính công"), rows);
        Assert.Contains(("Z1", "Ký hiệu cũ (giả lập) (đã ngưng dùng)", "Số ngày hội nghị, công tác, ngày lễ, ngày học tham gia công tác"), rows);
        Assert.DoesNotContain(rows, r => Equals(r.Code, "TQ"));

        // Ký hiệu đã ngưng dùng vẫn được đếm trong công thức cột tổng (như cách phần mềm tính tổng).
        var (main, _) = XlsxAttendanceWorkbookWriter.Layout(workbook);
        Assert.EndsWith("+COUNTIF($C10:$BJ10,\"TQ\")/2", ((XlsxAttendanceWorkbookWriter.Formula)Value(main, "BN10")!).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_TwoSheets_OneDepartmentFreezesHeaderAndRepeatsIt_FormulasWithValues_RecalculatedOnOpen()
    {
        var days = Days(new DateOnly(2026, 9, 21), new DateOnly(2026, 10, 20));
        var bytes = new XlsxAttendanceWorkbookWriter().Write(Workbook(Block("Khoa Nội (giả lập)", days, Row("Điều dưỡng A (giả lập)", days, (0, "ĐH")))));

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        XDocument Part(string name)
        {
            using var stream = zip.GetEntry(name)!.Open();
            return XDocument.Load(stream);
        }

        var book = Part("xl/workbook.xml");
        Assert.Equal(["Bảng chấm công", "Ký hiệu"], book.Descendants(Main + "sheet").Select(s => (string?)s.Attribute("name")));
        Assert.Equal("'Bảng chấm công'!$6:$9", book.Descendants(Main + "definedName").Single(d => (string?)d.Attribute("name") == "_xlnm.Print_Titles").Value);
        Assert.Equal("1", (string?)book.Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));

        var sheet = Part("xl/worksheets/sheet1.xml");
        var pane = sheet.Descendants(Main + "pane").Single();
        Assert.Equal(("2", "9", "C10", "frozen"), ((string?)pane.Attribute("xSplit"), (string?)pane.Attribute("ySplit"), (string?)pane.Attribute("topLeftCell"), (string?)pane.Attribute("state")));
        var setup = sheet.Descendants(Main + "pageSetup").Single();
        Assert.Equal(("8", "landscape", "1", "0"), ((string?)setup.Attribute("paperSize"), (string?)setup.Attribute("orientation"), (string?)setup.Attribute("fitToWidth"), (string?)setup.Attribute("fitToHeight")));
        Assert.Empty(sheet.Descendants(Main + "rowBreaks"));
        var timeWork = sheet.Descendants(Main + "c").Single(c => (string?)c.Attribute("r") == "BL10");
        Assert.Equal("COUNTIF($C10:$BJ10,\"X\")/2+COUNTIF($C10:$BJ10,\"ĐH\")/2", timeWork.Element(Main + "f")!.Value);
        Assert.Equal("22", timeWork.Element(Main + "v")!.Value);
        var date = sheet.Descendants(Main + "c").Single(c => (string?)c.Attribute("r") == "C6");
        Assert.Equal("46286", date.Element(Main + "v")!.Value);
        var code = sheet.Descendants(Main + "c").Single(c => (string?)c.Attribute("r") == "C10");
        Assert.Equal(("inlineStr", "ĐH"), ((string?)code.Attribute("t"), code.Descendants(Main + "t").Single().Value));
        Assert.Contains(sheet.Descendants(Main + "mergeCell"), m => (string?)m.Attribute("ref") == "BL5:BR5");

        var legend = Part("xl/worksheets/sheet2.xml");
        Assert.Equal("9", (string?)legend.Descendants(Main + "pageSetup").Single().Attribute("paperSize"));
        Assert.NotNull(Part("xl/styles.xml").Root);
        Assert.NotNull(Part("[Content_Types].xml").Root);
    }

    [Fact]
    public void Write_SeveralDepartments_PageBreakBeforeEachNextBlock_NoRepeatedHeader()
    {
        var days = Days(new DateOnly(2026, 9, 21), new DateOnly(2026, 10, 20));
        var bytes = new XlsxAttendanceWorkbookWriter().Write(Workbook(
            Block("Khoa Nội (giả lập)", days, Row("Điều dưỡng A (giả lập)", days)),
            Block("Khoa Ngoại (giả lập)", days, Row("Điều dưỡng D (giả lập)", days))));

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var bookStream = zip.GetEntry("xl/workbook.xml")!.Open();
        Assert.Empty(XDocument.Load(bookStream).Descendants(Main + "definedName"));
        using var sheetStream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var sheet = XDocument.Load(sheetStream);
        var pane = sheet.Descendants(Main + "pane").Single();
        Assert.Equal(("2", null, "C1"), ((string?)pane.Attribute("xSplit"), (string?)pane.Attribute("ySplit"), (string?)pane.Attribute("topLeftCell")));
        var breaks = sheet.Descendants(Main + "brk").ToList();
        Assert.Equal(["18"], breaks.Select(b => (string?)b.Attribute("id")));
    }

    [Fact]
    public void Write_NoDepartment_Throws() =>
        Assert.Throws<ArgumentException>(() => new XlsxAttendanceWorkbookWriter().Write(Workbook()));

    [Theory]
    [InlineData(2026, 9, 21, "T2")]
    [InlineData(2026, 9, 26, "T7")]
    [InlineData(2026, 9, 27, "CN")]
    public void Weekday_ShortVietnameseNames(int year, int month, int day, string expected) =>
        Assert.Equal(expected, XlsxAttendanceWorkbookWriter.Weekday(new DateOnly(year, month, day)));
}
