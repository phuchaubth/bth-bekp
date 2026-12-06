using Consent.Application.Attendance;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Attendance;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Thu nhập tăng thêm (quyết định 81e): Phòng TCCB lập bảng tháng khi mọi khoa/phòng đã có bảng chấm công được duyệt (mỗi người một dòng,
/// nhóm, trang TH1/TH2, STT đánh lại theo nhóm, dòng tổng hợp), sửa có lý do, lập lại giữ chỗ sửa tay, chốt (chặn khi bảng chấm công bị trả
/// lại hoặc duyệt lại sau khi lập), mở chốt có lý do; nhóm; phần thu nhập tăng thêm của hồ sơ; nhập Mã TCKT từ Excel; Ban Giám đốc chỉ
/// xem. Dữ liệu giả lập.
/// </summary>
public sealed class BonusServiceTests
{
    private static readonly BonusBuildRequest December = new(2026, 12);
    private static readonly string FakeFile = Convert.ToBase64String("PK-tntt"u8.ToArray());

    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _lab;
    private readonly User _hr;
    private readonly User _director;
    private readonly User _wardKeeper;
    private readonly User _nurse;
    private readonly User _doctor;
    private readonly User _labKeeper;
    private readonly User _labTech;
    private readonly User _screen;

    public BonusServiceTests()
    {
        // Thứ Năm 03/12/2026, 09:00 giờ Việt Nam: kỳ tháng 12/2026 là 21/11–20/12 (20 ngày làm việc).
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 3, 2, 0, 0, TimeSpan.Zero);
        _ward = _ctx.AddDepartment("NOI", "Khoa Nội (giả lập)");
        _lab = _ctx.AddDepartment("XN", "Khoa Xét nghiệm (giả lập)");
        _hr = _ctx.AddUser("tccb.tntt", SystemRoles.AttendanceHr);
        _director = _ctx.AddUser("giamdoc.tntt", SystemRoles.AttendanceDirector);
        _wardKeeper = _ctx.AddUser("chamcong.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        _nurse = _ctx.AddUser("dieuduong.noi", SystemRoles.Nurse, departmentId: _ward.Id);
        _doctor = _ctx.AddUser("bacsi.hopdong", SystemRoles.Doctor, departmentId: _ward.Id);
        _labKeeper = _ctx.AddUser("chamcong.xn", SystemRoles.AttendanceKeeper, departmentId: _lab.Id);
        _labTech = _ctx.AddUser("kythuat.xn", SystemRoles.Nurse, departmentId: _lab.Id);
        _screen = _ctx.AddUser("manhinh.noi", SystemRoles.CriticalDisplay, departmentId: _ward.Id);
        _ctx.Store.AttendanceSymbols.AddRange(AttendanceSymbol.CreateDefaults(_ctx.Clock.UtcNow));
    }

    private static CancellationToken None => CancellationToken.None;

    private AttendanceService Attendance => _ctx.CreateAttendanceService();

    private BonusService Bonus => _ctx.CreateBonusService();

    private static DateOnly D(int month, int day) => new(2026, month, day);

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

    private static BonusRowDto Row(BonusSheetDto sheet, User user) =>
        sheet.Pages.SelectMany(p => p.Groups).SelectMany(g => g.Rows).Single(r => r.UserId == user.Id);

    /// <summary>Ghi cả hai buổi của các ngày.</summary>
    private static AttendanceMarkRequest[] Marks(User user, string code, params IEnumerable<DateOnly> dates) =>
    [
        .. dates.SelectMany(d => new[]
        {
            new AttendanceMarkRequest(user.Id, d, AttendanceHalf.Morning, code),
            new AttendanceMarkRequest(user.Id, d, AttendanceHalf.Afternoon, code),
        }),
    ];

    /// <summary>Người chấm công lập bảng tháng 12 của khoa, ghi ô, gửi Phòng TCCB.</summary>
    private async Task<AttendanceSheetDto> SubmitSheetAsync(Department department, User keeper, params AttendanceMarkRequest[] marks)
    {
        ActAs(keeper);
        var sheet = Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(department.Id, 2026, 12), None));
        if (marks.Length > 0)
        {
            sheet = Ok(await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(marks), None));
        }

        return Ok(await Attendance.SubmitAsync(sheet.Id, None));
    }

    private async Task ApproveAsync(Guid sheetId)
    {
        ActAs(_hr);
        Ok(await Attendance.ApproveAsync(sheetId, None));
    }

    /// <summary>Bảng chấm công tháng 12 của hai khoa đã duyệt: điều dưỡng nghỉ không lương 01–02/12, kỹ thuật viên nghỉ thai sản cả kỳ.</summary>
    private async Task ApproveStandardSheetsAsync()
    {
        await ApproveAsync((await SubmitSheetAsync(_ward, _wardKeeper, Marks(_nurse, "NKL", D(12, 1), D(12, 2)))).Id);
        await ApproveAsync((await SubmitSheetAsync(_lab, _labKeeper, Marks(_labTech, "TS", AttendanceCalendar.Days(D(11, 21), D(12, 20))))).Id);
    }

    private async Task<(BonusGroupDto Clinical, BonusGroupDto Contract, BonusGroupDto Paraclinical)> CreateGroupsAsync()
    {
        ActAs(_hr);
        var clinical = Ok(await Bonus.CreateGroupAsync(new("Khối lâm sàng (giả lập)", BonusPage.Th1, 10, [_ward.Id]), None));
        var contract = Ok(await Bonus.CreateGroupAsync(new("Nhân viên hợp đồng (giả lập)", BonusPage.Th1, 20, []), None));
        var paraclinical = Ok(await Bonus.CreateGroupAsync(new("Khối cận lâm sàng (giả lập)", BonusPage.Th2, 10, [_lab.Id]), None));
        return (clinical, contract, paraclinical);
    }

    private EmployeeProfile Profile(User user, string? employeeCode = null, DateOnly? hired = null)
    {
        var profile = EmployeeProfile.Create(user.Id, _ctx.Clock.UtcNow);
        profile.Update(employeeCode, null, null, hired, 12, LeaveTrack.Staff, D(12, 3), _ctx.Clock.UtcNow);
        _ctx.Store.EmployeeProfiles.Add(profile);
        return profile;
    }

    // ----- Quyền -----

    [Fact]
    public async Task Options_HrManages_DirectorViews_OthersForbidden()
    {
        ActAs(_hr);
        Assert.Equal(new BonusOptionsDto(2026, 12, 21, true), Ok(await Bonus.OptionsAsync(None)));
        ActAs(_director);
        Assert.Equal(new BonusOptionsDto(2026, 12, 21, false), Ok(await Bonus.OptionsAsync(None)));

        foreach (var user in new[] { _nurse, _wardKeeper })
        {
            ActAs(user);
            Fails(await Bonus.OptionsAsync(None), ErrorType.Forbidden, "bonus.forbidden");
            Fails(await Bonus.MonthAsync(2026, 12, None), ErrorType.Forbidden, "bonus.forbidden");
            Fails(await Bonus.ListGroupsAsync(None), ErrorType.Forbidden, "bonus.forbidden");
            Fails(await Bonus.ListStaffAsync(None), ErrorType.Forbidden, "bonus.forbidden");
            Fails(await Bonus.BuildAsync(December, None), ErrorType.Forbidden, "bonus.manage_only");
        }
    }

    [Fact]
    public async Task Director_ViewsMonthGroupsStaff_CannotChangeAnything()
    {
        var (clinical, _, _) = await CreateGroupsAsync();
        await ApproveStandardSheetsAsync();
        ActAs(_hr);
        var row = Row(Ok(await Bonus.BuildAsync(December, None)).Sheet!, _nurse);

        ActAs(_director);
        Assert.NotNull(Ok(await Bonus.MonthAsync(2026, 12, None)).Sheet);
        Assert.Equal(3, Ok(await Bonus.ListGroupsAsync(None)).Count);
        Assert.Contains(Ok(await Bonus.ListStaffAsync(None)), s => s.UserId == _nurse.Id);
        Fails(await Bonus.BuildAsync(December, None), ErrorType.Forbidden, "bonus.manage_only");
        Fails(await Bonus.UpdateRowAsync(2026, 12, row.Id, new(1m, null, 2m, null, null), None), ErrorType.Forbidden, "bonus.manage_only");
        Fails(await Bonus.LockAsync(2026, 12, None), ErrorType.Forbidden, "bonus.manage_only");
        Fails(await Bonus.UnlockAsync(2026, 12, new("Lý do (giả lập)"), None), ErrorType.Forbidden, "bonus.manage_only");
        Fails(await Bonus.CreateGroupAsync(new("Nhóm (giả lập)", BonusPage.Th1, 1, []), None), ErrorType.Forbidden, "bonus.manage_only");
        Fails(await Bonus.UpdateGroupAsync(clinical.Id, new("Nhóm (giả lập)", BonusPage.Th1, 1, []), None), ErrorType.Forbidden, "bonus.manage_only");
        Assert.Equal("bonus.manage_only", (await Bonus.DeleteGroupAsync(clinical.Id, None)).Error!.Code);
        Fails(await Bonus.UpdateStaffAsync(_nurse.Id, new(null, 1m, null, null), None), ErrorType.Forbidden, "bonus.manage_only");
        Fails(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", FakeFile, true), None), ErrorType.Forbidden, "bonus.manage_only");
        Assert.Equal(BonusSheetStatus.Draft, Assert.Single(_ctx.Store.BonusSheets).Status);
        Assert.Equal(3, _ctx.Store.BonusGroups.Count);
    }

    // ----- Tình trạng bảng chấm công -----

    [Fact]
    public async Task Month_ListsDepartmentsWithoutApprovedTimesheet_SkipsEmptyAndClosedDepartments()
    {
        _ctx.AddDepartment("KHO", "Kho (giả lập)");
        var closed = _ctx.AddDepartment("CU", "Khoa cũ (giả lập)", active: false);
        _ctx.AddUser("nhanvien.khoacu", SystemRoles.Nurse, departmentId: closed.Id);
        await SubmitSheetAsync(_lab, _labKeeper);

        ActAs(_director);
        var month = Ok(await Bonus.MonthAsync(2026, 12, None));

        Assert.Equal((D(11, 21), D(12, 20), false), (month.FromDate, month.ToDate, month.CanManage));
        Assert.Null(month.Sheet);
        Assert.Empty(month.Changed);
        Assert.Equal(
            [("Khoa Nội (giả lập)", (AttendanceSheetStatus?)null), ("Khoa Xét nghiệm (giả lập)", AttendanceSheetStatus.Submitted)],
            month.Pending.Select(p => (p.DepartmentName, p.Status)));
        Assert.Equal("month", Field(Fail(await Bonus.MonthAsync(2026, 13, None))));
    }

    [Fact]
    public async Task Build_DepartmentsWithoutApprovedTimesheet_Blocked_NamesThem()
    {
        await ApproveAsync((await SubmitSheetAsync(_ward, _wardKeeper)).Id);

        ActAs(_hr);
        var error = Fail(await Bonus.BuildAsync(December, None));

        Assert.Equal((ErrorType.BusinessRule, "bonus.pending"), (error.Type, error.Code));
        Assert.Equal(
            "Chưa lập được: còn 1 khoa/phòng chưa có bảng chấm công được Phòng TCCB duyệt (Khoa Xét nghiệm (giả lập)). "
            + "Duyệt đủ bảng chấm công của các khoa/phòng này rồi làm lại.",
            error.Message);
        Assert.Empty(_ctx.Store.BonusSheets);
    }

    [Fact]
    public async Task Build_NobodyNeedsTimesheet_Empty_InvalidMonth()
    {
        _ward.Update("NOI", "Khoa Nội (giả lập)", isActive: false);
        _lab.Update("XN", "Khoa Xét nghiệm (giả lập)", isActive: false);
        ActAs(_hr);

        Fails(await Bonus.BuildAsync(December, None), ErrorType.BusinessRule, "bonus.empty");
        Assert.Equal("month", Field(Fail(await Bonus.BuildAsync(new BonusBuildRequest(2026, 0), None))));
        Assert.Empty(_ctx.Store.BonusSheets);
    }

    // ----- Lập bảng -----

    [Fact]
    public async Task Build_OneRowPerPerson_GroupsByPage_NumbersRestartPerGroup_Summaries()
    {
        var (clinical, contract, paraclinical) = await CreateGroupsAsync();
        Profile(_nurse, "NV-002");
        Profile(_doctor, "NV-003").UpdateBonus("TC-003", 0.7m, null, contract.Id, D(12, 3), _ctx.Clock.UtcNow);
        await ApproveStandardSheetsAsync();

        ActAs(_hr);
        var month = Ok(await Bonus.BuildAsync(December, None));

        Assert.Empty(month.Pending);
        Assert.Empty(month.Changed);
        var sheet = month.Sheet!;
        Assert.Equal((BonusSheetStatus.Draft, D(11, 21), D(12, 20)), (sheet.Status, sheet.FromDate, sheet.ToDate));
        Assert.Equal(("tccb.tntt Demo", _ctx.Clock.UtcNow), (sheet.BuiltByName, sheet.BuiltAtUtc));
        Assert.Equal([BonusPage.Th1, BonusPage.Th2], sheet.Pages.Select(p => p.Page));

        // TH1: khối lâm sàng (theo khoa Nội) rồi nhân viên hợp đồng (nhóm riêng của bác sĩ); STT đánh lại từ 1 ở mỗi nhóm.
        var th1 = sheet.Pages[0];
        Assert.Equal(
            [(clinical.Id, "Khối lâm sàng (giả lập)"), (contract.Id, "Nhân viên hợp đồng (giả lập)")],
            th1.Groups.Select(g => (g.GroupId!.Value, g.GroupName)));
        Assert.Equal([(1, _wardKeeper.Id), (2, _nurse.Id)], th1.Groups[0].Rows.Select(r => (r.Number, r.UserId)));
        var nurse = th1.Groups[0].Rows[1];
        Assert.Equal((1m, 2m, "Nghỉ không hưởng lương 2 ngày", false), (nurse.Rate, nurse.ExcludedDays, nurse.Note, nurse.FullPeriod));
        Assert.Equal(("Khoa Nội (giả lập)", "NV-002", (string?)null), (nurse.DepartmentName, nurse.EmployeeCode, nurse.FinanceCode));
        var doctor = Assert.Single(th1.Groups[1].Rows);
        Assert.Equal((1, _doctor.Id, 0.7m, 0m, "TC-003"), (doctor.Number, doctor.UserId, doctor.Rate, doctor.ExcludedDays, doctor.FinanceCode));
        Assert.Equal((3, 1, 2m, 0, 0), (th1.Summary.People, th1.Summary.PeopleWithExcludedDays, th1.Summary.ExcludedDays, th1.Summary.Hired, th1.Summary.Left));
        Assert.Equal([new BonusRateCountDto(1m, 2), new BonusRateCountDto(0.7m, 1)], th1.Summary.Rates);

        // TH2: khối cận lâm sàng; thai sản cả kỳ hưởng 50%, không trừ ngày. Tài khoản màn hình không có dòng.
        var th2 = sheet.Pages[1];
        var block = Assert.Single(th2.Groups);
        Assert.Equal(paraclinical.Id, block.GroupId);
        Assert.Equal([(1, _labKeeper.Id), (2, _labTech.Id)], block.Rows.Select(r => (r.Number, r.UserId)));
        var tech = block.Rows[1];
        Assert.Equal((0.5m, 0m, true, "Nghỉ thai sản hưởng BHXH cả kỳ"), (tech.Rate, tech.ExcludedDays, tech.FullPeriod, tech.Note));
        Assert.Equal((2, 0, 0m), (th2.Summary.People, th2.Summary.PeopleWithExcludedDays, th2.Summary.ExcludedDays));
        Assert.Equal([new BonusRateCountDto(1m, 1), new BonusRateCountDto(0.5m, 1)], th2.Summary.Rates);
        Assert.DoesNotContain(sheet.Pages.SelectMany(p => p.Groups).SelectMany(g => g.Rows), r => r.UserId == _screen.Id);
    }

    [Fact]
    public async Task Build_GroupFallbacks_NewHire_Leaver_FormerStaffNotListed()
    {
        ActAs(_hr);
        var clinical = Ok(await Bonus.CreateGroupAsync(new("Khối lâm sàng (giả lập)", BonusPage.Th1, 10, [_ward.Id]), None));
        var paused = Ok(await Bonus.CreateGroupAsync(new("Nhóm tạm ngưng (giả lập)", BonusPage.Th2, 5, []), None));
        Ok(await Bonus.UpdateGroupAsync(paused.Id, new("Nhóm tạm ngưng (giả lập)", BonusPage.Th2, 5, [], IsActive: false), None));
        var now = _ctx.Clock.UtcNow;
        Profile(_doctor).UpdateBonus(null, 1m, null, paused.Id, D(12, 3), now);
        Profile(_nurse, hired: D(12, 1));
        Profile(_wardKeeper).UpdateBonus(null, 1m, D(12, 14), null, D(12, 3), now);
        Profile(_labKeeper).UpdateBonus(null, 1m, D(11, 21), null, D(12, 3), now);
        await ApproveStandardSheetsAsync();

        ActAs(_hr);
        var sheet = Ok(await Bonus.BuildAsync(December, None)).Sheet!;

        // Nhóm riêng đã ngưng dùng: theo nhóm của khoa. Khoa Xét nghiệm chưa thuộc nhóm nào: "Chưa xếp nhóm" cuối trang TH1.
        var th1 = sheet.Pages[0];
        Assert.Equal(
            [(clinical.Id, "Khối lâm sàng (giả lập)"), ((Guid?)null, BonusService.UngroupedName)],
            th1.Groups.Select(g => (g.GroupId, g.GroupName)));
        Assert.Equal([_doctor.Id, _wardKeeper.Id, _nurse.Id], th1.Groups[0].Rows.Select(r => r.UserId));
        Assert.Equal([_labTech.Id], th1.Groups[1].Rows.Select(r => r.UserId));
        Assert.Empty(sheet.Pages[1].Groups);
        Assert.Equal(0, sheet.Pages[1].Summary.People);

        // Vào làm 01/12: 6 ngày làm việc trước đó cộng 2 ngày nghỉ không lương.
        var nurse = th1.Groups[0].Rows[2];
        Assert.Equal((8m, D(12, 1)), (nurse.ExcludedDays, nurse.HiredOn!.Value));
        Assert.Equal("Nghỉ không hưởng lương 2 ngày; Mới vào làm từ 01/12/2026", nurse.Note);

        // Nghỉ việc từ 14/12: 5 ngày làm việc đến hết kỳ không tính.
        var keeper = th1.Groups[0].Rows[1];
        Assert.Equal((5m, D(12, 14), "Nghỉ việc từ 14/12/2026"), (keeper.ExcludedDays, keeper.LeftOn!.Value, keeper.Note));

        // Nghỉ việc từ ngày đầu kỳ: không còn tên.
        Assert.DoesNotContain(sheet.Pages.SelectMany(p => p.Groups).SelectMany(g => g.Rows), r => r.UserId == _labKeeper.Id);
        Assert.Equal((4, 2, 13m, 1, 1), (th1.Summary.People, th1.Summary.PeopleWithExcludedDays, th1.Summary.ExcludedDays, th1.Summary.Hired, th1.Summary.Left));
    }

    [Fact]
    public async Task Build_PersonOnTwoTimesheets_ShownAtMainDepartment_DaysCountedOnce()
    {
        // Điều dưỡng khoa Nội có tên cả trên bảng khoa Xét nghiệm (giả lập).
        await ApproveAsync((await SubmitSheetAsync(_ward, _wardKeeper, Marks(_nurse, "NKL", D(12, 1)))).Id);
        ActAs(_labKeeper);
        var lab = Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_lab.Id, 2026, 12), None));
        Ok(await Attendance.AddMemberAsync(lab.Id, _nurse.Id, None));
        Ok(await Attendance.SetMarksAsync(lab.Id, new AttendanceMarksRequest(Marks(_nurse, "NKL", D(12, 1), D(12, 2))), None));
        Ok(await Attendance.SubmitAsync(lab.Id, None));
        await ApproveAsync(lab.Id);

        ActAs(_hr);
        var sheet = Ok(await Bonus.BuildAsync(December, None)).Sheet!;

        var row = Assert.Single(sheet.Pages.SelectMany(p => p.Groups).SelectMany(g => g.Rows), r => r.UserId == _nurse.Id);
        Assert.Equal((_ward.Id, "Khoa Nội (giả lập)"), (row.DepartmentId, row.DepartmentName));
        Assert.Equal((2m, "Nghỉ không hưởng lương 2 ngày"), (row.ExcludedDays, row.Note));
    }

    // ----- Sửa, lập lại -----

    [Fact]
    public async Task UpdateRow_ReasonsRequired_ErrorsOnFields_RebuildKeepsEdits()
    {
        await ApproveStandardSheetsAsync();
        ActAs(_hr);
        var nurse = Row(Ok(await Bonus.BuildAsync(December, None)).Sheet!, _nurse);

        async Task<string> FieldOf(BonusRowUpdateRequest request) => Field(Fail(await Bonus.UpdateRowAsync(2026, 12, nurse.Id, request, None)));

        Assert.Equal("rateNote", await FieldOf(new(0.5m, null, 2m, null, null)));
        Assert.Equal("excludedReason", await FieldOf(new(1m, null, 3m, null, null)));
        Assert.Equal("rate", await FieldOf(new(1.5m, "Lý do (giả lập)", 2m, null, null)));
        Assert.Equal("excludedDays", await FieldOf(new(1m, null, 0.3m, "Lý do (giả lập)", null)));
        Assert.Equal("note", await FieldOf(new(1m, null, 2m, null, new string('a', 501))));
        Assert.Equal("rateNote", await FieldOf(new(0.5m, new string('a', 501), 2m, null, null)));
        Assert.Equal("excludedReason", await FieldOf(new(1m, null, 1m, new string('a', 501), null)));
        Fails(await Bonus.UpdateRowAsync(2026, 12, Guid.NewGuid(), new(1m, null, 2m, null, null), None), ErrorType.NotFound, "bonus.row.not_found");
        Fails(await Bonus.UpdateRowAsync(2026, 11, nurse.Id, new(1m, null, 2m, null, null), None), ErrorType.NotFound, "bonus.row.not_found");

        var edited = Row(Ok(await Bonus.UpdateRowAsync(
            2026, 12, nurse.Id, new(0.8m, "Kỷ luật (giả lập)", 1.5m, "Bù nửa ngày (giả lập)", "Ghi chú sửa (giả lập)"), None)).Sheet!, _nurse);

        Assert.Equal((0.8m, 1m, "Kỷ luật (giả lập)"), (edited.Rate, edited.AutoRate, edited.RateNote));
        Assert.Equal((1.5m, 2m, "Bù nửa ngày (giả lập)"), (edited.ExcludedDays, edited.AutoExcludedDays, edited.ExcludedReason));
        Assert.Equal(("Ghi chú sửa (giả lập)", "Nghỉ không hưởng lương 2 ngày", true), (edited.Note, edited.AutoNote, edited.NoteEdited));
        Assert.Equal("tccb.tntt Demo", edited.EditedByName);

        // Lập lại: giữ chỗ đã sửa tay, vẫn một bảng.
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddHours(1);
        var rebuilt = Row(Ok(await Bonus.BuildAsync(December, None)).Sheet!, _nurse);
        Assert.Equal((0.8m, 1.5m, "Ghi chú sửa (giả lập)"), (rebuilt.Rate, rebuilt.ExcludedDays, rebuilt.Note));
        Assert.Equal(_ctx.Clock.UtcNow, Assert.Single(_ctx.Store.BonusSheets).BuiltAtUtc);
    }

    // ----- Chốt, mở chốt -----

    [Fact]
    public async Task Lock_BlockedWhileTimesheetReturnedOrApprovedAfterBuild_LockedReadOnly_UnlockNeedsReason()
    {
        ActAs(_hr);
        Fails(await Bonus.LockAsync(2026, 12, None), ErrorType.NotFound, "bonus.not_found");
        Fails(await Bonus.UnlockAsync(2026, 12, new("Lý do (giả lập)"), None), ErrorType.NotFound, "bonus.not_found");
        await ApproveStandardSheetsAsync();
        ActAs(_hr);
        Ok(await Bonus.BuildAsync(December, None));
        var ward = _ctx.Store.AttendanceSheets.Single(s => s.DepartmentId == _ward.Id);

        // Phòng TCCB trả lại bảng chấm công khoa Nội: chưa chốt được.
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddHours(1);
        Ok(await Attendance.ReturnAsync(ward.Id, new AttendanceReturnRequest("Sửa công (giả lập)"), None));
        var pending = Fail(await Bonus.LockAsync(2026, 12, None));
        Assert.Equal((ErrorType.BusinessRule, "bonus.pending"), (pending.Type, pending.Code));
        Assert.StartsWith("Chưa chốt được: còn 1 khoa/phòng chưa có bảng chấm công được Phòng TCCB duyệt (Khoa Nội (giả lập))", pending.Message, StringComparison.Ordinal);

        // Khoa gửi lại, Phòng TCCB duyệt sau lần lập: phải lập lại rồi mới chốt.
        ActAs(_wardKeeper);
        Ok(await Attendance.SubmitAsync(ward.Id, None));
        await ApproveAsync(ward.Id);
        Assert.Equal(["Khoa Nội (giả lập)"], Ok(await Bonus.MonthAsync(2026, 12, None)).Changed.Select(c => c.DepartmentName));
        var changed = Fail(await Bonus.LockAsync(2026, 12, None));
        Assert.Equal(
            ("bonus.changed", "Chưa chốt được: bảng chấm công của Khoa Nội (giả lập) được duyệt sau lần lập gần nhất. Bấm Lập lại rồi chốt."),
            (changed.Code, changed.Message));

        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddHours(1);
        Assert.Empty(Ok(await Bonus.BuildAsync(December, None)).Changed);
        var locked = Ok(await Bonus.LockAsync(2026, 12, None)).Sheet!;
        Assert.Equal((BonusSheetStatus.Locked, "tccb.tntt Demo", _ctx.Clock.UtcNow), (locked.Status, locked.LockedByName, locked.LockedAtUtc!.Value));

        var row = Row(locked, _nurse);
        Fails(await Bonus.UpdateRowAsync(2026, 12, row.Id, new(1m, null, 2m, null, null), None), ErrorType.BusinessRule, "bonus.locked");
        Fails(await Bonus.BuildAsync(December, None), ErrorType.BusinessRule, "bonus.locked");
        Fails(await Bonus.LockAsync(2026, 12, None), ErrorType.BusinessRule, "bonus.locked");
        Assert.Equal(("reason", "Ghi lý do mở chốt."), (Field(Fail(await Bonus.UnlockAsync(2026, 12, new("  "), None))), "Ghi lý do mở chốt."));

        var unlocked = Ok(await Bonus.UnlockAsync(2026, 12, new(" Sửa mức hưởng (giả lập) "), None)).Sheet!;
        Assert.Equal((BonusSheetStatus.Draft, "Sửa mức hưởng (giả lập)", "tccb.tntt Demo"), (unlocked.Status, unlocked.UnlockReason, unlocked.UnlockedByName));
        Fails(await Bonus.UnlockAsync(2026, 12, new("Lý do (giả lập)"), None), ErrorType.BusinessRule, "bonus.not_locked");
        Ok(await Bonus.UpdateRowAsync(2026, 12, row.Id, new(1m, null, 2m, null, "Sửa sau khi mở chốt (giả lập)"), None));
    }

    // ----- Xuất Excel, PDF -----

    [Fact]
    public async Task Export_HrAndDirector_DraftMarked_LockedFileName_DocumentFollowsSheet_OthersForbidden()
    {
        var (_, contract, _) = await CreateGroupsAsync();
        Profile(_nurse, "NV-002");
        Profile(_doctor, "NV-003").UpdateBonus("TC-003", 0.7m, null, contract.Id, D(12, 3), _ctx.Clock.UtcNow);
        ActAs(_hr);
        Fails(await Bonus.ExportAsync(2026, 12, "xlsx", None), ErrorType.NotFound, "bonus.not_found");
        await ApproveStandardSheetsAsync();
        ActAs(_hr);
        Ok(await Bonus.BuildAsync(December, None));
        Assert.Equal("format", Field(Fail(await Bonus.ExportAsync(2026, 12, "docx", None))));
        Assert.Equal("format", Field(Fail(await Bonus.ExportAsync(2026, 12, null, None))));

        // Bảng chưa chốt: vẫn xuất được, tên file và dòng chữ đỏ ghi rõ chưa chốt.
        var draft = Ok(await Bonus.ExportAsync(2026, 12, "XLSX", None));
        Assert.Equal((BonusService.XlsxContentType, "thu-nhap-tang-them-2026-12-chua-chot.xlsx"), (draft.ContentType, draft.FileName));
        Assert.Equal("xlsx-giả lập"u8.ToArray(), draft.Content);
        var document = Assert.Single(_ctx.BonusWorkbook.Documents);
        Assert.Equal(BonusService.DraftStatusText, document.StatusText);
        Assert.Equal((2026, 12, D(11, 21), D(12, 20)), (document.Year, document.Month, document.FromDate, document.ToDate));
        Assert.Equal(["NGƯỜI LẬP", "PHÒNG TỔ CHỨC CÁN BỘ", "GIÁM ĐỐC"], document.Signers);
        Assert.Equal("In lúc 09:00 03/12/2026 · tccb.tntt Demo", document.PrintedText);
        Assert.Equal(2, document.Notes.Count);
        Assert.Equal(
            [("TH1", "BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG 12/2026 (TH1)"), ("TH2", "BẢNG TỔNG HỢP THU NHẬP TĂNG THÊM THÁNG 12/2026 (TH2)")],
            document.Pages.Select(p => (p.SheetName, p.Title)));
        var th1 = document.Pages[0];
        Assert.Equal(["Khối lâm sàng (giả lập)", "Nhân viên hợp đồng (giả lập)"], th1.Groups.Select(g => g.Name));
        Assert.Equal(
            new BonusDocumentRow(2, _nurse.FullName, "Khoa Nội (giả lập)", "NV-002", null, 1m, 2m, "Nghỉ không hưởng lương 2 ngày"),
            th1.Groups[0].Rows[1]);
        Assert.Equal(new BonusDocumentRow(1, _doctor.FullName, "Khoa Nội (giả lập)", "NV-003", "TC-003", 0.7m, 0m, null), Assert.Single(th1.Groups[1].Rows));
        Assert.Equal(
            [
                new BonusDocumentSummaryLine("Tổng số người", 3, true),
                new BonusDocumentSummaryLine("Số người hưởng mức 100%", 2),
                new BonusDocumentSummaryLine("Số người hưởng mức 70%", 1),
                new BonusDocumentSummaryLine("Số người có ngày không tính thu nhập tăng thêm", 1),
                new BonusDocumentSummaryLine("Tổng số ngày không tính thu nhập tăng thêm", 2m),
                new BonusDocumentSummaryLine("Số người mới vào làm trong kỳ", 0),
                new BonusDocumentSummaryLine("Số người nghỉ việc trong kỳ", 0),
            ],
            th1.Summary);
        Assert.Contains(new BonusDocumentSummaryLine("Số người hưởng mức 50%", 1), document.Pages[1].Summary);
        Assert.Null(await Bonus.LockedDocumentAsync(2026, 12, None));

        // Đã chốt: Ban Giám đốc in PDF, không còn dòng chưa chốt.
        Ok(await Bonus.LockAsync(2026, 12, None));
        ActAs(_director);
        var pdf = Ok(await Bonus.ExportAsync(2026, 12, "pdf", None));
        Assert.Equal(("application/pdf", "thu-nhap-tang-them-2026-12.pdf"), (pdf.ContentType, pdf.FileName));
        Assert.Null(Assert.Single(_ctx.BonusPdf.Documents).StatusText);
        Assert.Equal("In lúc 09:00 03/12/2026 · giamdoc.tntt Demo", _ctx.BonusPdf.Documents[0].PrintedText);
        Assert.Equal(["TH1", "TH2"], (await Bonus.LockedDocumentAsync(2026, 12, None))!.Pages.Select(p => p.SheetName));
        Assert.Null(await Bonus.LockedDocumentAsync(2026, 11, None));

        foreach (var user in new[] { _wardKeeper, _nurse })
        {
            ActAs(user);
            Fails(await Bonus.ExportAsync(2026, 12, "xlsx", None), ErrorType.Forbidden, "bonus.forbidden");
            Assert.Null(await Bonus.LockedDocumentAsync(2026, 12, None));
        }

        Assert.Single(_ctx.BonusWorkbook.Documents);
        Assert.Single(_ctx.BonusPdf.Documents);
    }

    [Fact]
    public async Task TimesheetMonthExport_AddsTh1Th2OnlyWhenLocked_AndOnlyForThoseWhoMayViewBonus()
    {
        await CreateGroupsAsync();
        await ApproveStandardSheetsAsync();
        var exports = _ctx.CreateAttendanceExportService();
        ActAs(_hr);
        Ok(await Bonus.BuildAsync(December, None));

        Ok(await exports.ExportMonthAsync(2026, 12, None));
        Assert.Null(_ctx.AttendanceWorkbooks.Last!.Bonus);

        Ok(await Bonus.LockAsync(2026, 12, None));
        Ok(await exports.ExportMonthAsync(2026, 12, None));
        var workbook = _ctx.AttendanceWorkbooks.Last!;
        Assert.Equal(2, workbook.Blocks.Count);
        Assert.Equal(["TH1", "TH2"], workbook.Bonus!.Pages.Select(p => p.SheetName));
        Assert.Null(workbook.Bonus.StatusText);

        // File của một khoa không có TH1, TH2; người chấm công của khoa tải các bảng mình xem được cũng không có.
        Ok(await exports.ExportSheetAsync(_ward.Id, 2026, 12, None));
        Assert.Null(_ctx.AttendanceWorkbooks.Last!.Bonus);
        ActAs(_wardKeeper);
        Ok(await exports.ExportMonthAsync(2026, 12, None));
        Assert.Null(_ctx.AttendanceWorkbooks.Last!.Bonus);
    }

    [Theory]
    [InlineData("1", "100%")]
    [InlineData("0.7", "70%")]
    [InlineData("0.125", "12,5%")]
    [InlineData("0", "0%")]
    public void RateText_VietnamesePercent(string rate, string expected) =>
        Assert.Equal(expected, BonusService.RateText(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));

    // ----- Nhóm -----

    [Fact]
    public async Task Groups_Create_Validate_Update_List()
    {
        ActAs(_hr);
        var clinical = Ok(await Bonus.CreateGroupAsync(new("  Khối lâm sàng (giả lập) ", BonusPage.Th1, 10, [_lab.Id, _ward.Id, _ward.Id]), None));

        Assert.Equal(
            ("Khối lâm sàng (giả lập)", BonusPage.Th1, 10, true, 0),
            (clinical.Name, clinical.Page, clinical.SortOrder, clinical.IsActive, clinical.PeopleCount));
        Assert.Equal(["Khoa Nội (giả lập)", "Khoa Xét nghiệm (giả lập)"], clinical.Departments.Select(d => d.DepartmentName));

        async Task<Error> Create(BonusGroupRequest request) => Fail(await Bonus.CreateGroupAsync(request, None));
        var duplicate = await Create(new("KHỐI LÂM SÀNG (GIẢ LẬP)", BonusPage.Th2, 1, []));
        Assert.Equal(("name", "Đã có nhóm tên này."), (Field(duplicate), FieldMessage(duplicate)));
        var taken = await Create(new("Khối khác (giả lập)", BonusPage.Th2, 1, [_ward.Id]));
        Assert.Equal(
            ("departmentIds", "Khoa Nội (giả lập) đã thuộc nhóm Khối lâm sàng (giả lập): bỏ khỏi nhóm đó trước."),
            (Field(taken), FieldMessage(taken)));
        var unknown = await Create(new("Khối khác (giả lập)", BonusPage.Th2, 1, [Guid.NewGuid()]));
        Assert.Equal(("departmentIds", "Không tìm thấy khoa/phòng đã chọn."), (Field(unknown), FieldMessage(unknown)));
        Assert.Equal("name", Field(await Create(new(" ", BonusPage.Th2, 1, []))));
        Assert.Equal("page", Field(await Create(new("Khối khác (giả lập)", (BonusPage)0, 1, []))));
        Assert.Equal("sortOrder", Field(await Create(new("Khối khác (giả lập)", BonusPage.Th2, 10000, []))));
        Assert.Single(_ctx.Store.BonusGroups);

        // Sửa: giữ tên của chính nhóm, bỏ khoa Xét nghiệm, chuyển trang, ngưng dùng.
        var updated = Ok(await Bonus.UpdateGroupAsync(
            clinical.Id, new("Khối lâm sàng (giả lập)", BonusPage.Th2, 3, [_ward.Id], IsActive: false), None));
        Assert.Equal((BonusPage.Th2, 3, false), (updated.Page, updated.SortOrder, updated.IsActive));
        Assert.Equal([_ward.Id], updated.Departments.Select(d => d.DepartmentId));
        Ok(await Bonus.CreateGroupAsync(new("Khối cận lâm sàng (giả lập)", BonusPage.Th1, 50, [_lab.Id]), None));
        Ok(await Bonus.CreateGroupAsync(new("Ban giám đốc (giả lập)", BonusPage.Th1, 50, []), None));
        Fails(await Bonus.UpdateGroupAsync(Guid.NewGuid(), new("Khác (giả lập)", BonusPage.Th1, 1, []), None), ErrorType.NotFound, "bonus.group.not_found");
        var rename = Fail(await Bonus.UpdateGroupAsync(clinical.Id, new("Khối cận lâm sàng (giả lập)", BonusPage.Th1, 1, []), None));
        Assert.Equal("name", Field(rename));

        // Danh sách theo trang, thứ tự, tên.
        Assert.Equal(
            ["Ban giám đốc (giả lập)", "Khối cận lâm sàng (giả lập)", "Khối lâm sàng (giả lập)"],
            Ok(await Bonus.ListGroupsAsync(None)).Select(g => g.Name));
    }

    [Fact]
    public async Task Groups_Delete_OnlyWhenNoStaffChoseIt_ScreenAndDeletedAccountsNotCounted()
    {
        ActAs(_hr);
        var contract = Ok(await Bonus.CreateGroupAsync(new("Nhân viên hợp đồng (giả lập)", BonusPage.Th1, 20, []), None));
        Ok(await Bonus.UpdateStaffAsync(_doctor.Id, new(null, 0.7m, null, contract.Id), None));
        var now = _ctx.Clock.UtcNow;
        var gone = _ctx.AddUser("daxoa.noi", SystemRoles.Nurse, active: false, departmentId: _ward.Id);
        Profile(gone).UpdateBonus(null, 1m, null, contract.Id, D(12, 3), now);
        gone.Delete(_hr.Id, now);
        Profile(_screen).UpdateBonus(null, 1m, null, contract.Id, D(12, 3), now);

        Assert.Equal(1, Assert.Single(Ok(await Bonus.ListGroupsAsync(None))).PeopleCount);
        var inUse = await Bonus.DeleteGroupAsync(contract.Id, None);
        Assert.Equal(
            ("bonus.group.in_use", "1 người đang có nhóm riêng là nhóm này: đổi nhóm của họ ở thẻ Nhân viên trước khi xóa, hoặc bỏ chọn Đang dùng."),
            (inUse.Error!.Code, inUse.Error.Message));

        Ok(await Bonus.UpdateStaffAsync(_doctor.Id, new(null, 0.7m, null, null), None));
        Assert.True((await Bonus.DeleteGroupAsync(contract.Id, None)).IsSuccess);
        Assert.Empty(_ctx.Store.BonusGroups);
        Assert.Equal("bonus.group.not_found", (await Bonus.DeleteGroupAsync(contract.Id, None)).Error!.Code);
    }

    // ----- Nhân viên -----

    [Fact]
    public async Task Staff_ListIncludesInactive_ExcludesScreenAndDeleted_DefaultRate_SortedByDepartment()
    {
        var retired = _ctx.AddUser("nghiviec.noi", SystemRoles.Nurse, active: false, departmentId: _ward.Id);
        _ctx.AddUser("daxoa.noi", SystemRoles.Nurse, active: false, departmentId: _ward.Id).Delete(_hr.Id, _ctx.Clock.UtcNow);
        ActAs(_hr);
        var contract = Ok(await Bonus.CreateGroupAsync(new("Nhân viên hợp đồng (giả lập)", BonusPage.Th1, 20, []), None));
        Profile(_doctor, "NV-003").UpdateBonus("TC-003", 0.7m, D(12, 31), contract.Id, D(12, 3), _ctx.Clock.UtcNow);

        var staff = Ok(await Bonus.ListStaffAsync(None));

        Assert.Equal(
            [
                "bacsi.hopdong Demo", "chamcong.noi Demo", "dieuduong.noi Demo", "nghiviec.noi Demo",
                "chamcong.xn Demo", "kythuat.xn Demo",
                "giamdoc.tntt Demo", "tccb.tntt Demo",
            ],
            staff.Select(s => s.FullName));
        var doctor = staff.Single(s => s.UserId == _doctor.Id);
        Assert.Equal(
            ("NV-003", "TC-003", 0.7m, D(12, 31), "Nhân viên hợp đồng (giả lập)", "Khoa Nội (giả lập)"),
            (doctor.EmployeeCode, doctor.FinanceCode, doctor.BonusRate, doctor.TerminationDate!.Value, doctor.BonusGroupName, doctor.DepartmentName));
        var nurse = staff.Single(s => s.UserId == _nurse.Id);
        Assert.Equal((1m, (string?)null, (Guid?)null, (string?)null), (nurse.BonusRate, nurse.FinanceCode, nurse.BonusGroupId, nurse.BonusGroupName));
        Assert.False(staff.Single(s => s.UserId == retired.Id).IsActive);
        Assert.Null(staff.Single(s => s.UserId == _hr.Id).DepartmentName);
    }

    [Fact]
    public async Task UpdateStaff_CreatesProfileOnlyWhenValid_UniqueFinanceCode_FieldErrors()
    {
        ActAs(_hr);
        var contract = Ok(await Bonus.CreateGroupAsync(new("Nhân viên hợp đồng (giả lập)", BonusPage.Th1, 20, []), None));

        var saved = Ok(await Bonus.UpdateStaffAsync(_doctor.Id, new(" tc-003 ", 0.7m, D(12, 31), contract.Id), None));

        Assert.Equal(
            ("TC-003", 0.7m, D(12, 31), "Nhân viên hợp đồng (giả lập)", "Khoa Nội (giả lập)"),
            (saved.FinanceCode, saved.BonusRate, saved.TerminationDate!.Value, saved.BonusGroupName, saved.DepartmentName));
        var profile = Assert.Single(_ctx.Store.EmployeeProfiles);
        Assert.Equal((_doctor.Id, "TC-003", contract.Id), (profile.UserId, profile.FinanceCode, profile.BonusGroupId!.Value));

        async Task<Error> Update(User user, BonusStaffUpdateRequest request) => Fail(await Bonus.UpdateStaffAsync(user.Id, request, None));
        var taken = await Update(_nurse, new("tc-003", 1m, null, null));
        Assert.Equal(("financeCode", "Mã TCKT TC-003 đang là của bacsi.hopdong Demo."), (Field(taken), FieldMessage(taken)));
        Assert.Equal(
            ("financeCode", EmployeeProfile.FinanceCodeInvalidMessage),
            (Field(await Update(_nurse, new("TC 004", 1m, null, null))), EmployeeProfile.FinanceCodeInvalidMessage));
        Assert.Equal("bonusRate", Field(await Update(_nurse, new(null, 1.2m, null, null))));
        Assert.Equal("bonusGroupId", Field(await Update(_nurse, new(null, 1m, null, Guid.NewGuid()))));
        Assert.Equal("terminationDate", Field(await Update(_nurse, new(null, 1m, D(12, 3).AddYears(2), null))));
        Assert.Single(_ctx.Store.EmployeeProfiles);

        Profile(_labTech, hired: D(12, 1));
        var beforeHire = await Update(_labTech, new(null, 1m, D(11, 30), null));
        Assert.Equal(("terminationDate", EmployeeProfile.TerminationBeforeHireMessage), (Field(beforeHire), FieldMessage(beforeHire)));
        Fails(await Bonus.UpdateStaffAsync(Guid.NewGuid(), new(null, 1m, null, null), None), ErrorType.NotFound, "bonus.staff.not_found");
        Fails(await Bonus.UpdateStaffAsync(_screen.Id, new(null, 1m, null, null), None), ErrorType.NotFound, "bonus.staff.not_found");

        // Ghi lại chính mã của mình: không báo trùng; hồ sơ đã có thì sửa, không tạo thêm.
        Assert.Equal("TC-003", Ok(await Bonus.UpdateStaffAsync(_doctor.Id, new("TC-003", 1m, null, null), None)).FinanceCode);
        Assert.Equal((1m, (Guid?)null), (profile.BonusRate, profile.BonusGroupId));
        Assert.Single(_ctx.Store.EmployeeProfiles, p => p.UserId == _doctor.Id);
    }

    // ----- Nhập Mã TCKT -----

    [Fact]
    public async Task ImportFinanceCodes_ChecksEveryRow_SavesNothingOnError()
    {
        var nurseProfile = Profile(_nurse, "NV-002");
        Profile(_doctor, "NV-003").SetFinanceCode("TC-003", _ctx.Clock.UtcNow);
        Profile(_labTech, "NV-005");
        Profile(_wardKeeper, "NV-001");
        _ctx.TabularReader.Rows(
            ["Danh sách Mã TCKT (giả lập)"],
            [],
            ["STT", "Mã nhân viên", "Họ tên", "Mã TCKT"],
            [1, "nv-002", "Điều dưỡng (giả lập)", "tc-002"],
            [2, null, "Thiếu mã nhân viên (giả lập)", "TC-010"],
            [3, "NV-005", "Thiếu Mã TCKT (giả lập)", null],
            [4, "NV-002", "Trùng mã nhân viên (giả lập)", "TC-011"],
            [5, "NV-009", "Trùng Mã TCKT (giả lập)", "TC-002"],
            [6, "NV-099", "Không có (giả lập)", "TC-012"],
            [7, "NV-005", "Mã TCKT sai (giả lập)", "TC 05"],
            [8, "NV-001", "Mã của người khác (giả lập)", "TC-003"]);
        ActAs(_hr);

        var result = Ok(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", FakeFile, true), None));

        Assert.False(result.Imported);
        Assert.Equal(8, result.RowCount);
        Assert.Equal(
            [
                (5, "Thiếu mã nhân viên."),
                (6, "Thiếu Mã TCKT."),
                (7, "Mã nhân viên NV-002 trùng với dòng 4."),
                (8, "Mã TCKT TC-002 trùng với dòng 4."),
                (9, "Không có nhân viên nào có mã nhân viên NV-099 (mã nhân viên ghi ở hồ sơ phép năm)."),
                (10, EmployeeProfile.FinanceCodeInvalidMessage),
                (11, "Mã TCKT TC-003 đang là của bacsi.hopdong Demo: đổi Mã TCKT của người đó trước rồi nhập lại."),
            ],
            result.Errors.Select(e => (e.Row, e.Message)));
        Assert.Equal([new BonusFinanceImportRowDto(4, "NV-002", "dieuduong.noi Demo", null, "TC-002")], result.Rows);
        Assert.Null(nurseProfile.FinanceCode);
        Assert.Null(_ctx.TabularReader.LastSheetName);
        Assert.Equal(BonusService.MaxImportRows + 10, _ctx.TabularReader.LastMaxRows);
    }

    [Fact]
    public async Task ImportFinanceCodes_PreviewThenCommit_UpdatesProfiles()
    {
        var nurse = Profile(_nurse, "NV-002");
        var doctor = Profile(_doctor, "NV-003");
        doctor.SetFinanceCode("TC-CU", _ctx.Clock.UtcNow);
        _ctx.TabularReader.Rows(["Mã nhân viên", "Mã TCKT"], ["NV-002", "TC-002"], [" nv-003 ", "TC-003"]);
        ActAs(_hr);

        var preview = Ok(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", FakeFile, false), None));

        Assert.False(preview.Imported);
        Assert.Empty(preview.Errors);
        Assert.Equal(
            [
                new BonusFinanceImportRowDto(2, "NV-002", "dieuduong.noi Demo", null, "TC-002"),
                new BonusFinanceImportRowDto(3, "NV-003", "bacsi.hopdong Demo", "TC-CU", "TC-003"),
            ],
            preview.Rows);
        Assert.Null(nurse.FinanceCode);

        var imported = Ok(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", FakeFile, true), None));

        Assert.True(imported.Imported);
        Assert.Equal(2, imported.Rows.Count);
        Assert.Equal(("TC-002", "TC-003"), (nurse.FinanceCode, doctor.FinanceCode));

        // Nhập lại đúng mã đang có của chính người đó: không báo trùng.
        Assert.True(Ok(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", FakeFile, true), None)).Imported);
    }

    [Fact]
    public async Task ImportFinanceCodes_FileProblems_ReportedOnFileField()
    {
        ActAs(_hr);
        async Task<string> FileError(string? content)
        {
            var error = Fail(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", content, true), None));
            Assert.Equal("file", Field(error));
            return FieldMessage(error);
        }

        Assert.Equal("Chọn file Excel (.xlsx) để nhập.", await FileError(null));
        Assert.Equal("Chọn file Excel (.xlsx) để nhập.", await FileError("không phải base64"));
        Assert.Equal(
            "File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.",
            await FileError(Convert.ToBase64String(new byte[BonusService.MaxImportBytes + 1])));
        _ctx.TabularReader.Rows(["Họ tên", "Mã TCKT"], ["Nhân viên (giả lập)", "TC-001"]);
        Assert.Equal(
            "Không thấy dòng tiêu đề có cột \"Mã nhân viên\" và \"Mã TCKT\" ở 10 dòng đầu của trang đầu tiên.",
            await FileError(FakeFile));
        _ctx.TabularReader.Rows(["Mã nhân viên", "Mã TCKT"]);
        Assert.Equal("File không có dòng nào dưới dòng tiêu đề.", await FileError(FakeFile));
        _ctx.TabularReader.Failure = "File không đọc được (giả lập).";
        Assert.Equal("File không đọc được (giả lập).", await FileError(FakeFile));
    }

    [Fact]
    public async Task ImportFinanceCodes_ManyErrors_First300ThenCount()
    {
        object?[][] rows = [["Mã nhân viên", "Mã TCKT"], .. Enumerable.Range(1, 305).Select(i => new object?[] { $"NV-{i}", null })];
        _ctx.TabularReader.Rows(rows);
        ActAs(_hr);

        var result = Ok(await Bonus.ImportFinanceCodesAsync(new("ma-tckt.xlsx", FakeFile, true), None));

        Assert.Equal((305, 301), (result.RowCount, result.Errors.Count));
        Assert.Equal((301, "Thiếu Mã TCKT."), (result.Errors[299].Row, result.Errors[299].Message));
        Assert.Equal((302, "Còn 5 lỗi khác; sửa các lỗi trên rồi kiểm tra lại."), (result.Errors[^1].Row, result.Errors[^1].Message));
    }

    // ----- Ký hiệu -----

    [Fact]
    public async Task Symbols_FullPeriodRate_SavedForNotCountedCategories_FieldErrorOtherwise()
    {
        ActAs(_hr);
        var symbols = Ok(await Attendance.ListSymbolsAsync(None));
        var ts = symbols.Single(s => s.Code == "TS");
        Assert.Equal(0.5m, ts.FullPeriodBonusRate);
        Assert.Null(symbols.Single(s => s.Code == "O").FullPeriodBonusRate);

        var updated = Ok(await Attendance.UpdateSymbolAsync(
            ts.Id, new(ts.Code, ts.Name, ts.Category, ts.Hazard, ts.Family, ts.DayKind, ts.SortOrder, ts.IsActive, 0.6m), None));
        Assert.Equal(0.6m, updated.FullPeriodBonusRate);

        // Không gửi mức là bỏ mức.
        Assert.Null(Ok(await Attendance.UpdateSymbolAsync(
            ts.Id, new(ts.Code, ts.Name, ts.Category, ts.Hazard, ts.Family, ts.DayKind, ts.SortOrder, ts.IsActive), None)).FullPeriodBonusRate);

        var notCounted = Fail(await Attendance.CreateSymbolAsync(
            new("LV", "Làm việc (giả lập)", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Any, 900, true, 0.5m), None));
        Assert.Equal(("fullPeriodBonusRate", AttendanceSymbol.FullPeriodRateCategoryMessage), (Field(notCounted), FieldMessage(notCounted)));
        var tooHigh = Fail(await Attendance.UpdateSymbolAsync(
            ts.Id, new(ts.Code, ts.Name, ts.Category, ts.Hazard, ts.Family, ts.DayKind, ts.SortOrder, ts.IsActive, 1.5m), None));
        Assert.Equal("fullPeriodBonusRate", Field(tooHigh));
        var created = Ok(await Attendance.CreateSymbolAsync(
            new("NKL2", "Nghỉ không lương dài ngày (giả lập)", AttendanceCategory.UnpaidLeave, false, null, AttendanceDayKind.Any, 900, true, 0.3m), None));
        Assert.Equal(0.3m, created.FullPeriodBonusRate);
    }
}
