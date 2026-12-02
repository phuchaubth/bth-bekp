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
/// (<paramref name="Hidden"/>).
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
    int PendingSubstitutes);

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
/// <paramref name="MarkAttendance"/>: điểm danh trên danh sách, quét mã cá nhân (người tổ chức, thư ký, từ lúc mở điểm danh).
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
    bool MarkAttendance = false);

/// <summary>Chi tiết cuộc họp. <paramref name="SeriesIndex"/>/<paramref name="SeriesTotal"/>: buổi thứ mấy của cuộc họp định kỳ.</summary>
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
    MeetingCheckInInfoDto CheckIn);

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
    int? Absent);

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
/// </summary>
public sealed record MeetingCountsDto(int PendingInvitations, int Today, int Changed, int SubstitutesToDecide, int RoomsRejected, int RoomRequests);

// ----- Điểm danh họp (quyết định 85b) -----

/// <summary>Mã QR của cuộc họp người dự vừa quét: cuộc họp, bước thời gian, mã xác thực.</summary>
public sealed record MeetingCheckInRequest(Guid MeetingId, long Step, string? Code);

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
    int Expected);

/// <summary>Mã cá nhân của người dùng (đổi mỗi 30 giây) để thư ký quét.</summary>
public sealed record MeetingPersonalCodeDto(
    Guid UserId, string FullName, long Step, string Code, DateTimeOffset ExpiresAtUtc, DateTimeOffset ServerTimeUtc, int StepSeconds);

/// <summary>Mã cá nhân thư ký vừa quét: tài khoản, bước thời gian, mã xác thực.</summary>
public sealed record MeetingPersonalScanRequest(Guid UserId, long Step, string? Code);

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
