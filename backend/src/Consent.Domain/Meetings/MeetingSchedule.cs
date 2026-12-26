using System.Globalization;
using Consent.Domain.Common;

namespace Consent.Domain.Meetings;

/// <summary>Các buổi của cuộc họp định kỳ, tính theo giờ Việt Nam (giờ địa phương không đổi theo mùa).</summary>
public static class MeetingSchedule
{
    /// <summary>Một chuỗi họp định kỳ có tối đa 53 buổi (một năm họp hằng tuần).</summary>
    public const int MaxOccurrences = 53;

    public const int MaxInterval = 4;

    /// <summary>Ngày kết thúc chuỗi tối đa một năm sau buổi đầu.</summary>
    public const int MaxDays = 366;

    /// <summary>
    /// Giờ bắt đầu (giờ địa phương) của các buổi, buổi đầu là <paramref name="firstStart"/>. Hằng tuần: cùng thứ, mỗi
    /// <paramref name="interval"/> tuần. Hằng tháng: cùng ngày trong tháng, mỗi <paramref name="interval"/> tháng; tháng không có ngày đó
    /// thì ngày cuối tháng. Dừng ở ngày <paramref name="until"/> (tính cả ngày đó).
    /// </summary>
    public static IReadOnlyList<DateTime> Starts(DateTime firstStart, MeetingRepeat repeat, int interval, DateOnly until)
    {
        if (repeat == MeetingRepeat.None)
        {
            return [firstStart];
        }

        if (!Enum.IsDefined(repeat))
        {
            throw new DomainException("Cách lặp lại không hợp lệ.");
        }

        if (interval is < 1 or > MaxInterval)
        {
            throw new DomainException($"Lặp lại mỗi 1 đến {MaxInterval} {(repeat == MeetingRepeat.Weekly ? "tuần" : "tháng")}.");
        }

        var firstDate = DateOnly.FromDateTime(firstStart);
        if (until < firstDate)
        {
            throw new DomainException("Ngày kết thúc lặp lại phải từ ngày họp đầu tiên trở đi.");
        }

        if (until.DayNumber - firstDate.DayNumber > MaxDays)
        {
            throw new DomainException("Họp định kỳ lặp lại tối đa một năm.");
        }

        var starts = new List<DateTime>();
        for (var i = 0; ; i++)
        {
            var start = repeat == MeetingRepeat.Weekly ? firstStart.AddDays(7 * interval * i) : SameDayOfMonth(firstStart, interval * i);
            if (DateOnly.FromDateTime(start) > until)
            {
                break;
            }

            if (starts.Count == MaxOccurrences)
            {
                throw new DomainException($"Họp định kỳ có tối đa {MaxOccurrences} buổi: chọn ngày kết thúc lặp lại sớm hơn.");
            }

            starts.Add(start);
        }

        return starts;
    }

    /// <summary>Mô tả cách lặp để hiện (ví dụ "Hằng tuần, thứ Hai, đến 29/06/2027").</summary>
    public static string Describe(DateTime firstStart, MeetingRepeat repeat, int interval, DateOnly until)
    {
        var end = until.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return repeat switch
        {
            MeetingRepeat.Weekly => $"{(interval == 1 ? "Hằng tuần" : $"{interval} tuần một lần")}, {DayName(firstStart.DayOfWeek)}, đến {end}",
            MeetingRepeat.Monthly => $"{(interval == 1 ? "Hằng tháng" : $"{interval} tháng một lần")}, ngày {firstStart.Day}, đến {end}",
            _ => string.Empty,
        };
    }

    private static DateTime SameDayOfMonth(DateTime first, int months)
    {
        var month = new DateTime(first.Year, first.Month, 1, first.Hour, first.Minute, 0, first.Kind).AddMonths(months);
        var day = Math.Min(first.Day, DateTime.DaysInMonth(month.Year, month.Month));
        return month.AddDays(day - 1);
    }

    private static string DayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "thứ Hai",
        DayOfWeek.Tuesday => "thứ Ba",
        DayOfWeek.Wednesday => "thứ Tư",
        DayOfWeek.Thursday => "thứ Năm",
        DayOfWeek.Friday => "thứ Sáu",
        DayOfWeek.Saturday => "thứ Bảy",
        _ => "Chủ nhật",
    };
}
