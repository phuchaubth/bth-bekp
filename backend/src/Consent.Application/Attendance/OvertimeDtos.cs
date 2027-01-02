using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Mức cảnh báo làm thêm giờ (giờ): mỗi ngày thường, mỗi ngày nghỉ hằng tuần hoặc ngày lễ, Tết, mỗi kỳ chấm công, mỗi năm.</summary>
public sealed record OvertimeLimitsDto(int WorkdayHours, int RestDayHours, int MonthHours, int YearHours);

/// <summary>Khoa/phòng xem được trên trang Làm thêm giờ; <paramref name="CanCreate"/>: lập được đề nghị cho khoa/phòng này.</summary>
public sealed record OvertimeDepartmentDto(Guid Id, string Name, bool CanCreate);

/// <summary>
/// Dữ liệu mở trang Làm thêm giờ: khoa/phòng xem được, mức cảnh báo, kỳ chấm công hiện tại; người dùng có duyệt được (Trưởng khoa, Ban
/// Giám đốc), có sửa được mức cảnh báo (Phòng TCCB) không.
/// </summary>
public sealed record OvertimeOptionsDto(
    IReadOnlyList<OvertimeDepartmentDto> Departments,
    OvertimeLimitsDto Limits,
    int CurrentYear,
    int CurrentMonth,
    int PeriodStartDay,
    bool CanApprove,
    bool CanApproveDirector,
    bool CanManage,
    bool SeesAll);

/// <summary>Một người chọn được khi lập đề nghị: nhân viên có khoa/phòng chính là khoa này hoặc có trên bảng chấm công của khoa trong kỳ.</summary>
public sealed record OvertimeStaffDto(Guid UserId, string FullName, string? Title, OvertimeApprovalLevel Level);

/// <summary>Số phút làm thêm theo loại ngày và ban ngày, ban đêm.</summary>
public sealed record OvertimeMinutesDto(
    int WorkdayDay, int WorkdayNight, int RestDayDay, int RestDayNight, int HolidayDay, int HolidayNight, int Total)
{
    public static OvertimeMinutesDto From(OvertimeMinutes minutes)
    {
        ArgumentNullException.ThrowIfNull(minutes);
        return new OvertimeMinutesDto(
            minutes.WorkdayDay, minutes.WorkdayNight, minutes.RestDayDay, minutes.RestDayNight, minutes.HolidayDay, minutes.HolidayNight, minutes.Total);
    }
}

/// <summary>
/// Giờ được tính theo điểm danh: khoảng được tính (giờ bệnh viện), số phút theo loại; <paramref name="Final"/> false là tạm tính (còn nhận
/// lượt điểm danh).
/// </summary>
public sealed record OvertimeCountDto(OvertimeCountState State, DateTime? From, DateTime? To, OvertimeMinutesDto Minutes, bool Final);

/// <summary>Ô lịch trực đã duyệt của người làm thêm trong ngày làm thêm (và sáng hôm sau với ca qua đêm).</summary>
public sealed record OvertimeDutyDto(DateOnly Date, string Code, string? Name);

/// <summary>Buổi hành chính trùng khoảng làm thêm.</summary>
public sealed record OvertimeRegularOverlapDto(DateOnly Date, AttendanceHalf Half, TimeOnly Start, TimeOnly End);

/// <summary>
/// Cảnh báo của một đề nghị: mức bị vượt (tổng giờ dự kiến của các đề nghị chờ duyệt, đã duyệt), trùng lịch trực, trùng giờ hành chính.
/// </summary>
public sealed record OvertimeWarningsDto(
    IReadOnlyList<OvertimeExcess> Excesses,
    IReadOnlyList<OvertimeDutyDto> Duties,
    OvertimeRegularOverlapDto? RegularOverlap);

