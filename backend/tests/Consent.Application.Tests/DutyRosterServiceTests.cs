using Consent.Application.Attendance;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Attendance;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Lịch trực (quyết định 81c): người lập lịch của khoa lập lịch tháng (nhân viên mặc định của khoa, ký hiệu trực đổi biến thể theo ngày),
/// gửi Phòng KHTH duyệt hoặc trả lại có lý do; không duyệt được khi trùng ngày với lịch trực khác đã duyệt; lịch đã duyệt điền vào bảng
/// chấm công; đổi trực (người kia đồng ý, Phòng KHTH duyệt); lịch trực toàn viện, in PDF, xuất Excel. Dữ liệu giả lập.
/// </summary>
public sealed class DutyRosterServiceTests
{
    private const string Leaders = "Trực lãnh đạo (giả lập)";
    private const string WardName = "Khoa Nội (giả lập)";
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _surgery;
    private readonly User _head;
    private readonly User _planner;
    private readonly User _nurseA;
    private readonly User _nurseB;
    private readonly User _keeper;
    private readonly User _kiosk;
    private readonly User _surgeon;
    private readonly User _surgeryHead;
    private readonly User _khth;

    public DutyRosterServiceTests()
    {
        // Thứ Ba 01/12/2026, 09:00 giờ Việt Nam; 10/12 là ngày lễ (giả lập).
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
        _ward = _ctx.AddDepartment("NOI", WardName);
        _surgery = _ctx.AddDepartment("NGOAI", "Khoa Ngoại (giả lập)");
        _head = _ctx.AddUser("truongkhoa.noi", SystemRoles.DepartmentHead, departmentId: _ward.Id);
        _planner = _ctx.AddUser("laplich.noi", SystemRoles.DutyPlanner, departmentId: _ward.Id);
        _nurseA = _ctx.AddUser("dieuduong.a", SystemRoles.Nurse, departmentId: _ward.Id);
        _nurseB = _ctx.AddUser("dieuduong.b", SystemRoles.Nurse, departmentId: _ward.Id);
        _keeper = _ctx.AddUser("chamcong.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        _kiosk = _ctx.AddUser("kiosk.noi", SystemRoles.Kiosk, departmentId: _ward.Id);
        _surgeon = _ctx.AddUser("bacsi.ngoai", SystemRoles.Doctor, departmentId: _surgery.Id);
        _surgeryHead = _ctx.AddUser("truongkhoa.ngoai", SystemRoles.DepartmentHead, departmentId: _surgery.Id);
        _khth = _ctx.AddUser("khth.lichtruc", SystemRoles.DutyOffice);
        _ctx.Store.AttendanceSymbols.AddRange(AttendanceSymbol.CreateDefaults(_ctx.Clock.UtcNow));
        _ctx.Store.AttendanceHolidays.Add(AttendanceHoliday.Create(D(10), "Ngày lễ (giả lập)", _ctx.Clock.UtcNow));
    }

    private static CancellationToken None => CancellationToken.None;

    private DutyRosterService Duty => _ctx.CreateDutyRosterService();

    private AttendanceService Attendance => _ctx.CreateAttendanceService();

    private static DateOnly D(int day) => new(2026, 12, day);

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

    private static void Ok(Result result)
    {
        if (result.IsFailure)
        {
            throw new Xunit.Sdk.XunitException($"{result.Error!.Code}: {result.Error.Message}");
        }
    }

    private static Error Fail(Result result) => result.IsFailure ? result.Error! : throw new Xunit.Sdk.XunitException("Mong đợi lỗi.");

    /// <summary>Trường bị báo lỗi của lỗi kiểm tra dữ liệu.</summary>
    private static string Field(Error error)
    {
        Assert.Equal(ErrorType.Validation, error.Type);
        return Assert.Single(error.FieldErrors!).Key;
    }

    private DutyCreateRosterRequest Ward(int year, int month) => new(_ward.Id, null, year, month);

    private static DutyCreateRosterRequest Hospital(string title) => new(null, title, 2026, 12);

    private static DutyEntryRequest Cell(User user, int day, string? code) => new(user.Id, D(day), code);

    private static DutyEntriesRequest Cells(params DutyEntryRequest[] cells) => new(cells);

    private static DutySwapCreateRequest Swap(DutyRosterDto roster, User counterpart, params int[] days) =>
        new(roster.Id, counterpart.Id, [.. days.Select(D)], "Việc gia đình (giả lập)");

    private static string? Code(DutyRosterDto roster, User user, int day) => roster.Rows.Single(r => r.UserId == user.Id).Codes[day - 1];

    private async Task<DutyRosterDto> WardRosterAsync()
    {
        ActAs(_planner);
        return Ok(await Duty.CreateAsync(Ward(2026, 12), None));
    }

    private async Task<DutyRosterDto> SetAsync(DutyRosterDto roster, params DutyEntryRequest[] cells) =>
        Ok(await Duty.SetEntriesAsync(roster.Id, Cells(cells), None));

    /// <summary>Lịch khoa Nội tháng 12/2026 đã được Phòng KHTH duyệt (người dùng hiện tại là Phòng KHTH).</summary>
    private async Task<DutyRosterDto> ApprovedWardRosterAsync(params DutyEntryRequest[] cells)
    {
        var roster = await WardRosterAsync();
        await SetAsync(roster, cells);
        Ok(await Duty.SubmitAsync(roster.Id, None));
        ActAs(_khth);
        return Ok(await Duty.ApproveAsync(roster.Id, None));
    }

    /// <summary>Lịch trực toàn viện tháng 12/2026 đã duyệt, gồm những người có ô (người dùng hiện tại là Phòng KHTH).</summary>
    private async Task<DutyRosterDto> ApprovedHospitalRosterAsync(string title, params DutyEntryRequest[] cells)
    {
        ActAs(_khth);
        var roster = Ok(await Duty.CreateAsync(Hospital(title), None));
        foreach (var userId in cells.Select(c => c.UserId).Distinct())
        {
            Ok(await Duty.AddMemberAsync(roster.Id, userId, None));
        }

        await SetAsync(roster, cells);
        return Ok(await Duty.ApproveAsync(roster.Id, None));
    }

    private async Task<AttendanceMeDto> MeAsync() => Ok(await Attendance.MeAsync(2026, 12, None));

    private static AttendanceMeDayDto Day(AttendanceMeDto me, int day) => me.Days.Single(d => d.Date == D(day));

    private static AttendanceCellDto SheetCell(AttendanceSheetDto sheet, User user, int day, AttendanceHalf half) =>
        sheet.Rows.Single(r => r.UserId == user.Id).Cells[AttendanceGrid.Index(sheet.FromDate, D(day), half)];

    [Fact]
    public async Task Create_PlannerOfDepartment_DefaultStaff_OncePerMonth_HospitalRosterOnlyByKhth()
    {
        var roster = await WardRosterAsync();

        Assert.Equal((DutyRosterKind.Department, WardName, DutyRosterStatus.Draft), (roster.Kind, roster.Name, roster.Status));
        Assert.Equal((D(1), D(31)), (roster.FromDate, roster.ToDate));
        Assert.Equal(31, roster.Days.Count);
        Assert.Equal((AttendanceDayKind.Weekday, AttendanceDayKind.Weekend, AttendanceDayKind.Holiday), (roster.Days[0].Kind, roster.Days[4].Kind, roster.Days[9].Kind));

        // Nhân viên mặc định: tài khoản có khoa chính là khoa này, trừ tài khoản thiết bị (kiosk); người khoa khác không có.
        Assert.Equal([_keeper.Id, _nurseA.Id, _nurseB.Id, _planner.Id, _head.Id], roster.Rows.Select(r => r.UserId));
        Assert.All(roster.Rows, r => Assert.True(r.Codes.Count == 31 && r.Codes.All(c => c is null)));
        Assert.Equal(("dieuduong.a Demo", WardName), (roster.Rows[1].FullName, roster.Rows[1].DepartmentName));
        Assert.True(roster is { CanEdit: true, CanSubmit: true, CanDelete: true, CanApprove: false, CanReturn: false, CanRename: false, CanRequestSwap: false });

        // Mỗi khoa mỗi tháng một lịch; tháng sai; người lập lịch khoa khác, nhân viên không lập được.
        Assert.Equal("duty.roster.exists", Fail(await Duty.CreateAsync(Ward(2026, 12), None)).Code);
        Assert.Equal("month", Field(Fail(await Duty.CreateAsync(Ward(2026, 13), None))));
        ActAs(_surgeryHead);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.CreateAsync(Ward(2027, 1), None)).Type);
        ActAs(_nurseA);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.CreateAsync(Ward(2027, 1), None)).Type);

        // Trưởng khoa có quyền lập lịch của khoa mình.
        ActAs(_head);
        Assert.Equal(2027, Ok(await Duty.CreateAsync(Ward(2027, 1), None)).Year);

        // Lịch trực toàn viện: chỉ Phòng KHTH; tên bắt buộc, không trùng trong tháng (không phân biệt hoa thường), không có nhân viên mặc định.
        ActAs(_planner);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.CreateAsync(Hospital("Trực tăng cường (giả lập)"), None)).Type);
        ActAs(_khth);
        var leaders = Ok(await Duty.CreateAsync(Hospital("  " + Leaders + "  "), None));
        Assert.Equal((DutyRosterKind.Hospital, Leaders, null), (leaders.Kind, leaders.Name, leaders.DepartmentId));
        Assert.Empty(leaders.Rows);
        Assert.True(leaders is { CanEdit: true, CanSubmit: false, CanApprove: true, CanRename: true, CanDelete: true });
        Assert.Equal("duty.roster.title_exists", Fail(await Duty.CreateAsync(Hospital(Leaders.ToUpperInvariant()), None)).Code);
        Assert.Equal("title", Field(Fail(await Duty.CreateAsync(Hospital("   "), None))));
        Assert.Equal(Leaders, Ok(await Duty.CreateAsync(new DutyCreateRosterRequest(null, Leaders, 2027, 1), None)).Name);

        // Lịch chưa xếp ngày nào: không gửi, không duyệt được.
        ActAs(_planner);
        Assert.Equal("duty.roster.state", Fail(await Duty.SubmitAsync(roster.Id, None)).Code);
        ActAs(_khth);
        Assert.Equal("duty.roster.state", Fail(await Duty.ApproveAsync(leaders.Id, None)).Code);
    }

    [Fact]
    public async Task SetEntries_ResolvesVariantByDay_OnlyDutyAndRestCodes_AllOrNothing_LastWins()
    {
        var roster = await WardRosterAsync();

        // 01/12 thứ Ba: t → T; 05/12 thứ Bảy: T → T1; 10/12 ngày lễ: n → N2; b1 → B1; HC ngày thường giữ HC; T16 không có biến thể.
        roster = await SetAsync(
            roster,
            Cell(_nurseA, 1, "t"),
            Cell(_nurseA, 5, "T"),
            Cell(_nurseA, 10, "n"),
            Cell(_nurseA, 2, "b1"),
            Cell(_nurseB, 3, "HC"),
            Cell(_nurseB, 4, "T16"),
            Cell(_nurseB, 6, "hc"),
            Cell(_nurseB, 12, " "));
        Assert.Equal(["T", "B1", null, null, "T1"], Enumerable.Range(1, 5).Select(d => Code(roster, _nurseA, d)));
        Assert.Equal("N2", Code(roster, _nurseA, 10));
        Assert.Equal(("HC", "T16", "HC", null), (Code(roster, _nurseB, 3), Code(roster, _nurseB, 4), Code(roster, _nurseB, 6), Code(roster, _nurseB, 12)));

        // Ký hiệu đi làm (X), phép (P), không có trong danh mục; ngày ngoài tháng; người không có trên lịch: báo lỗi, không ghi ô nào.
        DutyEntryRequest[] wrong =
        [
            Cell(_nurseA, 7, "X"),
            Cell(_nurseA, 7, "P"),
            Cell(_nurseA, 7, "ZZ"),
            new(_nurseA.Id, new DateOnly(2026, 11, 30), "N"),
            Cell(_surgeon, 7, "N"),
        ];
        foreach (var bad in wrong)
        {
            Assert.Equal("cells", Field(Fail(await Duty.SetEntriesAsync(roster.Id, Cells(Cell(_nurseB, 8, "N"), bad), None))));
        }

        Assert.Equal("cells", Field(Fail(await Duty.SetEntriesAsync(roster.Id, Cells(), None))));
        Assert.Equal("cells", Field(Fail(await Duty.SetEntriesAsync(roster.Id, new DutyEntriesRequest(null), None))));
        Assert.Null(Code(Ok(await Duty.GetAsync(roster.Id, None)), _nurseB, 8));

        // Cùng ô ghi hai lần thì lấy lần sau; để trống là xóa ô.
        roster = await SetAsync(roster, Cell(_nurseA, 8, "N"), Cell(_nurseA, 8, "đ"), Cell(_nurseA, 1, null));
        Assert.Equal(("Đ", null), (Code(roster, _nurseA, 8), Code(roster, _nurseA, 1)));

        // Nhân viên không thấy lịch nháp; Phòng KHTH thấy nhưng không sửa lịch của khoa; trưởng khoa sửa được.
        ActAs(_nurseA);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.SetEntriesAsync(roster.Id, Cells(Cell(_nurseA, 9, "N")), None)).Type);
        ActAs(_khth);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.SetEntriesAsync(roster.Id, Cells(Cell(_nurseA, 9, "N")), None)).Type);
        ActAs(_head);
        Assert.Equal("N", Code(await SetAsync(roster, Cell(_nurseA, 9, "N")), _nurseA, 9));
    }

    [Fact]
    public async Task SubmitApprove_FillsTimesheetBothHalves_ManualMarkWins_VariantFollowsTimesheetHolidays()
    {
        var roster = await WardRosterAsync();
        roster = await SetAsync(roster, Cell(_nurseA, 3, "N"), Cell(_nurseA, 4, "B1"), Cell(_nurseA, 9, "Đ"), Cell(_nurseA, 10, "T"), Cell(_nurseB, 3, "Đ"));
        Assert.Equal("T2", Code(roster, _nurseA, 10));

        roster = Ok(await Duty.SubmitAsync(roster.Id, None));
        Assert.Equal((DutyRosterStatus.Submitted, "laplich.noi Demo"), (roster.Status, roster.SubmittedByName));
        Assert.True(roster is { CanEdit: false, CanSubmit: false, CanDelete: false, CanApprove: false });
        Assert.Equal("duty.roster.locked", Fail(await Duty.SetEntriesAsync(roster.Id, Cells(Cell(_nurseA, 5, "T")), None)).Code);
        Assert.Equal("duty.roster.state", Fail(await Duty.SubmitAsync(roster.Id, None)).Code);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.ApproveAsync(roster.Id, None)).Type);
        ActAs(_head);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.ApproveAsync(roster.Id, None)).Type);

        // Lịch chưa duyệt chưa điền vào bảng chấm công.
        ActAs(_nurseA);
        Assert.Equal("X", Day(await MeAsync(), 3).Morning);

        ActAs(_khth);
        Assert.Equal(new DutyCountsDto(0, 0, 1), Ok(await Duty.CountsAsync(None)));
        roster = Ok(await Duty.ApproveAsync(roster.Id, None));
        Assert.Equal((DutyRosterStatus.Approved, "khth.lichtruc Demo"), (roster.Status, roster.ApprovedByName));
        Assert.True(roster is { CanApprove: false, CanReturn: true, CanEdit: false });
        Assert.Equal("duty.roster.state", Fail(await Duty.ApproveAsync(roster.Id, None)).Code);
        Assert.Equal(new DutyCountsDto(0, 0, 0), Ok(await Duty.CountsAsync(None)));

        // Lịch đã duyệt điền cả hai buổi vào công của tôi; ngày lễ thêm sau khi duyệt thì ký hiệu theo lịch của bảng chấm công (Đ → Đ2).
        _ctx.Store.AttendanceHolidays.Add(AttendanceHoliday.Create(D(9), "Ngày nghỉ bù lễ (giả lập)", _ctx.Clock.UtcNow));
        ActAs(_nurseA);
        var me = await MeAsync();
        Assert.Equal(("N", "N"), (Day(me, 3).Morning, Day(me, 3).Afternoon));
        Assert.Equal(("B1", "B1"), (Day(me, 4).Morning, Day(me, 4).Afternoon));
        Assert.Equal(("Đ2", "T2", "X"), (Day(me, 9).Morning, Day(me, 10).Afternoon, Day(me, 2).Morning));

        // Bảng chấm công của khoa: ô theo lịch trực có nguồn Duty; người chấm công ghi tay thì ô ghi tay được giữ.
        ActAs(_keeper);
        var sheet = Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 12), None));
        Assert.Equal(new AttendanceCellDto("N", AttendanceCellSource.Duty, false), SheetCell(sheet, _nurseA, 3, AttendanceHalf.Afternoon));
        Assert.Equal("Đ", SheetCell(sheet, _nurseB, 3, AttendanceHalf.Morning).Code);
        sheet = Ok(await Attendance.SetMarksAsync(
            sheet.Id, new AttendanceMarksRequest([new(_nurseA.Id, D(4), AttendanceHalf.Morning, "X")]), None));
        Assert.Equal(("X", AttendanceCellSource.Manual), (SheetCell(sheet, _nurseA, 4, AttendanceHalf.Morning).Code, SheetCell(sheet, _nurseA, 4, AttendanceHalf.Morning).Source));
        Assert.Equal(("B1", AttendanceCellSource.Duty), (SheetCell(sheet, _nurseA, 4, AttendanceHalf.Afternoon).Code, SheetCell(sheet, _nurseA, 4, AttendanceHalf.Afternoon).Source));
    }

    [Fact]
    public async Task Approve_BlockedByOverlapWithOtherApprovedRoster_ReturnWithReason_FixAndApprove()
    {
        await ApprovedHospitalRosterAsync(Leaders, Cell(_head, 3, "T"));

        var roster = await WardRosterAsync();
        roster = await SetAsync(roster, Cell(_head, 3, "N"), Cell(_nurseA, 3, "Đ"));
        var conflict = Assert.Single(roster.Conflicts);
        Assert.Equal((_head.Id, D(3), "N", Leaders, "T"), (conflict.UserId, conflict.Date, conflict.Code, conflict.OtherRosterName, conflict.OtherCode));
        Ok(await Duty.SubmitAsync(roster.Id, None));

        ActAs(_khth);
        Assert.Single(Ok(await Duty.GetAsync(roster.Id, None)).Conflicts);
        var error = Fail(await Duty.ApproveAsync(roster.Id, None));
        Assert.Equal("duty.roster.conflict", error.Code);
        Assert.Contains("truongkhoa.noi Demo ngày 03/12 đã có T ở lịch " + Leaders, error.Message, StringComparison.Ordinal);

        // Trả lại phải ghi lý do; lịch về nháp; lịch nháp không trả lại được.
        Assert.Equal("reason", Field(Fail(await Duty.ReturnAsync(roster.Id, new DutyReturnRequest(" "), None))));
        roster = Ok(await Duty.ReturnAsync(roster.Id, new DutyReturnRequest(" Trùng lịch trực lãnh đạo (giả lập) "), None));
        Assert.Equal(
            (DutyRosterStatus.Draft, "Trùng lịch trực lãnh đạo (giả lập)", "khth.lichtruc Demo"), (roster.Status, roster.ReturnReason, roster.ReturnedByName));
        Assert.Equal("duty.roster.state", Fail(await Duty.ReturnAsync(roster.Id, new DutyReturnRequest("Lý do (giả lập)"), None)).Code);

        // Người lập lịch sửa cho hết trùng, gửi lại; Phòng KHTH duyệt.
        ActAs(_planner);
        roster = await SetAsync(roster, Cell(_head, 3, null));
        Assert.Empty(roster.Conflicts);
        Ok(await Duty.SubmitAsync(roster.Id, None));
        ActAs(_khth);
        Assert.Equal(DutyRosterStatus.Approved, Ok(await Duty.ApproveAsync(roster.Id, None)).Status);
    }

    [Fact]
    public async Task Return_ApprovedRoster_VoidsPendingSwaps_StopsTimesheetFill()
    {
        var roster = await ApprovedWardRosterAsync(Cell(_nurseA, 3, "N"), Cell(_nurseB, 4, "N"));
        ActAs(_nurseA);
        Assert.Equal("N", Day(await MeAsync(), 3).Morning);
        var swap = Ok(await Duty.CreateSwapAsync(Swap(roster, _nurseB, 3, 4), None));

        ActAs(_khth);
        roster = Ok(await Duty.ReturnAsync(roster.Id, new DutyReturnRequest("Sửa lịch (giả lập)"), None));
        Assert.Equal((DutyRosterStatus.Draft, null, null), (roster.Status, roster.ApprovedByName, roster.ApprovedAtUtc));
        var voided = _ctx.Store.DutySwapRequests.Single(s => s.Id == swap.Id);
        Assert.Equal((DutySwapStatus.Cancelled, DutyRosterService.VoidedByReturnNote), (voided.Status, voided.DecisionNote));

        // Lịch về nháp: không điền vào bảng chấm công, nhân viên không còn thấy lịch.
        ActAs(_nurseA);
        Assert.Equal("X", Day(await MeAsync(), 3).Morning);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.GetAsync(roster.Id, None)).Type);
        Assert.Empty(Ok(await Duty.MyMonthAsync(2026, 12, None)).Days);
    }

    [Fact]
    public async Task Swap_RequestAcceptApprove_RosterAndTimesheetFollow_CountsAndActions()
    {
        var roster = await ApprovedWardRosterAsync(Cell(_nurseA, 3, "N"), Cell(_nurseB, 4, "Đ"), Cell(_nurseB, 7, "N"));

        ActAs(_nurseA);
        var mine = Ok(await Duty.MyMonthAsync(2026, 12, None));
        Assert.Equal([(D(3), "N", WardName)], mine.Days.Select(d => (d.Date, d.Code, d.RosterName)));
        Assert.Equal([roster.Id], mine.Rosters.Select(r => r.RosterId));
        Assert.True(Ok(await Duty.GetAsync(roster.Id, None)).CanRequestSwap);

        var swap = Ok(await Duty.CreateSwapAsync(Swap(roster, _nurseB, 4, 3), None));
        Assert.Equal(DutySwapStatus.PendingCounterpart, swap.Status);
        Assert.Equal([new DutySwapItemDto(D(3), "N", null), new DutySwapItemDto(D(4), null, "Đ")], swap.Items);
        Assert.Equal(
            (WardName, 2026, 12, "dieuduong.a Demo", "dieuduong.b Demo", "Việc gia đình (giả lập)"),
            (swap.RosterName, swap.Year, swap.Month, swap.RequesterName, swap.CounterpartName, swap.Reason));
        Assert.True(swap is { CanCancel: true, CanAccept: false, CanDecline: false, CanApprove: false });

        // Người được đề nghị thấy đề nghị chờ mình trả lời, đồng ý.
        ActAs(_nurseB);
        Assert.Equal(new DutyCountsDto(1, 0, 0), Ok(await Duty.CountsAsync(None)));
        Assert.True(Assert.Single(Ok(await Duty.ListSwapsAsync(2026, 12, None))) is { CanAccept: true, CanDecline: true, CanCancel: false });
        Assert.Equal(DutySwapStatus.PendingApproval, Ok(await Duty.AcceptSwapAsync(swap.Id, None)).Status);
        Assert.Equal(new DutyCountsDto(0, 0, 0), Ok(await Duty.CountsAsync(None)));

        // Người khác trên lịch không thấy đề nghị; người đề nghị không tự duyệt được.
        ActAs(_keeper);
        Assert.Empty(Ok(await Duty.ListSwapsAsync(2026, 12, None)));
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.CancelSwapAsync(swap.Id, None)).Type);
        ActAs(_nurseA);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.ApproveSwapAsync(swap.Id, new DutySwapNoteRequest(null), None)).Type);

        // Phòng KHTH thấy mọi đề nghị của tháng, duyệt: lịch đổi theo.
        ActAs(_khth);
        Assert.Equal(new DutyCountsDto(0, 1, 0), Ok(await Duty.CountsAsync(None)));
        Assert.True(Assert.Single(Ok(await Duty.ListSwapsAsync(2026, 12, None))) is { CanApprove: true, CanReject: true });
        var approved = Ok(await Duty.ApproveSwapAsync(swap.Id, new DutySwapNoteRequest("Đồng ý (giả lập)"), None));
        Assert.Equal((DutySwapStatus.Approved, "khth.lichtruc Demo", "Đồng ý (giả lập)"), (approved.Status, approved.DecidedByName, approved.DecisionNote));
        Assert.True(approved is { CanApprove: false, CanReject: false, CanCancel: false });
        Assert.Equal("duty.swap.state", Fail(await Duty.ApproveSwapAsync(swap.Id, new DutySwapNoteRequest(null), None)).Code);

        roster = Ok(await Duty.GetAsync(roster.Id, None));
        Assert.Equal((null, "Đ", "N", null, "N"), (Code(roster, _nurseA, 3), Code(roster, _nurseA, 4), Code(roster, _nurseB, 3), Code(roster, _nurseB, 4), Code(roster, _nurseB, 7)));
        ActAs(_nurseB);
        var me = await MeAsync();
        Assert.Equal(("N", "N", "X"), (Day(me, 3).Morning, Day(me, 3).Afternoon, Day(me, 4).Morning));
        ActAs(_nurseA);
        Assert.Equal(("X", "Đ"), (Day(await MeAsync(), 3).Morning, Day(await MeAsync(), 4).Afternoon));
    }

    [Fact]
    public async Task ApproveSwap_RosterCellsChangedSinceRequest_Blocked_RejectNeedsReason()
    {
        var roster = await ApprovedWardRosterAsync(Cell(_nurseA, 3, "N"), Cell(_nurseB, 4, "N"));
        ActAs(_nurseA);
        var swap = Ok(await Duty.CreateSwapAsync(Swap(roster, _nurseB, 3), None));
        ActAs(_nurseB);
        Ok(await Duty.AcceptSwapAsync(swap.Id, None));

        // Lịch đã đổi bằng đường khác sau khi đề nghị (ô ngày 03/12 khác lúc đề nghị): không duyệt được.
        _ctx.Store.DutyRosters.Single(r => r.Id == roster.Id).Swap(_nurseA.Id, _nurseB.Id, [D(3)], _khth.Id, _ctx.Clock.UtcNow);
        ActAs(_khth);
        var error = Fail(await Duty.ApproveSwapAsync(swap.Id, new DutySwapNoteRequest(null), None));
        Assert.Equal("duty.swap.changed", error.Code);
        Assert.Contains("03/12/2026", error.Message, StringComparison.Ordinal);
        Assert.Equal(DutySwapStatus.PendingApproval, _ctx.Store.DutySwapRequests.Single().Status);

        // Không duyệt phải ghi lý do; đề nghị đã xử lý không xử lý lại được.
        Assert.Equal("note", Field(Fail(await Duty.RejectSwapAsync(swap.Id, new DutySwapNoteRequest(null), None))));
        var rejected = Ok(await Duty.RejectSwapAsync(swap.Id, new DutySwapNoteRequest("Lịch đã đổi (giả lập)"), None));
        Assert.Equal((DutySwapStatus.Rejected, "Lịch đã đổi (giả lập)"), (rejected.Status, rejected.DecisionNote));
        Assert.Equal("duty.swap.state", Fail(await Duty.RejectSwapAsync(swap.Id, new DutySwapNoteRequest("Lần hai (giả lập)"), None)).Code);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.RejectSwapAsync(Guid.NewGuid(), new DutySwapNoteRequest("Lý do (giả lập)"), None)).Type);
    }

    [Fact]
    public async Task CreateSwap_Validations_PendingOverlap_DeclineAndCancel()
    {
        var draft = await WardRosterAsync();
        await SetAsync(draft, Cell(_nurseA, 3, "N"), Cell(_nurseA, 8, "N"), Cell(_nurseB, 8, "N"));

        // Lịch chưa duyệt: người lập lịch (có trên lịch) chưa đề nghị đổi được; nhân viên không thấy lịch.
        Assert.Equal("duty.swap.roster", Fail(await Duty.CreateSwapAsync(Swap(draft, _nurseB, 3), None)).Code);
        ActAs(_nurseA);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.CreateSwapAsync(Swap(draft, _nurseB, 3), None)).Type);
        ActAs(_planner);
        Ok(await Duty.SubmitAsync(draft.Id, None));
        ActAs(_khth);
        var roster = Ok(await Duty.ApproveAsync(draft.Id, None));
        Assert.Equal("duty.swap.member", Fail(await Duty.CreateSwapAsync(Swap(roster, _nurseB, 3), None)).Code);

        ActAs(_nurseA);
        (DutySwapCreateRequest Request, string Field)[] invalid =
        [
            (Swap(roster, _nurseA, 3), "counterpartUserId"),
            (Swap(roster, _surgeon, 3), "counterpartUserId"),
            (Swap(roster, _nurseB), "dates"),
            (new DutySwapCreateRequest(roster.Id, _nurseB.Id, [new DateOnly(2027, 1, 3)], "Lý do (giả lập)"), "dates"),
            (Swap(roster, _nurseB, 5), "dates"),
            (Swap(roster, _nurseB, 8), "dates"),
            (new DutySwapCreateRequest(roster.Id, _nurseB.Id, [D(3)], "  "), "reason"),
        ];
        foreach (var (request, field) in invalid)
        {
            Assert.Equal(field, Field(Fail(await Duty.CreateSwapAsync(request, None))));
        }

        // Ngày đã có đề nghị đang chờ của một trong hai người: không đề nghị thêm.
        var first = Ok(await Duty.CreateSwapAsync(Swap(roster, _nurseB, 3), None));
        ActAs(_keeper);
        Assert.Equal("duty.swap.pending", Fail(await Duty.CreateSwapAsync(Swap(roster, _nurseA, 3), None)).Code);

        // Chỉ người được đề nghị trả lời, chỉ người đề nghị rút; không đồng ý kèm ý kiến.
        ActAs(_nurseA);
        Assert.Equal("duty.swap.state", Fail(await Duty.AcceptSwapAsync(first.Id, None)).Code);
        ActAs(_nurseB);
        Assert.Equal("duty.swap.state", Fail(await Duty.CancelSwapAsync(first.Id, None)).Code);
        var declined = Ok(await Duty.DeclineSwapAsync(first.Id, new DutySwapNoteRequest("Bận việc (giả lập)"), None));
        Assert.Equal((DutySwapStatus.Declined, "Bận việc (giả lập)"), (declined.Status, declined.AnswerNote));
        Assert.Equal("duty.swap.state", Fail(await Duty.AcceptSwapAsync(first.Id, None)).Code);

        // Đề nghị đã xong không còn giữ ngày; người đề nghị rút đề nghị còn chờ.
        ActAs(_keeper);
        var second = Ok(await Duty.CreateSwapAsync(Swap(roster, _nurseA, 3), None));
        Assert.Equal("duty.swap.state", Fail(await Duty.AcceptSwapAsync(second.Id, None)).Code);
        Assert.Equal(DutySwapStatus.Cancelled, Ok(await Duty.CancelSwapAsync(second.Id, None)).Status);
        Assert.Equal("duty.swap.state", Fail(await Duty.CancelSwapAsync(second.Id, None)).Code);
        ActAs(_nurseA);
        Assert.Equal("duty.swap.state", Fail(await Duty.AcceptSwapAsync(second.Id, None)).Code);
        Assert.Equal(2, Ok(await Duty.ListSwapsAsync(2026, 12, None)).Count);
    }

    [Fact]
    public async Task Swap_ReceiverAlreadyOnOtherApprovedRoster_BlockedAtRequestAndAtApproval()
    {
        await ApprovedHospitalRosterAsync(Leaders, Cell(_head, 4, "T"));
        var roster = await ApprovedWardRosterAsync(Cell(_nurseA, 4, "N"), Cell(_nurseA, 8, "N"));

        // Trưởng khoa ngày 04/12 đã trực lãnh đạo: không nhận thêm ô trực của khoa ngày đó.
        ActAs(_nurseA);
        var error = Fail(await Duty.CreateSwapAsync(Swap(roster, _head, 4), None));
        Assert.Equal("duty.swap.conflict", error.Code);
        Assert.StartsWith("truongkhoa.noi Demo ngày 04/12/2026 đã có T ở lịch " + Leaders, error.Message, StringComparison.Ordinal);

        // Đề nghị lập trước, lịch toàn viện khác có người nhận cùng ngày được duyệt sau: Phòng KHTH không duyệt được đổi trực.
        var swap = Ok(await Duty.CreateSwapAsync(Swap(roster, _head, 8), None));
        ActAs(_head);
        Ok(await Duty.AcceptSwapAsync(swap.Id, None));
        await ApprovedHospitalRosterAsync("Trực tăng cường (giả lập)", Cell(_head, 8, "T"));
        Assert.Equal("duty.swap.conflict", Fail(await Duty.ApproveSwapAsync(swap.Id, new DutySwapNoteRequest(null), None)).Code);
        Assert.Equal("N", Code(Ok(await Duty.GetAsync(roster.Id, None)), _nurseA, 8));
    }

    [Fact]
    public async Task ListAndGet_VisibilityByRole()
    {
        var roster = await WardRosterAsync();
        await SetAsync(roster, Cell(_nurseA, 3, "N"));
        ActAs(_khth);
        var leaders = Ok(await Duty.CreateAsync(Hospital(Leaders), None));

        // Phòng KHTH: mọi khoa/phòng (khoa chưa lập lịch vẫn có dòng), mọi lịch toàn viện, lập được lịch toàn viện.
        var all = Ok(await Duty.ListAsync(2026, 12, None));
        Assert.Equal(["Khoa Ngoại (giả lập)", WardName], all.Departments.Select(d => d.Name));
        Assert.True(all.Departments[0] is { RosterId: null, CanCreate: false });
        Assert.Equal((roster.Id, DutyRosterStatus.Draft, 5, 1), (all.Departments[1].RosterId, all.Departments[1].Status, all.Departments[1].MemberCount, all.Departments[1].EntryCount));
        Assert.Equal([leaders.Id], all.Hospital.Select(h => h.RosterId));
        Assert.True(all.CanCreateHospital);
        Assert.Equal(ErrorType.Validation, Fail(await Duty.ListAsync(2026, 0, None)).Type);

        // Người lập lịch: khoa của mình; lịch toàn viện chưa duyệt không thấy.
        ActAs(_planner);
        var planner = Ok(await Duty.ListAsync(2026, 12, None));
        Assert.Equal([roster.Id], planner.Departments.Select(d => d.RosterId));
        Assert.Empty(planner.Hospital);
        Assert.False(planner.CanCreateHospital);
        Ok(await Duty.AddMemberAsync(roster.Id, _surgeon.Id, None));

        // Nhân viên: lịch khoa chưa duyệt chỉ có dòng tên khoa, không mở được.
        ActAs(_nurseA);
        Assert.Null(Assert.Single(Ok(await Duty.ListAsync(2026, 12, None)).Departments).RosterId);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.GetAsync(roster.Id, None)).Type);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.GetAsync(leaders.Id, None)).Type);

        // Khoa chưa lập lịch: người lập lịch của khoa có nút lập lịch.
        ActAs(_surgeryHead);
        Assert.True(Assert.Single(Ok(await Duty.ListAsync(2026, 12, None)).Departments).CanCreate);

        ActAs(_planner);
        Ok(await Duty.SubmitAsync(roster.Id, None));
        ActAs(_khth);
        Ok(await Duty.ApproveAsync(roster.Id, None));
        Ok(await Duty.AddMemberAsync(leaders.Id, _surgeon.Id, None));
        await SetAsync(leaders, Cell(_surgeon, 5, "T"));
        Ok(await Duty.ApproveAsync(leaders.Id, None));

        // Lịch đã duyệt: nhân viên khoa xem (không sửa, không thấy ô trùng), lịch toàn viện mọi người xem; người khoa khác xem khi có tên trên lịch.
        ActAs(_nurseA);
        var seen = Ok(await Duty.GetAsync(roster.Id, None));
        Assert.True(seen is { CanEdit: false, CanSubmit: false, CanApprove: false, CanReturn: false, CanDelete: false, CanRename: false, CanRequestSwap: true });
        Assert.Empty(seen.Conflicts);
        Assert.Equal(roster.Id, Assert.Single(Ok(await Duty.ListAsync(2026, 12, None)).Departments).RosterId);
        Assert.Equal([Leaders], Ok(await Duty.ListAsync(2026, 12, None)).Hospital.Select(h => h.Name));
        Assert.Equal("T1", Code(Ok(await Duty.GetAsync(leaders.Id, None)), _surgeon, 5));
        ActAs(_surgeon);
        Assert.Equal(WardName, Ok(await Duty.GetAsync(roster.Id, None)).Name);
        Assert.True(Ok(await Duty.GetAsync(leaders.Id, None)) is { CanEdit: false, CanRequestSwap: false });

        // Người lập lịch khoa xem được lịch toàn viện đã duyệt nhưng không sửa được: chỉ Phòng KHTH sửa lịch toàn viện.
        ActAs(_planner);
        Assert.True(Ok(await Duty.GetAsync(leaders.Id, None)) is { CanEdit: false, CanDelete: false, CanRename: false, CanReturn: false });
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.SetEntriesAsync(leaders.Id, Cells(Cell(_surgeon, 6, "T")), None)).Type);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.AddMemberAsync(leaders.Id, _nurseA.Id, None)).Type);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.RenameAsync(leaders.Id, new DutyTitleRequest("Trực lãnh đạo (đổi tên)"), None)).Type);

        // Tài khoản thiết bị không dùng lịch trực.
        ActAs(_kiosk);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.ListAsync(2026, 12, None)).Type);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.GetAsync(leaders.Id, None)).Type);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.CountsAsync(None)).Type);
    }

    [Fact]
    public async Task Hospital_ApprovedRostersByDay_PdfForDirector_Excel_OnlyKhth()
    {
        await ApprovedHospitalRosterAsync(Leaders, Cell(_head, 3, "T"));
        await ApprovedWardRosterAsync(Cell(_nurseA, 3, "N"), Cell(_nurseB, 3, "B1"), Cell(_nurseA, 5, "Đ"));
        ActAs(_surgeryHead);
        var waiting = Ok(await Duty.CreateAsync(new DutyCreateRosterRequest(_surgery.Id, null, 2026, 12), None));

        ActAs(_khth);
        var view = Ok(await Duty.GetHospitalAsync(2026, 12, None));
        Assert.Equal((2, 31, D(1), D(31)), (view.ApprovedCount, view.Days.Count, view.FromDate, view.ToDate));
        Assert.Empty(view.Days[0].Groups);
        var third = view.Days[2];
        Assert.Equal([Leaders, WardName], third.Groups.Select(g => g.Name));
        Assert.Equal([("truongkhoa.noi Demo", "T")], third.Groups[0].Duty.Select(p => (p.FullName, p.Code)));
        Assert.Equal([("dieuduong.a Demo", "N")], third.Groups[1].Duty.Select(p => (p.FullName, p.Code)));
        Assert.Equal([("dieuduong.b Demo", "B1")], third.Groups[1].Rest.Select(p => (p.FullName, p.Code)));
        Assert.Equal((AttendanceDayKind.Weekend, "Đ1"), (view.Days[4].Kind, Assert.Single(Assert.Single(view.Days[4].Groups).Duty).Code));
        Assert.Equal(AttendanceDayKind.Holiday, view.Days[9].Kind);
        var pending = Assert.Single(view.Pending);
        Assert.Equal((waiting.Id, "Khoa Ngoại (giả lập)", DutyRosterStatus.Draft), (pending.RosterId, pending.Name, pending.Status));

        // In để Giám đốc ký: mỗi ngày mỗi lịch một dòng, ngày không có lịch vẫn có dòng; cuối tuần, ngày lễ tô nền.
        var file = Ok(await Duty.HospitalPdfAsync(2026, 12, None));
        Assert.Equal(("application/pdf", "lich-truc-toan-vien-2026-12.pdf"), (file.ContentType, file.FileName));
        var document = _ctx.DutyPdf.Last;
        Assert.Equal(("LỊCH TRỰC TOÀN VIỆN THÁNG 12/2026", "Gồm 2 lịch trực đã được Phòng Kế hoạch tổng hợp duyệt"), (document.Title, document.Subtitle));
        Assert.True(document is { ShowGroup: true, ShowRest: true, StatusText: null, ApprovalText: null });
        Assert.Equal(["PHÒNG KẾ HOẠCH TỔNG HỢP", "GIÁM ĐỐC"], document.Signers);
        Assert.Equal("In lúc 09:00 01/12/2026 · khth.lichtruc Demo", document.PrintedText);
        Assert.Equal(32, document.Rows.Count);
        Assert.Equal(new DutyRosterDocumentRow("01/12", "Thứ Ba", false, string.Empty, string.Empty, string.Empty), document.Rows[0]);
        Assert.Equal(
            [
                new DutyRosterDocumentRow("03/12", "Thứ Năm", false, Leaders, "truongkhoa.noi Demo (T)", string.Empty),
                new DutyRosterDocumentRow("03/12", "Thứ Năm", false, WardName, "dieuduong.a Demo (N)", "dieuduong.b Demo (B1)"),
            ],
            document.Rows.Where(r => r.DateText == "03/12"));
        Assert.True(document.Rows.Single(r => r.DateText == "05/12").OffDay);
        Assert.True(document.Rows.Single(r => r.DateText == "10/12").OffDay);
        Assert.False(document.Rows.Single(r => r.DateText == "11/12").OffDay);

        // Excel: mỗi người mỗi ngày một dòng; lịch chưa duyệt ghi ở phần thông tin.
        var excel = Ok(await Duty.HospitalExcelAsync(2026, 12, None));
        Assert.Equal("lich-truc-toan-vien-2026-12.xlsx", excel.FileName);
        var writer = _ctx.XlsxWriter;
        Assert.Equal(["Ngày", "Thứ", "Lịch trực", "Họ và tên", "Chức danh", "Khoa/phòng", "Ký hiệu", "Loại"], writer.Headers);
        Assert.Equal(
            [
                (D(3), Leaders, "truongkhoa.noi Demo", "T", "Trực"),
                (D(3), WardName, "dieuduong.a Demo", "N", "Trực"),
                (D(3), WardName, "dieuduong.b Demo", "B1", "Nghỉ bù"),
                (D(5), WardName, "dieuduong.a Demo", "Đ1", "Trực"),
            ],
            writer.Rows.Select(r => ((DateOnly)r[0]!, (string)r[2]!, (string)r[3]!, (string)r[6]!, (string)r[7]!)));
        Assert.Equal("Thứ Năm", writer.Cell(0, "Thứ"));
        Assert.Equal(WardName, writer.Cell(0, "Khoa/phòng"));
        var properties = writer.Properties.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(("12/2026", "2"), (properties["Tháng"], properties["Lịch đã duyệt"]));
        Assert.Equal("Khoa Ngoại (giả lập) (đang lập)", properties["Lịch chưa duyệt (không có trong file)"]);

        // Chỉ Phòng KHTH xem, in, xuất lịch trực toàn viện.
        ActAs(_planner);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.GetHospitalAsync(2026, 12, None)).Type);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.HospitalPdfAsync(2026, 12, None)).Type);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.HospitalExcelAsync(2026, 12, None)).Type);
    }

    [Fact]
    public async Task RosterPdf_StatusTextUntilApproved_ApprovalLine_SignersByKind()
    {
        var roster = await WardRosterAsync();
        await SetAsync(roster, Cell(_nurseA, 3, "N"));
        var file = Ok(await Duty.RosterPdfAsync(roster.Id, None));
        Assert.Equal(("application/pdf", "lich-truc-2026-12.pdf"), (file.ContentType, file.FileName));
        var draft = _ctx.DutyPdf.Last;
        Assert.Equal(("LỊCH TRỰC THÁNG 12/2026", "Khoa/phòng: " + WardName, "BẢN NHÁP – CHƯA DUYỆT"), (draft.Title, draft.Subtitle, draft.StatusText));
        Assert.True(draft is { ShowGroup: false, ShowRest: false, ApprovalText: null });
        Assert.Equal(["NGƯỜI LẬP LỊCH", "TRƯỞNG KHOA/PHÒNG", "PHÒNG KẾ HOẠCH TỔNG HỢP"], draft.Signers);
        Assert.Equal(31, draft.Rows.Count);
        Assert.Equal(new DutyRosterDocumentRow("03/12", "Thứ Năm", false, null, "dieuduong.a Demo (N)", string.Empty), draft.Rows[2]);
        Assert.Equal(new DutyRosterDocumentRow("06/12", "Chủ nhật", true, null, string.Empty, null), draft.Rows[5]);

        // Có nghỉ bù thì có cột nghỉ bù; người trong ngày theo thứ tự trên lịch.
        await SetAsync(roster, Cell(_nurseB, 4, "B1"), Cell(_head, 3, "Đ"));
        Ok(await Duty.SubmitAsync(roster.Id, None));
        Ok(await Duty.RosterPdfAsync(roster.Id, None));
        var submitted = _ctx.DutyPdf.Last;
        Assert.Equal("ĐÃ GỬI – CHỜ PHÒNG KẾ HOẠCH TỔNG HỢP DUYỆT", submitted.StatusText);
        Assert.True(submitted.ShowRest);
        Assert.Equal(("dieuduong.a Demo (N)\ntruongkhoa.noi Demo (Đ)", string.Empty), (submitted.Rows[2].Duty, submitted.Rows[2].Rest));
        Assert.Equal((string.Empty, "dieuduong.b Demo (B1)"), (submitted.Rows[3].Duty, submitted.Rows[3].Rest));

        // Đã duyệt: không còn chữ "chưa duyệt", ghi người duyệt; nhân viên khoa in được, người khoa khác không.
        ActAs(_khth);
        Ok(await Duty.ApproveAsync(roster.Id, None));
        ActAs(_nurseB);
        Ok(await Duty.RosterPdfAsync(roster.Id, None));
        var approved = _ctx.DutyPdf.Last;
        Assert.Null(approved.StatusText);
        Assert.Equal("Phòng Kế hoạch tổng hợp duyệt lúc 09:00 01/12/2026: khth.lichtruc Demo.", approved.ApprovalText);
        Assert.Equal("In lúc 09:00 01/12/2026 · dieuduong.b Demo", approved.PrintedText);
        ActAs(_surgeon);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.RosterPdfAsync(roster.Id, None)).Type);

        // Lịch toàn viện: tên lịch, Phòng KHTH và Giám đốc ký.
        var leaders = await ApprovedHospitalRosterAsync(Leaders, Cell(_surgeon, 7, "T"));
        ActAs(_surgeon);
        Ok(await Duty.RosterPdfAsync(leaders.Id, None));
        var hospital = _ctx.DutyPdf.Last;
        Assert.Equal((Leaders, false), (hospital.Subtitle, hospital.ShowRest));
        Assert.Equal(["PHÒNG KẾ HOẠCH TỔNG HỢP", "GIÁM ĐỐC"], hospital.Signers);
        Assert.Equal("bacsi.ngoai Demo (T)", hospital.Rows[6].Duty);
    }

    [Fact]
    public async Task MyMonth_DaysFromEveryApprovedRoster_RostersToSwapOn()
    {
        await ApprovedWardRosterAsync(Cell(_nurseA, 9, "N"), Cell(_nurseA, 3, "Đ"));
        await ApprovedHospitalRosterAsync(Leaders, Cell(_nurseA, 5, "T"), Cell(_head, 6, "T"));

        ActAs(_nurseA);
        var mine = Ok(await Duty.MyMonthAsync(2026, 12, None));
        Assert.Equal((D(1), D(31)), (mine.FromDate, mine.ToDate));
        Assert.Equal(
            [(D(3), "Đ", WardName), (D(5), "T1", Leaders), (D(9), "N", WardName)],
            mine.Days.Select(d => (d.Date, d.Code, d.RosterName)));
        Assert.Equal([(DutyRosterKind.Department, WardName), (DutyRosterKind.Hospital, Leaders)], mine.Rosters.Select(r => (r.Kind, r.Name)));
        Assert.Empty(Ok(await Duty.MyMonthAsync(2027, 1, None)).Days);
        Assert.Equal("month", Field(Fail(await Duty.MyMonthAsync(2026, 0, None))));

        ActAs(_kiosk);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.MyMonthAsync(2026, 12, None)).Type);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.ListSwapsAsync(2026, 12, None)).Type);
    }

    [Fact]
    public async Task RenameAndDelete_DraftOnly_TitleUniqueIgnoringCase_SwapHistoryKept()
    {
        ActAs(_khth);
        var leaders = Ok(await Duty.CreateAsync(Hospital(Leaders), None));
        var extra = Ok(await Duty.CreateAsync(Hospital("Trực tăng cường (giả lập)"), None));
        Assert.Equal("duty.roster.title_exists", Fail(await Duty.RenameAsync(extra.Id, new DutyTitleRequest("trực lãnh đạo (giả lập)"), None)).Code);
        Assert.Equal("TRỰC TĂNG CƯỜNG (GIẢ LẬP)", Ok(await Duty.RenameAsync(extra.Id, new DutyTitleRequest(" TRỰC TĂNG CƯỜNG (GIẢ LẬP) "), None)).Name);
        Assert.Equal("title", Field(Fail(await Duty.RenameAsync(extra.Id, new DutyTitleRequest(new string('a', DutyRoster.TitleMaxLength + 1)), None))));
        Ok(await Duty.DeleteAsync(extra.Id, None));
        Assert.DoesNotContain(_ctx.Store.DutyRosters, r => r.Id == extra.Id);
        Assert.Equal(ErrorType.NotFound, Fail(await Duty.DeleteAsync(extra.Id, None)).Type);

        // Lịch đã duyệt: không đổi tên, không xóa được.
        Ok(await Duty.AddMemberAsync(leaders.Id, _head.Id, None));
        await SetAsync(leaders, Cell(_head, 3, "T"));
        Ok(await Duty.ApproveAsync(leaders.Id, None));
        Assert.Equal("duty.roster.locked", Fail(await Duty.RenameAsync(leaders.Id, new DutyTitleRequest("Tên mới (giả lập)"), None)).Code);
        Assert.Equal("duty.roster.locked", Fail(await Duty.DeleteAsync(leaders.Id, None)).Code);

        // Lịch khoa không có tên riêng; Phòng KHTH không xóa lịch của khoa.
        var ward = await WardRosterAsync();
        Assert.Equal("duty.roster.department", Fail(await Duty.RenameAsync(ward.Id, new DutyTitleRequest("Tên (giả lập)"), None)).Code);
        ActAs(_khth);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.DeleteAsync(ward.Id, None)).Type);

        // Lịch bị trả lại sau khi đã có đề nghị đổi trực: giữ lịch sử, không xóa được.
        ActAs(_planner);
        await SetAsync(ward, Cell(_nurseA, 3, "N"));
        Ok(await Duty.SubmitAsync(ward.Id, None));
        ActAs(_khth);
        Ok(await Duty.ApproveAsync(ward.Id, None));
        ActAs(_nurseA);
        Ok(await Duty.CreateSwapAsync(Swap(ward, _nurseB, 3), None));
        ActAs(_khth);
        Ok(await Duty.ReturnAsync(ward.Id, new DutyReturnRequest("Sửa lịch (giả lập)"), None));
        ActAs(_planner);
        Assert.Equal("duty.roster.history", Fail(await Duty.DeleteAsync(ward.Id, None)).Code);

        // Lịch nháp chưa có đề nghị: người lập lịch xóa được.
        var next = Ok(await Duty.CreateAsync(Ward(2027, 1), None));
        Ok(await Duty.DeleteAsync(next.Id, None));
        Assert.DoesNotContain(_ctx.Store.DutyRosters, r => r.Id == next.Id);
    }

    [Fact]
    public async Task Members_RemoveClearsDays_AddFromOtherDepartment_RefreshAddsNewStaffOnly_Reorder_SearchStaff()
    {
        var roster = await WardRosterAsync();
        await SetAsync(roster, Cell(_nurseB, 3, "N"), Cell(_nurseA, 4, "N"));

        // Bỏ người khỏi lịch: xóa luôn các ngày đã xếp của người đó.
        roster = Ok(await Duty.RemoveMemberAsync(roster.Id, _nurseB.Id, None));
        Assert.DoesNotContain(roster.Rows, r => r.UserId == _nurseB.Id);
        Assert.Equal(_nurseA.Id, Assert.Single(_ctx.Store.DutyRosters.Single(r => r.Id == roster.Id).Entries).UserId);
        Assert.Equal("userId", Field(Fail(await Duty.RemoveMemberAsync(roster.Id, _nurseB.Id, None))));

        // Người khoa khác (trực tăng cường) thêm vào cuối; thêm trùng, người không có thì báo lỗi.
        roster = Ok(await Duty.AddMemberAsync(roster.Id, _surgeon.Id, None));
        Assert.Equal((_surgeon.Id, "Khoa Ngoại (giả lập)"), (roster.Rows[^1].UserId, roster.Rows[^1].DepartmentName));
        Assert.Equal("userId", Field(Fail(await Duty.AddMemberAsync(roster.Id, _surgeon.Id, None))));
        Assert.Equal("userId", Field(Fail(await Duty.AddMemberAsync(roster.Id, Guid.NewGuid(), None))));

        // Cập nhật theo khoa: thêm nhân viên mới của khoa, người đã bỏ ra không thêm lại.
        var newcomer = _ctx.AddUser("dieuduong.c", SystemRoles.Nurse, departmentId: _ward.Id);
        roster = Ok(await Duty.RefreshMembersAsync(roster.Id, None));
        Assert.Equal([_keeper.Id, _nurseA.Id, _planner.Id, _head.Id, _surgeon.Id, newcomer.Id], roster.Rows.Select(r => r.UserId));

        // Đưa lại người đã bỏ ra: vào cuối, các ngày cũ không còn.
        roster = Ok(await Duty.AddMemberAsync(roster.Id, _nurseB.Id, None));
        Assert.Equal(_nurseB.Id, roster.Rows[^1].UserId);
        Assert.Null(Code(roster, _nurseB, 3));

        // Sắp lại thứ tự: phải gồm đúng những người trên lịch.
        var reversed = roster.Rows.Select(r => r.UserId).Reverse().ToList();
        Assert.Equal(reversed, Ok(await Duty.ReorderAsync(roster.Id, new DutyReorderRequest(reversed), None)).Rows.Select(r => r.UserId));
        Assert.Equal("userId", Field(Fail(await Duty.ReorderAsync(roster.Id, new DutyReorderRequest(reversed[1..]), None))));
        Assert.Equal("userId", Field(Fail(await Duty.ReorderAsync(roster.Id, new DutyReorderRequest(null), None))));

        // Lịch trực toàn viện không có nhân viên mặc định.
        ActAs(_khth);
        var leaders = Ok(await Duty.CreateAsync(Hospital(Leaders), None));
        Assert.Equal("duty.roster.hospital", Fail(await Duty.RefreshMembersAsync(leaders.Id, None)).Code);

        // Tìm nhân viên ở mọi khoa (không có tài khoản thiết bị): người lập lịch, Phòng KHTH; nhân viên không tìm được.
        var found = Ok(await Duty.SearchStaffAsync("noi", None));
        Assert.Equal(["chamcong.noi Demo", "laplich.noi Demo", "truongkhoa.noi Demo"], found.Select(s => s.FullName));
        Assert.All(found, s => Assert.Equal(WardName, s.DepartmentName));
        ActAs(_planner);
        Assert.Contains(Ok(await Duty.SearchStaffAsync("ngoai", None)), s => s.UserId == _surgeon.Id);
        ActAs(_nurseA);
        Assert.Equal(ErrorType.Forbidden, Fail(await Duty.SearchStaffAsync("noi", None)).Type);
    }

    [Fact]
    public async Task Push_SwapGoesToTheCounterpart_ThenToKhth_ThenTheResultToBoth()
    {
        var roster = await ApprovedWardRosterAsync(Cell(_nurseA, 3, "N"), Cell(_nurseB, 4, "Đ"));
        _ctx.DrainPushQueue();

        ActAs(_nurseA);
        var swap = Ok(await Duty.CreateSwapAsync(Swap(roster, _nurseB, 3), None));
        var asked = Assert.Single(_ctx.DrainPushQueue());
        Assert.Equal([_nurseB.Id], asked.UserIds);
        Assert.Equal(Domain.Notifications.PushTopics.Personnel, asked.Payload.Topic);
        Assert.Equal("dieuduong.a Demo đề nghị đổi trực với bạn ngày 03/12/2026. Mở phần mềm để trả lời.", asked.Payload.Body);
        Assert.Equal("/cham-cong/lich-truc", asked.Payload.Url);

        ActAs(_nurseB);
        Ok(await Duty.AcceptSwapAsync(swap.Id, None));
        var accepted = _ctx.DrainPushQueue();
        Assert.Equal([_nurseA.Id], accepted.Single(d => d.Payload.Title == "Đổi trực: người kia đã đồng ý").UserIds);
        Assert.Equal([_khth.Id], accepted.Single(d => d.Payload.Title == "Đổi trực chờ duyệt").UserIds);

        ActAs(_khth);
        Ok(await Duty.ApproveSwapAsync(swap.Id, new DutySwapNoteRequest(null), None));
        var approved = Assert.Single(_ctx.DrainPushQueue());
        Assert.Equal(new[] { _nurseA.Id, _nurseB.Id }.Order(), approved.UserIds.Order());
        Assert.Equal("Đổi trực đã được duyệt", approved.Payload.Title);
    }
}
