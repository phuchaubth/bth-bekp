using System.Globalization;
using System.Runtime.CompilerServices;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Attendance;
using Consent.Domain.Exports;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Bảng tổng hợp làm thêm giờ theo khoa/phòng và kỳ chấm công (hoặc toàn viện): chỉ đề nghị đã duyệt, giờ tính theo điểm danh, tách
/// thanh toán (ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết; mỗi loại ban ngày, ban đêm) và nghỉ bù. Bảng của một khoa/phòng xuất PDF và
/// Excel cùng khung, có chỗ ký; bảng toàn viện và bảng chi tiết từng đề nghị xuất Excel dạng bảng dữ liệu. Phần mềm chỉ tính giờ; tiền làm
/// thêm do Phòng Tài chính – Kế toán tính.
/// </summary>
public sealed partial class OvertimeService
{
    /// <summary>Chức danh ký cuối bảng tổng hợp in.</summary>
    public static readonly IReadOnlyList<string> SummarySigners = ["NGƯỜI LẬP", "TRƯỞNG KHOA/PHÒNG", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"];

    /// <summary>Tiêu đề 9 cột giờ của bảng tổng hợp.</summary>
    private static readonly string[] HourHeaders =
    [
        "Ngày thường – ban ngày",
        "Ngày thường – ban đêm",
        "Ngày nghỉ hằng tuần – ban ngày",
        "Ngày nghỉ hằng tuần – ban đêm",
        "Ngày lễ, Tết – ban ngày",
        "Ngày lễ, Tết – ban đêm",
        "Cộng thanh toán",
        "Nghỉ bù",
        "Tổng cộng",
    ];

    /// <summary>
    /// Bảng tổng hợp kỳ chấm công: khoa/phòng (<paramref name="departmentId"/>) hoặc toàn viện (để trống, Phòng TCCB và Ban Giám đốc).
    /// </summary>
    public async Task<Result<OvertimeSummaryDto>> SummaryAsync(Guid? departmentId, int year, int month, CancellationToken cancellationToken)
    {
        if (departmentId is { } id ? !Sees(id) : !SeesAll)
        {
            return Forbidden();
        }

        string? departmentName = null;
        if (departmentId is { } wanted)
        {
            var department = await departments.GetByIdAsync(wanted, cancellationToken).ConfigureAwait(false);
            if (department is null)
            {
                return NotFoundDepartment();
            }

            departmentName = department.Name;
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var period = Period(year, month, context.StartDay);
        if (period.IsFailure)
        {
            return period.Error!;
        }

        var (from, to) = period.Value;
        IReadOnlyCollection<Guid>? scope = departmentId is { } only ? [only] : null;
        var shown = await overtime.ListAsync(
                new OvertimeSearch(DepartmentIds: scope, Statuses: [OvertimeStatus.Approved], From: from, To: to), cancellationToken)
            .ConfigureAwait(false);
        var pending = await overtime.ListAsync(
                new OvertimeSearch(DepartmentIds: scope, Statuses: [OvertimeStatus.Pending], From: from, To: to), cancellationToken)
            .ConfigureAwait(false);

        // Mức mỗi kỳ tính trên mọi đề nghị đã duyệt của người đó (kể cả khoa/phòng khác lập).
        var userIds = shown.Select(r => r.UserId).Distinct().ToList();
        var everywhere = departmentId is null || userIds.Count == 0
            ? shown
            : await ChunkedAsync(
                    userIds,
                    chunk => overtime.ListAsync(
                        new OvertimeSearch(UserIds: chunk, Statuses: [OvertimeStatus.Approved], From: from, To: to), cancellationToken))
                .ConfigureAwait(false);
        var book = await BookAsync(context, everywhere, [(year, month)], warnings: false, cancellationToken).ConfigureAwait(false);
        var counts = everywhere.ToDictionary(r => r.Id, book.Count);
        var monthLimit = context.Limits.MonthHours * 60;
        var personMinutes = everywhere.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.Sum(r => counts[r.Id].TotalMinutes));

        var rows = shown
            .GroupBy(r => (r.UserId, r.DepartmentId))
            .Select(g =>
            {
                var pay = g.Where(r => r.Compensation == OvertimeCompensation.Pay)
                    .Aggregate(OvertimeMinutes.Zero, (sum, r) => sum.Add(counts[r.Id].Minutes));
                var rest = g.Where(r => r.Compensation == OvertimeCompensation.Rest).Sum(r => counts[r.Id].TotalMinutes);
                var staff = book.Staff(g.Key.UserId);
                return new OvertimeSummaryRowDto(
                    g.Key.UserId,
                    staff?.FullName ?? UnknownName,
                    staff?.Title,
                    g.Key.DepartmentId,
                    book.DepartmentName(g.Key.DepartmentId),
                    OvertimeMinutesDto.From(pay),
                    rest,
                    pay.Total + rest,
                    g.Count(),
                    personMinutes[g.Key.UserId] > monthLimit,
                    g.Any(r => r.DecidedOverLimit),
                    g.Any(r => !counts[r.Id].Final));
            })
            .OrderBy(r => departmentId is null ? r.DepartmentName : string.Empty, VietnameseComparer.Instance)
            .ThenBy(r => r.FullName, VietnameseComparer.Instance)
            .ToList();
        var payTotal = rows.Aggregate(
            OvertimeMinutes.Zero,
            (sum, r) => sum.Add(new OvertimeMinutes(r.Pay.WorkdayDay, r.Pay.WorkdayNight, r.Pay.RestDayDay, r.Pay.RestDayNight, r.Pay.HolidayDay, r.Pay.HolidayNight)));
        var restTotal = rows.Sum(r => r.RestMinutes);
        return new OvertimeSummaryDto(
            departmentId,
            departmentName,
            year,
            month,
            from,
            to,
            departmentId is { } shownDepartment ? book.SheetStatus(shownDepartment, year, month) : null,
            LimitsDto(context.Limits),
            rows,
            OvertimeMinutesDto.From(payTotal),
            restTotal,
            payTotal.Total + restTotal,
            pending.Count,
            [.. Ordered(shown, book).Select(r => ToDto(r, book))]);
    }

    /// <summary>
    /// Xuất bảng tổng hợp: <paramref name="format"/> <c>pdf</c> (khoa/phòng, A4 ngang, có chỗ ký) hoặc <c>xlsx</c> (khoa/phòng: cùng khung
    /// bản in, có chỗ ký; toàn viện: bảng dữ liệu có cột khoa/phòng; <paramref name="detail"/>: mỗi đề nghị đã duyệt một dòng).
    /// </summary>
    public async Task<Result<OvertimeFile>> ExportAsync(
        Guid? departmentId, int year, int month, string? format, bool detail, CancellationToken cancellationToken)
    {
        var pdfWanted = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
        if (!pdfWanted && !string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return Error.ValidationField("format", "Chọn định dạng xlsx hoặc pdf.");
        }

        if (pdfWanted && (departmentId is null || detail))
        {
            return Error.ValidationField(
                departmentId is null ? "departmentId" : "detail",
                "Bản in PDF là bảng tổng hợp của một khoa/phòng (có chỗ ký): chọn khoa/phòng; bảng toàn viện và bảng chi tiết xuất Excel.");
        }

        var summary = await SummaryAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false);
        if (summary.IsFailure)
        {
            return summary.Error!;
        }

        var dto = summary.Value;
        var printed = await PrintedTextAsync(cancellationToken).ConfigureAwait(false);
        if (pdfWanted)
        {
            return new OvertimeFile(
                pdf.Render(await DocumentAsync(dto, printed, cancellationToken).ConfigureAwait(false)),
                "application/pdf",
                $"lam-them-gio-{year}-{month:D2}.pdf");
        }

        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        if (!detail && dto.DepartmentId is not null)
        {
            return new OvertimeFile(
                workbook.Write(await DocumentAsync(dto, printed, cancellationToken).ConfigureAwait(false)),
                writer.ContentType,
                $"lam-them-gio-{year}-{month:D2}.{writer.FileExtension}");
        }

        var data = detail
            ? new TabularData("Chi tiết làm thêm giờ", DetailColumns(dto), DetailRows(dto), Properties(dto, printed))
            : new TabularData("Tổng hợp làm thêm giờ", SummaryColumns(dto), SummaryRows(dto), Properties(dto, printed));
        using var stream = new MemoryStream();
        await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        var name = $"lam-them-gio{(dto.DepartmentId is null ? "-toan-vien" : string.Empty)}{(detail ? "-chi-tiet" : string.Empty)}-{year}-{month:D2}";
        return new OvertimeFile(stream.ToArray(), writer.ContentType, $"{name}.{writer.FileExtension}");
    }

