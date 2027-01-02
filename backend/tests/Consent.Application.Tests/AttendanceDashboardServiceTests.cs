using Consent.Application.Attendance;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Attendance;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Dashboard chấm công (quyết định 89): người chấm công, Trưởng khoa xem khoa/phòng của mình; Phòng TCCB và Ban Giám đốc xem toàn viện
/// và từng khoa/phòng. Mỗi nhân viên (theo khoa/phòng chính) trong ngày là đã vào (kèm đi trễ, về sớm), vắng có lý do (nghỉ phép, lịch
/// trực đã duyệt, ký hiệu người chấm công ghi trên bảng chấm công của khoa/phòng chính), chưa điểm danh (kèm chưa đến giờ làm) hoặc
/// không phải điểm danh; tỉ lệ có mặt = đã vào ÷ (phải điểm danh − vắng có lý do); nhật ký điểm danh mới nhất trước; xu hướng 7 ngày.
/// Dữ liệu giả lập, địa chỉ mạng ví dụ.
/// </summary>
public sealed class AttendanceDashboardServiceTests
{
    private const string Inside = "192.168.1.20";

    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _surgery;
    private readonly User _keeper;
    private readonly User _head;
    private readonly User _late;
    private readonly User _onTime;
    private readonly User _leave;
    private readonly User _duty;
    private readonly User _sick;
    private readonly User _halfDay;
    private readonly User _absent;
    private readonly User _surgeryKeeper;
    private readonly User _surgeon;
    private readonly User _borrowed;
    private readonly User _hr;
    private readonly User _director;

