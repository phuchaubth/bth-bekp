using Consent.Api.Infrastructure;
using Consent.Application.Meetings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Consent.Api.Controllers;

/// <summary>
/// Phòng họp (quyết định 85): cuộc họp, mời dự họp, trả lời, cử người thay, họp mở, lịch phòng họp; Phòng HCQT quản lý phòng họp, nhóm mời,
/// duyệt đặt phòng. Điểm danh họp (quyết định 85b): mã QR của cuộc họp (màn hình phòng họp, máy chiếu), mã cá nhân, thư ký điểm danh;
/// điện thoại gửi khóa điểm danh trong header <c>X-Attendance-Device</c>. Sau họp (quyết định 85c): chốt, mở lại điểm danh, in, xuất danh
/// sách dự họp, biên bản (ghi, gửi duyệt, duyệt, trả lại, mở lại, in), file đính kèm (tải lên từng phần dưới 1 MB), việc giao sau họp. Quyền
/// chi tiết (người tổ chức, chủ trì, thư ký, người được mời, người nhận việc, Phòng HCQT, màn hình phòng họp) do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/meetings")]
[Produces("application/json")]
public sealed class MeetingsController(MeetingService meetings, MeetingCatalogService catalog) : ControllerBase
{
    // ----- Danh mục -----

