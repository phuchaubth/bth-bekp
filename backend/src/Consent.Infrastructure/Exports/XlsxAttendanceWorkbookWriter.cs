using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Consent.Application.Attendance;
using Consent.Domain.Attendance;

namespace Consent.Infrastructure.Exports;

/// <summary>
/// Xuất bảng chấm công ra Excel (.xlsx) theo mẫu của Phòng Tổ chức cán bộ (quyết định 81a). Trang "Bảng chấm công" xếp liên tiếp các khối
/// khoa/phòng như trang Link của mẫu: tên đơn vị, tên khoa, tháng (B4) và năm (B5), tiêu đề BẢNG CHẤM CÔNG THÁNG m NĂM y, mỗi ngày của
/// kỳ hai cột Sáng, Chiều với ngày, thứ; nhân viên từ dòng 10; 14 cột tổng (BK..BX khi kỳ 30 ngày) bằng công thức COUNTIF theo nhóm ký hiệu
/// của danh mục như mẫu, có sẵn giá trị. Cuối khối có chỗ ký Người chấm công, Trưởng khoa/phòng; khoa sau sang trang in mới. Trang
/// "Ký hiệu": ký hiệu, nội dung, cột tổng được tính vào. Ghi bằng thư viện chuẩn của .NET như các file Excel khác.
/// </summary>
internal sealed class XlsxAttendanceWorkbookWriter : IAttendanceWorkbookWriter
{
    public const string SheetName = "Bảng chấm công";

    public const string SymbolSheetName = "Ký hiệu";

    /// <summary>Dòng đầu của khối đầu tiên: như mẫu, tên đơn vị ở dòng 2, tháng ở B4, năm ở B5, nhân viên từ dòng 10.</summary>
    public const int FirstBlockRow = 2;

    /// <summary>Số dòng tiêu đề của khối: tên đơn vị, tên khoa, kỳ, tiêu đề, ngày, thứ, buổi, ngày từng cột.</summary>
    public const int HeaderRows = 8;

    /// <summary>Số dòng từ dòng ký tên cuối khối đến khối sau (chỗ ký).</summary>
    public const int SignatureSpace = 4;

    /// <summary>Cột ngày đầu tiên (C, đánh số từ 0).</summary>
    public const int FirstDayColumn = 2;

    /// <summary>Số ngày (8 ngày, 16 cột) của mỗi chỗ ký cuối khối.</summary>
    private const int SignatureDays = 8;