    /// <summary>
    /// Hôm nay thứ Sáu 16/10/2026, 9:00. Khoa Nội: người chấm công, Trưởng khoa (được miễn điểm danh), điều dưỡng đi trễ, đúng giờ,
    /// nghỉ phép cả ngày, bác sĩ trực (lịch trực đã duyệt), điều dưỡng ốm (người chấm công ghi), công tác buổi sáng, chưa điểm danh (ô ghi
    /// X không phải lý do). Khoa Ngoại: người chấm công, bác sĩ quét mã QR tại khoa Nội, điều dưỡng có ô công tác trên bảng của khoa Nội
    /// (không phải khoa/phòng chính nên không tính).
    /// </summary>
    public AttendanceDashboardServiceTests()
    {
        SetLocal(10, 16, 9, 0);
        _ward = _ctx.AddDepartment("NOI", "Khoa Nội (giả lập)");
        _surgery = _ctx.AddDepartment("NGOAI", "Khoa Ngoại (giả lập)");
        _keeper = _ctx.AddUser("chamcong.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        _head = _ctx.AddUser("truongkhoa.noi", SystemRoles.DepartmentHead, departmentId: _ward.Id);
        _late = _ctx.AddUser("dieuduong.tre", SystemRoles.Nurse, departmentId: _ward.Id);
        _onTime = _ctx.AddUser("dieuduong.dunggio", SystemRoles.Nurse, departmentId: _ward.Id);
        _leave = _ctx.AddUser("dieuduong.phep", SystemRoles.Nurse, departmentId: _ward.Id);
        _duty = _ctx.AddUser("bacsi.truc", SystemRoles.Doctor, departmentId: _ward.Id);
        _sick = _ctx.AddUser("dieuduong.om", SystemRoles.Nurse, departmentId: _ward.Id);
        _halfDay = _ctx.AddUser("dieuduong.congtac", SystemRoles.Nurse, departmentId: _ward.Id);
        _absent = _ctx.AddUser("dieuduong.vang", SystemRoles.Nurse, departmentId: _ward.Id);
        _surgeryKeeper = _ctx.AddUser("chamcong.ngoai", SystemRoles.AttendanceKeeper, departmentId: _surgery.Id);
        _surgeon = _ctx.AddUser("bacsi.ngoai", SystemRoles.Doctor, departmentId: _surgery.Id);
        _borrowed = _ctx.AddUser("dieuduong.ngoai", SystemRoles.Nurse, departmentId: _surgery.Id);
        _hr = _ctx.AddUser("tccb.chamcong", SystemRoles.AttendanceHr);
        _director = _ctx.AddUser("bangiamdoc", SystemRoles.AttendanceDirector);

        var now = _ctx.Clock.UtcNow;
        var actor = new AttendanceActor(_keeper.Id, _keeper.FullName);
        _ctx.Store.AttendanceSymbols.AddRange(AttendanceSymbol.CreateDefaults(now));
        _ctx.Store.AttendanceCampuses.Add(AttendanceCampus.Create(AttendanceCampus.DefaultId, "Cơ sở 1", AttendanceWorkHours.Default, 1, now));
        _ctx.Store.AttendanceExemptions.Add(AttendanceExemption.Create(_head.Id, "Lãnh đạo khoa (giả lập)", actor, now));

        var requester = new LeaveActor(_leave.Id, _leave.FullName);
        var leave = LeaveRequest.Create(
            "NP-2026-000001", requester, _ward.Id, LeaveTrack.Staff, D(10, 1), D(10, 16), D(10, 16), 1m, "Việc gia đình (giả lập)", now);
        leave.Decide(true, null, new LeaveActor(Guid.NewGuid(), "Trưởng khoa (giả lập)"), now);
        leave.Decide(true, null, new LeaveActor(Guid.NewGuid(), "Phòng TCCB (giả lập)"), now);
        _ctx.Store.LeaveRequests.Add(leave);

        var roster = DutyRoster.CreateForDepartment(_ward.Id, 2026, 10, [_duty.Id], now);
        roster.SetEntry(_duty.Id, D(10, 16), "T", actor, now);
        roster.Submit(actor, now);
        roster.Approve(new AttendanceActor(Guid.NewGuid(), "Phòng KHTH (giả lập)"), now);
        _ctx.Store.DutyRosters.Add(roster);

        var sheet = AttendanceSheet.Create(
            _ward.Id, 2026, 10, 1, [_keeper.Id, _head.Id, _late.Id, _onTime.Id, _leave.Id, _duty.Id, _sick.Id, _halfDay.Id, _absent.Id, _borrowed.Id], now);
        sheet.SetMark(_sick.Id, D(10, 16), AttendanceHalf.Morning, "O", actor, now);
        sheet.SetMark(_sick.Id, D(10, 16), AttendanceHalf.Afternoon, "O", actor, now);
        sheet.SetMark(_halfDay.Id, D(10, 16), AttendanceHalf.Morning, "CT", actor, now);
        sheet.SetMark(_absent.Id, D(10, 16), AttendanceHalf.Morning, "X", actor, now);
        sheet.SetMark(_borrowed.Id, D(10, 16), AttendanceHalf.Morning, "CT", actor, now);
        sheet.SetMark(_borrowed.Id, D(10, 16), AttendanceHalf.Afternoon, "CT", actor, now);
        _ctx.Store.AttendanceSheets.Add(sheet);
    }

    private AttendanceDashboardService Dashboard => _ctx.CreateAttendanceDashboardService();

    private AttendancePunchService Punches => _ctx.CreateAttendancePunchService();

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static TimeOnly T(int hour, int minute) => new(hour, minute);

    /// <summary>Giờ bệnh viện (UTC+7) của đồng hồ giả lập.</summary>
    private void SetLocal(int month, int day, int hour, int minute) =>
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, month, day, hour, minute, 0, TimeSpan.FromHours(7)).ToUniversalTime();

