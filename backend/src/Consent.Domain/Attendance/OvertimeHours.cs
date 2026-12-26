using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>Số phút làm thêm theo loại ngày (ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết) và ban ngày, ban đêm (22 giờ – 6 giờ).</summary>
public sealed record OvertimeMinutes(int WorkdayDay, int WorkdayNight, int RestDayDay, int RestDayNight, int HolidayDay, int HolidayNight)
{
    public static OvertimeMinutes Zero { get; } = new(0, 0, 0, 0, 0, 0);

    public int Total => WorkdayDay + WorkdayNight + RestDayDay + RestDayNight + HolidayDay + HolidayNight;

    public OvertimeMinutes Add(OvertimeMinutes other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new OvertimeMinutes(
            WorkdayDay + other.WorkdayDay,
            WorkdayNight + other.WorkdayNight,
            RestDayDay + other.RestDayDay,
            RestDayNight + other.RestDayNight,
            HolidayDay + other.HolidayDay,
            HolidayNight + other.HolidayNight);
    }

    public OvertimeMinutes Add(OvertimeDayKind kind, bool night, int minutes) => (kind, night) switch
    {
        (OvertimeDayKind.Holiday, false) => this with { HolidayDay = HolidayDay + minutes },
        (OvertimeDayKind.Holiday, true) => this with { HolidayNight = HolidayNight + minutes },
        (OvertimeDayKind.WeeklyRest, false) => this with { RestDayDay = RestDayDay + minutes },
        (OvertimeDayKind.WeeklyRest, true) => this with { RestDayNight = RestDayNight + minutes },
        (_, false) => this with { WorkdayDay = WorkdayDay + minutes },
        _ => this with { WorkdayNight = WorkdayNight + minutes },
    };
}

/// <summary>
/// Giờ làm thêm được tính của một đề nghị: khoảng được tính (giờ bệnh viện, null khi không tính được giờ nào), số phút theo loại.
/// <paramref name="Final"/>: đã qua thời điểm cuối cùng còn nhận lượt điểm danh để tính (trước đó là tạm tính).
/// </summary>
public sealed record OvertimeCount(OvertimeCountState State, DateTime? From, DateTime? To, OvertimeMinutes Minutes, bool Final)
{
    public int TotalMinutes => Minutes.Total;
}

/// <summary>Buổi làm việc hành chính trùng khoảng làm thêm.</summary>
public sealed record OvertimeRegularOverlap(DateOnly Date, AttendanceHalf Half, TimeOnly Start, TimeOnly End);

/// <summary>
/// Tính giờ làm thêm theo điểm danh (quyết định 81d): giờ được tính là phần giao của khoảng đã duyệt với thời gian có mặt, từ lượt điểm
/// danh đầu tiên đến lượt điểm danh cuối cùng trong ngày. Làm thêm ngay sau giờ hành chính chỉ cần điểm danh khi xong việc; không có
/// lượt điểm danh nào sau giờ bắt đầu khoảng duyệt thì không tính. Ca kết thúc muộn hoặc qua đêm tính cả lượt điểm danh đến
/// <see cref="PunchSlackHours"/> giờ sau giờ kết thúc khoảng duyệt. Mỗi lần làm thêm làm tròn xuống bội số
/// <see cref="RoundingMinutes"/> phút (2 giờ 52 phút thành 2 giờ 45 phút), phần bị bỏ ở cuối khoảng. Giờ được tính chia theo loại của
/// từng ngày (giờ sau 0 giờ thuộc ngày hôm sau) và ban ngày, ban đêm.
/// </summary>
public static class OvertimeHours
{
    /// <summary>Làm tròn xuống bội số của số phút này cho mỗi lần làm thêm.</summary>
    public const int RoundingMinutes = 15;

    /// <summary>Số giờ sau giờ kết thúc khoảng duyệt vẫn nhận lượt điểm danh ra (ca kết thúc muộn, qua đêm).</summary>
    public const int PunchSlackHours = 4;

    /// <summary>Giờ bắt đầu ban đêm.</summary>
    public static TimeOnly NightStart { get; } = new(22, 0);

    /// <summary>Giờ kết thúc ban đêm (sáng hôm sau).</summary>
    public static TimeOnly NightEnd { get; } = new(6, 0);

    /// <summary>Khoảng làm thêm (giờ bệnh viện): giờ kết thúc không sau giờ bắt đầu là sang ngày hôm sau.</summary>
    public static (DateTime Start, DateTime End) Window(DateOnly date, TimeOnly start, TimeOnly end) =>
        (date.ToDateTime(start), (end > start ? date : date.AddDays(1)).ToDateTime(end));