    private async Task<OvertimeSummaryDocument> DocumentAsync(OvertimeSummaryDto dto, string printed, CancellationToken cancellationToken)
    {
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        var rows = dto.Rows
            .Select((r, i) => new OvertimeSummaryDocumentRow(
                (i + 1).ToString(CultureInfo.InvariantCulture), r.FullName, r.Title, HourCells(r.Pay, r.RestMinutes, r.TotalMinutes), RowNote(r, dto.Limits)))
            .ToList();
        return new OvertimeSummaryDocument(
            info.ParentAgency,
            info.Name,
            logo,
            "BẢNG TỔNG HỢP LÀM THÊM GIỜ",
            $"{dto.DepartmentName} · Kỳ chấm công tháng {dto.Month:D2}/{dto.Year} (từ {Text(dto.From)} đến {Text(dto.To)})",
            StatusText(dto),
            rows,
            new OvertimeSummaryDocumentRow(string.Empty, "Cộng", null, HourCells(dto.PayTotal, dto.RestTotal, dto.Total), null),
            Notes(dto.Limits),
            SummarySigners,
            printed);
    }

    /// <summary>Dòng chữ đỏ khi bảng chưa chốt: còn đề nghị chờ duyệt, có giờ tạm tính.</summary>
    private static string? StatusText(OvertimeSummaryDto dto)
    {
        List<string> parts = [];
        if (dto.PendingCount > 0)
        {
            parts.Add($"còn {dto.PendingCount} đề nghị chờ duyệt (chưa có trong bảng)");
        }

        if (dto.Rows.Any(r => r.HasProvisional))
        {
            parts.Add("có giờ tạm tính (khoảng làm thêm chưa kết thúc)");
        }

        return parts.Count == 0 ? null : $"Chưa chốt: {string.Join("; ", parts)}.";
    }