    /// <summary>Phòng họp; <c>includeInactive</c> (Phòng HCQT) gồm cả phòng ngưng sử dụng.</summary>
    [HttpGet("rooms")]
    public async Task<IActionResult> Rooms([FromQuery] bool includeInactive, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.ListRoomsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    [HttpPost("rooms")]
    public async Task<IActionResult> CreateRoom(SaveMeetingRoomRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.CreateRoomAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("rooms/{id:guid}")]
    public async Task<IActionResult> UpdateRoom(Guid id, SaveMeetingRoomRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.UpdateRoomAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Lịch phòng họp từ ngày đến ngày (giờ Việt Nam, tối đa 31 ngày).</summary>
    [HttpGet("rooms/schedule")]
    public async Task<IActionResult> Schedule([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ScheduleAsync(from, to, cancellationToken).ConfigureAwait(false));

    /// <summary>Nhóm mời dự họp đặt sẵn; <c>includeInactive</c> (Phòng HCQT) gồm cả nhóm ngưng sử dụng.</summary>
    [HttpGet("groups")]
    public async Task<IActionResult> Groups([FromQuery] bool includeInactive, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.ListGroupsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup(SaveMeetingGroupRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.CreateGroupAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("groups/{id:guid}")]
    public async Task<IActionResult> UpdateGroup(Guid id, SaveMeetingGroupRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.UpdateGroupAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Tìm nhân viên dùng được phòng họp để mời, chọn chủ trì, thư ký, người dự thay (tối đa 50 người).</summary>
    [HttpGet("people")]
    public async Task<IActionResult> People([FromQuery] string? search, [FromQuery] Guid? departmentId, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.SearchPeopleAsync(search, departmentId, cancellationToken).ConfigureAwait(false));

    /// <summary>Vai trò mời được (vai trò có quyền dùng phòng họp) kèm số người.</summary>
    [HttpGet("roles")]
    public async Task<IActionResult> Roles(CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.ListRolesAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Tài khoản màn hình phòng họp và phòng đang gán (Phòng HCQT).</summary>
    [HttpGet("screen-accounts")]
    public async Task<IActionResult> ScreenAccounts(CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.ListScreenAccountsAsync(cancellationToken).ConfigureAwait(false));

    // ----- Cuộc họp -----

    /// <summary>Cuộc họp của tôi từ ngày đến ngày (giờ Việt Nam; bỏ trống là 60 ngày tới, tối đa 400 ngày).</summary>
    [HttpGet("mine")]
    public async Task<IActionResult> Mine([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.MineAsync(from, to, cancellationToken).ConfigureAwait(false));

    /// <summary>Họp mở sắp tới để đăng ký.</summary>
    [HttpGet("open")]
    public async Task<IActionResult> Open(CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.OpenAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Số việc cần chú ý (dải nhắc ở trang Tổng quan, số trên menu).</summary>
    [HttpGet("counts")]
    public async Task<IActionResult> Counts(CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CountsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Đặt phòng chờ Phòng HCQT duyệt.</summary>
    [HttpGet("room-requests")]
    public async Task<IActionResult> RoomRequests(CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.RoomRequestsAsync(cancellationToken).ConfigureAwait(false));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Tạo cuộc họp (họp định kỳ: tạo mọi buổi), đặt phòng, mời.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateMeetingRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateMeetingRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Bắt đầu cuộc họp (thư ký, người tổ chức; quyết định 95): đi trễ tính từ lúc này.</summary>
    [HttpPost("{id:guid}/start")]
    public async Task<IActionResult> Start(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.StartAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Kết thúc cuộc họp (thư ký, người tổ chức; quyết định 95).</summary>
    [HttpPost("{id:guid}/end")]
    public async Task<IActionResult> End(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.EndAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Đổi giờ họp mọi lúc trước khi kết thúc, có lý do (người tổ chức, thư ký; quyết định 95).</summary>
    [HttpPost("{id:guid}/reschedule")]
    public async Task<IActionResult> Reschedule(Guid id, RescheduleMeetingRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.RescheduleAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, MeetingReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Hủy các buổi chưa diễn ra của cuộc họp định kỳ từ một buổi trở đi.</summary>
    [HttpPost("series/{seriesId:guid}/cancel")]
    public async Task<IActionResult> CancelSeries(Guid seriesId, CancelMeetingSeriesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CancelSeriesAsync(seriesId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/invitees")]
    public async Task<IActionResult> Invite(Guid id, MeetingInviteeSelection request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.InviteAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("{id:guid}/invitees/{inviteeId:guid}")]
    public async Task<IActionResult> RemoveInvitee(Guid id, Guid inviteeId, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.RemoveInviteeAsync(id, inviteeId, cancellationToken).ConfigureAwait(false));

    /// <summary>Trả lời lời mời: tham dự, vắng (ghi lý do).</summary>
    [HttpPost("{id:guid}/answer")]
    public async Task<IActionResult> Answer(Guid id, MeetingAnswerRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.AnswerAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề nghị cử người dự thay.</summary>
    [HttpPost("{id:guid}/substitute")]
    public async Task<IActionResult> Substitute(Guid id, MeetingSubstituteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.RequestSubstituteAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chủ trì hoặc thư ký duyệt đề nghị cử người thay.</summary>
    [HttpPost("{id:guid}/invitees/{inviteeId:guid}/substitute-decision")]
    public async Task<IActionResult> DecideSubstitute(
        Guid id, Guid inviteeId, MeetingDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.DecideSubstituteAsync(id, inviteeId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/registration")]
    public async Task<IActionResult> Register(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.RegisterAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpDelete("{id:guid}/registration")]
    public async Task<IActionResult> Unregister(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.UnregisterAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Người có tên đã xem cuộc họp (bỏ dấu có thay đổi).</summary>
    [HttpPost("{id:guid}/seen")]
    public async Task<IActionResult> Seen(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.SeenAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng HCQT duyệt, không duyệt đặt phòng của một cuộc họp.</summary>
    [HttpPost("{id:guid}/room-decision")]
    public async Task<IActionResult> DecideRoom(Guid id, MeetingDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.DecideRoomAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng HCQT duyệt, không duyệt mọi buổi đang chờ của cuộc họp định kỳ.</summary>
    [HttpPost("series/{seriesId:guid}/room-decision")]
    public async Task<IActionResult> DecideSeriesRoom(Guid seriesId, MeetingDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.DecideSeriesRoomAsync(seriesId, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng HCQT thu hồi phòng đã duyệt.</summary>
    [HttpPost("{id:guid}/room-revoke")]
    public async Task<IActionResult> RevokeRoom(Guid id, MeetingReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.RevokeRoomAsync(id, request, cancellationToken).ConfigureAwait(false));

    // ----- Điểm danh họp (quyết định 85b) -----

    /// <summary>Mã cá nhân của tôi (đổi mỗi 30 giây) để thư ký quét.</summary>
    [HttpGet("my-code")]
    public async Task<IActionResult> MyCode(CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.PersonalCodeAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Quét mã điểm danh của cuộc họp bằng điện thoại đã đăng ký.</summary>
    [HttpPost("checkin")]
    public async Task<IActionResult> CheckIn(
        MeetingCheckInRequest request, [FromHeader(Name = AttendancePunchController.DeviceHeader)] string? deviceToken, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CheckInAsync(request, deviceToken, cancellationToken).ConfigureAwait(false));

    /// <summary>Màn hình phòng họp: lịch trong ngày, mã điểm danh của cuộc họp đang mở điểm danh.</summary>
    [HttpGet("screen")]
    public async Task<IActionResult> Screen(CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ScreenAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Mã điểm danh của cuộc họp để mở trên máy chiếu (người tổ chức, thư ký).</summary>
    [HttpGet("{id:guid}/checkin-code")]
    public async Task<IActionResult> CheckInCode(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CheckInCodeAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Thư ký quét mã cá nhân của người dự.</summary>
    [HttpPost("{id:guid}/attendance/scan")]
    public async Task<IActionResult> ScanPersonal(Guid id, MeetingPersonalScanRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ScanPersonalAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Thư ký điểm danh một người trên danh sách.</summary>
    [HttpPut("{id:guid}/invitees/{inviteeId:guid}/attendance")]
    public async Task<IActionResult> MarkAttendance(
        Guid id, Guid inviteeId, MeetingAttendanceRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.MarkAttendanceAsync(id, inviteeId, request, cancellationToken).ConfigureAwait(false));

    // ----- Sau họp (quyết định 85c) -----

    /// <summary>Chốt điểm danh (người tổ chức, thư ký), sau giờ kết thúc: người chưa điểm danh thành vắng.</summary>
    [HttpPost("{id:guid}/attendance/lock")]
    public async Task<IActionResult> LockAttendance(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.LockAttendanceAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Mở lại điểm danh đã chốt (người tổ chức, thư ký, chủ trì), ghi lý do.</summary>
    [HttpPost("{id:guid}/attendance/reopen")]
    public async Task<IActionResult> ReopenAttendance(Guid id, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ReopenAttendanceAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Danh sách dự họp có cột ký tên (PDF).</summary>
    [HttpGet("{id:guid}/attendance/pdf")]
    public async Task<IActionResult> AttendancePdf(Guid id, CancellationToken cancellationToken)
    {
        var result = await meetings.AttendancePdfAsync(id, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Danh sách dự họp (Excel).</summary>
    [HttpGet("{id:guid}/attendance/excel")]
    public async Task<IActionResult> AttendanceExcel(Guid id, CancellationToken cancellationToken)
    {
        var result = await meetings.AttendanceExcelAsync(id, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Lưu bản nháp biên bản (người tổ chức, thư ký).</summary>
    [HttpPut("{id:guid}/minutes")]
    public async Task<IActionResult> SaveMinutes(Guid id, MeetingMinutesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.SaveMinutesAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Gửi biên bản cho chủ trì duyệt; khi đã cấu hình ký số, thư ký gửi kèm serial chứng thư số và mã PIN để ký (quyết định 96).</summary>
    [HttpPost("{id:guid}/minutes/submit")]
    public async Task<IActionResult> SubmitMinutes(
        Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MeetingSignRequest? request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.SubmitMinutesAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chủ trì duyệt biên bản; khi đã cấu hình ký số, gửi kèm serial chứng thư số và mã PIN để ký (quyết định 96).</summary>
    [HttpPost("{id:guid}/minutes/approve")]
    public async Task<IActionResult> ApproveMinutes(
        Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MeetingSignRequest? request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ApproveMinutesAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chủ trì trả lại biên bản (ghi lý do).</summary>
    [HttpPost("{id:guid}/minutes/return")]
    public async Task<IActionResult> ReturnMinutes(Guid id, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ReturnMinutesAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chủ trì mở lại biên bản đã duyệt (ghi lý do).</summary>
    [HttpPost("{id:guid}/minutes/reopen")]
    public async Task<IActionResult> ReopenMinutes(Guid id, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ReopenMinutesAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Biên bản (PDF).</summary>
    [HttpGet("{id:guid}/minutes/pdf")]
    public async Task<IActionResult> MinutesPdf(Guid id, CancellationToken cancellationToken)
    {
        var result = await meetings.MinutesPdfAsync(id, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Bắt đầu tải một file (kèm biên bản hoặc của một việc).</summary>
    [HttpPost("{id:guid}/uploads")]
    public async Task<IActionResult> StartUpload(Guid id, StartMeetingUploadRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.StartUploadAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Gửi một phần của file (Base64, dưới 1 MB).</summary>
    [HttpPut("uploads/{uploadId:guid}/chunks/{index:int}")]
    public async Task<IActionResult> UploadChunk(Guid uploadId, int index, MeetingUploadChunkRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.UploadChunkAsync(uploadId, index, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghép các phần, kiểm tra và lưu file.</summary>
    [HttpPost("uploads/{uploadId:guid}/complete")]
    public async Task<IActionResult> CompleteUpload(Guid uploadId, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CompleteUploadAsync(uploadId, cancellationToken).ConfigureAwait(false));

    /// <summary>Tải file đính kèm.</summary>
    [HttpGet("files/{fileId:guid}")]
    public async Task<IActionResult> DownloadFile(Guid fileId, CancellationToken cancellationToken)
    {
        var result = await meetings.DownloadFileAsync(fileId, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Bỏ file đính kèm.</summary>
    [HttpDelete("files/{fileId:guid}")]
    public async Task<IActionResult> DeleteFile(Guid fileId, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.DeleteFileAsync(fileId, cancellationToken).ConfigureAwait(false));

    /// <summary>Giao việc (người tổ chức, chủ trì, thư ký), mỗi người một việc.</summary>
    [HttpPost("{id:guid}/tasks")]
    public async Task<IActionResult> AssignTasks(Guid id, AssignMeetingTasksRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.AssignTasksAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Việc của tôi (<c>assigned=false</c>) hoặc việc tôi giao, theo dõi (<c>assigned=true</c>).</summary>
    [HttpGet("tasks")]
    public async Task<IActionResult> Tasks([FromQuery] bool assigned, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ListTasksAsync(assigned, cancellationToken).ConfigureAwait(false));

    /// <summary>Một việc kèm lịch sử, file.</summary>
    [HttpGet("tasks/{taskId:guid}")]
    public async Task<IActionResult> GetTask(Guid taskId, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false));

    [HttpPut("tasks/{taskId:guid}")]
    public async Task<IActionResult> UpdateTask(Guid taskId, UpdateMeetingTaskRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.UpdateTaskAsync(taskId, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người nhận đã mở việc.</summary>
    [HttpPost("tasks/{taskId:guid}/seen")]
    public async Task<IActionResult> SeeTask(Guid taskId, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.SeeTaskAsync(taskId, cancellationToken).ConfigureAwait(false));

    [HttpPost("tasks/{taskId:guid}/progress")]
    public async Task<IActionResult> ProgressTask(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ProgressTaskAsync(taskId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("tasks/{taskId:guid}/report")]
    public async Task<IActionResult> ReportTask(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ReportTaskAsync(taskId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("tasks/{taskId:guid}/confirm")]
    public async Task<IActionResult> ConfirmTask(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ConfirmTaskAsync(taskId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("tasks/{taskId:guid}/return")]
    public async Task<IActionResult> ReturnTask(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.ReturnTaskAsync(taskId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("tasks/{taskId:guid}/cancel")]
    public async Task<IActionResult> CancelTask(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await meetings.CancelTaskAsync(taskId, request, cancellationToken).ConfigureAwait(false));
}
