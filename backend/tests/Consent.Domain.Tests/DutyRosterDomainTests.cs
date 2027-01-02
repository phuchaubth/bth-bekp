using Consent.Domain.Attendance;
using Consent.Domain.Common;

namespace Consent.Domain.Tests;

/// <summary>
/// Lịch trực (quyết định 81c): lịch khoa theo tháng dương lịch (khoa lập, gửi Phòng KHTH duyệt hoặc trả lại), lịch toàn viện có tên
/// (Phòng KHTH lập, duyệt luôn), đổi trực (người được đề nghị đồng ý, người duyệt lịch duyệt), lịch đã duyệt điền sẵn vào bảng chấm công
/// (ô ghi tay, ngày nghỉ phép đã duyệt vẫn giữ). Dữ liệu giả lập.
/// </summary>
public sealed class DutyRosterDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 25, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(3);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly Guid Nurse = Guid.NewGuid();
    private static readonly Guid Doctor = Guid.NewGuid();
    private static readonly Guid Midwife = Guid.NewGuid();
    private static readonly AttendanceActor Planner = new(Guid.NewGuid(), "Người lập lịch trực khoa (giả lập)");
    private static readonly AttendanceActor Office = new(Guid.NewGuid(), "Phòng KHTH (giả lập)");

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static DutyRoster WardRoster() => DutyRoster.CreateForDepartment(Ward, 2026, 10, [Nurse, Doctor, Nurse], Now);

    private static DutyRoster ApprovedWardRoster()
    {
        var roster = WardRoster();
        roster.AddMember(Midwife, Now);
        roster.SetEntry(Nurse, D(10, 2), "N", Planner, Now);
        roster.SetEntry(Nurse, D(10, 3), "Đ1", Planner, Now);
        roster.SetEntry(Doctor, D(10, 5), "T", Planner, Now);
        roster.Submit(Planner, Now);
        roster.Approve(Office, Now);
        return roster;
    }

    [Theory]
    [InlineData(2026, 10, "2026-10-01", "2026-10-31")]
    [InlineData(2026, 2, "2026-02-01", "2026-02-28")]
    [InlineData(2028, 2, "2028-02-01", "2028-02-29")]
    [InlineData(2026, 12, "2026-12-01", "2026-12-31")]
    public void MonthRange_IsTheCalendarMonth(int year, int month, string from, string to)
    {
        Assert.Equal((DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)),
            DutyRoster.MonthRange(year, month));
    }

    [Theory]
    [InlineData(1999, 10)]
    [InlineData(2101, 1)]
    [InlineData(2026, 0)]
    [InlineData(2026, 13)]
    public void MonthRange_InvalidMonth_Rejected(int year, int month)
    {
        var error = Assert.Throws<DomainException>(() => DutyRoster.MonthRange(year, month));
        Assert.Equal("Tháng của lịch trực không hợp lệ.", error.Message);
        Assert.Throws<DomainException>(() => DutyRoster.CreateHospitalWide("Trực lãnh đạo", year, month, Now));
    }

    [Fact]
    public void CreateForDepartment_CalendarMonth_MembersInOrderWithoutDuplicates_ScopeIsDepartment()
    {
        var roster = WardRoster();

        Assert.Equal(DutyRosterKind.Department, roster.Kind);
        Assert.Equal(Ward, roster.DepartmentId);
        Assert.Null(roster.Title);
        Assert.Equal(Ward.ToString("D"), roster.ScopeKey);
        Assert.Equal((D(10, 1), D(10, 31)), (roster.FromDate, roster.ToDate));
        Assert.Equal((2026, 10), (roster.Year, roster.Month));
        Assert.Equal(DutyRosterStatus.Draft, roster.Status);
        Assert.True(roster.IsEditable);
        Assert.Equal([Nurse, Doctor], roster.MemberIds);
        Assert.Equal([1, 2], roster.Members.Select(m => m.SortOrder));
        Assert.Equal((Now, Now), (roster.CreatedAtUtc, roster.UpdatedAtUtc));
        Assert.NotEqual(Guid.Empty, roster.Id);
        Assert.True(roster.Contains(D(10, 1)) && roster.Contains(D(10, 31)));
        Assert.False(roster.Contains(D(9, 30)) || roster.Contains(D(11, 1)));

        var error = Assert.Throws<DomainException>(() => DutyRoster.CreateForDepartment(Guid.Empty, 2026, 10, [], Now));
        Assert.Equal("Chọn khoa/phòng của lịch trực.", error.Message);
        Assert.Throws<DomainException>(() => DutyRoster.CreateForDepartment(Ward, 2026, 10, [Guid.Empty], Now));
    }

    [Fact]
    public void CreateHospitalWide_TitleTrimmed_ScopeIsPrefixPlusTitle_NoMembers()
    {
        var roster = DutyRoster.CreateHospitalWide("  Trực lãnh đạo  ", 2026, 10, Now);

        Assert.Equal(DutyRosterKind.Hospital, roster.Kind);
        Assert.Null(roster.DepartmentId);
        Assert.Equal("Trực lãnh đạo", roster.Title);
        Assert.Equal("TV:Trực lãnh đạo", roster.ScopeKey);
        Assert.Empty(roster.MemberIds);
        Assert.Equal("Nhập tên lịch trực toàn viện (ví dụ: Trực lãnh đạo).",
            Assert.Throws<DomainException>(() => DutyRoster.CreateHospitalWide("   ", 2026, 10, Now)).Message);
        Assert.Throws<DomainException>(() => DutyRoster.CreateHospitalWide(null, 2026, 10, Now));
        Assert.Equal("Tên lịch trực tối đa 100 ký tự.",
            Assert.Throws<DomainException>(() => DutyRoster.CreateHospitalWide(new string('a', 101), 2026, 10, Now)).Message);
        Assert.Equal(new string('a', 100), DutyRoster.CreateHospitalWide(new string('a', 100), 2026, 10, Now).Title);
        Assert.True(DutyRoster.ScopeKeyMaxLength >= DutyRoster.HospitalScope(new string('a', DutyRoster.TitleMaxLength)).Length);
        Assert.True(DutyRoster.ScopeKeyMaxLength >= DutyRoster.DepartmentScope(Ward).Length);
    }

    [Fact]
    public void Rename_OnlyHospitalRoster_WhileDraft_ChangesScope()
    {
        var hospital = DutyRoster.CreateHospitalWide("Trực lãnh đạo", 2026, 10, Now);

        hospital.Rename(" Trực hành chính toàn viện ", Later);

        Assert.Equal("Trực hành chính toàn viện", hospital.Title);
        Assert.Equal("TV:Trực hành chính toàn viện", hospital.ScopeKey);
        Assert.Equal(Later, hospital.UpdatedAtUtc);
        Assert.Throws<DomainException>(() => hospital.Rename(" ", Later));
        Assert.Equal("Chỉ đổi tên được lịch trực toàn viện.", Assert.Throws<DomainException>(() => WardRoster().Rename("Tên", Later)).Message);

        hospital.AddMember(Doctor, Now);
        hospital.SetEntry(Doctor, D(10, 4), "T", Office, Now);
        hospital.Approve(Office, Now);
        Assert.Equal(DutyRoster.NotEditableMessage, Assert.Throws<DomainException>(() => hospital.Rename("Tên khác", Later)).Message);
        Assert.Equal("Trực hành chính toàn viện", hospital.Title);
    }

    [Fact]
    public void Members_AddRemoveReorder_RemovedLosesEntries_ReAddedGoesLast_NewMembersSkipRemoved()
    {
        var roster = WardRoster();
        roster.SetEntry(Nurse, D(10, 2), "N", Planner, Now);
        roster.SetEntry(Doctor, D(10, 2), "T", Planner, Now);

        Assert.Equal("Người này đã có trên lịch trực.", Assert.Throws<DomainException>(() => roster.AddMember(Nurse, Now)).Message);
        roster.RemoveMember(Nurse, Later);
        Assert.Equal([Doctor], roster.MemberIds);
        Assert.False(roster.HasMember(Nurse));
        Assert.Null(roster.CodeOf(Nurse, D(10, 2)));
        Assert.Equal("T", roster.CodeOf(Doctor, D(10, 2)));
        Assert.Equal(Later, roster.UpdatedAtUtc);
        Assert.Equal("Người này không có trên lịch trực.", Assert.Throws<DomainException>(() => roster.RemoveMember(Nurse, Now)).Message);

        // Cập nhật theo khoa: người đã bỏ ra không thêm lại, người mới thêm vào cuối.
        Assert.Equal(1, roster.AddNewMembers([Nurse, Midwife, Doctor, Midwife], Now));
        Assert.Equal([Doctor, Midwife], roster.MemberIds);
        Assert.Equal(0, roster.AddNewMembers([Nurse], Now));

        roster.AddMember(Nurse, Now);
        Assert.Equal([Doctor, Midwife, Nurse], roster.MemberIds);
        Assert.Null(roster.CodeOf(Nurse, D(10, 2)));

        roster.Reorder([Nurse, Doctor, Midwife], Later);
        Assert.Equal([Nurse, Doctor, Midwife], roster.MemberIds);
        Assert.Equal("Thứ tự phải gồm đúng những người đang có trên lịch trực.",
            Assert.Throws<DomainException>(() => roster.Reorder([Nurse, Doctor], Now)).Message);
        Assert.Throws<DomainException>(() => roster.Reorder([Nurse, Doctor, Doctor], Now));
        Assert.Throws<DomainException>(() => roster.Reorder([Nurse, Doctor, Guid.NewGuid()], Now));
    }

    [Fact]
    public void Members_LimitPerRoster()
    {
        var roster = DutyRoster.CreateForDepartment(Ward, 2026, 10, Enumerable.Range(0, DutyRoster.MaxMembers).Select(_ => Guid.NewGuid()), Now);

        Assert.Equal("Một lịch trực tối đa 500 người.", Assert.Throws<DomainException>(() => roster.AddMember(Guid.NewGuid(), Now)).Message);
        Assert.Throws<DomainException>(() => roster.AddNewMembers([Guid.NewGuid()], Now));
        roster.RemoveMember(roster.MemberIds[0], Now);
        roster.AddMember(Nurse, Now);
        Assert.Equal(DutyRoster.MaxMembers, roster.MemberIds.Count);
        Assert.Throws<DomainException>(() => roster.AddMember(roster.Members[0].UserId, Now));
        Assert.Throws<DomainException>(() => DutyRoster.CreateForDepartment(
            Ward, 2026, 10, Enumerable.Range(0, DutyRoster.MaxMembers + 1).Select(_ => Guid.NewGuid()), Now));
    }

    [Fact]
    public void SetEntry_NormalizesCode_Overwrites_NullClears_OnlyMembersAndDaysOfMonth()
    {
        var roster = WardRoster();

        roster.SetEntry(Nurse, D(10, 2), " N ", Planner, Now);
        roster.SetEntry(Nurse, D(10, 2), "Đ", Planner, Later);
        roster.SetEntry(Nurse, D(10, 31), "B1", Planner, Now);

        var entry = Assert.Single(roster.Entries, e => e.Date == D(10, 2));
        Assert.Equal(("Đ", Planner.UserId, Later, roster.Id), (entry.Code, entry.UpdatedByUserId, entry.UpdatedAtUtc, entry.RosterId));
        Assert.Equal("B1", roster.CodeOf(Nurse, D(10, 31)));
        Assert.Null(roster.CodeOf(Doctor, D(10, 2)));

        roster.SetEntry(Nurse, D(10, 31), null, Planner, Now);
        roster.SetEntry(Doctor, D(10, 31), null, Planner, Now);
        Assert.Null(roster.CodeOf(Nurse, D(10, 31)));
        Assert.Single(roster.Entries);

        Assert.Equal(AttendanceSymbol.CodeInvalidMessage,
            Assert.Throws<DomainException>(() => roster.SetEntry(Nurse, D(10, 3), "T 1", Planner, Now)).Message);
        Assert.Equal("Ngày 30/09/2026 không thuộc tháng 10/2026 của lịch trực.",
            Assert.Throws<DomainException>(() => roster.SetEntry(Nurse, D(9, 30), "N", Planner, Now)).Message);
        Assert.Throws<DomainException>(() => roster.SetEntry(Nurse, D(11, 1), "N", Planner, Now));
        Assert.Equal("Người này không có trên lịch trực.",
            Assert.Throws<DomainException>(() => roster.SetEntry(Midwife, D(10, 3), "N", Planner, Now)).Message);
        Assert.Single(roster.Entries);
    }

    [Fact]
    public void DepartmentRoster_SubmitApproveReturn_LocksAndUnlocks_ReturnNeedsReason()
    {
        var roster = WardRoster();
        Assert.Equal("Lịch trực chưa xếp ngày trực nào.", Assert.Throws<DomainException>(() => roster.Submit(Planner, Now)).Message);
        Assert.Equal("Chỉ duyệt lịch trực khoa đã gửi.", Assert.Throws<DomainException>(() => roster.Approve(Office, Now)).Message);
        Assert.Equal("Lịch trực đang ở nháp, chưa gửi hoặc chưa duyệt.",
            Assert.Throws<DomainException>(() => roster.Return(Office, "Lý do", Now)).Message);
        roster.SetEntry(Nurse, D(10, 2), "N", Planner, Now);

        roster.Submit(Planner, Later);

        Assert.Equal(DutyRosterStatus.Submitted, roster.Status);
        Assert.False(roster.IsEditable);
        Assert.Equal((Planner.UserId, Planner.Name, Later), (roster.SubmittedByUserId, roster.SubmittedByName, roster.SubmittedAtUtc));
        Assert.Equal("Lịch trực đã gửi Phòng KHTH.", Assert.Throws<DomainException>(() => roster.Submit(Planner, Now)).Message);
        Assert.Equal(DutyRoster.NotEditableMessage, Assert.Throws<DomainException>(() => roster.SetEntry(Nurse, D(10, 3), "N", Planner, Now)).Message);
        Assert.Throws<DomainException>(() => roster.AddMember(Midwife, Now));
        Assert.Throws<DomainException>(() => roster.RemoveMember(Nurse, Now));
        Assert.Throws<DomainException>(() => roster.Reorder([Doctor, Nurse], Now));
        Assert.Throws<DomainException>(() => roster.AddNewMembers([Midwife], Now));

        // Trả lại lịch đã gửi: về nháp, sửa tiếp được.
        Assert.Equal("Nhập lý do trả lại lịch trực.", Assert.Throws<DomainException>(() => roster.Return(Office, "  ", Now)).Message);
        Assert.Equal("Lý do tối đa 500 ký tự.", Assert.Throws<DomainException>(() => roster.Return(Office, new string('a', 501), Now)).Message);
        Assert.Equal(DutyRosterStatus.Submitted, roster.Status);
        roster.Return(Office, "  Thiếu người trực ngày 10/10  ", Later);
        Assert.Equal(DutyRosterStatus.Draft, roster.Status);
        Assert.True(roster.IsEditable);
        Assert.Equal((Office.Name, Later, "Thiếu người trực ngày 10/10"), (roster.ReturnedByName, roster.ReturnedAtUtc, roster.ReturnReason));
        roster.SetEntry(Nurse, D(10, 10), "N", Planner, Now);

        roster.Submit(Planner, Now);
        roster.Approve(Office, Later);
        Assert.Equal(DutyRosterStatus.Approved, roster.Status);
        Assert.Equal((Office.UserId, Office.Name, Later), (roster.ApprovedByUserId, roster.ApprovedByName, roster.ApprovedAtUtc));
        Assert.Equal("Lịch trực đã duyệt.", Assert.Throws<DomainException>(() => roster.Approve(Office, Now)).Message);
        Assert.Throws<DomainException>(() => roster.Submit(Planner, Now));

        // Trả lại lịch đã duyệt: bỏ thông tin duyệt, lịch thôi điền vào bảng chấm công.
        roster.Return(Office, "Khoa đổi người trực", Now);
        Assert.Equal(DutyRosterStatus.Draft, roster.Status);
        Assert.Null(roster.ApprovedByUserId);
        Assert.Null(roster.ApprovedByName);
        Assert.Null(roster.ApprovedAtUtc);
        Assert.Equal("Khoa đổi người trực", roster.ReturnReason);
    }

    [Fact]
    public void HospitalRoster_ApprovedFromDraft_NotSubmitted_NeedsEntries()
    {
        var roster = DutyRoster.CreateHospitalWide("Trực lãnh đạo", 2026, 10, Now);
        roster.AddMember(Doctor, Now);

        Assert.Equal("Lịch trực toàn viện do Phòng KHTH duyệt luôn, không gửi.",
            Assert.Throws<DomainException>(() => roster.Submit(Office, Now)).Message);
        Assert.Equal("Lịch trực chưa xếp ngày trực nào.", Assert.Throws<DomainException>(() => roster.Approve(Office, Now)).Message);
        roster.SetEntry(Doctor, D(10, 4), "T", Office, Now);

        roster.Approve(Office, Later);

        Assert.Equal(DutyRosterStatus.Approved, roster.Status);
        Assert.Null(roster.SubmittedAtUtc);
        roster.Return(Office, "Đổi lãnh đạo trực", Now);
        Assert.Equal(DutyRosterStatus.Draft, roster.Status);
    }

    [Fact]
    public void ActorNamesTruncated()
    {
        var roster = WardRoster();
        roster.SetEntry(Nurse, D(10, 2), "N", Planner, Now);
        var longName = new AttendanceActor(Guid.NewGuid(), "  " + new string('a', 250) + "  ");

        roster.Submit(longName, Now);
        roster.Approve(longName, Now);

        Assert.Equal(new string('a', DutyRoster.ActorNameMaxLength), roster.SubmittedByName);
        Assert.Equal(new string('a', DutyRoster.ActorNameMaxLength), roster.ApprovedByName);
        roster.Return(longName, "Lý do", Now);
        Assert.Equal(new string('a', DutyRoster.ActorNameMaxLength), roster.ReturnedByName);
    }

    [Fact]
    public void Swap_ExchangesCodesOfDates_MovesCodeToTheOtherPerson_OnlyOnApprovedRoster()
    {
        var roster = ApprovedWardRoster();

        // Ngày 02: điều dưỡng trực N, bác sĩ không: chuyển N sang bác sĩ. Ngày 05: bác sĩ trực T: chuyển sang điều dưỡng.
        roster.Swap(Nurse, Doctor, [D(10, 2), D(10, 5), D(10, 2)], Office.UserId, Later);

        Assert.Null(roster.CodeOf(Nurse, D(10, 2)));
        Assert.Equal("N", roster.CodeOf(Doctor, D(10, 2)));
        Assert.Equal("T", roster.CodeOf(Nurse, D(10, 5)));
        Assert.Null(roster.CodeOf(Doctor, D(10, 5)));
        Assert.Equal("Đ1", roster.CodeOf(Nurse, D(10, 3)));
        Assert.Equal(Later, roster.UpdatedAtUtc);
        Assert.Equal(Office.UserId, roster.Entries.Single(e => e.UserId == Doctor && e.Date == D(10, 2)).UpdatedByUserId);
        Assert.Equal(3, roster.Entries.Count);

        // Hai người cùng có lịch: đổi ký hiệu cho nhau.
        roster.Swap(Nurse, Doctor, [D(10, 2), D(10, 3)], Office.UserId, Later);
        Assert.Equal(("N", (string?)null), (roster.CodeOf(Nurse, D(10, 2)), roster.CodeOf(Doctor, D(10, 2))));
        Assert.Equal(((string?)null, "Đ1"), (roster.CodeOf(Nurse, D(10, 3)), roster.CodeOf(Doctor, D(10, 3))));

        Assert.Equal("Chọn người khác để đổi trực.",
            Assert.Throws<DomainException>(() => roster.Swap(Nurse, Nurse, [D(10, 2)], Office.UserId, Now)).Message);
        Assert.Equal("Người đổi trực không có trên lịch trực.",
            Assert.Throws<DomainException>(() => roster.Swap(Nurse, Guid.NewGuid(), [D(10, 2)], Office.UserId, Now)).Message);
        Assert.Equal("Ngày đổi trực phải thuộc tháng của lịch trực.",
            Assert.Throws<DomainException>(() => roster.Swap(Nurse, Doctor, [D(11, 2)], Office.UserId, Now)).Message);
        Assert.Throws<DomainException>(() => roster.Swap(Nurse, Doctor, [], Office.UserId, Now));

        var draft = WardRoster();
        draft.SetEntry(Nurse, D(10, 2), "N", Planner, Now);
        Assert.Equal("Chỉ đổi trực trên lịch trực đã duyệt.",
            Assert.Throws<DomainException>(() => draft.Swap(Nurse, Doctor, [D(10, 2)], Office.UserId, Now)).Message);
        draft.Submit(Planner, Now);
        Assert.Throws<DomainException>(() => draft.Swap(Nurse, Doctor, [D(10, 2)], Office.UserId, Now));
    }

    [Fact]
    public void SwapRequest_Create_ValidatesPeopleDaysAndReason()
    {
        var roster = ApprovedWardRoster();
        var nurse = new AttendanceActor(Nurse, "Điều dưỡng (giả lập)");
        var doctor = new AttendanceActor(Doctor, "Bác sĩ (giả lập)");
        DutySwapDay[] days = [new(D(10, 5), null, "T"), new(D(10, 2), "N", null)];

        var request = DutySwapRequest.Create(roster.Id, nurse, doctor, days, "  Bận việc gia đình  ", Now);

        Assert.Equal(DutySwapStatus.PendingCounterpart, request.Status);
        Assert.True(request.IsPending);
        Assert.Equal((roster.Id, Nurse, "Điều dưỡng (giả lập)", Doctor, "Bác sĩ (giả lập)"),
            (request.RosterId, request.RequesterUserId, request.RequesterName, request.CounterpartUserId, request.CounterpartName));
        Assert.Equal("Bận việc gia đình", request.Reason);
        Assert.Equal([D(10, 2), D(10, 5)], request.Dates);
        Assert.Equal([D(10, 2), D(10, 5)], request.Items.Select(i => i.Date));
        Assert.Equal(("N", (string?)null, request.Id), (request.Items[0].RequesterCode, request.Items[0].CounterpartCode, request.Items[0].SwapId));
        Assert.Equal((Now, Now), (request.CreatedAtUtc, request.UpdatedAtUtc));

        Assert.Equal("Chọn lịch trực.", Assert.Throws<DomainException>(() => DutySwapRequest.Create(Guid.Empty, nurse, doctor, days, "Lý do", Now)).Message);
        Assert.Equal("Chọn người khác để đổi trực.",
            Assert.Throws<DomainException>(() => DutySwapRequest.Create(roster.Id, nurse, nurse, days, "Lý do", Now)).Message);
        Assert.Equal("Chọn từ 1 đến 31 ngày đổi trực.",
            Assert.Throws<DomainException>(() => DutySwapRequest.Create(roster.Id, nurse, doctor, [], "Lý do", Now)).Message);
        Assert.Throws<DomainException>(() => DutySwapRequest.Create(
            roster.Id, nurse, doctor, [.. Enumerable.Range(0, 32).Select(i => new DutySwapDay(D(10, 1).AddDays(i), "N", null))], "Lý do", Now));
        Assert.Equal("Ngày đổi trực bị trùng.", Assert.Throws<DomainException>(() => DutySwapRequest.Create(
            roster.Id, nurse, doctor, [new(D(10, 2), "N", null), new(D(10, 2), null, "T")], "Lý do", Now)).Message);
        Assert.Equal("Ngày 04/10/2026 cả hai người đều không có lịch: bỏ ngày này.", Assert.Throws<DomainException>(() => DutySwapRequest.Create(
            roster.Id, nurse, doctor, [new(D(10, 4), null, null)], "Lý do", Now)).Message);
        Assert.Equal("Ngày 02/10/2026 hai người cùng ký hiệu N: đổi không có tác dụng, bỏ ngày này.",
            Assert.Throws<DomainException>(() => DutySwapRequest.Create(roster.Id, nurse, doctor, [new(D(10, 2), "N", "n")], "Lý do", Now)).Message);
        Assert.Equal("Nhập lý do đổi trực.", Assert.Throws<DomainException>(() => DutySwapRequest.Create(roster.Id, nurse, doctor, days, " ", Now)).Message);
        Assert.Equal("Tối đa 500 ký tự.",
            Assert.Throws<DomainException>(() => DutySwapRequest.Create(roster.Id, nurse, doctor, days, new string('a', 501), Now)).Message);
        Assert.Equal(31, DutySwapRequest.Create(
            roster.Id, nurse, doctor, [.. Enumerable.Range(0, 31).Select(i => new DutySwapDay(D(10, 1).AddDays(i), "N", null))], "Lý do", Now).Items.Count);
    }

    [Fact]
    public void SwapRequest_CounterpartAccepts_ApproverApproves_OrRejectsWithReason()
    {
        var request = NewRequest();

        Assert.Equal("Chỉ người được đề nghị mới trả lời được đề nghị đổi trực.",
            Assert.Throws<DomainException>(() => request.Accept(Nurse, Now)).Message);
        Assert.Equal("Đề nghị đổi trực không ở bước chờ duyệt (người được đề nghị chưa đồng ý, hoặc đã xử lý).",
            Assert.Throws<DomainException>(() => request.Approve(Office, null, Now)).Message);

        request.Accept(Doctor, Later);

        Assert.Equal(DutySwapStatus.PendingApproval, request.Status);
        Assert.True(request.IsPending);
        Assert.Equal(Later, request.AnsweredAtUtc);
        Assert.Equal("Đề nghị đổi trực không còn chờ bạn trả lời.", Assert.Throws<DomainException>(() => request.Accept(Doctor, Now)).Message);
        Assert.Throws<DomainException>(() => request.Decline(Doctor, null, Now));

        Assert.Equal("Nhập lý do không duyệt đổi trực.", Assert.Throws<DomainException>(() => request.Reject(Office, " ", Now)).Message);
        request.Approve(Office, "  Đồng ý  ", Later);
        Assert.Equal(DutySwapStatus.Approved, request.Status);
        Assert.False(request.IsPending);
        Assert.Equal((Office.UserId, Office.Name, Later, "Đồng ý"), (request.DecidedByUserId, request.DecidedByName, request.DecidedAtUtc, request.DecisionNote));
        Assert.Throws<DomainException>(() => request.Approve(Office, null, Now));
        Assert.Throws<DomainException>(() => request.Reject(Office, "Lý do", Now));
        Assert.Equal("Đề nghị đổi trực đã xử lý xong.", Assert.Throws<DomainException>(() => request.Cancel(Nurse, Now)).Message);
        Assert.Throws<DomainException>(() => request.Void("Lịch bị trả lại", Now));

        var rejected = NewRequest();
        rejected.Accept(Doctor, Now);
        rejected.Reject(Office, "  Ngày 05 khoa thiếu bác sĩ  ", Later);
        Assert.Equal(DutySwapStatus.Rejected, rejected.Status);
        Assert.Equal(("Ngày 05 khoa thiếu bác sĩ", Office.Name), (rejected.DecisionNote, rejected.DecidedByName));

        var approvedWithoutNote = NewRequest();
        approvedWithoutNote.Accept(Doctor, Now);
        approvedWithoutNote.Approve(Office, "   ", Now);
        Assert.Null(approvedWithoutNote.DecisionNote);
    }

    [Fact]
    public void SwapRequest_CounterpartDeclines_RequesterCancels_SoftwareVoids()
    {
        var declined = NewRequest();
        declined.Decline(Doctor, "  Tôi cũng bận  ", Later);
        Assert.Equal((DutySwapStatus.Declined, "Tôi cũng bận", Later), (declined.Status, declined.AnswerNote, declined.AnsweredAtUtc));
        Assert.False(declined.IsPending);
        Assert.Throws<DomainException>(() => declined.Accept(Doctor, Now));

        var silent = NewRequest();
        silent.Decline(Doctor, null, Now);
        Assert.Null(silent.AnswerNote);

        var cancelled = NewRequest();
        Assert.Equal("Chỉ người đề nghị mới rút được đề nghị đổi trực.", Assert.Throws<DomainException>(() => cancelled.Cancel(Doctor, Now)).Message);
        cancelled.Accept(Doctor, Now);
        cancelled.Cancel(Nurse, Later);
        Assert.Equal((DutySwapStatus.Cancelled, Later), (cancelled.Status, cancelled.UpdatedAtUtc));
        Assert.Null(cancelled.DecisionNote);

        var voided = NewRequest();
        voided.Void("Lịch trực bị Phòng KHTH trả lại khoa.", Later);
        Assert.Equal((DutySwapStatus.Cancelled, "Lịch trực bị Phòng KHTH trả lại khoa.", Later), (voided.Status, voided.DecisionNote, voided.DecidedAtUtc));
        Assert.Null(voided.DecidedByUserId);
    }

    [Fact]
    public void Grid_DutyFillsBothHalves_EvenOffDays_ManualMarksAndLeaveWin_OutsidePeriodIgnored()
    {
        // Thứ Sáu 16/10 đến thứ Ba 20/10/2026, thứ Hai 19/10 là ngày lễ.
        var from = D(10, 16);
        var to = D(10, 20);
        var calendar = new AttendanceCalendar([D(10, 19)]);
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse, Doctor], Now);
        sheet.SetMark(Doctor, D(10, 17), AttendanceHalf.Afternoon, "X", Planner, Now);
        AttendanceDutyDay[] duties =
        [
            new(Doctor, D(10, 17), "T1"), // thứ Bảy: cả ngày T1, buổi chiều đã ghi tay X.
            new(Doctor, D(10, 19), "T2"), // ngày lễ: lịch trực vẫn điền.
            new(Nurse, D(10, 16), "N"), // ngày nghỉ phép đã duyệt: giữ P khóa.
            new(Nurse, D(10, 20), "B1"),
            new(Nurse, D(10, 21), "N"), // ngoài kỳ đang xem.
            new(Midwife, D(10, 18), "T"), // không có trên bảng.
        ];
        var leaves = new[] { new AttendanceLeave(Nurse, D(10, 16), D(10, 16), 1m) };

        var grid = AttendanceGrid.Build(from, to, [Nurse, Doctor], sheet.Marks, calendar, leaves, new AttendanceDefaultCodes("X", "L", "P"), null, duties);

        Assert.Equal(["X", "X", "T1", "X", null, null, "T2", "T2", "X", "X"], grid[Doctor].Select(c => c.Code));
        Assert.Equal(AttendanceCellSource.Duty, grid[Doctor][AttendanceGrid.Index(from, D(10, 17), AttendanceHalf.Morning)].Source);
        Assert.Equal(AttendanceCellSource.Manual, grid[Doctor][AttendanceGrid.Index(from, D(10, 17), AttendanceHalf.Afternoon)].Source);
        Assert.Equal(AttendanceCellSource.Duty, grid[Doctor][AttendanceGrid.Index(from, D(10, 19), AttendanceHalf.Afternoon)].Source);
        Assert.Equal(["P", "P", null, null, null, null, "L", "L", "B1", "B1"], grid[Nurse].Select(c => c.Code));
        Assert.Equal([true, true, false, false, false, false, false, false, false, false], grid[Nurse].Select(c => c.Locked));
        Assert.Equal(AttendanceCellSource.Duty, grid[Nurse][AttendanceGrid.Index(from, D(10, 20), AttendanceHalf.Morning)].Source);
        Assert.Equal(2, grid.Count);

        // Không có lịch trực: như trước.
        var plain = AttendanceGrid.Build(from, to, [Doctor], sheet.Marks, calendar, [], new AttendanceDefaultCodes("X", "L", "P"));
        Assert.Equal(["X", "X", null, "X", null, null, "L", "L", "X", "X"], plain[Doctor].Select(c => c.Code));
    }

    private static DutySwapRequest NewRequest() =>
        DutySwapRequest.Create(
            Guid.NewGuid(),
            new AttendanceActor(Nurse, "Điều dưỡng (giả lập)"),
            new AttendanceActor(Doctor, "Bác sĩ (giả lập)"),
            [new DutySwapDay(D(10, 2), "N", null)],
            "Bận việc gia đình",
            Now);
}
