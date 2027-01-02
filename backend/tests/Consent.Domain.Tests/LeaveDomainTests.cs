using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Tests;

/// <summary>
/// Nghỉ phép năm (quyết định 78): cấp duyệt theo đối tượng (chú thích (*), (**) của mẫu Đơn xin nghỉ phép năm), không đồng ý phải ghi lý
/// do, trình Giám đốc khi khoa/phòng không đồng ý, hủy đơn; số phép tạm tính theo thâm niên và tháng làm việc; hồ sơ nhân viên. Dữ liệu
/// giả lập.
/// </summary>
public sealed class LeaveDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly LeaveActor Staff = new(Guid.NewGuid(), "Điều dưỡng A (giả lập)");
    private static readonly LeaveActor Head = new(Guid.NewGuid(), "Trưởng khoa (giả lập)");
    private static readonly LeaveActor Nursing = new(Guid.NewGuid(), "Phòng Điều dưỡng (giả lập)");
    private static readonly LeaveActor Hr = new(Guid.NewGuid(), "Phòng TCCB (giả lập)");
    private static readonly LeaveActor Director = new(Guid.NewGuid(), "Giám đốc (giả lập)");

    private static LeaveRequest Create(
        LeaveTrack track = LeaveTrack.Staff,
        Guid? department = null,
        DateOnly? from = null,
        DateOnly? to = null,
        decimal days = 2,
        string? reason = " Việc gia đình (giả lập) ") =>
        LeaveRequest.Create(
            "NP-2026-000001",
            Staff,
            department ?? Ward,
            track,
            Today,
            from ?? new DateOnly(2026, 12, 7),
            to ?? new DateOnly(2026, 12, 8),
            days,
            reason,
            Now);

    [Fact]
    public void Staff_DepartmentThenHr_Approved_FormColumnsBlankForNursingAndDirector()
    {
        var leave = Create();

        Assert.Equal(LeaveStatus.PendingDepartment, leave.Status);
        Assert.Equal([LeaveStep.Department, LeaveStep.Hr], leave.Steps);
        Assert.False(leave.NeedsDirector);
        Assert.Equal(2026, leave.Year);
        Assert.Equal("Việc gia đình (giả lập)", leave.Reason);
        Assert.Equal("Làm đơn nghỉ 2 ngày, từ 07/12/2026 đến 08/12/2026: Việc gia đình (giả lập)", leave.Entries.Single().Text);

        leave.Decide(approve: true, " Đồng ý (giả lập) ", Head, Now);
        Assert.Equal(LeaveStatus.PendingHr, leave.Status);
        Assert.Equal(LeaveStep.Hr, leave.CurrentStep);

        leave.Decide(approve: true, null, Hr, Now.AddHours(1));
        Assert.Equal(LeaveStatus.Approved, leave.Status);
        Assert.Equal(Now.AddHours(1), leave.ClosedAtUtc);
        Assert.Null(leave.CurrentStep);
        Assert.Null(leave.DecisionAt(LeaveStep.Nursing));
        Assert.Null(leave.DecisionAt(LeaveStep.Director));
        var department = leave.DecisionAt(LeaveStep.Department)!;
        Assert.Equal((LeaveEntryKind.Approved, "Trưởng khoa (giả lập)", "Đồng ý (giả lập)"), (department.Kind, department.ActorName, department.Note));
        Assert.Equal("Đồng ý: Đồng ý (giả lập)", department.Text);
        Assert.Equal("Xác nhận", leave.DecisionAt(LeaveStep.Hr)!.Text);
    }

    [Fact]
    public void HeadNurse_GoesThroughNursingOffice_DisagreementSendsToHrThenDirector()
    {
        var leave = Create(LeaveTrack.HeadNurse);
        Assert.Equal([LeaveStep.Department, LeaveStep.Nursing, LeaveStep.Hr], leave.Steps);

        leave.Decide(approve: true, null, Head, Now);
        Assert.Equal(LeaveStatus.PendingNursing, leave.Status);

        var noReason = Assert.Throws<DomainException>(() => leave.Decide(approve: false, "  ", Nursing, Now));
        Assert.Equal("Nhập lý do không đồng ý.", noReason.Message);

        // (*): không đồng thuận thì Phòng TCCB tham mưu, trình Giám đốc quyết định.
        leave.Decide(approve: false, "Khoa đang thiếu điều dưỡng trưởng thay (giả lập)", Nursing, Now);
        Assert.Equal(LeaveStatus.PendingHr, leave.Status);
        Assert.True(leave.NeedsDirector);
        Assert.Equal([LeaveStep.Department, LeaveStep.Nursing, LeaveStep.Hr, LeaveStep.Director], leave.Steps);
        Assert.EndsWith("(chuyển Phòng TCCB tham mưu, trình Giám đốc quyết định)", leave.DecisionAt(LeaveStep.Nursing)!.Text, StringComparison.Ordinal);

        // Đơn trình Giám đốc: Phòng TCCB không đồng ý vẫn chuyển Giám đốc quyết định.
        leave.Decide(approve: false, "Đề nghị lùi sang tháng sau (giả lập)", Hr, Now);
        Assert.Equal(LeaveStatus.PendingDirector, leave.Status);
        Assert.Equal(LeaveEntryKind.Declined, leave.DecisionAt(LeaveStep.Hr)!.Kind);

        leave.Decide(approve: true, null, Director, Now);
        Assert.Equal(LeaveStatus.Approved, leave.Status);
        Assert.Equal("Phê duyệt", leave.DecisionAt(LeaveStep.Director)!.Text);
    }

    [Theory]
    [InlineData(LeaveTrack.DepartmentLeader)]
    [InlineData(LeaveTrack.BoardMember)]
    public void LeadersAndBoard_GoToHrThenDirector_WithoutDepartment(LeaveTrack track)
    {
        var leave = LeaveRequest.Create("NP-2026-000002", Staff, null, track, Today, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 23), 3, "Nghỉ phép (giả lập)", Now);

        Assert.Equal(LeaveStatus.PendingHr, leave.Status);
        Assert.True(leave.NeedsDirector);
        Assert.Equal([LeaveStep.Hr, LeaveStep.Director], leave.Steps);

        leave.Decide(approve: true, null, Hr, Now);
        Assert.Equal(LeaveStatus.PendingDirector, leave.Status);
        leave.Decide(approve: false, "Trùng lịch giao ban (giả lập)", Director, Now);
        Assert.Equal(LeaveStatus.Rejected, leave.Status);
        Assert.Equal(LeaveStep.Director, leave.RejectedStep);
        Assert.False(leave.CanEscalate);
        Assert.Equal("Không phê duyệt: Trùng lịch giao ban (giả lập)", leave.DecisionAt(LeaveStep.Director)!.Text);
    }

    [Fact]
    public void Staff_HrDecline_WithoutDirector_EndsRequest()
    {
        var leave = Create();
        leave.Decide(approve: true, null, Head, Now);
        leave.Decide(approve: false, "Đã nghỉ hết phép năm (giả lập)", Hr, Now);

        Assert.Equal(LeaveStatus.Rejected, leave.Status);
        Assert.Equal(LeaveStep.Hr, leave.RejectedStep);
        Assert.False(leave.CanEscalate);
        Assert.Equal("Không xác nhận: Đã nghỉ hết phép năm (giả lập)", leave.DecisionAt(LeaveStep.Hr)!.Text);
    }

    [Fact]
    public void DepartmentDecline_RequesterEscalatesOnce_HrThenDirectorDecide()
    {
        var leave = Create(LeaveTrack.HeadNurse);
        leave.Decide(approve: false, "Khoa đông bệnh (giả lập)", Head, Now);

        Assert.Equal(LeaveStatus.Rejected, leave.Status);
        Assert.Equal(LeaveStep.Department, leave.RejectedStep);
        Assert.True(leave.CanEscalate);
        Assert.Equal("Chỉ người làm đơn trình Giám đốc.", Assert.Throws<DomainException>(() => leave.Escalate(Head, Now)).Message);

        leave.Escalate(Staff, Now.AddDays(1));
        Assert.Equal(LeaveStatus.PendingHr, leave.Status);
        Assert.True(leave.NeedsDirector);
        Assert.True(leave.Escalated);
        Assert.Null(leave.RejectedStep);
        Assert.Null(leave.ClosedAtUtc);
        Assert.Equal([LeaveStep.Department, LeaveStep.Hr, LeaveStep.Director], leave.Steps);
        Assert.Equal(LeaveEntryKind.Escalated, leave.Entries[^1].Kind);

        leave.Decide(approve: true, null, Hr, Now);
        leave.Decide(approve: true, "Đồng ý (giả lập)", Director, Now);
        Assert.Equal(LeaveStatus.Approved, leave.Status);
        Assert.Equal(LeaveEntryKind.Declined, leave.DecisionAt(LeaveStep.Department)!.Kind);

        Assert.Equal("Đơn đã trình Giám đốc một lần.", Assert.Throws<DomainException>(() => leave.Escalate(Staff, Now)).Message);

        var approvedByDepartment = Create();
        approvedByDepartment.Decide(approve: true, null, Head, Now);
        var notDeclined = Assert.Throws<DomainException>(() => approvedByDepartment.Escalate(Staff, Now));
        Assert.Equal("Chỉ trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý.", notDeclined.Message);
    }

    [Fact]
    public void EscalatedRequest_DeclinedByDirector_CannotEscalateAgain()
    {
        var leave = Create();
        leave.Decide(approve: false, "Khoa đông bệnh (giả lập)", Head, Now);
        leave.Escalate(Staff, Now);
        leave.Decide(approve: true, null, Hr, Now);
        leave.Decide(approve: false, "Không đủ người trực (giả lập)", Director, Now);

        Assert.Equal(LeaveStatus.Rejected, leave.Status);
        Assert.False(leave.CanEscalate);
        Assert.Equal("Đơn đã trình Giám đốc một lần.", Assert.Throws<DomainException>(() => leave.Escalate(Staff, Now)).Message);
    }

    [Fact]
    public void Requester_CannotDecideOwnRequest_AndClosedRequestCannotBeDecided()
    {
        var leave = Create();
        Assert.Equal("Người làm đơn không tự duyệt đơn của mình.", Assert.Throws<DomainException>(() => leave.Decide(approve: true, null, Staff, Now)).Message);

        leave.Cancel(null, Staff, manager: false, Today, Now);
        var closed = Assert.Throws<DomainException>(() => leave.Decide(approve: true, null, Head, Now));
        Assert.Equal("Đơn đã hủy, không chờ duyệt.", closed.Message);
    }

    [Theory]
    [InlineData("2026-12-08", "2026-12-07", 1, "Đến ngày phải cùng hoặc sau ngày bắt đầu nghỉ.")]
    [InlineData("2026-12-30", "2027-01-02", 3, "Mỗi đơn chỉ nghỉ trong một năm: nghỉ qua năm mới thì làm hai đơn.")]
    [InlineData("2028-01-05", "2028-01-06", 2, "Thời gian nghỉ chỉ trong năm trước, năm nay hoặc năm sau.")]
    [InlineData("2026-12-07", "2026-12-08", 0, "Số ngày nghỉ tính theo nửa ngày (0,5), lớn hơn 0.")]
    [InlineData("2026-12-07", "2026-12-08", 1.3, "Số ngày nghỉ tính theo nửa ngày (0,5), lớn hơn 0.")]
    [InlineData("2026-12-07", "2026-12-08", 2.5, "Số ngày nghỉ không quá 2 ngày (từ ngày bắt đầu đến ngày kết thúc).")]
    public void Period_Rules(string from, string to, double days, string message)
    {
        var error = Assert.Throws<DomainException>(() =>
            Create(from: DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), to: DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture), days: (decimal)days));
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public void Period_HalfDayAndLastYear_AreAccepted_ReasonAndDepartmentRequired()
    {
        var half = Create(from: new DateOnly(2025, 12, 31), to: new DateOnly(2025, 12, 31), days: 0.5m);
        Assert.Equal(2025, half.Year);
        Assert.Equal("Làm đơn nghỉ 0,5 ngày, từ 31/12/2025 đến 31/12/2025: Việc gia đình (giả lập)", half.Entries.Single().Text);

        Assert.Equal("Nhập lý do nghỉ phép.", Assert.Throws<DomainException>(() => Create(reason: " ")).Message);
        var noDepartment = Assert.Throws<DomainException>(() =>
            LeaveRequest.Create("NP-2026-000003", Staff, null, LeaveTrack.HeadNurse, Today, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7), 1, "Nghỉ (giả lập)", Now));
        Assert.Equal("Tài khoản chưa có khoa/phòng chính: nhờ quản trị hệ thống gán khoa/phòng rồi làm đơn.", noDepartment.Message);
    }

    [Fact]
    public void Cancel_ByRequesterOrHr_ApprovedOnlyBeforeLeaveStartsOrByHr()
    {
        var pending = Create();
        Assert.Equal("Người làm đơn hoặc Phòng TCCB hủy đơn.", Assert.Throws<DomainException>(() => pending.Cancel("x", Head, manager: false, Today, Now)).Message);
        Assert.Equal("Nhập lý do hủy.", Assert.Throws<DomainException>(() => pending.Cancel(null, Hr, manager: true, Today, Now)).Message);
        pending.Cancel(null, Staff, manager: false, Today, Now);
        Assert.Equal((LeaveStatus.Cancelled, "Hủy đơn"), (pending.Status, pending.Entries[^1].Text));

        var approved = Approved();
        Assert.Equal("Nhập lý do hủy.", Assert.Throws<DomainException>(() => approved.Cancel(" ", Staff, manager: false, Today, Now)).Message);
        approved.Cancel("Đổi kế hoạch (giả lập)", Staff, manager: false, Today, Now);
        Assert.Equal(LeaveStatus.Cancelled, approved.Status);
        Assert.Equal("Hủy đơn: Đổi kế hoạch (giả lập)", approved.Entries[^1].Text);

        var started = Approved();
        var late = Assert.Throws<DomainException>(() => started.Cancel("Đổi kế hoạch", Staff, manager: false, new DateOnly(2026, 12, 7), Now));
        Assert.Equal("Đơn đã duyệt và đã đến ngày nghỉ: nhờ Phòng TCCB hủy nếu không nghỉ.", late.Message);
        started.Cancel("Không nghỉ (giả lập)", Hr, manager: true, new DateOnly(2026, 12, 7), Now);
        Assert.Equal(LeaveStatus.Cancelled, started.Status);
        Assert.Equal("Đơn đã hủy, không hủy được.", Assert.Throws<DomainException>(() => started.Cancel("x", Hr, manager: true, Today, Now)).Message);

        static LeaveRequest Approved()
        {
            var leave = Create();
            leave.Decide(approve: true, null, Head, Now);
            leave.Decide(approve: true, null, Hr, Now);
            return leave;
        }
    }

    [Theory]
    [InlineData(null, 12, 12)]
    [InlineData("2020-03-01", 12, 13)]
    [InlineData("2021-12-31", 12, 13)]
    [InlineData("2022-01-01", 12, 12)]
    [InlineData("2016-06-15", 14, 16)]
    [InlineData("2026-03-10", 12, 10)]
    [InlineData("2026-03-20", 12, 9)]
    [InlineData("2026-10-01", 14, 4)]
    [InlineData("2026-12-20", 12, 0)]
    [InlineData("2027-01-05", 12, 0)]
    public void SuggestedDays_SeniorityAndHireYearProration(string? hired, int baseDays, int expected)
    {
        var hireDate = hired is null ? (DateOnly?)null : DateOnly.Parse(hired, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, LeavePolicy.SuggestedDays(2026, hireDate, baseDays));
    }

    [Fact]
    public void Weekdays_CountsMondayToFriday()
    {
        Assert.Equal(5, LeavePolicy.Weekdays(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)));
        Assert.Equal(0, LeavePolicy.Weekdays(new DateOnly(2026, 12, 12), new DateOnly(2026, 12, 13)));
        Assert.Equal(1, LeavePolicy.Weekdays(new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public void EmployeeProfile_DefaultsAndValidation()
    {
        var profile = EmployeeProfile.Create(Staff.UserId, Now);
        Assert.Equal((12, LeaveTrack.Staff), (profile.AnnualLeaveDays, profile.LeaveTrack));

        profile.Update(" nv-0012 ", " Điều dưỡng hạng IV ", "Điều dưỡng trưởng khoa", new DateOnly(2015, 4, 1), 14, LeaveTrack.HeadNurse, Today, Now);
        Assert.Equal(("NV-0012", "Điều dưỡng hạng IV", 14, LeaveTrack.HeadNurse), (profile.EmployeeCode, profile.Position, profile.AnnualLeaveDays, profile.LeaveTrack));

        Assert.StartsWith("Mã nhân viên:", Assert.Throws<DomainException>(() => Update(profile, code: "NV 12")).Message, StringComparison.Ordinal);
        Assert.Equal("Ngày vào làm không hợp lệ.", Assert.Throws<DomainException>(() => Update(profile, hired: new DateOnly(1949, 12, 31))).Message);
        Assert.Equal("Ngày vào làm không hợp lệ.", Assert.Throws<DomainException>(() => Update(profile, hired: new DateOnly(2028, 1, 1))).Message);
        Assert.Equal("Số ngày phép năm từ 1 đến 30 ngày.", Assert.Throws<DomainException>(() => Update(profile, days: 0)).Message);
        Assert.Equal("Chọn đối tượng duyệt nghỉ phép.", Assert.Throws<DomainException>(() => Update(profile, track: (LeaveTrack)9)).Message);
        Assert.Equal("NV-0012", profile.EmployeeCode);

        Update(profile, code: " ");
        Assert.Null(profile.EmployeeCode);

        static void Update(EmployeeProfile profile, string? code = "NV-1", DateOnly? hired = null, int days = 12, LeaveTrack track = LeaveTrack.Staff) =>
            profile.Update(code, null, null, hired, days, track, Today, Now);
    }

    [Fact]
    public void Entitlement_HalfDaySteps_ZeroAllowed()
    {
        var entitlement = LeaveEntitlement.Create(Staff.UserId, 2026, 14.5m, " Cộng 2,5 ngày phép năm trước (giả lập) ", Now);
        Assert.Equal((14.5m, "Cộng 2,5 ngày phép năm trước (giả lập)"), (entitlement.Days, entitlement.Note));
        entitlement.Update(0, null, Now);
        Assert.Equal(0, entitlement.Days);

        foreach (var days in new[] { -0.5m, 12.3m, 100m })
        {
            Assert.Equal("Số phép năm tính theo nửa ngày (0,5), từ 0 đến 99,5 ngày.", Assert.Throws<DomainException>(() => entitlement.Update(days, null, Now)).Message);
        }

        Assert.Equal("Năm không hợp lệ.", Assert.Throws<DomainException>(() => LeaveEntitlement.Create(Staff.UserId, 1999, 12, null, Now)).Message);
    }

    [Fact]
    public void Labels_FollowFormColumns()
    {
        Assert.Equal(["Đồng ý", "Không đồng ý", "Xác nhận", "Không xác nhận", "Phê duyệt", "Không phê duyệt"],
        [
            LeaveLabels.Decision(LeaveStep.Department, true), LeaveLabels.Decision(LeaveStep.Nursing, false),
            LeaveLabels.Decision(LeaveStep.Hr, true), LeaveLabels.Decision(LeaveStep.Hr, false),
            LeaveLabels.Decision(LeaveStep.Director, true), LeaveLabels.Decision(LeaveStep.Director, false),
        ]);
        Assert.Equal("Chờ Phòng TCCB xác nhận", LeaveLabels.Status(LeaveStatus.PendingHr));
        Assert.Equal("Điều dưỡng trưởng, kỹ thuật viên trưởng", LeaveLabels.Track(LeaveTrack.HeadNurse));
        Assert.Equal("Phòng Tổ chức cán bộ", LeaveLabels.Step(LeaveStep.Hr));
    }
}
