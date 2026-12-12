using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Kỳ chấm công và lịch ngày làm việc (quyết định 81). Kỳ của tháng M là từ ngày bắt đầu kỳ của tháng trước đến ngày liền trước ngày
/// đó của tháng M (mẫu bệnh viện: tháng 10/2026 là 21/09/2026–20/10/2026); ngày bắt đầu kỳ 1 là tháng dương lịch. Ngày làm việc:
/// thứ Hai đến thứ Sáu, trừ ngày lễ.
/// </summary>
public sealed class AttendanceCalendar
{
    public const int MinPeriodStartDay = 1;
    public const int MaxPeriodStartDay = 28;
    public const int DefaultPeriodStartDay = 21;

    private readonly HashSet<DateOnly> _holidays;

    public AttendanceCalendar(IEnumerable<DateOnly> holidays)
    {
        ArgumentNullException.ThrowIfNull(holidays);
        _holidays = [.. holidays];
    }

    public bool IsHoliday(DateOnly date) => _holidays.Contains(date);

    public static bool IsWeekend(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>Loại ngày để chọn biến thể ký hiệu trực: ngày lễ trước, rồi cuối tuần.</summary>
    public AttendanceDayKind DayKind(DateOnly date) =>
        IsHoliday(date) ? AttendanceDayKind.Holiday
        : IsWeekend(date) ? AttendanceDayKind.Weekend
        : AttendanceDayKind.Weekday;

    public bool IsWorkingDay(DateOnly date) => !IsWeekend(date) && !IsHoliday(date);

    /// <summary>Ngày làm việc đầu tiên sau <paramref name="date"/> (hạn xác nhận công của ngày đó).</summary>
    public DateOnly NextWorkingDay(DateOnly date)
    {
        var next = date.AddDays(1);
        for (var i = 0; i < 366 && !IsWorkingDay(next); i++)
        {
            next = next.AddDays(1);
        }

        return next;
    }

    /// <summary>Ngày đầu, ngày cuối của kỳ chấm công tháng <paramref name="month"/>/<paramref name="year"/>.</summary>
    public static (DateOnly From, DateOnly To) Period(int year, int month, int startDay)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
        {
            throw new DomainException("Tháng chấm công không hợp lệ.");
        }

        if (startDay is < MinPeriodStartDay or > MaxPeriodStartDay)
        {
            throw new DomainException($"Ngày bắt đầu kỳ chấm công từ {MinPeriodStartDay} đến {MaxPeriodStartDay}.");
        }

        var first = new DateOnly(year, month, 1);
        if (startDay == 1)
        {
            return (first, first.AddMonths(1).AddDays(-1));
        }

        var previous = first.AddMonths(-1);
        return (new DateOnly(previous.Year, previous.Month, startDay), new DateOnly(year, month, startDay - 1));
    }

    /// <summary>Tháng chấm công chứa ngày <paramref name="date"/> (ngày từ ngày bắt đầu kỳ trở đi thuộc kỳ của tháng sau).</summary>
    public static (int Year, int Month) MonthOf(DateOnly date, int startDay)
    {
        if (startDay is < MinPeriodStartDay or > MaxPeriodStartDay)
        {
            throw new DomainException($"Ngày bắt đầu kỳ chấm công từ {MinPeriodStartDay} đến {MaxPeriodStartDay}.");
        }

        if (startDay == 1 || date.Day < startDay)
        {
            return (date.Year, date.Month);
        }

        var next = new DateOnly(date.Year, date.Month, 1).AddMonths(1);
        return (next.Year, next.Month);
    }

    /// <summary>Các ngày từ <paramref name="from"/> đến <paramref name="to"/> (cả hai đầu).</summary>
    public static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            yield return day;
        }
    }
}
