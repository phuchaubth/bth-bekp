using Consent.Domain.Common;
using Consent.Domain.Meetings;

namespace Consent.Domain.Tests;

/// <summary>
/// Điểm danh họp (quyết định 85b): mở 15 phút trước giờ họp, đi trễ sau số phút cho phép (mặc định 10), quét mã của cuộc họp, thư ký quét
/// mã cá nhân (thêm người chưa có tên), thư ký điểm danh trên danh sách, tài khoản màn hình của phòng họp. Dữ liệu giả lập.
/// </summary>
public sealed class MeetingCheckInDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 7, 30, 0, TimeSpan.Zero);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly MeetingActor Organizer = new(Guid.NewGuid(), "Thư ký khoa (giả lập)");
    private static readonly MeetingPerson Chair = new(Guid.NewGuid(), "Trưởng khoa (giả lập)", Ward);
    private static readonly MeetingPerson Secretary = new(Organizer.UserId, Organizer.Name, Ward);
    private static readonly MeetingPerson NurseA = new(Guid.NewGuid(), "Điều dưỡng A (giả lập)", Ward);
    private static readonly MeetingPerson NurseB = new(Guid.NewGuid(), "Điều dưỡng B (giả lập)", Ward);
    private static readonly MeetingPerson Guest = new(Guid.NewGuid(), "Bác sĩ khoa khác (giả lập)", Guid.NewGuid());

    private static MeetingDetails Details(MeetingKind kind = MeetingKind.Invited, int? capacity = null, int late = Meeting.DefaultLateAfterMinutes) =>
        new("Giao ban khoa (giả lập)", null, kind, false, capacity, Start, Start.AddHours(1), Guid.NewGuid(), null, late);

    private static Meeting Invited(int late = Meeting.DefaultLateAfterMinutes)
    {
        var meeting = Meeting.Create(Details(late: late), Organizer, Ward, Chair, Secretary, null, null, Now);
        meeting.Invite([new MeetingInviteDraft(NurseA, MeetingInviteSource.Individual, null), new MeetingInviteDraft(NurseB, MeetingInviteSource.Individual, null)], Now);
        return meeting;
    }

    private static MeetingInvitee Row(Meeting meeting, MeetingPerson person) => meeting.InviteeOf(person.UserId)!;

    [Fact]
    public void CheckInWindow_OpensFifteenMinutesBefore_ClosesAtEnd()
    {
        var meeting = Invited();

        Assert.Equal(Start.AddMinutes(-15), meeting.CheckInOpensAtUtc);
        Assert.False(meeting.IsCheckInOpen(Start.AddMinutes(-15).AddSeconds(-1)));
        Assert.True(meeting.IsCheckInOpen(Start.AddMinutes(-15)));
        Assert.True(meeting.IsCheckInOpen(Start.AddMinutes(59)));
        Assert.False(meeting.IsCheckInOpen(Start.AddHours(1)));
    }

    [Fact]
    public void CheckIn_RoomCode_BeforeOpen_Throws_AtOpen_RecordsTime()
    {
        var meeting = Invited();

        var early = Assert.Throws<DomainException>(() => meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(-16)));
        Assert.StartsWith("Chưa đến giờ điểm danh", early.Message, StringComparison.Ordinal);

        var result = meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(-15));

        Assert.False(result.Duplicate);
        Assert.False(result.Added);
        Assert.Equal(MeetingAttendance.Present, Row(meeting, NurseA).Attendance);
        Assert.Equal(Start.AddMinutes(-15), Row(meeting, NurseA).CheckedInAtUtc);
        Assert.Equal(MeetingCheckInMethod.RoomCode, Row(meeting, NurseA).CheckInMethod);
        Assert.Null(Row(meeting, NurseA).AttendanceByName);
        Assert.Equal(MeetingResponse.Accepted, Row(meeting, NurseA).Response);
        Assert.Equal(0, meeting.LateMinutes(Row(meeting, NurseA)));
        Assert.Equal(1, meeting.PresentCount);
    }

    [Fact]
    public void CheckIn_Again_KeepsFirstArrival()
    {
        var meeting = Invited();
        meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(-5));

        var again = meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(20));

        Assert.True(again.Duplicate);
        Assert.Equal(Start.AddMinutes(-5), Row(meeting, NurseA).CheckedInAtUtc);
        Assert.Equal(0, meeting.LateMinutes(Row(meeting, NurseA)));
    }

    [Theory]
    [InlineData(10, 599, 0)]
    [InlineData(10, 600, 0)]
    [InlineData(10, 659, 0)]
    [InlineData(10, 660, 11)]
    [InlineData(10, 1500, 25)]
    [InlineData(0, 59, 0)]
    [InlineData(0, 60, 1)]
    [InlineData(30, 1799, 0)]
    [InlineData(30, 1860, 31)]
    public void LateMinutes_CountsWholeMinutesAfterStart_OverAllowance(int allowance, int secondsAfterStart, int expected)
    {
        var meeting = Invited(late: allowance);
        meeting.Start(Organizer, Start);

        meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddSeconds(secondsAfterStart));

        Assert.Equal(allowance, meeting.LateAfterMinutes);
        Assert.Equal(expected, meeting.LateMinutes(Row(meeting, NurseA)));
    }

    [Fact]
    public void CheckIn_AfterEnd_OrCancelled_Throws()
    {
        var meeting = Invited();
        var ended = Assert.Throws<DomainException>(() => meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddHours(1)));
        Assert.Contains("báo thư ký ghi trên danh sách", ended.Message, StringComparison.Ordinal);

        var cancelled = Invited();
        cancelled.Cancel("Đổi lịch (giả lập)", Organizer, Now);
        Assert.Throws<DomainException>(() => cancelled.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start));
    }

    [Fact]
    public void CheckIn_InvitedMeeting_StrangerScanningRoomCode_Throws_SecretaryScanningPersonalCode_AddsWalkIn()
    {
        var meeting = Invited();

        var stranger = Assert.Throws<DomainException>(() => meeting.CheckIn(Guest, MeetingCheckInMethod.RoomCode, null, Start));
        Assert.StartsWith("Bạn không có tên trong cuộc họp này", stranger.Message, StringComparison.Ordinal);
        Assert.Null(meeting.InviteeOf(Guest.UserId));

        var result = meeting.CheckIn(Guest, MeetingCheckInMethod.PersonalCode, Organizer, Start.AddMinutes(2));

        Assert.True(result.Added);
        var row = Row(meeting, Guest);
        Assert.Equal(MeetingInviteSource.WalkIn, row.Source);
        Assert.Equal(MeetingResponse.Accepted, row.Response);
        Assert.Equal(MeetingAttendance.Present, row.Attendance);
        Assert.Equal(MeetingCheckInMethod.PersonalCode, row.CheckInMethod);
        Assert.Equal(Organizer.Name, row.AttendanceByName);
    }

    [Fact]
    public void CheckIn_OpenMeeting_RegistersNewcomer_UntilFull()
    {
        var meeting = Meeting.Create(Details(MeetingKind.Open, capacity: 3), Organizer, Ward, Chair, Secretary, null, null, Now);

        var first = meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start);

        Assert.True(first.Added);
        Assert.Equal(MeetingInviteSource.SelfRegistered, Row(meeting, NurseA).Source);
        Assert.Equal(3, meeting.AttendingCount);
        var full = Assert.Throws<DomainException>(() => meeting.CheckIn(NurseB, MeetingCheckInMethod.RoomCode, null, Start));
        Assert.Equal("Họp đã đủ 3 chỗ: báo thư ký.", full.Message);
    }

    [Fact]
    public void CheckIn_ReplacedInvitee_Throws_SubstituteChecksIn()
    {
        var meeting = Invited();
        meeting.RequestSubstitute(NurseA.UserId, Guest, null, Now);
        var request = Row(meeting, NurseA);
        meeting.DecideSubstitute(request.Id, true, null, new MeetingActor(Chair.UserId, Chair.Name), Now);

        var replaced = Assert.Throws<DomainException>(() => meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start));
        Assert.Equal("Bạn đã cử người dự thay: người dự thay điểm danh.", replaced.Message);
        var byCode = Assert.Throws<DomainException>(() => meeting.CheckIn(NurseA, MeetingCheckInMethod.PersonalCode, Organizer, Start));
        Assert.StartsWith(NurseA.Name, byCode.Message, StringComparison.Ordinal);

        meeting.CheckIn(Guest, MeetingCheckInMethod.RoomCode, null, Start);
        Assert.Equal(MeetingAttendance.Present, Row(meeting, Guest).Attendance);
    }

    [Fact]
    public void CheckIn_ClearsPendingSubstitute_AndTurnsDeclineIntoAttendance()
    {
        var meeting = Invited();
        meeting.RequestSubstitute(NurseA.UserId, Guest, "Bận trực (giả lập)", Now);
        meeting.Respond(NurseB.UserId, MeetingResponse.Declined, "Đi học (giả lập)", Now);

        meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start);
        meeting.CheckIn(NurseB, MeetingCheckInMethod.RoomCode, null, Start);

        Assert.Equal(MeetingSubstituteStatus.None, Row(meeting, NurseA).SubstituteStatus);
        Assert.Null(Row(meeting, NurseA).SubstituteUserId);
        Assert.Equal(MeetingResponse.Accepted, Row(meeting, NurseA).Response);
        Assert.Equal(MeetingResponse.Accepted, Row(meeting, NurseB).Response);
        Assert.Null(Row(meeting, NurseB).ResponseNote);
    }

    [Fact]
    public void Present_CannotDeclineOrSendSubstitute()
    {
        var meeting = Invited();
        meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(-10));

        var decline = Assert.Throws<DomainException>(() => meeting.Respond(NurseA.UserId, MeetingResponse.Declined, "Về sớm (giả lập)", Start.AddMinutes(-5)));
        Assert.Equal("Bạn đã điểm danh có mặt, không báo vắng được.", decline.Message);
        var substitute = Assert.Throws<DomainException>(() => meeting.RequestSubstitute(NurseA.UserId, Guest, null, Start.AddMinutes(-5)));
        Assert.Equal("Bạn đã điểm danh có mặt, không cử người thay được.", substitute.Message);
    }

    [Fact]
    public void MarkAttendance_PresentWithArrivalTime_AbsentWithNote_Clear()
    {
        var meeting = Invited();
        meeting.Start(Organizer, Start);
        var a = Row(meeting, NurseA);
        var b = Row(meeting, NurseB);

        meeting.MarkAttendance(a.Id, MeetingAttendance.Present, Start.AddMinutes(12), " Vào muộn vì cấp cứu (giả lập) ", Organizer, Start.AddMinutes(30));
        meeting.MarkAttendance(b.Id, MeetingAttendance.Absent, null, "Có phép (giả lập)", Organizer, Start.AddMinutes(30));

        Assert.Equal(MeetingAttendance.Present, a.Attendance);
        Assert.Equal(Start.AddMinutes(12), a.CheckedInAtUtc);
        Assert.Equal(MeetingCheckInMethod.Secretary, a.CheckInMethod);
        Assert.Equal("Vào muộn vì cấp cứu (giả lập)", a.AttendanceNote);
        Assert.Equal(Organizer.Name, a.AttendanceByName);
        Assert.Equal(12, meeting.LateMinutes(a));
        Assert.Equal(MeetingAttendance.Absent, b.Attendance);
        Assert.Null(b.CheckedInAtUtc);
        Assert.Equal("Có phép (giả lập)", b.AttendanceNote);
        Assert.Equal(0, meeting.LateMinutes(b));

        meeting.MarkAttendance(a.Id, MeetingAttendance.NotChecked, null, null, Organizer, Start.AddMinutes(31));

        Assert.Equal(MeetingAttendance.NotChecked, a.Attendance);
        Assert.Null(a.CheckedInAtUtc);
        Assert.Equal(MeetingCheckInMethod.None, a.CheckInMethod);
        Assert.Null(a.AttendanceNote);
        Assert.Equal(0, meeting.PresentCount);
    }

    [Fact]
    public void MarkAttendance_AfterEnd_Allowed()
    {
        var meeting = Invited();
        var a = Row(meeting, NurseA);

        meeting.MarkAttendance(a.Id, MeetingAttendance.Present, Start, null, Organizer, Start.AddDays(1));

        Assert.Equal(Start, a.CheckedInAtUtc);
    }

    [Fact]
    public void MarkAttendance_Rules()
    {
        var meeting = Invited();
        var a = Row(meeting, NurseA);
        var during = Start.AddMinutes(20);

        Assert.Equal("Giờ đến: chọn giờ đến.", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(a.Id, MeetingAttendance.Present, null, null, Organizer, during)).Message);
        Assert.StartsWith("Giờ đến phải", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(a.Id, MeetingAttendance.Present, Start.AddMinutes(-16), null, Organizer, during)).Message, StringComparison.Ordinal);
        Assert.StartsWith("Giờ đến phải", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(a.Id, MeetingAttendance.Present, Start.AddHours(1).AddMinutes(1), null, Organizer, Start.AddDays(1))).Message, StringComparison.Ordinal);
        Assert.Equal("Giờ đến chưa tới.", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(a.Id, MeetingAttendance.Present, during.AddMinutes(5), null, Organizer, during)).Message);
        Assert.StartsWith("Chưa đến giờ điểm danh", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(a.Id, MeetingAttendance.Absent, null, null, Organizer, Start.AddMinutes(-16))).Message, StringComparison.Ordinal);
        Assert.Equal("Chọn Có mặt, Vắng hoặc Chưa điểm danh.", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(a.Id, (MeetingAttendance)9, null, null, Organizer, during)).Message);
        Assert.Equal("Không tìm thấy người trong danh sách.", Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(Guid.NewGuid(), MeetingAttendance.Absent, null, null, Organizer, during)).Message);

        meeting.MarkAttendance(a.Id, MeetingAttendance.Present, during.AddSeconds(30), null, Organizer, during);
        Assert.Equal(during.AddSeconds(30), a.CheckedInAtUtc);
    }

    [Fact]
    public void MarkAttendance_ReplacedOrCancelled_Throws()
    {
        var meeting = Invited();
        meeting.RequestSubstitute(NurseA.UserId, Guest, null, Now);
        meeting.DecideSubstitute(Row(meeting, NurseA).Id, true, null, new MeetingActor(Chair.UserId, Chair.Name), Now);

        var replaced = Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(Row(meeting, NurseA).Id, MeetingAttendance.Present, Start, null, Organizer, Start));
        Assert.EndsWith("đã cử người dự thay: điểm danh người dự thay.", replaced.Message, StringComparison.Ordinal);

        var cancelled = Invited();
        cancelled.Cancel("Đổi lịch (giả lập)", Organizer, Now);
        Assert.Throws<DomainException>(
            () => cancelled.MarkAttendance(Row(cancelled, NurseB).Id, MeetingAttendance.Absent, null, null, Organizer, Start));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    public void LateAllowance_OutOfRange_Throws(int minutes)
    {
        var error = Assert.Throws<DomainException>(
            () => Meeting.Create(Details(late: minutes), Organizer, Ward, Chair, Secretary, null, null, Now));

        Assert.Equal("Số phút tính đi trễ từ 0 đến 60.", error.Message);
    }

    [Fact]
    public void Update_ChangesLateAllowance()
    {
        var meeting = Invited();

        meeting.Update(Details(late: 0), Chair, Secretary, Now);

        Assert.Equal(0, meeting.LateAfterMinutes);
    }

    [Fact]
    public void Room_Screen_SetAndClear_EmptyRejected()
    {
        var room = MeetingRoom.Create("Phòng họp A (giả lập)", null, 20, null, null, Now);
        var screen = Guid.NewGuid();

        room.SetScreen(screen, Now);
        Assert.Equal(screen, room.ScreenUserId);
        room.SetScreen(null, Now);
        Assert.Null(room.ScreenUserId);
        Assert.Throws<DomainException>(() => room.SetScreen(Guid.Empty, Now));
    }

    [Fact]
    public void QrPayloads_DifferByPurpose()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual(MeetingQr.MeetingPayload(id, 5, 0), MeetingQr.PersonPayload(id, 5, 0));
        Assert.NotEqual(MeetingQr.MeetingPayload(id, 5, 0), MeetingQr.MeetingPayload(id, 6, 0));
        Assert.NotEqual(MeetingQr.MeetingPayload(id, 5, 0), MeetingQr.MeetingPayload(id, 5, 1));
        Assert.NotEqual(MeetingQr.MeetingPayload(id, 51, 0), MeetingQr.MeetingPayload(id, 5, 10));
        Assert.StartsWith("meeting-qr:", MeetingQr.MeetingPayload(id, 5, 0), StringComparison.Ordinal);
        Assert.StartsWith("meeting-person:", MeetingQr.PersonPayload(id, 5, 0), StringComparison.Ordinal);
    }
}
