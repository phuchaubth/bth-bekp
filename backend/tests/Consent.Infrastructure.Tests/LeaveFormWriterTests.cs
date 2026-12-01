using System.IO.Compression;
using System.Xml.Linq;
using Consent.Application.Personnel;
using Consent.Infrastructure.Exports;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// File Excel Đơn xin nghỉ phép năm (quyết định 78): bố cục theo mẫu của Phòng TCCB (phần đầu, bảng 13 cột, ít nhất 24 dòng, chú thích
/// (*), (**)), mỗi nhân viên một trang tính, in lặp dòng tiêu đề bảng. Dữ liệu giả lập.
/// </summary>
public sealed class LeaveFormWriterTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static LeaveFormRow Row(string reason = "Về quê (giả lập)", string? notes = null) => new(
        new DateOnly(2026, 12, 1),
        new DateOnly(2026, 12, 7),
        new DateOnly(2026, 12, 8),
        2,
        reason,
        "Điều dưỡng A (giả lập)",
        "Trưởng khoa (giả lập)\n01/12/2026",
        null,
        null,
        "Xác nhận\nPhòng TCCB (giả lập)\n02/12/2026",
        null,
        notes);

    private static LeaveFormSheet Sheet(string name = "NV-1 Điều dưỡng A", int rows = 1, string? code = "NV-1", string? position = "Điều dưỡng hạng IV") => new(
        name,
        "Điều dưỡng A (giả lập)",
        code,
        position,
        null,
        new DateOnly(2015, 3, 1),
        12.5m,
        "Khoa Nội (giả lập)",
        [.. Enumerable.Range(0, rows).Select(_ => Row())]);

    private static LeaveFormDocument Document(params LeaveFormSheet[] sheets) => new("Sở Y tế (giả lập)", "Bệnh viện Đa khoa (giả lập)", 2026, sheets);

    private static object? Value(IReadOnlyList<XlsxLeaveFormWriter.Row> rows, int row, int column) =>
        rows.Single(r => r.Number == row).Cells.SingleOrDefault(c => c.Column == column)?.Value;

    [Fact]
    public void Layout_FollowsTemplate_HeaderInfoTableAndFootnotes()
    {
        var (rows, merges) = XlsxLeaveFormWriter.Layout(Document(Sheet()), Sheet());

        Assert.Equal("SỞ Y TẾ (GIẢ LẬP)", Value(rows, 1, 0));
        Assert.Equal("BỆNH VIỆN ĐA KHOA (GIẢ LẬP)", Value(rows, 2, 0));
        Assert.Equal("ĐƠN XIN NGHỈ PHÉP NĂM 2026", Value(rows, 3, 0));
        Assert.Equal(XlsxLeaveFormWriter.Style.Title, rows.Single(r => r.Number == 3).Cells[0].Style);
        Assert.Equal(["Họ tên", ": Điều dưỡng A (giả lập)", "Mã nhân viên: NV-1"], rows.Single(r => r.Number == 4).Cells.Select(c => c.Value));
        Assert.Equal(["Vị trí", ": Điều dưỡng hạng IV", "Ngày vào làm: 01/03/2015"], rows.Single(r => r.Number == 5).Cells.Select(c => c.Value));
        Assert.Equal(["Chức vụ", $": {XlsxLeaveFormWriter.Dots}", "Số phép trong năm tạm tính: 12,5 ngày"], rows.Single(r => r.Number == 6).Cells.Select(c => c.Value));
        Assert.Equal(["Khoa/Phòng", ": Khoa Nội (giả lập)"], rows.Single(r => r.Number == 7).Cells.Select(c => c.Value));

        Assert.Equal(
            [
                "Ngày làm đơn", "Thời gian nghỉ phép thường niên", null, "Tổng số \nngày nghỉ (không tính ngày nghỉ hàng tuần)", "Lý do nghỉ phép",
                "Người làm đơn\nký, ghi rõ họ tên", null, "Ban phụ trách Khoa/Phòng", null, "Phòng Điều dưỡng (*) \nKý, ghi rõ họ tên",
                "Phòng Tổ chức \ncán bộ\nKý xác nhận", "Giám đốc (**)\nphê duyệt", "Ghi chú \nlý do không đồng ý duyệt nghỉ phép năm",
            ],
            rows.Single(r => r.Number == 8).Cells.Select(c => c.Value));
        Assert.Equal(
            [null, "Từ ngày", "Đến ngày", null, null, null, null, "Đồng ý và ký tên", "Không đồng ý \nvà ký tên", null, null, null, null],
            rows.Single(r => r.Number == 9).Cells.Select(c => c.Value));
        foreach (var range in new[] { "A1:D1", "A2:D2", "A3:M3", "A8:A9", "B8:C8", "D8:D9", "E8:E9", "F8:G9", "H8:I8", "J8:J9", "K8:K9", "L8:L9", "M8:M9" })
        {
            Assert.Contains(range, merges);
        }

        // Dòng đơn: ngày, số ngày dạng ngày, số; ô ký ghi người và ngày; 24 dòng như mẫu, ô người làm đơn gộp F:G.
        var entry = rows.Single(r => r.Number == XlsxLeaveFormWriter.FirstEntryRow);
        Assert.Equal(new DateOnly(2026, 12, 7), entry.Cells[1].Value);
        Assert.Equal(2m, entry.Cells[3].Value);
        Assert.Equal("Trưởng khoa (giả lập)\n01/12/2026", entry.Cells[7].Value);
        Assert.Equal(XlsxLeaveFormWriter.Style.EntryDate, entry.Cells[0].Style);
        var entryRows = rows.Where(r => r.Number >= XlsxLeaveFormWriter.FirstEntryRow && r.Number < XlsxLeaveFormWriter.FirstEntryRow + XlsxLeaveFormWriter.MinEntryRows).ToList();
        Assert.Equal(XlsxLeaveFormWriter.MinEntryRows, entryRows.Count);
        // Dòng trống cao 51 điểm như mẫu; tên người ký dài hơn cột thì dòng cao thêm để không bị che.
        Assert.All(entryRows.Skip(1), r => Assert.Equal(51, r.Height));
        Assert.Equal(66, entryRows[0].Height);
        Assert.All(entryRows.Skip(1), r => Assert.All(r.Cells, c => Assert.Null(c.Value)));
        Assert.Equal(XlsxLeaveFormWriter.Style.LastSign, entryRows[^1].Cells[12].Style);
        Assert.Equal(XlsxLeaveFormWriter.MinEntryRows, merges.Count(m => m.StartsWith('F') && m != "F8:G9"));

        var footer = XlsxLeaveFormWriter.FirstEntryRow + XlsxLeaveFormWriter.MinEntryRows;
        Assert.Equal(["Ghi chú:", "Phòng TCCB ban hành:", "……………….."], rows.Single(r => r.Number == footer).Cells.Select(c => c.Value));
        Assert.Equal(XlsxLeaveFormWriter.Footnotes, rows.Where(r => r.Number > footer).Select(r => r.Cells[0].Value));
        Assert.Contains($"A{footer + 1}:M{footer + 1}", merges);
        Assert.StartsWith("(*) Phòng Điều dưỡng: dành cho đối tượng Điều dưỡng Trưởng/ Kỹ thuật viên trưởng", XlsxLeaveFormWriter.Footnotes[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Layout_MoreThan24Requests_AddsRows_LongReasonRaisesHeight_EmptyInfoShowsDots()
    {
        var many = Sheet(rows: 26, code: null, position: null) with
        {
            Rows = [.. Enumerable.Range(0, 25).Select(_ => Row()), Row(reason: new string('x', 200), notes: "Ban phụ trách khoa/phòng: Trùng ca trực (giả lập)")],
        };
        var (rows, merges) = XlsxLeaveFormWriter.Layout(Document(many), many);

        Assert.Equal("Mã nhân viên: " + XlsxLeaveFormWriter.Dots, Value(rows, 4, 4));
        Assert.Equal(": " + XlsxLeaveFormWriter.Dots, Value(rows, 5, 1));
        var last = rows.Single(r => r.Number == XlsxLeaveFormWriter.FirstEntryRow + 25);
        Assert.Equal(XlsxLeaveFormWriter.Style.LastText, last.Cells[4].Style);
        Assert.True(last.Height > 51, $"Dòng cao {last.Height}");
        Assert.Contains($"F{XlsxLeaveFormWriter.FirstEntryRow + 25}:G{XlsxLeaveFormWriter.FirstEntryRow + 25}", merges);
        Assert.Equal("Ghi chú:", Value(rows, XlsxLeaveFormWriter.FirstEntryRow + 26, 0));
    }

    [Fact]
    public void Write_OneSheetPerPerson_PrintTitlesRepeatTableHeader_DatesAsSerialNumbers()
    {
        var bytes = new XlsxLeaveFormWriter().Write(Document(Sheet("NV-1 Điều dưỡng A"), Sheet("Kế toán O'Brien (giả lập)")));

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var workbook = XDocument.Load(zip.GetEntry("xl/workbook.xml")!.Open());
        Assert.Equal(["NV-1 Điều dưỡng A", "Kế toán O'Brien (giả lập)"], workbook.Descendants(Main + "sheet").Select(s => (string)s.Attribute("name")!));
        Assert.Equal(
            ["'NV-1 Điều dưỡng A'!$8:$9", "'Kế toán O''Brien (giả lập)'!$8:$9"],
            workbook.Descendants(Main + "definedName").Select(d => d.Value));
        Assert.Equal(["0", "1"], workbook.Descendants(Main + "definedName").Select(d => (string)d.Attribute("localSheetId")!));

        var sheet = XDocument.Load(zip.GetEntry("xl/worksheets/sheet2.xml")!.Open());
        Assert.Equal("0", (string)sheet.Descendants(Main + "sheetView").Single().Attribute("showGridLines")!);
        Assert.Equal("landscape", (string)sheet.Descendants(Main + "pageSetup").Single().Attribute("orientation")!);
        var from = sheet.Descendants(Main + "c").Single(c => (string)c.Attribute("r")! == "B10");
        Assert.Equal((new DateOnly(2026, 12, 7).DayNumber - new DateOnly(1899, 12, 30).DayNumber).ToString(System.Globalization.CultureInfo.InvariantCulture), from.Value);
        Assert.Equal("Times New Roman", (string)XDocument.Load(zip.GetEntry("xl/styles.xml")!.Open()).Descendants(Main + "name").First().Attribute("val")!);
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
        Assert.Contains("/xl/worksheets/sheet2.xml", new StreamReader(zip.GetEntry("[Content_Types].xml")!.Open()).ReadToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_NoSheets_Throws() =>
        Assert.Throws<ArgumentException>(() => new XlsxLeaveFormWriter().Write(Document()));
}
