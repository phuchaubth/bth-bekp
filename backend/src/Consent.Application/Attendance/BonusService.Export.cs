using System.Globalization;
using Consent.Application.ConsentForms;
using Consent.Domain.Attendance;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Xuất bảng thu nhập tăng thêm (quyết định 81e): file Excel theo mẫu (trang tính TH1, TH2) và bản in PDF có chỗ ký Người lập, Phòng Tổ
/// chức cán bộ, Giám đốc. Phòng TCCB và Ban Giám đốc xuất được; bảng chưa chốt vẫn xuất được nhưng in dòng chữ đỏ "chưa chốt". File bảng
/// chấm công toàn viện có thêm hai trang tính này khi bảng của tháng đã chốt.
/// </summary>
public sealed partial class BonusService
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Chức danh ký cuối mỗi trang.</summary>
    public static readonly IReadOnlyList<string> Signers = ["NGƯỜI LẬP", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"];

    public const string DraftStatusText = "BẢN CHƯA CHỐT: số liệu còn có thể thay đổi, chưa dùng để chi thu nhập tăng thêm.";

    /// <summary>Xuất bảng của tháng: <paramref name="format"/> là xlsx hoặc pdf.</summary>
    public async Task<Result<BonusFile>> ExportAsync(int year, int month, string? format, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return Forbidden();
        }

        var pdfWanted = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
        if (!pdfWanted && !string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return Error.ValidationField("format", "Chọn định dạng xlsx hoặc pdf.");
        }

        var sheet = await bonus.GetSheetAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return NotFoundSheet();
        }

        var document = await DocumentAsync(sheet, cancellationToken).ConfigureAwait(false);
        var name = string.Create(CultureInfo.InvariantCulture, $"thu-nhap-tang-them-{year}-{month:D2}{(sheet.IsEditable ? "-chua-chot" : string.Empty)}");
        return pdfWanted
            ? new BonusFile(pdf.Render(document), "application/pdf", name + ".pdf")
            : new BonusFile(workbook.Write(document), XlsxContentType, name + ".xlsx");
    }

    /// <summary>
    /// Bảng đã chốt của tháng để thêm trang TH1, TH2 vào file bảng chấm công toàn viện; null khi người dùng không được xem thu nhập tăng
    /// thêm, tháng chưa lập hoặc chưa chốt.
    /// </summary>
    public async Task<BonusDocument?> LockedDocumentAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return null;
        }

        var sheet = await bonus.GetSheetAsync(year, month, cancellationToken).ConfigureAwait(false);
        return sheet is null || sheet.IsEditable ? null : await DocumentAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    private async Task<BonusDocument> DocumentAsync(BonusSheet sheet, CancellationToken cancellationToken)
    {
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);
        var dto = ToDto(sheet);
        var period = string.Create(CultureInfo.InvariantCulture, $"{sheet.Month:D2}/{sheet.Year}");
        return new BonusDocument(
            info.ParentAgency,
            info.Name,
            logo,
            sheet.Year,
            sheet.Month,
            sheet.FromDate,
            sheet.ToDate,
            sheet.IsEditable ? DraftStatusText : null,
            [
                .. dto.Pages.Select(page => new BonusDocumentPage(
                    page.Page,
                    PageName(page.Page),
                    $"BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG {period} ({PageName(page.Page)})",
                    [
                        .. page.Groups.Select(g => new BonusDocumentGroup(
                            g.GroupName,
                            [
                                .. g.Rows.Select(r => new BonusDocumentRow(
                                    r.Number, r.FullName, r.DepartmentName, r.EmployeeCode, r.FinanceCode, r.Rate, r.ExcludedDays, r.Note)),
                            ])),
                    ],
                    SummaryLines(page.Summary))),
            ],
            [
                "Số ngày không tính thu nhập tăng thêm, ghi chú lấy từ bảng chấm công đã được Phòng Tổ chức cán bộ duyệt và hồ sơ nhân viên; "
                + "chỗ Phòng Tổ chức cán bộ sửa tay có ghi lý do trên phần mềm.",
                "Phần mềm không tính tiền; tiền thu nhập tăng thêm do Phòng Tài chính – Kế toán tính.",
            ],
            Signers,
            $"In lúc {now.ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)} · {actor.Name}");
    }

    internal static string PageName(BonusPage page) => page == BonusPage.Th1 ? "TH1" : "TH2";

    /// <summary>Mức hưởng dạng phần trăm kiểu Việt Nam: 0,7 là "70%", 0,125 là "12,5%".</summary>
    public static string RateText(decimal rate) => (rate * 100).ToString("0.##", Vietnamese) + "%";

    /// <summary>Dòng tổng hợp cuối trang: tổng số người, số người theo từng mức hưởng, ngày không tính, mới vào làm, nghỉ việc.</summary>
    internal static IReadOnlyList<BonusDocumentSummaryLine> SummaryLines(BonusSummaryDto summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return
        [
            new("Tổng số người", summary.People, Bold: true),
            .. summary.Rates.Select(r => new BonusDocumentSummaryLine($"Số người hưởng mức {RateText(r.Rate)}", r.People)),
            new("Số người có ngày không tính thu nhập tăng thêm", summary.PeopleWithExcludedDays),
            new("Tổng số ngày không tính thu nhập tăng thêm", summary.ExcludedDays),
            new("Số người mới vào làm trong kỳ", summary.Hired),
            new("Số người nghỉ việc trong kỳ", summary.Left),
        ];
    }
}
