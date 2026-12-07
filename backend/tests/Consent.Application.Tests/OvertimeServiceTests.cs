using Consent.Application.Attendance;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Làm thêm giờ (quyết định 81d): người chấm công khoa lập một đề nghị cho nhiều người (lập sau khi việc đã bắt đầu), chỉ người của khoa
/// hoặc có trên bảng chấm công của khoa; không trùng giờ với đề nghị khác của cùng người; cảnh báo vượt mức (Phòng TCCB đặt), trùng lịch
/// trực, trùng giờ hành chính; Trưởng khoa duyệt nhân viên khoa mình, Ban Giám đốc duyệt Trưởng khoa và khoa chưa có Trưởng khoa, không ai
/// tự duyệt; duyệt vượt mức, không duyệt phải ghi lý do; khóa theo bảng chấm công; giờ được tính là phần giao của khoảng được duyệt với
/// giờ có mặt, làm tròn xuống 15 phút, tách loại ngày và ban đêm; bảng tổng hợp, Excel, PDF có chỗ ký. Dữ liệu giả lập.
/// </summary>
public sealed class OvertimeServiceTests
{
    private const string WardName = "Khoa Nội (giả lập)";
    private const string SurgeryName = "Khoa Ngoại (giả lập)";
    private const string Work = "Mổ cấp cứu (giả lập)";
    private const string Reason = "Thiếu người trực (giả lập)";
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _surgery;
    private readonly Department _store;
    private readonly User _keeper;
    private readonly User _head;
    private readonly User _nurseA;
    private readonly User _nurseB;
    private readonly User _surgeon;
    private readonly User _surgeryHead;
    private readonly User _storeKeeper;
    private readonly User _storeClerk;
    private readonly User _hr;
    private readonly User _director;

    /// <summary>
    /// Thứ Năm 03/12/2026, 10:00 giờ Việt Nam; kỳ chấm công tháng 12/2026 từ 21/11 đến 20/12 (ngày bắt đầu kỳ mặc định 21); 26/11 là ngày
    /// lễ (giả lập); giờ hành chính mặc định 7:30–11:30, 13:30–17:00, nghỉ thứ Bảy, Chủ nhật. Khoa Nội, khoa Ngoại có Trưởng khoa; Phòng
    /// Vật tư chưa có Trưởng khoa trên phần mềm.
    /// </summary>
    public OvertimeServiceTests()
    {
        SetLocal(12, 3, 10, 0);
        _ward = _ctx.AddDepartment("NOI", WardName);
        _surgery = _ctx.AddDepartment("NGOAI", SurgeryName);
        _store = _ctx.AddDepartment("VATTU", "Phòng Vật tư (giả lập)");
        _keeper = _ctx.AddUser("chamcong.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        _head = _ctx.AddUser("truongkhoa.noi", SystemRoles.DepartmentHead, departmentId: _ward.Id);
        _nurseA = _ctx.AddUser("dieuduong.a", SystemRoles.Nurse, departmentId: _ward.Id);
        _nurseB = _ctx.AddUser("dieuduong.b", SystemRoles.Nurse, departmentId: _ward.Id);
        _surgeon = _ctx.AddUser("bacsi.ngoai", SystemRoles.Doctor, departmentId: _surgery.Id);
        _surgeryHead = _ctx.AddUser("truongkhoa.ngoai", SystemRoles.DepartmentHead, departmentId: _surgery.Id);
        _storeKeeper = _ctx.AddUser("chamcong.vattu", SystemRoles.AttendanceKeeper, departmentId: _store.Id);
        _storeClerk = _ctx.AddUser("nhanvien.vattu", SystemRoles.Nurse, departmentId: _store.Id);
        _hr = _ctx.AddUser("tccb.chamcong", SystemRoles.AttendanceHr);
        _director = _ctx.AddUser("bangiamdoc", SystemRoles.AttendanceDirector);
        var now = _ctx.Clock.UtcNow;
        _ctx.Store.AttendanceSymbols.AddRange(AttendanceSymbol.CreateDefaults(now));
        _ctx.Store.AttendanceHolidays.Add(AttendanceHoliday.Create(D(11, 26), "Ngày lễ (giả lập)", now));
    }

    private static CancellationToken None => CancellationToken.None;

    private OvertimeService Overtime => _ctx.CreateOvertimeService();

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static TimeOnly T(int hour, int minute = 0) => new(hour, minute);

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

    private static Error Fail<T>(Result<T> result) => result.IsFailure ? result.Error! : throw new Xunit.Sdk.XunitException("Mong đợi lỗi.");

    private static void Fails<T>(Result<T> result, ErrorType type, string code)
    {
        var error = Fail(result);
        Assert.Equal((type, code), (error.Type, error.Code));
    }

    /// <summary>Trường bị báo lỗi của lỗi kiểm tra dữ liệu.</summary>
    private static string Field(Error error)
    {
        Assert.Equal(ErrorType.Validation, error.Type);
        return Assert.Single(error.FieldErrors!).Key;
    }

    private static string FieldMessage(Error error) => Assert.Single(Assert.Single(error.FieldErrors!).Value);

    private static OvertimeCreateRequest Ask(Department department, DateOnly date, TimeOnly start, TimeOnly end, params User[] people) =>
        new(department.Id, date, start, end, [.. people.Select(p => p.Id)], Work, OvertimeCompensation.Pay);

    private static OvertimeDecisionRequest Decision(bool approve, string? note, params OvertimeRequestDto[] requests) =>
        new([.. requests.Select(r => r.Id)], approve, note);

    /// <summary>Lập đề nghị (mặc định người chấm công khoa Nội).</summary>
    private async Task<IReadOnlyList<OvertimeRequestDto>> CreateAsync(OvertimeCreateRequest request, User? by = null)
    {
        ActAs(by ?? _keeper);
        return Ok(await Overtime.CreateAsync(request, None));
    }

    private async Task<OvertimeRequestDto> CreateOneAsync(OvertimeCreateRequest request, User? by = null) =>
        Assert.Single(await CreateAsync(request, by));

    private async Task<IReadOnlyList<OvertimeRequestDto>> DecideAsync(User by, bool approve, string? note, params OvertimeRequestDto[] requests)
    {
        ActAs(by);
        return Ok(await Overtime.DecideAsync(Decision(approve, note, requests), None));
    }

    /// <summary>Lượt điểm danh bằng điện thoại (giờ bệnh viện).</summary>
    private void Punch(User user, int month, int day, int hour, int minute) =>
        _ctx.Store.AttendancePunches.Add(AttendancePunch.Create(
            user.Id,
            new DateTimeOffset(2026, month, day, hour, minute, 0, TimeSpan.FromHours(7)),
            AttendancePunchMethod.Phone,
            null,
            null,
            null));

    /// <summary>Bảng chấm công kỳ <paramref name="month"/>/2026 của khoa/phòng (đang ở khoa).</summary>
    private AttendanceSheet Sheet(Department department, int month, params User[] members)
    {
        var sheet = AttendanceSheet.Create(
            department.Id, 2026, month, AttendanceCalendar.DefaultPeriodStartDay, members.Select(m => m.Id), _ctx.Clock.UtcNow);
        _ctx.Store.AttendanceSheets.Add(sheet);
        return sheet;
    }

    private static AttendanceActor Actor(User user) => new(user.Id, user.FullName);

    // ----- Mở trang, người chọn được -----

    [Fact]
    public async Task Options_list_the_departments_each_role_sees_and_the_current_period()
    {
        ActAs(_keeper);
        var keeper = Ok(await Overtime.OptionsAsync(None));
        var ward = Assert.Single(keeper.Departments);
        Assert.Equal((_ward.Id, true), (ward.Id, ward.CanCreate));
        Assert.Equal((2026, 12, 21), (keeper.CurrentYear, keeper.CurrentMonth, keeper.PeriodStartDay));
        Assert.Equal(new OvertimeLimitsDto(4, 12, 40, 200), keeper.Limits);
        Assert.Equal((false, false, false, false), (keeper.CanApprove, keeper.CanApproveDirector, keeper.CanManage, keeper.SeesAll));

        ActAs(_head);
        var head = Ok(await Overtime.OptionsAsync(None));
        Assert.True(Assert.Single(head.Departments).CanCreate);
        Assert.Equal((true, false, false), (head.CanApprove, head.CanApproveDirector, head.SeesAll));

        ActAs(_hr);
        var hr = Ok(await Overtime.OptionsAsync(None));
        Assert.Equal([SurgeryName, WardName, "Phòng Vật tư (giả lập)"], hr.Departments.Select(d => d.Name));
        Assert.All(hr.Departments, d => Assert.False(d.CanCreate));
        Assert.Equal((false, true, true), (hr.CanApprove, hr.CanManage, hr.SeesAll));

        ActAs(_director);
        var director = Ok(await Overtime.OptionsAsync(None));
        Assert.Equal(3, director.Departments.Count);
        Assert.Equal((false, true, false, true), (director.CanApprove, director.CanApproveDirector, director.CanManage, director.SeesAll));

        // Quyền duyệt của Ban Giám đốc tự nó cho xem làm thêm giờ mọi khoa/phòng (gán cho vai trò không có quyền xem dashboard chấm công).
        _ctx.CurrentUser.Permissions.Remove(Permissions.AttendanceOverview);
        var approverOnly = Ok(await Overtime.OptionsAsync(None));
        Assert.Equal((3, true), (approverOnly.Departments.Count, approverOnly.SeesAll));
        Assert.Equal(SurgeryName, Ok(await Overtime.ListAsync(_surgery.Id, 2026, 12, None)).DepartmentName);

        ActAs(_nurseA);
        Assert.Empty(Ok(await Overtime.OptionsAsync(None)).Departments);

        ActAs(_ctx.AddUser("kiosk.noi", SystemRoles.Kiosk, departmentId: _ward.Id));
        Fails(await Overtime.OptionsAsync(None), ErrorType.Forbidden, "overtime.forbidden");
        Fails(await Overtime.GetLimitsAsync(None), ErrorType.Forbidden, "overtime.forbidden");
        Fails(await Overtime.MineAsync(2026, 12, None), ErrorType.Forbidden, "overtime.forbidden");
    }

    [Fact]
    public async Task Staff_are_the_department_people_and_everyone_on_its_sheet_of_that_period_with_their_approver()
    {
        Sheet(_ward, 12, _keeper, _head, _nurseA, _surgeon);

        ActAs(_keeper);
        var staff = Ok(await Overtime.StaffAsync(_ward.Id, D(12, 7), None));
        Assert.Equal([_surgeon.Id, _keeper.Id, _nurseA.Id, _nurseB.Id, _head.Id], staff.Select(s => s.UserId));
        Assert.Equal(OvertimeApprovalLevel.Director, staff.Single(s => s.UserId == _head.Id).Level);
        Assert.All(staff.Where(s => s.UserId != _head.Id), s => Assert.Equal(OvertimeApprovalLevel.Department, s.Level));

        // Kỳ sau chưa có bảng: chỉ người của khoa.
        Assert.DoesNotContain(Ok(await Overtime.StaffAsync(_ward.Id, D(12, 21), None)), s => s.UserId == _surgeon.Id);

        ActAs(_surgeryHead);
        Fails(await Overtime.StaffAsync(_ward.Id, D(12, 7), None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_hr);
        Fails(await Overtime.StaffAsync(_ward.Id, D(12, 7), None), ErrorType.Forbidden, "overtime.forbidden");
    }

    // ----- Lập đề nghị -----

    [Fact]
    public async Task Keeper_creates_one_pending_request_per_person_in_one_batch()
    {
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseB, _nurseA));

        Assert.Equal([_nurseB.Id, _nurseA.Id], created.Select(r => r.UserId));
        Assert.Single(created.Select(r => r.BatchId).Distinct());
        Assert.All(created, r =>
        {
            Assert.Equal((OvertimeStatus.Pending, OvertimeApprovalLevel.Department, 180, false), (r.Status, r.Level, r.PlannedMinutes, r.IsLate));
            Assert.Equal((WardName, Work, OvertimeCompensation.Pay, "chamcong.noi Demo"), (r.DepartmentName, r.Content, r.Compensation, r.CreatedByName));
            Assert.Equal((OvertimeCountState.NoPunch, false), (r.Count!.State, r.Count.Final));
            Assert.Empty(r.Warnings!.Excesses);
            Assert.Empty(r.Warnings.Duties);
            Assert.Null(r.Warnings.RegularOverlap);
            Assert.Equal((false, true), (r.CanDecide, r.CanCancel));
        });
        Assert.Equal(2, _ctx.Store.OvertimeRequests.Count);
        Assert.Equal(1, _ctx.Store.SaveCount);
    }

