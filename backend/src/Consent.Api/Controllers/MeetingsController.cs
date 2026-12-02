using Consent.Api.Infrastructure;
using Consent.Application.Meetings;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Phòng họp (quyết định 85): cuộc họp, mời dự họp, trả lời, cử người thay, họp mở, lịch phòng họp; Phòng HCQT quản lý phòng họp, nhóm mời,
/// duyệt đặt phòng. Điểm danh họp (quyết định 85b): mã QR của cuộc họp (màn hình phòng họp, máy chiếu), mã cá nhân, thư ký điểm danh;
/// điện thoại gửi khóa điểm danh trong header <c>X-Attendance-Device</c>. Quyền chi tiết (người tổ chức, chủ trì, thư ký, người được mời,
/// Phòng HCQT, màn hình phòng họp) do nghiệp vụ kiểm tra.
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
}
