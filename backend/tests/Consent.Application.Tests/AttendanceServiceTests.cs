using Consent.Application.Attendance;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Attendance;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Bảng chấm công của khoa (quyết định 81a): người chấm công tạo bảng cho khoa của mình với nhân viên mặc định, ghi ô (ký hiệu trực đổi
/// biến thể theo ngày, ngày nghỉ phép đã duyệt không chấm được), gửi; Phòng TCCB duyệt (ảnh chụp lưới), trả lại; danh mục, ngày lễ, tham
/// số chỉ Phòng TCCB sửa. Dữ liệu giả lập.
/// </summary>
public sealed class AttendanceServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _surgery;
    private readonly User _nurse;
    private readonly User _keeper;
    private readonly User _surgeryHead;
    private readonly User _hr;

    public AttendanceServiceTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 10, 21, 2, 0, 0, TimeSpan.Zero);
        _ward = _ctx.AddDepartment("NOI", "Khoa Nội (giả lập)");
        _surgery = _ctx.AddDepartment("NGOAI", "Khoa Ngoại (giả lập)");
        _nurse = _ctx.AddUser("dieuduong.a", SystemRoles.Nurse, departmentId: _ward.Id);
        _keeper = _ctx.AddUser("chamcong.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        _ctx.AddUser("kiosk.noi", SystemRoles.Kiosk, departmentId: _ward.Id);
        _ctx.AddUser("manhinh.noi", SystemRoles.CriticalDisplay, departmentId: _ward.Id);
        _surgeryHead = _ctx.AddUser("truongkhoa.ngoai", SystemRoles.DepartmentHead, departmentId: _surgery.Id);
        _hr = _ctx.AddUser("tccb.chamcong", SystemRoles.AttendanceHr);
        _ctx.Store.AttendanceSymbols.AddRange(AttendanceSymbol.CreateDefaults(_ctx.Clock.UtcNow));
    }

    private AttendanceService Attendance => _ctx.CreateAttendanceService();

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

    private async Task<AttendanceSheetDto> CreateWardSheetAsync()
    {
        ActAs(_keeper);
        return Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 10), CancellationToken.None));
    }

    private static AttendanceCellDto Cell(AttendanceSheetDto sheet, User user, DateOnly date, AttendanceHalf half) =>
        sheet.Rows.Single(r => r.UserId == user.Id).Cells[AttendanceGrid.Index(sheet.FromDate, date, half)];

    private void ApproveLeave(User user, DateOnly from, DateOnly to, decimal days)
    {
        var requester = new LeaveActor(user.Id, user.FullName);
        var leave = LeaveRequest.Create(
            "NP-2026-000001", requester, user.DepartmentId, LeaveTrack.Staff, D(10, 1), from, to, days, "Việc gia đình (giả lập)", _ctx.Clock.UtcNow);
        leave.Decide(true, null, new LeaveActor(Guid.NewGuid(), "Trưởng khoa (giả lập)"), _ctx.Clock.UtcNow);
        leave.Decide(true, null, new LeaveActor(Guid.NewGuid(), "Phòng TCCB (giả lập)"), _ctx.Clock.UtcNow);
        Assert.Equal(LeaveStatus.Approved, leave.Status);
        _ctx.Store.LeaveRequests.Add(leave);
    }

    [Fact]
    public async Task CreateSheet_KeeperOfDepartment_DefaultStaffWithoutDevices_DefaultCells_OnlyOncePerMonth()
    {
        var sheet = await CreateWardSheetAsync();

        Assert.Equal((D(9, 21), D(10, 20)), (sheet.FromDate, sheet.ToDate));
        Assert.Equal(AttendanceSheetStatus.Draft, sheet.Status);
        Assert.Equal("Khoa Nội (giả lập)", sheet.DepartmentName);
        Assert.Equal([_keeper.Id, _nurse.Id], sheet.Rows.Select(r => r.UserId));
        Assert.Equal(30, sheet.Days.Count);
        Assert.All(sheet.Rows, r => Assert.Equal(60, r.Cells.Count));
        Assert.Equal("X", Cell(sheet, _nurse, D(10, 2), AttendanceHalf.Morning).Code);
        Assert.Null(Cell(sheet, _nurse, D(10, 3), AttendanceHalf.Morning).Code);
        Assert.Equal(22m, sheet.Rows.Single(r => r.UserId == _nurse.Id).Totals.TimeWork);
        Assert.True(sheet.CanEdit && sheet.CanSubmit && !sheet.CanApprove && !sheet.CanReturn);

        var again = await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 10), CancellationToken.None);
        Assert.Equal(ErrorType.Conflict, again.Error!.Type);

        ActAs(_surgeryHead);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 11), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).Error!.Type);
        ActAs(_nurse);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.ListSheetsAsync(2026, 10, CancellationToken.None)).Error!.Type);

        // Phòng TCCB thấy mọi khoa, khoa chưa có bảng vẫn có dòng; người chấm công chỉ thấy khoa mình.
        ActAs(_hr);
        var all = Ok(await Attendance.ListSheetsAsync(2026, 10, CancellationToken.None));
        Assert.Equal((D(9, 21), D(10, 20)), (all.FromDate, all.ToDate));
        Assert.Equal(sheet.Id, all.Items.Single(i => i.DepartmentId == _ward.Id).SheetId);
        Assert.Null(all.Items.Single(i => i.DepartmentId == _surgery.Id).SheetId);
        ActAs(_keeper);
        Assert.Equal([_ward.Id], Ok(await Attendance.ListSheetsAsync(2026, 10, CancellationToken.None)).Items.Select(i => i.DepartmentId));
    }

    [Fact]
    public async Task SetMarks_ResolvesDutyVariantByDay_ValidatesAll_ClearRestoresDefault()
    {
        ActAs(_hr);
        Ok(await Attendance.AddHolidayAsync(new AttendanceHolidayRequest(D(10, 1), "Ngày lễ (giả lập)"), CancellationToken.None));
        var sheet = await CreateWardSheetAsync();

        // Thứ Bảy 03/10: t → T1; ngày lễ 01/10: T → T2; ngày thường 02/10: đ → Đ; ô để trống.
        sheet = Ok(await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
        [
            new(_nurse.Id, D(10, 3), AttendanceHalf.Morning, "t"),
            new(_nurse.Id, D(10, 1), AttendanceHalf.Afternoon, "T"),
            new(_nurse.Id, D(10, 2), AttendanceHalf.Morning, "đ"),
            new(_nurse.Id, D(10, 5), AttendanceHalf.Morning, " "),
        ]), CancellationToken.None));
        Assert.Equal("T1", Cell(sheet, _nurse, D(10, 3), AttendanceHalf.Morning).Code);
        Assert.Equal("T2", Cell(sheet, _nurse, D(10, 1), AttendanceHalf.Afternoon).Code);
        Assert.Equal("L", Cell(sheet, _nurse, D(10, 1), AttendanceHalf.Morning).Code);
        Assert.Equal("Đ", Cell(sheet, _nurse, D(10, 2), AttendanceHalf.Morning).Code);
        Assert.Null(Cell(sheet, _nurse, D(10, 5), AttendanceHalf.Morning).Code);
        Assert.Equal(AttendanceCellSource.Manual, Cell(sheet, _nurse, D(10, 5), AttendanceHalf.Morning).Source);
        Assert.Equal(1m, sheet.Rows.Single(r => r.UserId == _nurse.Id).Totals.Duty24);

        // Một ô sai thì không ghi ô nào.
        var invalid = await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 6), AttendanceHalf.Morning, "CT"), new(_nurse.Id, D(10, 6), AttendanceHalf.Afternoon, "ZZ")]), CancellationToken.None);
        Assert.Equal(ErrorType.Validation, invalid.Error!.Type);
        Assert.Contains("ZZ", invalid.Error.FieldErrors!["cells"][0], StringComparison.Ordinal);
        var outside = await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 21), AttendanceHalf.Morning, "X")]), CancellationToken.None);
        Assert.Equal(ErrorType.Validation, outside.Error!.Type);
        var stranger = await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_hr.Id, D(10, 6), AttendanceHalf.Morning, "X")]), CancellationToken.None);
        Assert.Equal(ErrorType.Validation, stranger.Error!.Type);
        ActAs(_hr);
        sheet = Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None));
        Assert.Equal("X", Cell(sheet, _nurse, D(10, 6), AttendanceHalf.Morning).Code);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 6), AttendanceHalf.Morning, "X")]), CancellationToken.None)).Error!.Type);

        ActAs(_keeper);
        sheet = Ok(await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 3), AttendanceHalf.Morning, null, Clear: true)]), CancellationToken.None));
        Assert.Equal(AttendanceCellSource.Default, Cell(sheet, _nurse, D(10, 3), AttendanceHalf.Morning).Source);
    }

    [Fact]
    public async Task ApprovedLeaveDays_LockedAsP_CannotBeMarked()
    {
        ApproveLeave(_nurse, D(10, 12), D(10, 13), 2m);
        var sheet = await CreateWardSheetAsync();

        var monday = Cell(sheet, _nurse, D(10, 12), AttendanceHalf.Morning);
        Assert.Equal(("P", AttendanceCellSource.Leave, true), (monday.Code, monday.Source, monday.Locked));
        Assert.Equal(2m, sheet.Rows.Single(r => r.UserId == _nurse.Id).Totals.PaidPersonalLeave);

        var blocked = await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 13), AttendanceHalf.Afternoon, "X")]), CancellationToken.None);
        Assert.Equal(ErrorType.BusinessRule, blocked.Error!.Type);
        Assert.StartsWith(AttendanceGrid.LockedByLeaveMessage, blocked.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubmitApproveReturn_ApprovedSheetUsesSnapshot_ReturnUnlocks()
    {
        var sheet = await CreateWardSheetAsync();
        sheet = Ok(await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 3), AttendanceHalf.Morning, "T"), new(_nurse.Id, D(10, 3), AttendanceHalf.Afternoon, "T")]), CancellationToken.None));
        sheet = Ok(await Attendance.SubmitAsync(sheet.Id, CancellationToken.None));
        Assert.Equal(AttendanceSheetStatus.Submitted, sheet.Status);
        Assert.False(sheet.CanEdit);
        Assert.Equal(ErrorType.BusinessRule, (await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 6), AttendanceHalf.Morning, "X")]), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.ApproveAsync(sheet.Id, CancellationToken.None)).Error!.Type);

        ActAs(_hr);
        sheet = Ok(await Attendance.ApproveAsync(sheet.Id, CancellationToken.None));
        Assert.Equal(AttendanceSheetStatus.Approved, sheet.Status);
        Assert.Equal(1m, sheet.Rows.Single(r => r.UserId == _nurse.Id).Totals.Duty24);
        Assert.True(sheet.CanReturn && !sheet.CanApprove && !sheet.CanEdit);

        // Đổi nhóm cột tổng của T1 sau khi duyệt: bảng đã duyệt giữ số liệu lúc duyệt.
        var t1 = Ok(await Attendance.ListSymbolsAsync(CancellationToken.None)).Single(s => s.Code == "T1");
        Ok(await Attendance.UpdateSymbolAsync(
            t1.Id, new AttendanceSymbolRequest(null, t1.Name, AttendanceCategory.DutyShift, false, t1.Family, t1.DayKind, t1.SortOrder), CancellationToken.None));
        Assert.Equal(1m, Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).Rows.Single(r => r.UserId == _nurse.Id).Totals.Duty24);

        Assert.Equal(ErrorType.Validation, (await Attendance.ReturnAsync(sheet.Id, new AttendanceReturnRequest(" "), CancellationToken.None)).Error!.Type);
        sheet = Ok(await Attendance.ReturnAsync(sheet.Id, new AttendanceReturnRequest(" Thiếu công trực (giả lập) "), CancellationToken.None));
        Assert.Equal(AttendanceSheetStatus.Draft, sheet.Status);
        Assert.Equal("Thiếu công trực (giả lập)", sheet.ReturnReason);
        Assert.Equal(0m, sheet.Rows.Single(r => r.UserId == _nurse.Id).Totals.Duty24);
        Assert.Equal(1m, sheet.Rows.Single(r => r.UserId == _nurse.Id).Totals.DutyShift);

        ActAs(_keeper);
        Assert.True(Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).CanEdit);
    }

    [Fact]
    public async Task Members_AddRemoveReorderRefresh()
    {
        var sheet = await CreateWardSheetAsync();
        sheet = Ok(await Attendance.RemoveMemberAsync(sheet.Id, _keeper.Id, CancellationToken.None));
        Assert.Equal([_nurse.Id], sheet.Rows.Select(r => r.UserId));

        var newcomer = _ctx.AddUser("dieuduong.moi", SystemRoles.Nurse, departmentId: _ward.Id);
        sheet = Ok(await Attendance.RefreshMembersAsync(sheet.Id, CancellationToken.None));
        Assert.Equal([_nurse.Id, newcomer.Id], sheet.Rows.Select(r => r.UserId));

        sheet = Ok(await Attendance.AddMemberAsync(sheet.Id, _surgeryHead.Id, CancellationToken.None));
        sheet = Ok(await Attendance.ReorderMembersAsync(sheet.Id, new AttendanceReorderRequest([_surgeryHead.Id, newcomer.Id, _nurse.Id]), CancellationToken.None));
        Assert.Equal([_surgeryHead.Id, newcomer.Id, _nurse.Id], sheet.Rows.Select(r => r.UserId));
        Assert.Equal(ErrorType.Validation, (await Attendance.AddMemberAsync(sheet.Id, Guid.NewGuid(), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Validation, (await Attendance.ReorderMembersAsync(sheet.Id, new AttendanceReorderRequest([_nurse.Id]), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task CatalogAndSettings_OnlyHr_DuplicateCodeAndHolidayRejected_PeriodStartDayUsedForNewSheets()
    {
        ActAs(_keeper);
        Assert.Equal(33, Ok(await Attendance.ListSymbolsAsync(CancellationToken.None)).Count);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.CreateSymbolAsync(
            new AttendanceSymbolRequest("TQ", "Trực thay (giả lập)", AttendanceCategory.DutyShift, false, null, AttendanceDayKind.Any, 400), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.UpdateSettingsAsync(new AttendanceSettingsDto(1), CancellationToken.None)).Error!.Type);

        ActAs(_hr);
        var duplicate = await Attendance.CreateSymbolAsync(
            new AttendanceSymbolRequest("x", "Trùng (giả lập)", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Any, 400), CancellationToken.None);
        Assert.Equal(ErrorType.Validation, duplicate.Error!.Type);
        var created = Ok(await Attendance.CreateSymbolAsync(
            new AttendanceSymbolRequest(" TQ ", "Trực thay (giả lập)", AttendanceCategory.DutyShift, false, null, AttendanceDayKind.Any, 400), CancellationToken.None));
        Assert.Equal("TQ", created.Code);

        Ok(await Attendance.AddHolidayAsync(new AttendanceHolidayRequest(D(9, 2), "Quốc khánh"), CancellationToken.None));
        Assert.Equal(ErrorType.Validation, (await Attendance.AddHolidayAsync(new AttendanceHolidayRequest(D(9, 2), "Trùng"), CancellationToken.None)).Error!.Type);
        var holidays = Ok(await Attendance.ListHolidaysAsync(2026, CancellationToken.None));
        Assert.Equal([D(9, 2)], holidays.Select(h => h.Date));
        Assert.True((await Attendance.DeleteHolidayAsync(holidays[0].Id, CancellationToken.None)).IsSuccess);
        Assert.Empty(Ok(await Attendance.ListHolidaysAsync(2026, CancellationToken.None)));

        Assert.Equal(ErrorType.Validation, (await Attendance.UpdateSettingsAsync(new AttendanceSettingsDto(29), CancellationToken.None)).Error!.Type);
        Assert.Equal(1, Ok(await Attendance.UpdateSettingsAsync(new AttendanceSettingsDto(1), CancellationToken.None)).PeriodStartDay);
        ActAs(_keeper);
        Assert.Equal(1, Ok(await Attendance.GetSettingsAsync(CancellationToken.None)).PeriodStartDay);
        var november = Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 11), CancellationToken.None));
        Assert.Equal((D(11, 1), D(11, 30)), (november.FromDate, november.ToDate));
    }
}
