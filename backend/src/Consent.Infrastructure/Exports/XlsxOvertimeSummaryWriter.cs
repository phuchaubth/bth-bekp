using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Consent.Application.Attendance;

namespace Consent.Infrastructure.Exports;

/// <summary>
/// Xuất bảng tổng hợp làm thêm giờ của một khoa/phòng ra Excel (.xlsx) cùng khung bản in PDF (quyết định 81d): một trang tính A4 ngang;
/// đầu trang có cơ quan chủ quản, tên bệnh viện, quốc hiệu; tên bảng, khoa/phòng và kỳ chấm công, dòng chữ đỏ khi bảng chưa chốt; bảng ba
/// dòng tiêu đề (in lặp ở mỗi trang), mỗi người một dòng, giờ ghi dạng số (2,75 là 2 giờ 45 phút) để Phòng Tài chính – Kế toán tính tiếp
/// được; dòng cộng; ghi chú cách tính; chỗ ký các chức danh; chân trang ghi người xuất và số trang. Không in logo (logo chỉ có trên PDF).
/// Ghi bằng thư viện chuẩn của .NET như các file Excel khác; chữ ghi dạng văn bản nên Excel không coi là công thức.
/// </summary>
internal sealed class XlsxOvertimeSummaryWriter : IOvertimeSummaryWorkbookWriter
{
    public const string SheetName = "Tổng hợp làm thêm giờ";

    /// <summary>Dòng tiêu đề bảng đầu tiên; ba dòng tiêu đề (8, 9, 10) in lặp ở mỗi trang.</summary>
    internal const int HeaderRow = 8;

    /// <summary>Dòng người đầu tiên của bảng.</summary>
    internal const int FirstDataRow = HeaderRow + 3;

    /// <summary>Cột cuối M (đánh số từ 0): STT, họ và tên, chức danh, 9 cột giờ, ghi chú.</summary>
    internal const int LastColumn = 12;

    /// <summary>Cột giờ đầu tiên (D).</summary>
    internal const int FirstHourColumn = 3;

    /// <summary>Số cột giờ: 6 loại, cộng thanh toán, nghỉ bù, tổng cộng.</summary>
    internal const int HourColumns = 9;

    /// <summary>Dòng trống để ký dưới chức danh.</summary>
    internal const double SignatureSpace = 60;

