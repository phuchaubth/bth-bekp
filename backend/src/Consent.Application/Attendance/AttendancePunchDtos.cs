using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Cơ sở và giờ làm việc (giờ dạng "HH:mm"); <paramref name="DepartmentCount"/>: số khoa/phòng đang gán cơ sở này.</summary>
public sealed record AttendanceCampusDto(
    Guid Id,
    string Name,
    string MorningStart,
    string MorningEnd,
    string AfternoonStart,
    string AfternoonEnd,
    int GraceMinutes,
    int SortOrder,
    int DepartmentCount);

/// <summary>Thêm, sửa cơ sở: giờ dạng "HH:mm".</summary>
public sealed record AttendanceCampusRequest(
    string? Name,
    string? MorningStart,
    string? MorningEnd,
    string? AfternoonStart,
    string? AfternoonEnd,
    int GraceMinutes,
    int SortOrder);

/// <summary>
/// Cài đặt chấm công của một khoa/phòng: cơ sở (trống: chưa gán, dùng cơ sở đầu danh mục), thứ Bảy. <paramref name="CampusName"/> là cơ sở
/// đang áp dụng.
/// </summary>
public sealed record AttendanceDepartmentRuleDto(
    Guid DepartmentId,
    string DepartmentName,
    bool IsActive,
    Guid? CampusId,
    string? CampusName,
    AttendanceSaturday Saturday);

public sealed record AttendanceDepartmentRuleRequest(Guid? CampusId, AttendanceSaturday Saturday);

public sealed record AttendanceExemptionDto(
    Guid UserId,
    string FullName,
    string? DepartmentName,
    string? Note,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc);

public sealed record AttendanceExemptionRequest(Guid UserId, string? Note);

/// <summary>
/// Tham số điểm danh: ngày bắt đầu tính công theo điểm danh (trống: chưa dùng); <paramref name="NetworksConfigured"/>: quản trị đã khai báo
/// dải mạng của bệnh viện (không có thì chưa điểm danh được).
/// </summary>
public sealed record AttendancePunchSettingsDto(DateOnly? PunchFromDate, bool NetworksConfigured);

public sealed record AttendancePunchSettingsRequest(DateOnly? PunchFromDate);

public sealed record AttendanceDeviceDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string? DepartmentName,
    string Name,
    AttendanceDeviceStatus Status,
    DateTimeOffset RegisteredAtUtc,
    string? RegisteredFromAddress,
    string? DecidedByName,
    string? DecisionNote,
    DateTimeOffset? DecidedAtUtc);

public sealed record AttendanceDeviceRegisterRequest(string? Name);

/// <summary>Đăng ký xong: <paramref name="Token"/> là khóa cấp cho điện thoại, chỉ trả về một lần (phần mềm chỉ lưu mã băm).</summary>
public sealed record AttendanceDeviceRegistrationDto(AttendanceDeviceDto Device, string Token);

/// <summary>Mã QR tại khoa: khoa, bước thời gian, mã xác thực (đọc từ địa chỉ trong mã QR).</summary>
public sealed record AttendanceQrRequest(Guid DepartmentId, long Step, string? Code, int Seq = 0);

/// <summary>Điểm danh: bấm trên điện thoại (không có mã QR) hoặc quét mã QR tại khoa.</summary>
public sealed record AttendancePunchRequest(AttendanceQrRequest? Qr);

public sealed record AttendancePunchItemDto(
    DateTimeOffset OccurredAtUtc,
    TimeOnly Time,
    AttendancePunchMethod Method,
    Guid? DepartmentId,
    string? DepartmentName);

/// <summary>Điểm danh của một người trong một ngày, kèm giải trình đi trễ, về sớm (nếu có).</summary>
public sealed record AttendancePunchDayDto(
    DateOnly Date,
    AttendancePunchDayStatus Status,
    TimeOnly? In,
    TimeOnly? Out,
    bool MorningPresent,
    bool AfternoonPresent,
    int LateMinutes,
    int EarlyMinutes,
    bool LateBeyondGrace,
    bool EarlyBeyondGrace,
    AttendanceExplanationDto? LateExplanation,
    AttendanceExplanationDto? EarlyExplanation);

