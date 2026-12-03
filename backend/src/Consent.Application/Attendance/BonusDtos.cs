using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Dữ liệu mở trang Thu nhập tăng thêm: kỳ chấm công hiện tại, quyền lập, sửa (Phòng TCCB).</summary>
public sealed record BonusOptionsDto(int Year, int Month, int PeriodStartDay, bool CanManage);

/// <summary>
/// Thu nhập tăng thêm của một tháng: kỳ chấm công, khoa/phòng chưa có bảng chấm công được duyệt (chưa lập được), khoa/phòng có bảng
/// chấm công đổi sau lần lập gần nhất (nên lập lại), bảng (null là chưa lập).
/// </summary>
public sealed record BonusMonthDto(
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    bool CanManage,
    IReadOnlyList<BonusDepartmentStateDto> Pending,
    IReadOnlyList<BonusDepartmentStateDto> Changed,
    BonusSheetDto? Sheet);

/// <summary>Khoa/phòng và trạng thái bảng chấm công của tháng (null là chưa tạo bảng).</summary>
public sealed record BonusDepartmentStateDto(Guid DepartmentId, string DepartmentName, AttendanceSheetStatus? Status);

public sealed record BonusSheetDto(
    Guid Id,
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    BonusSheetStatus Status,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc,
    string BuiltByName,
    DateTimeOffset BuiltAtUtc,
    string? LockedByName,
    DateTimeOffset? LockedAtUtc,
    string? UnlockedByName,
    DateTimeOffset? UnlockedAtUtc,
    string? UnlockReason,
    IReadOnlyList<BonusPageDto> Pages);

/// <summary>Một trang (TH1, TH2): các nhóm theo thứ tự, dòng tổng hợp cuối trang.</summary>
public sealed record BonusPageDto(BonusPage Page, IReadOnlyList<BonusGroupBlockDto> Groups, BonusSummaryDto Summary);

/// <summary>Một nhóm trên trang: tên (dòng tiêu đề), các dòng; STT đánh lại từ 1 ở mỗi nhóm như mẫu.</summary>
public sealed record BonusGroupBlockDto(Guid? GroupId, string GroupName, IReadOnlyList<BonusRowDto> Rows);

public sealed record BonusRowDto(
    Guid Id,
    int Number,
    Guid UserId,
    string FullName,
    Guid DepartmentId,
    string DepartmentName,
    string? EmployeeCode,
    string? FinanceCode,
    decimal Rate,
    decimal AutoRate,
    string? RateNote,
    decimal ExcludedDays,
    decimal AutoExcludedDays,
    string? ExcludedReason,
    string? Note,
    string? AutoNote,
    bool NoteEdited,
    bool FullPeriod,
    DateOnly? HiredOn,
    DateOnly? LeftOn,
    string? EditedByName,
    DateTimeOffset? EditedAtUtc);

/// <summary>
/// Dòng tổng hợp cuối trang: tổng số người, số người theo mức hưởng (cao xuống thấp), số người có ngày không tính TNTT và tổng số
/// ngày, số người mới vào làm, số người nghỉ việc trong kỳ.
/// </summary>
public sealed record BonusSummaryDto(
    int People, IReadOnlyList<BonusRateCountDto> Rates, int PeopleWithExcludedDays, decimal ExcludedDays, int Hired, int Left);

public sealed record BonusRateCountDto(decimal Rate, int People);

public sealed record BonusBuildRequest(int Year, int Month);

/// <summary>Sửa một dòng: mức hưởng khác số tự tính phải ghi lý do; số ngày không tính khác số tự tính phải ghi lý do.</summary>
public sealed record BonusRowUpdateRequest(decimal Rate, string? RateNote, decimal ExcludedDays, string? ExcludedReason, string? Note);

public sealed record BonusUnlockRequest(string? Reason);

/// <summary>Nhóm: tên, trang, thứ tự, khoa/phòng mặc định, số người có nhóm riêng là nhóm này.</summary>
public sealed record BonusGroupDto(
    Guid Id,
    string Name,
    BonusPage Page,
    int SortOrder,
    bool IsActive,
    IReadOnlyList<BonusGroupDepartmentDto> Departments,
    int PeopleCount);

public sealed record BonusGroupDepartmentDto(Guid DepartmentId, string DepartmentName);

public sealed record BonusGroupRequest(string? Name, BonusPage Page, int SortOrder, IReadOnlyList<Guid>? DepartmentIds, bool IsActive = true);

/// <summary>Một nhân viên trên thẻ Nhân viên: tài khoản, khoa/phòng chính, mã nhân viên, ngày vào làm (sửa ở hồ sơ phép năm), phần TNTT.</summary>
public sealed record BonusStaffDto(
    Guid UserId,
    string FullName,
    string? Title,
    Guid? DepartmentId,
    string? DepartmentName,
    bool IsActive,
    string? EmployeeCode,
    DateOnly? HireDate,
    string? FinanceCode,
    decimal BonusRate,
    DateOnly? TerminationDate,
    Guid? BonusGroupId,
    string? BonusGroupName);

public sealed record BonusStaffUpdateRequest(string? FinanceCode, decimal BonusRate, DateOnly? TerminationDate, Guid? BonusGroupId);

/// <summary>Nhập Mã TCKT từ file Excel (cột Mã nhân viên, Mã TCKT): kiểm tra trước, <see cref="Commit"/> thì lưu tất cả hoặc không.</summary>
public sealed record BonusFinanceImportRequest(string? FileName, string? ContentBase64, bool Commit);

public sealed record BonusFinanceImportErrorDto(int Row, string Message);

/// <summary>Một dòng hợp lệ: số dòng Excel, mã nhân viên, họ tên, Mã TCKT cũ và mới.</summary>
public sealed record BonusFinanceImportRowDto(int Row, string EmployeeCode, string FullName, string? OldFinanceCode, string FinanceCode);

public sealed record BonusFinanceImportResultDto(
    bool Imported, int RowCount, IReadOnlyList<BonusFinanceImportErrorDto> Errors, IReadOnlyList<BonusFinanceImportRowDto> Rows);
