using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

public sealed record AttendanceSymbolDto(
    Guid Id,
    string Code,
    string Name,
    AttendanceCategory Category,
    bool Hazard,
    string? Family,
    AttendanceDayKind DayKind,
    int SortOrder,
    bool IsActive);

/// <summary>Thêm, sửa ký hiệu (mã chỉ dùng khi thêm: mã không đổi sau khi tạo).</summary>
public sealed record AttendanceSymbolRequest(
    string? Code,
    string? Name,
    AttendanceCategory Category,
    bool Hazard,
    string? Family,
    AttendanceDayKind DayKind,
    int SortOrder,
    bool IsActive = true);

public sealed record AttendanceHolidayDto(Guid Id, DateOnly Date, string Name);

public sealed record AttendanceHolidayRequest(DateOnly Date, string? Name);

public sealed record AttendanceSettingsDto(int PeriodStartDay);

public sealed record AttendanceDayDto(DateOnly Date, AttendanceDayKind Kind);

public sealed record AttendanceCellDto(string? Code, AttendanceCellSource Source, bool Locked);

/// <summary>Một dòng nhân viên: ô theo thứ tự ngày (Sáng, Chiều), tổng ngày công theo các cột của mẫu.</summary>
public sealed record AttendanceRowDto(Guid UserId, string FullName, string? Title, IReadOnlyList<AttendanceCellDto> Cells, AttendanceTotals Totals);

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
    bool CanEdit,
    bool CanSubmit,
    bool CanApprove,
    bool CanReturn);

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

public sealed record AttendanceReorderRequest(IReadOnlyList<Guid>? UserIds);

public sealed record AttendanceReturnRequest(string? Reason);
