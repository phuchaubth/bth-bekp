using Consent.Application.Common;
using Consent.Domain.Common;
using Consent.Application.Personnel;
using Consent.Domain.Attendance;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Công của tôi (quyết định 81): nhân viên xem công của mình theo bảng chấm công của khoa/phòng chính, tự xác nhận công từng ngày (hạn là
/// hết ngày làm việc tiếp theo, quá hạn ghi muộn), đề nghị sửa công; người chấm công của khoa duyệt đề nghị (ghi ô vào bảng chấm công còn
/// ở khoa) hoặc không duyệt kèm lý do; khoa theo dõi số ngày đã xác nhận, xác nhận muộn, chưa xác nhận của từng người.
/// </summary>
public sealed partial class AttendanceService
{
    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    public async Task<Result<AttendanceMeDto>> MeAsync(int? year, int? month, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        var startDay = (await ReadSettingsAsync(cancellationToken).ConfigureAwait(false)).PeriodStartDay;
        var (y, m) = year is { } yy && month is { } mm ? (yy, mm) : AttendanceCalendar.MonthOf(Today, startDay);
        try
        {
            AttendanceCalendar.Period(y, m, startDay);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("month", exception.Message);
        }

        var mine = await MyMonthAsync(me, currentUser.DepartmentId, y, m, cancellationToken).ConfigureAwait(false);
        var confirmations = (await attendance.ListConfirmationsAsync([me], mine.From, mine.To, cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Date);
        var corrections = await attendance.ListCorrectionsAsync(
            new AttendanceCorrectionSearch(UserId: me, From: mine.From, To: mine.To), cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var deadlines = await CalendarAsync(mine.From, mine.To.AddDays(31), cancellationToken).ConfigureAwait(false);
        var today = Today;
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var explanations = (await punches.ListExplanationsAsync(
                new AttendanceExplanationSearch([me], From: mine.From, To: mine.To), cancellationToken).ConfigureAwait(false))
            .Select(e => ToDto(e, names))
            .ToList();
        var days = AttendanceCalendar.Days(mine.From, mine.To).Select((date, i) =>
        {
            var morning = mine.Cells[i * 2];
            var afternoon = mine.Cells[(i * 2) + 1];
            var confirmed = confirmations.GetValueOrDefault(date);
            var punch = mine.Punches.FromDate is not null || mine.Punches.TimesOf(me, date).Count > 0
                ? AttendancePunchService.DayDto(mine.Punches.Day(me, date, mine.Calendar), explanations)
                : null;
            return new AttendanceMeDayDto(
                date,
                mine.Calendar.DayKind(date),
                morning.Code,
                afternoon.Code,
                morning.Locked && afternoon.Locked,
                confirmed is null && date <= today && NeedsConfirmation(morning, afternoon),
                deadlines.NextWorkingDay(date),
                confirmed?.ConfirmedAtUtc,
                confirmed?.Late ?? false,
                punch,
                (punch?.Status is AttendancePunchDayStatus.NoPunch or AttendancePunchDayStatus.MissingIn or AttendancePunchDayStatus.MissingOut)
                    && (morning.Source == AttendanceCellSource.Punch || afternoon.Source == AttendanceCellSource.Punch));
        }).ToList();
        return new AttendanceMeDto(
            y,
            m,
            mine.From,
            mine.To,
            currentUser.DepartmentId,
            currentUser.DepartmentId is { } departmentId ? names.GetValueOrDefault(departmentId) : null,
            mine.Sheet?.Status,
            days,
            catalog.Totals(mine.Cells.Select(c => c.Code)),
            [.. corrections.Select(c => ToDto(c, names))],
            mine.Punches.FromDate,
            explanations);
    }

    /// <summary>Xác nhận công một ngày (hôm nay hoặc ngày đã qua), lưu ký hiệu hai buổi lúc xác nhận.</summary>
    public async Task<Result<AttendanceMeDto>> ConfirmAsync(AttendanceConfirmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        var today = Today;
        if (request.Date > today)
        {
            return Error.ValidationField("date", "Chỉ xác nhận công của hôm nay hoặc ngày đã qua.");
        }

        var startDay = (await ReadSettingsAsync(cancellationToken).ConfigureAwait(false)).PeriodStartDay;
        var (year, month) = AttendanceCalendar.MonthOf(request.Date, startDay);
        var (morning, afternoon) = await MyDayAsync(me, request.Date, year, month, cancellationToken).ConfigureAwait(false);
        if (morning.Locked && afternoon.Locked)
        {
            return Error.BusinessRule("attendance.on_leave", "Ngày nghỉ phép đã duyệt, không cần xác nhận công.");
        }

        if (!NeedsConfirmation(morning, afternoon))
        {
            return Error.BusinessRule("attendance.nothing_to_confirm", "Ngày này không có công để xác nhận.");
        }

        if ((await attendance.ListConfirmationsAsync([me], request.Date, request.Date, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return Error.Conflict("attendance.confirmed", $"Đã xác nhận công ngày {Text(request.Date)}.");
        }

        var calendar = await CalendarAsync(request.Date, request.Date.AddDays(31), cancellationToken).ConfigureAwait(false);
        attendance.AddConfirmation(AttendanceConfirmation.Create(me, request.Date, morning.Code, afternoon.Code, calendar, today, clock.UtcNow));
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.confirmed", $"Đã xác nhận công ngày {Text(request.Date)}.");
        }

        return await MeAsync(year, month, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Đề nghị sửa công của mình (khoa/phòng chính); ô của ngày nghỉ phép đã duyệt không đề nghị được.</summary>
    public async Task<Result<AttendanceCorrectionDto>> CreateCorrectionAsync(AttendanceCorrectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        if (currentUser.DepartmentId is not { } departmentId)
        {
            return Error.BusinessRule("attendance.no_department", "Tài khoản chưa có khoa/phòng chính: nhờ quản trị cập nhật.");
        }

        var today = Today;
        if (request.Date > today)
        {
            return Error.ValidationField("date", "Chỉ đề nghị sửa công của hôm nay hoặc ngày đã qua.");
        }

        if (!Enum.IsDefined(request.Part))
        {
            return Error.ValidationField("part", "Chọn buổi cần sửa: sáng, chiều hoặc cả ngày.");
        }

        var startDay = (await ReadSettingsAsync(cancellationToken).ConfigureAwait(false)).PeriodStartDay;
        var (year, month) = AttendanceCalendar.MonthOf(request.Date, startDay);
        var (morning, afternoon) = await MyDayAsync(me, request.Date, year, month, cancellationToken).ConfigureAwait(false);
        if (Parts(request.Part).Any(half => (half == AttendanceHalf.Morning ? morning : afternoon).Locked))
        {
            return Error.BusinessRule("attendance.on_leave", AttendanceGrid.LockedByLeaveMessage);
        }

        var calendar = await CalendarAsync(request.Date, request.Date, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var code = catalog.ResolveForDay(request.Code, calendar.DayKind(request.Date));
        if (code is null)
        {
            return Error.ValidationField("code", "Chọn ký hiệu có trong danh mục, đang dùng.");
        }

        AttendanceCorrection correction;
        try
        {
            correction = AttendanceCorrection.Create(
                await ActorAsync(cancellationToken).ConfigureAwait(false),
                departmentId,
                request.Date,
                request.Part,
                morning.Code,
                afternoon.Code,
                code,
                request.Reason,
                today,
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("reason", exception.Message);
        }

        attendance.AddCorrection(correction);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(correction, await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Đề nghị sửa công của các khoa/phòng được xem (người chấm công: khoa mình; Phòng TCCB: mọi khoa), mới nhất trước.</summary>
    public async Task<Result<IReadOnlyList<AttendanceCorrectionDto>>> ListCorrectionsAsync(
        AttendanceCorrectionStatus? status, CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager)
        {
            return Forbidden();
        }

        if (status is { } s && !Enum.IsDefined(s))
        {
            return Error.ValidationField("status", "Trạng thái không hợp lệ.");
        }

        var list = await attendance.ListCorrectionsAsync(
            new AttendanceCorrectionSearch(DepartmentIds: Manager ? null : currentUser.DepartmentIds, Status: status), cancellationToken)
            .ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var keepers = list.Any(c => c.Status == AttendanceCorrectionStatus.Pending)
            ? await AttendanceApprovers.KeepersAsync(currentUser, roles, users, cancellationToken).ConfigureAwait(false)
            : AttendanceKeepers.None;
        return Result.Success<IReadOnlyList<AttendanceCorrectionDto>>([.. list.Select(c => ToDto(c, names, keepers))]);
    }

    /// <summary>
    /// Duyệt đề nghị: ghi ký hiệu đề nghị vào bảng chấm công của khoa (bảng phải còn ở khoa). Người duyệt (quyết định 88): người chấm công
    /// khoa/phòng của nhân viên, trừ chính người đề nghị; Phòng TCCB duyệt được đề nghị của người chấm công khoa/phòng đó.
    /// </summary>
    public async Task<Result<AttendanceCorrectionDto>> ApproveCorrectionAsync(
        Guid id, AttendanceDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await DecidableCorrectionAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var correction = loaded.Value;
        var startDay = (await ReadSettingsAsync(cancellationToken).ConfigureAwait(false)).PeriodStartDay;
        var (year, month) = AttendanceCalendar.MonthOf(correction.Date, startDay);
        var sheet = await attendance.GetSheetAsync(correction.DepartmentId, year, month, cancellationToken).ConfigureAwait(false);
        if (sheet is null || !sheet.IsEditable || !sheet.HasMember(correction.UserId))
        {
            var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
            return SheetNotReadyForCorrection(correction, sheet, names.GetValueOrDefault(correction.DepartmentId), year, month, startDay);
        }

        var calendar = await CalendarAsync(sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        var leaves = await attendance.ListApprovedLeavesAsync([correction.UserId], correction.Date, correction.Date, cancellationToken)
            .ConfigureAwait(false);
        var locked = leaves.SelectMany(l => AttendanceGrid.LeaveHalves(l, calendar))
            .Where(h => h.Locked && h.Date == correction.Date)
            .Select(h => h.Half)
            .ToHashSet();
        if (correction.Halves.Any(locked.Contains))
        {
            return Error.BusinessRule("attendance.on_leave", AttendanceGrid.LockedByLeaveMessage);
        }

        // Kiểm tra lại ký hiệu với danh mục và loại ngày lúc duyệt (danh mục, ngày lễ có thể đã đổi sau khi đề nghị).
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var code = catalog.ResolveForDay(correction.RequestedCode, calendar.DayKind(correction.Date));
        if (code is null)
        {
            return Error.BusinessRule(
                "attendance.symbol_inactive",
                $"Ký hiệu {correction.RequestedCode} không còn trong danh mục hoặc đã ngưng dùng: không duyệt được, ghi lý do không duyệt.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            correction.Approve(actor, request.Note, now);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("note", exception.Message);
        }

        try
        {
            foreach (var half in correction.Halves)
            {
                sheet.SetMark(correction.UserId, correction.Date, half, code, actor, now);
            }
        }
        catch (DomainException exception)
        {
            // Ngày ngoài kỳ của bảng (kỳ chấm công đổi sau khi tạo bảng) và các trường hợp tương tự.
            return Error.BusinessRule("attendance.sheet.cell", exception.Message);
        }

        return await SaveCorrectionAsync(correction, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Không duyệt đề nghị (cùng người duyệt như <see cref="ApproveCorrectionAsync"/>); lý do bắt buộc.</summary>
    public async Task<Result<AttendanceCorrectionDto>> RejectCorrectionAsync(
        Guid id, AttendanceDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await DecidableCorrectionAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        try
        {
            loaded.Value.Reject(await ActorAsync(cancellationToken).ConfigureAwait(false), request.Note, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("note", exception.Message);
        }

        return await SaveCorrectionAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người đề nghị hủy đề nghị còn chờ.</summary>
    public async Task<Result<AttendanceCorrectionDto>> CancelCorrectionAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        var correction = await attendance.GetCorrectionAsync(id, cancellationToken).ConfigureAwait(false);
        if (correction is null || correction.UserId != me)
        {
            return NotFoundCorrection();
        }

        try
        {
            correction.Cancel(me, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("attendance.correction.state", exception.Message);
        }

        return await SaveCorrectionAsync(correction, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<AttendanceCorrection>> DecidableCorrectionAsync(Guid id, CancellationToken cancellationToken)
    {
        var correction = await attendance.GetCorrectionAsync(id, cancellationToken).ConfigureAwait(false);
        if (correction is null || !Sees(correction.DepartmentId))
        {
            return NotFoundCorrection();
        }

        // Quyết định 88: không tự duyệt; Phòng TCCB duyệt được đề nghị của người chấm công khoa/phòng đó.
        if (correction.UserId == currentUser.UserId)
        {
            return Error.BusinessRule("attendance.correction.own", AttendanceApprovers.OwnRequestMessage);
        }

        var keepers = await AttendanceApprovers.KeepersAsync(currentUser, roles, users, cancellationToken).ConfigureAwait(false);
        if (!AttendanceApprovers.CanDecide(currentUser, correction.UserId, correction.DepartmentId, keepers))
        {
            return Forbidden();
        }

        if (correction.Status != AttendanceCorrectionStatus.Pending)
        {
            return Error.BusinessRule("attendance.correction.state", "Đề nghị sửa công đã được xử lý hoặc đã hủy.");
        }

        return correction;
    }

    private async Task<Result<AttendanceCorrectionDto>> SaveCorrectionAsync(AttendanceCorrection correction, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.changed", "Dữ liệu vừa được người khác sửa: tải lại rồi làm lại.");
        }

        return ToDto(correction, await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Số ngày (đến hôm nay) cần xác nhận của từng người trên bảng: đã xác nhận đúng hạn, muộn, chưa xác nhận.</summary>
    private async Task<IReadOnlyList<AttendanceConfirmationSummaryDto>> ConfirmationSummariesAsync(
        AttendanceSheet sheet, IReadOnlyList<AttendanceRowDto> rows, AttendanceCalendar calendar, CancellationToken cancellationToken)
    {
        var to = Today < sheet.ToDate ? Today : sheet.ToDate;
        if (to < sheet.FromDate || rows.Count == 0)
        {
            return [.. rows.Select(r => new AttendanceConfirmationSummaryDto(r.UserId, 0, 0, 0))];
        }

        var confirmations = (await attendance.ListConfirmationsAsync([.. rows.Select(r => r.UserId)], sheet.FromDate, to, cancellationToken)
            .ConfigureAwait(false)).ToLookup(c => c.UserId);
        return
        [
            .. rows.Select(row =>
            {
                var byDate = confirmations[row.UserId].ToDictionary(c => c.Date);
                int confirmed = 0, late = 0, missing = 0;
                var i = 0;
                foreach (var date in AttendanceCalendar.Days(sheet.FromDate, to))
                {
                    var morning = row.Cells[i * 2];
                    var afternoon = row.Cells[(i * 2) + 1];
                    i++;
                    if (!NeedsConfirmation(new AttendanceCell(morning.Code, morning.Source, morning.Locked), new AttendanceCell(afternoon.Code, afternoon.Source, afternoon.Locked)))
                    {
                        continue;
                    }

                    if (byDate.GetValueOrDefault(date) is not { } c)
                    {
                        missing++;
                    }
                    else if (c.Late)
                    {
                        late++;
                    }
                    else
                    {
                        confirmed++;
                    }
                }

                return new AttendanceConfirmationSummaryDto(row.UserId, confirmed, late, missing);
            }),
        ];
    }

    private sealed record MyMonth(
        DateOnly From, DateOnly To, AttendanceCalendar Calendar, AttendanceSheet? Sheet, AttendanceCell[] Cells, AttendancePunchBook Punches);

    /// <summary>
    /// Ô của một người trong kỳ theo bảng chấm công của khoa/phòng (chưa có bảng hoặc không có trên bảng thì ô mặc định, theo điểm danh
    /// từ ngày tính công theo điểm danh), kèm điểm danh trong kỳ (giờ làm việc theo khoa/phòng chính).
    /// </summary>
    private async Task<MyMonth> MyMonthAsync(Guid userId, Guid? departmentId, int year, int month, CancellationToken cancellationToken)
    {
        var sheet = departmentId is { } d ? await attendance.GetSheetAsync(d, year, month, cancellationToken).ConfigureAwait(false) : null;
        var startDay = (await ReadSettingsAsync(cancellationToken).ConfigureAwait(false)).PeriodStartDay;
        var (from, to) = sheet is not null ? (sheet.FromDate, sheet.ToDate) : AttendanceCalendar.Period(year, month, startDay);
        var calendar = await CalendarAsync(from, to, cancellationToken).ConfigureAwait(false);
        var book = await PunchBookAsync([new AttendanceStaff(userId, string.Empty, null, departmentId)], from, to, cancellationToken).ConfigureAwait(false);
        if (sheet is { Status: AttendanceSheetStatus.Approved, LockedGrid: { } locked }
            && System.Text.Json.JsonSerializer.Deserialize<List<AttendanceRowDto>>(locked, GridJson)?.FirstOrDefault(r => r.UserId == userId) is { } row)
        {
            return new MyMonth(from, to, calendar, sheet, [.. row.Cells.Select(c => new AttendanceCell(c.Code, c.Source, c.Locked))], book);
        }

        var marks = sheet is not null && sheet.HasMember(userId) ? sheet.Marks.Where(m => m.UserId == userId) : [];
        var leaves = await attendance.ListApprovedLeavesAsync([userId], from, to, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var duties = await DutiesAsync([userId], from, to, calendar, catalog, cancellationToken).ConfigureAwait(false);
        var cells = AttendanceGrid.Build(from, to, [userId], marks, calendar, leaves, DefaultCodes, book, duties)[userId];
        return new MyMonth(from, to, calendar, sheet, cells, book);
    }

    private async Task<(AttendanceCell Morning, AttendanceCell Afternoon)> MyDayAsync(
        Guid userId, DateOnly date, int year, int month, CancellationToken cancellationToken)
    {
        var mine = await MyMonthAsync(userId, currentUser.DepartmentId, year, month, cancellationToken).ConfigureAwait(false);
        var index = AttendanceGrid.Index(mine.From, date, AttendanceHalf.Morning);
        return (mine.Cells[index], mine.Cells[index + 1]);
    }

    private static bool NeedsConfirmation(AttendanceCell morning, AttendanceCell afternoon) =>
        (morning.Code is not null || afternoon.Code is not null) && !(morning.Locked && afternoon.Locked);

    private static IEnumerable<AttendanceHalf> Parts(AttendanceCorrectionPart part) => part switch
    {
        AttendanceCorrectionPart.Morning => [AttendanceHalf.Morning],
        AttendanceCorrectionPart.Afternoon => [AttendanceHalf.Afternoon],
        _ => [AttendanceHalf.Morning, AttendanceHalf.Afternoon],
    };

    private AttendanceExplanationDto ToDto(AttendanceExplanation e, IReadOnlyDictionary<Guid, string> names) =>
        new(
            e.Id,
            e.UserId,
            e.RequestedByName,
            e.DepartmentId,
            names.GetValueOrDefault(e.DepartmentId) ?? string.Empty,
            e.Date,
            e.Kind,
            e.Minutes,
            e.Reason,
            e.Status,
            e.CreatedAtUtc,
            e.DecidedByName,
            e.DecisionNote,
            e.DecidedAtUtc,
            CanDecide: e.Status == AttendanceExplanationStatus.Pending
                && AttendanceApprovers.CanDecide(currentUser, e.UserId, e.DepartmentId, AttendanceKeepers.None));

    private AttendanceCorrectionDto ToDto(AttendanceCorrection c, IReadOnlyDictionary<Guid, string> names, AttendanceKeepers? keepers = null)
    {
        var pending = c.Status == AttendanceCorrectionStatus.Pending;
        return new AttendanceCorrectionDto(
            c.Id,
            c.UserId,
            c.RequestedByName,
            c.DepartmentId,
            names.GetValueOrDefault(c.DepartmentId) ?? string.Empty,
            c.Date,
            c.Part,
            c.CurrentCodes,
            c.RequestedCode,
            c.Reason,
            c.Status,
            c.CreatedAtUtc,
            c.DecidedByName,
            c.DecisionNote,
            c.DecidedAtUtc,
            CanCancel: pending && c.UserId == currentUser.UserId,
            CanDecide: pending && AttendanceApprovers.CanDecide(currentUser, c.UserId, c.DepartmentId, keepers ?? AttendanceKeepers.None));
    }

    /// <summary>Số nhân viên tối đa trả về khi tìm.</summary>
    public const int StaffSearchLimit = 20;

    /// <summary>Tìm nhân viên (họ tên, tên đăng nhập) để thêm vào bảng chấm công: người chấm công, Phòng TCCB.</summary>
    public async Task<Result<IReadOnlyList<AttendanceStaffDto>>> SearchStaffAsync(string? search, CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager)
        {
            return Forbidden();
        }

        var staff = await attendance.SearchStaffAsync(search, StaffSearchLimit, cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AttendanceStaffDto>>(
            [.. staff.Select(s => new AttendanceStaffDto(
                s.UserId, s.FullName, s.Title, s.DepartmentId, s.DepartmentId is { } d ? names.GetValueOrDefault(d) : null))]);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    /// <summary>
    /// Câu báo khi chưa ghi được đề nghị sửa công vào bảng chấm công: nêu rõ người đề nghị, khoa/phòng, tháng và kỳ của bảng (kỳ tính từ
    /// ngày bắt đầu trong cài đặt, mặc định 21 tháng trước đến 20 tháng này, nên ngày 21 trở đi thuộc bảng tháng sau) và cách xử lý từng bước.
    /// </summary>
    private static Error SheetNotReadyForCorrection(
        AttendanceCorrection correction, AttendanceSheet? sheet, string? departmentName, int year, int month, int startDay)
    {
        var department = string.IsNullOrWhiteSpace(departmentName) ? "khoa/phòng của người đề nghị" : departmentName;
        var person = string.IsNullOrWhiteSpace(correction.RequestedByName) ? "Người đề nghị" : correction.RequestedByName;
        var (from, to) = sheet is null ? AttendanceCalendar.Period(year, month, startDay) : (sheet.FromDate, sheet.ToDate);
        var monthText = $"{month:D2}/{year}";
        var which = $"bảng chấm công tháng {monthText} của {department} "
            + $"(kỳ {Text(from)}–{Text(to)}, là bảng chứa ngày {Text(correction.Date)} của đề nghị)";
        if (sheet is null)
        {
            return Error.BusinessRule(
                "attendance.sheet.not_found",
                $"Chưa có {which}. Cách làm: mở Bảng chấm công, chọn tháng {monthText} và {department}, bấm Tạo bảng chấm công, "
                + "rồi duyệt lại đề nghị.");
        }

        if (!sheet.IsEditable)
        {
            return Error.BusinessRule(
                "attendance.sheet.locked",
                $"Không ghi được vào {which} vì bảng đã gửi Phòng TCCB hoặc đã duyệt. Cách làm: nhờ Phòng TCCB bấm Trả lại khoa, rồi duyệt lại "
                + "đề nghị; nếu không sửa nữa thì bấm Không duyệt và ghi lý do.");
        }

        return Error.BusinessRule(
            "attendance.not_member",
            $"{person} không có trên {which}. Cách làm: mở bảng chấm công tháng {monthText} của {department}, bấm Thêm nhân viên (ngay dưới "
            + $"bảng), gõ họ tên, chọn {person}, bấm Thêm, rồi duyệt lại đề nghị. Nếu {person} không làm ở {department} trong kỳ này thì bấm "
            + "Không duyệt và ghi lý do.");
    }

    private static Error NotFoundCorrection() => Error.NotFound("attendance.correction.not_found", "Không tìm thấy đề nghị sửa công.");

    private static Error Unauthorized() => Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
}