    [Fact]
    public async Task Work_entered_after_it_started_is_marked_late_back_to_the_start_of_the_previous_period()
    {
        Assert.True((await CreateOneAsync(Ask(_ward, D(12, 3), T(9), T(11), _nurseA))).IsLate);
        Assert.True((await CreateOneAsync(Ask(_ward, D(10, 21), T(17), T(19), _nurseA))).IsLate);
        Assert.False((await CreateOneAsync(Ask(_ward, D(12, 3), T(10, 30), T(11, 30), _nurseB))).IsLate);
        Assert.False((await CreateOneAsync(Ask(_ward, new DateOnly(2027, 12, 4), T(17), T(19), _nurseB))).IsLate);

        ActAs(_keeper);
        var tooOld = Fail(await Overtime.CreateAsync(Ask(_ward, D(10, 20), T(17), T(19), _nurseA), None));
        Assert.Equal("date", Field(tooOld));
        Assert.Contains("từ ngày 21/10/2026", FieldMessage(tooOld), StringComparison.Ordinal);
        var tooFar = Fail(await Overtime.CheckAsync(Ask(_ward, new DateOnly(2027, 12, 5), T(17), T(19), _nurseA), None));
        Assert.Equal(("date", "Chỉ lập trước được tối đa 366 ngày."), (Field(tooFar), FieldMessage(tooFar)));
        Assert.Equal(4, _ctx.Store.OvertimeRequests.Count);
    }

