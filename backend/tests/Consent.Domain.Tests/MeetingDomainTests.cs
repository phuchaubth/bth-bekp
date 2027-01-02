using Consent.Domain.Common;
using Consent.Domain.Meetings;

namespace Consent.Domain.Tests;

/// <summary>
/// Phòng họp (quyết định 85): phòng họp, nhóm mời, cuộc họp (giờ, phòng hoặc địa điểm, họp mở, họp kín), đặt phòng chờ duyệt lại khi đổi
/// giờ, phòng; trả lời lời mời, cử người thay, đăng ký họp mở; các buổi của cuộc họp định kỳ. Dữ liệu giả lập.
/// </summary>
public sealed class MeetingDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero);
    private static readonly Guid Room = Guid.NewGuid();
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly MeetingActor Organizer = new(Guid.NewGuid(), "Thư ký khoa (giả lập)");
    private static readonly MeetingPerson Chair = new(Guid.NewGuid(), "Trưởng khoa (giả lập)", Ward);
    private static readonly MeetingPerson Secretary = new(Organizer.UserId, Organizer.Name, Ward);
    private static readonly MeetingPerson NurseA = new(Guid.NewGuid(), "Điều dưỡng A (giả lập)", Ward);
    private static readonly MeetingPerson NurseB = new(Guid.NewGuid(), "Điều dưỡng B (giả lập)", Ward);
    private static readonly MeetingActor Hcqt = new(Guid.NewGuid(), "Phòng HCQT (giả lập)");

    private static MeetingDetails Details(
        string? title = " Giao ban khoa (giả lập) ",
        MeetingKind kind = MeetingKind.Invited,
        bool confidential = false,
        int? capacity = null,
        DateTimeOffset? start = null,
        TimeSpan? duration = null,
        Guid? room = null,
        bool noRoom = false,
        string? location = null) =>
        new(
            title,
            "Nội dung họp (giả lập)",
            kind,
            confidential,
            capacity,
            start ?? Start,
            (start ?? Start) + (duration ?? TimeSpan.FromHours(1)),
            noRoom ? null : room ?? Room,
            location);

    private static Meeting Create(MeetingDetails? details = null) =>
        Meeting.Create(details ?? Details(), Organizer, Ward, Chair, Secretary, null, null, Now);

    private static Meeting Invited(params MeetingPerson[] people)
    {
        var meeting = Create();
        meeting.Invite(people.Select(p => new MeetingInviteDraft(p, MeetingInviteSource.Individual, null)), Now);
        return meeting;
    }

    [Fact]
    public void Create_RoomBookingPending_LeadsAccepted_TitleTrimmed()
    {
        var meeting = Create();

        Assert.Equal("Giao ban khoa (giả lập)", meeting.Title);
        Assert.Equal(MeetingRoomStatus.Pending, meeting.RoomStatus);
        Assert.True(meeting.HoldsRoom);
        Assert.Equal(MeetingStatus.Scheduled, meeting.Status);
        Assert.Equal(2, meeting.Invitees.Count);
        Assert.All(meeting.Invitees, i => Assert.Equal(MeetingResponse.Accepted, i.Response));
        Assert.All(meeting.Invitees, i => Assert.Equal(MeetingInviteSource.Lead, i.Source));
        Assert.Null(meeting.ChangedAtUtc);
    }

    [Fact]
    public void Create_ChairAlsoSecretary_OneRow()
    {
        var meeting = Meeting.Create(Details(), Organizer, Ward, Chair, Chair, null, null, Now);

        Assert.Single(meeting.Invitees);
        Assert.True(meeting.IsLead(Chair.UserId));
    }

    [Fact]
    public void Create_ElsewhereWithoutRoom_NoBooking()
    {
        var meeting = Create(Details(noRoom: true, location: "Hội trường ngoài bệnh viện (giả lập)"));

        Assert.Equal(MeetingRoomStatus.None, meeting.RoomStatus);
        Assert.False(meeting.HoldsRoom);
    }

    [Theory]
    [InlineData("noPlace", "Chọn phòng họp hoặc nhập địa điểm.")]
    [InlineData("endsBefore", "Giờ kết thúc phải sau giờ bắt đầu.")]
    [InlineData("tooLong", "Thời gian họp tối đa 12 giờ")]
    [InlineData("past", "Giờ bắt đầu đã qua.")]
    [InlineData("openConfidential", "Họp mở không đặt là họp kín được.")]
    [InlineData("noTitle", "Nhập tên cuộc họp.")]
    [InlineData("capacity", "Số chỗ từ 1 đến 5000.")]
    public void Create_Invalid_Rejected(string invalid, string message)
    {
        var details = invalid switch
        {
            "noPlace" => Details(noRoom: true, location: "  "),
            "endsBefore" => Details(duration: TimeSpan.Zero),
            "tooLong" => Details(duration: TimeSpan.FromHours(12.5)),
            "past" => Details(start: Now.AddMinutes(-1)),
            "openConfidential" => Details(kind: MeetingKind.Open, confidential: true),
            "noTitle" => Details(title: " "),
            _ => Details(kind: MeetingKind.Open, capacity: 0),
        };

        var error = Assert.Throws<DomainException>(() => Create(details));
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_TwelveHoursExactly_Allowed_AndInvitedMeetingHasNoCapacity()
    {
        var meeting = Create(Details(duration: TimeSpan.FromHours(12), capacity: 30));

        Assert.Equal(TimeSpan.FromHours(12), meeting.EndsAtUtc - meeting.StartsAtUtc);
        Assert.Null(meeting.Capacity);
    }

    [Fact]
    public void Update_TimeOrRoomChanged_RebookAndMarkChanged_TitleOnly_KeepsApproval()
    {
        var meeting = Create();
        meeting.DecideRoom(true, null, Hcqt, Now);
        var later = Now.AddHours(1);

        meeting.Update(Details(title: "Giao ban tuần (giả lập)"), Chair, Secretary, later);
        Assert.Equal(MeetingRoomStatus.Approved, meeting.RoomStatus);
        Assert.Null(meeting.ChangedAtUtc);

        meeting.Update(Details(start: Start.AddHours(1)), Chair, Secretary, later);
        Assert.Equal(MeetingRoomStatus.Pending, meeting.RoomStatus);
        Assert.Null(meeting.RoomDecidedByName);
        Assert.Equal(later, meeting.ChangedAtUtc);

        meeting.DecideRoom(true, null, Hcqt, later);
        var other = Guid.NewGuid();
        meeting.Update(Details(start: Start.AddHours(1), room: other), Chair, Secretary, later.AddMinutes(5));
        Assert.Equal(MeetingRoomStatus.Pending, meeting.RoomStatus);
        Assert.Equal(other, meeting.RoomId);
    }

    [Fact]
    public void Update_LocationChanged_MarkedChanged_WithoutRoomStaysNone()
    {
        var meeting = Create(Details(noRoom: true, location: "Hội trường A (giả lập)"));

        meeting.Update(Details(noRoom: true, location: "Hội trường B (giả lập)"), Chair, Secretary, Now.AddMinutes(1));

        Assert.Equal(MeetingRoomStatus.None, meeting.RoomStatus);
        Assert.Equal(Now.AddMinutes(1), meeting.ChangedAtUtc);
    }

    [Fact]
    public void Update_NewChair_AddedAsAcceptedLead_PreviousStaysListed()
    {
        var meeting = Invited(NurseA);

        meeting.Update(Details(), NurseA, Secretary, Now);

        Assert.Equal(NurseA.UserId, meeting.ChairUserId);
        Assert.Equal(MeetingResponse.Accepted, meeting.InviteeOf(NurseA.UserId)!.Response);
        Assert.NotNull(meeting.InviteeOf(Chair.UserId));
        Assert.False(meeting.IsLead(Chair.UserId));
    }

    [Fact]
    public void Cancelled_OrEnded_NoMoreChanges()
    {
        var cancelled = Create();
        Assert.Throws<DomainException>(() => cancelled.Cancel(" ", Organizer, Now));
        cancelled.Cancel("Trùng lịch giao ban viện (giả lập)", Organizer, Now);
        Assert.Equal(MeetingStatus.Cancelled, cancelled.Status);
        Assert.False(cancelled.HoldsRoom);
        Assert.Equal(Now, cancelled.ChangedAtUtc);
        var error = Assert.Throws<DomainException>(() => cancelled.Update(Details(), Chair, Secretary, Now));
        Assert.Equal("Cuộc họp đã hủy, không sửa được.", error.Message);

        var ended = Invited(NurseA);
        var afterEnd = ended.EndsAtUtc;
        Assert.True(ended.HasEnded(afterEnd));
        Assert.False(ended.HasEnded(afterEnd.AddTicks(-1)));
        var late = Assert.Throws<DomainException>(() => ended.Respond(NurseA.UserId, MeetingResponse.Accepted, null, afterEnd));
        Assert.Equal("Cuộc họp đã kết thúc, không trả lời được.", late.Message);
    }

    [Fact]
    public void DecideRoom_RejectNeedsReason_RevokeOnlyApproved()
    {
        var meeting = Create();
        Assert.Throws<DomainException>(() => meeting.RevokeRoom("Sửa phòng (giả lập)", Hcqt, Now));
        var noReason = Assert.Throws<DomainException>(() => meeting.DecideRoom(false, " ", Hcqt, Now));
        Assert.Equal("Nhập lý do không duyệt.", noReason.Message);

        meeting.DecideRoom(false, "Phòng đã có lịch tiếp đoàn (giả lập)", Hcqt, Now);
        Assert.Equal(MeetingRoomStatus.Rejected, meeting.RoomStatus);
        Assert.Equal("Phòng HCQT (giả lập)", meeting.RoomDecidedByName);
        Assert.False(meeting.HoldsRoom);
        Assert.Equal(Now, meeting.ChangedAtUtc);
        Assert.Throws<DomainException>(() => meeting.DecideRoom(true, null, Hcqt, Now));

        var approved = Create();
        approved.DecideRoom(true, null, Hcqt, Now);
        Assert.Null(approved.ChangedAtUtc);
        approved.RevokeRoom("Phòng sửa điều hòa (giả lập)", Hcqt, Now.AddHours(1));
        Assert.Equal(MeetingRoomStatus.Rejected, approved.RoomStatus);
        Assert.Equal("Phòng sửa điều hòa (giả lập)", approved.RoomDecisionNote);
        Assert.Equal(Now.AddHours(1), approved.ChangedAtUtc);
    }

    [Fact]
    public void Invite_SkipsExisting_RemoveLeadRefused()
    {
        var meeting = Invited(NurseA);

        var added = meeting.Invite(
            [
                new MeetingInviteDraft(NurseA, MeetingInviteSource.Department, "Khoa Nội (giả lập)"),
                new MeetingInviteDraft(NurseB, MeetingInviteSource.Group, "Nhóm giao ban (giả lập)"),
            ],
            Now);

        Assert.Equal(1, added);
        Assert.Equal(MeetingInviteSource.Individual, meeting.InviteeOf(NurseA.UserId)!.Source);
        Assert.Equal("Nhóm giao ban (giả lập)", meeting.InviteeOf(NurseB.UserId)!.SourceName);
        Assert.Equal(MeetingResponse.Pending, meeting.InviteeOf(NurseB.UserId)!.Response);
        var lead = Assert.Throws<DomainException>(() => meeting.RemoveInvitee(meeting.InviteeOf(Chair.UserId)!.Id, Now));
        Assert.StartsWith("Không bỏ được chủ trì, thư ký", lead.Message, StringComparison.Ordinal);
        meeting.RemoveInvitee(meeting.InviteeOf(NurseB.UserId)!.Id, Now);
        Assert.Null(meeting.InviteeOf(NurseB.UserId));
    }

    [Fact]
    public void Respond_DeclineNeedsReason_LeadsCannotDecline_StrangerRefused()
    {
        var meeting = Invited(NurseA);

        Assert.Equal("Nhập lý do vắng.", Assert.Throws<DomainException>(() => meeting.Respond(NurseA.UserId, MeetingResponse.Declined, " ", Now)).Message);
        meeting.Respond(NurseA.UserId, MeetingResponse.Declined, "Trực khoa (giả lập)", Now);
        Assert.Equal(MeetingResponse.Declined, meeting.InviteeOf(NurseA.UserId)!.Response);
        Assert.Equal("Trực khoa (giả lập)", meeting.InviteeOf(NurseA.UserId)!.ResponseNote);
        meeting.Respond(NurseA.UserId, MeetingResponse.Accepted, null, Now);
        Assert.Equal(MeetingResponse.Accepted, meeting.InviteeOf(NurseA.UserId)!.Response);

        Assert.StartsWith("Chủ trì, thư ký không báo vắng", Assert.Throws<DomainException>(
            () => meeting.Respond(Chair.UserId, MeetingResponse.Declined, "Bận (giả lập)", Now)).Message, StringComparison.Ordinal);
        Assert.Equal("Bạn không có tên trong danh sách mời của cuộc họp này.", Assert.Throws<DomainException>(
            () => meeting.Respond(NurseB.UserId, MeetingResponse.Accepted, null, Now)).Message);
        Assert.Throws<DomainException>(() => meeting.Respond(NurseA.UserId, MeetingResponse.Replaced, null, Now));
    }

    [Fact]
    public void Substitute_Approved_SubstituteAttendsForOriginal_RemoveSubstituteResetsOriginal()
    {
        var meeting = Invited(NurseA);
        meeting.RequestSubstitute(NurseA.UserId, NurseB, "Đi học (giả lập)", Now);
        var original = meeting.InviteeOf(NurseA.UserId)!;
        Assert.Equal(MeetingSubstituteStatus.Pending, original.SubstituteStatus);
        Assert.Equal(MeetingResponse.Pending, original.Response);

        meeting.DecideSubstitute(original.Id, true, null, new MeetingActor(Chair.UserId, Chair.Name), Now);

        Assert.Equal(MeetingResponse.Replaced, original.Response);
        Assert.Equal(MeetingSubstituteStatus.Approved, original.SubstituteStatus);
        var substitute = meeting.InviteeOf(NurseB.UserId)!;
        Assert.Equal(MeetingInviteSource.Substitute, substitute.Source);
        Assert.Equal(MeetingResponse.Accepted, substitute.Response);
        Assert.Equal(original.Id, substitute.SubstituteForInviteeId);
        Assert.Equal(NurseA.Name, substitute.SourceName);
        Assert.Equal("Bạn đã cử người dự thay.", Assert.Throws<DomainException>(
            () => meeting.Respond(NurseA.UserId, MeetingResponse.Accepted, null, Now)).Message);

        meeting.RemoveInvitee(substitute.Id, Now);
        Assert.Equal(MeetingResponse.Pending, original.Response);
        Assert.Equal(MeetingSubstituteStatus.None, original.SubstituteStatus);
        Assert.Null(original.SubstituteUserId);
    }

    [Fact]
    public void Substitute_RejectedNeedsReason_AnswerAgainClearsPendingRequest_InvalidRequestsRefused()
    {
        var meeting = Invited(NurseA, NurseB);
        var other = new MeetingPerson(Guid.NewGuid(), "Điều dưỡng C (giả lập)", Ward);

        Assert.Throws<DomainException>(() => meeting.RequestSubstitute(NurseA.UserId, NurseA, null, Now));
        Assert.StartsWith("Người dự thay Điều dưỡng B (giả lập) đã có tên", Assert.Throws<DomainException>(
            () => meeting.RequestSubstitute(NurseA.UserId, NurseB, null, Now)).Message, StringComparison.Ordinal);
        Assert.StartsWith("Chủ trì, thư ký không cử người thay", Assert.Throws<DomainException>(
            () => meeting.RequestSubstitute(Chair.UserId, other, null, Now)).Message, StringComparison.Ordinal);

        meeting.RequestSubstitute(NurseA.UserId, other, null, Now);
        var invitee = meeting.InviteeOf(NurseA.UserId)!;
        var by = new MeetingActor(Secretary.UserId, Secretary.Name);
        Assert.Equal("Nhập lý do không đồng ý.", Assert.Throws<DomainException>(() => meeting.DecideSubstitute(invitee.Id, false, null, by, Now)).Message);
        meeting.DecideSubstitute(invitee.Id, false, "Cần chính người được mời (giả lập)", by, Now);
        Assert.Equal(MeetingSubstituteStatus.Rejected, invitee.SubstituteStatus);
        Assert.Equal(MeetingResponse.Pending, invitee.Response);
        Assert.Null(meeting.InviteeOf(other.UserId));
        Assert.Throws<DomainException>(() => meeting.DecideSubstitute(invitee.Id, true, null, by, Now));

        meeting.RequestSubstitute(NurseA.UserId, other, null, Now);
        meeting.Respond(NurseA.UserId, MeetingResponse.Accepted, null, Now);
        Assert.Equal(MeetingSubstituteStatus.None, invitee.SubstituteStatus);
        Assert.Null(invitee.SubstituteName);
    }

    [Fact]
    public void Register_OpenOnly_CapacityCounted_DeclinedCanRegisterAgain_Unregister()
    {
        var invited = Create();
        Assert.StartsWith("Chỉ đăng ký được họp mở", Assert.Throws<DomainException>(() => invited.Register(NurseA, Now)).Message, StringComparison.Ordinal);

        // Chủ trì và thư ký chiếm 2 chỗ.
        var open = Create(Details(kind: MeetingKind.Open, capacity: 3));
        open.Register(NurseA, Now);
        Assert.Equal(MeetingInviteSource.SelfRegistered, open.InviteeOf(NurseA.UserId)!.Source);
        Assert.Equal(MeetingResponse.Accepted, open.InviteeOf(NurseA.UserId)!.Response);
        Assert.Equal("Bạn đã có tên trong danh sách cuộc họp này.", Assert.Throws<DomainException>(() => open.Register(NurseA, Now)).Message);
        Assert.Equal("Họp đã đủ 3 chỗ.", Assert.Throws<DomainException>(() => open.Register(NurseB, Now)).Message);

        open.Respond(NurseA.UserId, MeetingResponse.Declined, "Bận (giả lập)", Now);
        open.Register(NurseB, Now);
        Assert.Equal("Họp đã đủ 3 chỗ.", Assert.Throws<DomainException>(() => open.Register(NurseA, Now)).Message);
        open.Unregister(NurseB.UserId, Now);
        open.Register(NurseA, Now);
        Assert.Equal(MeetingResponse.Accepted, open.InviteeOf(NurseA.UserId)!.Response);
        Assert.Throws<DomainException>(() => open.Unregister(Chair.UserId, Now));
        Assert.StartsWith("Số chỗ ít hơn số người đã có tên", Assert.Throws<DomainException>(
            () => open.Update(Details(kind: MeetingKind.Open, capacity: 2), Chair, Secretary, Now)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MarkSeen_ClearsChangedFlagTime()
    {
        var meeting = Invited(NurseA);
        var invitee = meeting.InviteeOf(NurseA.UserId)!;
        Assert.Equal(Now, invitee.SeenAtUtc);

        meeting.MarkSeen(NurseA.UserId, Now.AddHours(2));
        meeting.MarkSeen(Guid.NewGuid(), Now.AddHours(2));

        Assert.Equal(Now.AddHours(2), invitee.SeenAtUtc);
    }

    [Fact]
    public void Schedule_Weekly_EveryTwoWeeks_UntilInclusive()
    {
        var first = new DateTime(2026, 12, 7, 14, 0, 0);

        var weekly = MeetingSchedule.Starts(first, MeetingRepeat.Weekly, 1, new DateOnly(2026, 12, 28));
        var biweekly = MeetingSchedule.Starts(first, MeetingRepeat.Weekly, 2, new DateOnly(2027, 1, 4));

        Assert.Equal([first, first.AddDays(7), first.AddDays(14), first.AddDays(21)], weekly);
        Assert.Equal([first, first.AddDays(14), first.AddDays(28)], biweekly);
        Assert.Equal("Hằng tuần, thứ Hai, đến 28/12/2026", MeetingSchedule.Describe(first, MeetingRepeat.Weekly, 1, new DateOnly(2026, 12, 28)));
        Assert.Equal("2 tuần một lần, thứ Hai, đến 04/01/2027", MeetingSchedule.Describe(first, MeetingRepeat.Weekly, 2, new DateOnly(2027, 1, 4)));
        Assert.Equal(2, MeetingSchedule.Starts(first, MeetingRepeat.Weekly, 2, new DateOnly(2027, 1, 3)).Count);
    }

    [Fact]
    public void Schedule_Monthly_Day31_FallsBackToLastDayOfMonth()
    {
        var first = new DateTime(2027, 1, 31, 8, 0, 0);

        var starts = MeetingSchedule.Starts(first, MeetingRepeat.Monthly, 1, new DateOnly(2027, 4, 30));

        Assert.Equal(
            [first, new DateTime(2027, 2, 28, 8, 0, 0), new DateTime(2027, 3, 31, 8, 0, 0), new DateTime(2027, 4, 30, 8, 0, 0)],
            starts);
        Assert.Equal("Hằng tháng, ngày 31, đến 30/04/2027", MeetingSchedule.Describe(first, MeetingRepeat.Monthly, 1, new DateOnly(2027, 4, 30)));
    }

    [Theory]
    [InlineData(MeetingRepeat.Weekly, 0, 30, "Lặp lại mỗi 1 đến 4 tuần.")]
    [InlineData(MeetingRepeat.Monthly, 5, 30, "Lặp lại mỗi 1 đến 4 tháng.")]
    [InlineData(MeetingRepeat.Weekly, 1, -1, "Ngày kết thúc lặp lại phải từ ngày họp đầu tiên trở đi.")]
    [InlineData(MeetingRepeat.Weekly, 1, 367, "Họp định kỳ lặp lại tối đa một năm.")]
    public void Schedule_Invalid_Rejected(MeetingRepeat repeat, int interval, int untilDays, string message)
    {
        var first = new DateTime(2026, 12, 7, 14, 0, 0);

        var error = Assert.Throws<DomainException>(
            () => MeetingSchedule.Starts(first, repeat, interval, DateOnly.FromDateTime(first).AddDays(untilDays)));

        Assert.Equal(message, error.Message);
    }

    [Fact]
    public void Schedule_OneYearWeekly_53Occurrences_NoneIsSingle()
    {
        var first = new DateTime(2026, 12, 7, 14, 0, 0);

        Assert.Equal(53, MeetingSchedule.Starts(first, MeetingRepeat.Weekly, 1, DateOnly.FromDateTime(first).AddDays(366)).Count);
        Assert.Equal([first], MeetingSchedule.Starts(first, MeetingRepeat.None, 0, DateOnly.MinValue));
    }

    [Fact]
    public void Room_And_Group_Validation()
    {
        var room = MeetingRoom.Create(" Phòng họp tầng 3 (giả lập) ", "Cơ sở 1, nhà A", 30, "Máy chiếu, loa", null, Now);
        Assert.Equal("Phòng họp tầng 3 (giả lập)", room.Name);
        Assert.True(room.IsActive);
        Assert.Equal("Số chỗ ngồi từ 1 đến 2000.", Assert.Throws<DomainException>(
            () => room.Update("Phòng (giả lập)", null, 0, null, null, true, Now)).Message);
        room.Update("Phòng (giả lập)", null, null, null, null, false, Now);
        Assert.False(room.IsActive);

        Assert.Equal("Chọn thành viên của nhóm.", Assert.Throws<DomainException>(
            () => MeetingGroup.Create("Ban Giám đốc (giả lập)", null, [Guid.Empty], Now)).Message);
        var group = MeetingGroup.Create("Ban Giám đốc (giả lập)", null, [NurseA.UserId, NurseA.UserId, NurseB.UserId], Now);
        Assert.Equal(2, group.Members.Count);
        group.Update("Ban Giám đốc (giả lập)", null, true, [NurseB.UserId, Chair.UserId], Now);
        Assert.Equal(new[] { NurseB.UserId, Chair.UserId }.Order(), group.Members.Select(m => m.UserId).Order());
    }
}