    private void ActAs(User user)
    {
        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = user.UserName;
        _ctx.CurrentUser.DepartmentId = user.DepartmentId;
        _ctx.CurrentUser.AdditionalDepartmentIds.Clear();
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in user.RoleIds.SelectMany(id => _ctx.Store.Roles.Single(r => r.Id == id).PermissionCodes))
        {
            _ctx.CurrentUser.Permissions.Add(permission);
        }
    }

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess ? result.Value : throw new Xunit.Sdk.XunitException($"{result.Error!.Code}: {result.Error.Message}");

    private static void Fails<T>(Result<T> result, ErrorType type, string code)
    {
        Assert.True(result.IsFailure, "Phải báo lỗi.");
        Assert.Equal((type, code), (result.Error!.Type, result.Error.Code));
    }

    private void AddPunch(User user, int month, int day, int hour, int minute, Guid? qrDepartmentId = null) =>
        _ctx.Store.AttendancePunches.Add(AttendancePunch.Create(
            user.Id,
            new DateTimeOffset(2026, month, day, hour, minute, 0, TimeSpan.FromHours(7)),
            qrDepartmentId is null ? AttendancePunchMethod.Phone : AttendancePunchMethod.Qr,
            qrDepartmentId,
            null,
            Inside));

    /// <summary>Sáng 16/10: Trưởng khoa (được miễn) 8:00, đi trễ 7:45, người chấm công 7:28, đúng giờ 7:25, bác sĩ khoa Ngoại quét mã tại khoa Nội 7:20.</summary>
    private void PunchToday()
    {
        AddPunch(_head, 10, 16, 8, 0);
        AddPunch(_late, 10, 16, 7, 45);
        AddPunch(_keeper, 10, 16, 7, 28);
        AddPunch(_onTime, 10, 16, 7, 25);
        AddPunch(_surgeon, 10, 16, 7, 20, qrDepartmentId: _ward.Id);
    }

    /// <summary>Thứ Năm 15/10: vào 7:25 ra 16:40 (về sớm 20 phút); một lần điểm danh 16:00 (sau giữa giờ làm là lượt ra, về sớm 60 phút).</summary>
    private void PunchYesterday()
    {
        AddPunch(_onTime, 10, 15, 7, 25);
        AddPunch(_onTime, 10, 15, 16, 40);
        AddPunch(_late, 10, 15, 16, 0);
    }

    /// <summary>Lý do vắng gọn để so sánh: "Morning:P:Leave|Afternoon:P:Leave".</summary>
    private static string Reasons(IEnumerable<AttendanceDashboardReasonDto> reasons) =>
        string.Join("|", reasons.Select(r => $"{r.Half}:{r.Code}:{r.Source}"));

    /// <summary>
    /// Quyết định 90: thẻ Bảng điểm danh xếp nhóm, ghi lý do vắng (nghỉ phép, lịch trực, khoa ghi) và chưa đến giờ làm giống hệt Dashboard,
    /// thay vì "Chưa điểm danh" cho người vắng có lý do; tình trạng điểm danh của ngày vẫn tính từ ngày Phòng TCCB chọn.
    /// </summary>
    [Fact]
    public async Task Board_GroupsReasonsNotDueYetLikeDashboard_ReasonsOnlyFromHomeDepartmentSheet()
    {
        _ctx.Store.SystemSettings.Add(SystemSetting.Create(
            AttendanceSettings.PunchFromDateKey, "2026-10-01", _ctx.Clock.UtcNow));
        PunchToday();
        ActAs(_keeper);
        var dashboard = Ok(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None));
        var board = Ok(await Punches.BoardAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal(
            dashboard.People.Select(p => (p.UserId, p.Group, p.NotDueYet, Reasons(p.Reasons))).OrderBy(p => p.UserId),
            board.Rows.Select(r => (r.UserId, r.Group, r.NotDueYet, Reasons(r.Reasons))).OrderBy(p => p.UserId));
        AttendancePunchBoardRowDto Row(AttendancePunchBoardDto of, User user) => of.Rows.Single(r => r.UserId == user.Id);

        Assert.Equal(
            (AttendancePresenceGroup.Excused, AttendancePunchDayStatus.InProgress, "Morning:P:Leave|Afternoon:P:Leave"),
            (Row(board, _leave).Group, Row(board, _leave).Day.Status, Reasons(Row(board, _leave).Reasons)));
        Assert.Equal((AttendancePresenceGroup.Excused, "Morning:T:Duty|Afternoon:T:Duty"), (Row(board, _duty).Group, Reasons(Row(board, _duty).Reasons)));
        Assert.Equal((AttendancePresenceGroup.Excused, "Morning:O:Manual|Afternoon:O:Manual"), (Row(board, _sick).Group, Reasons(Row(board, _sick).Reasons)));
        Assert.Equal(
            (AttendancePresenceGroup.Missing, true, "Morning:CT:Manual"),
            (Row(board, _halfDay).Group, Row(board, _halfDay).NotDueYet, Reasons(Row(board, _halfDay).Reasons)));
        Assert.Equal((AttendancePresenceGroup.Missing, false, ""), (Row(board, _absent).Group, Row(board, _absent).NotDueYet, Reasons(Row(board, _absent).Reasons)));
        Assert.Equal(
            (AttendancePresenceGroup.Present, AttendancePunchDayStatus.InProgress, 15, 1),
            (Row(board, _late).Group, Row(board, _late).Day.Status, Row(board, _late).Day.LateMinutes, Row(board, _late).Punches.Count));
        Assert.Equal((AttendancePresenceGroup.NotRequired, true), (Row(board, _head).Group, Row(board, _head).Exempt));

        // Ngày đã qua: không còn "chưa đến giờ làm"; người nghỉ phép vẫn vắng có lý do, người không lý do là chưa điểm danh.
        var yesterday = Ok(await Punches.BoardAsync(_ward.Id, D(10, 15), CancellationToken.None));
        Assert.All(yesterday.Rows, r => Assert.False(r.NotDueYet));
        Assert.Equal(
            (AttendancePresenceGroup.Missing, AttendancePunchDayStatus.NoPunch, ""),
            (Row(yesterday, _leave).Group, Row(yesterday, _leave).Day.Status, Reasons(Row(yesterday, _leave).Reasons)));

        // Ô công tác của điều dưỡng khoa Ngoại ghi trên bảng khoa Nội không là lý do vắng ở khoa Ngoại (khoa/phòng chính).
        ActAs(_surgeryKeeper);
        var surgery = Ok(await Punches.BoardAsync(_surgery.Id, null, CancellationToken.None));
        Assert.Equal((AttendancePresenceGroup.Missing, ""), (Row(surgery, _borrowed).Group, Reasons(Row(surgery, _borrowed).Reasons)));
        Assert.Equal((AttendancePresenceGroup.Present, 1), (Row(surgery, _surgeon).Group, Row(surgery, _surgeon).Punches.Count));
    }

    [Fact]
    public async Task Department_Today_GroupsReasonsTotalsRate_LogOfOwnStaffNewestFirst()
    {
        PunchToday();
        ActAs(_keeper);
        var ward = Ok(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal((_ward.Id, "Khoa Nội (giả lập)", D(10, 16), true), (ward.DepartmentId, ward.DepartmentName, ward.Date, ward.IsToday));
        Assert.Null(ward.PunchFromDate);
        Assert.Equal(_ctx.Clock.UtcNow, ward.GeneratedAtUtc);

        // 9 người: Trưởng khoa được miễn; 3 đã vào (1 đi trễ), 3 vắng có lý do, 2 chưa điểm danh (1 chưa đến giờ làm buổi chiều);
        // tỉ lệ có mặt 3 ÷ (8 − 3) = 60%.
        Assert.Equal(new AttendanceDashboardTotalsDto(9, 8, 3, 1, 0, 3, 2, 1, 60.0m), ward.Totals);
        Assert.Empty(ward.Departments);
        Assert.Equal(9, ward.People.Count);
        AttendanceDashboardPersonDto Person(User user) => ward.People.Single(p => p.UserId == user.Id);

        var late = Person(_late);
        Assert.Equal((AttendancePresenceGroup.Present, true, false, T(7, 45), 15), (late.Group, late.Late, late.Early, late.In, late.LateMinutes));
        Assert.Equal((AttendancePresenceGroup.Present, false), (Person(_onTime).Group, Person(_onTime).Late));
        var head = Person(_head);
        Assert.Equal((AttendancePresenceGroup.NotRequired, true, false, AttendancePunchDayStatus.NotRequired), (head.Group, head.Exempt, head.Late, head.Status));

        // Vắng có lý do: nghỉ phép đã duyệt, lịch trực đã duyệt, ký hiệu người chấm công ghi (kèm lý do từng buổi).
        Assert.Equal(AttendancePresenceGroup.Excused, Person(_leave).Group);
        Assert.Equal(
            [(AttendanceHalf.Morning, "P", "Phép năm", AttendanceCellSource.Leave), (AttendanceHalf.Afternoon, "P", "Phép năm", AttendanceCellSource.Leave)],
            Person(_leave).Reasons.Select(r => (r.Half, r.Code, r.Name, r.Source)));
        Assert.Equal(AttendancePresenceGroup.Excused, Person(_duty).Group);
        Assert.Equal([("T", AttendanceCellSource.Duty), ("T", AttendanceCellSource.Duty)], Person(_duty).Reasons.Select(r => (r.Code, r.Source)));
        Assert.Equal(AttendancePresenceGroup.Excused, Person(_sick).Group);
        Assert.Equal([("O", AttendanceCellSource.Manual), ("O", AttendanceCellSource.Manual)], Person(_sick).Reasons.Select(r => (r.Code, r.Source)));

        // Công tác buổi sáng: buổi chiều chưa đến giờ làm; ô X không phải lý do vắng.
        var halfDay = Person(_halfDay);
        Assert.Equal((AttendancePresenceGroup.Missing, true, "CT"), (halfDay.Group, halfDay.NotDueYet, halfDay.Reasons.Single().Code));
        var absent = Person(_absent);
        Assert.Equal((AttendancePresenceGroup.Missing, false, AttendancePunchDayStatus.InProgress), (absent.Group, absent.NotDueYet, absent.Status));
        Assert.Empty(absent.Reasons);

        // Nhật ký: chỉ nhân viên khoa Nội (bác sĩ khoa Ngoại quét mã tại khoa Nội nằm ở nhật ký khoa Ngoại), mới nhất trước.
        Assert.Equal(
            [(T(8, 0), _head.Id, true, 0), (T(7, 45), _late.Id, true, 15), (T(7, 28), _keeper.Id, true, 0), (T(7, 25), _onTime.Id, true, 0)],
            ward.Log.Select(l => (l.Time, l.UserId, l.IsIn, l.LateMinutes)));
        Assert.Equal(4, ward.LogTotal);
        Assert.All(ward.Log, l => Assert.Equal(("Khoa Nội (giả lập)", AttendancePunchMethod.Phone, (string?)null), (l.HomeDepartmentName, l.Method, l.PunchDepartmentName)));
    }

    [Fact]
    public async Task Hospital_Today_DepartmentTable_HomeSheetMarksOnly_LogWithQrDepartment()
    {
        PunchToday();
        ActAs(_hr);
        var hospital = Ok(await Dashboard.GetAsync(null, null, CancellationToken.None));
        Assert.Equal(((Guid?)null, (string?)null), (hospital.DepartmentId, hospital.DepartmentName));
        Assert.Empty(hospital.People);

        // Khoa Ngoại: điều dưỡng có ô công tác trên bảng khoa Nội vẫn là chưa điểm danh (chỉ tính bảng của khoa/phòng chính).
        Assert.Equal([_surgery.Id, _ward.Id], hospital.Departments.Select(d => d.DepartmentId));
        Assert.Equal(("Khoa Ngoại (giả lập)", new AttendanceDashboardTotalsDto(3, 3, 1, 0, 0, 0, 2, 0, 33.3m)),
            (hospital.Departments[0].DepartmentName, hospital.Departments[0].Totals));
        Assert.Equal(new AttendanceDashboardTotalsDto(9, 8, 3, 1, 0, 3, 2, 1, 60.0m), hospital.Departments[1].Totals);

        // Toàn viện: tài khoản không có khoa/phòng chính (Phòng TCCB, Ban Giám đốc ở đây) không tính; 4 ÷ (11 − 3) = 50%.
        Assert.Equal(new AttendanceDashboardTotalsDto(12, 11, 4, 1, 0, 3, 4, 1, 50.0m), hospital.Totals);

        Assert.Equal([T(8, 0), T(7, 45), T(7, 28), T(7, 25), T(7, 20)], hospital.Log.Select(l => l.Time));
        var qr = hospital.Log[^1];
        Assert.Equal(
            (_surgeon.Id, "bacsi.ngoai Demo", _surgery.Id, "Khoa Ngoại (giả lập)", true, AttendancePunchMethod.Qr, (Guid?)_ward.Id, "Khoa Nội (giả lập)"),
            (qr.UserId, qr.FullName, qr.HomeDepartmentId, qr.HomeDepartmentName, qr.IsIn, qr.Method, qr.PunchDepartmentId, qr.PunchDepartmentName));

        ActAs(_surgeryKeeper);
        var surgery = Ok(await Dashboard.GetAsync(_surgery.Id, null, CancellationToken.None));
        Assert.Equal([_surgeon.Id], surgery.Log.Select(l => l.UserId));
        Assert.Equal((AttendancePresenceGroup.Missing, 0), (surgery.People.Single(p => p.UserId == _borrowed.Id).Group, surgery.People.Single(p => p.UserId == _borrowed.Id).Reasons.Count));
    }

    [Fact]
    public async Task PastDay_InOutFromFirstAndLastPunch_EarlyOnLastOut_SinglePunchAfterMiddayIsOut()
    {
        PunchToday();
        PunchYesterday();
        ActAs(_head);
        var past = Ok(await Dashboard.GetAsync(_ward.Id, D(10, 15), CancellationToken.None));
        Assert.Equal((D(10, 15), false), (past.Date, past.IsToday));

        // Ngày đã qua không có "chưa đến giờ làm"; 2 về sớm; 2 ÷ 8 = 25%.
        Assert.Equal(new AttendanceDashboardTotalsDto(9, 8, 2, 0, 2, 0, 6, 0, 25.0m), past.Totals);
        Assert.Equal(
            [(T(16, 40), _onTime.Id, false, 0, 20), (T(16, 0), _late.Id, false, 0, 60), (T(7, 25), _onTime.Id, true, 0, 0)],
            past.Log.Select(l => (l.Time, l.UserId, l.IsIn, l.LateMinutes, l.EarlyMinutes)));
        var once = past.People.Single(p => p.UserId == _late.Id);
        Assert.Equal((AttendancePresenceGroup.Present, true, AttendancePunchDayStatus.MissingIn, (TimeOnly?)null, (TimeOnly?)T(16, 0)),
            (once.Group, once.Early, once.Status, once.In, once.Out));
    }

    [Fact]
    public async Task BeforeWorkStarts_MissingCountedAsNotDueYetOnlyToday_RateStillOverRequired()
    {
        SetLocal(10, 16, 7, 10);
        ActAs(_keeper);
        var early = Ok(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal(new AttendanceDashboardTotalsDto(9, 8, 0, 0, 0, 3, 5, 5, 0.0m), early.Totals);
        Assert.Empty(early.Log);
        Assert.Equal(0, early.LogTotal);

        // Ngày đã qua không có người "chưa đến giờ làm", kể cả khi xem lúc hôm nay chưa đến giờ làm.
        var yesterday = Ok(await Dashboard.GetAsync(_ward.Id, D(10, 15), CancellationToken.None));
        Assert.Equal(new AttendanceDashboardTotalsDto(9, 8, 0, 0, 0, 0, 8, 0, 0.0m), yesterday.Totals);
        Assert.DoesNotContain(yesterday.People, p => p.NotDueYet);
        var trend = Ok(await Dashboard.TrendAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal(early.Totals, trend.Days[^1].Totals);
        Assert.All(trend.Days.SkipLast(1), d => Assert.Equal(0, d.Totals.NotDueYet));
    }

    [Fact]
    public async Task Log_NewestFirst_LimitedWithTotal()
    {
        for (var i = 0; i <= AttendanceDashboardService.LogLimit; i++)
        {
            _ctx.Store.AttendancePunches.Add(AttendancePunch.Create(
                _onTime.Id, new DateTimeOffset(2026, 10, 16, 7, 0, 0, TimeSpan.FromHours(7)).AddSeconds(i), AttendancePunchMethod.Phone, null, null, Inside));
        }

        ActAs(_keeper);
        var ward = Ok(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal((AttendanceDashboardService.LogLimit, AttendanceDashboardService.LogLimit + 1), (ward.Log.Count, ward.LogTotal));
        Assert.Equal(new DateTimeOffset(2026, 10, 16, 7, 5, 0, TimeSpan.FromHours(7)), ward.Log[0].OccurredAtUtc);
        Assert.DoesNotContain(ward.Log, l => l.IsIn);
    }

    [Fact]
    public async Task Trend_SevenDaysToDate_FollowsSaturdayRuleAndHolidays()
    {
        PunchToday();
        PunchYesterday();
        _ctx.Store.AttendanceHolidays.Add(AttendanceHoliday.Create(D(10, 14), "Ngày lễ (giả lập)", _ctx.Clock.UtcNow));
        ActAs(_hr);
        Ok(await Punches.UpdateDepartmentRuleAsync(_ward.Id, new AttendanceDepartmentRuleRequest(null, AttendanceSaturday.Morning), CancellationToken.None));

        ActAs(_director);
        var ward = Ok(await Dashboard.TrendAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal(_ward.Id, ward.DepartmentId);
        Assert.Equal(
            [
                (D(10, 10), 8, 0, (decimal?)0.0m),
                (D(10, 11), 0, 0, null),
                (D(10, 12), 8, 0, 0.0m),
                (D(10, 13), 8, 0, 0.0m),
                (D(10, 14), 0, 0, null),
                (D(10, 15), 8, 2, 25.0m),
                (D(10, 16), 8, 3, 60.0m),
            ],
            ward.Days.Select(d => (d.Date, d.Totals.Required, d.Totals.Present, d.Totals.Rate)));
        var today = Ok(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal(today.Totals, ward.Days[^1].Totals);

        // Toàn viện đến 15/10: khoa Ngoại không làm thứ Bảy; 2 ÷ 11 ≈ 18,2%.
        var hospital = Ok(await Dashboard.TrendAsync(null, D(10, 15), CancellationToken.None));
        Assert.Equal((D(10, 9), D(10, 15)), (hospital.Days[0].Date, hospital.Days[^1].Date));
        Assert.Equal(AttendanceDashboardService.TrendDays, hospital.Days.Count);
        Assert.Equal(new AttendanceDashboardTotalsDto(12, 8, 0, 0, 0, 0, 8, 0, 0.0m), hospital.Days.Single(d => d.Date == D(10, 10)).Totals);
        Assert.Equal(new AttendanceDashboardTotalsDto(12, 11, 2, 0, 2, 0, 9, 0, 18.2m), hospital.Days[^1].Totals);
    }

    [Fact]
    public async Task Access_KeeperAndHeadOwnDepartment_HrAndDirectorHospital_StaffNone_FutureDateAndUnknownDepartment()
    {
        // Người chấm công, Trưởng khoa: khoa/phòng của mình; không xem toàn viện, khoa/phòng khác.
        foreach (var user in new[] { _keeper, _head })
        {
            ActAs(user);
            Ok(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None));
            Ok(await Dashboard.TrendAsync(_ward.Id, null, CancellationToken.None));
            Fails(await Dashboard.GetAsync(null, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
            Fails(await Dashboard.TrendAsync(null, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
            Fails(await Dashboard.GetAsync(_surgery.Id, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        }

        // Người chấm công được giao thêm khoa Ngoại thì xem được khoa Ngoại.
        ActAs(_keeper);
        _ctx.CurrentUser.AdditionalDepartmentIds.Add(_surgery.Id);
        Ok(await Dashboard.GetAsync(_surgery.Id, null, CancellationToken.None));

        // Nhân viên không có quyền xem dashboard.
        ActAs(_absent);
        Fails(await Dashboard.GetAsync(_ward.Id, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");

        // Phòng TCCB, Ban Giám đốc: toàn viện và từng khoa/phòng. Ban Giám đốc xem danh sách khoa/phòng nhưng không sửa.
        foreach (var user in new[] { _hr, _director })
        {
            ActAs(user);
            Ok(await Dashboard.GetAsync(null, null, CancellationToken.None));
            Ok(await Dashboard.GetAsync(_surgery.Id, D(10, 1), CancellationToken.None));
            Ok(await Dashboard.TrendAsync(_ward.Id, D(10, 15), CancellationToken.None));
        }

        var rules = Ok(await Punches.ListDepartmentRulesAsync(CancellationToken.None));
        Assert.Equal(new[] { _surgery.Id, _ward.Id }.Order(), rules.Select(r => r.DepartmentId).Order());
        Fails(await Punches.UpdateDepartmentRuleAsync(_ward.Id, new AttendanceDepartmentRuleRequest(null, AttendanceSaturday.Morning), CancellationToken.None),
            ErrorType.Forbidden, "attendance.forbidden");
        Fails(await Punches.BoardAsync(_ward.Id, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");

        // Ngày chưa đến; khoa/phòng không có.
        var future = await Dashboard.GetAsync(_ward.Id, D(10, 17), CancellationToken.None);
        Fails(future, ErrorType.Validation, "validation");
        Assert.Contains("date", future.Error!.FieldErrors!.Keys);
        Fails(await Dashboard.TrendAsync(null, D(10, 17), CancellationToken.None), ErrorType.Validation, "validation");
        Fails(await Dashboard.GetAsync(Guid.NewGuid(), null, CancellationToken.None), ErrorType.NotFound, "attendance.department.not_found");
    }
}