/// <summary>Kết quả điểm danh: <paramref name="Duplicate"/> là bấm lại trong vòng 1 phút (không ghi thêm lượt).</summary>
public sealed record AttendancePunchResultDto(AttendancePunchItemDto Punch, bool Duplicate, AttendancePunchDayDto Day);

/// <summary>
/// Trang điểm danh của tôi: hôm nay, đang dùng mạng bệnh viện không, điện thoại đã đăng ký, điện thoại đang mở trang có đúng là điện thoại
/// đã đăng ký không, giờ làm việc theo khoa/phòng chính, các lượt điểm danh hôm nay.
/// </summary>
public sealed record AttendancePunchMeDto(
    DateOnly Today,
    DateTimeOffset ServerTimeUtc,
    bool CanPunch,
    bool NetworksConfigured,
    bool InsideNetwork,
    DateOnly? PunchFromDate,
    bool Exempt,
    AttendanceDeviceDto? Device,
    bool ThisDevice,
    string? CampusName,
    string MorningStart,
    string MorningEnd,
    string AfternoonStart,
    string AfternoonEnd,
    int GraceMinutes,
    IReadOnlyList<AttendanceHalf> RequiredHalves,
    AttendancePunchDayDto Day,
    IReadOnlyList<AttendancePunchItemDto> Punches);

/// <summary>
/// Mã QR đang hiện trên màn hình điểm danh của khoa: đổi lúc <paramref name="ExpiresAtUtc"/>, hoặc ngay khi có người dùng mã để điểm danh
/// (mã dùng một lần, quyết định 94; <paramref name="Seq"/> là số thứ tự của mã trong bước).
/// </summary>
public sealed record AttendanceStationCodeDto(
    Guid DepartmentId,
    string DepartmentName,
    long Step,
    string Code,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset ServerTimeUtc,
    int StepSeconds,
    int Seq = 0);

public sealed record AttendanceExplanationRequest(DateOnly Date, AttendanceExplanationKind Kind, string? Reason);

public sealed record AttendanceExplanationDto(
    Guid Id,
    Guid UserId,
    string RequestedByName,
    Guid DepartmentId,
    string DepartmentName,
    DateOnly Date,
    AttendanceExplanationKind Kind,
    int Minutes,
    string Reason,
    AttendanceExplanationStatus Status,
    DateTimeOffset CreatedAtUtc,
    string? DecidedByName,
    string? DecisionNote,
    DateTimeOffset? DecidedAtUtc,
    bool CanDecide);

/// <summary>Điểm danh trong ngày của nhân viên khoa/phòng (người chấm công theo dõi).</summary>
public sealed record AttendancePunchBoardDto(
    Guid DepartmentId,
    string DepartmentName,
    DateOnly Date,
    DateOnly? PunchFromDate,
    IReadOnlyList<AttendancePunchBoardRowDto> Rows);

/// <summary>
/// Một nhân viên trên thẻ Bảng điểm danh. <paramref name="Group"/>, <paramref name="NotDueYet"/>, <paramref name="Reasons"/>: nhóm và lý do
/// vắng như Dashboard chấm công (quyết định 90): chưa điểm danh mà mọi buổi phải làm có lý do (nghỉ phép, lịch trực, khoa ghi) là vắng có
/// lý do.
/// </summary>
public sealed record AttendancePunchBoardRowDto(
    Guid UserId,
    string FullName,
    string? Title,
    bool Exempt,
    AttendancePunchDayDto Day,
    IReadOnlyList<AttendancePunchItemDto> Punches,
    AttendancePresenceGroup Group,
    bool NotDueYet,
    IReadOnlyList<AttendanceDashboardReasonDto> Reasons);

/// <summary>
/// Điểm danh trong kỳ của một nhân viên trên bảng chấm công (đến hôm nay, từ ngày tính công theo điểm danh): số ngày đi trễ, về sớm quá số
/// phút cho phép; số lần trễ, sớm chưa được chấp nhận giải trình (chưa giải trình, đang chờ, không chấp nhận); số ngày thiếu điểm danh
/// (không điểm danh, chỉ một lần).
/// </summary>
public sealed record AttendancePunchSummaryDto(Guid UserId, int LateDays, int EarlyDays, int Unaccepted, int Incomplete);
