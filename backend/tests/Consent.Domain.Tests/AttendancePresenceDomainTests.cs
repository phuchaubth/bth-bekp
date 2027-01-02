using Consent.Domain.Attendance;

namespace Consent.Domain.Tests;

/// <summary>
/// Dashboard chấm công (quyết định 89): mỗi nhân viên mỗi ngày là không phải điểm danh, đã vào (kèm đi trễ, về sớm quá số phút cho
/// phép), vắng có lý do (nghỉ phép đã duyệt, lịch trực đã duyệt, ký hiệu người chấm công ghi) hoặc chưa điểm danh (kèm chưa đến giờ
/// làm). Dữ liệu giả lập.
/// </summary>
public sealed class AttendancePresenceDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 2, 0, 0, TimeSpan.Zero);
    private static readonly AttendanceCalendar NoHolidays = new([]);
    private static readonly AttendanceWorkHours Hours = AttendanceWorkHours.Default;
    private static readonly AttendanceSymbolCatalog Catalog = new(AttendanceSymbol.CreateDefaults(Now));
    private static readonly AttendanceCell Work = new("X", AttendanceCellSource.Default);

    // Thứ Sáu 16/10/2026 là hôm nay; thứ Năm 15/10 là ngày đã qua; thứ Bảy 17/10, Chủ nhật 18/10.
    private static readonly DateOnly Today = new(2026, 10, 16);
    private static readonly DateOnly Yesterday = new(2026, 10, 15);

    private static TimeOnly T(int hour, int minute) => new(hour, minute);

    private static AttendancePunchDay Day(DateOnly date, bool exempt = false, AttendanceSaturday saturday = AttendanceSaturday.None, params TimeOnly[] times) =>
        AttendancePunchDay.Evaluate(date, times, new AttendanceWorkSchedule(Hours, saturday), NoHolidays, Today, applies: !exempt);

    private static IReadOnlyList<AttendanceAbsenceReason> Reasons(AttendanceCell? morning = null, AttendanceCell? afternoon = null) =>
        AttendancePresence.ReasonsOf(morning ?? Work, afternoon ?? Work, Catalog);

    private static AttendanceCell Leave(bool locked = true) => new("P", AttendanceCellSource.Leave, locked);

    [Fact]
    public void ReasonsOf_LeaveDutyAndKeeperCodes_NotWorkCodesBlankUnknownOrDefaults()
    {
        var leave = Reasons(Leave(), Leave());
        Assert.Equal(
            [new(AttendanceHalf.Morning, "P", "Phép năm", AttendanceCellSource.Leave), new(AttendanceHalf.Afternoon, "P", "Phép năm", AttendanceCellSource.Leave)],
            leave);

        var duty = Reasons(new AttendanceCell("T", AttendanceCellSource.Duty), new AttendanceCell("B", AttendanceCellSource.Duty));
        Assert.Equal([("T", "Trực 24g/24g ngày thường"), ("B", "Nghỉ bù trực 24/24")], duty.Select(r => (r.Code, r.Name)));

        // Người chấm công ghi: ốm, công tác là lý do (mã viết thường vẫn nhận); X, ĐH, ô để trống, mã không có trong danh mục thì không.
        var keeper = Reasons(new AttendanceCell("o", AttendanceCellSource.Manual), new AttendanceCell("CT", AttendanceCellSource.Manual));
        Assert.Equal([("O", AttendanceHalf.Morning), ("CT", AttendanceHalf.Afternoon)], keeper.Select(r => (r.Code, r.Half)));
        Assert.Empty(Reasons(new AttendanceCell("X", AttendanceCellSource.Manual), new AttendanceCell("ĐH", AttendanceCellSource.Manual)));
        Assert.Empty(Reasons(new AttendanceCell(null, AttendanceCellSource.Manual), new AttendanceCell("ZZ", AttendanceCellSource.Manual)));

        // Ô điền sẵn, ngày lễ, theo điểm danh không phải lý do vắng (kể cả khi mang ký hiệu khác X).
        Assert.Empty(Reasons(new AttendanceCell("L", AttendanceCellSource.Holiday), new AttendanceCell("CT", AttendanceCellSource.Default)));
        Assert.Empty(Reasons(new AttendanceCell("CT", AttendanceCellSource.Punch), new AttendanceCell(null, AttendanceCellSource.Punch)));
    }

    [Fact]
    public void NotRequired_SundayOrSaturdayOffOrExempt_EvenWithPunchesOrReasons()
    {
        var sunday = AttendancePresence.Classify(Day(new DateOnly(2026, 10, 18), times: T(7, 0)), Reasons(Leave(), Leave()), Hours, null);
        Assert.Equal((AttendancePresenceGroup.NotRequired, false, false), (sunday.Group, sunday.Late, sunday.NotDueYet));
        Assert.Empty(sunday.Reasons);

        var saturday = AttendancePresence.Classify(Day(new DateOnly(2026, 10, 17)), [], Hours, null);
        Assert.Equal(AttendancePresenceGroup.NotRequired, saturday.Group);

        // Người được miễn điểm danh: đi trễ cũng không tính.
        var exempt = AttendancePresence.Classify(Day(Today, exempt: true, times: T(9, 0)), [], Hours, T(9, 5));
        Assert.Equal((AttendancePresenceGroup.NotRequired, false), (exempt.Group, exempt.Late));
    }

    [Fact]
    public void Present_AnyPunch_LateEarlyOnlyBeyondGrace()
    {
        // Hôm nay mới vào 7:40 (quá 5 phút cho phép): đã vào, đi trễ.
        var late = AttendancePresence.Classify(Day(Today, times: T(7, 40)), [], Hours, T(8, 0));
        Assert.Equal((AttendancePresenceGroup.Present, true, false, false), (late.Group, late.Late, late.Early, late.NotDueYet));

        // Trễ đúng 5 phút: không tính đi trễ.
        var grace = AttendancePresence.Classify(Day(Today, times: T(7, 35)), [], Hours, T(8, 0));
        Assert.Equal((AttendancePresenceGroup.Present, false), (grace.Group, grace.Late));

        // Ngày đã qua: vào 7:25, ra 16:50 (sớm 10 phút) là về sớm; một lần điểm danh vẫn là đã vào.
        var early = AttendancePresence.Classify(Day(Yesterday, times: [T(7, 25), T(16, 50)]), [], Hours, null);
        Assert.Equal((AttendancePresenceGroup.Present, false, true), (early.Group, early.Late, early.Early));
        var once = AttendancePresence.Classify(Day(Yesterday, times: T(7, 20)), [], Hours, null);
        Assert.Equal((AttendancePresenceGroup.Present, AttendancePunchDayStatus.MissingOut), (once.Group, once.Day.Status));
    }

    [Fact]
    public void Present_MorningLeaveAfternoonPunch_LateCountsFromAfternoon_ReasonKept()
    {
        var reasons = Reasons(Leave(locked: false));
        var onTime = AttendancePresence.Classify(Day(Today, times: T(13, 35)), reasons, Hours, T(14, 0));
        Assert.Equal((AttendancePresenceGroup.Present, false), (onTime.Group, onTime.Late));
        Assert.Equal([AttendanceHalf.Morning], onTime.Reasons.Select(r => r.Half));

        var late = AttendancePresence.Classify(Day(Today, times: T(13, 50)), reasons, Hours, T(14, 0));
        Assert.True(late.Late);
    }

    [Fact]
    public void Excused_EveryRequiredHalfHasReason_FromLeaveDutyOrKeeper()
    {
        var leave = AttendancePresence.Classify(Day(Yesterday), Reasons(Leave(), Leave()), Hours, null);
        Assert.Equal((AttendancePresenceGroup.Excused, 2), (leave.Group, leave.Reasons.Count));

        var duty = AttendancePresence.Classify(
            Day(Today), Reasons(new AttendanceCell("T", AttendanceCellSource.Duty), new AttendanceCell("T", AttendanceCellSource.Duty)), Hours, T(9, 0));
        Assert.Equal((AttendancePresenceGroup.Excused, false), (duty.Group, duty.NotDueYet));

        // Ốm buổi sáng, công tác buổi chiều.
        var keeper = AttendancePresence.Classify(
            Day(Yesterday), Reasons(new AttendanceCell("O", AttendanceCellSource.Manual), new AttendanceCell("CT", AttendanceCellSource.Manual)), Hours, null);
        Assert.Equal(AttendancePresenceGroup.Excused, keeper.Group);

        // Thứ Bảy khoa làm buổi sáng: chỉ cần lý do cho buổi sáng; lý do buổi chiều không phải làm thì bỏ.
        var saturday = new DateOnly(2026, 10, 17);
        var morningOnly = AttendancePresence.Classify(
            AttendancePunchDay.Evaluate(saturday, [], new AttendanceWorkSchedule(Hours, AttendanceSaturday.Morning), NoHolidays, saturday, applies: true),
            Reasons(new AttendanceCell("CT", AttendanceCellSource.Manual), new AttendanceCell("O", AttendanceCellSource.Manual)),
            Hours,
            T(9, 0));
        Assert.Equal((AttendancePresenceGroup.Excused, "CT"), (morningOnly.Group, morningOnly.Reasons.Single().Code));
    }

    [Fact]
    public void Missing_NoPunchNoReason_NotDueYetOnlyBeforeFirstUnexcusedHalfToday()
    {
        var past = AttendancePresence.Classify(Day(Yesterday), [], Hours, null);
        Assert.Equal((AttendancePresenceGroup.Missing, false, false, false), (past.Group, past.NotDueYet, past.Late, past.Early));

        Assert.True(AttendancePresence.Classify(Day(Today), [], Hours, T(7, 29)).NotDueYet);
        Assert.False(AttendancePresence.Classify(Day(Today), [], Hours, T(7, 30)).NotDueYet);

        // Nghỉ phép buổi sáng: trước 13:30 là chưa đến giờ, sau đó là chưa điểm danh; lý do buổi sáng vẫn hiện.
        var morningLeave = Reasons(Leave(locked: false));
        var noon = AttendancePresence.Classify(Day(Today), morningLeave, Hours, T(12, 0));
        Assert.Equal((AttendancePresenceGroup.Missing, true), (noon.Group, noon.NotDueYet));
        Assert.Equal("P", noon.Reasons.Single().Code);
        Assert.False(AttendancePresence.Classify(Day(Today), morningLeave, Hours, T(13, 31)).NotDueYet);

        // Ốm buổi chiều, buổi sáng chưa điểm danh: chưa điểm danh (không phải vắng có lý do).
        var afternoonSick = AttendancePresence.Classify(Day(Today), Reasons(afternoon: new AttendanceCell("O", AttendanceCellSource.Manual)), Hours, T(9, 0));
        Assert.Equal((AttendancePresenceGroup.Missing, false), (afternoonSick.Group, afternoonSick.NotDueYet));
    }
}