    private static IReadOnlyList<string> Notes(OvertimeLimitsDto limits) =>
    [
        "Giờ làm thêm tính theo điểm danh trong khoảng giờ được duyệt, mỗi lần làm thêm làm tròn xuống 15 phút; ban đêm từ 22 giờ đến 6 giờ sáng hôm sau.",
        $"Mức cảnh báo: {limits.WorkdayHours} giờ mỗi ngày thường, {limits.RestDayHours} giờ mỗi ngày nghỉ, lễ, Tết; {limits.MonthHours} giờ mỗi kỳ chấm công; {limits.YearHours} giờ mỗi năm.",
        "Phần mềm chỉ tính giờ; tiền làm thêm giờ do Phòng Tài chính – Kế toán tính.",
    ];

    private static string? RowNote(OvertimeSummaryRowDto row, OvertimeLimitsDto limits)
    {
        List<string> parts = [];
        if (row.OverMonthLimit)
        {
            parts.Add($"Vượt {limits.MonthHours} giờ/kỳ");
        }

        if (row.HasOverLimitApproval)
        {
            parts.Add("Duyệt vượt mức");
        }

        if (row.HasProvisional)
        {
            parts.Add("Tạm tính");
        }

        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>9 ô giờ in (6 loại, cộng thanh toán, nghỉ bù để trống khi 0; tổng cộng luôn in).</summary>
    private static IReadOnlyList<decimal?> HourCells(OvertimeMinutesDto pay, int rest, int total) =>
    [
        Blank(pay.WorkdayDay),
        Blank(pay.WorkdayNight),
        Blank(pay.RestDayDay),
        Blank(pay.RestDayNight),
        Blank(pay.HolidayDay),
        Blank(pay.HolidayNight),
        Blank(pay.Total),
        Blank(rest),
        HoursValue(total),
    ];

    private static decimal? Blank(int minutes) => minutes == 0 ? null : HoursValue(minutes);

    /// <summary>Số giờ thập phân (2 chữ số): 165 phút là 2,75.</summary>
    private static decimal HoursValue(int minutes) => Math.Round(minutes / 60m, 2, MidpointRounding.AwayFromZero);

    private static IReadOnlyList<KeyValuePair<string, string>> Properties(OvertimeSummaryDto dto, string printed) =>
    [
        new("Khoa/phòng", dto.DepartmentName ?? "Toàn viện"),
        new("Kỳ chấm công", $"Tháng {dto.Month:D2}/{dto.Year} (từ {Text(dto.From)} đến {Text(dto.To)})"),
        new("Bảng chấm công của kỳ", dto.DepartmentId is null ? "Xem từng khoa/phòng" : SheetText(dto.SheetStatus)),
        new("Đề nghị chờ duyệt (không có trong file)", dto.PendingCount.ToString(CultureInfo.InvariantCulture)),
        new("Đơn vị", "Giờ (số thập phân: 2,75 là 2 giờ 45 phút)"),
        .. Notes(dto.Limits).Select((note, i) => new KeyValuePair<string, string>($"Ghi chú {i + 1}", note)),
        new("Người xuất", printed),
    ];

    private static string SheetText(AttendanceSheetStatus? status) => status switch
    {
        AttendanceSheetStatus.Submitted => "Đã gửi Phòng TCCB",
        AttendanceSheetStatus.Approved => "Phòng TCCB đã duyệt",
        AttendanceSheetStatus.Draft => "Khoa/phòng đang ghi",
        _ => "Chưa tạo",
    };

    private static IReadOnlyList<TabularColumn> SummaryColumns(OvertimeSummaryDto dto) =>
    [
        new("STT", TabularCellKind.Number, 6),
        new("Họ và tên", Width: 28),
        new("Chức danh", Width: 18),
        .. dto.DepartmentId is null ? [new TabularColumn("Khoa/phòng", Width: 28)] : Array.Empty<TabularColumn>(),
        .. HourHeaders.Select(h => new TabularColumn(h, TabularCellKind.Number, 13)),
        new("Số đề nghị", TabularCellKind.Number, 10),
        new("Ghi chú", Width: 30),
    ];

    private static async IAsyncEnumerable<IReadOnlyList<object?>> SummaryRows(
        OvertimeSummaryDto dto, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var number = 0;
        foreach (var row in dto.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            number++;
            yield return
            [
                number,
                row.FullName,
                row.Title,
                .. dto.DepartmentId is null ? [row.DepartmentName] : Array.Empty<object?>(),
                .. HourValues(row.Pay, row.RestMinutes, row.TotalMinutes),
                row.RequestCount,
                RowNote(row, dto.Limits),
            ];
        }

        yield return
        [
            null,
            "Cộng",
            null,
            .. dto.DepartmentId is null ? [null] : Array.Empty<object?>(),
            .. HourValues(dto.PayTotal, dto.RestTotal, dto.Total),
            dto.Rows.Sum(r => r.RequestCount),
            null,
        ];
    }

    private static IEnumerable<object?> HourValues(OvertimeMinutesDto pay, int rest, int total) =>
    [
        HoursValue(pay.WorkdayDay),
        HoursValue(pay.WorkdayNight),
        HoursValue(pay.RestDayDay),
        HoursValue(pay.RestDayNight),
        HoursValue(pay.HolidayDay),
        HoursValue(pay.HolidayNight),
        HoursValue(pay.Total),
        HoursValue(rest),
        HoursValue(total),
    ];

    private static IReadOnlyList<TabularColumn> DetailColumns(OvertimeSummaryDto dto) =>
    [
        new("Ngày", TabularCellKind.Date, 12),
        new("Họ và tên", Width: 28),
        new("Chức danh", Width: 18),
        .. dto.DepartmentId is null ? [new TabularColumn("Khoa/phòng", Width: 28)] : Array.Empty<TabularColumn>(),
        new("Giờ được duyệt", Width: 14),
        new("Nội dung công việc", Width: 36),
        new("Hình thức", Width: 12),
        new("Lập sau", Width: 9),
        new("Giờ được tính (theo điểm danh)", Width: 26),
        .. HourHeaders.Take(6).Select(h => new TabularColumn(h, TabularCellKind.Number, 13)),
        new("Tổng cộng", TabularCellKind.Number, 11),
        new("Người duyệt", Width: 24),
        new("Ghi chú duyệt", Width: 30),
    ];

    private static async IAsyncEnumerable<IReadOnlyList<object?>> DetailRows(
        OvertimeSummaryDto dto, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var request in dto.Details)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var minutes = request.Count?.Minutes ?? new OvertimeMinutesDto(0, 0, 0, 0, 0, 0, 0);
            yield return
            [
                request.Date,
                request.FullName,
                request.Title,
                .. dto.DepartmentId is null ? [request.DepartmentName] : Array.Empty<object?>(),
                $"{Clock(request.StartTime)}–{Clock(request.EndTime)}",
                request.Content,
                request.Compensation == OvertimeCompensation.Pay ? "Thanh toán" : "Nghỉ bù",
                request.IsLate ? "Có" : null,
                CountText(request.Count),
                HoursValue(minutes.WorkdayDay),
                HoursValue(minutes.WorkdayNight),
                HoursValue(minutes.RestDayDay),
                HoursValue(minutes.RestDayNight),
                HoursValue(minutes.HolidayDay),
                HoursValue(minutes.HolidayNight),
                HoursValue(minutes.Total),
                request.DecidedByName,
                request.DecisionNote,
            ];
        }
    }

    /// <summary>"17:00–19:45" khi có giờ được tính; còn lại là lý do không tính.</summary>
    internal static string CountText(OvertimeCountDto? count)
    {
        if (count is null)
        {
            return string.Empty;
        }

        var text = count.State switch
        {
            OvertimeCountState.Counted when count.From is { } from && count.To is { } to =>
                $"{from.ToString("HH:mm", CultureInfo.InvariantCulture)}–{to.ToString("HH:mm", CultureInfo.InvariantCulture)}",
            OvertimeCountState.NoPunch => "Không có điểm danh",
            OvertimeCountState.NoPunchAfterStart => "Không điểm danh sau giờ bắt đầu",
            OvertimeCountState.ArrivedAfterEnd => "Điểm danh sau giờ kết thúc",
            OvertimeCountState.SinglePunch => "Chỉ có một lượt điểm danh",
            OvertimeCountState.UnderRounding => "Dưới 15 phút",
            _ => string.Empty,
        };
        return count.Final ? text : $"{text} (tạm tính)";
    }

    private async Task<string> PrintedTextAsync(CancellationToken cancellationToken)
    {
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);
        return $"In lúc {now.ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)} · {actor.Name}";
    }
}