    /// <summary>Số phút của khoảng làm thêm.</summary>
    public static int PlannedMinutes(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var (from, to) = Window(date, start, end);
        return (int)(to - from).TotalMinutes;
    }

    /// <summary>
    /// Các lượt điểm danh dùng để tính (từ, đến không kể): từ 0 giờ ngày của đề nghị đến hết ngày đó, hoặc đến
    /// <see cref="PunchSlackHours"/> giờ sau giờ kết thúc khoảng duyệt nếu muộn hơn.
    /// </summary>
    public static (DateTime From, DateTime To) PunchRange(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var (_, windowEnd) = Window(date, start, end);
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var nextDay = dayStart.AddDays(1);
        var slack = windowEnd.AddHours(PunchSlackHours);
        return (dayStart, slack > nextDay ? slack : nextDay);
    }

    /// <summary>Ban đêm: từ 22 giờ đến trước 6 giờ sáng.</summary>
    public static bool IsNight(TimeOnly time) => time >= NightStart || time < NightEnd;

    /// <summary>Loại ngày: ngày lễ, Tết; ngày không phải làm theo lịch của khoa/phòng là ngày nghỉ hằng tuần; còn lại là ngày thường.</summary>
    public static OvertimeDayKind DayKind(DateOnly date, AttendanceWorkSchedule schedule, AttendanceCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(calendar);
        if (calendar.IsHoliday(date))
        {
            return OvertimeDayKind.Holiday;
        }

        return schedule.RequiredHalves(date, calendar).Count == 0 ? OvertimeDayKind.WeeklyRest : OvertimeDayKind.Workday;
    }

    /// <summary>Buổi hành chính đầu tiên (theo lịch của khoa/phòng) trùng khoảng làm thêm; null khi không trùng.</summary>
    public static OvertimeRegularOverlap? RegularOverlap(
        DateOnly date, TimeOnly start, TimeOnly end, AttendanceWorkSchedule schedule, AttendanceCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(calendar);
        var (windowStart, windowEnd) = Window(date, start, end);
        for (var day = date; day <= DateOnly.FromDateTime(windowEnd); day = day.AddDays(1))
        {
            foreach (var half in schedule.RequiredHalves(day, calendar))
            {
                var (halfStart, halfEnd) = schedule.Hours.Half(half);
                if (day.ToDateTime(halfStart) < windowEnd && windowStart < day.ToDateTime(halfEnd))
                {
                    return new OvertimeRegularOverlap(day, half, halfStart, halfEnd);
                }
            }
        }

        return null;
    }

    /// <param name="date">Ngày của đề nghị.</param>
    /// <param name="start">Giờ bắt đầu khoảng duyệt.</param>
    /// <param name="end">Giờ kết thúc khoảng duyệt (không sau giờ bắt đầu là sáng hôm sau).</param>
    /// <param name="punches">Giờ các lượt điểm danh của người làm thêm (giờ bệnh viện); lượt ngoài <see cref="PunchRange"/> bị bỏ qua.</param>
    /// <param name="kindOf">Loại của từng ngày.</param>
    /// <param name="now">Giờ bệnh viện hiện tại.</param>
    public static OvertimeCount Count(
        DateOnly date, TimeOnly start, TimeOnly end, IEnumerable<DateTime> punches, Func<DateOnly, OvertimeDayKind> kindOf, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(punches);
        ArgumentNullException.ThrowIfNull(kindOf);
        var (windowStart, windowEnd) = Window(date, start, end);
        var (from, to) = PunchRange(date, start, end);
        var final = now >= to;
        var list = punches.Where(p => p >= from && p < to).Order().ToList();
        if (list.Count == 0)
        {
            return Empty(OvertimeCountState.NoPunch, final);
        }

        var first = list[0];
        var last = list[^1];
        if (last <= windowStart)
        {
            return Empty(OvertimeCountState.NoPunchAfterStart, final);
        }

        if (first >= windowEnd)
        {
            return Empty(OvertimeCountState.ArrivedAfterEnd, final);
        }

        if (last - first < TimeSpan.FromMinutes(1))
        {
            return Empty(OvertimeCountState.SinglePunch, final);
        }

        var begin = Max(windowStart, CeilingMinute(first));
        var finish = Min(windowEnd, FloorMinute(last));
        var minutes = finish > begin ? (int)(finish - begin).TotalMinutes : 0;
        var rounded = minutes - (minutes % RoundingMinutes);
        if (rounded == 0)
        {
            return Empty(OvertimeCountState.UnderRounding, final);
        }

        var stop = begin.AddMinutes(rounded);
        return new OvertimeCount(OvertimeCountState.Counted, begin, stop, Split(begin, stop, kindOf), final);
    }

    private static OvertimeCount Empty(OvertimeCountState state, bool final) => new(state, null, null, OvertimeMinutes.Zero, final);

