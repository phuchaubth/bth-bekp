using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Consent.Application.Personnel;

namespace Consent.Infrastructure.Exports;

/// <summary>
/// Xuất Đơn xin nghỉ phép năm ra Excel (.xlsx) theo mẫu của Phòng Tổ chức cán bộ (quyết định 78): mỗi nhân viên một trang tính A4 ngang,
/// phần đầu (tên đơn vị lấy từ cấu hình hệ thống, họ tên, mã nhân viên, vị trí, ngày vào làm, chức vụ, số phép tạm tính, khoa/phòng), bảng
/// 13 cột như mẫu (ít nhất 24 dòng, in lặp dòng tiêu đề bảng ở mỗi trang), chú thích (*), (**) cuối trang. Ghi bằng thư viện chuẩn của
/// .NET như các file Excel khác; ngày ghi dạng ngày, số ngày ghi dạng số.
/// </summary>
internal sealed class XlsxLeaveFormWriter : ILeaveFormWorkbookWriter
{
    /// <summary>Số dòng đơn tối thiểu của bảng (như mẫu giấy): dòng trống để ghi tay đơn làm sau.</summary>
    public const int MinEntryRows = 24;

    /// <summary>Dòng đầu tiên của bảng đơn (sau hai dòng tiêu đề bảng 8, 9).</summary>
    public const int FirstEntryRow = 10;

    internal const string Dots = "………………………………………………………";

    internal static readonly string[] Footnotes =
    [
        "(*) Phòng Điều dưỡng: dành cho đối tượng Điều dưỡng Trưởng/ Kỹ thuật viên trưởng nghỉ phép cần thông qua ý kiến của phòng chuyên môn "
            + "quản lý, trường hợp không có sự đồng thuận của các bên thì gửi P.TCCB tham mưu, trình Giám đốc xem xét, quyết định; các đối tượng "
            + "khác bỏ trống cột này.",
        "(**) Giám đốc:",
        "  (1) Lãnh đạo các Khoa/Phòng trình Giám đốc duyệt nghỉ phép và giấy ủy quyền",
        "  (2) Ban Giám đốc",
        "  (3) Trường hợp viên chức, người lao động không được Ban phụ trách Khoa/Phòng phê duyệt nghỉ phép do yêu cầu công việc thì trình "
            + "Giám đốc duyệt",
        "  (4) Ngoài 3 đối tượng trên: bỏ trống cột này",
    ];

    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Cột cuối M (đánh số từ 0).</summary>
    private const int LastColumn = 12;

