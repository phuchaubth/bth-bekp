namespace Consent.Domain.Equipment;

/// <summary>
/// Lịch tính hạn xử lý (QĐ-04 của ứng dụng Quản lý trang thiết bị CNTT): giờ hành chính (giờ bắt đầu, kết thúc theo giờ bệnh viện),
/// các thứ làm việc trong tuần, ngày nghỉ lễ. Giờ kết thúc không sau giờ bắt đầu hoặc không có thứ nào làm việc thì tính 24/7.
/// </summary>
public sealed record SlaCalendar(
    TimeOnly WorkStart,
    TimeOnly WorkEnd,
    IReadOnlySet<DayOfWeek> WorkDays,
    IReadOnlySet<DateOnly> Holidays,
    TimeSpan LocalOffset)
{
    public bool IsAroundTheClock => WorkEnd <= WorkStart || WorkDays.Count == 0;

    public bool IsWorkday(DateOnly day) => WorkDays.Contains(day.DayOfWeek) && !Holidays.Contains(day);
}

/// <summary>
/// Số giờ xử lý theo mức ưu tiên; khoa trọng yếu nhân hệ số rút ngắn và (khi bật) tính 24/7 cả đêm, ngày nghỉ.
/// </summary>
public sealed record SlaHours(decimal Emergency, decimal High, decimal Medium, decimal Low, decimal CriticalFactor, bool Critical24h);

/// <summary>Tính hạn xử lý phiếu sửa chữa (QĐ-04), mọi mốc là UTC, tính theo giờ bệnh viện.</summary>
public static class RepairSla
{
    /// <summary>Hạn xử lý ngắn nhất (sau khi nhân hệ số khoa trọng yếu).</summary>
    public static readonly TimeSpan MinimumDuration = TimeSpan.FromMinutes(15);

    /// <summary>Giới hạn số ngày duyệt qua khi cộng giờ làm việc (tránh vòng lặp vô hạn khi lịch lạ).</summary>
    private const int MaxDays = 3660;

    public static TimeSpan Duration(RepairPriority priority, bool critical, SlaHours hours)
    {
        ArgumentNullException.ThrowIfNull(hours);
        var value = priority switch
        {
            RepairPriority.Emergency => hours.Emergency,
            RepairPriority.High => hours.High,
            RepairPriority.Medium => hours.Medium,
            _ => hours.Low,
        };
        if (critical)
        {
            value *= hours.CriticalFactor;
        }

        var duration = TimeSpan.FromMinutes((double)(value * 60));
        return duration < MinimumDuration ? MinimumDuration : duration;
    }

    /// <summary>Khoa trọng yếu tính 24/7 khi tham số bật; khoa khác luôn theo giờ hành chính.</summary>
    public static bool IsAroundTheClock(bool critical, SlaHours hours)
    {
        ArgumentNullException.ThrowIfNull(hours);
        return critical && hours.Critical24h;
    }

    public static DateTimeOffset Due(DateTimeOffset startUtc, RepairPriority priority, bool critical, SlaHours hours, SlaCalendar calendar)
    {
        var duration = Duration(priority, critical, hours);
        return IsAroundTheClock(critical, hours) ? startUtc + duration : AddWorkingTime(startUtc, duration, calendar);
    }

    /// <summary>Cộng một khoảng thời gian chỉ tính trong giờ làm việc.</summary>
    public static DateTimeOffset AddWorkingTime(DateTimeOffset fromUtc, TimeSpan duration, SlaCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (calendar.IsAroundTheClock)
        {
            return fromUtc + duration;
        }

        var remaining = duration;
        var t = fromUtc.ToOffset(calendar.LocalOffset).DateTime;
        for (var i = 0; i < MaxDays && remaining > TimeSpan.Zero; i++)
        {
            var day = DateOnly.FromDateTime(t);
            var open = day.ToDateTime(calendar.WorkStart);
            var close = day.ToDateTime(calendar.WorkEnd);
            if (!calendar.IsWorkday(day) || t >= close)
            {
                t = day.AddDays(1).ToDateTime(calendar.WorkStart);
                continue;
            }

            if (t < open)
            {
                t = open;
            }

            var available = close - t;
            if (remaining <= available)
            {
                t += remaining;
                remaining = TimeSpan.Zero;
                break;
            }

            remaining -= available;
            t = day.AddDays(1).ToDateTime(calendar.WorkStart);
        }

        return ToUtc(t, calendar);
    }

    /// <summary>Số giờ làm việc giữa hai thời điểm.</summary>
    public static TimeSpan WorkingTimeBetween(DateTimeOffset fromUtc, DateTimeOffset toUtc, SlaCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (toUtc <= fromUtc)
        {
            return TimeSpan.Zero;
        }

        if (calendar.IsAroundTheClock)
        {
            return toUtc - fromUtc;
        }

        var from = fromUtc.ToOffset(calendar.LocalOffset).DateTime;
        var to = toUtc.ToOffset(calendar.LocalOffset).DateTime;
        var total = TimeSpan.Zero;
        for (var day = DateOnly.FromDateTime(from); day <= DateOnly.FromDateTime(to); day = day.AddDays(1))
        {
            if (!calendar.IsWorkday(day))
            {
                continue;
            }

            var start = Max(day.ToDateTime(calendar.WorkStart), from);
            var end = Min(day.ToDateTime(calendar.WorkEnd), to);
            if (end > start)
            {
                total += end - start;
            }
        }

        return total;
    }

    /// <summary>
    /// Hết tạm dừng (chờ linh kiện, gửi hãng) thì dời hạn: phần thời gian còn lại lúc bắt đầu dừng được tính tiếp từ lúc làm tiếp.
    /// Đã quá hạn từ trước khi dừng thì hạn giữ nguyên.
    /// </summary>
    public static DateTimeOffset ShiftAfterPause(
        DateTimeOffset dueUtc, DateTimeOffset pausedAtUtc, DateTimeOffset resumedAtUtc, bool aroundTheClock, SlaCalendar calendar)
    {
        if (resumedAtUtc <= pausedAtUtc)
        {
            return dueUtc;
        }

        if (aroundTheClock)
        {
            return dueUtc > pausedAtUtc ? dueUtc + (resumedAtUtc - pausedAtUtc) : dueUtc;
        }

        var remaining = WorkingTimeBetween(pausedAtUtc, dueUtc, calendar);
        return remaining <= TimeSpan.Zero ? dueUtc : AddWorkingTime(resumedAtUtc, remaining, calendar);
    }

    private static DateTimeOffset ToUtc(DateTime local, SlaCalendar calendar) =>
        new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), calendar.LocalOffset).ToUniversalTime();

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
