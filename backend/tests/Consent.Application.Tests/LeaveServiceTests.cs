using Consent.Application.Personnel;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Nghỉ phép năm (quyết định 78): làm đơn bằng tài khoản của mình, duyệt theo cấp và phạm vi khoa/phòng, Phòng Điều dưỡng với điều dưỡng
/// trưởng, Phòng TCCB xác nhận, Giám đốc duyệt đơn trình lên; số phép năm; hồ sơ nhân viên; xuất Đơn xin nghỉ phép năm. Dữ liệu giả lập.
/// </summary>
public sealed class LeaveServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _surgery;
    private readonly User _nurse;
    private readonly User _head;
    private readonly User _otherHead;
    private readonly User _nursingOffice;
    private readonly User _hr;
    private readonly User _director;

    public LeaveServiceTests()
    {
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
        _ward = _ctx.AddDepartment("NOI", "Khoa Nội (giả lập)");
        _surgery = _ctx.AddDepartment("NGOAI", "Khoa Ngoại (giả lập)");
        _nurse = _ctx.AddUser("dieuduong.a", SystemRoles.Nurse, departmentId: _ward.Id);
        _head = _ctx.AddUser("truongkhoa.noi", SystemRoles.DepartmentHead, departmentId: _ward.Id);
        _otherHead = _ctx.AddUser("truongkhoa.ngoai", SystemRoles.DepartmentHead, departmentId: _surgery.Id);
        _nursingOffice = _ctx.AddUser("phong.dieuduong", SystemRoles.NursingOffice);
        _hr = _ctx.AddUser("tccb", SystemRoles.LeaveHr);
        _director = _ctx.AddUser("giamdoc", SystemRoles.LeaveDirector);
    }

    private LeaveService Leave => _ctx.CreateLeaveService();

    private PersonnelService Personnel => _ctx.CreatePersonnelService();

    /// <summary>Đăng nhập bằng tài khoản: quyền theo vai trò của tài khoản (như access token).</summary>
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

    private async Task<LeaveRequestDto> SubmitAsync(User user, DateOnly from, DateOnly to, decimal days, string reason = "Việc gia đình (giả lập)")
    {
        ActAs(user);
        var result = await Leave.CreateAsync(new CreateLeaveRequest(from, to, days, reason), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private async Task<LeaveRequestDto> DecideAsync(User user, Guid id, bool approve, string? note = null)
    {
        ActAs(user);
        var result = await Leave.DecideAsync(id, new LeaveDecisionRequest(approve, note), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private async Task<IReadOnlyList<string>> AwaitingAsync(User user)
    {
        ActAs(user);
        var result = await Leave.ListAsync(new LeaveListQuery(), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return [.. result.Value.Items.Select(i => i.Number)];
    }

    [Fact]
    public async Task Staff_DepartmentHeadThenHr_Approved_BalanceCountsApprovedDays()
    {
        var leave = await SubmitAsync(_nurse, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), 2);
        Assert.Equal(("NP-2026-000001", LeaveStatus.PendingDepartment, "Khoa Nội (giả lập)"), (leave.Number, leave.Status, leave.DepartmentName));
        Assert.Equal([LeaveStep.Department, LeaveStep.Hr], leave.Steps.Select(s => s.Step));
        Assert.Equal(LeaveStepState.Current, leave.Steps[0].State);
        Assert.Equal((12m, 0m, 2m, 12m), (leave.Balance.Entitlement, leave.Balance.UsedDays, leave.Balance.PendingDays, leave.Balance.RemainingDays));
        Assert.Equal(new LeaveActionsDto(CanDecide: false, CanCancel: true, CanEscalate: false), leave.Actions);

        // Chỉ Ban phụ trách khoa của người làm đơn thấy đơn chờ duyệt.
        Assert.Equal(["NP-2026-000001"], await AwaitingAsync(_head));
        Assert.Empty(await AwaitingAsync(_otherHead));
        Assert.Empty(await AwaitingAsync(_hr));
        ActAs(_head);
        Assert.Equal(1, (await Leave.CountsAsync(CancellationToken.None)).Value.AwaitingMe);
        ActAs(_nurse);
        Assert.Equal(0, (await Leave.CountsAsync(CancellationToken.None)).Value.AwaitingMe);

        ActAs(_otherHead);
        var other = await Leave.DecideAsync(leave.Id, new LeaveDecisionRequest(true, null), CancellationToken.None);
        Assert.Equal((ErrorType.Forbidden, "Bạn không xem được đơn nghỉ phép này."), (other.Error!.Type, other.Error.Message));

        var agreed = await DecideAsync(_head, leave.Id, approve: true, "Khoa sắp xếp người thay (giả lập)");
        Assert.Equal(LeaveStatus.PendingHr, agreed.Status);
        Assert.Equal((LeaveStepState.Approved, "truongkhoa.noi Demo", "Khoa sắp xếp người thay (giả lập)"), (agreed.Steps[0].State, agreed.Steps[0].ActorName, agreed.Steps[0].Note));
        Assert.Equal(["NP-2026-000001"], await AwaitingAsync(_hr));

        var approved = await DecideAsync(_hr, leave.Id, approve: true);
        Assert.Equal(LeaveStatus.Approved, approved.Status);
        Assert.Equal((12m, 2m, 0m, 10m), (approved.Balance.Entitlement, approved.Balance.UsedDays, approved.Balance.PendingDays, approved.Balance.RemainingDays));

        ActAs(_nurse);
        var me = (await Leave.MeAsync(null, CancellationToken.None)).Value;
        Assert.Equal((2026, 10m, true), (me.Balance.Year, me.Balance.RemainingDays, me.CanRequest));
        Assert.Equal(LeaveStatus.Approved, me.Requests.Single().Status);
        Assert.Equal(("dieuduong.a Demo", "Khoa Nội (giả lập)", false), (me.Profile.FullName, me.Profile.DepartmentName, me.Profile.HasProfile));
    }

    [Fact]
    public async Task Create_Validation_PermissionOverlapAndPeriod()
    {
        ActAs(_nursingOffice);
        _ctx.CurrentUser.Permissions.Remove(Permissions.LeaveRequest);
        var forbidden = await Leave.CreateAsync(new CreateLeaveRequest(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7), 1, "x"), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, forbidden.Error!.Type);

        ActAs(_nurse);
        var missing = await Leave.CreateAsync(new CreateLeaveRequest(null, new DateOnly(2026, 12, 7), 1, "x"), CancellationToken.None);
        Assert.Equal(["Chọn ngày bắt đầu nghỉ."], missing.Error!.FieldErrors!["fromDate"]);
        var crossYear = await Leave.CreateAsync(new CreateLeaveRequest(new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 2), 2, "x"), CancellationToken.None);
        Assert.Equal(["Mỗi đơn chỉ nghỉ trong một năm: nghỉ qua năm mới thì làm hai đơn."], crossYear.Error!.FieldErrors!["toDate"]);
        var noReason = await Leave.CreateAsync(new CreateLeaveRequest(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7), 1, " "), CancellationToken.None);
        Assert.Equal(["Nhập lý do nghỉ phép."], noReason.Error!.FieldErrors!["reason"]);

        await SubmitAsync(_nurse, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 9), 3);
        var overlap = await Leave.CreateAsync(new CreateLeaveRequest(new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), 2, "x"), CancellationToken.None);
        Assert.Equal(
            ["Trùng ngày nghỉ với đơn NP-2026-000001 (từ 07/12/2026 đến 09/12/2026, chờ khoa/phòng duyệt)."],
            overlap.Error!.FieldErrors!["fromDate"]);

        // Đơn đã hủy không chặn đơn mới cùng ngày.
        var first = _ctx.Store.LeaveRequests.Single();
        Assert.True((await Leave.CancelAsync(first.Id, new LeaveReasonRequest(null), CancellationToken.None)).IsSuccess);
        Assert.True((await Leave.CreateAsync(new CreateLeaveRequest(new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), 2, "x"), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Approver_CannotDecideOwnRequest_NotInOwnQueue()
    {
        var own = await SubmitAsync(_head, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 14), 1);
        Assert.Empty(await AwaitingAsync(_head));

        var result = await Leave.DecideAsync(own.Id, new LeaveDecisionRequest(true, null), CancellationToken.None);
        Assert.Equal((ErrorType.Forbidden, "Người làm đơn không tự duyệt đơn của mình."), (result.Error!.Type, result.Error.Message));

        ActAs(_head);
        var notStep = await Leave.DecideAsync(own.Id, new LeaveDecisionRequest(true, null), CancellationToken.None);
        Assert.Equal("Người làm đơn không tự duyệt đơn của mình.", notStep.Error!.Message);

        ActAs(_hr);
        var hrTooEarly = await Leave.DecideAsync(own.Id, new LeaveDecisionRequest(true, null), CancellationToken.None);
        Assert.Equal("Đơn đang chờ khoa/phòng duyệt: bạn không có quyền duyệt cấp này.", hrTooEarly.Error!.Message);
    }

    [Fact]
    public async Task HeadNurse_NursingOfficeDisagrees_HrAdvises_DirectorDecides()
    {
        ActAs(_hr);
        var profile = await Personnel.UpdateProfileAsync(
            _nurse.Id, null, new UpdateEmployeeProfileRequest("dd-0007", "Điều dưỡng hạng III", "Điều dưỡng trưởng khoa", new DateOnly(2015, 3, 1), 12, LeaveTrack.HeadNurse), CancellationToken.None);
        Assert.True(profile.IsSuccess, profile.Error?.Message);
        Assert.Equal(("DD-0007", LeaveTrack.HeadNurse, 14m), (profile.Value.Profile.EmployeeCode, profile.Value.Profile.LeaveTrack, profile.Value.Balance.SuggestedDays));

        var leave = await SubmitAsync(_nurse, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 25), 5);
        Assert.Equal(LeaveTrack.HeadNurse, leave.Track);
        await DecideAsync(_head, leave.Id, approve: true);
        Assert.Equal([leave.Number], await AwaitingAsync(_nursingOffice));

        ActAs(_nursingOffice);
        var noReason = await Leave.DecideAsync(leave.Id, new LeaveDecisionRequest(false, null), CancellationToken.None);
        Assert.Equal(["Nhập lý do không đồng ý."], noReason.Error!.FieldErrors!["note"]);

        var disagreed = await DecideAsync(_nursingOffice, leave.Id, approve: false, "Cuối năm thiếu người (giả lập)");
        Assert.Equal((LeaveStatus.PendingHr, true), (disagreed.Status, disagreed.NeedsDirector));
        Assert.Equal([LeaveStep.Department, LeaveStep.Nursing, LeaveStep.Hr, LeaveStep.Director], disagreed.Steps.Select(s => s.Step));
        Assert.Equal(LeaveStepState.Declined, disagreed.Steps[1].State);

        var advised = await DecideAsync(_hr, leave.Id, approve: false, "Đề nghị nghỉ sau Tết (giả lập)");
        Assert.Equal(LeaveStatus.PendingDirector, advised.Status);
        Assert.Equal([leave.Number], await AwaitingAsync(_director));

        var approved = await DecideAsync(_director, leave.Id, approve: true);
        Assert.Equal(LeaveStatus.Approved, approved.Status);

        // Phòng Điều dưỡng xem được đơn của điều dưỡng trưởng (cả khi đã xong); Ban phụ trách khoa khác thì không.
        ActAs(_nursingOffice);
        var all = await Leave.ListAsync(new LeaveListQuery(View: LeaveView.All), CancellationToken.None);
        Assert.Equal([leave.Number], all.Value.Items.Select(i => i.Number));
        ActAs(_otherHead);
        Assert.Empty((await Leave.ListAsync(new LeaveListQuery(View: LeaveView.All), CancellationToken.None)).Value.Items);
    }

    [Fact]
    public async Task DepartmentDeclines_RequesterEscalates_OverlapCheckedAgain()
    {
        var leave = await SubmitAsync(_nurse, new DateOnly(2026, 12, 28), new DateOnly(2026, 12, 29), 2);
        var declined = await DecideAsync(_head, leave.Id, approve: false, "Khoa đông bệnh (giả lập)");
        Assert.Equal(LeaveStatus.Rejected, declined.Status);
        Assert.False(declined.Actions.CanEscalate);

        ActAs(_nurse);
        var mine = (await Leave.GetAsync(leave.Id, CancellationToken.None)).Value;
        Assert.True(mine.Actions.CanEscalate);
        ActAs(_head);
        var notOwner = await Leave.EscalateAsync(leave.Id, CancellationToken.None);
        Assert.Equal("Chỉ người làm đơn trình Giám đốc.", notOwner.Error!.Message);

        // Trong lúc đó người làm đơn đã làm đơn khác trùng ngày: không trình Giám đốc được đơn cũ.
        var other = await SubmitAsync(_nurse, new DateOnly(2026, 12, 29), new DateOnly(2026, 12, 29), 1);
        var blocked = await Leave.EscalateAsync(leave.Id, CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, $"Trùng ngày nghỉ với đơn {other.Number} (từ 29/12/2026 đến 29/12/2026, chờ khoa/phòng duyệt)."), (blocked.Error!.Type, blocked.Error.Message));

        Assert.True((await Leave.CancelAsync(other.Id, new LeaveReasonRequest(null), CancellationToken.None)).IsSuccess);
        var escalated = await Leave.EscalateAsync(leave.Id, CancellationToken.None);
        Assert.True(escalated.IsSuccess, escalated.Error?.Message);
        Assert.Equal((LeaveStatus.PendingHr, true, true), (escalated.Value.Status, escalated.Value.NeedsDirector, escalated.Value.Escalated));

        await DecideAsync(_hr, leave.Id, approve: true);
        var done = await DecideAsync(_director, leave.Id, approve: true);
        Assert.Equal(LeaveStatus.Approved, done.Status);
    }

    [Fact]
    public async Task Cancel_HrCancelsApproved_RequesterCannotCancelOthers()
    {
        var leave = await SubmitAsync(_nurse, new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 2), 1);
        await DecideAsync(_head, leave.Id, approve: true);
        await DecideAsync(_hr, leave.Id, approve: true);

        ActAs(_head);
        var notOwner = await Leave.CancelAsync(leave.Id, new LeaveReasonRequest("x"), CancellationToken.None);
        Assert.Equal("Người làm đơn hoặc Phòng TCCB hủy đơn.", notOwner.Error!.Message);

        ActAs(_hr);
        var noReason = await Leave.CancelAsync(leave.Id, new LeaveReasonRequest(null), CancellationToken.None);
        Assert.Equal(["Nhập lý do hủy."], noReason.Error!.FieldErrors!["reason"]);
        var cancelled = await Leave.CancelAsync(leave.Id, new LeaveReasonRequest("Không nghỉ, đi làm bình thường (giả lập)"), CancellationToken.None);
        Assert.Equal(LeaveStatus.Cancelled, cancelled.Value.Status);
        Assert.Equal(0m, cancelled.Value.Balance.UsedDays);
    }

    [Fact]
    public async Task Staff_ListOnlyLeaveRequesters_ProfileCodeUnique_EntitlementOverride()
    {
        _ctx.AddUser("kiosk.tiepdon", SystemRoles.Kiosk);
        ActAs(_nurse);
        Assert.Equal(ErrorType.Forbidden, (await Personnel.ListStaffAsync(new StaffLeaveQuery(), CancellationToken.None)).Error!.Type);

        ActAs(_hr);
        var list = await Personnel.ListStaffAsync(new StaffLeaveQuery(Year: 2026, PageSize: 50), CancellationToken.None);
        Assert.True(list.IsSuccess, list.Error?.Message);
        var names = list.Value.Items.Select(r => r.Profile.UserName).ToList();
        Assert.Contains("dieuduong.a", names);
        Assert.DoesNotContain("kiosk.tiepdon", names);

        Assert.True((await Personnel.UpdateProfileAsync(_head.Id, null, new UpdateEmployeeProfileRequest("NV-1", null, null, null, null, null), CancellationToken.None)).IsSuccess);
        var duplicate = await Personnel.UpdateProfileAsync(_nurse.Id, null, new UpdateEmployeeProfileRequest(" nv-1 ", null, null, null, null, null), CancellationToken.None);
        Assert.Equal(["Mã nhân viên NV-1 đã dùng cho người khác."], duplicate.Error!.FieldErrors!["employeeCode"]);

        var set = await Personnel.SetEntitlementAsync(_nurse.Id, 2026, new SetLeaveEntitlementRequest(15.5m, "Cộng phép năm 2025 (giả lập)"), CancellationToken.None);
        Assert.Equal((15.5m, 12m, true), (set.Value.Balance.Entitlement, set.Value.Balance.SuggestedDays, set.Value.Balance.Overridden));
        var invalid = await Personnel.SetEntitlementAsync(_nurse.Id, 2026, new SetLeaveEntitlementRequest(12.2m, null), CancellationToken.None);
        Assert.Equal(["Số phép năm tính theo nửa ngày (0,5), từ 0 đến 99,5 ngày."], invalid.Error!.FieldErrors!["days"]);
        var cleared = await Personnel.SetEntitlementAsync(_nurse.Id, 2026, new SetLeaveEntitlementRequest(null, null), CancellationToken.None);
        Assert.Equal((12m, false), (cleared.Value.Balance.Entitlement, cleared.Value.Balance.Overridden));
        Assert.Empty(_ctx.Store.LeaveEntitlements);

        ActAs(_director);
        Assert.True((await Personnel.ListStaffAsync(new StaffLeaveQuery(), CancellationToken.None)).IsSuccess);
        var directorEdit = await Personnel.UpdateProfileAsync(_nurse.Id, null, new UpdateEmployeeProfileRequest(null, null, null, null, null, null), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, directorEdit.Error!.Type);
    }

    [Fact]
    public async Task ExportForms_OneSheetPerPerson_SignaturesNotesAndUnitNamesFromSettings()
    {
        _ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.HospitalParentAgency, "Sở Y tế (giả lập)", _ctx.Clock.UtcNow));
        _ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.HospitalName, "Bệnh viện (giả lập)", _ctx.Clock.UtcNow));
        var approved = await SubmitAsync(_nurse, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), 2, "Về quê (giả lập)");
        await DecideAsync(_head, approved.Id, approve: true);
        await DecideAsync(_hr, approved.Id, approve: true);
        var declined = await SubmitAsync(_nurse, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21), 0.5m, "Khám sức khỏe (giả lập)");
        await DecideAsync(_head, declined.Id, approve: false, "Trùng ca trực (giả lập)");
        var cancelled = await SubmitAsync(_nurse, new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 30), 1);
        Assert.True((await Leave.CancelAsync(cancelled.Id, new LeaveReasonRequest(null), CancellationToken.None)).IsSuccess);
        await SubmitAsync(_head, new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15), 1, "Việc riêng (giả lập)");

        // Nhân viên chỉ xuất đơn của mình.
        ActAs(_nurse);
        var others = await Personnel.ExportFormsAsync(new LeaveFormExportRequest(2026, [_nurse.Id, _head.Id]), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, others.Error!.Type);
        var own = await Personnel.ExportFormsAsync(new LeaveFormExportRequest(2026, [_nurse.Id]), CancellationToken.None);
        Assert.Equal("don-nghi-phep-2026-dieuduong.a.xlsx", own.Value.FileName);

        ActAs(_hr);
        var tooMany = await Personnel.ExportFormsAsync(
            new LeaveFormExportRequest(2026, [.. Enumerable.Range(0, PersonnelService.MaxExportPeople + 1).Select(_ => Guid.NewGuid())]), CancellationToken.None);
        Assert.Equal(["Mỗi lần xuất tối đa 100 người."], tooMany.Error!.FieldErrors!["userIds"]);

        var file = await Personnel.ExportFormsAsync(new LeaveFormExportRequest(2026, [_nurse.Id, _head.Id]), CancellationToken.None);
        Assert.True(file.IsSuccess, file.Error?.Message);
        Assert.Equal(("don-nghi-phep-2026.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), (file.Value.FileName, file.Value.ContentType));
        var document = _ctx.LeaveForms.Last!;
        Assert.Equal(("Sở Y tế (giả lập)", "Bệnh viện (giả lập)", 2026), (document.ParentAgency, document.HospitalName, document.Year));
        Assert.Equal(["dieuduong.a Demo", "truongkhoa.noi Demo"], document.Sheets.Select(s => s.SheetName));

        var nurse = document.Sheets[0];
        Assert.Equal(("Khoa Nội (giả lập)", 12m), (nurse.DepartmentName, nurse.Entitlement));
        Assert.Equal(2, nurse.Rows.Count);
        var first = nurse.Rows[0];
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7), 2m, "Về quê (giả lập)", "dieuduong.a Demo"), (first.RequestedOn, first.FromDate, first.Days, first.Reason, first.Requester));
        Assert.Equal("truongkhoa.noi Demo\n01/12/2026", first.DepartmentAgreed);
        Assert.Null(first.DepartmentDeclined);
        Assert.Null(first.Nursing);
        Assert.Equal("Xác nhận\ntccb Demo\n01/12/2026", first.Hr);
        Assert.Null(first.Director);
        Assert.Null(first.Notes);
        var second = nurse.Rows[1];
        Assert.Equal((0.5m, null, "truongkhoa.noi Demo\n01/12/2026"), (second.Days, second.DepartmentAgreed, second.DepartmentDeclined));
        Assert.Equal("Ban phụ trách khoa/phòng: Trùng ca trực (giả lập)", second.Notes);
        Assert.Equal("Chờ khoa/phòng duyệt", document.Sheets[1].Rows.Single().Notes);
    }

    [Theory]
    [InlineData("NV-01", "Nguyễn Văn A", "NV-01 Nguyễn Văn A")]
    [InlineData(null, "Trần Thị [B]: hành chính/kế toán?", "Trần Thị  B   hành chính kế toá")]
    [InlineData(null, "Họ và tên rất dài của một nhân viên giả lập", "Họ và tên rất dài của một nhân")]
    public void SheetName_ExcelRules(string? code, string name, string expected)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expected, PersonnelService.SheetName(code, name, used));
        var again = PersonnelService.SheetName(code, name, used);
        Assert.EndsWith(" (2)", again, StringComparison.Ordinal);
        Assert.True(again.Length <= 31);
    }

    [Fact]
    public async Task PushNotifications_GoToTheApproverOfEachStep_ThenTheResultToTheRequester()
    {
        _ctx.DrainPushQueue();
        var leave = await SubmitAsync(_nurse, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), 2);
        var pending = Assert.Single(_ctx.DrainPushQueue());
        Assert.Equal([_head.Id], pending.UserIds);
        Assert.Equal(Domain.Notifications.PushTopics.Personnel, pending.Payload.Topic);
        Assert.Equal("Đơn nghỉ phép chờ duyệt", pending.Payload.Title);
        Assert.Equal("/nghi-phep/duyet", pending.Payload.Url);

        await DecideAsync(_head, leave.Id, approve: true);
        Assert.Equal([_hr.Id], Assert.Single(_ctx.DrainPushQueue()).UserIds);

        await DecideAsync(_hr, leave.Id, approve: true);
        var result = Assert.Single(_ctx.DrainPushQueue());
        Assert.Equal([_nurse.Id], result.UserIds);
        Assert.Equal("Đơn nghỉ phép đã được duyệt", result.Payload.Title);
        Assert.Equal($"/nghi-phep/don/{leave.Id}", result.Payload.Url);
    }

    [Fact]
    public async Task PushNotifications_Rejection_GoesToTheRequester_AndWithdrawalNotifiesNobody()
    {
        var rejected = await SubmitAsync(_nurse, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7), 1);
        _ctx.DrainPushQueue();
        await DecideAsync(_head, rejected.Id, approve: false, note: "Khoa thiếu người (giả lập)");
        var result = Assert.Single(_ctx.DrainPushQueue());
        Assert.Equal([_nurse.Id], result.UserIds);
        Assert.Equal("Đơn nghỉ phép không được duyệt", result.Payload.Title);
        var withdrawn = await SubmitAsync(_nurse, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 14), 1);
        _ctx.DrainPushQueue();

        ActAs(_nurse);
        Assert.True((await Leave.CancelAsync(withdrawn.Id, new LeaveReasonRequest("Đổi kế hoạch (giả lập)"), CancellationToken.None)).IsSuccess);

        Assert.Empty(_ctx.DrainPushQueue());
    }
}
