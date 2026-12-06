using System.Globalization;
using Consent.Application.Attendance;
using static Consent.Infrastructure.Exports.XlsxAttendanceWorkbookWriter;

namespace Consent.Infrastructure.Exports;

/// <summary>
/// Xuất bảng thu nhập tăng thêm ra Excel theo khung trang TH1, TH2 của mẫu bảng chấm công (quyết định 81e): mỗi trang một trang tính A4
/// dọc, vùng in B–I. Đầu trang: tên bệnh viện, Phòng Tổ chức cán bộ bên trái, quốc hiệu bên phải; tên bảng; kỳ chấm công; dòng chữ đỏ khi
/// bảng chưa chốt. Mỗi nhóm một dòng tên nhóm, một dòng tiêu đề cột rồi các dòng người (số thứ tự đánh lại từ 1): STT, hai cột mã ẩn (Mã
/// nhân viên), họ và tên, khoa/phòng, mức hưởng (dạng số, hiện phần trăm), số ngày không tính thu nhập tăng thêm (dạng số), ghi chú; cột J
/// ngoài vùng in ghi Mã TCKT. Cuối trang: các dòng tổng hợp, ghi chú, dòng ngày tháng, chỗ ký. Dùng chung bộ ghi và bảng kiểu ô với file
/// bảng chấm công, nên file bảng chấm công toàn viện thêm được hai trang tính này khi bảng thu nhập tăng thêm đã chốt.
/// </summary>
internal sealed class XlsxBonusWorkbookWriter : IBonusWorkbookWriter
{
    internal const int SttColumn = 1;

    /// <summary>Hai cột mã ẩn (C, D) như mẫu: Mã nhân viên.</summary>
    internal const int CodeColumn = 2;

    internal const int NameColumn = 4;

    internal const int DepartmentColumn = 5;

    internal const int RateColumn = 6;

    internal const int DaysColumn = 7;

    internal const int NoteColumn = 8;

    /// <summary>Cột J, ngoài vùng in: Mã TCKT.</summary>
    internal const int FinanceColumn = 9;

    /// <summary>Dòng tên nhóm đầu tiên.</summary>
    internal const int FirstGroupRow = 8;

    internal const double SignatureSpace = 60;

    private const double MaxRowHeight = 409;

    /// <summary>Độ rộng cột A–J (ký tự).</summary>
    internal static readonly double[] Widths = [2.5, 5.5, 13.86, 17.29, 30, 24, 10, 14, 36, 16];

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    internal static readonly string[] Headers = ["STT", "HỌ VÀ TÊN", "KHOA/PHÒNG", "MỨC HƯỞNG", "SỐ NGÀY KHÔNG TÍNH TNTT", "GHI CHÚ"];

    public byte[] Write(BonusDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var parts = new List<SheetPart>();
        var names = new List<DefinedName>();
        AddSheets(document, parts, names);
        if (parts.Count == 0)
        {
            throw new ArgumentException("Bảng thu nhập tăng thêm cần ít nhất một trang.", nameof(document));
        }

        return WritePackage(parts, names);
    }

