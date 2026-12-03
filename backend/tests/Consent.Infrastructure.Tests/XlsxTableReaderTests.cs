using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Infrastructure.Exports;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Đọc file Excel nhập danh sách thiết bị (quyết định 72): file do phần mềm xuất, file kiểu Excel (chuỗi dùng chung, chữ nhiều định
/// dạng, phiên âm, công thức), dạng Strict, file hỏng hoặc độc (không phải zip, DTD, quá nhiều dòng, giải nén quá lớn). Dữ liệu giả lập.
/// </summary>
public sealed class XlsxTableReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string NotXlsx = "File không phải Excel .xlsx hoặc đã hỏng. Hãy mở bằng Excel rồi lưu lại dạng .xlsx.";

    private static readonly XlsxTableReader Reader = new();

    private static async IAsyncEnumerable<IReadOnlyList<object?>> AsAsync(
        IEnumerable<IReadOnlyList<object?>> rows, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var row in rows)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    [Fact]
    public async Task ReadsBackWhatTheWriterWrote_PicksSheetByName_FallsBackToFirstSheet()
    {
        TabularColumn[] columns =
        [
            new("Mã tài sản"), new("Tên tài sản (*)"), new("Nguyên giá (đồng)", TabularCellKind.Number), new("Ngày mua", TabularCellKind.Date),
            new("Chi tiết cấu hình"),
        ];
        IReadOnlyList<object?>[] rows =
        [
            ["PC-01", "Máy tính <quầy> & \"1\" (giả lập)", 15_000_000L, new DateOnly(2024, 3, 15), "CPU: i5\nRAM: 8 GB"],
            [null, "Máy in (giả lập)", null, null, null],
        ];
        var data = new TabularData("Thiết bị", columns, AsAsync(rows), [new("LOẠI THIẾT BỊ", "Ghi mã"), new("PC", "Máy tính để bàn")], "Hướng dẫn");
        using var stream = new MemoryStream();
        await new XlsxTabularFileWriter().WriteAsync(data, stream, CancellationToken.None);
        var bytes = stream.ToArray();

        var sheet = Reader.ReadXlsx(bytes, " thiết bị ", 10);

        Assert.Equal("Thiết bị", sheet.Name);
        Assert.Equal([1, 2, 3], sheet.Rows.Select(r => r.Number));
        Assert.Equal(["Mã tài sản", "Tên tài sản (*)", "Nguyên giá (đồng)", "Ngày mua", "Chi tiết cấu hình"], sheet.Rows[0].Cells);
        Assert.Equal(["PC-01", "Máy tính <quầy> & \"1\" (giả lập)", 15_000_000d, 45366d, "CPU: i5\nRAM: 8 GB"], sheet.Rows[1].Cells);
        Assert.Equal([null, "Máy in (giả lập)"], sheet.Rows[2].Cells);

        var guide = Reader.ReadXlsx(bytes, "Hướng dẫn", 10);
        Assert.Equal("Hướng dẫn", guide.Name);
        Assert.Equal(["PC", "Máy tính để bàn"], guide.Rows[1].Cells);
        Assert.Equal("Thiết bị", Reader.ReadXlsx(bytes, "Trang không có", 10).Name);
        Assert.Equal("Thiết bị", Reader.ReadXlsx(bytes, null, 10).Name);
    }

    [Fact]
    public void ReadsExcelStyleFile_SharedRichAndPhoneticText_NumbersBooleansFormulaResults_SkipsErrorsBlankRowsFarColumns()
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook(new Sheets());
            var strings = workbook.AddNewPart<SharedStringTablePart>();
            strings.SharedStringTable = new SharedStringTable(
                new SharedStringItem(new Text("Tên tài sản")),
                new SharedStringItem(
                    new Run(new RunProperties(new Bold()), new Text("Máy ") { Space = SpaceProcessingModeValues.Preserve }),
                    new Run(new Text("tính")),
                    new PhoneticRun(new Text("フリガナ")) { BaseTextStartIndex = 0, EndingBaseIndex = 1 },
                    new PhoneticProperties { FontId = 1 }),
                new SharedStringItem(new Text("Loại thiết bị")));
            AddSheet(workbook, "Ghi chú", new SheetData(new Row(InlineCell("A1", "Trang khác")) { RowIndex = 1 }));
            AddSheet(workbook, "Thiết bị", new SheetData(
                new Row(SharedCell("A1", 0), SharedCell("C1", 2)) { RowIndex = 1 },
                new Row(new Cell { CellReference = "B4", StyleIndex = 0 }) { RowIndex = 4 },
                new Row(
                    SharedCell("A7", 1),
                    new Cell { CellReference = "B7", CellValue = new CellValue("12345678901") },
                    new Cell { CellReference = "C7", DataType = CellValues.Boolean, CellValue = new CellValue("1") },
                    new Cell { DataType = CellValues.String, CellFormula = new CellFormula("A7&\"-01\""), CellValue = new CellValue("Máy tính-01") },
                    new Cell { CellReference = "E7", DataType = CellValues.Error, CellValue = new CellValue("#N/A") },
                    new Cell { CellReference = "F7", CellValue = new CellValue("1.5E3") },
                    SharedCell("G7", 99),
                    InlineCell("DA7", "Cột thứ 105: bỏ qua")) { RowIndex = 7 }));
        }

        var sheet = Reader.ReadXlsx(stream.ToArray(), "Thiết bị", 10);

        Assert.Equal("Thiết bị", sheet.Name);
        Assert.Equal([1, 7], sheet.Rows.Select(r => r.Number));
        Assert.Equal(["Tên tài sản", null, "Loại thiết bị"], sheet.Rows[0].Cells);
        Assert.Equal(["Máy tính", 12_345_678_901d, true, "Máy tính-01", null, 1500d], sheet.Rows[1].Cells);
    }

    [Fact]
    public void ReadsStrictFiles_AbsoluteAndParentRelativeTargets_RowsWithoutNumbers()
    {
        const string strict = "http://purl.oclc.org/ooxml/spreadsheetml/main";
        const string strictRel = "http://purl.oclc.org/ooxml/officeDocument/relationships";
        var bytes = Zip(
            ("xl/workbook.xml", $"""<workbook xmlns="{strict}" xmlns:r="{strictRel}"><sheets><sheet name="Thiết bị" sheetId="1" r:id="rId7"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels",
                $"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId7" Type="{strictRel}/worksheet" Target="/xl/worksheets/data.xml"/><Relationship Id="rId8" Type="{strictRel}/sharedStrings" Target="../xl/strings.xml"/><Relationship Id="rId9" Type="{strictRel}/hyperlink" Target="https://example.invalid/" TargetMode="External"/></Relationships>"""),
            ("xl/strings.xml", $"""<sst xmlns="{strict}"><si><t>Tên</t></si></sst>"""),
            ("xl/worksheets/data.xml",
                $"""<worksheet xmlns="{strict}"><sheetData><row r="2"><c r="A2" t="s"><v>0</v></c><c t="inlineStr"><is><t>Máy in</t></is></c></row><row><c><v>3</v></c></row></sheetData></worksheet>"""));

        var sheet = Reader.ReadXlsx(bytes, "Thiết bị", 10);

        Assert.Equal([(2, (object?)"Tên"), (3, 3d)], sheet.Rows.Select(r => (r.Number, r.Cells[0])));
        Assert.Equal("Máy in", sheet.Rows[0].Cells[1]);
    }

    [Fact]
    public void BrokenOrHostileFiles_AreRefusedWithAPlainMessage()
    {
        string Refused(byte[] bytes, int maxRows = 10) => Assert.Throws<TabularFileException>(() => Reader.ReadXlsx(bytes, "Thiết bị", maxRows)).Message;

        Assert.Equal(NotXlsx, Refused(Encoding.UTF8.GetBytes("Tên tài sản,Loại thiết bị\nMáy 1,PC")));
        Assert.Equal(NotXlsx, Refused(Zip(("word/document.xml", "<document/>"))));
        Assert.Equal("File Excel không có trang tính.", Refused(OneSheetBook(sheetXml: null)));

        // DTD (thực thể ngoài, "tỉ tiếng cười") bị cấm: không đọc file trên máy chủ, không nở bộ nhớ.
        Assert.Equal(NotXlsx, Refused(OneSheetBook(
            $"""<?xml version="1.0"?><!DOCTYPE w [<!ENTITY x SYSTEM "file:///etc/hostname">]><worksheet xmlns="{Main}"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&x;</t></is></c></row></sheetData></worksheet>""")));

        var threeRows = OneSheetBook($"""<worksheet xmlns="{Main}"><sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="2"><c r="A2"><v>2</v></c></row><row r="3"><c r="A3"><v>3</v></c></row></sheetData></worksheet>""");
        Assert.Equal(3, Reader.ReadXlsx(threeRows, null, 3).Rows.Count);
        Assert.Equal("File có quá nhiều dòng (hơn 2 dòng có dữ liệu). Hãy chia thành nhiều file nhỏ hơn.", Refused(threeRows, maxRows: 2));
    }

    [Fact]
    public void PartLargerThanTheLimitAfterUnzipping_IsRefused()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "xl/workbook.xml", WorkbookXml);
            Write(zip, "xl/_rels/workbook.xml.rels", RelsXml);
            using var sheet = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest).Open();
            var spaces = new byte[1024 * 1024];
            Array.Fill(spaces, (byte)' ');
            for (var i = 0; i <= XlsxTableReader.MaxPartBytes / spaces.Length; i++)
            {
                sheet.Write(spaces);
            }
        }

        Assert.True(stream.Length < 1024 * 1024, $"File nén {stream.Length} byte.");
        var error = Assert.Throws<TabularFileException>(() => Reader.ReadXlsx(stream.ToArray(), null, 10));
        Assert.Equal("File Excel quá lớn sau khi giải nén.", error.Message);
    }

    [Theory]
    [InlineData("A1", 0)]
    [InlineData("Z9", 25)]
    [InlineData("AA10", 26)]
    [InlineData("cv3", 99)]
    [InlineData("XFD1048576", 16383)]
    [InlineData("1A", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("ABCD1", null)]
    public void ColumnIndex_FromCellReference(string? reference, int? index) => Assert.Equal(index, XlsxTableReader.ColumnIndex(reference));

    private const string WorkbookXml =
        $"""<workbook xmlns="{Main}" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Thiết bị" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private const string RelsXml =
        """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""";

    /// <summary>Sổ một trang "Thiết bị" với nội dung trang cho trước; null là sổ không có trang nào.</summary>
    private static byte[] OneSheetBook(string? sheetXml) => sheetXml is null
        ? Zip(("xl/workbook.xml", $"""<workbook xmlns="{Main}"><sheets/></workbook>"""))
        : Zip(("xl/workbook.xml", WorkbookXml), ("xl/_rels/workbook.xml.rels", RelsXml), ("xl/worksheets/sheet1.xml", sheetXml));

    private static byte[] Zip(params (string Path, string Content)[] parts)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in parts)
            {
                Write(zip, path, content);
            }
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive zip, string path, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static void AddSheet(WorkbookPart workbook, string name, SheetData data)
    {
        var part = workbook.AddNewPart<WorksheetPart>();
        part.Worksheet = new Worksheet(data);
        var sheets = workbook.Workbook!.GetFirstChild<Sheets>()!;
        sheets.Append(new Sheet { Name = name, SheetId = (uint)sheets.ChildElements.Count + 1, Id = workbook.GetIdOfPart(part) });
    }

    private static Cell SharedCell(string reference, int index) =>
        new() { CellReference = reference, DataType = CellValues.SharedString, CellValue = new CellValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture)) };

    private static Cell InlineCell(string reference, string text) =>
        new() { CellReference = reference, DataType = CellValues.InlineString, InlineString = new InlineString(new Text(text)) };
}