    /// <summary>Các cột tổng theo thứ tự của mẫu (BK..BX khi kỳ 30 ngày).</summary>
    internal static readonly TotalColumn[] TotalColumns =
    [
        new(TotalKind.Paid, null, "Tổng ngày công hưởng lương", t => t.Paid),
        new(TotalKind.Category, AttendanceCategory.TimeWork, "Ngày công hưởng lương thời gian", t => t.TimeWork),
        new(TotalKind.Category, AttendanceCategory.Duty24, "Số ngày công trực 24/24", t => t.Duty24),
        new(TotalKind.Category, AttendanceCategory.DutyShift, "Số ngày công trực ca 1,2", t => t.DutyShift),
        new(TotalKind.Category, AttendanceCategory.CompensatoryRest, "Số ngày nghỉ bù, bù lễ (B) 24/24", t => t.CompensatoryRest),
        new(TotalKind.Category, AttendanceCategory.PaidPersonalLeave, "Nghỉ việc riêng hưởng nguyên lương (TN,C,Đg,T,...)", t => t.PaidPersonalLeave),
        new(TotalKind.Category, AttendanceCategory.PaidOther, "Số ngày hội nghị, công tác, ngày lễ, ngày học tham gia công tác", t => t.PaidOther),
        new(TotalKind.Category, AttendanceCategory.StudyNoWork, "Số ngày đi học không làm việc", t => t.StudyNoWork),
        new(TotalKind.Unpaid, null, "Tổng ngày công nghỉ không lương", t => t.Unpaid),
        new(TotalKind.Category, AttendanceCategory.UnpaidLeave, "Công nghỉ việc riêng không lương", t => t.UnpaidLeave),
        new(TotalKind.Category, AttendanceCategory.SocialInsurance, "Công nghỉ việc hưởng BHXH (TS, DS, ỐM,C.ỐM, KT..), ĐT.covid", t => t.SocialInsurance),
        new(TotalKind.NotCountedForBonus, null, "Tổng ngày công không tính TNTT", t => t.NotCountedForBonus),
        new(TotalKind.MealAllowance, null, "Ngày công hưởng phụ cấp cơm, xăng xe", t => t.MealAllowance),
        new(TotalKind.Hazard, null, "Ngày công hưởng phụ cấp độc hại Hiện vật", t => t.Hazard),
    ];

    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Định dạng số ngày không tính thu nhập tăng thêm như mẫu: hai chữ số thập phân, số 0 hiện dấu gạch.</summary>
    internal const string BonusDaysFormat = "_-* #,##0.00_-;\\-* #,##0.00_-;_-* \"-\"??_-;_-@_-";

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private static readonly DateOnly ExcelEpoch = new(1899, 12, 30);

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        CloseOutput = false,
    };

    internal enum TotalKind
    {
        Paid,
        Category,
        Unpaid,
        NotCountedForBonus,
        MealAllowance,
        Hazard,
    }

    /// <summary>Kiểu ô trong styles.xml (thứ tự theo cellXfs).</summary>
    internal enum Style
    {
        Normal = 0,
        Hospital = 1,
        Title = 2,
        Note = 3,
        MonthYear = 4,
        HeaderMain = 5,
        DayDate = 6,
        DayDateOff = 7,
        DayWeekday = 8,
        DayWeekdayOff = 9,
        DayHalf = 10,
        DayHalfOff = 11,
        DaySmallDate = 12,
        DaySmallDateOff = 13,
        TotalPaidHeader = 14,
        TotalGroupPaid = 15,
        TotalGroupUnpaid = 16,
        TotalSubHeader = 17,
        TotalNotCounted = 18,
        TotalAllowance = 19,
        Stt = 20,
        Name = 21,
        Code = 22,
        CodeOff = 23,
        Total = 24,
        SignTitle = 25,
        SignNote = 26,
        LegendTitle = 27,
        LegendHeader = 28,
        LegendCode = 29,
        LegendText = 30,
        HeaderBlank = 31,

        // Trang TH1, TH2 (thu nhập tăng thêm, quyết định 81e).
        BonusUnit = 32,
        BonusUnitBold = 33,
        BonusTitle = 34,
        BonusLine = 35,
        BonusStatus = 36,
        BonusGroup = 37,
        BonusHeader = 38,
        BonusHeaderPlain = 39,
        BonusStt = 40,
        BonusText = 41,
        BonusCenter = 42,
        BonusRate = 43,
        BonusDays = 44,
        BonusPlain = 45,
        BonusSummaryLabel = 46,
        BonusSummaryValue = 47,
        BonusSummaryValueBold = 48,
        BonusNote = 49,
        BonusDate = 50,
        BonusEmpty = 51,
    }

    internal sealed record TotalColumn(TotalKind Kind, AttendanceCategory? Category, string Header, Func<AttendanceTotals, decimal> Value);

    /// <summary>Công thức (không có dấu = đầu) kèm giá trị tính sẵn để file mở ra thấy số ngay.</summary>
    internal sealed record Formula(string Text, decimal Value);

    internal sealed record Cell(object? Value, Style Style);

    /// <summary>Nội dung một trang tính: ô theo dòng, cột (đánh số dòng từ 1, cột từ 0), vùng gộp, chiều cao dòng, chỗ sang trang.</summary>
    internal sealed class SheetModel
    {
        public SortedDictionary<int, SortedDictionary<int, Cell>> Rows { get; } = [];

        public List<string> Merges { get; } = [];

        public Dictionary<int, double> Heights { get; } = [];

        /// <summary>Dòng bắt đầu trang in mới (sang trang ngay trên dòng này).</summary>
        public List<int> PageBreaks { get; } = [];

        public double[] Widths { get; init; } = [];

        /// <summary>Cột ẩn (đánh số từ 0).</summary>
        public IReadOnlySet<int> HiddenColumns { get; init; } = new HashSet<int>();

        /// <summary>Tắt đường lưới: chỉ bảng có viền như bản in.</summary>
        public bool HideGridLines { get; init; }

        /// <summary>Lề in (inch): trái, phải, trên, dưới; null là lề mặc định của bảng chấm công.</summary>
        public (double Left, double Right, double Top, double Bottom)? Margins { get; init; }

        /// <summary>Chân trang in (mã chân trang của Excel); null là không có.</summary>
        public string? Footer { get; init; }

        public Cell? Get(int row, int column) =>
            Rows.TryGetValue(row, out var cells) && cells.TryGetValue(column, out var cell) ? cell : null;

        public void Put(int row, int column, object? value, Style style)
        {
            if (!Rows.TryGetValue(row, out var cells))
            {
                cells = [];
                Rows[row] = cells;
            }

            cells[column] = new Cell(value, style);
        }

        /// <summary>Gộp ô: giá trị ở ô đầu, mọi ô của vùng cùng kiểu (viền của vùng gộp lấy theo từng ô).</summary>
        public void Merge(int row1, int column1, int row2, int column2, object? value, Style style)
        {
            for (var r = row1; r <= row2; r++)
            {
                for (var c = column1; c <= column2; c++)
                {
                    Put(r, c, r == row1 && c == column1 ? value : null, style);
                }
            }

            if (row1 != row2 || column1 != column2)
            {
                Merges.Add($"{Ref(row1, column1)}:{Ref(row2, column2)}");
            }
        }
    }

    /// <summary>Vị trí của một khối trên trang tính (để test và in lặp tiêu đề).</summary>
    internal sealed record BlockPosition(int Top, int FirstStaffRow, int FirstTotalColumn, int LastDayColumn);

    public byte[] Write(AttendanceWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        if (workbook.Blocks.Count == 0)
        {
            throw new ArgumentException("Cần ít nhất một bảng chấm công.", nameof(workbook));
        }

        var (main, positions) = Layout(workbook);
        var legend = SymbolLayout(workbook);
        var single = workbook.Blocks.Count == 1;
        // Một khoa: cố định cột Stt, Họ tên và các dòng tiêu đề; nhiều khoa: chỉ cố định hai cột đầu.
        var freezeRows = single ? positions[0].FirstStaffRow - 1 : 0;
        var parts = new List<SheetPart>
        {
            new(SheetName, main, FreezeColumns: 2, freezeRows, LandscapeA3: true),
            new(SymbolSheetName, legend, FreezeColumns: 0, FreezeRows: 2, LandscapeA3: false),
        };
        var names = new List<DefinedName>();
        if (single)
        {
            names.Add(new DefinedName(
                "_xlnm.Print_Titles",
                0,
                string.Create(CultureInfo.InvariantCulture, $"'{SheetName}'!${positions[0].Top + 4}:${positions[0].FirstStaffRow - 1}")));
        }

        if (workbook.Bonus is { } bonus)
        {
            XlsxBonusWorkbookWriter.AddSheets(bonus, parts, names);
        }

        return WritePackage(parts, names);
    }

    /// <summary>Một trang tính của file: tên, nội dung, cột và dòng cố định, khổ in (A3 ngang hoặc A4 dọc).</summary>
    internal sealed record SheetPart(string Name, SheetModel Model, int FreezeColumns, int FreezeRows, bool LandscapeA3);

    /// <summary>Tên định nghĩa của một trang tính (in lặp tiêu đề, vùng in); <paramref name="SheetIndex"/> đánh số từ 0.</summary>
    internal sealed record DefinedName(string Name, int SheetIndex, string Value);

    /// <summary>Ghi file .xlsx gồm các trang tính theo thứ tự, dùng chung bảng kiểu ô của bảng chấm công.</summary>
    internal static byte[] WritePackage(IReadOnlyList<SheetPart> parts, IReadOnlyList<DefinedName> names)
    {
        const string worksheet = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
        {
            WritePart(zip, "[Content_Types].xml", w => WriteContentTypes(w, parts.Count));
            WritePart(zip, "_rels/.rels", w => WriteRelationships(w,
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml")));
            WritePart(zip, "xl/_rels/workbook.xml.rels", w => WriteRelationships(w,
            [
                .. parts.Select((_, i) => (Id(i + 1), worksheet, Number(i + 1, "worksheets/sheet", ".xml"))),
                (Id(parts.Count + 1), "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml"),
            ]));
            WritePart(zip, "xl/workbook.xml", w => WriteWorkbook(w, parts, names));
            WritePart(zip, "xl/styles.xml", WriteStyles);
            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                WritePart(zip, Number(i + 1, "xl/worksheets/sheet", ".xml"), w => WriteSheet(w, part));
            }
        }

        return output.ToArray();

        static string Id(int index) => Number(index, "rId", string.Empty);

        static string Number(int index, string before, string after) =>
            string.Create(CultureInfo.InvariantCulture, $"{before}{index}{after}");
    }

    /// <summary>Trang "Bảng chấm công": các khối khoa/phòng liên tiếp; tách riêng để test xem được nội dung.</summary>
    internal static (SheetModel Sheet, IReadOnlyList<BlockPosition> Positions) Layout(AttendanceWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        var maxDays = workbook.Blocks.Max(b => b.Days.Count);
        var widths = new double[FirstDayColumn + (2 * maxDays) + TotalColumns.Length];
        widths[0] = 4.71;
        widths[1] = 24;
        for (var i = FirstDayColumn; i < widths.Length; i++)
        {
            widths[i] = i < FirstDayColumn + (2 * maxDays) ? 4.14 : 8.43;
        }

        var sheet = new SheetModel { Widths = widths };
        var positions = new List<BlockPosition>();
        var top = FirstBlockRow;
        foreach (var block in workbook.Blocks)
        {
            if (positions.Count > 0)
            {
                sheet.PageBreaks.Add(top);
            }

            var position = WriteBlock(sheet, workbook, block, top);
            positions.Add(position);
            top = position.FirstStaffRow + block.Rows.Count + 4 + SignatureSpace;
        }

        return (sheet, positions);
    }

    private static BlockPosition WriteBlock(SheetModel sheet, AttendanceWorkbook workbook, AttendanceWorkbookBlock block, int top)
    {
        var dayCount = block.Days.Count;
        var lastDay = FirstDayColumn + (2 * dayCount) - 1;
        var firstTotal = lastDay + 1;
        var position = new BlockPosition(top, top + HeaderRows, firstTotal, lastDay);
        var month = workbook.Month.ToString(CultureInfo.InvariantCulture);
        var year = workbook.Year.ToString(CultureInfo.InvariantCulture);

        sheet.Merge(top, FirstDayColumn, top, lastDay, workbook.HospitalName.ToUpper(Vietnamese), Style.Hospital);
        sheet.Merge(top + 1, FirstDayColumn, top + 1, lastDay, block.DepartmentName.ToUpper(Vietnamese), Style.Hospital);
        sheet.Put(top + 2, 1, workbook.Month, Style.MonthYear);
        var period = block.Days.Count > 0 ? $"Kỳ chấm công: {Text(block.Days[0].Date)} – {Text(block.Days[^1].Date)}. " : string.Empty;
        sheet.Merge(top + 2, FirstDayColumn, top + 2, lastDay, $"{period}Tình trạng: {Status(block.Status)}.", Style.Note);
        sheet.Put(top + 3, 1, workbook.Year, Style.MonthYear);
        sheet.Merge(top + 3, FirstDayColumn, top + 3, lastDay, $"BẢNG CHẤM CÔNG THÁNG {month} NĂM {year}", Style.Title);
        sheet.Heights[top] = 19.5;
        sheet.Heights[top + 1] = 19.5;
        sheet.Heights[top + 2] = 15;
        sheet.Heights[top + 3] = 27;
        sheet.Heights[top + 4] = 15;
        sheet.Heights[top + 5] = 15;
        sheet.Heights[top + 6] = 15;
        sheet.Heights[top + 7] = 13.5;

        // Tiêu đề ngày: ngày (gộp hai cột), thứ, Sáng/Chiều, ngày từng cột; cuối tuần, ngày lễ tô nền xám nhạt.
        sheet.Merge(top + 4, 0, top + 7, 0, "Stt", Style.HeaderMain);
        sheet.Merge(top + 4, 1, top + 7, 1, "Họ tên", Style.HeaderMain);
        for (var i = 0; i < dayCount; i++)
        {
            var day = block.Days[i];
            var off = day.Kind != AttendanceDayKind.Weekday;
            var column = FirstDayColumn + (2 * i);
            sheet.Merge(top + 4, column, top + 4, column + 1, day.Date, off ? Style.DayDateOff : Style.DayDate);
            sheet.Merge(top + 5, column, top + 5, column + 1, Weekday(day.Date), off ? Style.DayWeekdayOff : Style.DayWeekday);
            sheet.Put(top + 6, column, "S", off ? Style.DayHalfOff : Style.DayHalf);
            sheet.Put(top + 6, column + 1, "C", off ? Style.DayHalfOff : Style.DayHalf);
            sheet.Put(top + 7, column, day.Date, off ? Style.DaySmallDateOff : Style.DaySmallDate);
            sheet.Put(top + 7, column + 1, day.Date, off ? Style.DaySmallDateOff : Style.DaySmallDate);
        }

        // Tiêu đề cột tổng như mẫu: hai nhóm (hưởng lương; không hưởng lương, TNTT), các cột tổng gộp bốn dòng.
        sheet.Merge(top + 3, firstTotal, top + 6, firstTotal, TotalColumns[0].Header, Style.TotalPaidHeader);
        sheet.Merge(top + 3, firstTotal + 1, top + 3, firstTotal + 7, "Ngày công hưởng lương", Style.TotalGroupPaid);
        sheet.Merge(top + 3, firstTotal + 8, top + 3, firstTotal + 10, "Ngày công không hưởng lương, TNTT", Style.TotalGroupUnpaid);
        for (var k = 1; k <= 10; k++)
        {
            sheet.Merge(top + 4, firstTotal + k, top + 6, firstTotal + k, TotalColumns[k].Header, Style.TotalSubHeader);
        }

        sheet.Merge(top + 3, firstTotal + 11, top + 6, firstTotal + 11, TotalColumns[11].Header, Style.TotalNotCounted);
        sheet.Merge(top + 3, firstTotal + 12, top + 6, firstTotal + 12, TotalColumns[12].Header, Style.TotalAllowance);
        sheet.Merge(top + 3, firstTotal + 13, top + 6, firstTotal + 13, TotalColumns[13].Header, Style.TotalAllowance);
        for (var k = 0; k < TotalColumns.Length; k++)
        {
            sheet.Put(top + 7, firstTotal + k, null, Style.HeaderBlank);
        }

        // Dòng nhân viên: số thứ tự, họ tên, ký hiệu từng nửa ngày, cột tổng (công thức của mẫu, giá trị tính sẵn).
        for (var i = 0; i < block.Rows.Count; i++)
        {
            var row = block.Rows[i];
            var number = position.FirstStaffRow + i;
            sheet.Heights[number] = 18;
            sheet.Put(number, 0, i + 1, Style.Stt);
            sheet.Put(number, 1, row.FullName, Style.Name);
            for (var c = 0; c < 2 * dayCount; c++)
            {
                var off = block.Days[c / 2].Kind != AttendanceDayKind.Weekday;
                sheet.Put(number, FirstDayColumn + c, c < row.Cells.Count ? row.Cells[c] : null, off ? Style.CodeOff : Style.Code);
            }

            for (var k = 0; k < TotalColumns.Length; k++)
            {
                sheet.Put(number, firstTotal + k, new Formula(FormulaText(k, number, lastDay, firstTotal, workbook.Symbols), TotalColumns[k].Value(row.Totals)), Style.Total);
            }
        }

        // Chỗ ký cuối khối.
        var sign = position.FirstStaffRow + block.Rows.Count + 1;
        var leftEnd = Math.Min(lastDay, FirstDayColumn + (2 * SignatureDays) - 1);
        var rightStart = Math.Max(leftEnd + 1, lastDay - (2 * SignatureDays) + 1);
        sheet.Merge(sign, rightStart, sign, lastDay, "Ngày ....... tháng ....... năm ............", Style.SignNote);
        sheet.Merge(sign + 1, FirstDayColumn, sign + 1, leftEnd, "NGƯỜI CHẤM CÔNG", Style.SignTitle);
        sheet.Merge(sign + 1, rightStart, sign + 1, lastDay, "TRƯỞNG KHOA/PHÒNG", Style.SignTitle);
        sheet.Merge(sign + 2, FirstDayColumn, sign + 2, leftEnd, "(Ký, ghi rõ họ tên)", Style.SignNote);
        sheet.Merge(sign + 2, rightStart, sign + 2, lastDay, "(Ký, ghi rõ họ tên)", Style.SignNote);
        sheet.Heights[sign + 1] = 16;
        return position;
    }

    /// <summary>
    /// Công thức cột tổng thứ <paramref name="k"/> của dòng <paramref name="row"/> như mẫu: đếm từng ký hiệu của nhóm trên các ô ngày rồi chia
    /// 2 (mỗi ô nửa ngày); cột tổng hưởng lương, không lương, không tính TNTT, phụ cấp cơm cộng các cột khác như mẫu.
    /// </summary>
    internal static string FormulaText(int k, int row, int lastDayColumn, int firstTotalColumn, IReadOnlyList<AttendanceWorkbookSymbol> symbols)
    {
        string Col(int offset) => Ref(row, firstTotalColumn + offset);
        var range = $"${XlsxTabularFileWriter.ColumnName(FirstDayColumn)}{row}:${XlsxTabularFileWriter.ColumnName(lastDayColumn)}{row}";
        string Count(IEnumerable<AttendanceWorkbookSymbol> codes)
        {
            var parts = codes.Select(s => $"COUNTIF({range},\"{s.Code}\")/2").ToList();
            return parts.Count == 0 ? "0" : string.Join('+', parts);
        }

        var column = TotalColumns[k];
        return column.Kind switch
        {
            TotalKind.Paid => $"SUM({Col(1)}:{Col(7)})",
            TotalKind.Category => Count(symbols.Where(s => s.Category == column.Category)),
            TotalKind.Unpaid => $"{Col(9)}+{Col(10)}",
            TotalKind.NotCountedForBonus => $"{Col(7)}+{Col(8)}",
            TotalKind.MealAllowance => $"IF({Col(0)}<{Col(8)},{Col(0)},SUM({Col(1)}:{Col(4)}))",
            _ => Count(symbols.Where(s => s.Hazard)),
        };
    }

    /// <summary>
    /// Trang "Ký hiệu": ký hiệu đang dùng và ký hiệu đã ngưng dùng còn có trong bảng, nội dung, cột tổng được tính vào (ký hiệu có độc hại
    /// tính thêm cột phụ cấp độc hại).
    /// </summary>
    internal static SheetModel SymbolLayout(AttendanceWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        var used = workbook.Blocks.SelectMany(b => b.Rows).SelectMany(r => r.Cells).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sheet = new SheetModel { Widths = [10, 62, 52] };
        sheet.Merge(1, 0, 1, 2, "KÝ HIỆU CHẤM CÔNG", Style.LegendTitle);
        sheet.Heights[1] = 24;
        sheet.Put(2, 0, "Ký hiệu", Style.LegendHeader);
        sheet.Put(2, 1, "Nội dung", Style.LegendHeader);
        sheet.Put(2, 2, "Tính vào cột tổng", Style.LegendHeader);
        var number = 3;
        foreach (var symbol in workbook.Symbols.Where(s => s.IsActive || used.Contains(s.Code)))
        {
            var column = TotalColumns.FirstOrDefault(c => c.Kind == TotalKind.Category && c.Category == symbol.Category)?.Header ?? "Không tính công";
            if (symbol.Hazard)
            {
                column += "; " + TotalColumns[^1].Header;
            }

            sheet.Put(number, 0, symbol.Code, Style.LegendCode);
            sheet.Put(number, 1, symbol.IsActive ? symbol.Name : $"{symbol.Name} (đã ngưng dùng)", Style.LegendText);
            sheet.Put(number, 2, column, Style.LegendText);
            number++;
        }

        return sheet;
    }

    internal static string Weekday(DateOnly date) => date.DayOfWeek switch
    {
        DayOfWeek.Sunday => "CN",
        var d => "T" + ((int)d + 1).ToString(CultureInfo.InvariantCulture),
    };

    private static string Status(AttendanceSheetStatus status) => status switch
    {
        AttendanceSheetStatus.Draft => "khoa/phòng chưa gửi Phòng TCCB",
        AttendanceSheetStatus.Submitted => "đã gửi Phòng TCCB, chờ duyệt",
        _ => "Phòng TCCB đã duyệt",
    };

    private static string Text(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    internal static string Ref(int row, int column) =>
        string.Create(CultureInfo.InvariantCulture, $"{XlsxTabularFileWriter.ColumnName(column)}{row}");

    private static void WriteSheet(XmlWriter w, SheetPart part)
    {
        var (sheet, freezeColumns, freezeRows, landscapeA3) = (part.Model, part.FreezeColumns, part.FreezeRows, part.LandscapeA3);
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("worksheet", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);

        w.WriteStartElement("sheetPr");
        w.WriteStartElement("pageSetUpPr");
        w.WriteAttributeString("fitToPage", "1");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("sheetViews");
        w.WriteStartElement("sheetView");
        if (sheet.HideGridLines)
        {
            w.WriteAttributeString("showGridLines", "0");
        }

        w.WriteAttributeString("zoomScale", landscapeA3 ? "85" : "100");
        w.WriteAttributeString("workbookViewId", "0");
        if (freezeColumns > 0 || freezeRows > 0)
        {
            w.WriteStartElement("pane");
            if (freezeColumns > 0)
            {
                w.WriteAttributeString("xSplit", freezeColumns.ToString(CultureInfo.InvariantCulture));
            }

            if (freezeRows > 0)
            {
                w.WriteAttributeString("ySplit", freezeRows.ToString(CultureInfo.InvariantCulture));
            }

            w.WriteAttributeString("topLeftCell", Ref(freezeRows + 1, freezeColumns));
            w.WriteAttributeString(
                "activePane", freezeColumns > 0 && freezeRows > 0 ? "bottomRight" : freezeRows > 0 ? "bottomLeft" : "topRight");
            w.WriteAttributeString("state", "frozen");
            w.WriteEndElement();
        }

        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("sheetFormatPr");
        w.WriteAttributeString("defaultRowHeight", "15");
        w.WriteEndElement();

        w.WriteStartElement("cols");
        for (var i = 0; i < sheet.Widths.Length; i++)
        {
            w.WriteStartElement("col");
            w.WriteAttributeString("min", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("max", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("width", sheet.Widths[i].ToString("0.##", CultureInfo.InvariantCulture));
            w.WriteAttributeString("customWidth", "1");
            if (sheet.HiddenColumns.Contains(i))
            {
                w.WriteAttributeString("hidden", "1");
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteStartElement("sheetData");
        foreach (var (number, cells) in sheet.Rows)
        {
            w.WriteStartElement("row");
            w.WriteAttributeString("r", number.ToString(CultureInfo.InvariantCulture));
            if (sheet.Heights.TryGetValue(number, out var height))
            {
                w.WriteAttributeString("ht", height.ToString("0.##", CultureInfo.InvariantCulture));
                w.WriteAttributeString("customHeight", "1");
            }

            foreach (var (column, cell) in cells)
            {
                WriteCell(w, Ref(number, column), cell);
            }

            w.WriteEndElement();
        }

        w.WriteEndElement(); // sheetData

        if (sheet.Merges.Count > 0)
        {
            w.WriteStartElement("mergeCells");
            w.WriteAttributeString("count", sheet.Merges.Count.ToString(CultureInfo.InvariantCulture));
            foreach (var range in sheet.Merges)
            {
                w.WriteStartElement("mergeCell");
                w.WriteAttributeString("ref", range);
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        w.WriteStartElement("pageMargins");
        var (left, right, top, bottom) = sheet.Margins ?? (0.25, 0.25, 0.3, 0.3);
        foreach (var (name, value) in new[]
                 {
                     ("left", Inch(left)), ("right", Inch(right)), ("top", Inch(top)), ("bottom", Inch(bottom)), ("header", "0.2"), ("footer", "0.2"),
                 })
        {
            w.WriteAttributeString(name, value);
        }

        w.WriteEndElement();

        // Bảng chấm công: A3 ngang, vừa một trang theo chiều ngang; trang Ký hiệu: A4 dọc.
        w.WriteStartElement("pageSetup");
        w.WriteAttributeString("paperSize", landscapeA3 ? "8" : "9");
        w.WriteAttributeString("orientation", landscapeA3 ? "landscape" : "portrait");
        w.WriteAttributeString("fitToWidth", "1");
        w.WriteAttributeString("fitToHeight", "0");
        w.WriteEndElement();

        if (sheet.Footer is { Length: > 0 } footer)
        {
            w.WriteStartElement("headerFooter");
            w.WriteElementString("oddFooter", MainNs, footer);
            w.WriteEndElement();
        }

        if (sheet.PageBreaks.Count > 0)
        {
            w.WriteStartElement("rowBreaks");
            w.WriteAttributeString("count", sheet.PageBreaks.Count.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("manualBreakCount", sheet.PageBreaks.Count.ToString(CultureInfo.InvariantCulture));
            foreach (var row in sheet.PageBreaks)
            {
                // Mã dòng đánh số từ 0: sang trang ngay trên dòng row (đánh số từ 1).
                w.WriteStartElement("brk");
                w.WriteAttributeString("id", (row - 1).ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("max", "16383");
                w.WriteAttributeString("man", "1");
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        w.WriteEndElement(); // worksheet
        w.WriteEndDocument();
    }

    private static string Inch(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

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
            case Formula formula:
                w.WriteElementString("f", formula.Text);
                w.WriteElementString("v", formula.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case DateOnly date:
                w.WriteElementString("v", (date.DayNumber - ExcelEpoch.DayNumber).ToString(CultureInfo.InvariantCulture));
                break;
            case int number:
                w.WriteElementString("v", number.ToString(CultureInfo.InvariantCulture));
                break;
            case decimal number:
                w.WriteElementString("v", number.ToString(CultureInfo.InvariantCulture));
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
    }

    /// <summary>Hai trang tính; một khoa thì in lặp các dòng tiêu đề bảng ở mỗi trang; Excel tính lại công thức khi mở file.</summary>
    private static void WriteWorkbook(XmlWriter w, IReadOnlyList<SheetPart> parts, IReadOnlyList<DefinedName> names)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("workbook", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);
        w.WriteStartElement("sheets");
        for (var i = 0; i < parts.Count; i++)
        {
            var index = (i + 1).ToString(CultureInfo.InvariantCulture);
            w.WriteStartElement("sheet");
            w.WriteAttributeString("name", parts[i].Name);
            w.WriteAttributeString("sheetId", index);
            w.WriteAttributeString("id", RelNs, "rId" + index);
            w.WriteEndElement();
        }

        w.WriteEndElement();
        if (names.Count > 0)
        {
            w.WriteStartElement("definedNames");
            foreach (var name in names)
            {
                w.WriteStartElement("definedName");
                w.WriteAttributeString("name", name.Name);
                w.WriteAttributeString("localSheetId", name.SheetIndex.ToString(CultureInfo.InvariantCulture));
                w.WriteString(name.Value);
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        w.WriteStartElement("calcPr");
        w.WriteAttributeString("calcId", "191029");
        w.WriteAttributeString("fullCalcOnLoad", "1");
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndDocument();
    }

    private static void WriteContentTypes(XmlWriter w, int sheets)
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

        (string Part, string Type)[] overrides =
        [
            ("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
            ("/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"),
            .. Enumerable.Range(1, sheets).Select(i => (
                string.Create(CultureInfo.InvariantCulture, $"/xl/worksheets/sheet{i}.xml"),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
        ];
        foreach (var (part, type) in overrides)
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
    /// Phông Times New Roman như mẫu. Phông: 0 thường 11, 1 đậm 14 (đơn vị, khoa), 2 đậm 18 (tiêu đề), 3 nghiêng 9, 4 đậm 7, 5 đậm 9,
    /// 6 đậm 6, 7 thường 6, 8 thường 8, 9 thường 7, 10 thường 9, 11 đậm 11, 12 nghiêng 10, 13 đậm 12, 14 đậm 10, 15 thường 10.
    /// Nền: 2 xám rất nhạt, 3 xanh xám, 4 xanh, 5 xám, 6 vàng (cột tổng) như mẫu; 7 xám nhạt (cuối tuần, ngày lễ). Định dạng 164: dd/mm.
    /// </summary>
    private static void WriteStyles(XmlWriter w)
    {
        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("styleSheet", MainNs);

        w.WriteStartElement("numFmts");
        w.WriteAttributeString("count", "2");
        foreach (var (id, code) in new[] { ("164", "dd/mm"), ("165", BonusDaysFormat) })
        {
            w.WriteStartElement("numFmt");
            w.WriteAttributeString("numFmtId", id);
            w.WriteAttributeString("formatCode", code);
            w.WriteEndElement();
        }

        w.WriteEndElement();

        var fonts = new (double Size, bool Bold, bool Italic, string? Color)[]
        {
            (11, false, false, null), (14, true, false, null), (18, true, false, null), (9, false, true, null), (7, true, false, null),
            (9, true, false, null), (6, true, false, null), (6, false, false, null), (8, false, false, null), (7, false, false, null),
            (9, false, false, null), (11, true, false, null), (10, false, true, null), (12, true, false, null), (10, true, false, null),
            (10, false, false, null),

            // Trang TH1, TH2: 16 thường 12, 17 đậm 17 (tên bảng), 18 thường 14, 19 đậm 12 đỏ (chưa chốt), 20 thường 13, 21 đậm 13, 22 nghiêng 11.
            (12, false, false, null), (17, true, false, null), (14, false, false, null), (12, true, false, "FFB42318"), (13, false, false, null),
            (13, true, false, null), (11, false, true, null),
        };
        w.WriteStartElement("fonts");
        w.WriteAttributeString("count", fonts.Length.ToString(CultureInfo.InvariantCulture));
        foreach (var (size, bold, italic, color) in fonts)
        {
            WriteFont(w, size, bold, italic, color);
        }

        w.WriteEndElement();

        var fills = new[] { "F2F2F2", "D0E0E3", "A4C2F4", "D9D9D9", "FFFF00", "E7E6E6" };
        w.WriteStartElement("fills");
        w.WriteAttributeString("count", (2 + fills.Length).ToString(CultureInfo.InvariantCulture));
        foreach (var pattern in new[] { "none", "gray125" })
        {
            w.WriteStartElement("fill");
            w.WriteStartElement("patternFill");
            w.WriteAttributeString("patternType", pattern);
            w.WriteEndElement();
            w.WriteEndElement();
        }

        foreach (var color in fills)
        {
            w.WriteStartElement("fill");
            w.WriteStartElement("patternFill");
            w.WriteAttributeString("patternType", "solid");
            w.WriteStartElement("fgColor");
            w.WriteAttributeString("rgb", "FF" + color);
            w.WriteEndElement();
            w.WriteStartElement("bgColor");
            w.WriteAttributeString("indexed", "64");
            w.WriteEndElement();
            w.WriteEndElement();
            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteStartElement("borders");
        w.WriteAttributeString("count", "2");
        WriteBorder(w, null);
        WriteBorder(w, "thin");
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

        // Thứ tự theo enum Style: (phông, nền, viền, định dạng số, canh ngang, xuống dòng).
        var xfs = new (int Font, int Fill, int Border, int NumFmt, string? Horizontal, bool Wrap)[]
        {
            (0, 0, 0, 0, null, false), // Normal
            (1, 0, 0, 0, "center", false), // Hospital
            (2, 0, 0, 0, "center", false), // Title
            (3, 0, 0, 0, "center", false), // Note
            (4, 0, 0, 0, "center", false), // MonthYear
            (5, 0, 1, 0, "center", true), // HeaderMain
            (4, 0, 1, 164, "center", false), // DayDate
            (4, 7, 1, 164, "center", false), // DayDateOff
            (4, 0, 1, 0, "center", false), // DayWeekday
            (4, 7, 1, 0, "center", false), // DayWeekdayOff
            (6, 0, 1, 0, "center", false), // DayHalf
            (6, 7, 1, 0, "center", false), // DayHalfOff
            (7, 0, 1, 164, "center", false), // DaySmallDate
            (7, 7, 1, 164, "center", false), // DaySmallDateOff
            (6, 3, 1, 0, "center", true), // TotalPaidHeader
            (8, 3, 1, 0, "center", true), // TotalGroupPaid
            (8, 2, 1, 0, "center", true), // TotalGroupUnpaid
            (7, 0, 1, 0, "center", true), // TotalSubHeader
            (9, 4, 1, 0, "center", true), // TotalNotCounted
            (9, 5, 1, 0, "center", true), // TotalAllowance
            (10, 0, 1, 0, "center", false), // Stt
            (10, 0, 1, 0, "left", false), // Name
            (10, 0, 1, 0, "center", false), // Code
            (10, 7, 1, 0, "center", false), // CodeOff
            (10, 6, 1, 0, "center", false), // Total
            (11, 0, 0, 0, "center", false), // SignTitle
            (12, 0, 0, 0, "center", false), // SignNote
            (13, 0, 0, 0, "center", false), // LegendTitle
            (14, 5, 1, 0, "center", true), // LegendHeader
            (14, 0, 1, 0, "center", false), // LegendCode
            (15, 0, 1, 0, "left", true), // LegendText
            (0, 0, 1, 0, null, false), // HeaderBlank
            (16, 0, 0, 0, "center", true), // BonusUnit
            (13, 0, 0, 0, "center", true), // BonusUnitBold
            (17, 0, 0, 0, "center", true), // BonusTitle
            (18, 0, 0, 0, "center", true), // BonusLine
            (19, 0, 0, 0, "center", true), // BonusStatus
            (1, 0, 1, 0, "left", true), // BonusGroup
            (14, 0, 1, 0, "center", true), // BonusHeader
            (15, 0, 0, 0, "center", true), // BonusHeaderPlain
            (0, 0, 1, 0, "center", false), // BonusStt
            (0, 0, 1, 0, "left", true), // BonusText
            (0, 0, 1, 0, "center", true), // BonusCenter
            (0, 0, 1, 9, "center", false), // BonusRate
            (0, 0, 1, 165, "center", false), // BonusDays
            (0, 0, 0, 0, "center", false), // BonusPlain
            (16, 0, 1, 0, "left", true), // BonusSummaryLabel
            (20, 0, 1, 0, "center", false), // BonusSummaryValue
            (21, 0, 1, 0, "center", false), // BonusSummaryValueBold
            (16, 0, 0, 0, "left", true), // BonusNote
            (22, 0, 0, 0, "center", false), // BonusDate
            (22, 0, 1, 0, "center", false), // BonusEmpty
        };
        w.WriteStartElement("cellXfs");
        w.WriteAttributeString("count", xfs.Length.ToString(CultureInfo.InvariantCulture));
        foreach (var (font, fill, border, numFmt, horizontal, wrap) in xfs)
        {
            WriteXf(w, font, fill, border, numFmt, horizontal, wrap);
        }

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

        static void WriteBorder(XmlWriter w, string? style)
        {
            w.WriteStartElement("border");
            foreach (var side in new[] { "left", "right", "top", "bottom", "diagonal" })
            {
                w.WriteStartElement(side);
                if (style is not null && side != "diagonal")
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

        static void WriteXf(XmlWriter w, int font, int fill, int border, int numFmt, string? horizontal, bool wrap)
        {
            w.WriteStartElement("xf");
            w.WriteAttributeString("numFmtId", numFmt.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fontId", font.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fillId", fill.ToString(CultureInfo.InvariantCulture));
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
