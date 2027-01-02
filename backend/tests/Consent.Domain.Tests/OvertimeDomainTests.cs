using Consent.Domain.Attendance;
using Consent.Domain.Common;

namespace Consent.Domain.Tests;

/// <summary>
/// Làm thêm giờ (quyết định 81d): giờ được tính là phần giao của khoảng đã duyệt với thời gian có mặt (lượt điểm danh đầu tiên đến lượt
/// cuối cùng), làm tròn xuống 15 phút mỗi lần, chia theo loại ngày và ban ngày, ban đêm; mức cảnh báo; vòng đời đề nghị. Dữ liệu giả lập.
/// </summary>
public sealed class OvertimeDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 2, 0, 0, TimeSpan.Zero);

    // Thứ Năm 03/12/2026, thứ Sáu 04/12, thứ Bảy 05/12, Chủ nhật 06/12, thứ Hai 07/12; thứ Ba 08/12 là ngày lễ giả lập.
    private static readonly DateOnly Thursday = new(2026, 12, 3);
    private static readonly DateOnly Friday = new(2026, 12, 4);
    private static readonly DateOnly Saturday = new(2026, 12, 5);
    private static readonly DateOnly Sunday = new(2026, 12, 6);
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private static readonly DateOnly Holiday = new(2026, 12, 8);
    private static readonly AttendanceCalendar Calendar = new([Holiday]);
    private static readonly AttendanceWorkSchedule Weekdays = new(AttendanceWorkHours.Default, AttendanceSaturday.None);
    private static readonly DateTime Later = new(2027, 1, 1);
    private static readonly AttendanceActor Keeper = new(Guid.NewGuid(), "Người chấm công (giả lập)");
    private static readonly AttendanceActor Head = new(Guid.NewGuid(), "Trưởng khoa (giả lập)");

    private static TimeOnly T(int hour, int minute) => new(hour, minute);

    private static DateTime At(DateOnly date, int hour, int minute, int second = 0) => date.ToDateTime(new TimeOnly(hour, minute, second));

    private static OvertimeDayKind Kind(DateOnly date) => OvertimeHours.DayKind(date, Weekdays, Calendar);

    private static OvertimeCount Count(DateOnly date, TimeOnly start, TimeOnly end, params DateTime[] punches) =>
        OvertimeHours.Count(date, start, end, punches, Kind, Later);

    [Fact]
    public void Window_EndNotAfterStart_EndsNextDay()
    {
        Assert.Equal((At(Thursday, 17, 0), At(Thursday, 20, 0)), OvertimeHours.Window(Thursday, T(17, 0), T(20, 0)));
        Assert.Equal((At(Thursday, 22, 0), At(Friday, 6, 0)), OvertimeHours.Window(Thursday, T(22, 0), T(6, 0)));
        Assert.Equal(180, OvertimeHours.PlannedMinutes(Thursday, T(17, 0), T(20, 0)));
        Assert.Equal(480, OvertimeHours.PlannedMinutes(Thursday, T(22, 0), T(6, 0)));
        Assert.Equal(240, OvertimeHours.PlannedMinutes(Thursday, T(20, 0), T(0, 0)));
    }

    [Fact]
    public void PunchRange_WholeDay_OrFourHoursAfterLateEnd()
    {
        Assert.Equal((At(Thursday, 0, 0), At(Friday, 0, 0)), OvertimeHours.PunchRange(Thursday, T(17, 0), T(20, 0)));
        Assert.Equal((At(Thursday, 0, 0), At(Friday, 3, 0)), OvertimeHours.PunchRange(Thursday, T(20, 0), T(23, 0)));
        Assert.Equal((At(Thursday, 0, 0), At(Friday, 10, 0)), OvertimeHours.PunchRange(Thursday, T(22, 0), T(6, 0)));
    }

    [Fact]
    public void Count_RightAfterWork_OnlyNeedsPunchWhenDone_RoundsDownTo15Minutes()
    {
        // Ví dụ của bệnh viện: vào 7:25, ra 19:50, khoảng duyệt 17:00–20:00: có mặt 17:00–19:50 (2 giờ 50 phút), tính 2 giờ 45 phút.
        var count = Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 7, 25), At(Thursday, 19, 50));

        Assert.Equal(OvertimeCountState.Counted, count.State);
        Assert.Equal(At(Thursday, 17, 0), count.From);
        Assert.Equal(At(Thursday, 19, 45), count.To);
        Assert.Equal(OvertimeMinutes.Zero with { WorkdayDay = 165 }, count.Minutes);
        Assert.Equal(165, count.TotalMinutes);
        Assert.True(count.Final);
    }

    [Fact]
    public void Count_LeftAfterWindow_CountsWholeWindow_LastPunchOfTheDay()
    {
        var count = Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 7, 25), At(Thursday, 12, 0), At(Thursday, 22, 30));

        Assert.Equal(180, count.TotalMinutes);
        Assert.Equal(At(Thursday, 20, 0), count.To);
    }

    [Fact]
    public void Count_NoPunchAfterStart_Nothing()
    {
        var count = Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 7, 25), At(Thursday, 16, 58));

        Assert.Equal(OvertimeCountState.NoPunchAfterStart, count.State);
        Assert.Equal(0, count.TotalMinutes);
        Assert.Null(count.From);
        Assert.Null(count.To);
    }

    [Fact]
    public void Count_EmptySinglePunchArrivedLateUnderRounding_States()
    {
        Assert.Equal(OvertimeCountState.NoPunch, Count(Thursday, T(17, 0), T(20, 0)).State);
        Assert.Equal(OvertimeCountState.SinglePunch, Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 18, 0)).State);
        Assert.Equal(
            OvertimeCountState.SinglePunch,
            Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 18, 0, 10), At(Thursday, 18, 0, 40)).State);
        Assert.Equal(OvertimeCountState.ArrivedAfterEnd, Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 20, 30), At(Thursday, 21, 0)).State);
        var under = Count(Thursday, T(17, 0), T(20, 0), At(Thursday, 7, 25), At(Thursday, 17, 14));
        Assert.Equal(OvertimeCountState.UnderRounding, under.State);
        Assert.Equal(0, under.TotalMinutes);

        // Lượt điểm danh ngày khác không tính.
        Assert.Equal(OvertimeCountState.NoPunch, Count(Thursday, T(17, 0), T(20, 0), At(Friday, 7, 25), At(Friday, 19, 0)).State);
    }

    [Fact]
    public void Count_RestDay_FromArrival_SecondsRoundedInward()
    {
        var count = Count(Sunday, T(7, 0), T(17, 0), At(Sunday, 7, 10, 20), At(Sunday, 16, 52, 59));

        // Có mặt 07:11–16:52 (9 giờ 41 phút), tính 9 giờ 30 phút, ngày nghỉ hằng tuần, ban ngày.
        Assert.Equal(At(Sunday, 7, 11), count.From);
        Assert.Equal(At(Sunday, 16, 41), count.To);
        Assert.Equal(OvertimeMinutes.Zero with { RestDayDay = 570 }, count.Minutes);
    }

    [Fact]
    public void Count_EveningIntoNight_RoundingCutsTheEnd()
    {
        var count = Count(Thursday, T(21, 0), T(23, 0), At(Thursday, 7, 25), At(Thursday, 22, 52));

        // Có mặt 21:00–22:52 (1 giờ 52 phút) thành 1 giờ 45 phút: 21:00–22:00 ban ngày, 22:00–22:45 ban đêm.
        Assert.Equal(OvertimeMinutes.Zero with { WorkdayDay = 60, WorkdayNight = 45 }, count.Minutes);
    }

    [Fact]
    public void Count_OvernightIntoHoliday_SplitsByCalendarDay()
    {
        var count = Count(Monday, T(22, 0), T(6, 0), At(Monday, 21, 55), At(Holiday, 6, 5));

        Assert.Equal(OvertimeMinutes.Zero with { WorkdayNight = 120, HolidayNight = 360 }, count.Minutes);
        Assert.Equal(At(Holiday, 6, 0), count.To);
    }

    [Fact]
    public void Count_Overnight_PunchOutWithinFourHoursAfterEnd_LaterPunchIgnored()
    {
        var count = Count(Friday, T(22, 0), T(6, 0), At(Friday, 21, 50), At(Saturday, 9, 30));
        Assert.Equal(OvertimeMinutes.Zero with { WorkdayNight = 120, RestDayNight = 360 }, count.Minutes);

        var tooLate = Count(Friday, T(22, 0), T(6, 0), At(Friday, 21, 50), At(Saturday, 10, 30));
        Assert.Equal(OvertimeCountState.NoPunchAfterStart, tooLate.State);
    }

    [Fact]
    public void Count_EarlyMorningAndAfternoonBoundaries()
    {
        var early = Count(Thursday, T(4, 0), T(7, 0), At(Thursday, 3, 55), At(Thursday, 17, 5));
        Assert.Equal(OvertimeMinutes.Zero with { WorkdayNight = 120, WorkdayDay = 60 }, early.Minutes);

        var acrossMidnight = Count(Thursday, T(20, 0), T(0, 0), At(Thursday, 19, 0), At(Friday, 0, 40));
        Assert.Equal(OvertimeMinutes.Zero with { WorkdayDay = 120, WorkdayNight = 120 }, acrossMidnight.Minutes);
    }

    [Fact]
    public void Count_NotFinal_BeforeLastPunchTime()
    {
        var running = OvertimeHours.Count(Thursday, T(17, 0), T(20, 0), [At(Thursday, 7, 25), At(Thursday, 18, 0)], Kind, At(Thursday, 18, 5));
        Assert.False(running.Final);
        Assert.Equal(60, running.TotalMinutes);

        var done = OvertimeHours.Count(Thursday, T(17, 0), T(20, 0), [At(Thursday, 7, 25)], Kind, At(Friday, 0, 0));
        Assert.True(done.Final);
    }

    [Fact]
    public void DayKind_HolidayRestDayWorkday()
    {
        var saturdayMorning = new AttendanceWorkSchedule(AttendanceWorkHours.Default, AttendanceSaturday.Morning);

        Assert.Equal(OvertimeDayKind.Workday, Kind(Thursday));
        Assert.Equal(OvertimeDayKind.WeeklyRest, Kind(Saturday));
        Assert.Equal(OvertimeDayKind.WeeklyRest, Kind(Sunday));
        Assert.Equal(OvertimeDayKind.Holiday, Kind(Holiday));
        Assert.Equal(OvertimeDayKind.Workday, OvertimeHours.DayKind(Saturday, saturdayMorning, Calendar));
        Assert.Equal(OvertimeDayKind.Holiday, OvertimeHours.DayKind(Sunday, Weekdays, new AttendanceCalendar([Sunday])));
    }

    [Fact]
    public void Minutes_AddAndTotal()
    {
        var sum = (OvertimeMinutes.Zero with { WorkdayDay = 30, HolidayNight = 15 }).Add(new OvertimeMinutes(1, 2, 3, 4, 5, 6));

        Assert.Equal(new OvertimeMinutes(31, 2, 3, 4, 5, 21), sum);
        Assert.Equal(66, sum.Total);
        Assert.Equal(new OvertimeMinutes(0, 0, 0, 15, 0, 0), OvertimeMinutes.Zero.Add(OvertimeDayKind.WeeklyRest, true, 15));
        Assert.Equal(new OvertimeMinutes(0, 0, 0, 0, 15, 0), OvertimeMinutes.Zero.Add(OvertimeDayKind.Holiday, false, 15));
    }

    [Fact]
    public void RegularOverlap_DepartmentHoursOnWorkingDaysOnly()
    {
        Assert.Equal(
            new OvertimeRegularOverlap(Thursday, AttendanceHalf.Afternoon, T(13, 30), T(17, 0)),
            OvertimeHours.RegularOverlap(Thursday, T(16, 0), T(19, 0), Weekdays, Calendar));
        Assert.Null(OvertimeHours.RegularOverlap(Thursday, T(17, 0), T(20, 0), Weekdays, Calendar));
        Assert.Null(OvertimeHours.RegularOverlap(Thursday, T(11, 30), T(13, 30), Weekdays, Calendar));
        Assert.Equal(
            new OvertimeRegularOverlap(Friday, AttendanceHalf.Morning, T(7, 30), T(11, 30)),
            OvertimeHours.RegularOverlap(Thursday, T(22, 0), T(8, 0), Weekdays, Calendar));
        Assert.Null(OvertimeHours.RegularOverlap(Sunday, T(8, 0), T(12, 0), Weekdays, Calendar));
        Assert.Null(OvertimeHours.RegularOverlap(Holiday, T(8, 0), T(12, 0), Weekdays, Calendar));
    }

    [Fact]
    public void Limits_Excesses_DayByKind_PeriodAndYear()
    {
        var limits = OvertimeLimits.Default;

        Assert.Equal([new OvertimeExcess(OvertimeLimitKind.Day, 300, 4)], limits.Excesses(300, workday: true, 300, 300));
        Assert.Empty(limits.Excesses(240, workday: true, 2400, 12000));
        Assert.Empty(limits.Excesses(600, workday: false, 600, 600));
        Assert.Equal(
            [
                new OvertimeExcess(OvertimeLimitKind.Day, 730, 12),
                new OvertimeExcess(OvertimeLimitKind.Month, 2460, 40),
                new OvertimeExcess(OvertimeLimitKind.Year, 12060, 200),
            ],
            limits.Excesses(730, workday: false, 2460, 12060));
    }

    [Theory]
    [InlineData(0, 12, 40, 200)]
    [InlineData(25, 12, 40, 200)]
    [InlineData(4, 0, 40, 200)]
    [InlineData(4, 25, 40, 200)]
    [InlineData(4, 12, 0, 200)]
    [InlineData(4, 12, 745, 200)]
    [InlineData(4, 12, 40, 0)]
    [InlineData(4, 12, 40, 8785)]
    public void Limits_OutOfRange_Rejected(int workday, int restDay, int month, int year)
    {
        Assert.Throws<DomainException>(() => new OvertimeLimits(workday, restDay, month, year).Validated());
    }

    [Fact]
    public void Limits_Bounds_Accepted()
    {
        Assert.Equal(new OvertimeLimits(1, 24, 744, 8784), new OvertimeLimits(1, 24, 744, 8784).Validated());
        Assert.Equal(new OvertimeLimits(24, 1, 1, 1), new OvertimeLimits(24, 1, 1, 1).Validated());
    }

    private static OvertimeRequest Request(
        TimeOnly? start = null, TimeOnly? end = null, string? content = "Mổ cấp cứu (giả lập)", bool late = false, Guid? userId = null) =>
        OvertimeRequest.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            userId ?? Guid.NewGuid(),
            Thursday,
            start ?? T(17, 0),
            end ?? T(20, 0),
            content,
            OvertimeCompensation.Pay,
            late,
            Keeper,
            Now);

    [Fact]
    public void Create_Pending_WithCreatorAndPlannedMinutes()
    {
        var request = Request(T(22, 0), T(6, 0), "  Trực tăng cường (giả lập)  ", late: true);

        Assert.Equal(OvertimeStatus.Pending, request.Status);
        Assert.Equal("Trực tăng cường (giả lập)", request.Content);
        Assert.True(request.IsLate);
        Assert.True(request.IsActive);
        Assert.Equal(480, request.PlannedMinutes);
        Assert.Equal(Keeper.UserId, request.CreatedByUserId);
        Assert.Equal(Keeper.Name, request.CreatedByName);
        Assert.Equal(Now, request.CreatedAtUtc);
    }

    [Fact]
    public void Create_InvalidInput_Rejected()
    {
        Assert.Throws<DomainException>(() => Request(content: " "));
        Assert.Throws<DomainException>(() => Request(content: new string('a', OvertimeRequest.ContentMaxLength + 1)));
        Assert.Throws<DomainException>(() => Request(T(17, 0), T(17, 0)));
        Assert.Throws<DomainException>(() => Request(new TimeOnly(17, 0, 30), T(20, 0)));
        Assert.Throws<DomainException>(() => Request(T(17, 0), new TimeOnly(20, 0, 0, 5)));
        Assert.Throws<DomainException>(() => OvertimeRequest.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Thursday, T(17, 0), T(20, 0), "Việc", (OvertimeCompensation)9, false, Keeper, Now));
        Assert.Throws<DomainException>(() => OvertimeRequest.Create(
            Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), Thursday, T(17, 0), T(20, 0), "Việc", OvertimeCompensation.Rest, false, Keeper, Now));
        Assert.Equal(OvertimeRequest.ContentMaxLength, Request(content: new string('a', OvertimeRequest.ContentMaxLength)).Content.Length);
    }

    [Fact]
    public void Approve_OverLimitNeedsReason_OtherwiseNoteOptional()
    {
        var plain = Request();
        plain.Approve(Head, "  ", overLimit: false, Now);
        Assert.Equal(OvertimeStatus.Approved, plain.Status);
        Assert.Null(plain.DecisionNote);
        Assert.False(plain.DecidedOverLimit);
        Assert.Equal(Head.UserId, plain.DecidedByUserId);
        Assert.Equal(Head.Name, plain.DecidedByName);
        Assert.Equal(Now, plain.DecidedAtUtc);

        var over = Request();
        var error = Assert.Throws<DomainException>(() => over.Approve(Head, " ", overLimit: true, Now));
        Assert.Contains("lý do duyệt", error.Message, StringComparison.Ordinal);
        // Gọi API không gửi ghi chú (null) cũng phải có lý do khi vượt mức.
        Assert.Contains("lý do duyệt", Assert.Throws<DomainException>(() => over.Approve(Head, null, overLimit: true, Now)).Message, StringComparison.Ordinal);
        Assert.Equal(OvertimeStatus.Pending, over.Status);
        over.Approve(Head, " Thiếu người trực (giả lập) ", overLimit: true, Now);
        Assert.True(over.DecidedOverLimit);
        Assert.Equal("Thiếu người trực (giả lập)", over.DecisionNote);
    }

    [Fact]
    public void Decide_NotOwnRequest_OnlyPending()
    {
        var own = Request(userId: Head.UserId);
        var error = Assert.Throws<DomainException>(() => own.Approve(Head, null, overLimit: false, Now));
        Assert.Contains("của mình", error.Message, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => own.Reject(Head, "Không cần (giả lập)", Now));

        var rejected = Request();
        Assert.Throws<DomainException>(() => rejected.Reject(Head, " ", Now));
        rejected.Reject(Head, "Không cần làm thêm (giả lập)", Now);
        Assert.Equal(OvertimeStatus.Rejected, rejected.Status);
        Assert.False(rejected.IsActive);
        Assert.Throws<DomainException>(() => rejected.Approve(Head, null, overLimit: false, Now));
        Assert.Throws<DomainException>(() => rejected.Cancel(Keeper, Now));
    }

    [Fact]
    public void Cancel_PendingOrApproved_RecordsWho()
    {
        var approved = Request();
        approved.Approve(Head, null, overLimit: false, Now);
        approved.Cancel(Keeper, Now.AddHours(1));

        Assert.Equal(OvertimeStatus.Cancelled, approved.Status);
        Assert.Equal(Keeper.UserId, approved.CancelledByUserId);
        Assert.Equal(Keeper.Name, approved.CancelledByName);
        Assert.Equal(Now.AddHours(1), approved.CancelledAtUtc);
        Assert.Equal(Head.Name, approved.DecidedByName);
        Assert.Throws<DomainException>(() => approved.Cancel(Keeper, Now));
        Assert.Throws<DomainException>(() => approved.Approve(Head, null, overLimit: false, Now));
    }

    [Fact]
    public void Overlaps_TouchingWindowsDoNotOverlap()
    {
        var request = Request(T(22, 0), T(6, 0));

        Assert.True(request.Overlaps(Friday, T(5, 0), T(8, 0)));
        Assert.True(request.Overlaps(Thursday, T(21, 0), T(22, 30)));
        Assert.False(request.Overlaps(Friday, T(6, 0), T(8, 0)));
        Assert.False(request.Overlaps(Thursday, T(17, 0), T(22, 0)));
        Assert.False(request.Overlaps(Friday, T(22, 0), T(6, 0)));
    }
}