    /// <summary>Chia khoảng theo 0 giờ, 6 giờ, 22 giờ; mỗi đoạn tính theo loại của ngày chứa đoạn đó.</summary>
    private static OvertimeMinutes Split(DateTime begin, DateTime stop, Func<DateOnly, OvertimeDayKind> kindOf)
    {
        var minutes = OvertimeMinutes.Zero;
        var cursor = begin;
        while (cursor < stop)
        {
            var boundary = NextBoundary(cursor);
            var pieceEnd = boundary < stop ? boundary : stop;
            minutes = minutes.Add(
                kindOf(DateOnly.FromDateTime(cursor)), IsNight(TimeOnly.FromDateTime(cursor)), (int)(pieceEnd - cursor).TotalMinutes);
            cursor = pieceEnd;
        }

        return minutes;
    }

    private static DateTime NextBoundary(DateTime moment)
    {
        var day = moment.Date;
        var morning = day.AddHours(NightEnd.Hour);
        if (morning > moment)
        {
            return morning;
        }

        var night = day.AddHours(NightStart.Hour);
        return night > moment ? night : day.AddDays(1);
    }

    private static DateTime CeilingMinute(DateTime moment)
    {
        var floor = FloorMinute(moment);
        return floor == moment ? floor : floor.AddMinutes(1);
    }

    private static DateTime FloorMinute(DateTime moment) => new(moment.Ticks - (moment.Ticks % TimeSpan.TicksPerMinute), moment.Kind);

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}

/// <summary>Một mức cảnh báo bị vượt: tổng giờ dự kiến (phút) của các đề nghị chờ duyệt, đã duyệt so với mức (giờ).</summary>
public sealed record OvertimeExcess(OvertimeLimitKind Kind, int PlannedMinutes, int LimitHours);

/// <summary>
/// Mức cảnh báo làm thêm giờ (quyết định 81d), Phòng TCCB đặt: giờ mỗi ngày thường, mỗi ngày nghỉ hằng tuần hoặc ngày lễ, Tết, mỗi kỳ
/// chấm công, mỗi năm dương lịch. Vượt mức vẫn lập, duyệt được nhưng người duyệt phải ghi lý do.
/// </summary>
public sealed record OvertimeLimits(int WorkdayHours, int RestDayHours, int MonthHours, int YearHours)
{
    public const int MaxDayHours = 24;
    public const int MaxMonthHours = 744;
    public const int MaxYearHours = 8784;

    /// <summary>Mặc định theo Bộ luật Lao động: 4 giờ ngày thường, 12 giờ ngày nghỉ, lễ; 40 giờ mỗi tháng, 200 giờ mỗi năm.</summary>
    public static OvertimeLimits Default { get; } = new(4, 12, 40, 200);

    public OvertimeLimits Validated()
    {
        if (WorkdayHours is < 1 or > MaxDayHours)
        {
            throw new DomainException($"Mức làm thêm mỗi ngày thường phải từ 1 đến {MaxDayHours} giờ.");
        }

        if (RestDayHours is < 1 or > MaxDayHours)
        {
            throw new DomainException($"Mức làm thêm mỗi ngày nghỉ, ngày lễ phải từ 1 đến {MaxDayHours} giờ.");
        }

        if (MonthHours is < 1 or > MaxMonthHours)
        {
            throw new DomainException($"Mức làm thêm mỗi kỳ chấm công phải từ 1 đến {MaxMonthHours} giờ.");
        }

        if (YearHours is < 1 or > MaxYearHours)
        {
            throw new DomainException($"Mức làm thêm mỗi năm phải từ 1 đến {MaxYearHours} giờ.");
        }

        return this;
    }

    /// <summary>Các mức bị vượt với tổng giờ dự kiến (phút) trong ngày, trong kỳ, trong năm; <paramref name="workday"/>: ngày thường.</summary>
    public IReadOnlyList<OvertimeExcess> Excesses(int dayMinutes, bool workday, int periodMinutes, int yearMinutes)
    {
        List<OvertimeExcess> excesses = [];
        var dayLimit = workday ? WorkdayHours : RestDayHours;
        if (dayMinutes > dayLimit * 60)
        {
            excesses.Add(new OvertimeExcess(OvertimeLimitKind.Day, dayMinutes, dayLimit));
        }

        if (periodMinutes > MonthHours * 60)
        {
            excesses.Add(new OvertimeExcess(OvertimeLimitKind.Month, periodMinutes, MonthHours));
        }

        if (yearMinutes > YearHours * 60)
        {
            excesses.Add(new OvertimeExcess(OvertimeLimitKind.Year, yearMinutes, YearHours));
        }

        return excesses;
    }
}