    [Fact]
    public async Task Only_people_of_the_department_or_on_its_sheet_can_be_picked()
    {
        ActAs(_keeper);
        Assert.Equal("userIds", Field(Fail(await Overtime.CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _surgeon), None))));
        Assert.Empty(_ctx.Store.OvertimeRequests);

        Sheet(_ward, 12, _nurseA, _surgeon);
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _surgeon));

        // Người của khoa khác có trên bảng chấm công khoa Nội: Trưởng khoa Nội duyệt (khoa lập đề nghị).
        Assert.Equal(OvertimeApprovalLevel.Department, created.Single(r => r.UserId == _surgeon.Id).Level);
    }

    [Fact]
    public async Task Create_checks_people_window_content_and_form()
    {
        ActAs(_keeper);
        var request = Ask(_ward, D(12, 7), T(17), T(20), _nurseA);
        Assert.Equal("userIds", Field(Fail(await Overtime.CreateAsync(request with { UserIds = [] }, None))));
        Assert.Equal("userIds", Field(Fail(await Overtime.CreateAsync(request with { UserIds = null }, None))));
        Assert.Equal("endTime", Field(Fail(await Overtime.CreateAsync(request with { EndTime = T(17) }, None))));
        Assert.Equal("endTime", Field(Fail(await Overtime.CreateAsync(request with { EndTime = new TimeOnly(20, 0, 30) }, None))));
        Assert.Equal("content", Field(Fail(await Overtime.CreateAsync(request with { Content = "  " }, None))));
        Assert.Equal("content", Field(Fail(await Overtime.CreateAsync(request with { Content = new string('x', 501) }, None))));
        Assert.Equal("compensation", Field(Fail(await Overtime.CreateAsync(request with { Compensation = (OvertimeCompensation)9 }, None))));
        Fails(await Overtime.CreateAsync(request with { DepartmentId = Guid.NewGuid() }, None), ErrorType.Forbidden, "overtime.forbidden");
        Assert.Empty(_ctx.Store.OvertimeRequests);

        // Qua đêm: 22:00 đến 6:00 sáng hôm sau là 8 giờ; người trùng trong danh sách chỉ lập một lần.
        var night = await CreateAsync(request with { StartTime = T(22), EndTime = T(6), UserIds = [_nurseA.Id, _nurseA.Id] });
        Assert.Equal(480, Assert.Single(night).PlannedMinutes);
    }

    [Fact]
    public async Task Only_keepers_of_the_department_create_requests()
    {
        var request = Ask(_ward, D(12, 7), T(17), T(20), _nurseA);
        ActAs(_nurseA);
        Fails(await Overtime.CreateAsync(request, None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_surgeryHead);
        Fails(await Overtime.CreateAsync(request, None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_hr);
        Fails(await Overtime.CheckAsync(request, None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_director);
        Fails(await Overtime.CreateAsync(request, None), ErrorType.Forbidden, "overtime.forbidden");

        // Trưởng khoa có quyền chấm công khoa/phòng: lập được cho khoa mình.
        Assert.Equal("truongkhoa.noi Demo", (await CreateOneAsync(request, _head)).CreatedByName);
    }

    [Fact]
    public async Task Overlapping_window_of_the_same_person_blocks_the_whole_batch()
    {
        var first = await CreateOneAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA));

        ActAs(_keeper);
        var check = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 7), T(19), T(21), _nurseA, _nurseB), None));
        Assert.Equal("07/12 17:00–20:00, Khoa Nội (giả lập), chờ duyệt", check.People.Single(p => p.UserId == _nurseA.Id).Conflict);
        Assert.Null(check.People.Single(p => p.UserId == _nurseB.Id).Conflict);

        var error = Fail(await Overtime.CreateAsync(Ask(_ward, D(12, 7), T(19), T(21), _nurseA, _nurseB), None));
        Assert.Equal((ErrorType.BusinessRule, "overtime.overlap"), (error.Type, error.Code));
        Assert.Contains("dieuduong.a Demo (07/12 17:00–20:00, Khoa Nội (giả lập), chờ duyệt)", error.Message, StringComparison.Ordinal);
        Assert.Single(_ctx.Store.OvertimeRequests);

        // Nối tiếp ngay sau thì không trùng; ca qua đêm trùng với buổi sáng hôm sau.
        Assert.Equal(2, (await CreateAsync(Ask(_ward, D(12, 7), T(20), T(22), _nurseA, _nurseB))).Count);
        await CreateOneAsync(Ask(_ward, D(12, 7), T(22), T(6), _nurseB));
        ActAs(_keeper);
        var morning = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 8), T(5), T(7), _nurseB), None));
        Assert.Equal("07/12 22:00–06:00, Khoa Nội (giả lập), chờ duyệt", Assert.Single(morning.People).Conflict);

        // Hủy hoặc không duyệt thì lập lại được khoảng giờ đó.
        Ok(await Overtime.CancelAsync(first.Id, None));
        await CreateOneAsync(Ask(_ward, D(12, 7), T(18), T(19), _nurseA));
    }

    [Fact]
    public async Task Check_warns_about_office_hours_duty_and_limits_and_creating_is_still_allowed()
    {
        var now = _ctx.Clock.UtcNow;
        var roster = DutyRoster.CreateForDepartment(_ward.Id, 2026, 12, [_nurseA.Id, _nurseB.Id], now);
        roster.SetEntry(_nurseA.Id, D(12, 7), "T", Actor(_head), now);
        roster.SetEntry(_nurseB.Id, D(12, 7), "B", Actor(_head), now);
        roster.SetEntry(_nurseB.Id, D(12, 9), "T", Actor(_head), now);
        roster.Submit(Actor(_head), now);
        roster.Approve(new AttendanceActor(Guid.NewGuid(), "Phòng KHTH (giả lập)"), now);
        _ctx.Store.DutyRosters.Add(roster);

        ActAs(_keeper);
        var check = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 7), T(16), T(21), _nurseA, _nurseB), None));
        Assert.Equal((false, 300), (check.IsLate, check.PlannedMinutes));
        Assert.Equal(new OvertimeRegularOverlapDto(D(12, 7), AttendanceHalf.Afternoon, T(13, 30), T(17)), check.RegularOverlap);
        var nurseA = check.People.Single(p => p.UserId == _nurseA.Id);
        Assert.Equal([new OvertimeExcess(OvertimeLimitKind.Day, 300, 4)], nurseA.Excesses);
        Assert.Equal([new OvertimeDutyDto(D(12, 7), "T", "Trực 24g/24g ngày thường")], nurseA.Duties);
        Assert.Equal(OvertimeApprovalLevel.Department, nurseA.Level);

        // Ô nghỉ bù không phải lịch trực; ngày khác không tính.
        Assert.Empty(check.People.Single(p => p.UserId == _nurseB.Id).Duties);

        // Ca qua đêm: tính cả lịch trực sáng hôm sau.
        var overnight = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 8), T(22), T(6), _nurseB), None));
        Assert.Equal([D(12, 9)], Assert.Single(overnight.People).Duties.Select(d => d.Date));
        Assert.Null(overnight.RegularOverlap);

        var created = await CreateAsync(Ask(_ward, D(12, 7), T(16), T(21), _nurseA, _nurseB));
        var warnings = created.Single(r => r.UserId == _nurseA.Id).Warnings!;
        Assert.Equal((1, 1, AttendanceHalf.Afternoon), (warnings.Excesses.Count, warnings.Duties.Count, warnings.RegularOverlap!.Half));
    }

    [Fact]
    public async Task Limits_add_up_pending_and_approved_requests_of_the_day_period_and_year_in_every_department()
    {
        ActAs(_hr);
        Ok(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(4, 12, 5, 8), None));
        Sheet(_surgery, 11, _nurseA);
        await CreateOneAsync(Ask(_surgery, D(11, 15), T(17), T(20), _nurseA), _surgeryHead);
        var approved = await CreateOneAsync(Ask(_ward, D(12, 1), T(17), T(20), _nurseA));
        await DecideAsync(_head, true, null, approved);
        var cancelled = await CreateOneAsync(Ask(_ward, D(12, 2), T(17), T(20), _nurseA));
        ActAs(_keeper);
        Ok(await Overtime.CancelAsync(cancelled.Id, None));
        var rejected = await CreateOneAsync(Ask(_ward, D(12, 4), T(17), T(20), _nurseA));
        await DecideAsync(_head, false, "Không cần (giả lập)", rejected);

        ActAs(_keeper);
        // 07/12: kỳ 3 + 3 = 6 giờ > 5; năm 3 + 3 + 3 = 9 giờ > 8 (đề nghị đã hủy, không duyệt không tính).
        var week = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _nurseB), None));
        Assert.Equal(
            [new OvertimeExcess(OvertimeLimitKind.Month, 360, 5), new OvertimeExcess(OvertimeLimitKind.Year, 540, 8)],
            week.People.Single(p => p.UserId == _nurseA.Id).Excesses);
        Assert.Empty(week.People.Single(p => p.UserId == _nurseB.Id).Excesses);

        // Cùng ngày 01/12: 2 + 3 = 5 giờ > 4; kỳ đúng 5 giờ, năm đúng 8 giờ chưa vượt.
        var sameDay = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 1), T(20), T(22), _nurseA), None));
        Assert.Equal([new OvertimeExcess(OvertimeLimitKind.Day, 300, 4)], Assert.Single(sameDay.People).Excesses);

        // Thứ Bảy: mức ngày nghỉ 12 giờ.
        var saturday = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 5), T(8), T(20), _nurseB), None));
        Assert.DoesNotContain(Assert.Single(saturday.People).Excesses, e => e.Kind == OvertimeLimitKind.Day);
        var longer = Ok(await Overtime.CheckAsync(Ask(_ward, D(12, 5), T(8), T(20, 1), _nurseB), None));
        Assert.Contains(new OvertimeExcess(OvertimeLimitKind.Day, 721, 12), Assert.Single(longer.People).Excesses);
    }

    // ----- Duyệt -----

    [Fact]
    public async Task Head_approves_department_staff_and_the_director_approves_the_head()
    {
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _head));
        var nurse = created.Single(r => r.UserId == _nurseA.Id);
        var head = created.Single(r => r.UserId == _head.Id);
        Assert.Equal(OvertimeApprovalLevel.Director, head.Level);

        ActAs(_head);
        var pending = Assert.Single(Ok(await Overtime.PendingAsync(None)));
        Assert.Equal((nurse.Id, true), (pending.Id, pending.CanDecide));
        Fails(await Overtime.DecideAsync(Decision(true, null, head), None), ErrorType.Forbidden, "overtime.director_only");

        var approved = Assert.Single(await DecideAsync(_head, true, null, nurse));
        Assert.Equal((OvertimeStatus.Approved, "truongkhoa.noi Demo", false, false), (approved.Status, approved.DecidedByName, approved.DecidedOverLimit, approved.CanDecide));
        Assert.NotNull(approved.DecidedAtUtc);
        Assert.Null(approved.DecisionNote);

        ActAs(_director);
        Assert.Equal([head.Id], Ok(await Overtime.PendingAsync(None)).Select(r => r.Id));
        Fails(await Overtime.DecideAsync(Decision(true, null, nurse), None), ErrorType.Forbidden, "overtime.head_only");
        Assert.Equal(OvertimeStatus.Approved, Assert.Single(await DecideAsync(_director, true, null, head)).Status);
        Assert.Empty(Ok(await Overtime.PendingAsync(None)));
    }

    [Fact]
    public async Task Other_departments_and_staff_cannot_decide()
    {
        var request = await CreateOneAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA));

        ActAs(_surgeryHead);
        Assert.Empty(Ok(await Overtime.PendingAsync(None)));
        Fails(await Overtime.DecideAsync(Decision(true, null, request), None), ErrorType.Forbidden, "overtime.head_only");
        ActAs(_nurseA);
        Fails(await Overtime.DecideAsync(Decision(true, null, request), None), ErrorType.Forbidden, "overtime.forbidden");
        Fails(await Overtime.PendingAsync(None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_keeper);
        Fails(await Overtime.DecideAsync(Decision(true, null, request), None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_hr);
        Fails(await Overtime.DecideAsync(Decision(true, null, request), None), ErrorType.Forbidden, "overtime.forbidden");
        Assert.Equal(OvertimeStatus.Pending, Assert.Single(_ctx.Store.OvertimeRequests).Status);
    }

    [Fact]
    public async Task Department_without_a_head_goes_to_the_director_and_nobody_approves_their_own_overtime()
    {
        var deputy = _ctx.AddUser("giamdoc.vattu", SystemRoles.AttendanceDirector, departmentId: _store.Id);
        var created = await CreateAsync(Ask(_store, D(12, 7), T(17), T(20), _storeClerk, deputy), _storeKeeper);
        Assert.All(created, r => Assert.Equal(OvertimeApprovalLevel.Director, r.Level));
        var clerk = created.Single(r => r.UserId == _storeClerk.Id);
        var own = created.Single(r => r.UserId == deputy.Id);

        ActAs(deputy);
        Assert.Equal([clerk.Id], Ok(await Overtime.PendingAsync(None)).Select(r => r.Id));
        var error = Fail(await Overtime.DecideAsync(Decision(true, null, own), None));
        Assert.Equal((ErrorType.Forbidden, "overtime.own", "Không tự duyệt được làm thêm giờ của mình."), (error.Type, error.Code, error.Message));

        // Duyệt cả lô có đề nghị của chính mình: không đề nghị nào được duyệt.
        Fails(await Overtime.DecideAsync(Decision(true, null, clerk, own), None), ErrorType.Forbidden, "overtime.own");
        Assert.All(_ctx.Store.OvertimeRequests, r => Assert.Equal(OvertimeStatus.Pending, r.Status));

        Assert.Equal(2, (await DecideAsync(_director, true, null, clerk, own)).Count);
    }

    [Fact]
    public async Task Rejecting_and_approving_over_the_limit_need_a_reason()
    {
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(16), T(21), _nurseA, _nurseB));

        ActAs(_head);
        var both = Fail(await Overtime.DecideAsync(Decision(true, " ", [.. created]), None));
        Assert.Equal(("note", "Có 2 đề nghị vượt mức cảnh báo làm thêm giờ: nhập lý do duyệt."), (Field(both), FieldMessage(both)));
        var one = Fail(await Overtime.DecideAsync(Decision(true, null, created[0]), None));
        Assert.Equal("Làm thêm giờ của dieuduong.a Demo vượt mức cảnh báo: nhập lý do duyệt.", FieldMessage(one));
        var noReason = Fail(await Overtime.DecideAsync(Decision(false, null, created[0]), None));
        Assert.Equal(("note", "Nhập lý do không duyệt."), (Field(noReason), FieldMessage(noReason)));
        Assert.All(_ctx.Store.OvertimeRequests, r => Assert.Equal(OvertimeStatus.Pending, r.Status));

        var approved = Assert.Single(await DecideAsync(_head, true, "  Mổ cấp cứu kéo dài (giả lập) ", created[0]));
        Assert.Equal((true, "Mổ cấp cứu kéo dài (giả lập)"), (approved.DecidedOverLimit, approved.DecisionNote));
        var rejected = Assert.Single(await DecideAsync(_head, false, "Không cần thiết (giả lập)", created[1]));
        Assert.Equal((OvertimeStatus.Rejected, "Không cần thiết (giả lập)", false), (rejected.Status, rejected.DecisionNote, rejected.CanCancel));
        Assert.Null(rejected.Count);
        Assert.Null(rejected.Warnings);

        ActAs(_head);
        Fails(await Overtime.DecideAsync(Decision(true, Reason, created[1]), None), ErrorType.BusinessRule, "overtime.decided");
        Fails(await Overtime.DecideAsync(new OvertimeDecisionRequest([Guid.NewGuid()], true, null), None), ErrorType.NotFound, "overtime.not_found");
        Assert.Equal("ids", Field(Fail(await Overtime.DecideAsync(new OvertimeDecisionRequest([], true, null), None))));
        Assert.Equal("ids", Field(Fail(await Overtime.DecideAsync(new OvertimeDecisionRequest(null, true, null), None))));
        Assert.Equal(
            "ids",
            Field(Fail(await Overtime.DecideAsync(new OvertimeDecisionRequest([.. Enumerable.Range(0, 301).Select(_ => Guid.NewGuid())], true, null), None))));
    }

    // ----- Khóa theo bảng chấm công, hủy -----

    [Fact]
    public async Task Sheet_sent_to_hr_locks_create_and_cancel_approved_sheet_locks_decisions_until_returned()
    {
        var first = await CreateOneAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA));
        var second = await CreateOneAsync(Ask(_ward, D(12, 8), T(17), T(20), _nurseA));
        var sheet = Sheet(_ward, 12, _keeper, _nurseA, _nurseB);
        var now = _ctx.Clock.UtcNow;
        sheet.Submit(Actor(_keeper), now);

        ActAs(_keeper);
        var locked = Fail(await Overtime.CreateAsync(Ask(_ward, D(12, 9), T(17), T(20), _nurseB), None));
        Assert.Equal((ErrorType.BusinessRule, "overtime.locked"), (locked.Type, locked.Code));
        Assert.Contains("Bảng chấm công kỳ 12/2026 của Khoa Nội (giả lập) đã gửi Phòng TCCB", locked.Message, StringComparison.Ordinal);
        Fails(await Overtime.CancelAsync(first.Id, None), ErrorType.BusinessRule, "overtime.locked");
        var list = Ok(await Overtime.ListAsync(_ward.Id, 2026, 12, None));
        Assert.Equal((AttendanceSheetStatus.Submitted, false), (list.SheetStatus, list.CanCreate));
        Assert.All(list.Requests, r => Assert.False(r.CanCancel));

        // Kỳ sau chưa khóa.
        await CreateOneAsync(Ask(_ward, D(12, 21), T(17), T(20), _nurseB));

        // Bảng đã gửi: vẫn duyệt được.
        Assert.Equal(OvertimeStatus.Approved, Assert.Single(await DecideAsync(_head, true, null, first)).Status);

        sheet.Approve(Actor(_hr), "{}", now);
        ActAs(_head);
        var approvedLock = Fail(await Overtime.DecideAsync(Decision(true, null, second), None));
        Assert.Equal("overtime.locked", approvedLock.Code);
        Assert.Contains("đã được Phòng TCCB duyệt", approvedLock.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Ok(await Overtime.PendingAsync(None)), r => r.Id == second.Id);

        // Phòng TCCB trả lại bảng: mở lại.
        sheet.Return(Actor(_hr), "Sửa công (giả lập)", now);
        Assert.Contains(Ok(await Overtime.PendingAsync(None)), r => r.Id == second.Id);
        Assert.Equal(OvertimeStatus.Approved, Assert.Single(await DecideAsync(_head, true, null, second)).Status);
        ActAs(_keeper);
        Assert.Equal(OvertimeStatus.Cancelled, Ok(await Overtime.CancelAsync(first.Id, None)).Status);
        Assert.True(Ok(await Overtime.ListAsync(_ward.Id, 2026, 12, None)).CanCreate);
    }

    [Fact]
    public async Task Keeper_or_creator_cancels_pending_or_approved_requests()
    {
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _nurseB));
        var nurseA = created[0];
        var nurseB = created[1];

        ActAs(_nurseA);
        Fails(await Overtime.CancelAsync(nurseA.Id, None), ErrorType.Forbidden, "overtime.cancel_forbidden");
        ActAs(_surgeon);
        Fails(await Overtime.CancelAsync(nurseA.Id, None), ErrorType.NotFound, "overtime.not_found");
        ActAs(_hr);
        Fails(await Overtime.CancelAsync(nurseA.Id, None), ErrorType.Forbidden, "overtime.cancel_forbidden");
        ActAs(_keeper);
        Fails(await Overtime.CancelAsync(Guid.NewGuid(), None), ErrorType.NotFound, "overtime.not_found");

        await DecideAsync(_head, true, null, nurseA);
        ActAs(_keeper);
        var cancelled = Ok(await Overtime.CancelAsync(nurseA.Id, None));
        Assert.Equal((OvertimeStatus.Cancelled, "chamcong.noi Demo", false), (cancelled.Status, cancelled.CancelledByName, cancelled.CanCancel));
        Assert.NotNull(cancelled.CancelledAtUtc);
        Assert.Null(cancelled.Count);
        Fails(await Overtime.CancelAsync(nurseA.Id, None), ErrorType.BusinessRule, "overtime.inactive");

        // Người lập (không còn là người chấm công của khoa) vẫn hủy được đề nghị mình lập.
        _ctx.CurrentUser.Permissions.Remove(Permissions.AttendanceDepartment);
        Assert.Equal(OvertimeStatus.Cancelled, Ok(await Overtime.CancelAsync(nurseB.Id, None)).Status);
    }

    // ----- Giờ được tính, làm thêm giờ của tôi -----

    [Fact]
    public async Task Counted_hours_are_the_window_cut_by_presence_rounded_down_and_split_by_day_kind_and_night()
    {
        await CreateOneAsync(Ask(_ward, D(11, 26), T(8), T(12), _nurseA));
        await CreateOneAsync(Ask(_ward, D(11, 28), T(20), T(2), _nurseA));
        await CreateOneAsync(Ask(_ward, D(12, 1), T(17), T(20), _nurseA));
        Punch(_nurseA, 11, 26, 7, 58);
        Punch(_nurseA, 11, 26, 12, 3);
        Punch(_nurseA, 11, 28, 19, 55);
        Punch(_nurseA, 11, 29, 2, 10);
        Punch(_nurseA, 12, 1, 7, 25);
        Punch(_nurseA, 12, 1, 19, 50);

        await CreateOneAsync(Ask(_ward, D(11, 29), T(17), T(17, 20), _nurseB));
        await CreateOneAsync(Ask(_ward, D(11, 30), T(17), T(20), _nurseB));
        await CreateOneAsync(Ask(_ward, D(12, 1), T(17), T(19), _nurseB));
        await CreateOneAsync(Ask(_ward, D(12, 2), T(17), T(19), _nurseB));
        await CreateOneAsync(Ask(_ward, D(12, 3), T(8), T(9, 30), _nurseB));
        Punch(_nurseB, 11, 29, 16, 0);
        Punch(_nurseB, 11, 29, 17, 14);
        Punch(_nurseB, 11, 30, 18, 0);
        Punch(_nurseB, 12, 1, 16, 0);
        Punch(_nurseB, 12, 1, 16, 30);
        Punch(_nurseB, 12, 2, 19, 30);
        Punch(_nurseB, 12, 2, 20, 0);
        Punch(_nurseB, 12, 3, 7, 50);
        Punch(_nurseB, 12, 3, 9, 40);

        ActAs(_nurseA);
        var mine = Ok(await Overtime.MineAsync(2026, 12, None));
        Assert.Equal(((Guid?)null, D(11, 21), D(12, 20), false), (mine.DepartmentId, mine.From, mine.To, mine.CanCreate));
        var a = mine.Requests.Select(r => r.Count!).ToList();
        Assert.Equal(new OvertimeCountDto(OvertimeCountState.Counted, Local(11, 26, 8, 0), Local(11, 26, 12, 0), new(0, 0, 0, 0, 240, 0, 240), true), a[0]);
        Assert.Equal(new OvertimeCountDto(OvertimeCountState.Counted, Local(11, 28, 20, 0), Local(11, 29, 2, 0), new(0, 0, 120, 240, 0, 0, 360), true), a[1]);
        Assert.Equal(new OvertimeCountDto(OvertimeCountState.Counted, Local(12, 1, 17, 0), Local(12, 1, 19, 45), new(165, 0, 0, 0, 0, 0, 165), true), a[2]);
        Assert.All(mine.Requests, r =>
        {
            Assert.Null(r.Warnings);
            Assert.Equal((false, false), (r.CanDecide, r.CanCancel));
        });

        ActAs(_nurseB);
        var b = Ok(await Overtime.MineAsync(2026, 12, None)).Requests.Select(r => (r.Count!.State, r.Count.Minutes.Total, r.Count.Final)).ToList();
        Assert.Equal(
            [
                (OvertimeCountState.UnderRounding, 0, true),
                (OvertimeCountState.SinglePunch, 0, true),
                (OvertimeCountState.NoPunchAfterStart, 0, true),
                (OvertimeCountState.ArrivedAfterEnd, 0, true),
                (OvertimeCountState.Counted, 90, false),
            ],
            b);

        // Kỳ khác: không có; tháng sai: báo lỗi.
        Assert.Empty(Ok(await Overtime.MineAsync(2026, 11, None)).Requests);
        Assert.Equal("month", Field(Fail(await Overtime.MineAsync(2026, 0, None))));
    }

    private static DateTime Local(int month, int day, int hour, int minute) => new(2026, month, day, hour, minute, 0);

    [Fact]
    public async Task Department_list_shows_every_status_of_the_period_with_hours_and_warnings_for_active_ones()
    {
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _nurseB));
        await CreateOneAsync(Ask(_ward, D(11, 20), T(17), T(20), _nurseA));
        await DecideAsync(_head, false, "Không cần (giả lập)", created[1]);

        ActAs(_keeper);
        var list = Ok(await Overtime.ListAsync(_ward.Id, 2026, 12, None));
        Assert.Equal(((Guid?)_ward.Id, WardName, D(11, 21), D(12, 20), true), (list.DepartmentId, list.DepartmentName, list.From, list.To, list.CanCreate));
        Assert.Null(list.SheetStatus);
        Assert.Equal([_nurseA.Id, _nurseB.Id], list.Requests.Select(r => r.UserId));
        Assert.NotNull(list.Requests[0].Count);
        Assert.NotNull(list.Requests[0].Warnings);
        Assert.Equal(OvertimeStatus.Rejected, list.Requests[1].Status);
        Assert.Null(list.Requests[1].Count);
        Assert.False(list.Requests[0].CanDecide);

        ActAs(_head);
        Assert.True(Ok(await Overtime.ListAsync(_ward.Id, 2026, 12, None)).Requests[0].CanDecide);

        ActAs(_hr);
        var hr = Ok(await Overtime.ListAsync(_ward.Id, 2026, 12, None));
        Assert.Equal((false, false, false), (hr.CanCreate, hr.Requests[0].CanDecide, hr.Requests[0].CanCancel));
        Fails(await Overtime.ListAsync(Guid.NewGuid(), 2026, 12, None), ErrorType.NotFound, "overtime.department.not_found");

        ActAs(_surgeryHead);
        Fails(await Overtime.ListAsync(_ward.Id, 2026, 12, None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_nurseA);
        Fails(await Overtime.ListAsync(_ward.Id, 2026, 12, None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_keeper);
        Assert.Equal("month", Field(Fail(await Overtime.ListAsync(_ward.Id, 2026, 13, None))));
    }

    // ----- Mức cảnh báo -----

    [Fact]
    public async Task Hr_sets_the_warning_limits_and_everyone_reads_them()
    {
        ActAs(_keeper);
        Assert.Equal(new OvertimeLimitsDto(4, 12, 40, 200), Ok(await Overtime.GetLimitsAsync(None)));
        Fails(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(6, 12, 50, 300), None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_director);
        Fails(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(6, 12, 50, 300), None), ErrorType.Forbidden, "overtime.forbidden");

        ActAs(_hr);
        Assert.Equal("workdayHours", Field(Fail(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(0, 12, 50, 300), None))));
        Assert.Equal("restDayHours", Field(Fail(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(6, 25, 50, 300), None))));
        Assert.Equal("monthHours", Field(Fail(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(6, 12, 745, 300), None))));
        Assert.Equal("yearHours", Field(Fail(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(6, 12, 50, 8785), None))));
        Assert.Equal(new OvertimeLimitsDto(6, 12, 50, 300), Ok(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(6, 12, 50, 300), None)));
        Ok(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(5, 10, 45, 250), None));

        ActAs(_nurseA);
        Assert.Equal(new OvertimeLimitsDto(5, 10, 45, 250), Ok(await Overtime.GetLimitsAsync(None)));
        Assert.Equal(new OvertimeLimitsDto(5, 10, 45, 250), Ok(await Overtime.OptionsAsync(None)).Limits);
        Assert.Equal(4, _ctx.Store.SystemSettings.Count(s => s.Key.StartsWith(AttendanceSettings.KeyPrefix + "Overtime", StringComparison.Ordinal)));
        Assert.Contains(_ctx.Store.SystemSettings, s => s.Key == AttendanceSettings.UpdatedByKey && s.Value == "tccb.chamcong");
    }

    // ----- Bảng tổng hợp -----

    /// <summary>
    /// Kỳ tháng 12/2026, mức mỗi kỳ 10 giờ. Điều dưỡng A có 3 đề nghị đã duyệt (cộng giờ dự kiến 13 giờ, vượt mức kỳ nên duyệt có lý
    /// do): ngày lễ 26/11 8:00–12:00 nghỉ bù (vào 7:58, ra 12:03: 4 giờ), thứ Bảy 28/11 20:00–2:00 (vào 19:55, ra 2:10 sáng Chủ nhật:
    /// 2 giờ ban ngày, 4 giờ ban đêm ngày nghỉ), thứ Ba 01/12 17:00–20:00 (vào 7:25, ra 19:50: 2 giờ 45). Điều dưỡng B: 01/12 đã duyệt
    /// nhưng không điểm danh, 02/12 chờ duyệt. Bác sĩ khoa Ngoại 01/12 17:00–21:00 (vào 16:50, ra 21:05: 4 giờ).
    /// </summary>
    private async Task SummaryScenarioAsync()
    {
        ActAs(_hr);
        Ok(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(4, 12, 10, 200), None));
        var holiday = await CreateOneAsync(Ask(_ward, D(11, 26), T(8), T(12), _nurseA) with { Compensation = OvertimeCompensation.Rest });
        var weekend = await CreateOneAsync(Ask(_ward, D(11, 28), T(20), T(2), _nurseA));
        var workday = await CreateOneAsync(Ask(_ward, D(12, 1), T(17), T(20), _nurseA));
        var nurseB = await CreateOneAsync(Ask(_ward, D(12, 1), T(17), T(19), _nurseB));
        await CreateOneAsync(Ask(_ward, D(12, 2), T(17), T(19), _nurseB));
        await DecideAsync(_head, true, Reason, holiday, weekend, workday, nurseB);
        var surgery = await CreateOneAsync(Ask(_surgery, D(12, 1), T(17), T(21), _surgeon), _surgeryHead);
        await DecideAsync(_surgeryHead, true, null, surgery);
        Punch(_nurseA, 11, 26, 7, 58);
        Punch(_nurseA, 11, 26, 12, 3);
        Punch(_nurseA, 11, 28, 19, 55);
        Punch(_nurseA, 11, 29, 2, 10);
        Punch(_nurseA, 12, 1, 7, 25);
        Punch(_nurseA, 12, 1, 19, 50);
        Punch(_surgeon, 12, 1, 16, 50);
        Punch(_surgeon, 12, 1, 21, 5);
    }

    [Fact]
    public async Task Department_summary_adds_up_counted_hours_of_approved_requests_by_person()
    {
        await SummaryScenarioAsync();

        ActAs(_keeper);
        var summary = Ok(await Overtime.SummaryAsync(_ward.Id, 2026, 12, None));
        Assert.Equal((WardName, D(11, 21), D(12, 20), 1), (summary.DepartmentName, summary.From, summary.To, summary.PendingCount));
        Assert.Equal(new OvertimeLimitsDto(4, 12, 10, 200), summary.Limits);
        Assert.Equal([_nurseA.Id, _nurseB.Id], summary.Rows.Select(r => r.UserId));
        var a = summary.Rows[0];
        Assert.Equal(new OvertimeMinutesDto(165, 0, 120, 240, 0, 0, 525), a.Pay);
        Assert.Equal((240, 765, 3, true, true, false), (a.RestMinutes, a.TotalMinutes, a.RequestCount, a.OverMonthLimit, a.HasOverLimitApproval, a.HasProvisional));
        var b = summary.Rows[1];
        Assert.Equal((0, 0, 0, 1, false, false), (b.Pay.Total, b.RestMinutes, b.TotalMinutes, b.RequestCount, b.OverMonthLimit, b.HasOverLimitApproval));
        Assert.Equal(new OvertimeMinutesDto(165, 0, 120, 240, 0, 0, 525), summary.PayTotal);
        Assert.Equal((240, 765), (summary.RestTotal, summary.Total));
        Assert.Equal([D(11, 26), D(11, 28), D(12, 1), D(12, 1)], summary.Details.Select(r => r.Date));
        Assert.Equal([_nurseA.Id, _nurseA.Id, _nurseA.Id, _nurseB.Id], summary.Details.Select(r => r.UserId));
        Assert.Equal(OvertimeCountState.NoPunch, summary.Details[3].Count!.State);
        Assert.All(summary.Details, r => Assert.Null(r.Warnings));

        ActAs(_head);
        Assert.Equal(2, Ok(await Overtime.SummaryAsync(_ward.Id, 2026, 12, None)).Rows.Count);
        Fails(await Overtime.SummaryAsync(null, 2026, 12, None), ErrorType.Forbidden, "overtime.forbidden");
        Fails(await Overtime.SummaryAsync(_surgery.Id, 2026, 12, None), ErrorType.Forbidden, "overtime.forbidden");
        ActAs(_nurseA);
        Fails(await Overtime.SummaryAsync(_ward.Id, 2026, 12, None), ErrorType.Forbidden, "overtime.forbidden");
    }

    [Fact]
    public async Task Hospital_summary_is_for_hr_and_the_director_ordered_by_department_then_name()
    {
        await SummaryScenarioAsync();

        ActAs(_hr);
        var all = Ok(await Overtime.SummaryAsync(null, 2026, 12, None));
        Assert.Equal([_surgeon.Id, _nurseA.Id, _nurseB.Id], all.Rows.Select(r => r.UserId));
        Assert.Equal([SurgeryName, WardName, WardName], all.Rows.Select(r => r.DepartmentName));
        Assert.Equal(new OvertimeMinutesDto(405, 0, 120, 240, 0, 0, 765), all.PayTotal);
        Assert.Equal((240, 1005, 1), (all.RestTotal, all.Total, all.PendingCount));
        Assert.Null(all.DepartmentName);
        Assert.Null(all.SheetStatus);

        ActAs(_director);
        Assert.Equal(3, Ok(await Overtime.SummaryAsync(null, 2026, 12, None)).Rows.Count);
        Assert.Single(Ok(await Overtime.SummaryAsync(_surgery.Id, 2026, 12, None)).Rows);
        Assert.Equal("month", Field(Fail(await Overtime.SummaryAsync(null, 1999, 12, None))));
        Fails(await Overtime.SummaryAsync(Guid.NewGuid(), 2026, 12, None), ErrorType.NotFound, "overtime.department.not_found");
    }

    [Fact]
    public async Task Month_flag_counts_counted_hours_of_the_person_in_every_department()
    {
        ActAs(_hr);
        Ok(await Overtime.UpdateLimitsAsync(new OvertimeLimitsDto(12, 12, 5, 200), None));
        Sheet(_ward, 12, _surgeon);
        var ward = await CreateOneAsync(Ask(_ward, D(12, 1), T(8), T(11), _surgeon));
        var surgery = await CreateOneAsync(Ask(_surgery, D(12, 2), T(8), T(11), _surgeon), _surgeryHead);
        await DecideAsync(_head, true, "Hỗ trợ khoa Nội (giả lập)", ward);
        await DecideAsync(_surgeryHead, true, "Mổ phiên (giả lập)", surgery);
        Punch(_surgeon, 12, 1, 7, 30);
        Punch(_surgeon, 12, 1, 11, 30);
        Punch(_surgeon, 12, 2, 7, 30);
        Punch(_surgeon, 12, 2, 11, 30);

        // Khoa Nội chỉ thấy 3 giờ của khoa mình nhưng cả kỳ người này làm 6 giờ (khoa Ngoại 3 giờ) > 5 giờ.
        ActAs(_keeper);
        var row = Assert.Single(Ok(await Overtime.SummaryAsync(_ward.Id, 2026, 12, None)).Rows);
        Assert.Equal((180, 1, true, true), (row.TotalMinutes, row.RequestCount, row.OverMonthLimit, row.HasOverLimitApproval));
    }

    [Fact]
    public async Task Excel_of_a_department_uses_the_printed_layout_with_hours_as_numbers_and_signature_places()
    {
        await SummaryScenarioAsync();

        ActAs(_keeper);
        var file = Ok(await Overtime.ExportAsync(_ward.Id, 2026, 12, "xlsx", false, None));
        Assert.Equal(("lam-them-gio-2026-12.xlsx", "application/x-test"), (file.FileName, file.ContentType));
        Assert.Equal("PK-overtime"u8.ToArray(), file.Content);
        var doc = _ctx.OvertimeWorkbook.Last;
        Assert.Equal(("BẢNG TỔNG HỢP LÀM THÊM GIỜ", $"{WardName} · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)"), (doc.Title, doc.Subtitle));
        Assert.Equal("Chưa chốt: còn 1 đề nghị chờ duyệt (chưa có trong bảng).", doc.StatusText);
        Assert.Equal(2, doc.Rows.Count);
        Assert.Equal(("1", "dieuduong.a Demo", "Vượt 10 giờ/kỳ; Duyệt vượt mức"), (doc.Rows[0].Number, doc.Rows[0].FullName, doc.Rows[0].Note));
        Assert.Equal<decimal?>([2.75m, null, 2m, 4m, null, null, 8.75m, 4m, 12.75m], doc.Rows[0].Hours);
        Assert.Equal(("2", "dieuduong.b Demo"), (doc.Rows[1].Number, doc.Rows[1].FullName));
        Assert.Equal<decimal?>([null, null, null, null, null, null, null, null, 0m], doc.Rows[1].Hours);
        Assert.Equal(("", "Cộng"), (doc.Totals.Number, doc.Totals.FullName));
        Assert.Equal<decimal?>([2.75m, null, 2m, 4m, null, null, 8.75m, 4m, 12.75m], doc.Totals.Hours);
        Assert.Equal(["NGƯỜI LẬP", "TRƯỞNG KHOA/PHÒNG", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"], doc.Signers);
        Assert.Equal("In lúc 10:00 03/12/2026 · chamcong.noi Demo", doc.PrintedText);
        Assert.Empty(_ctx.OvertimePdf.Documents);
        Assert.Null(_ctx.XlsxWriter.SheetName);
    }

    [Fact]
    public async Task Excel_hospital_wide_is_a_data_table_with_a_department_column_and_a_total_row()
    {
        await SummaryScenarioAsync();

        ActAs(_hr);
        var all = Ok(await Overtime.ExportAsync(null, 2026, 12, "XLSX", false, None));
        Assert.Equal("lam-them-gio-toan-vien-2026-12.xlsx", all.FileName);
        Assert.Empty(_ctx.OvertimeWorkbook.Documents);
        var writer = _ctx.XlsxWriter;
        Assert.Equal("Tổng hợp làm thêm giờ", writer.SheetName);
        Assert.Equal(
            [
                "STT", "Họ và tên", "Chức danh", "Khoa/phòng",
                "Ngày thường – ban ngày", "Ngày thường – ban đêm", "Ngày nghỉ hằng tuần – ban ngày", "Ngày nghỉ hằng tuần – ban đêm",
                "Ngày lễ, Tết – ban ngày", "Ngày lễ, Tết – ban đêm", "Cộng thanh toán", "Nghỉ bù", "Tổng cộng", "Số đề nghị", "Ghi chú",
            ],
            writer.Headers);
        Assert.Equal(4, writer.Rows.Count);
        Assert.Equal<object?>([1, "bacsi.ngoai Demo", null, SurgeryName, 4m, 0m, 0m, 0m, 0m, 0m, 4m, 0m, 4m, 1, null], writer.Rows[0]);
        Assert.Equal<object?>(
            [2, "dieuduong.a Demo", null, WardName, 2.75m, 0m, 2m, 4m, 0m, 0m, 8.75m, 4m, 12.75m, 3, "Vượt 10 giờ/kỳ; Duyệt vượt mức"], writer.Rows[1]);
        Assert.Equal<object?>([3, "dieuduong.b Demo", null, WardName, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 1, null], writer.Rows[2]);
        Assert.Equal<object?>([null, "Cộng", null, null, 6.75m, 0m, 2m, 4m, 0m, 0m, 12.75m, 4m, 16.75m, 5, null], writer.Rows[3]);
        Assert.Contains(new KeyValuePair<string, string>("Khoa/phòng", "Toàn viện"), writer.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Kỳ chấm công", "Tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)"), writer.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Bảng chấm công của kỳ", "Xem từng khoa/phòng"), writer.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Người xuất", "In lúc 10:00 03/12/2026 · tccb.chamcong Demo"), writer.Properties);
    }

    [Fact]
    public async Task Excel_detail_lists_each_approved_request_with_its_counted_hours()
    {
        await SummaryScenarioAsync();

        ActAs(_head);
        var file = Ok(await Overtime.ExportAsync(_ward.Id, 2026, 12, "xlsx", true, None));
        Assert.Equal("lam-them-gio-chi-tiet-2026-12.xlsx", file.FileName);
        var writer = _ctx.XlsxWriter;
        Assert.Equal("Chi tiết làm thêm giờ", writer.SheetName);
        Assert.Equal(4, writer.Rows.Count);
        Assert.Equal<object?>(
            [D(11, 26), "dieuduong.a Demo", null, "08:00–12:00", Work, "Nghỉ bù", "Có", "08:00–12:00", 0m, 0m, 0m, 0m, 4m, 0m, 4m, "truongkhoa.noi Demo", Reason],
            writer.Rows[0]);
        Assert.Equal<object?>(
            [D(11, 28), "dieuduong.a Demo", null, "20:00–02:00", Work, "Thanh toán", "Có", "20:00–02:00", 0m, 0m, 2m, 4m, 0m, 0m, 6m, "truongkhoa.noi Demo", Reason],
            writer.Rows[1]);
        Assert.Equal("Không có điểm danh", writer.Cell(3, "Giờ được tính (theo điểm danh)"));
        Assert.Equal(0m, writer.Cell(3, "Tổng cộng"));
    }

    [Fact]
    public async Task Pdf_summary_is_one_department_with_hours_like_2_75_and_signature_places()
    {
        await SummaryScenarioAsync();

        ActAs(_head);
        var file = Ok(await Overtime.ExportAsync(_ward.Id, 2026, 12, "PDF", false, None));
        Assert.Equal(("application/pdf", "lam-them-gio-2026-12.pdf"), (file.ContentType, file.FileName));
        var doc = _ctx.OvertimePdf.Last;
        Assert.Equal("BẢNG TỔNG HỢP LÀM THÊM GIỜ", doc.Title);
        Assert.Equal($"{WardName} · Kỳ chấm công tháng 12/2026 (từ 21/11/2026 đến 20/12/2026)", doc.Subtitle);
        Assert.Equal("Chưa chốt: còn 1 đề nghị chờ duyệt (chưa có trong bảng).", doc.StatusText);
        Assert.Equal(("1", "dieuduong.a Demo", "Vượt 10 giờ/kỳ; Duyệt vượt mức"), (doc.Rows[0].Number, doc.Rows[0].FullName, doc.Rows[0].Note));
        Assert.Equal<decimal?>([2.75m, null, 2m, 4m, null, null, 8.75m, 4m, 12.75m], doc.Rows[0].Hours);
        Assert.Equal<decimal?>([null, null, null, null, null, null, null, null, 0m], doc.Rows[1].Hours);
        Assert.Equal(("", "Cộng"), (doc.Totals.Number, doc.Totals.FullName));
        Assert.Equal<decimal?>([2.75m, null, 2m, 4m, null, null, 8.75m, 4m, 12.75m], doc.Totals.Hours);
        Assert.Equal(["NGƯỜI LẬP", "TRƯỞNG KHOA/PHÒNG", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"], doc.Signers);
        Assert.Equal(3, doc.Notes.Count);
        Assert.Contains("10 giờ mỗi kỳ chấm công", doc.Notes[1], StringComparison.Ordinal);
        Assert.Equal("In lúc 10:00 03/12/2026 · truongkhoa.noi Demo", doc.PrintedText);

        Assert.Equal("departmentId", Field(Fail(await Overtime.ExportAsync(null, 2026, 12, "pdf", false, None))));
        Assert.Equal("detail", Field(Fail(await Overtime.ExportAsync(_ward.Id, 2026, 12, "pdf", true, None))));
        Assert.Equal("format", Field(Fail(await Overtime.ExportAsync(_ward.Id, 2026, 12, "csv", false, None))));
        Assert.Equal("format", Field(Fail(await Overtime.ExportAsync(_ward.Id, 2026, 12, null, false, None))));
        Fails(await Overtime.ExportAsync(_surgery.Id, 2026, 12, "pdf", false, None), ErrorType.Forbidden, "overtime.forbidden");
        Assert.Single(_ctx.OvertimePdf.Documents);
    }

    [Fact]
    public async Task Hours_still_receiving_punches_are_provisional_until_the_punch_range_ends()
    {
        var today = await CreateOneAsync(Ask(_ward, D(12, 3), T(8), T(9, 30), _nurseB));
        await DecideAsync(_head, true, null, today);
        Punch(_nurseB, 12, 3, 7, 50);
        Punch(_nurseB, 12, 3, 9, 40);

        ActAs(_head);
        Ok(await Overtime.ExportAsync(_ward.Id, 2026, 12, "pdf", false, None));
        var doc = _ctx.OvertimePdf.Last;
        Assert.Equal("Chưa chốt: có giờ tạm tính (khoảng làm thêm chưa kết thúc).", doc.StatusText);
        Assert.Equal(("Tạm tính", (decimal?)1.5m), (Assert.Single(doc.Rows).Note, doc.Rows[0].Hours[0]));
        Ok(await Overtime.ExportAsync(_ward.Id, 2026, 12, "xlsx", true, None));
        Assert.Equal("08:00–09:30 (tạm tính)", _ctx.XlsxWriter.Cell(0, "Giờ được tính (theo điểm danh)"));

        SetLocal(12, 4, 0, 0);
        Ok(await Overtime.ExportAsync(_ward.Id, 2026, 12, "pdf", false, None));
        Assert.Null(_ctx.OvertimePdf.Last.StatusText);
        Assert.Null(Assert.Single(_ctx.OvertimePdf.Last.Rows).Note);
    }

    // ----- Thông báo đẩy (quyết định 98) -----

    [Fact]
    public async Task Push_new_requests_go_to_the_ward_head_or_the_directors_and_results_to_each_person()
    {
        _ctx.DrainPushQueue();
        var created = await CreateAsync(Ask(_ward, D(12, 7), T(17), T(20), _nurseA, _nurseB, _head));

        var sent = _ctx.DrainPushQueue();
        Assert.Equal(2, sent.Count);
        var toHead = sent.Single(d => d.UserIds.Contains(_head.Id));
        Assert.Equal([_head.Id], toHead.UserIds);
        Assert.Equal((Domain.Notifications.PushTopics.Personnel, "Làm thêm giờ chờ duyệt"), (toHead.Payload.Topic, toHead.Payload.Title));
        Assert.Equal($"{WardName}: 2 người làm thêm giờ ngày 07/12/2026.", toHead.Payload.Body);
        Assert.Equal("/cham-cong/lam-them-gio", toHead.Payload.Url);
        var toDirector = sent.Single(d => !d.UserIds.Contains(_head.Id));
        Assert.Equal([_director.Id], toDirector.UserIds);
        Assert.Contains("truongkhoa.noi", toDirector.Payload.Body, StringComparison.Ordinal);

        await DecideAsync(_head, false, "Không cần làm thêm (giả lập)", created[0], created[1]);
        var results = _ctx.DrainPushQueue();
        Assert.Equal(new[] { _nurseA.Id, _nurseB.Id }.Order(), results.SelectMany(d => d.UserIds).Order());
        Assert.All(results, d => Assert.Equal("Làm thêm giờ không được duyệt", d.Payload.Title));
    }
}
