using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>
/// Ký hiệu chấm công. <see cref="FullPeriodBonusRate"/>: mức hưởng thu nhập tăng thêm khi nghỉ ký hiệu này cả kỳ (quyết định 81e; chỉ ký
/// hiệu thuộc nhóm không tính thu nhập tăng thêm; null là không áp dụng).
/// </summary>
public sealed record AttendanceSymbolDto(
    Guid Id,
    string Code,
    string Name,
    AttendanceCategory Category,
    bool Hazard,
    string? Family,
    AttendanceDayKind DayKind,
    int SortOrder,
    bool IsActive,
    decimal? FullPeriodBonusRate = null);

/// <summary>
/// Thêm, sửa ký hiệu (mã chỉ dùng khi thêm: mã không đổi sau khi tạo). <see cref="FullPeriodBonusRate"/> trống là không áp dụng mức hưởng
/// khi nghỉ cả kỳ.
/// </summary>
public sealed record AttendanceSymbolRequest(
    string? Code,
    string? Name,
    AttendanceCategory Category,
    bool Hazard,
    string? Family,
    AttendanceDayKind DayKind,
    int SortOrder,
    bool IsActive = true,
    decimal? FullPeriodBonusRate = null);

public sealed record AttendanceHolidayDto(Guid Id, DateOnly Date, string Name);

public sealed record AttendanceHolidayRequest(DateOnly Date, string? Name);

public sealed record AttendanceSettingsDto(int PeriodStartDay);

public sealed record AttendanceDayDto(DateOnly Date, AttendanceDayKind Kind);

public sealed record AttendanceCellDto(string? Code, AttendanceCellSource Source, bool Locked);

/// <summary>Một dòng nhân viên: ô theo thứ tự ngày (Sáng, Chiều), tổng ngày công theo các cột của mẫu.</summary>
public sealed record AttendanceRowDto(Guid UserId, string FullName, string? Title, IReadOnlyList<AttendanceCellDto> Cells, AttendanceTotals Totals);

/// <summary>Theo dõi xác nhận công của một nhân viên trên bảng: số ngày đến hôm nay cần xác nhận đã xác nhận, xác nhận muộn, chưa xác nhận.</summary>
public sealed record AttendanceConfirmationSummaryDto(Guid UserId, int Confirmed, int Late, int Missing);

public sealed record AttendanceSheetDto(
    Guid Id,
    Guid DepartmentId,
    string DepartmentName,
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    AttendanceSheetStatus Status,
    string? SubmittedByName,
    DateTimeOffset? SubmittedAtUtc,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAtUtc,
    string? ReturnedByName,
    DateTimeOffset? ReturnedAtUtc,
    string? ReturnReason,
    IReadOnlyList<AttendanceDayDto> Days,
    IReadOnlyList<AttendanceRowDto> Rows,
    IReadOnlyList<AttendanceConfirmationSummaryDto> Confirmations,
    bool CanEdit,
    bool CanSubmit,
    bool CanApprove,
    bool CanReturn,
    DateOnly? PunchFromDate,
    IReadOnlyList<AttendancePunchSummaryDto> PunchSummaries);

/// <summary>Một khoa/phòng trong danh sách bảng chấm công của tháng (chưa có bảng thì mã bảng, trạng thái để trống).</summary>
public sealed record AttendanceSheetListItemDto(
    Guid DepartmentId,
    string DepartmentName,
    Guid? SheetId,
    AttendanceSheetStatus? Status,
    int MemberCount,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    string? ReturnReason);

public sealed record AttendanceSheetListDto(int Year, int Month, DateOnly FromDate, DateOnly ToDate, IReadOnlyList<AttendanceSheetListItemDto> Items);

public sealed record AttendanceCreateSheetRequest(Guid DepartmentId, int Year, int Month);

/// <summary>
/// Ghi một ô: <see cref="Clear"/> bỏ ô đã ghi (trở lại giá trị mặc định); không thì ghi <see cref="Code"/> (để trống là ô trống).
/// </summary>
public sealed record AttendanceMarkRequest(Guid UserId, DateOnly Date, AttendanceHalf Half, string? Code, bool Clear = false);

public sealed record AttendanceMarksRequest(IReadOnlyList<AttendanceMarkRequest>? Cells);

public sealed record AttendanceMemberRequest(Guid UserId);

/// <summary>Một nhân viên tìm được để thêm vào bảng chấm công.</summary>
public sealed record AttendanceStaffDto(Guid UserId, string FullName, string? Title, Guid? DepartmentId, string? DepartmentName);

public sealed record AttendanceReorderRequest(IReadOnlyList<Guid>? UserIds);

public sealed record AttendanceReturnRequest(string? Reason);

/// <summary>
/// Một ngày trên trang Công của tôi. <see cref="PunchMissing"/>: thiếu điểm danh (không điểm danh, chỉ một lần) mà ô của ngày vẫn để trống
/// theo điểm danh (chưa có ký hiệu khác, chưa sửa công), như cột Điểm danh của bảng chấm công.
/// </summary>
public sealed record AttendanceMeDayDto(
    DateOnly Date,
    AttendanceDayKind Kind,
    string? Morning,
    string? Afternoon,
    bool OnLeave,
    bool NeedsConfirmation,
    DateOnly Deadline,
    DateTimeOffset? ConfirmedAtUtc,
    bool Late,
    AttendancePunchDayDto? Punch,
    bool PunchMissing);

/// <summary>Công của tôi trong một kỳ: ô hai buổi từng ngày theo bảng chấm công của khoa, xác nhận, đề nghị sửa công, tổng ngày công.</summary>
public sealed record AttendanceMeDto(
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    Guid? DepartmentId,
    string? DepartmentName,
    AttendanceSheetStatus? SheetStatus,
    IReadOnlyList<AttendanceMeDayDto> Days,
    AttendanceTotals Totals,
    IReadOnlyList<AttendanceCorrectionDto> Corrections,
    DateOnly? PunchFromDate,
    IReadOnlyList<AttendanceExplanationDto> Explanations);

public sealed record AttendanceCorrectionDto(
    Guid Id,
    Guid UserId,
    string RequestedByName,
    Guid DepartmentId,
    string DepartmentName,
    DateOnly Date,
    AttendanceCorrectionPart Part,
    string CurrentCodes,
    string RequestedCode,
    string Reason,
    AttendanceCorrectionStatus Status,
    DateTimeOffset CreatedAtUtc,
    string? DecidedByName,
    string? DecisionNote,
    DateTimeOffset? DecidedAtUtc,
    bool CanCancel,
    bool CanDecide);

public sealed record AttendanceConfirmRequest(DateOnly Date);

public sealed record AttendanceCorrectionRequest(DateOnly Date, AttendanceCorrectionPart Part, string? Code, string? Reason);

public sealed record AttendanceDecisionRequest(string? Note);
