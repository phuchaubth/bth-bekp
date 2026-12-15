using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>
/// Dữ liệu đã đọc để xếp nhóm từng nhân viên từng ngày (<see cref="AttendancePresence"/>: không phải điểm danh, đã vào, vắng có lý do,
/// chưa điểm danh), dùng chung cho Dashboard chấm công (quyết định 89) và thẻ Bảng điểm danh (quyết định 90): lịch làm việc theo
/// khoa/phòng chính, người được miễn điểm danh, ngày lễ, danh mục ký hiệu, lượt điểm danh, ô bảng chấm công từ đơn nghỉ phép đã duyệt,
/// lịch trực đã duyệt và ô người chấm công ghi trên bảng chấm công của khoa/phòng chính. Điểm danh xét cả trước ngày Phòng TCCB chọn tính
/// công theo điểm danh (như Dashboard).
/// </summary>
internal sealed class AttendancePresenceBook
{
    /// <summary>Số tài khoản mỗi lần truy vấn theo danh sách mã (toàn viện có thể hàng nghìn người).</summary>
    private const int IdChunkSize = 500;

    private readonly DateOnly _from;
    private readonly DateOnly _today;
    private readonly TimeOnly _now;
    private readonly AttendanceCalendar _calendar;
    private readonly AttendanceSymbolCatalog _catalog;
    private readonly IReadOnlyDictionary<Guid, AttendanceWorkSchedule> _schedules;
    private readonly HashSet<Guid> _exempt;
    private readonly IReadOnlyDictionary<Guid, AttendanceCell[]> _grid;
    private readonly ILookup<(Guid UserId, DateOnly Date), AttendancePunch> _punches;

    private AttendancePresenceBook(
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
        _from = from;
        _today = today;
        _now = now;
        _calendar = calendar;
        _catalog = catalog;
        _schedules = schedules;
        _exempt = exempt;
        _grid = grid;
        _punches = punches.ToLookup(p => (p.UserId, p.Date));
    }

    /// <summary>
    /// Đọc một lần mọi dữ liệu cần để xếp nhóm các nhân viên trong khoảng ngày. <paramref name="departmentId"/>: khoa/phòng đang xem
    /// (trống là toàn viện), chỉ để giới hạn ô bảng chấm công cần đọc; ô người chấm công ghi chỉ tính trên bảng của khoa/phòng chính.
    /// </summary>
    /// <param name="today">Hôm nay theo giờ bệnh viện.</param>
    /// <param name="now">Giờ hiện tại theo giờ bệnh viện (chưa đến giờ làm của hôm nay).</param>
    public static async Task<AttendancePresenceBook> LoadAsync(
        IAttendancePunchRepository punches,
        IAttendanceRepository attendance,
        Guid? departmentId,
        IReadOnlyList<AttendanceStaff> staff,
        DateOnly from,
        DateOnly to,
        DateOnly today,
        TimeOnly now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(punches);
        ArgumentNullException.ThrowIfNull(attendance);
        ArgumentNullException.ThrowIfNull(staff);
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
        var home = staff.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.First().DepartmentId);
        var marks = (await attendance.ListMarksAsync(departmentId, from, to, cancellationToken).ConfigureAwait(false))
            .Where(m => home.TryGetValue(m.Mark.UserId, out var department) && department == m.DepartmentId)
            .Select(m => m.Mark);
        var grid = AttendanceGrid.Build(from, to, ids, marks, calendar, leaves, AttendanceService.DefaultCodes, punches: null, duties);
        var schedules = home.ToDictionary(h => h.Key, h => AttendancePunchPlans.Schedule(h.Value, campuses, rules));
        return new AttendancePresenceBook(from, today, now, calendar, catalog, schedules, exempt, grid, punchList);
    }

    public bool IsExempt(Guid userId) => _exempt.Contains(userId);

    /// <summary>Lượt điểm danh của người này trong ngày, theo thời điểm.</summary>
    public IReadOnlyList<AttendancePunch> PunchesOf(Guid userId, DateOnly date) =>
        [.. _punches[(userId, date)].OrderBy(p => p.OccurredAtUtc)];

    /// <summary>Nhóm của người này trong ngày (ngày trong khoảng đã đọc).</summary>
    public AttendancePresence Presence(Guid userId, DateOnly date)
    {
        var schedule = _schedules[userId];
        var day = AttendancePunchDay.Evaluate(
            date, _punches[(userId, date)].Select(p => p.Time), schedule, _calendar, _today, applies: !_exempt.Contains(userId));
        var cells = _grid[userId];
        var index = AttendanceGrid.Index(_from, date, AttendanceHalf.Morning);
        var reasons = AttendancePresence.ReasonsOf(cells[index], cells[index + 1], _catalog);
        return AttendancePresence.Classify(day, reasons, schedule.Hours, date == _today ? _now : null);
    }

    /// <summary>Lý do vắng các buổi phải làm như trên Dashboard.</summary>
    public static IReadOnlyList<AttendanceDashboardReasonDto> ReasonDtos(AttendancePresence presence)
    {
        ArgumentNullException.ThrowIfNull(presence);
        return [.. presence.Reasons.Select(r => new AttendanceDashboardReasonDto(r.Half, r.Code, r.Name, r.Source))];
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
}