    /// <summary>Chiều cao tối đa Excel cho phép của một dòng (điểm).</summary>
    internal const double MaxRowHeight = 409;

    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Độ rộng cột A–M (ký tự): cột giờ đủ cho "200,75".</summary>
    internal static readonly double[] Widths = [5.5, 28, 16, 9.5, 9.5, 9.5, 9.5, 9.5, 9.5, 9.5, 9.5, 9.5, 24];

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        CloseOutput = false,
    };

    /// <summary>Kiểu ô trong styles.xml (thứ tự theo cellXfs).</summary>
    internal enum Style
    {
        Normal = 0,

        /// <summary>Cơ quan chủ quản: canh giữa.</summary>
        Unit = 1,

        /// <summary>Tên bệnh viện, quốc hiệu, tiêu ngữ: đậm, canh giữa.</summary>
        UnitBold = 2,

        Title = 3,

        /// <summary>Khoa/phòng và kỳ chấm công: đậm, canh giữa.</summary>
        Subtitle = 4,

        /// <summary>Bảng chưa chốt: chữ đỏ đậm.</summary>
        Status = 5,

        /// <summary>"Đơn vị tính": nghiêng, nhỏ, canh phải.</summary>
        UnitNote = 6,

        /// <summary>Tiêu đề bảng: đậm, kẻ ô, tô nền, canh giữa, xuống dòng.</summary>
        Header = 7,

        /// <summary>Số thứ tự: kẻ ô, canh giữa.</summary>
        Number = 8,

        /// <summary>Họ tên, chức danh: kẻ ô, xuống dòng.</summary>
        Text = 9,

        /// <summary>Số giờ: kẻ ô, canh phải.</summary>
        Hours = 10,

        /// <summary>Cột Tổng cộng: số giờ in đậm.</summary>
        HoursBold = 11,

        /// <summary>Ghi chú của dòng: chữ nhỏ, kẻ ô, xuống dòng.</summary>
        RowNote = 12,

        /// <summary>Chữ "Cộng" của dòng cộng: đậm, kẻ ô, tô nền.</summary>
        TotalLabel = 13,

        /// <summary>Số giờ dòng cộng: đậm, kẻ ô, tô nền.</summary>
        TotalHours = 14,

        /// <summary>Ô trống dòng cộng: kẻ ô, tô nền.</summary>
        TotalBlank = 15,

        /// <summary>Kỳ chưa có đề nghị nào được duyệt: nghiêng, kẻ ô.</summary>
        Empty = 16,

        /// <summary>Ghi chú cách tính dưới bảng: nghiêng, nhỏ, xám, xuống dòng.</summary>
        Note = 17,

        /// <summary>Chức danh ký: đậm, canh giữa.</summary>
        SignTitle = 18,

        /// <summary>"(Ký, ghi rõ họ tên)": nghiêng, canh giữa.</summary>
        SignHint = 19,
    }

    internal sealed record Cell(int Column, object? Value, Style Style);

    internal sealed record Row(int Number, IReadOnlyList<Cell> Cells, double? Height = null);

    public byte[] Write(OvertimeSummaryDocument document)
    {
        var (rows, merges) = Layout(document);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
        {
            WritePart(zip, "[Content_Types].xml", WriteContentTypes);
            WritePart(zip, "_rels/.rels", w => WriteRelationships(w,
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml")));
            WritePart(zip, "xl/_rels/workbook.xml.rels", w => WriteRelationships(w,
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", "worksheets/sheet1.xml"),
                ("rId2", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml")));
            WritePart(zip, "xl/workbook.xml", WriteWorkbook);
            WritePart(zip, "xl/styles.xml", WriteStyles);
            WritePart(zip, "xl/worksheets/sheet1.xml", w => WriteSheet(w, rows, merges, document.PrintedText));
        }

        return output.ToArray();
    }

    /// <summary>Các dòng của trang tính và vùng gộp ô; tách riêng để test xem được nội dung.</summary>
    internal static (IReadOnlyList<Row> Rows, IReadOnlyList<string> Merges) Layout(OvertimeSummaryDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var rows = new List<Row>();
        var merges = new List<string>();

        // Đầu trang: cơ quan chủ quản, tên bệnh viện bên trái (A–E); quốc hiệu, tiêu ngữ bên phải (H–M).
        rows.Add(new Row(1, [new Cell(0, document.ParentAgency.ToUpper(Vietnamese), Style.Unit), new Cell(7, "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", Style.UnitBold)], 16));
        rows.Add(new Row(2, [new Cell(0, document.HospitalName.ToUpper(Vietnamese), Style.UnitBold), new Cell(7, "Độc lập - Tự do - Hạnh phúc", Style.UnitBold)], 16));
        merges.AddRange([Range(0, 4, 1), Range(7, LastColumn, 1), Range(0, 4, 2), Range(7, LastColumn, 2)]);
        rows.Add(new Row(3, [], 8));
        rows.Add(new Row(4, [new Cell(0, document.Title, Style.Title)], 22));
        rows.Add(new Row(5, [new Cell(0, document.Subtitle, Style.Subtitle)], Math.Max(18, 16 * Lines(document.Subtitle, TotalWidth))));
        rows.Add(document.StatusText is { Length: > 0 } status
            ? new Row(6, [new Cell(0, status, Style.Status)], Math.Max(18, 15 * Lines(status, TotalWidth)))
            : new Row(6, [], 6));
        rows.Add(new Row(7, [new Cell(0, "Đơn vị tính: giờ (2,75 là 2 giờ 45 phút)", Style.UnitNote)], 15));
        merges.AddRange([Range(0, LastColumn, 4), Range(0, LastColumn, 5), Range(0, LastColumn, 6), Range(0, LastColumn, 7)]);

        AddHeader(rows, merges);

        var number = FirstDataRow;
        if (document.Rows.Count == 0)
        {
            rows.Add(new Row(number, [.. Span(0, LastColumn, "Chưa có đề nghị làm thêm giờ được duyệt trong kỳ.", Style.Empty)], 20));
            merges.Add(Range(0, LastColumn, number));
            number++;
        }

        foreach (var data in document.Rows)
        {
            rows.Add(DataRow(number, data));
            number++;
        }

        var totals = document.Totals;
        rows.Add(new Row(
            number,
            [
                .. Span(0, 2, totals.FullName, Style.TotalLabel),
                .. Enumerable.Range(0, HourColumns).Select(i => new Cell(FirstHourColumn + i, HourAt(totals, i), Style.TotalHours)),
                new Cell(LastColumn, null, Style.TotalBlank),
            ],
            18));
        merges.Add(Range(0, 2, number));
        number += 2;

        foreach (var note in document.Notes)
        {
            rows.Add(new Row(number, [new Cell(0, note, Style.Note)], Math.Max(14, 13 * Lines(note, TotalWidth * 1.15))));
            merges.Add(Range(0, LastColumn, number));
            number++;
        }

        if (document.Signers.Count > 0)
        {
            number++;
            var groups = SignerGroups(document.Signers.Count);
            rows.Add(new Row(number, [.. groups.Select((g, i) => new Cell(g.First, document.Signers[i], Style.SignTitle))], 16));
            rows.Add(new Row(number + 1, [.. groups.Select(g => new Cell(g.First, "(Ký, ghi rõ họ tên)", Style.SignHint))], 16));
            rows.Add(new Row(number + 2, [], SignatureSpace));
            foreach (var (first, last) in groups.Where(g => g.Last > g.First))
            {
                merges.Add(Range(first, last, number));
                merges.Add(Range(first, last, number + 1));
            }
        }

        return (rows, merges);
    }

    /// <summary>
    /// Chia các cột A–M thành nhóm liền nhau cho từng chức danh ký, độ rộng gần bằng nhau (mỗi nhóm ít nhất một cột).
    /// </summary>
    internal static IReadOnlyList<(int First, int Last)> SignerGroups(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, LastColumn + 1);
        var groups = new List<(int First, int Last)>();
        var first = 0;
        var before = 0d;
        for (var k = 1; k < count; k++)
        {
            var target = TotalWidth * k / count;
            var best = first;
            var bestGap = double.MaxValue;
            var width = before;
            for (var c = first; c <= LastColumn - (count - k); c++)
            {
                width += Widths[c];
                var gap = Math.Abs(width - target);
                if (gap < bestGap)
                {
                    (best, bestGap) = (c, gap);
                }
            }

            groups.Add((first, best));
            before += Widths[first..(best + 1)].Sum();
            first = best + 1;
        }

        groups.Add((first, LastColumn));
        return groups;
    }

    private static double TotalWidth => Widths.Sum();

    /// <summary>
    /// Ba dòng tiêu đề như bản PDF: STT, Họ và tên, Chức danh, Nghỉ bù, Tổng cộng, Ghi chú gộp dọc; "Làm thêm giờ được thanh toán" gộp ngang
    /// 7 cột; dưới đó ba loại ngày (mỗi loại gộp 2 cột ban ngày, ban đêm) và cột Cộng. Mọi ô cùng kiểu để kẻ đủ viền ô gộp.
    /// </summary>
    private static void AddHeader(List<Row> rows, List<string> merges)
    {
        var first = new Dictionary<int, string>
        {
            [0] = "STT", [1] = "Họ và tên", [2] = "Chức danh", [3] = "Làm thêm giờ được thanh toán", [10] = "Nghỉ bù", [11] = "Tổng cộng", [12] = "Ghi chú",
        };
        var second = new Dictionary<int, string> { [3] = "Ngày thường", [5] = "Ngày nghỉ hằng tuần", [7] = "Ngày lễ, Tết", [9] = "Cộng" };
        var third = Enumerable.Range(0, 6).ToDictionary(i => FirstHourColumn + i, i => i % 2 == 0 ? "Ban ngày" : "Ban đêm");
        foreach (var (offset, texts, height) in new[] { (0, first, 18d), (1, second, 30d), (2, third, 18d) })
        {
            rows.Add(new Row(
                HeaderRow + offset,
                [.. Enumerable.Range(0, LastColumn + 1).Select(c => new Cell(c, texts.GetValueOrDefault(c), Style.Header))],
                height));
        }

        var (top, middle, bottom) = (HeaderRow, HeaderRow + 1, HeaderRow + 2);
        merges.AddRange(
        [
            Block(0, 0, top, bottom), Block(1, 1, top, bottom), Block(2, 2, top, bottom), Range(3, 9, top),
            Block(10, 10, top, bottom), Block(11, 11, top, bottom), Block(12, 12, top, bottom),
            Range(3, 4, middle), Range(5, 6, middle), Range(7, 8, middle), Block(9, 9, middle, bottom),
        ]);
    }

    /// <summary>Một người: số thứ tự ghi dạng số, giờ ghi dạng số (trống khi không có), cột Tổng cộng in đậm.</summary>
    private static Row DataRow(int number, OvertimeSummaryDocumentRow data)
    {
        object? order = int.TryParse(data.Number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : data.Number;
        var lines = new[] { Lines(data.FullName, Widths[1]), Lines(data.Title, Widths[2]), Lines(data.Note, Widths[LastColumn] * 1.2) }.Max();
        return new Row(
            number,
            [
                new Cell(0, order, Style.Number),
                new Cell(1, data.FullName, Style.Text),
                new Cell(2, data.Title, Style.Text),
                .. Enumerable.Range(0, HourColumns).Select(i => new Cell(
                    FirstHourColumn + i, HourAt(data, i), i == HourColumns - 1 ? Style.HoursBold : Style.Hours)),
                new Cell(LastColumn, data.Note, Style.RowNote),
            ],
            Math.Min(MaxRowHeight, Math.Max(18, (14 * lines) + 4)));
    }

    private static decimal? HourAt(OvertimeSummaryDocumentRow row, int index) => index < row.Hours.Count ? row.Hours[index] : null;

    /// <summary>Ô đầu vùng gộp có giá trị, các ô còn lại trống nhưng cùng kiểu (để kẻ đủ viền).</summary>
    private static IEnumerable<Cell> Span(int from, int to, object? value, Style style) =>
        Enumerable.Range(from, to - from + 1).Select(c => new Cell(c, c == from ? value : null, style));

    /// <summary>Số dòng chữ ước lượng khi xuống dòng trong ô rộng <paramref name="width"/> ký tự (ô gộp không tự giãn khi mở file).</summary>
    private static int Lines(string? text, double width)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var perLine = Math.Max(1, (int)Math.Floor(width));
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / (double)perLine)));
    }

    private static string Range(int fromColumn, int toColumn, int row) => Block(fromColumn, toColumn, row, row);

    private static string Block(int fromColumn, int toColumn, int fromRow, int toRow) => string.Create(
        CultureInfo.InvariantCulture,
        $"{XlsxTabularFileWriter.ColumnName(fromColumn)}{fromRow}:{XlsxTabularFileWriter.ColumnName(toColumn)}{toRow}");

    private static void WriteSheet(XmlWriter w, IReadOnlyList<Row> rows, IReadOnlyList<string> merges, string printedText)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("worksheet", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);

        // In vừa chiều ngang một trang A4 ngang, chiều cao tùy số người.
        w.WriteStartElement("sheetPr");
        w.WriteStartElement("pageSetUpPr");
        w.WriteAttributeString("fitToPage", "1");
        w.WriteEndElement();
        w.WriteEndElement();

        // Tắt đường lưới: chỉ bảng có viền như bản in.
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

        w.WriteStartElement("printOptions");
        w.WriteAttributeString("horizontalCentered", "1");
        w.WriteEndElement();
        w.WriteStartElement("pageMargins");
        foreach (var (name, value) in new[] { ("left", "0.4"), ("right", "0.4"), ("top", "0.4"), ("bottom", "0.55"), ("header", "0.2"), ("footer", "0.25") })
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

        // Chân trang: người xuất bên trái, số trang bên phải.
        w.WriteStartElement("headerFooter");
        w.WriteElementString("oddFooter", MainNs, Footer(printedText));
        w.WriteEndElement();

        w.WriteEndElement(); // worksheet
        w.WriteEndDocument();
    }

    /// <summary>
    /// Mã chân trang của Excel: "&amp;L" trái, "&amp;R" phải, "&amp;P/&amp;N" trang/tổng số trang; dấu "&amp;" trong chữ viết thành
    /// "&amp;&amp;". Excel giới hạn 255 ký tự nên chữ quá dài được cắt bớt.
    /// </summary>
    internal static string Footer(string printedText)
    {
        var text = XlsxTabularFileWriter.CleanText(printedText);
        if (text.Length > 200)
        {
            text = text[..200];
        }

        return $"&L{text.Replace("&", "&&", StringComparison.Ordinal)}&RTrang &P/&N";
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
            case int number:
                WriteNumber(w, number.ToString(CultureInfo.InvariantCulture));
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

    /// <summary>Một trang tính; vùng in lặp lại ba dòng tiêu đề bảng ở mỗi trang.</summary>
    private static void WriteWorkbook(XmlWriter w)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("workbook", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);
        w.WriteStartElement("sheets");
        w.WriteStartElement("sheet");
        w.WriteAttributeString("name", SheetName);
        w.WriteAttributeString("sheetId", "1");
        w.WriteAttributeString("id", RelNs, "rId1");
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteStartElement("definedNames");
        w.WriteStartElement("definedName");
        w.WriteAttributeString("name", "_xlnm.Print_Titles");
        w.WriteAttributeString("localSheetId", "0");
        w.WriteString(string.Create(CultureInfo.InvariantCulture, $"'{SheetName}'!${HeaderRow}:${HeaderRow + 2}"));
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndDocument();
    }

    private static void WriteContentTypes(XmlWriter w)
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

        foreach (var (part, type) in new[]
                 {
                     ("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
                     ("/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"),
                     ("/xl/worksheets/sheet1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"),
                 })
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
    /// Phông Times New Roman: 0 thường 11, 1 đậm 11, 2 đậm 14 (tên bảng), 3 đậm 12, 4 đậm 11 đỏ (chưa chốt), 5 nghiêng 9 xám, 6 đậm 10,
    /// 7 thường 10, 8 thường 9, 9 nghiêng 10, 10 nghiêng 11. Nền 2: xanh xám nhạt như bản PDF. Viền 1: kẻ mảnh bốn cạnh.
    /// </summary>
    private static void WriteStyles(XmlWriter w)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("styleSheet", MainNs);

        w.WriteStartElement("fonts");
        w.WriteAttributeString("count", "11");
        WriteFont(w, 11, bold: false, italic: false, color: null);
        WriteFont(w, 11, bold: true, italic: false, color: null);
        WriteFont(w, 14, bold: true, italic: false, color: null);
        WriteFont(w, 12, bold: true, italic: false, color: null);
        WriteFont(w, 11, bold: true, italic: false, color: "FFB42318");
        WriteFont(w, 9, bold: false, italic: true, color: "FF555D6B");
        WriteFont(w, 10, bold: true, italic: false, color: null);
        WriteFont(w, 10, bold: false, italic: false, color: null);
        WriteFont(w, 9, bold: false, italic: false, color: null);
        WriteFont(w, 10, bold: false, italic: true, color: null);
        WriteFont(w, 11, bold: false, italic: true, color: null);
        w.WriteEndElement();

        w.WriteStartElement("fills");
        w.WriteAttributeString("count", "3");
        WriteFill(w, "none", null);
        WriteFill(w, "gray125", null);
        WriteFill(w, "solid", "FFEEF2F2");
        w.WriteEndElement();

        w.WriteStartElement("borders");
        w.WriteAttributeString("count", "2");
        WriteBorder(w, thin: false);
        WriteBorder(w, thin: true);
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
        w.WriteAttributeString("count", "20");
        WriteXf(w, font: 0, fill: 0, border: 0, horizontal: null, wrap: false); // Normal
        WriteXf(w, font: 0, fill: 0, border: 0, horizontal: "center", wrap: false); // Unit
        WriteXf(w, font: 1, fill: 0, border: 0, horizontal: "center", wrap: false); // UnitBold
        WriteXf(w, font: 2, fill: 0, border: 0, horizontal: "center", wrap: false); // Title
        WriteXf(w, font: 3, fill: 0, border: 0, horizontal: "center", wrap: true); // Subtitle
        WriteXf(w, font: 4, fill: 0, border: 0, horizontal: "center", wrap: true); // Status
        WriteXf(w, font: 5, fill: 0, border: 0, horizontal: "right", wrap: false); // UnitNote
        WriteXf(w, font: 6, fill: 2, border: 1, horizontal: "center", wrap: true); // Header
        WriteXf(w, font: 7, fill: 0, border: 1, horizontal: "center", wrap: false); // Number
        WriteXf(w, font: 7, fill: 0, border: 1, horizontal: "left", wrap: true); // Text
        WriteXf(w, font: 7, fill: 0, border: 1, horizontal: "right", wrap: false); // Hours
        WriteXf(w, font: 6, fill: 0, border: 1, horizontal: "right", wrap: false); // HoursBold
        WriteXf(w, font: 8, fill: 0, border: 1, horizontal: "left", wrap: true); // RowNote
        WriteXf(w, font: 6, fill: 2, border: 1, horizontal: "center", wrap: false); // TotalLabel
        WriteXf(w, font: 6, fill: 2, border: 1, horizontal: "right", wrap: false); // TotalHours
        WriteXf(w, font: 7, fill: 2, border: 1, horizontal: null, wrap: false); // TotalBlank
        WriteXf(w, font: 9, fill: 0, border: 1, horizontal: "center", wrap: false); // Empty
        WriteXf(w, font: 5, fill: 0, border: 0, horizontal: "left", wrap: true); // Note
        WriteXf(w, font: 1, fill: 0, border: 0, horizontal: "center", wrap: true); // SignTitle
        WriteXf(w, font: 10, fill: 0, border: 0, horizontal: "center", wrap: false); // SignHint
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

        static void WriteFont(XmlWriter w, double size, bool bold, bool italic, string? color)
        {
            w.WriteStartElement("font");
            foreach (var (on, name) in new[] { (bold, "b"), (italic, "i") })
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
            if (color is not null)
            {
                w.WriteStartElement("color");
                w.WriteAttributeString("rgb", color);
                w.WriteEndElement();
            }

            w.WriteStartElement("name");
            w.WriteAttributeString("val", "Times New Roman");
            w.WriteEndElement();
            w.WriteStartElement("family");
            w.WriteAttributeString("val", "1");
            w.WriteEndElement();
            w.WriteEndElement();
        }

        static void WriteFill(XmlWriter w, string pattern, string? rgb)
        {
            w.WriteStartElement("fill");
            w.WriteStartElement("patternFill");
            w.WriteAttributeString("patternType", pattern);
            if (rgb is not null)
            {
                w.WriteStartElement("fgColor");
                w.WriteAttributeString("rgb", rgb);
                w.WriteEndElement();
                w.WriteStartElement("bgColor");
                w.WriteAttributeString("indexed", "64");
                w.WriteEndElement();
            }

            w.WriteEndElement();
            w.WriteEndElement();
        }

        static void WriteBorder(XmlWriter w, bool thin)
        {
            w.WriteStartElement("border");
            foreach (var side in new[] { "left", "right", "top", "bottom", "diagonal" })
            {
                w.WriteStartElement(side);
                if (thin && side != "diagonal")
                {
                    w.WriteAttributeString("style", "thin");
                    w.WriteStartElement("color");
                    w.WriteAttributeString("indexed", "64");
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        static void WriteXf(XmlWriter w, int font, int fill, int border, string? horizontal, bool wrap)
        {
            w.WriteStartElement("xf");
            w.WriteAttributeString("numFmtId", "0");
            w.WriteAttributeString("fontId", font.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fillId", fill.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("borderId", border.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("xfId", "0");
            if (font != 0)
            {
                w.WriteAttributeString("applyFont", "1");
            }

            if (fill != 0)
            {
                w.WriteAttributeString("applyFill", "1");
            }

            if (border != 0)
            {
                w.WriteAttributeString("applyBorder", "1");
            }

            w.WriteAttributeString("applyAlignment", "1");
            w.WriteStartElement("alignment");
            if (horizontal is not null)
            {
                w.WriteAttributeString("horizontal", horizontal);
            }

            w.WriteAttributeString("vertical", "center");
            if (wrap)
            {
                w.WriteAttributeString("wrapText", "1");
            }

            w.WriteEndElement();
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
