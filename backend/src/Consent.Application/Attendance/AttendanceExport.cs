using System.Text;
using Consent.Application.Abstractions;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>Ghi bảng chấm công ra file Excel theo mẫu của Phòng TCCB (quyết định 81a).</summary>
public interface IAttendanceWorkbookWriter
{
    byte[] Write(AttendanceWorkbook workbook);
}

/// <summary>
/// Dữ liệu file Excel bảng chấm công: tên đơn vị (Cấu hình hệ thống), tháng, mỗi khoa/phòng một khối, danh mục ký hiệu (cả ký hiệu đã
/// ngưng dùng: công thức cột tổng đếm theo nhóm của mọi ký hiệu, như cách phần mềm tính tổng). <paramref name="Bonus"/>: bảng thu nhập
/// tăng thêm đã chốt của tháng, thêm thành trang tính TH1, TH2 (file toàn viện, người xuất được xem thu nhập tăng thêm).
/// </summary>
public sealed record AttendanceWorkbook(
    string HospitalName,
    int Year,
    int Month,
    IReadOnlyList<AttendanceWorkbookBlock> Blocks,
    IReadOnlyList<AttendanceWorkbookSymbol> Symbols,
    BonusDocument? Bonus = null);

/// <summary>Khối một khoa/phòng: ngày của kỳ (loại ngày để tô cuối tuần, ngày lễ), dòng nhân viên theo thứ tự trên bảng.</summary>
public sealed record AttendanceWorkbookBlock(
    string DepartmentName,
    AttendanceSheetStatus Status,
    IReadOnlyList<AttendanceDayDto> Days,
    IReadOnlyList<AttendanceWorkbookRow> Rows);

/// <summary>Một nhân viên: ký hiệu từng nửa ngày (Sáng, Chiều theo thứ tự ngày), tổng ngày công tính theo danh mục hiện tại.</summary>
public sealed record AttendanceWorkbookRow(string FullName, IReadOnlyList<string?> Cells, AttendanceTotals Totals);

public sealed record AttendanceWorkbookSymbol(string Code, string Name, AttendanceCategory Category, bool Hazard, bool IsActive);

public sealed record AttendanceExportFile(byte[] Content, string ContentType, string FileName);

/// <summary>
/// Xuất bảng chấm công ra Excel (quyết định 81a): bảng của một khoa/phòng (người chấm công của khoa, Phòng TCCB) hoặc mọi bảng của tháng
/// mà người dùng được xem, mỗi khoa một khối (Phòng TCCB: toàn viện). Quyền xem, ô, dòng nhân viên lấy từ bảng chấm công như trên màn
/// hình (bảng đã duyệt: số liệu lúc duyệt); cột tổng tính lại theo danh mục hiện tại để khớp công thức trong file.
/// </summary>
public sealed class AttendanceExportService(
    AttendanceService attendance,
    IAttendanceRepository repository,
    IDepartmentRepository departments,
    SettingsService settings,
    BonusService bonus,
    IAttendanceWorkbookWriter writer)
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<Result<AttendanceExportFile>> ExportSheetAsync(Guid departmentId, int year, int month, CancellationToken cancellationToken)
    {
        var sheet = await attendance.GetSheetAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false);
        if (sheet.IsFailure)
        {
            return sheet.Error!;
        }

        var department = await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
        var suffix = FileNamePart(department?.Code ?? string.Empty);
        return await FileAsync(
            [sheet.Value], year, month, $"bang-cham-cong-{Period(year, month)}{(suffix.Length > 0 ? "-" + suffix : string.Empty)}.xlsx", cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Mọi bảng chấm công của tháng mà người dùng được xem (khoa chưa tạo bảng không có khối), theo tên khoa/phòng.</summary>
    public async Task<Result<AttendanceExportFile>> ExportMonthAsync(int year, int month, CancellationToken cancellationToken)
    {
        var list = await attendance.ListSheetsAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        var sheets = new List<AttendanceSheetDto>();
        foreach (var item in list.Value.Items.Where(i => i.SheetId is not null))
        {
            var sheet = await attendance.GetSheetAsync(item.DepartmentId, year, month, cancellationToken).ConfigureAwait(false);
            if (sheet.IsSuccess)
            {
                sheets.Add(sheet.Value);
            }
        }

        if (sheets.Count == 0)
        {
            return Error.BusinessRule("attendance.export.empty", $"Tháng {month}/{year} chưa có khoa/phòng nào tạo bảng chấm công.");
        }

        var th = await bonus.LockedDocumentAsync(year, month, cancellationToken).ConfigureAwait(false);
        return await FileAsync(sheets, year, month, $"bang-cham-cong-{Period(year, month)}.xlsx", cancellationToken, th).ConfigureAwait(false);
    }

    private async Task<Result<AttendanceExportFile>> FileAsync(
        IReadOnlyList<AttendanceSheetDto> sheets, int year, int month, string fileName, CancellationToken cancellationToken,
        BonusDocument? th = null)
    {
        var symbols = await repository.ListSymbolsAsync(cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(symbols);
        var hospital = await settings.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var blocks = sheets.Select(sheet => new AttendanceWorkbookBlock(
            sheet.DepartmentName,
            sheet.Status,
            sheet.Days,
            [
                .. sheet.Rows.Select(row =>
                {
                    var codes = row.Cells.Select(c => c.Code).ToList();
                    return new AttendanceWorkbookRow(row.FullName, codes, catalog.Totals(codes));
                }),
            ]));
        var content = writer.Write(new AttendanceWorkbook(
            hospital.Name,
            year,
            month,
            [.. blocks],
            [.. symbols.Select(s => new AttendanceWorkbookSymbol(s.Code, s.Name, s.Category, s.Hazard, s.IsActive))],
            th));
        return new AttendanceExportFile(content, ContentType, fileName);
    }

    private static string Period(int year, int month) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{year}-{month:00}");

    /// <summary>Phần tên file: chữ thường không dấu, chữ số; ký tự khác thành dấu gạch.</summary>
    private static string FileNamePart(string value)
    {
        var builder = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(c switch
            {
                'đ' => 'd',
                (>= 'a' and <= 'z') or (>= '0' and <= '9') => c,
                _ => '-',
            });
        }

        return builder.ToString().Trim('-');
    }
}
