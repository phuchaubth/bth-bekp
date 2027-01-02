using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Consent.Application.Abstractions;

namespace Consent.Infrastructure.Exports;

/// <summary>
/// Đọc một trang tính của file Excel (.xlsx, Office Open XML) bằng thư viện chuẩn của .NET (quyết định 72: nhập danh sách thiết bị).
/// Đọc được file do Excel, LibreOffice, Google Sheets lưu (chuỗi dùng chung, chuỗi trong ô, chữ nhiều định dạng, số, đúng/sai) và
/// file do phần mềm xuất. Chỉ đọc giá trị (công thức lấy kết quả đã tính, không chạy); chặn file độc: giới hạn dung lượng giải nén
/// từng phần, cấm DTD, giới hạn số dòng và số cột.
/// </summary>
internal sealed class XlsxTableReader : ITabularFileReader
{
    /// <summary>Dung lượng giải nén tối đa của một phần trong file (trang tính, chuỗi dùng chung).</summary>
    internal const long MaxPartBytes = 64L * 1024 * 1024;

    /// <summary>Số cột đọc tối đa (cột sau đó bỏ qua): file mẫu có 27 cột.</summary>
    internal const int MaxColumns = 100;

    private const string NotXlsx = "File không phải Excel .xlsx hoặc đã hỏng. Hãy mở bằng Excel rồi lưu lại dạng .xlsx.";
    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // Excel lưu được dạng "Strict Open XML" (ISO/IEC 29500 Strict): cùng cấu trúc, khác vùng tên.
    private const string StrictMainNs = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string StrictRelNs = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private static readonly XmlReaderSettings XmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CloseInput = true,
    };

    public TabularSheet ReadXlsx(ReadOnlyMemory<byte> content, string? sheetName, int maxRows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);
        try
        {
            using var stream = new MemoryStream(content.ToArray(), writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var (sheets, sharedStringsPath) = ReadWorkbook(zip);
            if (sheets.Count == 0)
            {
                throw new TabularFileException("File Excel không có trang tính.");
            }

            var index = sheets.FindIndex(s => string.Equals(s.Name.Trim(), sheetName?.Trim(), StringComparison.OrdinalIgnoreCase));
            var sheet = sheets[index >= 0 ? index : 0];
            var entry = zip.GetEntry(sheet.Path) ?? throw new TabularFileException(NotXlsx);
            var sharedStrings = ReadSharedStrings(zip, sharedStringsPath);
            return new TabularSheet(sheet.Name, ReadRows(entry, sharedStrings, maxRows));
        }
        catch (InvalidDataException ex)
        {
            throw new TabularFileException(NotXlsx, ex);
        }
        catch (XmlException ex)
        {
            throw new TabularFileException(NotXlsx, ex);
        }
    }

    /// <summary>
    /// Các trang tính theo thứ tự trong sổ (tên, đường dẫn phần trong file nén) và đường dẫn phần chuỗi dùng chung (theo quan hệ của
    /// sổ; không có quan hệ thì dùng tên thường gặp xl/sharedStrings.xml).
    /// </summary>
    private static (List<(string Name, string Path)> Sheets, string SharedStringsPath) ReadWorkbook(ZipArchive zip)
    {
        var workbook = zip.GetEntry("xl/workbook.xml") ?? throw new TabularFileException(NotXlsx);
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        var sharedStringsPath = "xl/sharedStrings.xml";
        if (zip.GetEntry("xl/_rels/workbook.xml.rels") is { } rels)
        {
            using var reader = Open(rels);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship"
                    && reader.GetAttribute("Id") is { } id && reader.GetAttribute("Target") is { } target
                    && !string.Equals(reader.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
                {
                    targets[id] = PartPath(target);
                    if (reader.GetAttribute("Type")?.EndsWith("/sharedStrings", StringComparison.Ordinal) == true)
                    {
                        sharedStringsPath = targets[id];
                    }
                }
            }
        }

        var sheets = new List<(string, string)>();
        using (var reader = Open(workbook))
        {
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "sheet" && IsMain(reader))
                {
                    var name = reader.GetAttribute("name") ?? string.Empty;
                    var id = reader.GetAttribute("id", RelNs) ?? reader.GetAttribute("id", StrictRelNs);
                    if (id is not null && targets.TryGetValue(id, out var path))
                    {
                        sheets.Add((name, path));
                    }
                }
            }
        }

        return (sheets, sharedStringsPath);
    }

    private static bool IsMain(XmlReader reader) => reader.NamespaceURI is MainNs or StrictMainNs;

    /// <summary>Đường dẫn phần trong file nén từ Target của quan hệ (tương đối với thư mục xl/ hoặc tuyệt đối từ gốc).</summary>
    private static string PartPath(string target)
    {
        var path = target.Replace('\\', '/');
        if (path.StartsWith('/'))
        {
            return path.TrimStart('/');
        }

        var parts = new List<string> { "xl" };
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }

        return string.Join('/', parts);
    }

    /// <summary>Chuỗi dùng chung: mỗi mục là chữ của các đoạn &lt;t&gt; ghép lại (bỏ phần phiên âm &lt;rPh&gt;).</summary>
    private static List<string> ReadSharedStrings(ZipArchive zip, string path)
    {
        var strings = new List<string>();
        if (zip.GetEntry(path) is not { } entry)
        {
            return strings;
        }

        using var reader = Open(entry);
        reader.Read();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si")
            {
                strings.Add(ReadRichText(reader));
                continue;
            }

            reader.Read();
        }

        return strings;
    }

    /// <summary>
    /// Chữ của phần tử đang đứng (si hoặc is): ghép các &lt;t&gt; (kể cả trong từng đoạn &lt;r&gt;), bỏ phiên âm và định dạng. Con
    /// trỏ dừng ở nút ngay sau thẻ đóng (như <see cref="XmlReader.Skip"/>).
    /// </summary>
    private static string ReadRichText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return string.Empty;
        }

        var depth = reader.Depth;
        var text = new StringBuilder();
        reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (reader.LocalName == "t")
                {
                    text.Append(reader.ReadElementContentAsString());
                    continue;
                }

                if (reader.LocalName is "rPh" or "rPr" or "phoneticPr")
                {
                    reader.Skip();
                    continue;
                }
            }

            reader.Read();
        }

        reader.Read();
        return text.ToString();
    }

    private static List<TabularSheetRow> ReadRows(ZipArchiveEntry entry, List<string> sharedStrings, int maxRows)
    {
        var rows = new List<TabularSheetRow>();
        using var reader = Open(entry);
        var lastRow = 0;
        reader.Read();
        while (!reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "row" || !IsMain(reader))
            {
                reader.Read();
                continue;
            }

            var number = int.TryParse(reader.GetAttribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var r) && r > lastRow
                ? r
                : lastRow + 1;
            lastRow = number;
            var row = new TabularSheetRow(number, ReadRowCells(reader, sharedStrings));
            if (row.IsEmpty)
            {
                continue;
            }

            if (rows.Count == maxRows)
            {
                throw new TabularFileException(string.Create(
                    CultureInfo.InvariantCulture, $"File có quá nhiều dòng (hơn {maxRows} dòng có dữ liệu). Hãy chia thành nhiều file nhỏ hơn."));
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Các ô của dòng đang đứng (con trỏ ở &lt;row&gt;, dừng sau &lt;/row&gt;); vị trí theo tham chiếu ô (B3 là cột 1), ô thiếu tham
    /// chiếu thì nối tiếp ô trước. Ô từ cột thứ <see cref="MaxColumns"/> trở đi bỏ qua.
    /// </summary>
    private static List<object?> ReadRowCells(XmlReader reader, List<string> sharedStrings)
    {
        var cells = new List<object?>();
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return cells;
        }

        var depth = reader.Depth;
        var next = 0;
        reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "c")
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                    continue;
                }

                reader.Read();
                continue;
            }

            var column = ColumnIndex(reader.GetAttribute("r")) ?? next;
            next = column + 1;
            var value = ReadCell(reader, sharedStrings);
            if (column >= MaxColumns || value is null)
            {
                continue;
            }

            while (cells.Count <= column)
            {
                cells.Add(null);
            }

            cells[column] = value;
        }

        reader.Read();
        return cells;
    }

    /// <summary>
    /// Giá trị ô đang đứng (con trỏ ở &lt;c&gt;, dừng sau &lt;/c&gt;) theo kiểu: s (chuỗi dùng chung), inlineStr, str (kết quả công
    /// thức dạng chữ), b (đúng/sai), e (lỗi: bỏ), còn lại là số. Công thức không chạy, chỉ lấy kết quả đã lưu.
    /// </summary>
    private static object? ReadCell(XmlReader reader, List<string> sharedStrings)
    {
        var type = reader.GetAttribute("t");
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return null;
        }

        var depth = reader.Depth;
        string? raw = null;
        string? inline = null;
        reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (reader.LocalName)
                {
                    case "v":
                        raw = reader.ReadElementContentAsString();
                        continue;
                    case "is":
                        inline = ReadRichText(reader);
                        continue;
                    default:
                        reader.Skip();
                        continue;
                }
            }

            reader.Read();
        }

        reader.Read();
        return ToValue(type, raw, inline, sharedStrings);
    }

    private static object? ToValue(string? type, string? raw, string? inline, List<string> sharedStrings) => type switch
    {
        "s" => int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < sharedStrings.Count
            ? sharedStrings[index]
            : null,
        "inlineStr" => inline,
        "str" or "d" => raw,
        "b" => raw is null ? null : raw.Trim() == "1",
        "e" => null,
        _ => raw is null ? null
            : double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number
            : raw,
    };

    /// <summary>Số thứ tự cột (A là 0) từ tham chiếu ô như "AB12"; không đọc được thì null.</summary>
    internal static int? ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return null;
        }

        var index = 0;
        var letters = 0;
        foreach (var c in reference)
        {
            var upper = char.ToUpperInvariant(c);
            if (upper is < 'A' or > 'Z')
            {
                break;
            }

            index = (index * 26) + (upper - 'A' + 1);
            letters++;
            if (letters > 3)
            {
                return null;
            }
        }

        return letters == 0 ? null : index - 1;
    }

    private static XmlReader Open(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxPartBytes)
        {
            throw new TabularFileException("File Excel quá lớn sau khi giải nén.");
        }

        return XmlReader.Create(new LimitedStream(entry.Open(), MaxPartBytes), XmlSettings);
    }

    /// <summary>Luồng đọc dừng (báo lỗi) khi vượt số byte cho phép: chặn file nén khai sai dung lượng.</summary>
    private sealed class LimitedStream(Stream inner, long limit) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            _read += read;
            return _read > limit ? throw new TabularFileException("File Excel quá lớn sau khi giải nén.") : read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
