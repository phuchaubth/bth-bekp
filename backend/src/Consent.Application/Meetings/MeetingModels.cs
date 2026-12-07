using Consent.Domain.Meetings;

namespace Consent.Application.Meetings;

/// <summary>Kho phòng họp, nhóm mời và cuộc họp (quyết định 85).</summary>
public interface IMeetingRepository
{
    void Add(MeetingRoom room);

    void Add(MeetingGroup group);

    void Add(Meeting meeting);

    /// <summary>Phòng họp xếp theo tên.</summary>
    Task<IReadOnlyList<MeetingRoom>> ListRoomsAsync(bool includeInactive, CancellationToken cancellationToken);

    /// <summary>Phòng họp (theo dõi thay đổi để lưu).</summary>
    Task<MeetingRoom?> GetRoomAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> RoomNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Nhóm mời kèm thành viên, xếp theo tên.</summary>
    Task<IReadOnlyList<MeetingGroup>> ListGroupsAsync(bool includeInactive, CancellationToken cancellationToken);

    /// <summary>Nhóm mời kèm thành viên (theo dõi thay đổi để lưu).</summary>
    Task<MeetingGroup?> GetGroupAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> GroupNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Cuộc họp kèm danh sách người có tên (theo dõi thay đổi để lưu).</summary>
    Task<Meeting?> GetMeetingAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Các buổi của một cuộc họp định kỳ, kèm danh sách (theo dõi thay đổi để lưu), xếp theo giờ bắt đầu.</summary>
    Task<IReadOnlyList<Meeting>> ListSeriesAsync(Guid seriesId, CancellationToken cancellationToken);

    /// <summary>Cuộc họp đang giữ phòng (chờ duyệt, đã duyệt, chưa hủy) có giờ chồng lên khoảng, trừ các cuộc họp <paramref name="exceptIds"/>.</summary>
    Task<IReadOnlyList<Meeting>> FindRoomConflictsAsync(
        Guid roomId, DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc, IReadOnlyCollection<Guid> exceptIds, CancellationToken cancellationToken);

    /// <summary>Lịch phòng họp: cuộc họp đang giữ phòng có giờ chồng lên khoảng (không kèm danh sách người).</summary>
    Task<IReadOnlyList<Meeting>> ListRoomScheduleAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Trong các cuộc họp <paramref name="meetingIds"/>, những cuộc họp người dùng có tên (tổ chức, chủ trì, thư ký, được mời).</summary>
    Task<IReadOnlySet<Guid>> ParticipatingAsync(Guid userId, IReadOnlyCollection<Guid> meetingIds, CancellationToken cancellationToken);

