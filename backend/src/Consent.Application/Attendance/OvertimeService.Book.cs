using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Đọc một lần mọi dữ liệu cần để hiển thị, kiểm tra các đề nghị làm thêm giờ.</summary>
public sealed partial class OvertimeService
{
    /// <summary>Số tài khoản mỗi lần truy vấn theo danh sách mã (bảng tổng hợp toàn viện có thể hàng nghìn người).</summary>
    private const int IdChunkSize = 500;

    private Task<OvertimeBook> BookAsync(
        OvertimeContext context,
        IReadOnlyCollection<OvertimeRequest> requests,
        IEnumerable<(int Year, int Month)> months,
        bool warnings,
        CancellationToken cancellationToken) =>
        BookAsync(context, [.. requests.Select(r => new OvertimeBookItem(r.UserId, r.DepartmentId, r.Date))], months, warnings, cancellationToken);

    /// <param name="items">Các đề nghị (đã lưu hoặc đang lập) cần tính.</param>
    /// <param name="months">Kỳ chấm công cần thêm trạng thái bảng chấm công (ngoài kỳ của các đề nghị).</param>
    /// <param name="warnings">
    /// Đọc cả đề nghị còn hiệu lực cả năm (mức cảnh báo, trùng giờ) và lịch trực: cần khi lập, duyệt, xem danh sách của khoa; bảng tổng
    /// hợp, làm thêm giờ của tôi không cần.
    /// </param>
    private async Task<OvertimeBook> BookAsync(
        OvertimeContext context,
        IReadOnlyCollection<OvertimeBookItem> items,
        IEnumerable<(int Year, int Month)> months,
        bool warnings,
        CancellationToken cancellationToken)
    {
        var userIds = items.Select(i => i.UserId).Distinct().ToList();
        var names = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        var heads = await HeadsAsync(cancellationToken).ConfigureAwait(false);
        var staff = (await ChunkedAsync(userIds, chunk => attendance.ListStaffAsync(chunk, cancellationToken)).ConfigureAwait(false))
            .GroupBy(s => s.UserId)
            .ToDictionary(g => g.Key, g => g.First());

        Dictionary<(Guid DepartmentId, int Year, int Month), AttendanceSheetStatus> sheets = [];
        foreach (var (year, month) in items.Select(i => AttendanceCalendar.MonthOf(i.Date, context.StartDay)).Concat(months).Distinct())
        {
            foreach (var sheet in await attendance.ListSheetsAsync(year, month, cancellationToken).ConfigureAwait(false))
            {
                sheets[(sheet.DepartmentId, year, month)] = sheet.Status;
            }
        }

        if (items.Count == 0)
        {
            return new OvertimeBook(
                context, VietnamNow, heads, names, staff, sheets, new AttendanceCalendar([]), [], new Dictionary<Guid, AttendanceDepartmentRule>(), [], null, []);
        }

        var from = items.Min(i => i.Date);
        var to = items.Max(i => i.Date);

        // Khoảng làm thêm dài nhất gần 24 giờ (qua đêm), điểm danh tính đến 4 giờ sau giờ kết thúc: cần đến hết ngày thứ hai sau ngày cuối.
        var calendar = new AttendanceCalendar(
            (await attendance.ListHolidaysAsync(from, to.AddDays(2), cancellationToken).ConfigureAwait(false)).Select(h => h.Date));
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        var rules = (await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.DepartmentId);
        var punchTimes = (await ChunkedAsync(userIds, chunk => punches.ListPunchesAsync(chunk, from, to.AddDays(2), cancellationToken)).ConfigureAwait(false))
            .Select(p => (p.UserId, Time: p.Date.ToDateTime(p.Time)));

        if (!warnings)
        {
            return new OvertimeBook(context, VietnamNow, heads, names, staff, sheets, calendar, campuses, rules, punchTimes, null, []);
        }

        // Mức cảnh báo tính trên đề nghị chờ duyệt, đã duyệt của cả kỳ chấm công và cả năm dương lịch của từng ngày.
        var limitFrom = Min(PeriodOf(from, context.StartDay).From, new DateOnly(from.Year, 1, 1));
        var limitTo = Max(PeriodOf(to, context.StartDay).To, new DateOnly(to.Year, 12, 31));
        var active = await ChunkedAsync(
                userIds,
                chunk => overtime.ListAsync(new OvertimeSearch(UserIds: chunk, Statuses: ActiveStatuses, From: limitFrom, To: limitTo), cancellationToken))
            .ConfigureAwait(false);

        // Lịch trực đã duyệt của ngày làm thêm và sáng hôm sau (ca qua đêm); bỏ ô nghỉ bù.
        var duties = (await ChunkedAsync(userIds, chunk => attendance.ListApprovedDutiesAsync(chunk, from, to.AddDays(1), cancellationToken)).ConfigureAwait(false))
            .Select(d => d with { Code = catalog.ResolveForDay(d.Code, calendar.DayKind(d.Date)) ?? d.Code })
            .Where(d => catalog.Find(d.Code)?.Category != AttendanceCategory.CompensatoryRest)
            .Select(d => new OvertimeDutyFact(d.UserId, new OvertimeDutyDto(d.Date, d.Code, catalog.Find(d.Code)?.Name)));

        return new OvertimeBook(context, VietnamNow, heads, names, staff, sheets, calendar, campuses, rules, punchTimes, active, duties);
    }

