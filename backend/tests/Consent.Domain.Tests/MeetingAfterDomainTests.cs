using Consent.Domain.Common;
using Consent.Domain.Meetings;

namespace Consent.Domain.Tests;

/// <summary>
/// Sau họp (quyết định 85c): chốt, mở lại điểm danh; biên bản (thư ký ghi, chủ trì duyệt, trả lại, mở lại); việc giao có hạn (tiến độ, báo
/// xong, xác nhận, trả lại, hủy, nhắc sắp hạn, quá hạn); file đính kèm tải theo từng phần, kiểm tra loại file. Dữ liệu giả lập.
/// </summary>
public sealed class MeetingAfterDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 7, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly MeetingActor Organizer = new(Guid.NewGuid(), "Thư ký khoa (giả lập)");
    private static readonly MeetingActor ChairActor = new(Guid.NewGuid(), "Trưởng khoa (giả lập)");
    private static readonly MeetingPerson Chair = new(ChairActor.UserId, ChairActor.Name, Ward);
    private static readonly MeetingPerson Secretary = new(Organizer.UserId, Organizer.Name, Ward);
    private static readonly MeetingPerson NurseA = new(Guid.NewGuid(), "Điều dưỡng A (giả lập)", Ward);
    private static readonly MeetingPerson NurseB = new(Guid.NewGuid(), "Điều dưỡng B (giả lập)", Ward);
    private static readonly MeetingPerson NurseC = new(Guid.NewGuid(), "Điều dưỡng C (giả lập)", Ward);
    private static readonly MeetingActor NurseActor = new(NurseA.UserId, NurseA.Name);

    private static Meeting Invited()
    {
        var details = new MeetingDetails(
            "Giao ban khoa (giả lập)", null, MeetingKind.Invited, false, null, Start, End, Guid.NewGuid(), null, Meeting.DefaultLateAfterMinutes);
        var meeting = Meeting.Create(details, Organizer, Ward, Chair, Secretary, null, null, Now);
        meeting.Invite(
            [
                new MeetingInviteDraft(NurseA, MeetingInviteSource.Individual, null),
                new MeetingInviteDraft(NurseB, MeetingInviteSource.Individual, null),
                new MeetingInviteDraft(NurseC, MeetingInviteSource.Individual, null),
            ],
            Now);
        return meeting;
    }

    private static MeetingInvitee Row(Meeting meeting, MeetingPerson person) => meeting.InviteeOf(person.UserId)!;

    // ----- Chốt điểm danh -----

    [Fact]
    public void LockAttendance_BeforeEnd_Throws()
    {
        var meeting = Invited();

        var error = Assert.Throws<DomainException>(() => meeting.LockAttendance(Organizer, End.AddSeconds(-1)));

        Assert.Equal("Cuộc họp chưa kết thúc: chốt điểm danh sau giờ kết thúc.", error.Message);
        Assert.False(meeting.IsAttendanceLocked);
    }

    [Fact]
    public void LockAttendance_Cancelled_Throws()
    {
        var meeting = Invited();
        meeting.Cancel("Trùng lịch (giả lập)", Organizer, Now);

        var error = Assert.Throws<DomainException>(() => meeting.LockAttendance(Organizer, End.AddHours(1)));

        Assert.Equal("Cuộc họp đã hủy, không chốt điểm danh được.", error.Message);
    }

    [Fact]
    public void LockAttendance_AtEnd_MarksNotCheckedAbsent_KeepsPresent_NotesDeclined()
    {
        var meeting = Invited();
        meeting.Respond(NurseB.UserId, MeetingResponse.Declined, "Trực cấp cứu (giả lập)", Now);
        meeting.CheckIn(NurseA, MeetingCheckInMethod.RoomCode, null, Start.AddMinutes(-5));

        var absent = meeting.LockAttendance(Organizer, End);

        Assert.Equal(4, absent); // chủ trì, thư ký, B, C chưa điểm danh
        Assert.True(meeting.IsAttendanceLocked);
        Assert.Equal(End, meeting.AttendanceLockedAtUtc);
        Assert.Equal(Organizer.Name, meeting.AttendanceLockedByName);
        Assert.Equal(MeetingAttendance.Present, Row(meeting, NurseA).Attendance);
        Assert.Equal(MeetingAttendance.Absent, Row(meeting, NurseB).Attendance);
        Assert.Equal("Đã báo vắng: Trực cấp cứu (giả lập)", Row(meeting, NurseB).AttendanceNote);
        Assert.Equal(MeetingAttendance.Absent, Row(meeting, NurseC).Attendance);
        Assert.Equal(Meeting.NotCheckedNote, Row(meeting, NurseC).AttendanceNote);
        Assert.Equal(Organizer.Name, Row(meeting, NurseC).AttendanceByName);
        Assert.Equal(End, meeting.UpdatedAtUtc);
    }

    [Fact]
    public void LockAttendance_Twice_Throws_AndBlocksMarking_UntilReopenedWithReason()
    {
        var meeting = Invited();
        meeting.LockAttendance(Organizer, End);
        var nurseC = Row(meeting, NurseC);

        Assert.Equal("Điểm danh đã chốt.", Assert.Throws<DomainException>(() => meeting.LockAttendance(Organizer, End.AddMinutes(1))).Message);
        var blocked = Assert.Throws<DomainException>(
            () => meeting.MarkAttendance(nurseC.Id, MeetingAttendance.Present, Start.AddMinutes(5), null, Organizer, End.AddMinutes(2)));
        Assert.StartsWith("Điểm danh đã chốt: ", blocked.Message, StringComparison.Ordinal);

        var noReason = Assert.Throws<DomainException>(() => meeting.ReopenAttendance("  ", ChairActor, End.AddMinutes(3)));
        Assert.Equal("Nhập lý do mở lại điểm danh.", noReason.Message);
        Assert.True(meeting.IsAttendanceLocked);

        meeting.ReopenAttendance("Ghi sót người có mặt (giả lập)", ChairActor, End.AddMinutes(4));

        Assert.False(meeting.IsAttendanceLocked);
        Assert.Null(meeting.AttendanceLockedByName);
        Assert.Equal("Ghi sót người có mặt (giả lập)", meeting.AttendanceReopenNote);
        Assert.Equal(ChairActor.Name, meeting.AttendanceReopenedByName);
        Assert.Equal(End.AddMinutes(4), meeting.AttendanceReopenedAtUtc);

        meeting.MarkAttendance(nurseC.Id, MeetingAttendance.Present, Start.AddMinutes(5), null, Organizer, End.AddMinutes(5));
        Assert.Equal(MeetingAttendance.Present, nurseC.Attendance);

        // Chốt lại: người đã có mặt giữ nguyên, không ai bị đánh vắng thêm.
        Assert.Equal(0, meeting.LockAttendance(Organizer, End.AddMinutes(6)));
        Assert.Equal(MeetingAttendance.Present, nurseC.Attendance);
    }

    [Fact]
    public void ReopenAttendance_NotLocked_Throws()
    {
        var meeting = Invited();

        var error = Assert.Throws<DomainException>(() => meeting.ReopenAttendance("Lý do (giả lập)", ChairActor, End));

        Assert.Equal("Điểm danh chưa chốt.", error.Message);
    }

    [Fact]
    public void EnsureStarted_BeforeStartOrCancelled_Throws()
    {
        var meeting = Invited();

        var early = Assert.Throws<DomainException>(() => meeting.EnsureStarted(Start.AddSeconds(-1), "ghi biên bản"));
        Assert.Equal("Chưa đến giờ họp: ghi biên bản từ giờ bắt đầu cuộc họp.", early.Message);
        meeting.EnsureStarted(Start, "ghi biên bản");

        meeting.Cancel("Trùng lịch (giả lập)", Organizer, Start);
        var cancelled = Assert.Throws<DomainException>(() => meeting.EnsureStarted(End, "giao việc"));
        Assert.Equal("Cuộc họp đã hủy, không giao việc được.", cancelled.Message);
    }

    // ----- Biên bản -----

    [Fact]
    public void Minutes_Submit_RequiresBodyAndConclusion()
    {
        var minutes = MeetingMinutes.Start(Guid.NewGuid(), Organizer, Start);
        Assert.Equal(MeetingMinutesStatus.Draft, minutes.Status);

        Assert.Equal(
            "Nhập nội dung cuộc họp trước khi gửi chủ trì duyệt.",
            Assert.Throws<DomainException>(() => minutes.Submit(Organizer, End)).Message);
        minutes.Save("  Nội dung (giả lập)  ", " ", Organizer, End);
        Assert.Equal("Nội dung (giả lập)", minutes.Body);
        Assert.Null(minutes.Conclusion);
        Assert.Equal(
            "Nhập kết luận trước khi gửi chủ trì duyệt.",
            Assert.Throws<DomainException>(() => minutes.Submit(Organizer, End)).Message);
        Assert.Equal(MeetingMinutesStatus.Draft, minutes.Status);
    }

    [Fact]
    public void Minutes_SubmitReturnApproveReopen_Flow()
    {
        var minutes = MeetingMinutes.Start(Guid.NewGuid(), Organizer, Start);
        minutes.Save("Nội dung (giả lập)\nDòng 2", "Kết luận (giả lập)", Organizer, End);

        minutes.Submit(Organizer, End.AddMinutes(1));
        Assert.Equal(MeetingMinutesStatus.Submitted, minutes.Status);
        Assert.Equal(Organizer.Name, minutes.SubmittedByName);
        Assert.Equal(End.AddMinutes(1), minutes.SubmittedAtUtc);
        Assert.Equal(
            "Biên bản đang chờ chủ trì duyệt, không sửa được.",
            Assert.Throws<DomainException>(() => minutes.Save("Sửa (giả lập)", "Kết luận", Organizer, End.AddMinutes(2))).Message);
        Assert.Equal("Nhập lý do trả lại.", Assert.Throws<DomainException>(() => minutes.Return(null, ChairActor, End)).Message);

        minutes.Return("Thiếu ý kiến (giả lập)", ChairActor, End.AddMinutes(3));
        Assert.Equal(MeetingMinutesStatus.Draft, minutes.Status);
        Assert.Equal("Thiếu ý kiến (giả lập)", minutes.ReturnNote);
        Assert.Equal(ChairActor.Name, minutes.ReturnedByName);
        Assert.Equal("Biên bản chưa được gửi duyệt.", Assert.Throws<DomainException>(() => minutes.Approve(ChairActor, End)).Message);

        minutes.Save("Nội dung bổ sung (giả lập)", "Kết luận (giả lập)", Organizer, End.AddMinutes(4));
        minutes.Submit(Organizer, End.AddMinutes(5));
        minutes.Approve(ChairActor, End.AddMinutes(6));
        Assert.True(minutes.IsApproved);
        Assert.Equal(ChairActor.Name, minutes.ApprovedByName);
        Assert.Equal(End.AddMinutes(6), minutes.ApprovedAtUtc);
        Assert.Equal(
            "Biên bản đã duyệt, không đính kèm file được: chủ trì mở lại biên bản để sửa.",
            Assert.Throws<DomainException>(() => minutes.EnsureDraft("đính kèm file")).Message);
        Assert.Equal("Biên bản chưa được gửi duyệt.", Assert.Throws<DomainException>(() => minutes.Return("x", ChairActor, End)).Message);

        Assert.Equal("Nhập lý do mở lại biên bản.", Assert.Throws<DomainException>(() => minutes.Reopen("", ChairActor, End)).Message);
        minutes.Reopen("Sửa tên người dự (giả lập)", ChairActor, End.AddMinutes(7));
        Assert.Equal(MeetingMinutesStatus.Draft, minutes.Status);
        Assert.False(minutes.IsApproved);
        Assert.Null(minutes.ApprovedByName);
        Assert.Null(minutes.ApprovedAtUtc);
        Assert.Equal("Sửa tên người dự (giả lập)", minutes.ReturnNote);
        Assert.Equal("Biên bản chưa được duyệt.", Assert.Throws<DomainException>(() => minutes.Reopen("x", ChairActor, End)).Message);
    }

    [Fact]
    public void Minutes_Save_TooLong_Throws()
    {
        var minutes = MeetingMinutes.Start(Guid.NewGuid(), Organizer, Start);

        var error = Assert.Throws<DomainException>(
            () => minutes.Save(new string('a', MeetingMinutes.BodyMaxLength + 1), null, Organizer, End));

        Assert.StartsWith("Nội dung cuộc họp", error.Message, StringComparison.Ordinal);
        minutes.Save(new string('a', MeetingMinutes.BodyMaxLength), new string('b', MeetingMinutes.ConclusionMaxLength), Organizer, End);
    }

    // ----- Việc giao -----

    private static MeetingTask Assigned(DateOnly due) =>
        MeetingTask.Assign(Guid.NewGuid(), "Rà soát quy trình (giả lập)", null, NurseA, due, Organizer, Today, End);

    [Fact]
    public void Task_Assign_ValidatesDueDateTitleAssignee()
    {
        Assert.Equal(
            "Hạn hoàn thành không được trước hôm nay.",
            Assert.Throws<DomainException>(() => Assigned(Today.AddDays(-1))).Message);
        Assert.Equal(
            "Hạn hoàn thành tối đa 2 năm.",
            Assert.Throws<DomainException>(() => Assigned(Today.AddDays(MeetingTask.MaxDueDays + 1))).Message);
        Assert.Equal(Today.AddDays(MeetingTask.MaxDueDays), Assigned(Today.AddDays(MeetingTask.MaxDueDays)).DueDate);
        Assert.Equal(
            "Nhập nội dung công việc.",
            Assert.Throws<DomainException>(
                () => MeetingTask.Assign(Guid.NewGuid(), " ", null, NurseA, Today, Organizer, Today, End)).Message);
        Assert.Equal(
            "Chọn người thực hiện.",
            Assert.Throws<DomainException>(
                () => MeetingTask.Assign(Guid.NewGuid(), "Việc", null, NurseA with { UserId = Guid.Empty }, Today, Organizer, Today, End)).Message);
    }

    [Fact]
    public void Task_Assign_IsUnseenUntilSeen_RecordsAssigner()
    {
        var task = Assigned(Today.AddDays(5));

        Assert.Equal(MeetingTaskStatus.Assigned, task.Status);
        Assert.Equal(NurseA.UserId, task.AssigneeUserId);
        Assert.Equal(NurseA.Name, task.AssigneeName);
        Assert.Equal(Ward, task.AssigneeDepartmentId);
        Assert.Equal(Organizer.UserId, task.AssignedByUserId);
        Assert.Equal(Organizer.Name, task.AssignedByName);
        Assert.True(task.IsUnseen);
        Assert.Equal(MeetingTaskEventKind.Assigned, Assert.Single(task.Events).Kind);

        task.See(End.AddMinutes(1));
        task.See(End.AddMinutes(2));

        Assert.False(task.IsUnseen);
        Assert.Equal(End.AddMinutes(1), task.SeenAtUtc);
    }

    [Theory]
    [InlineData(-1, true, false)]
    [InlineData(0, false, true)]
    [InlineData(2, false, true)]
    [InlineData(3, false, false)]
    public void Task_OverdueAndDueSoon_ByDays(int dueInDays, bool overdue, bool dueSoon)
    {
        var task = Assigned(Today);
        var today = Today.AddDays(-dueInDays);

        Assert.Equal(overdue, task.IsOverdue(today));
        Assert.Equal(dueSoon, task.IsDueSoon(today));
    }

    [Fact]
    public void Task_ReportedOrClosed_IsNeitherOverdueNorDueSoon()
    {
        var task = Assigned(Today);
        task.Report("Đã xong (giả lập)", NurseActor, End);

        Assert.False(task.IsOverdue(Today.AddDays(5)));
        Assert.False(task.IsDueSoon(Today));
    }

    [Fact]
    public void Task_ProgressReportReturnConfirm_Flow()
    {
        var task = Assigned(Today.AddDays(3));

        Assert.Equal("Nhập tiến độ.", Assert.Throws<DomainException>(() => task.Progress(null, NurseActor, End)).Message);
        task.Progress("Đã rà 5/10 quy trình (giả lập)", NurseActor, End.AddMinutes(1));
        Assert.Equal(MeetingTaskStatus.InProgress, task.Status);
        Assert.Equal("Đã rà 5/10 quy trình (giả lập)", task.LastNote);
        Assert.False(task.IsUnseen);

        Assert.Equal(
            "Chỉ trả lại được việc người nhận đã báo xong.",
            Assert.Throws<DomainException>(() => task.Return("x", Organizer, End)).Message);
        Assert.Equal("Nhập kết quả thực hiện.", Assert.Throws<DomainException>(() => task.Report(" ", NurseActor, End)).Message);
        task.Report("Đã rà xong (giả lập)", NurseActor, End.AddMinutes(2));
        Assert.Equal(MeetingTaskStatus.Reported, task.Status);
        Assert.Equal(End.AddMinutes(2), task.ReportedAtUtc);
        Assert.Equal(
            "Việc đã báo xong, đang chờ xác nhận.",
            Assert.Throws<DomainException>(() => task.Progress("x", NurseActor, End)).Message);
        Assert.Equal(
            "Việc đã báo xong, đang chờ xác nhận.",
            Assert.Throws<DomainException>(() => task.Report("x", NurseActor, End)).Message);

        Assert.Equal("Nhập lý do trả lại.", Assert.Throws<DomainException>(() => task.Return("", Organizer, End)).Message);
        task.Return("Thiếu biên bản kiểm tra (giả lập)", Organizer, End.AddMinutes(3));
        Assert.Equal(MeetingTaskStatus.InProgress, task.Status);
        Assert.Null(task.ReportedAtUtc);

        task.Report("Đã bổ sung (giả lập)", NurseActor, End.AddMinutes(4));
        task.Confirm(null, Organizer, End.AddMinutes(5));
        Assert.Equal(MeetingTaskStatus.Done, task.Status);
        Assert.Equal(Organizer.Name, task.ConfirmedByName);
        Assert.Equal(End.AddMinutes(5), task.CompletedAtUtc);
        Assert.True(task.IsClosed);
        Assert.Equal(
            [
                MeetingTaskEventKind.Assigned, MeetingTaskEventKind.Progress, MeetingTaskEventKind.Reported, MeetingTaskEventKind.Returned,
                MeetingTaskEventKind.Reported, MeetingTaskEventKind.Confirmed,
            ],
            task.Events.Select(e => e.Kind).ToArray());
        Assert.Equal("Thiếu biên bản kiểm tra (giả lập)", task.Events[3].Note);
        Assert.Equal(Organizer.Name, task.Events[3].ByName);

        Assert.Equal(
            "Việc đã hoàn thành, không xác nhận được.",
            Assert.Throws<DomainException>(() => task.Confirm(null, Organizer, End)).Message);
        Assert.Equal(
            "Việc đã xong hoặc đã hủy, không ghi tiến độ được.",
            Assert.Throws<DomainException>(() => task.Progress("x", NurseActor, End)).Message);
        Assert.Equal(
            "Việc đã hoàn thành, không hủy được.",
            Assert.Throws<DomainException>(() => task.Cancel("x", Organizer, End)).Message);
    }

    [Fact]
    public void Task_Confirm_WithoutReport_AllowedForLead()
    {
        var task = Assigned(Today.AddDays(3));

        task.Confirm("Đã làm tại buổi họp (giả lập)", Organizer, End);

        Assert.Equal(MeetingTaskStatus.Done, task.Status);
        Assert.Equal("Đã làm tại buổi họp (giả lập)", task.Events[^1].Note);
    }

    [Fact]
    public void Task_Cancel_RequiresReason_ThenClosed()
    {
        var task = Assigned(Today.AddDays(3));

        Assert.Equal("Nhập lý do hủy việc.", Assert.Throws<DomainException>(() => task.Cancel(null, Organizer, End)).Message);
        task.Cancel("Không còn cần (giả lập)", Organizer, End.AddMinutes(1));

        Assert.Equal(MeetingTaskStatus.Cancelled, task.Status);
        Assert.True(task.IsClosed);
        Assert.False(task.IsOverdue(Today.AddDays(10)));
        Assert.Equal(
            "Việc đã hủy, không sửa được.",
            Assert.Throws<DomainException>(() => task.Edit("Việc", null, Today.AddDays(5), Organizer, Today, End)).Message);
        Assert.Equal("Việc đã hủy, không đính kèm file được.", Assert.Throws<DomainException>(() => task.EnsureNotClosed("đính kèm file")).Message);
    }

    [Fact]
    public void Task_Edit_NewDueDate_RecordsChange_AndChecksToday_SameDueDate_Allowed()
    {
        var task = Assigned(Today);

        // Quá hạn: sửa nội dung, giữ hạn cũ vẫn được.
        task.Edit("Rà soát quy trình mới (giả lập)", "Chi tiết (giả lập)", Today, Organizer, Today.AddDays(3), End.AddDays(3));
        Assert.Equal("Rà soát quy trình mới (giả lập)", task.Title);
        Assert.Equal("Chi tiết (giả lập)", task.Detail);
        Assert.Null(task.Events[^1].Note);

        Assert.Equal(
            "Hạn hoàn thành không được trước hôm nay.",
            Assert.Throws<DomainException>(() => task.Edit("Việc", null, Today.AddDays(1), Organizer, Today.AddDays(3), End)).Message);

        task.Edit("Việc", null, Today.AddDays(10), Organizer, Today.AddDays(3), End.AddDays(3));
        Assert.Equal(Today.AddDays(10), task.DueDate);
        Assert.Null(task.Detail);
        Assert.Equal(MeetingTaskEventKind.Edited, task.Events[^1].Kind);
        Assert.Equal("Đổi hạn từ 07/12/2026 sang 17/12/2026", task.Events[^1].Note);
    }

    // ----- File đính kèm -----

    [Theory]
    [InlineData(null, "Chọn file.")]
    [InlineData("   ", "Chọn file.")]
    [InlineData("..\\bien-ban.pdf", "Tên file có ký tự không hợp lệ.")]
    [InlineData("a/b.pdf", "Tên file có ký tự không hợp lệ.")]
    [InlineData("chay.exe", "Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.")]
    [InlineData("khong-duoi", "Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.")]
    [InlineData(".pdf", "Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.")]
    [InlineData("bien-ban.pdf.", "Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.")]
    public void FileTypes_CheckName_Rejects(string? name, string message)
    {
        Assert.Equal(message, Assert.Throws<DomainException>(() => MeetingFileTypes.CheckName(name)).Message);
    }

    [Theory]
    [InlineData(" Biên bản họp.PDF ", "Biên bản họp.PDF", "application/pdf")]
    [InlineData("to-trinh.docx", "to-trinh.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("so-lieu.xls", "so-lieu.xls", "application/vnd.ms-excel")]
    [InlineData("anh.jpeg", "anh.jpeg", "image/jpeg")]
    [InlineData("so-do.png", "so-do.png", "image/png")]
    [InlineData("trinh-chieu.pptx", "trinh-chieu.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    public void FileTypes_CheckName_TrimsAndKnowsContentType(string name, string expected, string contentType)
    {
        Assert.Equal(expected, MeetingFileTypes.CheckName(name));
        Assert.Equal(contentType, MeetingFileTypes.ContentTypeOf(expected));
    }

    [Fact]
    public void FileTypes_Matches_ChecksSignatureForExtension()
    {
        byte[] pdf = [.. "%PDF-1.7\n"u8];
        byte[] zip = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00];
        byte[] ole = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00];
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
        byte[] exe = [0x4D, 0x5A, 0x90, 0x00];

        Assert.True(MeetingFileTypes.Matches("a.pdf", pdf));
        Assert.True(MeetingFileTypes.Matches("a.DOCX", zip));
        Assert.True(MeetingFileTypes.Matches("a.xlsx", zip));
        Assert.True(MeetingFileTypes.Matches("a.doc", ole));
        Assert.True(MeetingFileTypes.Matches("a.png", png));
        Assert.True(MeetingFileTypes.Matches("a.jpg", jpeg));
        Assert.False(MeetingFileTypes.Matches("a.pdf", exe));
        Assert.False(MeetingFileTypes.Matches("a.pdf", png));
        Assert.False(MeetingFileTypes.Matches("a.docx", ole));
        Assert.False(MeetingFileTypes.Matches("a.png", pdf[..2]));
        Assert.False(MeetingFileTypes.Matches("a.exe", exe));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(MeetingUpload.ChunkBytes, 1)]
    [InlineData(MeetingUpload.ChunkBytes + 1, 2)]
    [InlineData(MeetingFileTypes.MaxBytes, 14)]
    public void Upload_Start_SplitsIntoChunks(long size, int chunks)
    {
        var upload = MeetingUpload.Start(Guid.NewGuid(), null, "bien-ban.pdf", size, NurseA.UserId, End);

        Assert.Equal(chunks, upload.ChunkCount);
        Assert.Equal((int)(size - ((long)MeetingUpload.ChunkBytes * (chunks - 1))), upload.ExpectedChunkBytes(chunks - 1));
        if (chunks > 1)
        {
            Assert.Equal(MeetingUpload.ChunkBytes, upload.ExpectedChunkBytes(0));
        }
    }

    [Fact]
    public void Upload_Start_RejectsEmptyTooLargeOrBadName()
    {
        Assert.Equal(
            "File rỗng.",
            Assert.Throws<DomainException>(() => MeetingUpload.Start(Guid.NewGuid(), null, "a.pdf", 0, NurseA.UserId, End)).Message);
        Assert.Equal(
            "File tối đa 10 MB.",
            Assert.Throws<DomainException>(
                () => MeetingUpload.Start(Guid.NewGuid(), null, "a.pdf", MeetingFileTypes.MaxBytes + 1, NurseA.UserId, End)).Message);
        Assert.Equal(
            "Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.",
            Assert.Throws<DomainException>(() => MeetingUpload.Start(Guid.NewGuid(), null, "a.bat", 10, NurseA.UserId, End)).Message);
    }

    [Fact]
    public void Upload_Chunk_ChecksIndexAndLength_ExpiresAfterOneDay()
    {
        var upload = MeetingUpload.Start(Guid.NewGuid(), Guid.NewGuid(), "bao-cao.docx", MeetingUpload.ChunkBytes + 10, NurseA.UserId, End);

        Assert.Equal("Phần file không hợp lệ.", Assert.Throws<DomainException>(() => upload.ExpectedChunkBytes(-1)).Message);
        Assert.Equal("Phần file không hợp lệ.", Assert.Throws<DomainException>(() => upload.ExpectedChunkBytes(2)).Message);
        Assert.Equal(
            "Phần file không đúng kích thước: tải lại file.",
            Assert.Throws<DomainException>(() => MeetingUploadChunk.Create(upload, 1, new byte[9])).Message);
        Assert.Equal(
            "Phần file không đúng kích thước: tải lại file.",
            Assert.Throws<DomainException>(() => MeetingUploadChunk.Create(upload, 0, new byte[10])).Message);

        var chunk = MeetingUploadChunk.Create(upload, 1, new byte[10]);
        Assert.Equal(upload.Id, chunk.UploadId);
        Assert.Equal(1, chunk.Index);

        Assert.False(upload.IsExpired(End.Add(MeetingUpload.Lifetime)));
        Assert.True(upload.IsExpired(End.Add(MeetingUpload.Lifetime).AddSeconds(1)));
    }

    [Fact]
    public void File_Create_KeepsNameTypeSizeAndUploader()
    {
        var meetingId = Guid.NewGuid();
        var file = MeetingFile.Create(meetingId, null, "  Tờ trình.pdf ", 1234, "2026/12/abc.pdf.enc", Organizer, End);

        Assert.Equal(meetingId, file.MeetingId);
        Assert.Null(file.TaskId);
        Assert.Equal("Tờ trình.pdf", file.FileName);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal(1234, file.SizeBytes);
        Assert.Equal(Organizer.UserId, file.UploadedByUserId);
        Assert.Equal(Organizer.Name, file.UploadedByName);
        Assert.Equal(End, file.UploadedAtUtc);
        Assert.Throws<ArgumentException>(() => MeetingFile.Create(meetingId, null, "a.pdf", 1, " ", Organizer, End));
    }

    [Fact]
    public void DigitalSignatures_AreRecordedPerStep_AndClearedWhenReturnedOrReopened()
    {
        var minutes = MeetingMinutes.Start(Guid.NewGuid(), Organizer, Start);
        minutes.Save("Nội dung (giả lập)", "Kết luận (giả lập)", Organizer, End);
        Assert.Throws<DomainException>(() => minutes.MarkSecretarySigned(Organizer, End));

        minutes.Submit(Organizer, End);
        minutes.MarkSecretarySigned(Organizer, End.AddMinutes(1));
        Assert.Throws<DomainException>(() => minutes.MarkChairSigned(ChairActor, End));
        Assert.Equal((Organizer.Name, End.AddMinutes(1)), (minutes.SecretarySignedByName, minutes.SecretarySignedAtUtc!.Value));
        Assert.False(minutes.IsDigitallySigned);

        // Chủ trì trả lại: chữ ký của thư ký không còn giá trị (nội dung sẽ sửa).
        minutes.Return("Bổ sung (giả lập)", ChairActor, End.AddMinutes(2));
        Assert.Null(minutes.SecretarySignedByName);
        Assert.Null(minutes.SecretarySignedAtUtc);

        minutes.Submit(Organizer, End.AddMinutes(3));
        minutes.MarkSecretarySigned(Organizer, End.AddMinutes(3));
        minutes.Approve(ChairActor, End.AddMinutes(4));
        Assert.False(minutes.IsDigitallySigned);
        minutes.MarkChairSigned(ChairActor, End.AddMinutes(4));
        Assert.True(minutes.IsDigitallySigned);
        Assert.Equal((ChairActor.Name, End.AddMinutes(4)), (minutes.ChairSignedByName, minutes.ChairSignedAtUtc!.Value));

        // Mở lại biên bản đã duyệt: bỏ cả hai chữ ký.
        minutes.Reopen("Sửa tên (giả lập)", ChairActor, End.AddMinutes(5));
        Assert.False(minutes.IsDigitallySigned);
        Assert.Equal((null, null, null, null), (minutes.SecretarySignedByName, minutes.SecretarySignedAtUtc, minutes.ChairSignedByName, minutes.ChairSignedAtUtc));
    }

    [Fact]
    public void SignedFile_AcceptsOnlyPdf_KeepsTheChairBox_AndRestartsWithANewBox()
    {
        var pdf = "%PDF-1.4 thu ky da ky"u8.ToArray();
        var box = new SignatureBox(2, 330, 120, 170, 50);

        var file = MeetingMinutesSignedFile.Create(Guid.NewGuid(), pdf, box, End);

        Assert.Equal(pdf, file.Content);
        Assert.Equal(box, file.ChairBox);
        Assert.Throws<DomainException>(() => file.Replace("<html>"u8.ToArray(), End));
        Assert.Throws<DomainException>(() => file.Replace([], End));
        Assert.Throws<DomainException>(() => MeetingMinutesSignedFile.Create(Guid.NewGuid(), "MZ"u8.ToArray(), box, End));
        Assert.Throws<DomainException>(() => file.Replace(new byte[MeetingMinutesSignedFile.MaxBytes + 1], End));

        var both = "%PDF-1.4 thu ky va chu tri da ky"u8.ToArray();
        file.Replace(both, End.AddMinutes(1));
        Assert.Equal(both, file.Content);
        Assert.Equal(box, file.ChairBox);
        Assert.Equal(End.AddMinutes(1), file.UpdatedAtUtc);

        var moved = new SignatureBox(3, 331, 500, 170, 50);
        file.Restart(pdf, moved, End.AddMinutes(2));
        Assert.Equal(moved, file.ChairBox);
        Assert.Equal(pdf, file.Content);
    }
}
