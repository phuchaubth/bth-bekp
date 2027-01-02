using Consent.Domain.Attendance;

namespace Consent.Domain.Tests;

/// <summary>Ký hiệu trên lịch trực ứng với giờ nào (quyết định 152).</summary>
public sealed class DutyShiftHoursTests
{
    private static readonly DateOnly Day = new(2026, 12, 26);

    [Theory]
    [InlineData("T", "26 07:00", "27 07:00")]
    [InlineData("T1", "26 07:00", "27 07:00")]
    [InlineData("N2", "26 07:00", "26 19:00")]
    [InlineData("Đ1", "26 19:00", "27 07:00")]
    [InlineData("HC", "26 07:00", "26 17:00")]
    [InlineData("T16", "26 16:00", "27 08:00")]
    [InlineData("B", null, null)]
    [InlineData("X", null, null)]
    public void Window_FollowsSymbol(string code, string? from, string? to)
    {
        var d = AttendanceSymbol.Defaults.Single(x => x.Code == code);
        var symbol = AttendanceSymbol.Create(d.Code, d.Name, d.Category, d.Hazard, d.Family, d.DayKind, 1, DateTimeOffset.UnixEpoch);

        var window = DutyShiftHours.Default.Window(symbol, Day);

        Assert.Equal((from, to), (window?.Start.ToString("dd HH:mm"), window?.End.ToString("dd HH:mm")));
    }

    [Fact]
    public void Window_UsesConfiguredHours_AndNeverGuessesUnknownSymbol()
    {
        var hours = new DutyShiftHours(new TimeOnly(6, 30), new TimeOnly(18, 30));
        AttendanceSymbol Symbol(string code, string? family) =>
            AttendanceSymbol.Create(code, "Ca (giả lập)", AttendanceCategory.DutyShift, false, family, family is null ? AttendanceDayKind.Any : AttendanceDayKind.Weekday, 1, DateTimeOffset.UnixEpoch);

        Assert.Equal((Day.ToDateTime(new TimeOnly(18, 30)), Day.AddDays(1).ToDateTime(new TimeOnly(6, 30))), hours.Window(Symbol("Đ", "Đ"), Day));
        Assert.Null(hours.Window(Symbol("CA3", null), Day));
    }
}