/// <summary>
/// Một đề nghị làm thêm giờ. <paramref name="Count"/>: giờ được tính theo điểm danh (đề nghị chờ duyệt, đã duyệt);
/// <paramref name="Warnings"/>: cảnh báo (đề nghị chờ duyệt, đã duyệt); <paramref name="CanDecide"/>: người xem duyệt được;
/// <paramref name="CanCancel"/>: người xem hủy được (bảng chấm công của kỳ còn ở khoa).
/// </summary>
public sealed record OvertimeRequestDto(
    Guid Id,
    Guid BatchId,
    Guid DepartmentId,
    string DepartmentName,
    Guid UserId,
    string FullName,
    string? Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int PlannedMinutes,
    string Content,
    OvertimeCompensation Compensation,
    bool IsLate,
    OvertimeStatus Status,
    OvertimeApprovalLevel Level,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc,
    string? DecidedByName,
    string? DecisionNote,
    DateTimeOffset? DecidedAtUtc,
    bool DecidedOverLimit,
    string? CancelledByName,
    DateTimeOffset? CancelledAtUtc,
    OvertimeCountDto? Count,
    OvertimeWarningsDto? Warnings,
    bool CanDecide,
    bool CanCancel);

/// <summary>Đề nghị làm thêm giờ của khoa/phòng trong kỳ, kèm trạng thái bảng chấm công của kỳ (khóa đề nghị).</summary>
public sealed record OvertimeListDto(
    Guid? DepartmentId,
    string? DepartmentName,
    int Year,
    int Month,
    DateOnly From,
    DateOnly To,
    AttendanceSheetStatus? SheetStatus,
    bool CanCreate,
    IReadOnlyList<OvertimeRequestDto> Requests);

/// <summary>Lập đề nghị (hoặc kiểm tra trước khi lập): một khoảng giờ cho một hay nhiều người của khoa/phòng.</summary>
public sealed record OvertimeCreateRequest(
    Guid DepartmentId,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    IReadOnlyList<Guid>? UserIds,
    string? Content,
    OvertimeCompensation Compensation);

/// <summary>Cảnh báo của từng người khi lập; <paramref name="Conflict"/>: người này đã có đề nghị trùng giờ (không lập được).</summary>
public sealed record OvertimeCheckPersonDto(
    Guid UserId,
    string FullName,
    OvertimeApprovalLevel Level,
    IReadOnlyList<OvertimeExcess> Excesses,
    IReadOnlyList<OvertimeDutyDto> Duties,
    string? Conflict);

/// <summary>Kiểm tra trước khi lập: lập sau (việc đột xuất), số phút, trùng giờ hành chính, cảnh báo từng người.</summary>
public sealed record OvertimeCheckDto(
    bool IsLate,
    int PlannedMinutes,
    OvertimeRegularOverlapDto? RegularOverlap,
    IReadOnlyList<OvertimeCheckPersonDto> People);

/// <summary>Duyệt hoặc không duyệt một hay nhiều đề nghị; ghi chú bắt buộc khi không duyệt hoặc khi duyệt đề nghị vượt mức.</summary>
public sealed record OvertimeDecisionRequest(IReadOnlyList<Guid>? Ids, bool Approve, string? Note);

/// <summary>
/// Một người trên bảng tổng hợp: giờ thanh toán theo loại (phút), phút nghỉ bù, tổng; số đề nghị đã duyệt; vượt mức kỳ (theo giờ được
/// tính); có đề nghị duyệt vượt mức; có giờ tạm tính.
/// </summary>
public sealed record OvertimeSummaryRowDto(
    Guid UserId,
    string FullName,
    string? Title,
    Guid DepartmentId,
    string DepartmentName,
    OvertimeMinutesDto Pay,
    int RestMinutes,
    int TotalMinutes,
    int RequestCount,
    bool OverMonthLimit,
    bool HasOverLimitApproval,
    bool HasProvisional);

/// <summary>
/// Bảng tổng hợp làm thêm giờ của khoa/phòng (hoặc toàn viện khi <paramref name="DepartmentId"/> trống) trong kỳ: chỉ đề nghị đã duyệt,
/// giờ tính theo điểm danh. <paramref name="PendingCount"/>: đề nghị còn chờ duyệt (chưa có trong bảng).
/// </summary>
public sealed record OvertimeSummaryDto(
    Guid? DepartmentId,
    string? DepartmentName,
    int Year,
    int Month,
    DateOnly From,
    DateOnly To,
    AttendanceSheetStatus? SheetStatus,
    OvertimeLimitsDto Limits,
    IReadOnlyList<OvertimeSummaryRowDto> Rows,
    OvertimeMinutesDto PayTotal,
    int RestTotal,
    int Total,
    int PendingCount,
    IReadOnlyList<OvertimeRequestDto> Details);

/// <summary>File xuất bảng tổng hợp làm thêm giờ.</summary>
public sealed record OvertimeFile(byte[] Content, string ContentType, string FileName);