    /// <summary>Độ rộng cột A–M: theo mẫu, cột Đến ngày, lý do, Phòng TCCB, Giám đốc rộng hơn để ghi đủ ngày, lý do, họ tên người ký.</summary>
    private static readonly double[] Widths = [12.71, 15.71, 15.71, 12.71, 24, 7.14, 12.86, 12.71, 12.71, 20.71, 14, 14, 30.71];

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private static readonly DateOnly ExcelEpoch = new(1899, 12, 30);

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        CloseOutput = false,
    };

    /// <summary>Kiểu ô trong styles.xml (thứ tự theo cellXfs).</summary>
    internal enum Style
    {
        Normal = 0,
        Unit = 1,
        UnitBold = 2,
        Title = 3,
        Label = 4,
        Header = 5,
        SubHeader = 6,
        SubHeaderSmall = 7,
        EntryDate = 8,
        EntryNumber = 9,
        EntryText = 10,
        EntrySign = 11,
        LastDate = 12,
        LastNumber = 13,
        LastText = 14,
        LastSign = 15,
        NoteHeading = 16,
        NoteRight = 17,
        NoteWrap = 18,
    }

    internal sealed record Cell(int Column, object? Value, Style Style);

    internal sealed record Row(int Number, IReadOnlyList<Cell> Cells, double? Height = null);

    public byte[] Write(LeaveFormDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Sheets.Count == 0)
        {
            throw new ArgumentException("Cần ít nhất một nhân viên.", nameof(document));
        }

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
        {
            var count = document.Sheets.Count;
            WritePart(zip, "[Content_Types].xml", w => WriteContentTypes(w, count));
            WritePart(zip, "_rels/.rels", w => WriteRelationships(w,
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml")));
            WritePart(zip, "xl/_rels/workbook.xml.rels", w => WriteRelationships(w,
                [
                    .. Enumerable.Range(1, count).Select(i => (
                        $"rId{i}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", $"worksheets/sheet{i}.xml")),
                    ($"rId{count + 1}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml"),
                ]));
            WritePart(zip, "xl/workbook.xml", w => WriteWorkbook(w, document.Sheets));
            WritePart(zip, "xl/styles.xml", WriteStyles);
            for (var i = 0; i < count; i++)
            {
                var (rows, merges) = Layout(document, document.Sheets[i]);
                WritePart(zip, $"xl/worksheets/sheet{i + 1}.xml", w => WriteSheet(w, rows, merges));
            }
        }

        return output.ToArray();
    }

    /// <summary>Các dòng và vùng gộp ô của trang tính một nhân viên; tách riêng để test xem được nội dung.</summary>
    internal static (IReadOnlyList<Row> Rows, IReadOnlyList<string> Merges) Layout(LeaveFormDocument document, LeaveFormSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sheet);
        var rows = new List<Row>();
        var merges = new List<string> { "A1:D1", "A2:D2", "A3:M3" };
        rows.Add(new Row(1, [new Cell(0, document.ParentAgency.ToUpper(Vietnamese), Style.Unit)], 15));
        rows.Add(new Row(2, [new Cell(0, document.HospitalName.ToUpper(Vietnamese), Style.UnitBold)], 15));
        rows.Add(new Row(3, [new Cell(0, $"ĐƠN XIN NGHỈ PHÉP NĂM {document.Year.ToString(CultureInfo.InvariantCulture)}", Style.Title)], 24.95));

        var hired = sheet.HireDate is { } date ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : Dots;
        var days = sheet.Entitlement.ToString("0.#", Vietnamese);
        rows.Add(InfoRow(4, "Họ tên", sheet.FullName, $"Mã nhân viên: {sheet.EmployeeCode ?? Dots}"));
        rows.Add(InfoRow(5, "Vị trí", sheet.Position, $"Ngày vào làm: {hired}"));
        rows.Add(InfoRow(6, "Chức vụ", sheet.JobTitle, $"Số phép trong năm tạm tính: {days} ngày"));
        rows.Add(InfoRow(7, "Khoa/Phòng", sheet.DepartmentName, null));

        rows.Add(new Row(
            8,
            [
                new Cell(0, "Ngày làm đơn", Style.Header),
                new Cell(1, "Thời gian nghỉ phép thường niên", Style.Header),
                new Cell(2, null, Style.Header),
                new Cell(3, "Tổng số \nngày nghỉ (không tính ngày nghỉ hàng tuần)", Style.Header),
                new Cell(4, "Lý do nghỉ phép", Style.Header),
                new Cell(5, "Người làm đơn\nký, ghi rõ họ tên", Style.Header),
                new Cell(6, null, Style.Header),
                new Cell(7, "Ban phụ trách Khoa/Phòng", Style.Header),
                new Cell(8, null, Style.Header),
                new Cell(9, "Phòng Điều dưỡng (*) \nKý, ghi rõ họ tên", Style.Header),
                new Cell(10, "Phòng Tổ chức \ncán bộ\nKý xác nhận", Style.Header),
                new Cell(11, "Giám đốc (**)\nphê duyệt", Style.Header),
                new Cell(12, "Ghi chú \nlý do không đồng ý duyệt nghỉ phép năm", Style.Header),
            ],
            30));
        rows.Add(new Row(
            9,
            [
                new Cell(0, null, Style.Header),
                new Cell(1, "Từ ngày", Style.SubHeader),
                new Cell(2, "Đến ngày", Style.SubHeader),
                new Cell(3, null, Style.Header),
                new Cell(4, null, Style.Header),
                new Cell(5, null, Style.Header),
                new Cell(6, null, Style.Header),
                new Cell(7, "Đồng ý và ký tên", Style.SubHeaderSmall),
                new Cell(8, "Không đồng ý \nvà ký tên", Style.SubHeaderSmall),
                new Cell(9, null, Style.Header),
                new Cell(10, null, Style.Header),
                new Cell(11, null, Style.Header),
                new Cell(12, null, Style.Header),
            ],
            // Mẫu cao 25,5 điểm: chữ "Tổng số ngày nghỉ (không tính ngày nghỉ hàng tuần)" bị che bớt khi in, nên cao hơn.
            40));
        merges.AddRange(["A8:A9", "B8:C8", "D8:D9", "E8:E9", "F8:G9", "H8:I8", "J8:J9", "K8:K9", "L8:L9", "M8:M9"]);

        var entryCount = Math.Max(MinEntryRows, sheet.Rows.Count);
        for (var i = 0; i < entryCount; i++)
        {
            var number = FirstEntryRow + i;
            var last = i == entryCount - 1;
            var entry = i < sheet.Rows.Count ? sheet.Rows[i] : null;
            rows.Add(new Row(number, EntryCells(entry, last), EntryHeight(entry)));
            merges.Add($"F{number}:G{number}");
        }

        var footer = FirstEntryRow + entryCount;
        rows.Add(new Row(
            footer,
            [new Cell(0, "Ghi chú:", Style.NoteHeading), new Cell(11, "Phòng TCCB ban hành:", Style.NoteRight), new Cell(12, "………………..", Style.Label)],
            18.75));
        rows.Add(new Row(footer + 1, [new Cell(0, Footnotes[0], Style.NoteWrap)], 30));
        merges.Add($"A{footer + 1}:M{footer + 1}");
        for (var i = 1; i < Footnotes.Length; i++)
        {
            rows.Add(new Row(footer + 1 + i, [new Cell(0, Footnotes[i], Style.Label)]));
        }

        return (rows, merges);
    }

    /// <summary>Dòng thông tin người làm đơn: nhãn ở cột A, giá trị sau dấu hai chấm ở cột B, thông tin thứ hai ở cột E.</summary>
    private static Row InfoRow(int number, string label, string? value, string? second)
    {
        var cells = new List<Cell>
        {
            new(0, label, Style.Label),
            new(1, $": {(string.IsNullOrWhiteSpace(value) ? Dots : value)}", Style.Label),
        };
        if (second is not null)
        {
            cells.Add(new Cell(4, second, Style.Label));
        }

        return new Row(number, cells, 20.1);
    }

    private static Cell[] EntryCells(LeaveFormRow? entry, bool last)
    {
        var date = last ? Style.LastDate : Style.EntryDate;
        var number = last ? Style.LastNumber : Style.EntryNumber;
        var text = last ? Style.LastText : Style.EntryText;
        var sign = last ? Style.LastSign : Style.EntrySign;
        return
        [
            new Cell(0, entry?.RequestedOn, date),
            new Cell(1, entry?.FromDate, date),
            new Cell(2, entry?.ToDate, date),
            new Cell(3, entry?.Days, number),
            new Cell(4, entry?.Reason, text),
            new Cell(5, entry?.Requester, sign),
            new Cell(6, null, sign),
            new Cell(7, entry?.DepartmentAgreed, sign),
            new Cell(8, entry?.DepartmentDeclined, sign),
            new Cell(9, entry?.Nursing, sign),
            new Cell(10, entry?.Hr, sign),
            new Cell(11, entry?.Director, sign),
            new Cell(12, entry?.Notes, sign),
        ];
    }

    /// <summary>Chiều cao tối đa Excel cho phép của một dòng (điểm).</summary>
    internal const double MaxRowHeight = 409;

    /// <summary>
    /// Dòng đơn cao 51 điểm như mẫu (đủ ba dòng chữ: quyết định, người ký, ngày); lý do, ghi chú dài thì ước lượng số dòng theo độ rộng cột
    /// (ô gộp, ô xuống dòng không tự giãn khi mở file).
    /// </summary>
    private static double EntryHeight(LeaveFormRow? entry)
    {
        if (entry is null)
        {
            return 51;
        }

        var lines = new[]
        {
            Lines(entry.Reason, Widths[4]),
            Lines(entry.Requester, Widths[5] + Widths[6]),
            Lines(entry.DepartmentAgreed, Widths[7]),
            Lines(entry.DepartmentDeclined, Widths[8]),
            Lines(entry.Nursing, Widths[9]),
            Lines(entry.Hr, Widths[10]),
            Lines(entry.Director, Widths[11]),
            Lines(entry.Notes, Widths[12]),
        }.Max();
        return Math.Min(MaxRowHeight, Math.Max(51, (15 * lines) + 6));
    }

    private static int Lines(string? text, double width)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var perLine = Math.Max(1, (int)Math.Floor(width));
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / (double)perLine)));
    }

    private static void WriteSheet(XmlWriter w, IReadOnlyList<Row> rows, IReadOnlyList<string> merges)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("worksheet", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);

        // In vừa chiều ngang một trang A4 ngang, chiều cao tùy số dòng (như mẫu).
        w.WriteStartElement("sheetPr");
        w.WriteStartElement("pageSetUpPr");
        w.WriteAttributeString("fitToPage", "1");
        w.WriteEndElement();
        w.WriteEndElement();

        // Mẫu ẩn đường lưới (viền trắng): ở đây tắt đường lưới, chỉ bảng đơn có viền.
        w.WriteStartElement("sheetViews");
        w.WriteStartElement("sheetView");
        w.WriteAttributeString("showGridLines", "0");
        w.WriteAttributeString("workbookViewId", "0");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("cols");
        for (var i = 0; i < Widths.Length; i++)
        {
            w.WriteStartElement("col");
            w.WriteAttributeString("min", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("max", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("width", Widths[i].ToString("0.##", CultureInfo.InvariantCulture));
            w.WriteAttributeString("customWidth", "1");
            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteStartElement("sheetData");
        foreach (var row in rows)
        {
            w.WriteStartElement("row");
            w.WriteAttributeString("r", row.Number.ToString(CultureInfo.InvariantCulture));
            if (row.Height is { } height)
            {
                w.WriteAttributeString("ht", height.ToString("0.##", CultureInfo.InvariantCulture));
                w.WriteAttributeString("customHeight", "1");
            }

            foreach (var cell in row.Cells)
            {
                WriteCell(w, string.Create(CultureInfo.InvariantCulture, $"{XlsxTabularFileWriter.ColumnName(cell.Column)}{row.Number}"), cell);
            }

            w.WriteEndElement();
        }

        w.WriteEndElement(); // sheetData

        w.WriteStartElement("mergeCells");
        w.WriteAttributeString("count", merges.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var range in merges)
        {
            w.WriteStartElement("mergeCell");
            w.WriteAttributeString("ref", range);
            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteStartElement("pageMargins");
        foreach (var (name, value) in new[] { ("left", "0.25"), ("right", "0.25"), ("top", "0.25"), ("bottom", "0.25"), ("header", "0.3"), ("footer", "0.3") })
        {
            w.WriteAttributeString(name, value);
        }

        w.WriteEndElement();
        w.WriteStartElement("pageSetup");
        w.WriteAttributeString("paperSize", "9");
        w.WriteAttributeString("orientation", "landscape");
        w.WriteAttributeString("fitToWidth", "1");
        w.WriteAttributeString("fitToHeight", "0");
        w.WriteEndElement();

        w.WriteEndElement(); // worksheet
        w.WriteEndDocument();
    }

    private static void WriteCell(XmlWriter w, string reference, Cell cell)
    {
        w.WriteStartElement("c");
        w.WriteAttributeString("r", reference);
        if (cell.Style != Style.Normal)
        {
            w.WriteAttributeString("s", ((int)cell.Style).ToString(CultureInfo.InvariantCulture));
        }

        switch (cell.Value)
        {
            case DateOnly date:
                WriteNumber(w, (date.DayNumber - ExcelEpoch.DayNumber).ToString(CultureInfo.InvariantCulture));
                break;
            case decimal number:
                WriteNumber(w, number.ToString(CultureInfo.InvariantCulture));
                break;
            case string { Length: > 0 } text:
                w.WriteAttributeString("t", "inlineStr");
                w.WriteStartElement("is");
                w.WriteStartElement("t");
                w.WriteAttributeString("xml", "space", null, "preserve");
                w.WriteString(XlsxTabularFileWriter.CleanText(text));
                w.WriteEndElement();
                w.WriteEndElement();
                break;
        }

        w.WriteEndElement();

        static void WriteNumber(XmlWriter w, string value)
        {
            w.WriteStartElement("v");
            w.WriteString(value);
            w.WriteEndElement();
        }
    }

    /// <summary>Danh sách trang tính và vùng in lặp lại dòng tiêu đề bảng (dòng 8, 9) ở mỗi trang của từng trang tính.</summary>
    private static void WriteWorkbook(XmlWriter w, IReadOnlyList<LeaveFormSheet> sheets)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("workbook", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);
        w.WriteStartElement("sheets");
        for (var i = 0; i < sheets.Count; i++)
        {
            w.WriteStartElement("sheet");
            w.WriteAttributeString("name", sheets[i].SheetName);
            w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("id", RelNs, $"rId{i + 1}");
            w.WriteEndElement();
        }

        w.WriteEndElement();
        w.WriteStartElement("definedNames");
        for (var i = 0; i < sheets.Count; i++)
        {
            w.WriteStartElement("definedName");
            w.WriteAttributeString("name", "_xlnm.Print_Titles");
            w.WriteAttributeString("localSheetId", i.ToString(CultureInfo.InvariantCulture));
            w.WriteString($"'{sheets[i].SheetName.Replace("'", "''", StringComparison.Ordinal)}'!$8:$9");
            w.WriteEndElement();
        }

        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndDocument();
    }

    private static void WriteContentTypes(XmlWriter w, int sheetCount)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/content-types";
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("Types", ns);
        foreach (var (extension, type) in new[]
                 {
                     ("rels", "application/vnd.openxmlformats-package.relationships+xml"),
                     ("xml", "application/xml"),
                 })
        {
            w.WriteStartElement("Default", ns);
            w.WriteAttributeString("Extension", extension);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }

        var parts = new List<(string Part, string Type)>
        {
            ("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
            ("/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"),
        };
        parts.AddRange(Enumerable.Range(1, sheetCount).Select(i =>
            ($"/xl/worksheets/sheet{i}.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        foreach (var (part, type) in parts)
        {
            w.WriteStartElement("Override", ns);
            w.WriteAttributeString("PartName", part);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }

        w.WriteEndElement();
        w.WriteEndDocument();
    }

    private static void WriteRelationships(XmlWriter w, params (string Id, string Type, string Target)[] relationships)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("Relationships", PackageRelNs);
        foreach (var (id, type, target) in relationships)
        {
            w.WriteStartElement("Relationship", PackageRelNs);
            w.WriteAttributeString("Id", id);
            w.WriteAttributeString("Type", type);
            w.WriteAttributeString("Target", target);
            w.WriteEndElement();
        }

        w.WriteEndElement();
        w.WriteEndDocument();
    }

    /// <summary>
    /// Phông Times New Roman như mẫu: 0 thường 11, 1 đậm 11, 2 đậm 20 (tiêu đề), 3 nghiêng 11, 4 nghiêng 10, 5 thường 12 (ngày, số ngày,
    /// lý do), 6 đậm nghiêng gạch chân 11 ("Ghi chú:"). Viền: 1 kẻ mảnh bốn cạnh (tiêu đề bảng); 2 dòng đơn (dọc mảnh, ngang nét mờ);
    /// 3 dòng đơn cuối (cạnh dưới mảnh). Định dạng ngày 164: dd/mm/yyyy.
    /// </summary>
    private static void WriteStyles(XmlWriter w)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("styleSheet", MainNs);

        w.WriteStartElement("numFmts");
        w.WriteAttributeString("count", "1");
        w.WriteStartElement("numFmt");
        w.WriteAttributeString("numFmtId", "164");
        w.WriteAttributeString("formatCode", "dd/mm/yyyy");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("fonts");
        w.WriteAttributeString("count", "7");
        WriteFont(w, 11, bold: false, italic: false, underline: false);
        WriteFont(w, 11, bold: true, italic: false, underline: false);
        WriteFont(w, 20, bold: true, italic: false, underline: false);
        WriteFont(w, 11, bold: false, italic: true, underline: false);
        WriteFont(w, 10, bold: false, italic: true, underline: false);
        WriteFont(w, 12, bold: false, italic: false, underline: false);
        WriteFont(w, 11, bold: true, italic: true, underline: true);
        w.WriteEndElement();

        w.WriteStartElement("fills");
        w.WriteAttributeString("count", "2");
        foreach (var pattern in new[] { "none", "gray125" })
        {
            w.WriteStartElement("fill");
            w.WriteStartElement("patternFill");
            w.WriteAttributeString("patternType", pattern);
            w.WriteEndElement();
            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteStartElement("borders");
        w.WriteAttributeString("count", "4");
        WriteBorder(w, null, null, null, null);
        WriteBorder(w, "thin", "thin", "thin", "thin");
        WriteBorder(w, "thin", "thin", "hair", "hair");
        WriteBorder(w, "thin", "thin", "hair", "thin");
        w.WriteEndElement();

        w.WriteStartElement("cellStyleXfs");
        w.WriteAttributeString("count", "1");
        w.WriteStartElement("xf");
        w.WriteAttributeString("numFmtId", "0");
        w.WriteAttributeString("fontId", "0");
        w.WriteAttributeString("fillId", "0");
        w.WriteAttributeString("borderId", "0");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("cellXfs");
        w.WriteAttributeString("count", "19");
        WriteXf(w, font: 0, border: 0, numFmt: 0, horizontal: null, vertical: null, wrap: false); // Normal
        WriteXf(w, font: 0, border: 0, numFmt: 0, horizontal: "center", vertical: "center", wrap: false); // Unit
        WriteXf(w, font: 1, border: 0, numFmt: 0, horizontal: "center", vertical: "center", wrap: false); // UnitBold
        WriteXf(w, font: 2, border: 0, numFmt: 0, horizontal: "center", vertical: "center", wrap: false); // Title
        WriteXf(w, font: 0, border: 0, numFmt: 0, horizontal: null, vertical: "center", wrap: false); // Label
        WriteXf(w, font: 1, border: 1, numFmt: 0, horizontal: "center", vertical: "center", wrap: true); // Header
        WriteXf(w, font: 3, border: 1, numFmt: 0, horizontal: "center", vertical: "center", wrap: false); // SubHeader
        WriteXf(w, font: 4, border: 1, numFmt: 0, horizontal: "center", vertical: "center", wrap: true); // SubHeaderSmall
        foreach (var border in new[] { 2, 3 })
        {
            WriteXf(w, font: 5, border: border, numFmt: 164, horizontal: "center", vertical: "center", wrap: false); // Date
            WriteXf(w, font: 5, border: border, numFmt: 0, horizontal: "center", vertical: "center", wrap: false); // Number
            WriteXf(w, font: 5, border: border, numFmt: 0, horizontal: "center", vertical: "center", wrap: true); // Text
            WriteXf(w, font: 0, border: border, numFmt: 0, horizontal: "center", vertical: "center", wrap: true); // Sign
        }

        WriteXf(w, font: 6, border: 0, numFmt: 0, horizontal: null, vertical: "center", wrap: false); // NoteHeading
        WriteXf(w, font: 1, border: 0, numFmt: 0, horizontal: "right", vertical: "center", wrap: false); // NoteRight
        WriteXf(w, font: 0, border: 0, numFmt: 0, horizontal: "left", vertical: "center", wrap: true); // NoteWrap
        w.WriteEndElement();

        w.WriteStartElement("cellStyles");
        w.WriteAttributeString("count", "1");
        w.WriteStartElement("cellStyle");
        w.WriteAttributeString("name", "Normal");
        w.WriteAttributeString("xfId", "0");
        w.WriteAttributeString("builtinId", "0");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteEndElement();
        w.WriteEndDocument();

        static void WriteFont(XmlWriter w, double size, bool bold, bool italic, bool underline)
        {
            w.WriteStartElement("font");
            foreach (var (on, name) in new[] { (bold, "b"), (italic, "i"), (underline, "u") })
            {
                if (on)
                {
                    w.WriteStartElement(name);
                    w.WriteEndElement();
                }
            }

            w.WriteStartElement("sz");
            w.WriteAttributeString("val", size.ToString(CultureInfo.InvariantCulture));
            w.WriteEndElement();
            w.WriteStartElement("name");
            w.WriteAttributeString("val", "Times New Roman");
            w.WriteEndElement();
            w.WriteStartElement("family");
            w.WriteAttributeString("val", "1");
            w.WriteEndElement();
            w.WriteEndElement();
        }

        static void WriteBorder(XmlWriter w, string? left, string? right, string? top, string? bottom)
        {
            w.WriteStartElement("border");
            foreach (var (side, style) in new[] { ("left", left), ("right", right), ("top", top), ("bottom", bottom), ("diagonal", null) })
            {
                w.WriteStartElement(side);
                if (style is not null)
                {
                    w.WriteAttributeString("style", style);
                    w.WriteStartElement("color");
                    w.WriteAttributeString("indexed", "64");
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        static void WriteXf(XmlWriter w, int font, int border, int numFmt, string? horizontal, string? vertical, bool wrap)
        {
            w.WriteStartElement("xf");
            w.WriteAttributeString("numFmtId", numFmt.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fontId", font.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fillId", "0");
            w.WriteAttributeString("borderId", border.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("xfId", "0");
            if (numFmt != 0)
            {
                w.WriteAttributeString("applyNumberFormat", "1");
            }

            if (font != 0)
            {
                w.WriteAttributeString("applyFont", "1");
            }

            if (border != 0)
            {
                w.WriteAttributeString("applyBorder", "1");
            }

            if (horizontal is not null || vertical is not null || wrap)
            {
                w.WriteAttributeString("applyAlignment", "1");
                w.WriteStartElement("alignment");
                if (horizontal is not null)
                {
                    w.WriteAttributeString("horizontal", horizontal);
                }

                if (vertical is not null)
                {
                    w.WriteAttributeString("vertical", vertical);
                }

                if (wrap)
                {
                    w.WriteAttributeString("wrapText", "1");
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
        }
    }

    private static void WritePart(ZipArchive zip, string name, Action<XmlWriter> write)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, XmlSettings);
        write(writer);
    }
}
