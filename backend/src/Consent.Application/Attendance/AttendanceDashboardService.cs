using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Personnel;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Dashboard chấm công (quyết định 89), thẻ mở sẵn của trang Theo dõi điểm danh. Người chấm công khoa/phòng, Trưởng khoa
/// (<see cref="Permissions.AttendanceDepartment"/>) xem khoa/phòng của mình; Phòng TCCB (<see cref="Permissions.AttendanceManage"/>)
/// và Ban Giám đốc (<see cref="Permissions.AttendanceOverview"/>) xem toàn viện và từng khoa/phòng. Nhân viên tính theo khoa/phòng
/// chính (như trang Theo dõi điểm danh); trong ngày mỗi người là không phải điểm danh, đã vào, vắng có lý do hoặc chưa điểm danh
/// (<see cref="AttendancePresence"/>). Lý do vắng lấy từ đơn nghỉ phép đã duyệt, lịch trực đã duyệt và ký hiệu người chấm công đã ghi
/// trên bảng chấm công của khoa/phòng chính. Đi trễ, về sớm tính theo điểm danh như trang Theo dõi điểm danh, kể cả trước ngày Phòng
/// TCCB chọn tính công theo điểm danh (giao diện ghi rõ). Không xem được ngày chưa đến.
/// </summary>
public sealed class AttendanceDashboardService(
    IAttendancePunchRepository punches,
    IAttendanceRepository attendance,
    IDepartmentRepository departments,
    ISystemSettingRepository settings,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số lượt mới nhất của nhật ký điểm danh trả về mỗi lần.</summary>
    public const int LogLimit = 300;

    /// <summary>Số ngày của xu hướng (đến ngày đang xem).</summary>
    public const int TrendDays = 7;

    /// <summary>Số tài khoản mỗi lần truy vấn theo danh sách mã (toàn viện có thể hàng nghìn người).</summary>
    private const int IdChunkSize = 500;

    private bool Keeper => currentUser.HasPermission(Permissions.AttendanceDepartment);

    private bool Manager => currentUser.HasPermission(Permissions.AttendanceManage);

    private bool Overview => currentUser.HasPermission(Permissions.AttendanceOverview);

    private DateTimeOffset VietnamNow => clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);

    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    /// <summary>Dashboard một ngày (mặc định hôm nay): toàn viện khi <paramref name="departmentId"/> trống, hoặc một khoa/phòng.</summary>
    public async Task<Result<AttendanceDashboardDto>> GetAsync(Guid? departmentId, DateOnly? date, CancellationToken cancellationToken)
    {
        var day = date ?? Today;
        if (Check(departmentId, day) is { } error)
        {
            return error;
        }

        var scope = await ScopeAsync(departmentId, cancellationToken).ConfigureAwait(false);
        if (scope is null)
        {
            return NotFoundDepartment();
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var book = await BookAsync(scope, day, day, cancellationToken).ConfigureAwait(false);
        var people = scope.Staff.Select(s => (Staff: s, Presence: book.Presence(s.UserId, day))).ToList();
        var settingsNow = AttendanceSettings.Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));
        var log = Log(book, people, day, names);
        return new AttendanceDashboardDto(
            scope.DepartmentId,
            scope.DepartmentId is { } id ? names.GetValueOrDefault(id) : null,
            day,
            day == Today,
            settingsNow.PunchFromDate,
            clock.UtcNow,
            Totals(people.Select(p => p.Presence)),
            scope.DepartmentId is null
                ?
                [
                    .. people.Where(p => p.Staff.DepartmentId is not null)
                        .GroupBy(p => p.Staff.DepartmentId!.Value)
                        .Select(g => new AttendanceDashboardDepartmentDto(
                            g.Key, names.GetValueOrDefault(g.Key) ?? string.Empty, Totals(g.Select(p => p.Presence))))
                        .OrderBy(d => d.DepartmentName, StringComparer.CurrentCulture),
                ]
                : [],
            scope.DepartmentId is null ? [] : [.. people.Select(p => PersonDto(p.Staff, p.Presence, book.IsExempt(p.Staff.UserId)))],
            [.. log.Take(LogLimit)],
            log.Count);
    }

    /// <summary>Số liệu từng ngày của <see cref="TrendDays"/> ngày đến ngày <paramref name="date"/> (mặc định hôm nay).</summary>
    public async Task<Result<AttendanceDashboardTrendDto>> TrendAsync(Guid? departmentId, DateOnly? date, CancellationToken cancellationToken)
    {
        var to = date ?? Today;
        if (Check(departmentId, to) is { } error)
        {
            return error;
        }

        var scope = await ScopeAsync(departmentId, cancellationToken).ConfigureAwait(false);
        if (scope is null)
        {
            return NotFoundDepartment();
        }

        var from = to.AddDays(1 - TrendDays);
        var book = await BookAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        List<AttendanceDashboardTrendDayDto> days = [];
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var current = day;
            days.Add(new AttendanceDashboardTrendDayDto(day, Totals(scope.Staff.Select(s => book.Presence(s.UserId, current)))));
        }

        return new AttendanceDashboardTrendDto(scope.DepartmentId, days);
    }

    /// <summary>Quyền xem và ngày hợp lệ; null là được.</summary>
    private Error? Check(Guid? departmentId, DateOnly day)
    {
        var allowed = departmentId is { } id
            ? Manager || Overview || (Keeper && currentUser.DepartmentIds.Contains(id))
            : Manager || Overview;
        if (!allowed)
        {
            return Error.Forbidden("attendance.forbidden", "Bạn không có quyền xem dashboard chấm công này.");
        }

        return day > Today ? Error.ValidationField("date", "Chưa đến ngày này: chọn hôm nay hoặc ngày đã qua.") : null;
    }

    private sealed record DashboardScope(Guid? DepartmentId, IReadOnlyList<AttendanceStaff> Staff);

    /// <summary>Nhân viên của khoa/phòng (khoa/phòng chính) hoặc toàn viện; null khi không có khoa/phòng này.</summary>
    private async Task<DashboardScope?> ScopeAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        if (departmentId is not { } id)
        {
            return new DashboardScope(null, await attendance.ListAllStaffAsync(cancellationToken).ConfigureAwait(false));
        }

        return await departments.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) is null
            ? null
            : new DashboardScope(id, await attendance.ListDepartmentStaffAsync(id, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Đọc một lần mọi dữ liệu cần để xếp nhóm nhân viên trong khoảng ngày.</summary>
    private async Task<PresenceBook> BookAsync(DashboardScope scope, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var staff = scope.Staff;
        var ids = staff.Select(s => s.UserId).ToList();
        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        var rules = (await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.DepartmentId);
        var exempt = (await punches.ListExemptionsAsync(cancellationToken).ConfigureAwait(false)).Select(e => e.UserId).ToHashSet();
        var calendar = new AttendanceCalendar(
            (await attendance.ListHolidaysAsync(from, to, cancellationToken).ConfigureAwait(false)).Select(h => h.Date));
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var punchList = await ChunkedAsync(ids, chunk => punches.ListPunchesAsync(chunk, from, to, cancellationToken)).ConfigureAwait(false);
        var leaves = await ChunkedAsync(ids, chunk => attendance.ListApprovedLeavesAsync(chunk, from, to, cancellationToken)).ConfigureAwait(false);
        var duties = (await ChunkedAsync(ids, chunk => attendance.ListApprovedDutiesAsync(chunk, from, to, cancellationToken)).ConfigureAwait(false))
            .Select(d => d with { Code = catalog.ResolveForDay(d.Code, calendar.DayKind(d.Date)) ?? d.Code });

        // Ô người chấm công ghi: chỉ trên bảng chấm công của khoa/phòng chính của người đó.
        var home = staff.ToDictionary(s => s.UserId, s => s.DepartmentId);
        var marks = (await attendance.ListMarksAsync(scope.DepartmentId, from, to, cancellationToken).ConfigureAwait(false))
            .Where(m => home.TryGetValue(m.Mark.UserId, out var department) && department == m.DepartmentId)
            .Select(m => m.Mark);
        var grid = AttendanceGrid.Build(from, to, ids, marks, calendar, leaves, AttendanceService.DefaultCodes, punches: null, duties);
        var schedules = staff.ToDictionary(s => s.UserId, s => AttendancePunchPlans.Schedule(s.DepartmentId, campuses, rules));
        return new PresenceBook(
            from, Today, TimeOnly.FromDateTime(VietnamNow.DateTime), calendar, catalog, schedules, exempt, grid, punchList);
    }

    private static async Task<List<T>> ChunkedAsync<T>(IReadOnlyList<Guid> ids, Func<Guid[], Task<IReadOnlyList<T>>> load)
    {
        List<T> all = [];
        foreach (var chunk in ids.Chunk(IdChunkSize))
        {
            all.AddRange(await load(chunk).ConfigureAwait(false));
        }

        return all;
    }

    /// <summary>
    /// Nhật ký điểm danh trong ngày, mới nhất trước: lượt vào là lần đầu trong ngày (ngày đã qua chỉ có một lần sau giữa giờ làm là lượt
    /// ra); đi trễ ở lượt vào, về sớm ở lượt ra cuối khi quá số phút cho phép.
    /// </summary>
    private static List<AttendanceDashboardLogDto> Log(
        PresenceBook book,
        IEnumerable<(AttendanceStaff Staff, AttendancePresence Presence)> people,
        DateOnly day,
        IReadOnlyDictionary<Guid, string> names)
    {
        List<AttendanceDashboardLogDto> log = [];
        foreach (var (person, presence) in people)
        {
            var list = book.PunchesOf(person.UserId, day);
            if (list.Count == 0)
            {
                continue;
            }

            var evaluated = presence.Day;
            for (var i = 0; i < list.Count; i++)
            {
                var punch = list[i];
                var isIn = i == 0 && evaluated.In is not null;
                var isLast = i == list.Count - 1 && evaluated.Out is not null;
                log.Add(new AttendanceDashboardLogDto(
                    punch.OccurredAtUtc,
                    punch.Time,
                    person.UserId,
                    person.FullName,
                    person.DepartmentId,
                    person.DepartmentId is { } home ? names.GetValueOrDefault(home) : null,
                    isIn,
                    punch.Method,
                    punch.DepartmentId,
                    punch.DepartmentId is { } at ? names.GetValueOrDefault(at) : null,
                    isIn && evaluated.LateBeyondGrace ? evaluated.LateMinutes : 0,
                    isLast && evaluated.EarlyBeyondGrace ? evaluated.EarlyMinutes : 0));
            }
        }

        return [.. log.OrderByDescending(l => l.OccurredAtUtc).ThenBy(l => l.FullName, StringComparer.CurrentCulture)];
    }

    private static AttendanceDashboardPersonDto PersonDto(AttendanceStaff staff, AttendancePresence presence, bool exempt) =>
        new(
            staff.UserId,
            staff.FullName,
            staff.Title,
            presence.Group,
            exempt,
            presence.Late,
            presence.Early,
            presence.NotDueYet,
            presence.Day.Status,
            presence.Day.In,
            presence.Day.Out,
            presence.Day.LateMinutes,
            presence.Day.EarlyMinutes,
            [.. presence.Reasons.Select(r => new AttendanceDashboardReasonDto(r.Half, r.Code, r.Name, r.Source))]);

    /// <summary>Đếm theo nhóm; tỉ lệ có mặt = đã vào ÷ (đã vào + chưa điểm danh), tức đã vào ÷ (phải điểm danh − vắng có lý do).</summary>
    internal static AttendanceDashboardTotalsDto Totals(IEnumerable<AttendancePresence> list)
    {
        int staff = 0, present = 0, late = 0, early = 0, excused = 0, missing = 0, notDueYet = 0;
        foreach (var presence in list)
        {
            staff++;
            switch (presence.Group)
            {
                case AttendancePresenceGroup.Present:
                    present++;
                    break;
                case AttendancePresenceGroup.Excused:
                    excused++;
                    break;
                case AttendancePresenceGroup.Missing:
                    missing++;
                    break;
            }

            late += presence.Late ? 1 : 0;
            early += presence.Early ? 1 : 0;
            notDueYet += presence.NotDueYet ? 1 : 0;
        }

        var expected = present + missing;
        decimal? rate = expected == 0 ? null : Math.Round(100m * present / expected, 1, MidpointRounding.AwayFromZero);
        return new AttendanceDashboardTotalsDto(staff, present + excused + missing, present, late, early, excused, missing, notDueYet, rate);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private static Error NotFoundDepartment() => Error.NotFound("attendance.department.not_found", "Không tìm thấy khoa/phòng.");

    /// <summary>Dữ liệu đã đọc của các nhân viên trong khoảng ngày; xếp nhóm từng người từng ngày.</summary>
    private sealed class PresenceBook(
        DateOnly from,
        DateOnly today,
        TimeOnly now,
        AttendanceCalendar calendar,
        AttendanceSymbolCatalog catalog,
        IReadOnlyDictionary<Guid, AttendanceWorkSchedule> schedules,
        HashSet<Guid> exempt,
        IReadOnlyDictionary<Guid, AttendanceCell[]> grid,
        IEnumerable<AttendancePunch> punches)
    {
        private readonly ILookup<(Guid UserId, DateOnly Date), AttendancePunch> _punches = punches.ToLookup(p => (p.UserId, p.Date));

        public bool IsExempt(Guid userId) => exempt.Contains(userId);

        public IReadOnlyList<AttendancePunch> PunchesOf(Guid userId, DateOnly date) =>
            [.. _punches[(userId, date)].OrderBy(p => p.OccurredAtUtc)];

        public AttendancePresence Presence(Guid userId, DateOnly date)
        {
            var schedule = schedules[userId];
            var day = AttendancePunchDay.Evaluate(
                date, _punches[(userId, date)].Select(p => p.Time), schedule, calendar, today, applies: !exempt.Contains(userId));
            var cells = grid[userId];
            var index = AttendanceGrid.Index(from, date, AttendanceHalf.Morning);
            var reasons = AttendancePresence.ReasonsOf(cells[index], cells[index + 1], catalog);
            return AttendancePresence.Classify(day, reasons, schedule.Hours, date == today ? now : null);
        }
    }
}
