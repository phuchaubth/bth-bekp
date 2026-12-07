using Consent.Domain.Common;
using Consent.Domain.Meetings;

namespace Consent.Domain.Tests;

/// <summary>
/// Quyết định 95: thư ký (hoặc người tổ chức) bấm Bắt đầu, Kết thúc họp; đi trễ tính từ lúc bấm Bắt đầu, không bấm thì không ai đi trễ;
/// đổi giờ họp mọi lúc trước khi kết thúc (kể cả đang họp), phải ghi lý do, người được mời thấy có thay đổi. Dữ liệu giả lập.
/// </summary>
public sealed class MeetingProgressDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 7, 30, 0, TimeSpan.Zero);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly MeetingActor Organizer = new(Guid.NewGuid(), "Thư ký khoa (giả lập)");
    private static readonly MeetingPerson Chair = new(Guid.NewGuid(), "Trưởng khoa (giả lập)", Ward);
    private static readonly MeetingPerson Secretary = new(Organizer.UserId, Organizer.Name, Ward);
    private static readonly MeetingPerson Nurse = new(Guid.NewGuid(), "Điều dưỡng A (giả lập)", Ward);

    private static Meeting Invited()
    {
        var details = new MeetingDetails("Giao ban khoa (giả lập)", null, MeetingKind.Invited, false, null, Start, Start.AddHours(1), Guid.NewGuid(), null, 10);
        var meeting = Meeting.Create(details, Organizer, Ward, Chair, Secretary, null, null, Now);
        meeting.Invite([new MeetingInviteDraft(Nurse, MeetingInviteSource.Individual, null)], Now);
        return meeting;
    }

    private static MeetingInvitee Row(Meeting meeting) => meeting.InviteeOf(Nurse.UserId)!;

    [Fact]
    public void NotStarted_CheckInStillOpens_NobodyLate()
    {
        var meeting = Invited();

        Assert.True(meeting.IsCheckInOpen(Start.AddMinutes(-15)));
        meeting.CheckIn(Nurse, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(40));

        Assert.False(meeting.IsStarted);
        Assert.Equal(MeetingAttendance.Present, Row(meeting).Attendance);
        Assert.Equal(0, meeting.LateMinutes(Row(meeting)));
    }

    [Theory]
    [InlineData(20, 29, 0)]
    [InlineData(20, 31, 11)]
    [InlineData(-5, 5, 0)]
    [InlineData(-5, 6, 11)]
    public void LateMinutes_CountFromStartPressed(int startedMinutesAfter, int arrivedMinutesAfter, int expected)
    {
        var meeting = Invited();
        meeting.Start(Organizer, Start.AddMinutes(startedMinutesAfter));

        meeting.CheckIn(Nurse, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(arrivedMinutesAfter));

        Assert.Equal(expected, meeting.LateMinutes(Row(meeting)));
    }

    [Fact]
    public void LateMinutes_ArrivedBeforeStartPressed_NotLate()
    {
        var meeting = Invited();
        meeting.CheckIn(Nurse, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(25));
        meeting.Start(Organizer, Start.AddMinutes(30));

        Assert.Equal(0, meeting.LateMinutes(Row(meeting)));
    }

    [Fact]
    public void Start_RecordsWhoAndWhen_OnlyOnce_FromCheckInOpen_BeforeEnd()
    {
        var early = Assert.Throws<DomainException>(() => Invited().Start(Organizer, Start.AddMinutes(-16)));
        Assert.Equal("Chưa đến giờ: bắt đầu được từ 15 phút trước giờ họp.", early.Message);
        Assert.Throws<DomainException>(() => Invited().Start(Organizer, Start.AddHours(1)));
        var cancelled = Invited();
        cancelled.Cancel("Đổi lịch (giả lập)", Organizer, Now);
        Assert.Throws<DomainException>(() => cancelled.Start(Organizer, Start));

        var meeting = Invited();
        meeting.Start(Organizer, Start.AddMinutes(-15));

        Assert.True(meeting.IsStarted);
        Assert.Equal(Start.AddMinutes(-15), meeting.StartedAtUtc);
        Assert.Equal(Organizer.Name, meeting.StartedByName);
        Assert.Equal("Cuộc họp đã bắt đầu.", Assert.Throws<DomainException>(() => meeting.Start(Organizer, Start)).Message);
    }

    [Fact]
    public void End_NeedsStart_SetsEndToNow_ClosesCheckIn()
    {
        var meeting = Invited();
        var notStarted = Assert.Throws<DomainException>(() => meeting.End(Organizer, Start.AddMinutes(10)));
        Assert.StartsWith("Cuộc họp chưa bắt đầu", notStarted.Message, StringComparison.Ordinal);

        meeting.Start(Organizer, Start);
        meeting.End(Organizer, Start.AddMinutes(40));

        Assert.Equal(Start.AddMinutes(40), meeting.EndsAtUtc);
        Assert.Equal(Start.AddMinutes(40), meeting.EndedAtUtc);
        Assert.Equal(Organizer.Name, meeting.EndedByName);
        Assert.Equal(Start, meeting.StartsAtUtc);
        Assert.False(meeting.IsCheckInOpen(Start.AddMinutes(40)));
        Assert.True(meeting.HasEnded(Start.AddMinutes(40)));
        Assert.Throws<DomainException>(() => meeting.CheckIn(Nurse, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(41)));
        Assert.Throws<DomainException>(() => meeting.End(Organizer, Start.AddMinutes(41)));
        // Sau khi kết thúc: chốt điểm danh được ngay (chủ trì, thư ký, người được mời chưa điểm danh thành vắng).
        Assert.Equal(3, meeting.LockAttendance(Organizer, Start.AddMinutes(41)));
    }

    [Fact]
    public void End_BeforeScheduledStart_StartBecomesStartPressed()
    {
        var meeting = Invited();
        meeting.Start(Organizer, Start.AddMinutes(-10));

        meeting.End(Organizer, Start.AddMinutes(-2));

        Assert.Equal(Start.AddMinutes(-10), meeting.StartsAtUtc);
        Assert.Equal(Start.AddMinutes(-2), meeting.EndsAtUtc);
    }

    [Fact]
    public void Reschedule_NotStarted_PostponesStart_MarksChanged_KeepsReason()
    {
        var meeting = Invited();
        meeting.MarkSeen(Nurse.UserId, Now);
        var at = Start.AddMinutes(5);

        meeting.Reschedule(Start.AddHours(1), Start.AddHours(2), " Chủ trì bận đột xuất (giả lập) ", Organizer, at);

        Assert.Equal(Start.AddHours(1), meeting.StartsAtUtc);
        Assert.Equal(Start.AddHours(2), meeting.EndsAtUtc);
        Assert.Equal("Chủ trì bận đột xuất (giả lập)", meeting.RescheduleNote);
        Assert.Equal(Organizer.Name, meeting.RescheduledByName);
        Assert.Equal(at, meeting.RescheduledAtUtc);
        Assert.Equal(at, meeting.ChangedAtUtc);
        Assert.Equal(Start.AddMinutes(45), meeting.CheckInOpensAtUtc);
    }

    [Fact]
    public void Reschedule_DuringMeeting_ExtendsOrShortensEnd_StartLocked()
    {
        var meeting = Invited();
        meeting.Start(Organizer, Start);

        meeting.Reschedule(Start, Start.AddMinutes(90), "Kéo dài thảo luận (giả lập)", Organizer, Start.AddMinutes(50));
        Assert.Equal(Start.AddMinutes(90), meeting.EndsAtUtc);
        meeting.Reschedule(Start, Start.AddMinutes(70), "Rút ngắn (giả lập)", Organizer, Start.AddMinutes(60));
        Assert.Equal(Start.AddMinutes(70), meeting.EndsAtUtc);

        var startMoved = Assert.Throws<DomainException>(
            () => meeting.Reschedule(Start.AddMinutes(10), Start.AddMinutes(80), "Đổi (giả lập)", Organizer, Start.AddMinutes(60)));
        Assert.Equal("Cuộc họp đã bắt đầu: chỉ đổi được giờ kết thúc.", startMoved.Message);
        var endPast = Assert.Throws<DomainException>(
            () => meeting.Reschedule(Start, Start.AddMinutes(55), "Đổi (giả lập)", Organizer, Start.AddMinutes(60)));
        Assert.StartsWith("Giờ kết thúc đã qua", endPast.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reschedule_Rules()
    {
        var meeting = Invited();
        Assert.Equal(
            "Nhập lý do đổi giờ.",
            Assert.Throws<DomainException>(() => meeting.Reschedule(Start.AddHours(1), Start.AddHours(2), " ", Organizer, Now)).Message);
        Assert.Equal(
            "Giờ họp chưa đổi.",
            Assert.Throws<DomainException>(() => meeting.Reschedule(Start, Start.AddHours(1), "Lý do (giả lập)", Organizer, Now)).Message);
        Assert.Equal(
            "Giờ bắt đầu đã qua.",
            Assert.Throws<DomainException>(() => meeting.Reschedule(Now.AddMinutes(-1), Start, "Lý do (giả lập)", Organizer, Now)).Message);
        Assert.Equal(
            "Giờ kết thúc phải sau giờ bắt đầu.",
            Assert.Throws<DomainException>(() => meeting.Reschedule(Start, Start, "Lý do (giả lập)", Organizer, Now)).Message);
        Assert.StartsWith(
            "Thời gian họp tối đa 12 giờ",
            Assert.Throws<DomainException>(() => meeting.Reschedule(Start, Start.AddHours(13), "Lý do (giả lập)", Organizer, Now)).Message,
            StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => meeting.Reschedule(Start, Start.AddHours(2), "Lý do (giả lập)", Organizer, Start.AddHours(1)));
        Assert.Null(meeting.RescheduleNote);
    }
}