    /// <summary>Thêm mỗi trang của bảng thành một trang tính, kèm vùng in B–I.</summary>
    internal static void AddSheets(BonusDocument document, List<SheetPart> parts, List<DefinedName> names)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var page in document.Pages)
        {
            var (sheet, last) = Layout(document, page);
            names.Add(new DefinedName(
                "_xlnm.Print_Area",
                parts.Count,
                string.Create(CultureInfo.InvariantCulture, $"'{page.SheetName}'!$B$1:$I${last}")));
            parts.Add(new SheetPart(page.SheetName, sheet, FreezeColumns: 0, FreezeRows: 0, LandscapeA3: false));
        }
    }

    /// <summary>Nội dung một trang tính và dòng cuối của vùng in; tách riêng để test xem được nội dung.</summary>
    internal static (SheetModel Sheet, int LastRow) Layout(BonusDocument document, BonusDocumentPage page)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(page);
        var sheet = new SheetModel
        {
            Widths = Widths,
            HiddenColumns = new HashSet<int> { CodeColumn, CodeColumn + 1 },
            HideGridLines = true,
            Margins = (0.39, 0.2, 0.47, 0.5),
            Footer = XlsxOvertimeSummaryWriter.Footer(document.PrintedText),
        };

        // Đầu trang: bên trái B–F, bên phải G–I.
        sheet.Merge(1, SttColumn, 1, DepartmentColumn, document.HospitalName.ToUpper(Vietnamese), Style.BonusUnit);
        sheet.Merge(1, RateColumn, 1, NoteColumn, "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", Style.BonusUnitBold);
        sheet.Merge(2, SttColumn, 2, DepartmentColumn, "PHÒNG TỔ CHỨC CÁN BỘ", Style.BonusUnitBold);
        sheet.Merge(2, RateColumn, 2, NoteColumn, "Độc lập - Tự do - Hạnh phúc", Style.BonusUnitBold);
        sheet.Heights[1] = 17.25 * Math.Max(1, Lines(document.HospitalName, 55));
        sheet.Heights[2] = 17.25;
        sheet.Heights[3] = 14.25;
        sheet.Merge(4, SttColumn, 4, NoteColumn, page.Title, Style.BonusTitle);
        sheet.Heights[4] = 49.9;
        sheet.Merge(
            5, SttColumn, 5, NoteColumn, $"Kỳ chấm công từ ngày {Date(document.FromDate)} đến ngày {Date(document.ToDate)}", Style.BonusLine);
        sheet.Heights[5] = 19.9;
        if (document.StatusText is { Length: > 0 } status)
        {
            sheet.Merge(6, SttColumn, 6, NoteColumn, status, Style.BonusStatus);
            sheet.Heights[6] = 17 * Lines(status, 95);
        }
        else
        {
            sheet.Heights[6] = 6;
        }

        sheet.Heights[7] = 6;

        var row = FirstGroupRow;
        if (page.Groups.Count == 0)
        {
            sheet.Merge(row, SttColumn, row, NoteColumn, "Tháng này không có người thuộc trang này.", Style.BonusEmpty);
            sheet.Heights[row] = 22;
            row++;
        }

        foreach (var group in page.Groups)
        {
            sheet.Merge(row, SttColumn, row, NoteColumn, group.Name, Style.BonusGroup);
            sheet.Heights[row] = Math.Max(25.15, 19 * Lines(group.Name, 85));
            row++;
            AddHeader(sheet, row);
            row++;
            foreach (var person in group.Rows)
            {
                AddPerson(sheet, row, person);
                row++;
            }
        }

        row++;
        foreach (var line in page.Summary)
        {
            sheet.Merge(row, SttColumn, row, RateColumn, line.Label, Style.BonusSummaryLabel);
            sheet.Put(row, DaysColumn, line.Value, line.Bold ? Style.BonusSummaryValueBold : Style.BonusSummaryValue);
            sheet.Heights[row] = 25.15;
            row++;
        }

        row++;
        foreach (var note in document.Notes)
        {
            sheet.Merge(row, SttColumn, row, NoteColumn, note, Style.BonusNote);
            sheet.Heights[row] = 16 * Lines(note, 105);
            row++;
        }

        if (document.Signers.Count > 0)
        {
            row++;
            sheet.Put(row, NoteColumn, "Ngày ...... tháng ...... năm ............", Style.BonusDate);
            row++;
            var groups = SignerColumns(document.Signers.Count);
            for (var i = 0; i < groups.Count; i++)
            {
                sheet.Merge(row, groups[i].First, row, groups[i].Last, document.Signers[i], Style.SignTitle);
                sheet.Merge(row + 1, groups[i].First, row + 1, groups[i].Last, "(Ký, ghi rõ họ tên)", Style.SignNote);
            }

            sheet.Heights[row] = 18;
            sheet.Heights[row + 2] = SignatureSpace;
            sheet.Put(row + 2, SttColumn, null, Style.Normal);
            row += 3;
        }

        return (sheet, row - 1);
    }

    /// <summary>
    /// Cột của từng chức danh ký: ba chức danh như mẫu (B–E, F–H, I); số khác thì chia lần lượt các cột in được E, F, G–H, I (tối đa bốn).
    /// </summary>
    internal static IReadOnlyList<(int First, int Last)> SignerColumns(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 4);
        return count switch
        {
            1 => [(NoteColumn, NoteColumn)],
            2 => [(SttColumn, DepartmentColumn), (RateColumn, NoteColumn)],
            3 => [(SttColumn, NameColumn), (DepartmentColumn, DaysColumn), (NoteColumn, NoteColumn)],
            _ => [(SttColumn, NameColumn), (DepartmentColumn, DepartmentColumn), (RateColumn, DaysColumn), (NoteColumn, NoteColumn)],
        };
    }

    private static void AddHeader(SheetModel sheet, int row)
    {
        sheet.Put(row, SttColumn, Headers[0], Style.BonusHeader);
        sheet.Put(row, CodeColumn, "Mã nhân viên", Style.BonusHeader);
        sheet.Put(row, CodeColumn + 1, "Mã nhân viên", Style.BonusHeader);
        sheet.Put(row, NameColumn, Headers[1], Style.BonusHeader);
        sheet.Put(row, DepartmentColumn, Headers[2], Style.BonusHeader);
        sheet.Put(row, RateColumn, Headers[3], Style.BonusHeader);
        sheet.Put(row, DaysColumn, Headers[4], Style.BonusHeader);
        sheet.Put(row, NoteColumn, Headers[5], Style.BonusHeader);
        sheet.Put(row, FinanceColumn, "Mã TCKT", Style.BonusHeaderPlain);
        sheet.Heights[row] = 44;
    }

    /// <summary>Một người: mức hưởng, số ngày ghi dạng số để Phòng Tài chính – Kế toán tính tiếp được; dòng cao theo chữ dài nhất.</summary>
    private static void AddPerson(SheetModel sheet, int row, BonusDocumentRow person)
    {
        sheet.Put(row, SttColumn, person.Number, Style.BonusStt);
        sheet.Put(row, CodeColumn, person.EmployeeCode, Style.BonusText);
        sheet.Put(row, CodeColumn + 1, person.EmployeeCode, Style.BonusText);
        sheet.Put(row, NameColumn, person.FullName, Style.BonusText);
        sheet.Put(row, DepartmentColumn, person.DepartmentName, Style.BonusCenter);
        sheet.Put(row, RateColumn, person.Rate, Style.BonusRate);
        sheet.Put(row, DaysColumn, person.ExcludedDays, Style.BonusDays);
        sheet.Put(row, NoteColumn, person.Note, Style.BonusText);
        sheet.Put(row, FinanceColumn, person.FinanceCode, Style.BonusPlain);
        var lines = new[]
        {
            Lines(person.FullName, Widths[NameColumn]), Lines(person.DepartmentName, Widths[DepartmentColumn]), Lines(person.Note, Widths[NoteColumn]),
        }.Max();
        sheet.Heights[row] = Math.Min(MaxRowHeight, Math.Max(19.9, (15 * lines) + 4));
    }

    /// <summary>Số dòng chữ ước lượng khi xuống dòng trong ô rộng <paramref name="width"/> ký tự (Excel không tự giãn dòng có chiều cao đặt sẵn).</summary>
    internal static int Lines(string? text, double width)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 1;
        }

        var perLine = Math.Max(1, (int)Math.Floor(width));
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / (double)perLine)));
    }

    private static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
