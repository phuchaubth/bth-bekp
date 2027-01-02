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

    /// <summary>Hôm nay (giờ Việt Nam) là ngày đã cho, 09:00.</summary>
    private void SetToday(int month, int day) => _ctx.Clock.UtcNow = new DateTimeOffset(2026, month, day, 2, 0, 0, TimeSpan.Zero);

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

    private static Error Fail(Result result) => result.IsFailure ? result.Error! : throw new Xunit.Sdk.XunitException("Mong đợi lỗi.");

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

    [Fact]
    public async Task Me_FollowsSheet_ConfirmOnTimeOrLate_NotFutureNorTwice_SheetShowsConfirmationSummary()
    {
        SetToday(10, 14); // Thứ Tư; kỳ tháng 10 là 21/09–20/10.
        ActAs(_nurse);
        var me = Ok(await Attendance.MeAsync(null, null, CancellationToken.None));
        Assert.Equal((2026, 10, D(9, 21), D(10, 20), _ward.Id), (me.Year, me.Month, me.FromDate, me.ToDate, me.DepartmentId));
        Assert.Null(me.SheetStatus);
        Assert.Equal(30, me.Days.Count);
        var monday = me.Days.Single(d => d.Date == D(10, 12));
        Assert.Equal(("X", "X", true, D(10, 13)), (monday.Morning, monday.Afternoon, monday.NeedsConfirmation, monday.Deadline));
        Assert.False(me.Days.Single(d => d.Date == D(10, 10)).NeedsConfirmation); // Thứ Bảy: ô trống.
        Assert.False(me.Days.Single(d => d.Date == D(10, 15)).NeedsConfirmation); // Ngày mai.
        Assert.Equal(D(10, 19), me.Days.Single(d => d.Date == D(10, 16)).Deadline); // Thứ Sáu: hạn là thứ Hai.

        // Có bảng chấm công của khoa: công của tôi theo ô người chấm công đã ghi.
        var sheet = await CreateWardSheetAsync();
        Ok(await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 12), AttendanceHalf.Morning, "CT")]), CancellationToken.None));
        ActAs(_nurse);
        me = Ok(await Attendance.MeAsync(2026, 10, CancellationToken.None));
        Assert.Equal(AttendanceSheetStatus.Draft, me.SheetStatus);
        Assert.Equal("CT", me.Days.Single(d => d.Date == D(10, 12)).Morning);

        // Thứ Ba xác nhận trong hạn (hết thứ Tư); thứ Hai quá hạn (hết thứ Ba) ghi xác nhận muộn.
        me = Ok(await Attendance.ConfirmAsync(new AttendanceConfirmRequest(D(10, 13)), CancellationToken.None));
        var tuesday = me.Days.Single(d => d.Date == D(10, 13));
        Assert.Equal((false, false, true), (tuesday.NeedsConfirmation, tuesday.Late, tuesday.ConfirmedAtUtc is not null));
        me = Ok(await Attendance.ConfirmAsync(new AttendanceConfirmRequest(D(10, 12)), CancellationToken.None));
        Assert.True(me.Days.Single(d => d.Date == D(10, 12)).Late);
        Assert.Equal("CT/X", _ctx.Store.AttendanceConfirmations.Single(c => c.Date == D(10, 12)).Codes);

        Assert.Equal(ErrorType.Validation, (await Attendance.ConfirmAsync(new AttendanceConfirmRequest(D(10, 15)), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Conflict, (await Attendance.ConfirmAsync(new AttendanceConfirmRequest(D(10, 13)), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.BusinessRule, (await Attendance.ConfirmAsync(new AttendanceConfirmRequest(D(10, 10)), CancellationToken.None)).Error!.Type);
        Assert.Equal(2, _ctx.Store.AttendanceConfirmations.Count);

        // Người chấm công theo dõi: 18 ngày làm việc từ 21/09 đến hôm nay; nhân viên 1 ngày đúng hạn, 1 ngày muộn, 16 ngày chưa xác nhận.
        ActAs(_keeper);
        sheet = Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None));
        Assert.Equal(new AttendanceConfirmationSummaryDto(_nurse.Id, 1, 1, 16), sheet.Confirmations.Single(c => c.UserId == _nurse.Id));
        Assert.Equal(new AttendanceConfirmationSummaryDto(_keeper.Id, 0, 0, 18), sheet.Confirmations.Single(c => c.UserId == _keeper.Id));
    }

    [Fact]
    public async Task ApprovedLeaveDay_NoConfirmationNeeded_CorrectionBlocked_HalfDayRemainderCorrectable()
    {
        SetToday(10, 14);
        ApproveLeave(_nurse, D(10, 5), D(10, 6), 1.5m);
        ActAs(_nurse);
        var me = Ok(await Attendance.MeAsync(null, null, CancellationToken.None));
        var monday = me.Days.Single(d => d.Date == D(10, 5));
        Assert.Equal(("P", "P", true, false), (monday.Morning, monday.Afternoon, monday.OnLeave, monday.NeedsConfirmation));
        var tuesday = me.Days.Single(d => d.Date == D(10, 6));
        Assert.Equal(("P", "X", false, true), (tuesday.Morning, tuesday.Afternoon, tuesday.OnLeave, tuesday.NeedsConfirmation));

        var onLeave = (await Attendance.ConfirmAsync(new AttendanceConfirmRequest(D(10, 5)), CancellationToken.None)).Error!;
        Assert.Equal((ErrorType.BusinessRule, "attendance.on_leave"), (onLeave.Type, onLeave.Code));
        var blocked = await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 5), AttendanceCorrectionPart.Afternoon, "X", "Đi làm buổi chiều (giả lập)"), CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, AttendanceGrid.LockedByLeaveMessage), (blocked.Error!.Type, blocked.Error.Message));

        // Nửa ngày còn lại của đơn 1,5 ngày (buổi sáng thứ Ba) không khóa: đề nghị sửa được.
        var correction = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 6), AttendanceCorrectionPart.Morning, "x", "Sáng đi làm, chiều nghỉ (giả lập)"), CancellationToken.None));
        Assert.Equal(("P/X", "X"), (correction.CurrentCodes, correction.RequestedCode));
        Assert.Equal(0, Ok(await Attendance.MeAsync(null, null, CancellationToken.None)).Days.Count(d => d.ConfirmedAtUtc is not null));
    }

    [Fact]
    public async Task Correction_KeeperApprovesIntoSheet_RejectNeedsNote_OwnerCancels_ScopedByDepartment()
    {
        SetToday(10, 14);
        var sheet = await CreateWardSheetAsync();
        ActAs(_nurse);
        Assert.Equal(ErrorType.Validation, (await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 15), AttendanceCorrectionPart.WholeDay, "CT", "Công tác (giả lập)"), CancellationToken.None)).Error!.Type);
        Assert.True((await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.WholeDay, "ZZ", "Công tác (giả lập)"), CancellationToken.None)).Error!.FieldErrors!.ContainsKey("code"));
        Assert.True((await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.WholeDay, "CT", " "), CancellationToken.None)).Error!.FieldErrors!.ContainsKey("reason"));
        var trip = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.WholeDay, "ct", "Đi công tác Sở Y tế (giả lập)"), CancellationToken.None));
        Assert.Equal(("CT", "X/X", AttendanceCorrectionStatus.Pending, true, false), (trip.RequestedCode, trip.CurrentCodes, trip.Status, trip.CanCancel, trip.CanDecide));
        Assert.Equal(ErrorType.Forbidden, (await Attendance.ListCorrectionsAsync(null, CancellationToken.None)).Error!.Type);

        // Người chấm công khoa khác không thấy; Phòng TCCB xem được nhưng không duyệt (không ghi ô của khoa).
        ActAs(_surgeryHead);
        Assert.Empty(Ok(await Attendance.ListCorrectionsAsync(null, CancellationToken.None)));
        Assert.Equal(ErrorType.NotFound, (await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Error!.Type);
        ActAs(_hr);
        Assert.False(Ok(await Attendance.ListCorrectionsAsync(AttendanceCorrectionStatus.Pending, CancellationToken.None)).Single().CanDecide);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Error!.Type);

        ActAs(_keeper);
        Assert.True(Ok(await Attendance.ListCorrectionsAsync(AttendanceCorrectionStatus.Pending, CancellationToken.None)).Single().CanDecide);
        var approved = Ok(await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal((AttendanceCorrectionStatus.Approved, false), (approved.Status, approved.CanDecide));
        sheet = Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None));
        var morning = Cell(sheet, _nurse, D(10, 12), AttendanceHalf.Morning);
        Assert.Equal(("CT", AttendanceCellSource.Manual, "CT"), (morning.Code, morning.Source, Cell(sheet, _nurse, D(10, 12), AttendanceHalf.Afternoon).Code));
        Assert.Equal(ErrorType.BusinessRule, (await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Error!.Type);

        // Không duyệt phải ghi lý do, ô giữ nguyên; chỉ người đề nghị hủy được.
        ActAs(_nurse);
        var study = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 13), AttendanceCorrectionPart.Afternoon, "H", "Đi học (giả lập)"), CancellationToken.None));
        var meeting = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 14), AttendanceCorrectionPart.Morning, "HN", "Hội nghị (giả lập)"), CancellationToken.None));
        ActAs(_keeper);
        Assert.Equal(ErrorType.Validation, (await Attendance.RejectCorrectionAsync(study.Id, new AttendanceDecisionRequest(" "), CancellationToken.None)).Error!.Type);
        var rejected = Ok(await Attendance.RejectCorrectionAsync(study.Id, new AttendanceDecisionRequest("Chưa có quyết định cử đi học (giả lập)"), CancellationToken.None));
        Assert.Equal((AttendanceCorrectionStatus.Rejected, "Chưa có quyết định cử đi học (giả lập)"), (rejected.Status, rejected.DecisionNote));
        Assert.Equal("X", Cell(Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)), _nurse, D(10, 13), AttendanceHalf.Afternoon).Code);
        Assert.Equal(ErrorType.NotFound, (await Attendance.CancelCorrectionAsync(meeting.Id, CancellationToken.None)).Error!.Type);
        ActAs(_nurse);
        Assert.Equal(AttendanceCorrectionStatus.Cancelled, Ok(await Attendance.CancelCorrectionAsync(meeting.Id, CancellationToken.None)).Status);
        Assert.Equal(ErrorType.BusinessRule, (await Attendance.CancelCorrectionAsync(meeting.Id, CancellationToken.None)).Error!.Type);

        var me = Ok(await Attendance.MeAsync(null, null, CancellationToken.None));
        Assert.Equal(
            [AttendanceCorrectionStatus.Approved, AttendanceCorrectionStatus.Rejected, AttendanceCorrectionStatus.Cancelled],
            me.Corrections.OrderBy(c => c.Date).Select(c => c.Status));
        Assert.Equal("CT", me.Days.Single(d => d.Date == D(10, 12)).Afternoon);
    }

    [Fact]
    public async Task Correction_NotSelfApproved_OtherKeeperDecides_HrDecidesKeepersOnly()
    {
        // Quyết định 88: không ai duyệt đề nghị của chính mình; người chấm công khác của khoa duyệt; Phòng TCCB duyệt đề nghị của người
        // chấm công khoa/phòng (khoa chỉ có một người chấm công vẫn có người duyệt), không duyệt đề nghị của nhân viên.
        SetToday(10, 14);
        var second = _ctx.AddUser("chamcong2.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        await CreateWardSheetAsync();
        var trip = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.WholeDay, "CT", "Đi công tác (giả lập)"), CancellationToken.None));
        Assert.Equal((true, false), (trip.CanCancel, trip.CanDecide));
        Assert.False(Ok(await Attendance.ListCorrectionsAsync(AttendanceCorrectionStatus.Pending, CancellationToken.None)).Single().CanDecide);
        var own = Fail(await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal((ErrorType.BusinessRule, "attendance.correction.own"), (own.Type, own.Code));
        Assert.Contains("Phòng TCCB", own.Message, StringComparison.Ordinal);
        Assert.Equal("attendance.correction.own",
            Fail(await Attendance.RejectCorrectionAsync(trip.Id, new AttendanceDecisionRequest("Tự không duyệt"), CancellationToken.None)).Code);
        var study = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 13), AttendanceCorrectionPart.Afternoon, "H", "Đi học (giả lập)"), CancellationToken.None));
        ActAs(_nurse);
        var nurseTrip = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.WholeDay, "CT", "Đi công tác (giả lập)"), CancellationToken.None));

        ActAs(_hr);
        var forHr = Ok(await Attendance.ListCorrectionsAsync(AttendanceCorrectionStatus.Pending, CancellationToken.None))
            .ToDictionary(c => c.Id, c => c.CanDecide);
        Assert.Equal((true, true, false), (forHr[trip.Id], forHr[study.Id], forHr[nurseTrip.Id]));
        Assert.Equal(ErrorType.Forbidden, Fail(await Attendance.ApproveCorrectionAsync(nurseTrip.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Type);
        var approved = Ok(await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal((AttendanceCorrectionStatus.Approved, "tccb.chamcong Demo"), (approved.Status, approved.DecidedByName));
        ActAs(_keeper);
        Assert.Equal("CT", Cell(Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)), _keeper, D(10, 12), AttendanceHalf.Afternoon).Code);

        // Người chấm công thứ hai của khoa duyệt đề nghị của người chấm công kia (và của nhân viên).
        ActAs(second);
        var forSecond = Ok(await Attendance.ListCorrectionsAsync(AttendanceCorrectionStatus.Pending, CancellationToken.None));
        Assert.All(forSecond, c => Assert.True(c.CanDecide));
        var rejected = Ok(await Attendance.RejectCorrectionAsync(study.Id, new AttendanceDecisionRequest("Chưa có quyết định cử đi học (giả lập)"), CancellationToken.None));
        Assert.Equal(AttendanceCorrectionStatus.Rejected, rejected.Status);
        Ok(await Attendance.ApproveCorrectionAsync(nurseTrip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
    }

    [Fact]
    public async Task CorrectionApproval_DayApprovedAsLeaveAfterRequest_Blocked_RejectStillPossible()
    {
        SetToday(10, 14);
        await CreateWardSheetAsync();
        ActAs(_nurse);
        var trip = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.Afternoon, "CT", "Đi công tác buổi chiều (giả lập)"), CancellationToken.None));

        // Đơn nghỉ phép ngày 12/10 được duyệt sau khi gửi đề nghị: ô là P khóa, người chấm công không duyệt đề nghị ghi vào ô đó được.
        ApproveLeave(_nurse, D(10, 12), D(10, 12), 1m);
        ActAs(_keeper);
        var blocked = (await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Error!;
        Assert.Equal((ErrorType.BusinessRule, "attendance.on_leave"), (blocked.Type, blocked.Code));
        Assert.Equal(AttendanceCorrectionStatus.Pending, _ctx.Store.AttendanceCorrections.Single().Status);
        Assert.Empty(_ctx.Store.AttendanceSheets.Single().Marks);
        var afternoon = Cell(Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)), _nurse, D(10, 12), AttendanceHalf.Afternoon);
        Assert.Equal(("P", true), (afternoon.Code, afternoon.Locked));

        // Không duyệt (ghi lý do) vẫn được, đề nghị không treo mãi.
        var rejected = Ok(await Attendance.RejectCorrectionAsync(
            trip.Id, new AttendanceDecisionRequest("Ngày này đã duyệt nghỉ phép (giả lập)"), CancellationToken.None));
        Assert.Equal(AttendanceCorrectionStatus.Rejected, rejected.Status);
    }

    [Fact]
    public async Task CorrectionApproval_NeedsSheetStillAtDepartment_WithTheStaffMember_ApprovedSheetKeepsSnapshotForMe()
    {
        SetToday(10, 14);
        ActAs(_nurse);
        var trip = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 12), AttendanceCorrectionPart.WholeDay, "CT", "Đi công tác (giả lập)"), CancellationToken.None));
        // Câu báo nêu rõ bảng nào (tháng, khoa, kỳ 21 → 20, ngày của đề nghị), người nào và cách làm từng bước.
        const string which =
            "bảng chấm công tháng 10/2026 của Khoa Nội (giả lập) (kỳ 21/09/2026–20/10/2026, là bảng chứa ngày 12/10/2026 của đề nghị)";
        ActAs(_keeper);
        var missing = Fail(await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal("attendance.sheet.not_found", missing.Code);
        Assert.Equal(
            $"Chưa có {which}. Cách làm: mở Bảng chấm công, chọn tháng 10/2026 và Khoa Nội (giả lập), bấm Tạo bảng chấm công, rồi duyệt lại đề nghị.",
            missing.Message);

        var sheet = await CreateWardSheetAsync();
        Ok(await Attendance.RemoveMemberAsync(sheet.Id, _nurse.Id, CancellationToken.None));
        var notMember = Fail(await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal("attendance.not_member", notMember.Code);
        Assert.Equal(
            $"dieuduong.a Demo không có trên {which}. Cách làm: mở bảng chấm công tháng 10/2026 của Khoa Nội (giả lập), bấm Thêm nhân viên (ngay "
            + "dưới bảng), gõ họ tên, chọn dieuduong.a Demo, bấm Thêm, rồi duyệt lại đề nghị. Nếu dieuduong.a Demo không làm ở Khoa Nội (giả lập) "
            + "trong kỳ này thì bấm Không duyệt và ghi lý do.",
            notMember.Message);
        Ok(await Attendance.AddMemberAsync(sheet.Id, _nurse.Id, CancellationToken.None));
        Ok(await Attendance.SubmitAsync(sheet.Id, CancellationToken.None));
        var locked = Fail(await Attendance.ApproveCorrectionAsync(trip.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal("attendance.sheet.locked", locked.Code);
        Assert.Equal(
            $"Không ghi được vào {which} vì bảng đã gửi Phòng TCCB hoặc đã duyệt. Cách làm: nhờ Phòng TCCB bấm Trả lại khoa, rồi duyệt lại đề "
            + "nghị; nếu không sửa nữa thì bấm Không duyệt và ghi lý do.",
            locked.Message);
        Assert.Equal(AttendanceCorrectionStatus.Pending, _ctx.Store.AttendanceCorrections.Single().Status);

        // Bảng đã duyệt: công của tôi theo số liệu lúc duyệt (đơn nghỉ duyệt sau không đổi bảng đã duyệt).
        ActAs(_hr);
        Ok(await Attendance.ApproveAsync(sheet.Id, CancellationToken.None));
        ApproveLeave(_nurse, D(10, 19), D(10, 19), 1m);
        ActAs(_nurse);
        var me = Ok(await Attendance.MeAsync(2026, 10, CancellationToken.None));
        Assert.Equal((AttendanceSheetStatus.Approved, "X"), (me.SheetStatus, me.Days.Single(d => d.Date == D(10, 19)).Morning));
    }

    [Fact]
    public async Task CorrectionApproval_DayFrom21st_BelongsToNextMonthSheet_MessageNamesThatSheetAndPeriod()
    {
        // Kỳ chấm công 21 → 20: ngày 24/08 thuộc bảng tháng 09 (21/08–20/09), không thuộc bảng tháng 08 (21/07–20/08). Có bảng tháng 08
        // vẫn chưa duyệt được; câu báo chỉ đúng bảng cần tạo (tháng ghi hai chữ số như trên màn hình).
        SetToday(8, 25);
        ActAs(_nurse);
        var late = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(8, 24), AttendanceCorrectionPart.Morning, "CT", "Đi công tác (giả lập)"), CancellationToken.None));
        ActAs(_keeper);
        Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 8), CancellationToken.None));
        var missing = Fail(await Attendance.ApproveCorrectionAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal("attendance.sheet.not_found", missing.Code);
        Assert.StartsWith(
            "Chưa có bảng chấm công tháng 09/2026 của Khoa Nội (giả lập) (kỳ 21/08/2026–20/09/2026, là bảng chứa ngày 24/08/2026 của đề nghị).",
            missing.Message, StringComparison.Ordinal);
        Assert.Contains("chọn tháng 09/2026 và Khoa Nội (giả lập)", missing.Message, StringComparison.Ordinal);

        // Tạo bảng tháng 09 thì duyệt được, ô ghi vào bảng tháng 09. Bảng đã gửi Phòng TCCB: làm đúng câu báo (Phòng TCCB Trả lại khoa,
        // duyệt lại) thì được.
        var sheet = Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 9), CancellationToken.None));
        Ok(await Attendance.SubmitAsync(sheet.Id, CancellationToken.None));
        Assert.Equal(
            "attendance.sheet.locked",
            Fail(await Attendance.ApproveCorrectionAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Code);
        ActAs(_hr);
        Ok(await Attendance.ReturnAsync(sheet.Id, new AttendanceReturnRequest("Bổ sung đề nghị sửa công (giả lập)"), CancellationToken.None));
        ActAs(_keeper);
        Ok(await Attendance.ApproveCorrectionAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        var september = Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 9, CancellationToken.None));
        Assert.Equal("CT", Cell(september, _nurse, D(8, 24), AttendanceHalf.Morning).Code);
    }

    [Fact]
    public async Task Export_KeeperOwnDepartment_HrWholeHospital_TotalsFollowCurrentCatalog_OthersCannot()
    {
        var sheet = await CreateWardSheetAsync();
        Ok(await Attendance.SetMarksAsync(sheet.Id, new AttendanceMarksRequest(
            [new(_nurse.Id, D(10, 12), AttendanceHalf.Morning, "T"), new(_nurse.Id, D(10, 12), AttendanceHalf.Afternoon, "T")]), CancellationToken.None));
        var exports = _ctx.CreateAttendanceExportService();

        // Người chấm công tải bảng của khoa mình: một khối, ô và tổng như trên màn hình, đủ danh mục ký hiệu cho công thức.
        var file = Ok(await exports.ExportSheetAsync(_ward.Id, 2026, 10, CancellationToken.None));
        Assert.Equal(("bang-cham-cong-2026-10-noi.xlsx", AttendanceExportService.ContentType), (file.FileName, file.ContentType));
        var workbook = _ctx.AttendanceWorkbooks.Last!;
        Assert.Equal((2026, 10, 33), (workbook.Year, workbook.Month, workbook.Symbols.Count));
        var block = workbook.Blocks.Single();
        Assert.Equal(("Khoa Nội (giả lập)", AttendanceSheetStatus.Draft, 30, 2), (block.DepartmentName, block.Status, block.Days.Count, block.Rows.Count));
        var nurse = block.Rows.Single(r => r.FullName == _nurse.FullName);
        var monday = AttendanceGrid.Index(D(9, 21), D(10, 12), AttendanceHalf.Morning);
        Assert.Equal((60, "T", "T", 1m), (nurse.Cells.Count, nurse.Cells[monday], nurse.Cells[monday + 1], nurse.Totals.Duty24));

        // Nhân viên, người chấm công khoa khác không tải được; khoa khác chưa có bảng thì không có gì để tải.
        ActAs(_nurse);
        Assert.Equal(ErrorType.Forbidden, (await exports.ExportSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await exports.ExportMonthAsync(2026, 10, CancellationToken.None)).Error!.Type);
        ActAs(_surgeryHead);
        Assert.Equal(ErrorType.Forbidden, (await exports.ExportSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await exports.ExportSheetAsync(_surgery.Id, 2026, 10, CancellationToken.None)).Error!.Type);
        Assert.Equal("attendance.export.empty", (await exports.ExportMonthAsync(2026, 10, CancellationToken.None)).Error!.Code);
        Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_surgery.Id, 2026, 10), CancellationToken.None));
        Assert.Equal(["Khoa Ngoại (giả lập)"], Blocks(Ok(await exports.ExportMonthAsync(2026, 10, CancellationToken.None))));

        // Phòng TCCB tải toàn viện: mỗi khoa có bảng một khối, theo tên khoa. Bảng đã duyệt giữ ô lúc duyệt; cột tổng tính theo danh mục
        // hiện tại (khớp công thức trong file).
        ActAs(_keeper);
        Ok(await Attendance.SubmitAsync(sheet.Id, CancellationToken.None));
        ActAs(_hr);
        Ok(await Attendance.ApproveAsync(sheet.Id, CancellationToken.None));
        var t = Ok(await Attendance.ListSymbolsAsync(CancellationToken.None)).Single(s => s.Code == "T");
        Ok(await Attendance.UpdateSymbolAsync(
            t.Id, new AttendanceSymbolRequest(null, t.Name, AttendanceCategory.DutyShift, false, t.Family, t.DayKind, t.SortOrder), CancellationToken.None));
        file = Ok(await exports.ExportMonthAsync(2026, 10, CancellationToken.None));
        Assert.Equal("bang-cham-cong-2026-10.xlsx", file.FileName);
        Assert.Equal(["Khoa Ngoại (giả lập)", "Khoa Nội (giả lập)"], Blocks(file));
        var approved = _ctx.AttendanceWorkbooks.Last!.Blocks[1];
        Assert.Equal(AttendanceSheetStatus.Approved, approved.Status);
        Assert.Equal((0m, 1m), (approved.Rows.Single(r => r.FullName == _nurse.FullName).Totals.Duty24, approved.Rows.Single(r => r.FullName == _nurse.FullName).Totals.DutyShift));
    }

    [Fact]
    public async Task SearchStaff_KeeperFindsStaffOfAnyDepartment_NoDeviceAccounts_StaffCannotSearch()
    {
        ActAs(_keeper);
        var found = Ok(await Attendance.SearchStaffAsync("truongkhoa", CancellationToken.None));
        Assert.Equal((_surgeryHead.Id, "Khoa Ngoại (giả lập)"), (found.Single().UserId, found.Single().DepartmentName));
        var all = Ok(await Attendance.SearchStaffAsync(null, CancellationToken.None));
        Assert.DoesNotContain(all, s => s.FullName.Contains("kiosk", StringComparison.OrdinalIgnoreCase) || s.FullName.Contains("manhinh", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(all, s => s.UserId == _nurse.Id);

        // Người đã bỏ ra khỏi bảng: tìm rồi thêm lại được.
        var sheet = await CreateWardSheetAsync();
        sheet = Ok(await Attendance.RemoveMemberAsync(sheet.Id, _nurse.Id, CancellationToken.None));
        var nurse = Ok(await Attendance.SearchStaffAsync(_nurse.UserName, CancellationToken.None)).Single();
        Assert.Contains(Ok(await Attendance.AddMemberAsync(sheet.Id, nurse.UserId, CancellationToken.None)).Rows, r => r.UserId == _nurse.Id);

        ActAs(_nurse);
        Assert.Equal(ErrorType.Forbidden, (await Attendance.SearchStaffAsync("a", CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Staff_AdministratorAndStaffWithScreenRole_AreStaff_ScreenOnlyAccountsAreNot()
    {
        // Vai trò Quản trị hệ thống có mọi quyền, kể cả quyền màn hình: người có vai trò này vẫn là nhân viên của khoa chính (trước đây
        // bị bỏ khỏi bảng chấm công như tài khoản màn hình); nhân viên được gán thêm vai trò màn hình cũng vậy. Tài khoản chỉ có quyền
        // màn hình (kể cả màn hình điểm danh, màn hình phòng họp) thì không.
        var admin = _ctx.AddUser("quantri.noi", SystemRoles.Administrator, departmentId: _ward.Id);
        var nurseWithScreen = _ctx.AddUser("dieuduong.manhinh", SystemRoles.Nurse, departmentId: _ward.Id);
        nurseWithScreen.SetRoles([_ctx.RoleByCode(SystemRoles.Nurse).Id, _ctx.RoleByCode(SystemRoles.AttendanceStation).Id]);
        var station = _ctx.AddUser("diemdanh.noi", SystemRoles.AttendanceStation, departmentId: _ward.Id);
        var meetingScreen = _ctx.AddUser("phonghop.noi", SystemRoles.MeetingScreen, departmentId: _ward.Id);

        var sheet = await CreateWardSheetAsync();
        Assert.Equal([_keeper.Id, _nurse.Id, nurseWithScreen.Id, admin.Id], sheet.Rows.Select(r => r.UserId));

        // Tài khoản Quản trị hệ thống chuyển về khoa sau khi đã có bảng: "Cập nhật nhân viên của khoa" thêm vào.
        var laterAdmin = _ctx.AddUser("quantri2.noi", SystemRoles.Administrator, departmentId: _ward.Id);
        sheet = Ok(await Attendance.RefreshMembersAsync(sheet.Id, CancellationToken.None));
        Assert.Equal([_keeper.Id, _nurse.Id, nurseWithScreen.Id, admin.Id, laterAdmin.Id], sheet.Rows.Select(r => r.UserId));

        // Ô tìm "Thêm nhân viên": thấy người có vai trò Quản trị hệ thống, không thấy tài khoản chỉ có quyền màn hình.
        var all = Ok(await Attendance.SearchStaffAsync(null, CancellationToken.None)).Select(s => s.UserId).ToList();
        Assert.Contains(admin.Id, all);
        Assert.Contains(nurseWithScreen.Id, all);
        Assert.DoesNotContain(station.Id, all);
        Assert.DoesNotContain(meetingScreen.Id, all);
    }

    private List<string> Blocks(AttendanceExportFile file)
    {
        Assert.NotEmpty(file.Content);
        return [.. _ctx.AttendanceWorkbooks.Last!.Blocks.Select(b => b.DepartmentName)];
    }
}