    /// <summary>Kỳ chấm công (từ ngày, đến ngày) chứa ngày này.</summary>
    private static (DateOnly From, DateOnly To) PeriodOf(DateOnly date, int startDay)
    {
        var (year, month) = AttendanceCalendar.MonthOf(date, startDay);
        return AttendanceCalendar.Period(year, month, startDay);
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    private static async Task<List<T>> ChunkedAsync<T>(IReadOnlyList<Guid> ids, Func<Guid[], Task<IReadOnlyList<T>>> load)
    {
        List<T> all = [];
        foreach (var chunk in ids.Chunk(IdChunkSize))
        {
            all.AddRange(await load(chunk).ConfigureAwait(false));
        }

        return all;
    }

    private sealed record OvertimeDutyFact(Guid UserId, OvertimeDutyDto Duty);

    /// <summary>Dữ liệu đã đọc của các đề nghị: tên, Trưởng khoa, trạng thái bảng chấm công, lịch, điểm danh, đề nghị còn hiệu lực, lịch trực.</summary>
    private sealed class OvertimeBook
    {
        private readonly OvertimeContext _context;
        private readonly DateTime _now;
        private readonly IReadOnlyDictionary<Guid, string> _departmentNames;
        private readonly IReadOnlyDictionary<Guid, AttendanceStaff> _staff;
        private readonly IReadOnlyDictionary<(Guid DepartmentId, int Year, int Month), AttendanceSheetStatus> _sheets;
        private readonly IReadOnlyList<AttendanceCampus> _campuses;
        private readonly IReadOnlyDictionary<Guid, AttendanceDepartmentRule> _rules;
        private readonly Dictionary<Guid, AttendanceWorkSchedule> _schedules = [];
        private readonly ILookup<Guid, DateTime> _punches;
        private readonly ILookup<Guid, OvertimeRequest> _active;
        private readonly ILookup<Guid, OvertimeDutyDto> _duties;

        public OvertimeBook(
            OvertimeContext context,
            DateTime now,
            OvertimeHeads heads,
            IReadOnlyDictionary<Guid, string> departmentNames,
            IReadOnlyDictionary<Guid, AttendanceStaff> staff,
            IReadOnlyDictionary<(Guid DepartmentId, int Year, int Month), AttendanceSheetStatus> sheets,
            AttendanceCalendar calendar,
            IReadOnlyList<AttendanceCampus> campuses,
            IReadOnlyDictionary<Guid, AttendanceDepartmentRule> rules,
            IEnumerable<(Guid UserId, DateTime Time)> punches,
            IEnumerable<OvertimeRequest>? active,
            IEnumerable<OvertimeDutyFact> duties)
        {
            _context = context;
            _now = now;
            Heads = heads;
            _departmentNames = departmentNames;
            _staff = staff;
            _sheets = sheets;
            Calendar = calendar;
            _campuses = campuses;
            _rules = rules;
            _punches = punches.ToLookup(p => p.UserId, p => p.Time);
            HasWarnings = active is not null;
            _active = (active ?? []).Where(r => r.IsActive).ToLookup(r => r.UserId);
            _duties = duties.ToLookup(d => d.UserId, d => d.Duty);
        }

        public int StartDay => _context.StartDay;

        public OvertimeLimits Limits => _context.Limits;

        public OvertimeHeads Heads { get; }

        /// <summary>Đã đọc đề nghị còn hiệu lực và lịch trực: tính được cảnh báo, trùng giờ.</summary>
        public bool HasWarnings { get; }

        public AttendanceCalendar Calendar { get; }

        public string DepartmentName(Guid departmentId) => _departmentNames.GetValueOrDefault(departmentId) ?? string.Empty;

        public AttendanceStaff? Staff(Guid userId) => _staff.GetValueOrDefault(userId);

        public string FullName(Guid userId) => _staff.GetValueOrDefault(userId)?.FullName ?? UnknownName;

        public AttendanceSheetStatus? SheetStatus(Guid departmentId, int year, int month) =>
            _sheets.TryGetValue((departmentId, year, month), out var status) ? status : null;

        /// <summary>Lịch làm việc của khoa/phòng lập đề nghị (giờ hành chính, thứ Bảy): xác định ngày thường, ngày nghỉ hằng tuần.</summary>
        public AttendanceWorkSchedule Schedule(Guid departmentId)
        {
            if (!_schedules.TryGetValue(departmentId, out var schedule))
            {
                schedule = AttendancePunchPlans.Schedule(departmentId, _campuses, _rules);
                _schedules[departmentId] = schedule;
            }

            return schedule;
        }

        public OvertimeDayKind DayKind(Guid departmentId, DateOnly date) => OvertimeHours.DayKind(date, Schedule(departmentId), Calendar);

        /// <summary>Giờ được tính theo điểm danh.</summary>
        public OvertimeCount Count(OvertimeRequest request) =>
            OvertimeHours.Count(
                request.Date, request.StartTime, request.EndTime, _punches[request.UserId], date => DayKind(request.DepartmentId, date), _now);

        /// <summary>Đề nghị chờ duyệt, đã duyệt của người này (mọi khoa/phòng).</summary>
        public IEnumerable<OvertimeRequest> ActiveOf(Guid userId) => _active[userId].Where(r => r.IsActive);

        /// <summary>
        /// Mức cảnh báo bị vượt nếu tính cả đề nghị <paramref name="requestId"/> (null: đề nghị đang lập) với số phút
        /// <paramref name="plannedMinutes"/>: tổng giờ dự kiến của ngày, kỳ chấm công, năm của <paramref name="date"/>.
        /// </summary>
        public IReadOnlyList<OvertimeExcess> Excesses(Guid userId, Guid departmentId, DateOnly date, int plannedMinutes, Guid? requestId)
        {
            var (from, to) = PeriodOf(date, StartDay);
            var others = ActiveOf(userId).Where(r => r.Id != requestId).ToList();
            var day = plannedMinutes + others.Where(r => r.Date == date).Sum(r => r.PlannedMinutes);
            var period = plannedMinutes + others.Where(r => r.Date >= from && r.Date <= to).Sum(r => r.PlannedMinutes);
            var year = plannedMinutes + others.Where(r => r.Date.Year == date.Year).Sum(r => r.PlannedMinutes);
            return Limits.Excesses(day, DayKind(departmentId, date) == OvertimeDayKind.Workday, period, year);
        }

        /// <summary>Lịch trực đã duyệt của người này trong ngày làm thêm (và sáng hôm sau khi khoảng làm thêm qua đêm).</summary>
        public IReadOnlyList<OvertimeDutyDto> Duties(Guid userId, DateOnly date, TimeOnly start, TimeOnly end)
        {
            var last = end > start ? date : date.AddDays(1);
            return [.. _duties[userId].Where(d => d.Date >= date && d.Date <= last).Distinct().OrderBy(d => d.Date).ThenBy(d => d.Code, StringComparer.Ordinal)];
        }

        public OvertimeRegularOverlap? RegularOverlap(Guid departmentId, DateOnly date, TimeOnly start, TimeOnly end) =>
            OvertimeHours.RegularOverlap(date, start, end, Schedule(departmentId), Calendar);
    }
}

/// <summary>Một đề nghị (đã lưu hoặc đang lập) cần tính: người làm thêm, khoa/phòng lập, ngày.</summary>
internal readonly record struct OvertimeBookItem(Guid UserId, Guid DepartmentId, DateOnly Date);
