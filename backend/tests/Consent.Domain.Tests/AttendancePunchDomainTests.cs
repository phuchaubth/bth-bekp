using Consent.Domain.Attendance;
using Consent.Domain.Common;

namespace Consent.Domain.Tests;

/// <summary>
/// Điểm danh vào/ra (quyết định 81b): giờ làm việc của cơ sở, thứ Bảy theo khoa/phòng, người được miễn, điện thoại đăng ký (chỉ Phòng
/// TCCB duyệt), lượt điểm danh theo giờ bệnh viện, tính công một ngày từ giờ vào/ra (trễ, sớm quá số phút cho phép phải giải trình;
/// một lần điểm danh chưa tính công), lưới chấm công từ ngày áp dụng, mã QR đổi mỗi 30 giây, giải trình. Dữ liệu giả lập.
/// </summary>
public sealed class AttendancePunchDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 2, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly Guid Nurse = Guid.NewGuid();
    private static readonly Guid Doctor = Guid.NewGuid();
    private static readonly Guid Clerk = Guid.NewGuid();
    private static readonly AttendanceActor Keeper = new(Guid.NewGuid(), "Người chấm công khoa (giả lập)");
    private static readonly AttendanceActor Hr = new(Guid.NewGuid(), "Phòng TCCB (giả lập)");
    private static readonly AttendanceActor NurseActor = new(Nurse, "Điều dưỡng (giả lập)");
    private static readonly AttendanceCalendar NoHolidays = new([]);
    private static readonly AttendanceWorkSchedule Weekdays = AttendanceWorkSchedule.Default;
    private static readonly string Hash = new('a', 64);

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static TimeOnly T(int hour, int minute, int second = 0) => new(hour, minute, second);

    private static AttendancePunchDay Evaluate(DateOnly date, params TimeOnly[] times) =>
        AttendancePunchDay.Evaluate(date, times, Weekdays, NoHolidays, D(10, 16), applies: true);

    // ----- Giờ làm việc, cơ sở, thứ Bảy, miễn điểm danh -----

    [Fact]
    public void WorkHours_DefaultIsConfirmedHospitalHours_ValidatedOrderAndGrace_SecondsDropped()
    {
        Assert.Equal(new AttendanceWorkHours(T(7, 30), T(11, 30), T(13, 30), T(17, 0), 5), AttendanceWorkHours.Default);
        Assert.Equal((T(7, 30), T(11, 30)), AttendanceWorkHours.Default.Half(AttendanceHalf.Morning));
        Assert.Equal((T(13, 30), T(17, 0)), AttendanceWorkHours.Default.Half(AttendanceHalf.Afternoon));

        // Ra sáng trùng vào chiều (làm liền) được; giây bỏ đi; số phút cho phép 0 và 120 được.
        var continuous = new AttendanceWorkHours(T(7, 0, 15), T(12, 0), T(12, 0), T(16, 0, 59), 0).Validated();
        Assert.Equal(new AttendanceWorkHours(T(7, 0), T(12, 0), T(12, 0), T(16, 0), 0), continuous);
        Assert.Equal(120, (AttendanceWorkHours.Default with { GraceMinutes = 120 }).Validated().GraceMinutes);

        Assert.Throws<DomainException>(() => (AttendanceWorkHours.Default with { MorningEnd = T(7, 30) }).Validated());
        Assert.Throws<DomainException>(() => (AttendanceWorkHours.Default with { MorningEnd = T(13, 31) }).Validated());
        Assert.Throws<DomainException>(() => (AttendanceWorkHours.Default with { AfternoonEnd = T(13, 30) }).Validated());
        Assert.Throws<DomainException>(() => (AttendanceWorkHours.Default with { GraceMinutes = -1 }).Validated());
        Assert.Throws<DomainException>(() => (AttendanceWorkHours.Default with { GraceMinutes = 121 }).Validated());
    }

    [Fact]
    public void Campus_CreateUpdate_TrimsName_ValidatesHours()
    {
        var campus = AttendanceCampus.Create("  Cơ sở 2 (giả lập) ", AttendanceWorkHours.Default with { MorningStart = T(7, 0, 30) }, 2, Now);

        Assert.Equal(("Cơ sở 2 (giả lập)", T(7, 0), 2, Now), (campus.Name, campus.MorningStart, campus.SortOrder, campus.UpdatedAtUtc));
        Assert.Equal(AttendanceWorkHours.Default with { MorningStart = T(7, 0) }, campus.Hours);

        var later = Now.AddDays(1);
        campus.Update("Cơ sở 2", new AttendanceWorkHours(T(6, 30), T(11, 0), T(13, 0), T(16, 30), 10), 1, later);
        Assert.Equal((T(6, 30), T(11, 0), T(13, 0), T(16, 30), 10, 1, later),
            (campus.MorningStart, campus.MorningEnd, campus.AfternoonStart, campus.AfternoonEnd, campus.GraceMinutes, campus.SortOrder, campus.UpdatedAtUtc));

        Assert.Throws<DomainException>(() => AttendanceCampus.Create("  ", AttendanceWorkHours.Default, 1, Now));
        Assert.Throws<DomainException>(() => AttendanceCampus.Create(new string('a', AttendanceCampus.NameMaxLength + 1), AttendanceWorkHours.Default, 1, Now));
        Assert.Equal(AttendanceCampus.NameMaxLength, AttendanceCampus.Create(new string('a', AttendanceCampus.NameMaxLength), AttendanceWorkHours.Default, 1, Now).Name.Length);
        Assert.Throws<DomainException>(() => campus.Update("Cơ sở 2", AttendanceWorkHours.Default with { GraceMinutes = 200 }, 1, Now));
        Assert.Equal("Cơ sở 2", campus.Name);
        Assert.Equal(AttendanceCampus.DefaultId, AttendanceCampus.Create(AttendanceCampus.DefaultId, "Cơ sở 1", AttendanceWorkHours.Default, 1, Now).Id);
    }

    [Fact]
    public void DepartmentRule_EmptyCampusIsNone_SaturdayMustBeKnown()
    {
        var campus = Guid.NewGuid();
        var rule = AttendanceDepartmentRule.Create(Ward, campus, AttendanceSaturday.Morning, Now);
        Assert.Equal((Ward, (Guid?)campus, AttendanceSaturday.Morning, Now), (rule.DepartmentId, rule.CampusId, rule.Saturday, rule.UpdatedAtUtc));

        rule.Update(Guid.Empty, AttendanceSaturday.FullDay, Now.AddHours(1));
        Assert.Equal(((Guid?)null, AttendanceSaturday.FullDay), (rule.CampusId, rule.Saturday));

        Assert.Throws<DomainException>(() => rule.Update(campus, (AttendanceSaturday)9, Now));
        Assert.Throws<DomainException>(() => AttendanceDepartmentRule.Create(Guid.Empty, campus, AttendanceSaturday.None, Now));
    }

    [Fact]
    public void Exemption_NoteTrimmedOrNull_ByNameTruncated()
    {
        var exemption = AttendanceExemption.Create(Nurse, "  Lãnh đạo khoa (giả lập) ", new AttendanceActor(Hr.UserId, new string('b', 250)), Now);
        Assert.Equal((Nurse, "Lãnh đạo khoa (giả lập)", 200, Now), (exemption.UserId, exemption.Note, exemption.CreatedByName.Length, exemption.CreatedAtUtc));
        Assert.Null(AttendanceExemption.Create(Nurse, "   ", Hr, Now).Note);
        Assert.Equal(200, AttendanceExemption.Create(Nurse, new string('c', 200), Hr, Now).Note!.Length);
        Assert.Throws<DomainException>(() => AttendanceExemption.Create(Nurse, new string('c', 201), Hr, Now));
        Assert.Throws<DomainException>(() => AttendanceExemption.Create(Guid.Empty, null, Hr, Now));
    }

    [Theory]
    [InlineData("2026-10-12", AttendanceSaturday.None, "Morning,Afternoon")]
    [InlineData("2026-10-16", AttendanceSaturday.Morning, "Morning,Afternoon")]
    [InlineData("2026-10-17", AttendanceSaturday.None, "")]
    [InlineData("2026-10-17", AttendanceSaturday.Morning, "Morning")]
    [InlineData("2026-10-17", AttendanceSaturday.FullDay, "Morning,Afternoon")]
    [InlineData("2026-10-18", AttendanceSaturday.FullDay, "")]
    [InlineData("2026-10-19", AttendanceSaturday.FullDay, "")]
    [InlineData("2026-10-24", AttendanceSaturday.FullDay, "")]
    public void Schedule_RequiredHalves_WeekdaysFull_SaturdayByDepartment_SundayAndHolidaysNone(string date, AttendanceSaturday saturday, string expected)
    {
        // Thứ Hai 19/10 và thứ Bảy 24/10 là ngày lễ (giả lập).
        var calendar = new AttendanceCalendar([D(10, 19), D(10, 24)]);
        var schedule = new AttendanceWorkSchedule(AttendanceWorkHours.Default, saturday);

        var halves = schedule.RequiredHalves(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), calendar);

        Assert.Equal(expected, string.Join(',', halves));
    }

    // ----- Điện thoại đăng ký -----

    [Fact]
    public void Device_Register_ValidatesHashAndName_Pending()
    {
        var device = AttendanceDevice.Register(Nurse, "  Android · Chrome ", Hash, " 192.168.1.20 ", Now);

        Assert.Equal((Nurse, "Android · Chrome", Hash, AttendanceDeviceStatus.Pending, Now, "192.168.1.20"),
            (device.UserId, device.Name, device.TokenHash, device.Status, device.RegisteredAtUtc, device.RegisteredFromAddress));
        Assert.True(device.IsOpen);
        Assert.False(device.IsApproved);
        Assert.Null(AttendanceDevice.Register(Nurse, "Điện thoại", Hash, "  ", Now).RegisteredFromAddress);
        Assert.Equal(AttendanceDevice.AddressMaxLength, AttendanceDevice.Register(Nurse, "Điện thoại", Hash, new string('1', 60), Now).RegisteredFromAddress!.Length);
        Assert.Equal(AttendanceDevice.NameMaxLength, AttendanceDevice.Register(Nurse, new string('n', AttendanceDevice.NameMaxLength), Hash, null, Now).Name.Length);

        Assert.Throws<DomainException>(() => AttendanceDevice.Register(Guid.Empty, "Điện thoại", Hash, null, Now));
        Assert.Throws<DomainException>(() => AttendanceDevice.Register(Nurse, " ", Hash, null, Now));
        Assert.Throws<DomainException>(() => AttendanceDevice.Register(Nurse, new string('n', AttendanceDevice.NameMaxLength + 1), Hash, null, Now));
        Assert.Throws<DomainException>(() => AttendanceDevice.Register(Nurse, "Điện thoại", new string('A', 64), null, Now));
        Assert.Throws<DomainException>(() => AttendanceDevice.Register(Nurse, "Điện thoại", new string('a', 63), null, Now));
        Assert.Throws<DomainException>(() => AttendanceDevice.Register(Nurse, "Điện thoại", new string('g', 64), null, Now));
    }

    [Fact]
    public void Device_ApproveRejectRevoke_OnlyFromAllowedStates_RejectNeedsReason()
    {
        var approved = AttendanceDevice.Register(Nurse, "Điện thoại", Hash, null, Now);
        approved.Approve(Hr, Now.AddHours(1));
        Assert.Equal((AttendanceDeviceStatus.Approved, (Guid?)Hr.UserId, Hr.Name, (string?)null, (DateTimeOffset?)Now.AddHours(1)),
            (approved.Status, approved.DecidedByUserId, approved.DecidedByName, approved.DecisionNote, approved.DecidedAtUtc));
        Assert.True(approved.IsApproved);
        Assert.Throws<DomainException>(() => approved.Approve(Hr, Now));
        Assert.Throws<DomainException>(() => approved.Reject(Hr, "Không đúng máy", Now));

        approved.Revoke(NurseActor, "  Mất điện thoại ", Now.AddDays(1));
        Assert.Equal((AttendanceDeviceStatus.Revoked, (Guid?)Nurse, "Mất điện thoại"), (approved.Status, approved.DecidedByUserId, approved.DecisionNote));
        Assert.False(approved.IsOpen);
        Assert.Throws<DomainException>(() => approved.Revoke(Hr, null, Now));

        var rejected = AttendanceDevice.Register(Nurse, "Điện thoại", Hash, null, Now);
        Assert.Throws<DomainException>(() => rejected.Reject(Hr, "  ", Now));
        Assert.Equal(AttendanceDeviceStatus.Pending, rejected.Status);
        Assert.Throws<DomainException>(() => rejected.Reject(Hr, new string('r', AttendanceDevice.NoteMaxLength + 1), Now));
        rejected.Reject(new AttendanceActor(Hr.UserId, new string('h', 250)), "Đăng ký nhầm máy (giả lập)", Now);
        Assert.Equal((AttendanceDeviceStatus.Rejected, "Đăng ký nhầm máy (giả lập)", AttendanceDevice.ActorNameMaxLength),
            (rejected.Status, rejected.DecisionNote, rejected.DecidedByName!.Length));
        Assert.Throws<DomainException>(() => rejected.Revoke(Hr, null, Now));
        Assert.Throws<DomainException>(() => rejected.Approve(Hr, Now));

        // Đang chờ duyệt vẫn gỡ được (nhân viên hủy đăng ký, hoặc đăng ký điện thoại khác); lý do không bắt buộc.
        var pending = AttendanceDevice.Register(Nurse, "Điện thoại", Hash, null, Now);
        pending.Revoke(NurseActor, null, Now);
        Assert.Equal((AttendanceDeviceStatus.Revoked, (string?)null), (pending.Status, pending.DecisionNote));
        Assert.Throws<DomainException>(() => pending.Approve(Hr, Now));
    }

    // ----- Lượt điểm danh -----

    [Fact]
    public void Punch_Create_DateAndTimeInHospitalTime_QrNeedsDepartment_PhoneHasNone()
    {
        var device = Guid.NewGuid();

        // 17:10 UTC ngày 14/10 là 00:10 ngày 15/10 giờ bệnh viện.
        var night = AttendancePunch.Create(Nurse, new DateTimeOffset(2026, 10, 14, 17, 10, 5, TimeSpan.Zero).ToOffset(Vietnam), AttendancePunchMethod.Qr, Ward, device, " 192.168.1.20 ");
        Assert.Equal((D(10, 15), T(0, 10, 5)), (night.Date, night.Time));
        Assert.Equal(new DateTimeOffset(2026, 10, 14, 17, 10, 5, TimeSpan.Zero), night.OccurredAtUtc);
        Assert.Equal(TimeSpan.Zero, night.OccurredAtUtc.Offset);
        Assert.Equal((AttendancePunchMethod.Qr, (Guid?)Ward, (Guid?)device, "192.168.1.20"), (night.Method, night.DepartmentId, night.DeviceId, night.ClientAddress));
        Assert.Equal(new AttendancePunchTime(Nurse, D(10, 15), T(0, 10, 5)), night.ToTime());

        var phone = AttendancePunch.Create(Nurse, new DateTimeOffset(2026, 10, 15, 7, 29, 59, 900, Vietnam), AttendancePunchMethod.Phone, Ward, Guid.Empty, null);
        Assert.Equal((D(10, 15), T(7, 29, 59), (Guid?)null, (Guid?)null, (string?)null), (phone.Date, phone.Time, phone.DepartmentId, phone.DeviceId, phone.ClientAddress));
        Assert.Equal(AttendancePunch.AddressMaxLength, AttendancePunch.Create(Nurse, Now, AttendancePunchMethod.Phone, null, null, new string('1', 50)).ClientAddress!.Length);

        Assert.Throws<DomainException>(() => AttendancePunch.Create(Nurse, Now, AttendancePunchMethod.Qr, null, device, null));
        Assert.Throws<DomainException>(() => AttendancePunch.Create(Nurse, Now, AttendancePunchMethod.Qr, Guid.Empty, device, null));
        Assert.Throws<DomainException>(() => AttendancePunch.Create(Guid.Empty, Now, AttendancePunchMethod.Phone, null, device, null));
        Assert.Throws<DomainException>(() => AttendancePunch.Create(Nurse, Now, (AttendancePunchMethod)7, null, device, null));
        Assert.NotEqual(phone.Id, night.Id);
    }

    // ----- Tính công một ngày từ giờ vào/ra -----

    [Fact]
    public void Day_OnTime_BothHalves_FirstIsInLastIsOut_WhateverOrder()
    {
        var day = Evaluate(D(10, 15), T(17, 2), T(12, 0), T(7, 28));

        Assert.Equal(AttendancePunchDayStatus.Complete, day.Status);
        Assert.Equal((T(7, 28), T(17, 2)), (day.In, day.Out));
        Assert.Equal((true, true, 0, 0, 5), (day.MorningPresent, day.AfternoonPresent, day.LateMinutes, day.EarlyMinutes, day.GraceMinutes));
        Assert.Equal([AttendanceHalf.Morning, AttendanceHalf.Afternoon], day.RequiredHalves);
        Assert.True(day.IsPresent(AttendanceHalf.Morning) && day.IsPresent(AttendanceHalf.Afternoon));
        Assert.False(day.LateBeyondGrace || day.EarlyBeyondGrace);
    }

    [Theory]
    [InlineData(7, 35, 59, 5, false)]
    [InlineData(7, 36, 0, 6, true)]
    [InlineData(7, 30, 0, 0, false)]
    [InlineData(11, 29, 0, 239, true)]
    public void Day_Late_WholeMinutesFromMorningStart_BeyondGraceNeedsExplanation_StillCounted(int hour, int minute, int second, int late, bool beyond)
    {
        var day = Evaluate(D(10, 15), T(hour, minute, second), T(17, 0));

        Assert.Equal((late, beyond, 0), (day.LateMinutes, day.LateBeyondGrace, day.EarlyMinutes));
        Assert.True(day.MorningPresent && day.AfternoonPresent);
    }

    [Theory]
    [InlineData(16, 54, 30, 5, false)]
    [InlineData(16, 54, 0, 6, true)]
    [InlineData(17, 0, 0, 0, false)]
    [InlineData(13, 31, 0, 209, true)]
    public void Day_Early_WholeMinutesToAfternoonEnd_BeyondGraceNeedsExplanation_StillCounted(int hour, int minute, int second, int early, bool beyond)
    {
        var day = Evaluate(D(10, 15), T(7, 30), T(hour, minute, second));

        Assert.Equal((early, beyond, 0), (day.EarlyMinutes, day.EarlyBeyondGrace, day.LateMinutes));
        Assert.True(day.MorningPresent && day.AfternoonPresent);
    }

    [Fact]
    public void Day_HalfCountedWhenInBeforeHalfEndAndOutAfterHalfStart_LateEarlyAgainstCountedHalves()
    {
        // Đến 12:00 (sau giờ ra sáng), về 17:00: chỉ buổi chiều; không tính trễ vì đến trước giờ vào chiều.
        var afternoon = Evaluate(D(10, 15), T(12, 0), T(17, 0));
        Assert.Equal((false, true, 0, 0), (afternoon.MorningPresent, afternoon.AfternoonPresent, afternoon.LateMinutes, afternoon.EarlyMinutes));

        // Đến 7:30, về 11:00: chỉ buổi sáng; về sớm 30 phút so với giờ ra sáng.
        var morning = Evaluate(D(10, 15), T(7, 30), T(11, 0));
        Assert.Equal((true, false, 0, 30), (morning.MorningPresent, morning.AfternoonPresent, morning.LateMinutes, morning.EarlyMinutes));

        // Vào 14:00, ra 15:00: chỉ buổi chiều, trễ 30 phút, sớm 120 phút.
        var middle = Evaluate(D(10, 15), T(14, 0), T(15, 0));
        Assert.Equal((false, true, 30, 120), (middle.MorningPresent, middle.AfternoonPresent, middle.LateMinutes, middle.EarlyMinutes));

        // Vào, ra trong giờ nghỉ trưa: không buổi nào; không tính trễ, sớm.
        var lunch = Evaluate(D(10, 15), T(11, 40), T(13, 20));
        Assert.Equal((AttendancePunchDayStatus.Complete, false, false, 0, 0),
            (lunch.Status, lunch.MorningPresent, lunch.AfternoonPresent, lunch.LateMinutes, lunch.EarlyMinutes));

        // Ra đúng giờ vào sáng, vào đúng giờ ra chiều: không tính buổi đó.
        Assert.False(Evaluate(D(10, 15), T(6, 0), T(7, 30)).MorningPresent);
        Assert.False(Evaluate(D(10, 15), T(17, 0), T(18, 0)).AfternoonPresent);
        Assert.True(Evaluate(D(10, 15), T(6, 0), T(7, 31)).MorningPresent);
        Assert.True(Evaluate(D(10, 15), T(16, 59), T(18, 0)).AfternoonPresent);
    }

    [Fact]
    public void Day_SinglePunchOnPastDay_NotCounted_InOrOutByMiddleOfWorkingHours()
    {
        // Giờ làm 7:30–17:00: giữa giờ là 12:15.
        var missingOut = Evaluate(D(10, 15), T(12, 14, 59));
        Assert.Equal((AttendancePunchDayStatus.MissingOut, (TimeOnly?)T(12, 14, 59), (TimeOnly?)null), (missingOut.Status, missingOut.In, missingOut.Out));
        Assert.False(missingOut.MorningPresent || missingOut.AfternoonPresent);

        var missingIn = Evaluate(D(10, 15), T(12, 15));
        Assert.Equal((AttendancePunchDayStatus.MissingIn, (TimeOnly?)null, (TimeOnly?)T(12, 15)), (missingIn.Status, missingIn.In, missingIn.Out));
        Assert.Equal((0, 0), (missingIn.LateMinutes, missingIn.EarlyMinutes));

        // Thứ Bảy khoa làm buổi sáng (7:30–11:30): giữa giờ là 9:30.
        var saturday = new AttendanceWorkSchedule(AttendanceWorkHours.Default, AttendanceSaturday.Morning);
        Assert.Equal(AttendancePunchDayStatus.MissingOut, AttendancePunchDay.Evaluate(D(10, 10), [T(9, 29)], saturday, NoHolidays, D(10, 16), true).Status);
        Assert.Equal(AttendancePunchDayStatus.MissingIn, AttendancePunchDay.Evaluate(D(10, 10), [T(9, 30)], saturday, NoHolidays, D(10, 16), true).Status);

        var none = Evaluate(D(10, 15));
        Assert.Equal((AttendancePunchDayStatus.NoPunch, (TimeOnly?)null, (TimeOnly?)null), (none.Status, none.In, none.Out));
        Assert.Equal((0, 0), (none.LateMinutes, none.EarlyMinutes));

        // Quên điểm danh ra nhưng vào trễ 40 phút; quên điểm danh vào nhưng về sớm 60 phút: vẫn phải giải trình.
        var lateIn = Evaluate(D(10, 15), T(8, 10));
        Assert.Equal((AttendancePunchDayStatus.MissingOut, 40, 0, true), (lateIn.Status, lateIn.LateMinutes, lateIn.EarlyMinutes, lateIn.LateBeyondGrace));
        var earlyOut = Evaluate(D(10, 15), T(16, 0));
        Assert.Equal((AttendancePunchDayStatus.MissingIn, 0, 60, true), (earlyOut.Status, earlyOut.LateMinutes, earlyOut.EarlyMinutes, earlyOut.EarlyBeyondGrace));

        // Một lần trước giữa giờ nhưng trong giờ nghỉ trưa: tính theo buổi chiều (chưa trễ). Một lần sau giữa giờ: sớm tính đến giờ ra
        // chiều; ra trong giờ nghỉ trưa thì tính theo buổi sáng (không sớm).
        var lunchIn = Evaluate(D(10, 15), T(11, 45));
        Assert.Equal((AttendancePunchDayStatus.MissingOut, 0), (lunchIn.Status, lunchIn.LateMinutes));
        var afternoonOut = Evaluate(D(10, 15), T(13, 45));
        Assert.Equal((AttendancePunchDayStatus.MissingIn, 0, 195), (afternoonOut.Status, afternoonOut.LateMinutes, afternoonOut.EarlyMinutes));
        Assert.Equal((AttendancePunchDayStatus.MissingIn, 0), (missingIn.Status, missingIn.EarlyMinutes));
    }

    [Fact]
    public void Day_TodayIncompleteIsInProgress_FutureIsUpcoming_TodayCompleteCounted()
    {
        Assert.Equal(AttendancePunchDayStatus.InProgress, Evaluate(D(10, 16)).Status);
        var started = Evaluate(D(10, 16), T(7, 25));
        Assert.Equal((AttendancePunchDayStatus.InProgress, (TimeOnly?)T(7, 25), (TimeOnly?)null), (started.Status, started.In, started.Out));
        Assert.False(started.MorningPresent);
        Assert.Equal(0, started.LateMinutes);

        // Hôm nay vào trễ: biết ngay số phút trễ để giải trình trong ngày; vào sau giờ ra sáng thì tính theo buổi chiều.
        var late = Evaluate(D(10, 16), T(7, 50, 30));
        Assert.Equal((AttendancePunchDayStatus.InProgress, 20, true, 0), (late.Status, late.LateMinutes, late.LateBeyondGrace, late.EarlyMinutes));
        Assert.Equal(10, Evaluate(D(10, 16), T(13, 40)).LateMinutes);
        Assert.Equal(0, Evaluate(D(10, 16), T(11, 45)).LateMinutes);

        var done = Evaluate(D(10, 16), T(7, 25), T(17, 5));
        Assert.Equal((AttendancePunchDayStatus.Complete, true, true), (done.Status, done.MorningPresent, done.AfternoonPresent));

        var future = Evaluate(D(10, 20));
        Assert.Equal((AttendancePunchDayStatus.Upcoming, false), (future.Status, future.MorningPresent));
    }

    [Fact]
    public void Day_NotRequired_WhenNotApplied_OrNoWorkingHalf_TimesStillShown()
    {
        // Người được miễn (hoặc trước ngày áp dụng): không cần điểm danh, vẫn thấy giờ đã điểm danh.
        var exempt = AttendancePunchDay.Evaluate(D(10, 15), [T(8, 0), T(16, 0)], Weekdays, NoHolidays, D(10, 16), applies: false);
        Assert.Equal((AttendancePunchDayStatus.NotRequired, (TimeOnly?)T(8, 0), (TimeOnly?)T(16, 0), false, 0, 0),
            (exempt.Status, exempt.In, exempt.Out, exempt.MorningPresent, exempt.LateMinutes, exempt.EarlyMinutes));

        // Chủ nhật đi trực, ngày lễ, thứ Bảy khoa không làm: không cần điểm danh.
        Assert.Equal(AttendancePunchDayStatus.NotRequired, Evaluate(D(10, 11), T(7, 0), T(17, 0)).Status);
        Assert.Equal(AttendancePunchDayStatus.NotRequired, Evaluate(D(10, 10)).Status);
        var holiday = AttendancePunchDay.Evaluate(D(10, 15), [T(7, 40)], Weekdays, new AttendanceCalendar([D(10, 15)]), D(10, 16), true);
        Assert.Equal((AttendancePunchDayStatus.NotRequired, (TimeOnly?)T(7, 40), (TimeOnly?)null), (holiday.Status, holiday.In, holiday.Out));
        Assert.Empty(holiday.RequiredHalves);
    }

    [Fact]
    public void Day_SaturdayMorningDepartment_OnlyMorningCounted_EarlyAgainstMorningEnd()
    {
        var saturday = new AttendanceWorkSchedule(AttendanceWorkHours.Default with { GraceMinutes = 10 }, AttendanceSaturday.Morning);

        var day = AttendancePunchDay.Evaluate(D(10, 10), [T(7, 45), T(11, 15)], saturday, NoHolidays, D(10, 16), true);

        Assert.Equal([AttendanceHalf.Morning], day.RequiredHalves);
        Assert.Equal((true, false, 15, 15, 10, true, true),
            (day.MorningPresent, day.AfternoonPresent, day.LateMinutes, day.EarlyMinutes, day.GraceMinutes, day.LateBeyondGrace, day.EarlyBeyondGrace));
    }

    // ----- Sổ điểm danh và lưới chấm công -----

    [Fact]
    public void Book_AppliesFromDateForNonExempt_UnknownMemberUsesDefaultPlan_TimesSorted()
    {
        var plans = new Dictionary<Guid, AttendanceMemberPlan>
        {
            [Nurse] = new(new AttendanceWorkSchedule(AttendanceWorkHours.Default, AttendanceSaturday.Morning), false),
            [Doctor] = new(AttendanceWorkSchedule.Default, true),
        };
        var book = new AttendancePunchBook(D(10, 14), D(10, 16), plans,
            [new AttendancePunchTime(Nurse, D(10, 14), T(17, 1)), new AttendancePunchTime(Nurse, D(10, 14), T(7, 29)), new AttendancePunchTime(Clerk, D(10, 14), T(8, 0))]);

        Assert.Equal((D(10, 14), D(10, 16)), (book.FromDate!.Value, book.Today));
        Assert.True(book.Applies(Nurse, D(10, 14)));
        Assert.False(book.Applies(Nurse, D(10, 13)));
        Assert.False(book.Applies(Doctor, D(10, 15)));
        Assert.True(book.Applies(Clerk, D(10, 15)));
        Assert.Same(AttendanceMemberPlan.Default, book.PlanOf(Clerk));
        Assert.Equal([T(7, 29), T(17, 1)], book.TimesOf(Nurse, D(10, 14)));
        Assert.Empty(book.TimesOf(Nurse, D(10, 15)));
        Assert.Equal(AttendancePunchDayStatus.Complete, book.Day(Nurse, D(10, 14), NoHolidays).Status);
        Assert.Equal(AttendancePunchDayStatus.NotRequired, book.Day(Doctor, D(10, 14), NoHolidays).Status);

        var unused = new AttendancePunchBook(null, D(10, 16), plans, []);
        Assert.False(unused.Applies(Nurse, D(10, 16)));
    }

    [Fact]
    public void Grid_WithPunches_FromApplyDate_PresentX_AbsentBlank_TodayWaits_FutureBlank_SaturdayByDepartment_ExemptDefaultX()
    {
        // Thứ Hai 12/10 đến Chủ nhật 18/10/2026; điểm danh áp dụng từ thứ Tư 14/10; hôm nay thứ Sáu 16/10.
        var from = D(10, 12);
        var to = D(10, 18);
        var plans = new Dictionary<Guid, AttendanceMemberPlan>
        {
            [Nurse] = new(new AttendanceWorkSchedule(AttendanceWorkHours.Default, AttendanceSaturday.Morning), false),
            [Doctor] = new(new AttendanceWorkSchedule(AttendanceWorkHours.Default, AttendanceSaturday.FullDay), true),
        };
        AttendancePunchTime P(Guid user, int day, int hour, int minute) => new(user, D(10, day), T(hour, minute));
        var book = new AttendancePunchBook(D(10, 14), D(10, 16), plans,
        [
            P(Nurse, 12, 9, 0),                    // trước ngày áp dụng: không ảnh hưởng (vẫn X)
            P(Nurse, 14, 7, 28), P(Nurse, 14, 17, 3), // đủ hai buổi
            P(Nurse, 15, 12, 30), P(Nurse, 15, 17, 0), // chỉ buổi chiều
            P(Nurse, 16, 7, 30),                   // hôm nay mới vào
            P(Clerk, 14, 7, 30),                   // một lần: chưa tính công
            P(Clerk, 18, 7, 0), P(Clerk, 18, 19, 0), // Chủ nhật: không tính theo điểm danh
        ]);

        var grid = AttendanceGrid.Build(from, to, [Nurse, Doctor, Clerk], [], NoHolidays, [], new AttendanceDefaultCodes("X", "L", "P"), book);

        Assert.Equal(
            ["X", "X", "X", "X", "X", "X", null, "X", null, null, null, null, null, null],
            grid[Nurse].Select(c => c.Code));
        Assert.Equal(
            [AttendanceCellSource.Default, AttendanceCellSource.Default, AttendanceCellSource.Default, AttendanceCellSource.Default,
             AttendanceCellSource.Punch, AttendanceCellSource.Punch, AttendanceCellSource.Punch, AttendanceCellSource.Punch,
             AttendanceCellSource.Punch, AttendanceCellSource.Punch, AttendanceCellSource.Default, AttendanceCellSource.Default,
             AttendanceCellSource.Default, AttendanceCellSource.Default],
            grid[Nurse].Select(c => c.Source));

        // Người được miễn: ngày làm việc điền sẵn X như trước, thứ Bảy khoa làm cả ngày cũng X.
        Assert.Equal(["X", "X", "X", "X", "X", "X", "X", "X", "X", "X", "X", "X", null, null], grid[Doctor].Select(c => c.Code));
        Assert.All(grid[Doctor], c => Assert.Equal(AttendanceCellSource.Default, c.Source));

        // Không khai báo lịch: không làm thứ Bảy; một lần điểm danh thì trống; ngày chưa điểm danh thì trống.
        Assert.Equal(["X", "X", "X", "X", null, null, null, null, null, null, null, null, null, null], grid[Clerk].Select(c => c.Code));
        Assert.Equal(AttendanceCellSource.Punch, grid[Clerk][AttendanceGrid.Index(from, D(10, 15), AttendanceHalf.Morning)].Source);
    }

    [Fact]
    public void Grid_WithPunches_ManualMarkAndApprovedLeaveStillWin_HolidayStaysL()
    {
        // Thứ Tư 14/10 đến thứ Sáu 16/10; điểm danh từ 14/10; hôm nay 16/10; 15/10 là ngày lễ (giả lập).
        var from = D(10, 14);
        var to = D(10, 16);
        var calendar = new AttendanceCalendar([D(10, 15)]);
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse], Now);
        sheet.SetMark(Nurse, D(10, 14), AttendanceHalf.Afternoon, "CT", Keeper, Now);
        var book = new AttendancePunchBook(D(10, 14), D(10, 16), new Dictionary<Guid, AttendanceMemberPlan>(),
            [new AttendancePunchTime(Nurse, D(10, 14), T(7, 30)), new AttendancePunchTime(Nurse, D(10, 15), T(7, 30)), new AttendancePunchTime(Nurse, D(10, 15), T(17, 0))]);

        var cells = AttendanceGrid.Build(from, to, [Nurse], sheet.Marks, calendar, [new AttendanceLeave(Nurse, D(10, 16), D(10, 16), 1m)], new AttendanceDefaultCodes("X", "L", "P"), book)[Nurse];

        Assert.Equal([null, "CT", "L", "L", "P", "P"], cells.Select(c => c.Code));
        Assert.Equal(
            [AttendanceCellSource.Punch, AttendanceCellSource.Manual, AttendanceCellSource.Holiday, AttendanceCellSource.Holiday,
             AttendanceCellSource.Leave, AttendanceCellSource.Leave],
            cells.Select(c => c.Source));
        Assert.Equal([false, false, false, false, true, true], cells.Select(c => c.Locked));
    }

    // ----- Mã QR tại khoa -----

    [Fact]
    public void Qr_StepEvery30Seconds_AcceptedFourStepsBack_OneAhead_PayloadHasPrefix()
    {
        var start = new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);
        var step = AttendanceQr.Step(start.AddSeconds(10));

        Assert.Equal(step, AttendanceQr.Step(start));
        Assert.Equal(step, AttendanceQr.Step(start.AddSeconds(29.9)));
        Assert.Equal(step + 1, AttendanceQr.Step(start.AddSeconds(30)));
        Assert.Equal(start.AddSeconds(30), AttendanceQr.StepEndUtc(step));

        Assert.True(AttendanceQr.IsFresh(step, start));
        Assert.True(AttendanceQr.IsFresh(step, start.AddSeconds((30 * 4) + 29)));
        Assert.False(AttendanceQr.IsFresh(step, start.AddSeconds(30 * 5)));
        Assert.True(AttendanceQr.IsFresh(step + 1, start));
        Assert.False(AttendanceQr.IsFresh(step + 2, start));

        var ward = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e");
        Assert.Equal("attendance-qr:0f8fad5bd9cb469fa16570867728950e:12345:0", AttendanceQr.Payload(ward, 12345, 0));
        Assert.Equal("attendance-qr:0f8fad5bd9cb469fa16570867728950e:12345:7", AttendanceQr.Payload(ward, 12345, 7));
    }

    [Fact]
    public void QrUse_Create_Validates_SeqRange_NextSeqStartsAtZeroAndCapsAtMax()
    {
        var scope = Guid.NewGuid();
        var user = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 10, 15, 7, 20, 0, TimeSpan.FromHours(7));
        var use = AttendanceQrUse.Create(AttendanceQrKind.Meeting, scope, 12345, 3, user, at);
        Assert.Equal((AttendanceQrKind.Meeting, scope, 12345L, 3, user, at.ToUniversalTime()), (use.Kind, use.ScopeId, use.Step, use.Seq, use.UsedByUserId, use.UsedAtUtc));
        Assert.Equal(TimeSpan.Zero, use.UsedAtUtc.Offset);
        Assert.NotEqual(Guid.Empty, use.Id);

        Assert.Throws<DomainException>(() => AttendanceQrUse.Create(AttendanceQrKind.Station, Guid.Empty, 1, 0, user, at));
        Assert.Throws<DomainException>(() => AttendanceQrUse.Create(AttendanceQrKind.Station, scope, 1, 0, Guid.Empty, at));
        Assert.Throws<DomainException>(() => AttendanceQrUse.Create((AttendanceQrKind)9, scope, 1, 0, user, at));
        Assert.Throws<DomainException>(() => AttendanceQrUse.Create(AttendanceQrKind.Station, scope, 1, -1, user, at));
        Assert.Throws<DomainException>(() => AttendanceQrUse.Create(AttendanceQrKind.Station, scope, 1, AttendanceQrUse.MaxSeq + 1, user, at));
        Assert.Throws<DomainException>(() => AttendanceQrUse.Create(AttendanceQrKind.Station, scope, 0, 0, user, at));
        Assert.Equal(AttendanceQrUse.MaxSeq, AttendanceQrUse.Create(AttendanceQrKind.MeetingPerson, scope, 1, AttendanceQrUse.MaxSeq, user, at).Seq);

        Assert.True(AttendanceQrUse.IsValidSeq(0));
        Assert.True(AttendanceQrUse.IsValidSeq(AttendanceQrUse.MaxSeq));
        Assert.False(AttendanceQrUse.IsValidSeq(-1));
        Assert.False(AttendanceQrUse.IsValidSeq(AttendanceQrUse.MaxSeq + 1));

        Assert.Equal(0, AttendanceQrUse.NextSeq(null));
        Assert.Equal(1, AttendanceQrUse.NextSeq(0));
        Assert.Equal(8, AttendanceQrUse.NextSeq(7));
        Assert.Equal(AttendanceQrUse.MaxSeq, AttendanceQrUse.NextSeq(AttendanceQrUse.MaxSeq));
    }

    // ----- Giải trình -----

    [Fact]
    public void Explanation_Create_Validates_AcceptOptionalNote_RejectNeedsReason_DecidedOnce()
    {
        var explanation = AttendanceExplanation.Create(NurseActor, Ward, D(10, 15), AttendanceExplanationKind.Late, 12, "  Kẹt xe (giả lập) ", D(10, 16), Now);
        Assert.Equal((Nurse, Ward, D(10, 15), AttendanceExplanationKind.Late, 12, "Kẹt xe (giả lập)", AttendanceExplanationStatus.Pending, Now),
            (explanation.UserId, explanation.DepartmentId, explanation.Date, explanation.Kind, explanation.Minutes, explanation.Reason, explanation.Status, explanation.CreatedAtUtc));
        Assert.Equal(NurseActor.Name, explanation.RequestedByName);

        explanation.Accept(Keeper, "  ", Now.AddHours(1));
        Assert.Equal((AttendanceExplanationStatus.Accepted, (Guid?)Keeper.UserId, Keeper.Name, (string?)null, (DateTimeOffset?)Now.AddHours(1)),
            (explanation.Status, explanation.DecidedByUserId, explanation.DecidedByName, explanation.DecisionNote, explanation.DecidedAtUtc));
        Assert.Throws<DomainException>(() => explanation.Reject(Keeper, "Đổi ý", Now));
        Assert.Throws<DomainException>(() => explanation.Accept(Keeper, null, Now));

        var early = AttendanceExplanation.Create(NurseActor, Ward, D(10, 16), AttendanceExplanationKind.Early, 30, "Đưa con đi khám (giả lập)", D(10, 16), Now);
        Assert.Throws<DomainException>(() => early.Reject(Keeper, " ", Now));
        Assert.Equal(AttendanceExplanationStatus.Pending, early.Status);
        early.Reject(new AttendanceActor(Keeper.UserId, new string('k', 250)), " Không có giấy tờ (giả lập) ", Now);
        Assert.Equal((AttendanceExplanationStatus.Rejected, "Không có giấy tờ (giả lập)", AttendanceExplanation.ActorNameMaxLength),
            (early.Status, early.DecisionNote, early.DecidedByName!.Length));

        var accepted = AttendanceExplanation.Create(NurseActor, Ward, D(10, 14), AttendanceExplanationKind.Late, 6, "Lý do", D(10, 16), Now);
        accepted.Accept(Keeper, " Đã báo trước ", Now);
        Assert.Equal("Đã báo trước", accepted.DecisionNote);

        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(NurseActor, Ward, D(10, 17), AttendanceExplanationKind.Late, 12, "Lý do", D(10, 16), Now));
        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(NurseActor, Ward, D(10, 15), AttendanceExplanationKind.Late, 0, "Lý do", D(10, 16), Now));
        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(NurseActor, Ward, D(10, 15), (AttendanceExplanationKind)5, 12, "Lý do", D(10, 16), Now));
        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(NurseActor, Ward, D(10, 15), AttendanceExplanationKind.Late, 12, "  ", D(10, 16), Now));
        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(NurseActor, Ward, D(10, 15), AttendanceExplanationKind.Late, 12, new string('r', 501), D(10, 16), Now));
        Assert.Equal(500, AttendanceExplanation.Create(NurseActor, Ward, D(10, 15), AttendanceExplanationKind.Late, 12, new string('r', 500), D(10, 16), Now).Reason.Length);
        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(NurseActor, Guid.Empty, D(10, 15), AttendanceExplanationKind.Late, 12, "Lý do", D(10, 16), Now));
        Assert.Throws<DomainException>(() => AttendanceExplanation.Create(new AttendanceActor(Guid.Empty, "x"), Ward, D(10, 15), AttendanceExplanationKind.Late, 12, "Lý do", D(10, 16), Now));
    }
}