    /// <summary>
    /// Cuộc họp người dùng tổ chức, chủ trì, làm thư ký hoặc có tên trong danh sách, có giờ chồng lên khoảng, kèm danh sách người (không
    /// theo dõi thay đổi).
    /// </summary>
    Task<IReadOnlyList<Meeting>> ListForUserAsync(Guid userId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Họp mở chưa hủy, chưa kết thúc, bắt đầu trước <paramref name="toUtc"/>, kèm danh sách người.</summary>
    Task<IReadOnlyList<Meeting>> ListOpenAsync(DateTimeOffset nowUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Đặt phòng đang chờ Phòng HCQT duyệt của cuộc họp chưa hủy, chưa kết thúc, kèm danh sách người.</summary>
    Task<IReadOnlyList<Meeting>> ListPendingRoomsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Nhân viên dùng được phòng họp (tài khoản đang sử dụng, có vai trò mang quyền <c>meetings.use</c>) theo điều kiện, xếp theo họ tên.
    /// </summary>
    Task<IReadOnlyList<MeetingPersonDto>> ListPeopleAsync(MeetingPeopleFilter filter, CancellationToken cancellationToken);

    /// <summary>Vai trò mang quyền <c>meetings.use</c> (mời theo vai trò), xếp theo tên.</summary>
    Task<IReadOnlyList<MeetingRoleDto>> ListRolesAsync(CancellationToken cancellationToken);

    /// <summary>Phòng họp được gán cho tài khoản màn hình phòng họp (quyết định 85b).</summary>
    Task<MeetingRoom?> GetRoomByScreenAsync(Guid screenUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Tài khoản màn hình phòng họp (đang sử dụng, có vai trò mang quyền <c>meetings.screen</c>, trừ vai trò Quản trị hệ thống) kèm phòng
    /// đang gán, xếp theo họ tên.
    /// </summary>
    Task<IReadOnlyList<MeetingScreenAccountDto>> ListScreenAccountsAsync(CancellationToken cancellationToken);

    // ----- Sau họp (quyết định 85c) -----

    void Add(MeetingMinutes minutes);

    void Add(MeetingFile file);

    void Remove(MeetingFile file);

    void Add(MeetingTask task);

    void Add(MeetingUpload upload);

    void Add(MeetingUploadChunk chunk);

    /// <summary>Bỏ lượt tải (các phần đã gửi xóa theo).</summary>
    void Remove(MeetingUpload upload);

    /// <summary>Biên bản của cuộc họp (theo dõi thay đổi để lưu).</summary>
    Task<MeetingMinutes?> GetMinutesAsync(Guid meetingId, CancellationToken cancellationToken);

    void Add(MeetingMinutesSignedFile file);

    void Remove(MeetingMinutesSignedFile file);

    /// <summary>Bản PDF đã ký số của biên bản (theo dõi thay đổi để lưu), quyết định 96.</summary>
    Task<MeetingMinutesSignedFile?> GetSignedMinutesAsync(Guid minutesId, CancellationToken cancellationToken);

    /// <summary>Trạng thái biên bản của các cuộc họp (cuộc họp chưa có biên bản thì không có trong kết quả).</summary>
    Task<IReadOnlyDictionary<Guid, MeetingMinutesStatus>> MinutesStatusesAsync(IReadOnlyCollection<Guid> meetingIds, CancellationToken cancellationToken);

    /// <summary>Mọi file của cuộc họp (kèm biên bản và của các việc), sớm trước.</summary>
    Task<IReadOnlyList<MeetingFile>> ListFilesAsync(Guid meetingId, CancellationToken cancellationToken);

    /// <summary>Một file (theo dõi thay đổi để xóa).</summary>
    Task<MeetingFile?> GetFileAsync(Guid fileId, CancellationToken cancellationToken);

    /// <summary>Số file kèm biên bản (<paramref name="taskId"/> trống) hoặc của một việc.</summary>
    Task<int> CountFilesAsync(Guid meetingId, Guid? taskId, CancellationToken cancellationToken);

    /// <summary>Các việc của cuộc họp kèm lịch sử (không theo dõi thay đổi).</summary>
    Task<IReadOnlyList<MeetingTask>> ListTasksAsync(Guid meetingId, CancellationToken cancellationToken);

    /// <summary>Một việc kèm lịch sử (theo dõi thay đổi để lưu).</summary>
    Task<MeetingTask?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken);

    Task<int> CountTasksAsync(Guid meetingId, CancellationToken cancellationToken);

    /// <summary>
    /// Việc giao cho <paramref name="userId"/> (<paramref name="assigned"/> sai) hoặc việc của các cuộc họp người này tổ chức, chủ trì, làm
    /// thư ký (<paramref name="assigned"/> đúng), không kèm lịch sử, mới giao trước; tối đa <paramref name="take"/> việc.
    /// </summary>
    Task<IReadOnlyList<MeetingTask>> ListTasksForUserAsync(Guid userId, bool assigned, int take, CancellationToken cancellationToken);

    /// <summary>Các cuộc họp theo mã (không kèm danh sách người, không theo dõi thay đổi).</summary>
    Task<IReadOnlyList<Meeting>> ListMeetingsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Lượt tải file (theo dõi thay đổi).</summary>
    Task<MeetingUpload?> GetUploadAsync(Guid uploadId, CancellationToken cancellationToken);

    /// <summary>Các phần đã gửi của lượt tải, theo thứ tự.</summary>
    Task<IReadOnlyList<MeetingUploadChunk>> ListChunksAsync(Guid uploadId, CancellationToken cancellationToken);

    Task<bool> HasChunkAsync(Guid uploadId, int index, CancellationToken cancellationToken);

    /// <summary>Xóa các lượt tải bắt đầu trước <paramref name="beforeUtc"/> (bỏ dở); trả về số lượt đã xóa.</summary>
    Task<int> DeleteUploadsBeforeAsync(DateTimeOffset beforeUtc, CancellationToken cancellationToken);

    /// <summary>Xóa các lượt tải dở của một người, chỉ giữ <paramref name="keepNewest"/> lượt mới nhất; trả về số lượt đã xóa.</summary>
    Task<int> DeleteOlderUploadsAsync(Guid userId, int keepNewest, CancellationToken cancellationToken);

    /// <summary>Số biên bản đang chờ <paramref name="chairUserId"/> duyệt (cuộc họp chưa hủy).</summary>
    Task<int> CountMinutesToApproveAsync(Guid chairUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Số cuộc họp <paramref name="userId"/> tổ chức hoặc làm thư ký, chưa hủy, kết thúc trong khoảng [<paramref name="fromUtc"/>,
    /// <paramref name="nowUtc"/>] mà chưa chốt điểm danh.
    /// </summary>
    Task<int> CountAttendanceToLockAsync(Guid userId, DateTimeOffset fromUtc, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>
/// Điều kiện tìm nhân viên để mời: <paramref name="UserIds"/> (đúng các tài khoản), <paramref name="DepartmentIds"/> (khoa/phòng chính),
/// <paramref name="RoleIds"/> (có vai trò); điều kiện bỏ trống thì không lọc theo điều kiện đó. <paramref name="Take"/>: số người tối đa.
/// </summary>
public sealed record MeetingPeopleFilter(
    IReadOnlyCollection<Guid>? UserIds = null,
    IReadOnlyCollection<Guid>? DepartmentIds = null,
    IReadOnlyCollection<Guid>? RoleIds = null,
    string? Text = null,
    int? Take = null);

public sealed record MeetingPersonDto(
    Guid UserId, string FullName, string UserName, string? Title, Guid? DepartmentId, string? DepartmentName);

public sealed record MeetingRoleDto(Guid Id, string Name, int MemberCount);

/// <summary>Phòng họp. <paramref name="ScreenUserId"/>: tài khoản màn hình đặt tại phòng (quyết định 85b).</summary>
public sealed record MeetingRoomDto(
    Guid Id, string Name, string? Location, int? Capacity, string? Equipment, string? Note, bool IsActive, Guid? ScreenUserId);

public sealed record SaveMeetingRoomRequest(
    string? Name, string? Location, int? Capacity, string? Equipment, string? Note, bool IsActive = true, Guid? ScreenUserId = null);

/// <summary>Tài khoản màn hình phòng họp và phòng đang gán (Phòng HCQT chọn khi sửa phòng).</summary>
public sealed record MeetingScreenAccountDto(Guid UserId, string FullName, string UserName, Guid? RoomId, string? RoomName);

public sealed record MeetingGroupDto(Guid Id, string Name, string? Note, bool IsActive, IReadOnlyList<MeetingPersonDto> Members);

public sealed record SaveMeetingGroupRequest(string? Name, string? Note, IReadOnlyList<Guid>? MemberIds, bool IsActive = true);

/// <summary>Người được mời chọn trên biểu mẫu: từng người, cả khoa/phòng (khoa/phòng chính), nhóm đặt sẵn, vai trò.</summary>
public sealed record MeetingInviteeSelection(
    IReadOnlyList<Guid>? UserIds = null,
    IReadOnlyList<Guid>? DepartmentIds = null,
    IReadOnlyList<Guid>? GroupIds = null,
    IReadOnlyList<Guid>? RoleIds = null);

/// <summary>
/// Tạo cuộc họp. Giờ gửi kèm múi giờ (giờ Việt Nam). Họp định kỳ: <paramref name="Repeat"/> hằng tuần hoặc hằng tháng, mỗi
/// <paramref name="RepeatInterval"/> tuần/tháng, đến ngày <paramref name="RepeatUntil"/>; mỗi buổi là một cuộc họp riêng.
/// </summary>
public sealed record CreateMeetingRequest(
    string? Title,
    string? Content,
    MeetingKind Kind,
    bool IsConfidential,
    int? Capacity,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    Guid? RoomId,
    string? Location,
    Guid? DepartmentId,
    Guid ChairUserId,
    Guid SecretaryUserId,
    MeetingRepeat Repeat = MeetingRepeat.None,
    int RepeatInterval = 1,
    DateOnly? RepeatUntil = null,
    MeetingInviteeSelection? Invitees = null,
    int? LateAfterMinutes = null);

/// <summary>Sửa một cuộc họp (một buổi của cuộc họp định kỳ). <paramref name="LateAfterMinutes"/> bỏ trống thì giữ như cũ.</summary>
public sealed record UpdateMeetingRequest(
    string? Title,
    string? Content,
    MeetingKind Kind,
    bool IsConfidential,
    int? Capacity,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    Guid? RoomId,
    string? Location,
    Guid ChairUserId,
    Guid SecretaryUserId,
    int? LateAfterMinutes = null);

public sealed record MeetingReasonRequest(string? Reason);

/// <summary>Đổi giờ họp (quyết định 95): giờ mới (giờ Việt Nam kèm múi giờ) và lý do.</summary>
public sealed record RescheduleMeetingRequest(DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Reason);

/// <summary>
/// Diễn biến cuộc họp (quyết định 95): lúc bấm Bắt đầu, Kết thúc (người bấm) và lần đổi giờ gần nhất (lý do, người đổi). Chưa bấm Bắt đầu
/// thì cuộc họp "Chờ bắt đầu", chưa ai đi trễ.
/// </summary>
public sealed record MeetingProgressDto(
    DateTimeOffset? StartedAtUtc,
    string? StartedByName,
    DateTimeOffset? EndedAtUtc,
    string? EndedByName,
    string? RescheduleNote,
    string? RescheduledByName,
    DateTimeOffset? RescheduledAtUtc);

/// <summary>Hủy các buổi của cuộc họp định kỳ từ buổi <paramref name="FromMeetingId"/> trở đi.</summary>
public sealed record CancelMeetingSeriesRequest(Guid FromMeetingId, string? Reason);

public sealed record MeetingDecisionRequest(bool Approve, string? Note);

/// <summary>Trả lời lời mời: <c>Accepted</c> (tham dự) hoặc <c>Declined</c> (vắng, ghi lý do).</summary>
public sealed record MeetingAnswerRequest(MeetingResponse Response, string? Note);

public sealed record MeetingSubstituteRequest(Guid SubstituteUserId, string? Note);

/// <summary>Vai trò của người xem trong cuộc họp và điểm danh của chính người xem (quyết định 85b).</summary>
public sealed record MeetingMyRoleDto(
    bool Organizer,
    bool Chair,
    bool Secretary,
    bool Invited,
    MeetingResponse? Response,
    MeetingSubstituteStatus? SubstituteStatus,
    string? SubstituteName,
    bool SelfRegistered,
    MeetingAttendance? Attendance = null,
    DateTimeOffset? CheckedInAtUtc = null,
    int LateMinutes = 0);

/// <summary>
/// Một cuộc họp trong danh sách. Họp kín với người không có tên trong cuộc họp: tên là "Họp kín", không có nội dung, danh sách người
/// (<paramref name="Hidden"/>). Sau họp (quyết định 85c, danh sách Cuộc họp của tôi): đã chốt điểm danh, trạng thái biên bản (người tổ
/// chức, chủ trì, thư ký thấy mọi trạng thái; người có tên khác chỉ thấy khi đã duyệt).
/// </summary>
public sealed record MeetingListItemDto(
    Guid Id,
    string Title,
    bool Hidden,
    MeetingKind Kind,
    bool IsConfidential,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    Guid? RoomId,
    string? RoomName,
    string? Location,
    MeetingRoomStatus RoomStatus,
    MeetingStatus Status,
    bool Ended,
    string OrganizerName,
    Guid? DepartmentId,
    string? DepartmentName,
    string ChairName,
    string SecretaryName,
    Guid? SeriesId,
    string? SeriesRule,
    int AttendingCount,
    int InviteeCount,
    int? Capacity,
    MeetingMyRoleDto Me,
    bool Changed,
    int PendingSubstitutes,
    bool AttendanceLocked = false,
    MeetingMinutesStatus? MinutesStatus = null,
    DateTimeOffset? StartedAtUtc = null);

public sealed record MeetingInviteeDto(
    Guid Id,
    Guid UserId,
    string FullName,
    Guid? DepartmentId,
    string? DepartmentName,
    MeetingInviteSource Source,
    string? SourceName,
    bool IsChair,
    bool IsSecretary,
    MeetingResponse Response,
    string? ResponseNote,
    DateTimeOffset? RespondedAtUtc,
    MeetingSubstituteStatus SubstituteStatus,
    Guid? SubstituteUserId,
    string? SubstituteName,
    string? SubstituteDecidedByName,
    string? SubstituteDecisionNote,
    Guid? SubstituteForInviteeId,
    MeetingInviteeAttendanceDto? Attendance);

/// <summary>
/// Điểm danh của một người (quyết định 85b): người tổ chức, chủ trì, thư ký thấy của mọi người; người khác chỉ thấy của mình.
/// <paramref name="LateMinutes"/>: số phút đi trễ (0 khi đúng giờ).
/// </summary>
public sealed record MeetingInviteeAttendanceDto(
    MeetingAttendance Status,
    DateTimeOffset? CheckedInAtUtc,
    MeetingCheckInMethod Method,
    int LateMinutes,
    string? ByName,
    string? Note);

/// <summary>
/// Thao tác người xem làm được. <paramref name="CheckInCode"/>: mở mã điểm danh trên máy chiếu (người tổ chức, thư ký, đến giờ kết thúc);
/// <paramref name="MarkAttendance"/>: điểm danh trên danh sách, quét mã cá nhân (người tổ chức, thư ký, từ lúc mở điểm danh, chưa chốt).
/// Sau họp (quyết định 85c): chốt điểm danh (người tổ chức, thư ký, sau giờ kết thúc), mở lại (người tổ chức, thư ký, chủ trì), in, xuất
/// danh sách (người tổ chức, chủ trì, thư ký); ghi biên bản (người tổ chức, thư ký), duyệt hoặc trả lại, mở lại (chủ trì), in biên bản
/// (người tổ chức, chủ trì, thư ký; người có tên khi đã duyệt); giao việc (người tổ chức, chủ trì, thư ký). Quyết định 95: Bắt đầu (người
/// tổ chức, thư ký, từ lúc mở điểm danh, chưa bắt đầu), Kết thúc (đã bắt đầu, chưa kết thúc), Đổi giờ (người tổ chức, thư ký, trước khi
/// kết thúc). Quyết định 96: <paramref name="MinutesSigning"/> biên bản được ký số (thư ký ký khi gửi duyệt, chủ trì ký khi duyệt).
/// </summary>
public sealed record MeetingActionsDto(
    bool Edit,
    bool Cancel,
    bool Invite,
    bool Respond,
    bool Register,
    bool Unregister,
    bool DecideSubstitutes,
    bool DecideRoom,
    bool RevokeRoom,
    bool CheckInCode = false,
    bool MarkAttendance = false,
    bool LockAttendance = false,
    bool ReopenAttendance = false,
    bool ExportAttendance = false,
    bool WriteMinutes = false,
    bool DecideMinutes = false,
    bool ReopenMinutes = false,
    bool PrintMinutes = false,
    bool AssignTasks = false,
    bool Start = false,
    bool End = false,
    bool Reschedule = false,
    bool MinutesSigning = false);

/// <summary>
/// Chi tiết cuộc họp. <paramref name="SeriesIndex"/>/<paramref name="SeriesTotal"/>: buổi thứ mấy của cuộc họp định kỳ. Sau họp (quyết
/// định 85c): <paramref name="Minutes"/> biên bản (người tổ chức, chủ trì, thư ký luôn xem; người có tên khác chỉ khi đã duyệt),
/// <paramref name="Files"/> file kèm biên bản (cùng điều kiện), <paramref name="Tasks"/> việc giao sau họp (người có tên).
/// </summary>
public sealed record MeetingDto(
    MeetingListItemDto Summary,
    string? Content,
    Guid OrganizerUserId,
    Guid ChairUserId,
    Guid SecretaryUserId,
    string? CancelReason,
    string? CancelledByName,
    DateTimeOffset? CancelledAtUtc,
    string? RoomDecidedByName,
    string? RoomDecisionNote,
    DateTimeOffset? RoomDecidedAtUtc,
    int? SeriesIndex,
    int? SeriesTotal,
    IReadOnlyList<MeetingInviteeDto> Invitees,
    MeetingActionsDto Actions,
    MeetingCheckInInfoDto CheckIn,
    MeetingMinutesDto? Minutes = null,
    IReadOnlyList<MeetingFileDto>? Files = null,
    IReadOnlyList<MeetingTaskDto>? Tasks = null,
    MeetingProgressDto? Progress = null);

/// <summary>
/// Giờ điểm danh của cuộc họp (quyết định 85b): mở từ <paramref name="OpensAtUtc"/> (15 phút trước giờ họp), đến sau giờ họp quá
/// <paramref name="LateAfterMinutes"/> phút là đi trễ. Số người chỉ có với người tổ chức, chủ trì, thư ký (<c>null</c> với người khác).
/// </summary>
public sealed record MeetingCheckInInfoDto(
    int LateAfterMinutes,
    DateTimeOffset OpensAtUtc,
    bool Open,
    int? Expected,
    int? Present,
    int? Late,
    int? Absent,
    bool Locked = false,
    DateTimeOffset? LockedAtUtc = null,
    string? LockedByName = null,
    string? ReopenNote = null,
    string? ReopenedByName = null,
    DateTimeOffset? ReopenedAtUtc = null);

/// <summary>Một ô trên lịch phòng họp. Họp kín với người không có tên trong cuộc họp: chỉ "Đã đặt" và khoa/phòng tổ chức.</summary>
public sealed record MeetingRoomBookingDto(
    Guid MeetingId,
    Guid RoomId,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    string Title,
    bool Hidden,
    string? DepartmentName,
    string? OrganizerName,
    MeetingRoomStatus RoomStatus,
    bool Mine);

public sealed record MeetingRoomScheduleDto(IReadOnlyList<MeetingRoomDto> Rooms, IReadOnlyList<MeetingRoomBookingDto> Bookings);

/// <summary>Đặt phòng chờ Phòng HCQT duyệt: cuộc họp và số buổi đang chờ của cùng chuỗi.</summary>
public sealed record MeetingRoomRequestDto(MeetingListItemDto Meeting, int SeriesPending);

/// <summary>
/// Số việc cần chú ý (dải nhắc ở trang Tổng quan, số trên menu): lời mời chưa trả lời, cuộc họp hôm nay, cuộc họp có thay đổi chưa xem,
/// đề nghị cử người thay chờ mình duyệt (chủ trì, thư ký), phòng không được duyệt của cuộc họp mình tổ chức; Phòng HCQT: đặt phòng chờ duyệt.
/// Sau họp (quyết định 85c): việc của tôi mới giao chưa xem, sắp đến hạn, quá hạn (<paramref name="TasksToDo"/>); việc đã báo xong chờ tôi
/// xác nhận (<paramref name="TasksToConfirm"/>); biên bản chờ tôi duyệt (chủ trì); cuộc họp đã kết thúc trong 14 ngày qua chưa chốt điểm
/// danh (người tổ chức, thư ký).
/// </summary>
public sealed record MeetingCountsDto(
    int PendingInvitations,
    int Today,
    int Changed,
    int SubstitutesToDecide,
    int RoomsRejected,
    int RoomRequests,
    int TasksToDo = 0,
    int TasksToConfirm = 0,
    int MinutesToApprove = 0,
    int AttendanceToLock = 0);

// ----- Điểm danh họp (quyết định 85b) -----

/// <summary>Mã QR của cuộc họp người dự vừa quét: cuộc họp, bước thời gian, mã xác thực.</summary>
public sealed record MeetingCheckInRequest(Guid MeetingId, long Step, string? Code, int Seq = 0);

/// <summary>Kết quả điểm danh: giờ đến, số phút đi trễ, đã có mặt từ trước, vừa tự đăng ký họp mở.</summary>
public sealed record MeetingCheckInResultDto(
    MeetingListItemDto Meeting, DateTimeOffset CheckedInAtUtc, int LateMinutes, bool Duplicate, bool Registered);

/// <summary>
/// Mã điểm danh của cuộc họp để hiện trên màn hình phòng họp hoặc máy chiếu. Chưa mở điểm danh (<paramref name="Open"/> sai) thì
/// không có mã. Họp kín trên màn hình phòng họp chỉ hiện "Họp kín" (<paramref name="Hidden"/>).
/// </summary>
public sealed record MeetingCodeDto(
    Guid MeetingId,
    string Title,
    bool Hidden,
    string? DepartmentName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    string? RoomName,
    string? Location,
    int LateAfterMinutes,
    DateTimeOffset OpensAtUtc,
    bool Open,
    long? Step,
    string? Code,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset ServerTimeUtc,
    int StepSeconds,
    int Present,
    int Expected,
    int? Seq = null,
    DateTimeOffset? StartedAtUtc = null);

/// <summary>Mã cá nhân của người dùng (đổi mỗi 30 giây, dùng một lần: thư ký quét xong thì đổi ngay, quyết định 94) để thư ký quét.</summary>
public sealed record MeetingPersonalCodeDto(
    Guid UserId, string FullName, long Step, string Code, DateTimeOffset ExpiresAtUtc, DateTimeOffset ServerTimeUtc, int StepSeconds, int Seq = 0);

/// <summary>Mã cá nhân thư ký vừa quét: tài khoản, bước thời gian, mã xác thực.</summary>
public sealed record MeetingPersonalScanRequest(Guid UserId, long Step, string? Code, int Seq = 0);

/// <summary>Kết quả thư ký quét mã cá nhân: người được điểm danh, giờ đến, đi trễ, đã có mặt từ trước, vừa thêm vào danh sách.</summary>
public sealed record MeetingScanResultDto(
    MeetingDto Meeting, string FullName, DateTimeOffset CheckedInAtUtc, int LateMinutes, bool Duplicate, bool Added);

/// <summary>Thư ký điểm danh trên danh sách: có mặt (giờ đến), vắng (ghi chú), chưa điểm danh.</summary>
public sealed record MeetingAttendanceRequest(MeetingAttendance Attendance, DateTimeOffset? ArrivedAt, string? Note);

/// <summary>Một cuộc họp trong ngày trên màn hình phòng họp (họp kín chỉ "Họp kín" và khoa/phòng tổ chức).</summary>
public sealed record MeetingScreenItemDto(
    Guid MeetingId, string Title, bool Hidden, string? DepartmentName, DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc);

/// <summary>Màn hình phòng họp: phòng, giờ máy chủ, cuộc họp đang mở điểm danh (kèm mã) và các cuộc họp đã duyệt trong ngày.</summary>
public sealed record MeetingScreenDto(
    Guid RoomId,
    string RoomName,
    string? RoomLocation,
    DateTimeOffset ServerTimeUtc,
    MeetingCodeDto? Current,
    IReadOnlyList<MeetingScreenItemDto> Today);

// ----- Sau họp (quyết định 85c) -----

/// <summary>Biên bản cuộc họp: trạng thái, nội dung, kết luận, người ghi, gửi duyệt, trả lại (lý do), duyệt.</summary>
public sealed record MeetingMinutesDto(
    MeetingMinutesStatus Status,
    string? Body,
    string? Conclusion,
    string WrittenByName,
    DateTimeOffset UpdatedAtUtc,
    string? SubmittedByName,
    DateTimeOffset? SubmittedAtUtc,
    string? ReturnNote,
    string? ReturnedByName,
    DateTimeOffset? ReturnedAtUtc,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAtUtc,
    bool SigningEnabled = false,
    string? SecretarySignedByName = null,
    DateTimeOffset? SecretarySignedAtUtc = null,
    string? ChairSignedByName = null,
    DateTimeOffset? ChairSignedAtUtc = null);

/// <summary>File đính kèm (kèm biên bản khi <paramref name="TaskId"/> trống). <paramref name="CanDelete"/>: người xem bỏ được file.</summary>
public sealed record MeetingFileDto(
    Guid Id,
    Guid? TaskId,
    string FileName,
    string ContentType,
    long SizeBytes,
    string UploadedByName,
    DateTimeOffset UploadedAtUtc,
    bool CanDelete);

public sealed record MeetingTaskEventDto(MeetingTaskEventKind Kind, string? Note, string ByName, DateTimeOffset AtUtc);

/// <summary>
/// Thao tác người xem làm được với một việc: sửa, hủy, xác nhận xong (người tổ chức, chủ trì, thư ký của cuộc họp), trả lại (khi người
/// nhận đã báo xong), ghi tiến độ, báo xong (người nhận), đính kèm file (người nhận, người giao, việc chưa xong).
/// </summary>
public sealed record MeetingTaskActionsDto(bool Edit, bool Cancel, bool Confirm, bool Return, bool Progress, bool Report, bool Attach);

/// <summary>
/// Một việc giao sau họp. Cuộc họp kín mà người xem không có tên trong cuộc họp (người nhận ngoài cuộc họp) thì tên cuộc họp là "Họp kín"
/// (<paramref name="MeetingHidden"/>). Danh sách việc không kèm lịch sử và file (<paramref name="Events"/>, <paramref name="Files"/> rỗng);
/// xem một việc thì có đủ.
/// </summary>
public sealed record MeetingTaskDto(
    Guid Id,
    Guid MeetingId,
    string MeetingTitle,
    bool MeetingHidden,
    DateTimeOffset MeetingStartsAtUtc,
    string Title,
    string? Detail,
    Guid AssigneeUserId,
    string AssigneeName,
    string? AssigneeDepartmentName,
    DateOnly DueDate,
    MeetingTaskStatus Status,
    bool Overdue,
    bool DueSoon,
    bool Unseen,
    string AssignedByName,
    DateTimeOffset AssignedAtUtc,
    string? LastNote,
    DateTimeOffset? ReportedAtUtc,
    string? ConfirmedByName,
    DateTimeOffset? CompletedAtUtc,
    MeetingTaskActionsDto Actions,
    IReadOnlyList<MeetingTaskEventDto> Events,
    IReadOnlyList<MeetingFileDto> Files);

/// <summary>Nội dung, kết luận biên bản (bản nháp).</summary>
public sealed record MeetingMinutesRequest(string? Body, string? Conclusion);

/// <summary>Giao việc cho một hoặc nhiều nhân viên (mỗi người một việc), hạn theo ngày (giờ Việt Nam).</summary>
public sealed record AssignMeetingTasksRequest(string? Title, string? Detail, IReadOnlyList<Guid>? AssigneeUserIds, DateOnly DueDate);

public sealed record UpdateMeetingTaskRequest(string? Title, string? Detail, DateOnly DueDate);

/// <summary>Ghi chú của một thao tác: tiến độ, kết quả, lý do trả lại, lý do hủy, ghi chú khi xác nhận.</summary>
public sealed record MeetingNoteRequest(string? Note);

/// <summary>
/// Ký số khi gửi duyệt, duyệt biên bản (quyết định 96): số serial chứng thư số của người ký và mã PIN. Mã PIN chỉ dùng cho lần ký này,
/// không lưu. Khi chưa cấu hình ký số thì không cần gửi.
/// </summary>
public sealed record MeetingSignRequest(string? Serial, string? Pin)
{
    public const int SerialMaxLength = 64;
    public const int PinMaxLength = 32;

    public override string ToString() => $"{nameof(MeetingSignRequest)} {{ Serial = {Serial} }}";
}

/// <summary>Bắt đầu tải một file: kèm biên bản (<paramref name="TaskId"/> trống) hoặc của một việc.</summary>
public sealed record StartMeetingUploadRequest(string? FileName, long Size, Guid? TaskId = null);

/// <summary>Lượt tải: gửi lần lượt <paramref name="ChunkCount"/> phần, mỗi phần đúng <paramref name="ChunkBytes"/> byte (phần cuối ít hơn).</summary>
public sealed record MeetingUploadDto(Guid UploadId, int ChunkBytes, int ChunkCount);

/// <summary>Một phần của file, mã hóa Base64.</summary>
public sealed record MeetingUploadChunkRequest(string? Content);

/// <summary>File tải về: danh sách dự họp (PDF, Excel), biên bản (PDF), file đính kèm.</summary>
public sealed record MeetingDocumentFile(byte[] Content, string ContentType, string FileName);

/// <summary>Dựng PDF danh sách dự họp và biên bản (tầng Infrastructure).</summary>
public interface IMeetingPdfRenderer
{
    byte[] RenderAttendance(MeetingAttendanceDocument document);

    byte[] RenderMinutes(MeetingMinutesDocument document);

    /// <summary>Biên bản để ký số kèm vị trí ô ký của thư ký và chủ trì trên PDF (quyết định 96).</summary>
    SignableMeetingMinutes RenderMinutesForSigning(MeetingMinutesDocument document);
}

/// <summary>PDF biên bản để ký số và ô ký của thư ký, chủ trì.</summary>
public sealed record SignableMeetingMinutes(byte[] Pdf, SignatureBox Secretary, SignatureBox Chair);

/// <summary>Đầu trang của tài liệu cuộc họp: cơ quan chủ quản, tên bệnh viện, logo; tên, thời gian, địa điểm, chủ trì, thư ký.</summary>
public sealed record MeetingDocumentHead(
    string ParentAgency,
    string HospitalName,
    Settings.LogoImage? Logo,
    string MeetingTitle,
    string WhenText,
    string PlaceText,
    string DepartmentName,
    string ChairName,
    string SecretaryName);

/// <summary>Một dòng danh sách dự họp: số thứ tự, họ tên, khoa/phòng, điểm danh, ghi chú.</summary>
public sealed record MeetingAttendanceRow(int No, string FullName, string? DepartmentName, string AttendanceText, string? Note);

/// <summary>
/// Danh sách dự họp để in (A4 dọc) có cột ký tên: <paramref name="SummaryText"/> số người có mặt, vắng; <paramref name="LockText"/> đã chốt
/// hay chưa; <paramref name="PrintedText"/> người in, lúc in.
/// </summary>
public sealed record MeetingAttendanceDocument(
    MeetingDocumentHead Head,
    IReadOnlyList<MeetingAttendanceRow> Rows,
    string SummaryText,
    string LockText,
    string PrintedText);

/// <summary>Một việc trong biên bản: nội dung, người thực hiện, hạn.</summary>
public sealed record MeetingMinutesTaskRow(int No, string Title, string AssigneeName, string DueText);

/// <summary>
/// Biên bản để in: thành phần (có mặt/vắng), nội dung, kết luận, việc giao, file kèm theo, chỗ ký thư ký, chủ trì. Chưa duyệt thì in chữ
/// "Bản nháp" (<paramref name="Approved"/> sai).
/// </summary>
public sealed record MeetingMinutesDocument(
    MeetingDocumentHead Head,
    string AttendanceText,
    IReadOnlyList<string> PresentNames,
    IReadOnlyList<string> AbsentNames,
    string Body,
    string Conclusion,
    IReadOnlyList<MeetingMinutesTaskRow> Tasks,
    IReadOnlyList<string> Attachments,
    bool Approved,
    string StatusText,
    string PrintedText);
