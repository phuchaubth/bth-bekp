using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Personnel;

/// <summary>Kho hồ sơ nhân viên, số phép năm và đơn nghỉ phép (quyết định 78).</summary>
public interface IPersonnelRepository
{
    void Add(EmployeeProfile profile);

    void Add(LeaveEntitlement entitlement);

    void Remove(LeaveEntitlement entitlement);

    void Add(LeaveRequest request);

    /// <summary>Hồ sơ của tài khoản (theo dõi thay đổi để lưu).</summary>
    Task<EmployeeProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmployeeProfile>> ListProfilesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Mã nhân viên đã dùng cho hồ sơ của tài khoản khác.</summary>
    Task<bool> EmployeeCodeTakenAsync(string employeeCode, Guid exceptUserId, CancellationToken cancellationToken);

    /// <summary>Số phép năm Phòng TCCB chốt (theo dõi thay đổi để lưu).</summary>
    Task<LeaveEntitlement?> GetEntitlementAsync(Guid userId, int year, CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaveEntitlement>> ListEntitlementsAsync(IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken);

    /// <summary>Đơn kèm nhật ký (theo dõi thay đổi để lưu).</summary>
    Task<LeaveRequest?> GetRequestAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Đơn của các tài khoản trong năm, kèm nhật ký.</summary>
    Task<IReadOnlyList<LeaveRequest>> ListRequestsAsync(IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken);

    /// <summary>Đơn đang chờ duyệt (mọi cấp) kèm nhật ký: lọc "chờ tôi duyệt", đếm.</summary>
    Task<IReadOnlyList<LeaveRequest>> ListPendingAsync(CancellationToken cancellationToken);

    /// <summary>Đơn trong phạm vi được xem, mới nhất trước, kèm nhật ký.</summary>
    Task<PagedResult<LeaveRequest>> SearchAsync(LeaveRequestSearch search, CancellationToken cancellationToken);

    /// <summary>Đơn đang chờ duyệt hoặc đã duyệt của tài khoản có ngày nghỉ trùng khoảng, trừ đơn <paramref name="exceptId"/>.</summary>
    Task<IReadOnlyList<LeaveRequest>> FindOverlapsAsync(
        Guid userId, DateOnly fromDate, DateOnly toDate, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>
    /// Tài khoản đang sử dụng có vai trò mang quyền làm đơn nghỉ phép (danh sách nhân viên của Phòng TCCB), xếp theo họ tên.
    /// </summary>
    Task<PagedResult<StaffMember>> SearchStaffAsync(StaffSearch search, CancellationToken cancellationToken);

    /// <summary>Các tài khoản chưa xóa theo mã (kèm khoa/phòng chính), không lọc theo quyền.</summary>
    Task<IReadOnlyList<StaffMember>> ListStaffAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>Số đơn nghỉ phép <c>NP-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence.</summary>
public interface ILeaveNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Xuất Đơn xin nghỉ phép năm ra file Excel theo mẫu của Phòng TCCB, mỗi người một trang tính.</summary>
public interface ILeaveFormWorkbookWriter
{
    byte[] Write(LeaveFormDocument document);
}

/// <summary>
/// Điều kiện tìm đơn. <paramref name="All"/>: xem mọi đơn (Phòng TCCB, Giám đốc); nếu không thì xem đơn của <paramref name="OwnerId"/>,
/// đơn của các khoa trong <paramref name="Departments"/> (Ban phụ trách khoa/phòng) và đơn của điều dưỡng trưởng, kỹ thuật viên trưởng khi
/// <paramref name="HeadNurses"/> (Phòng Điều dưỡng).
/// </summary>
public sealed record LeaveRequestSearch(
    bool All,
    Guid? OwnerId,
    IReadOnlyCollection<Guid> Departments,
    bool HeadNurses,
    int? Year,
    Guid? DepartmentId,
    IReadOnlyCollection<LeaveStatus>? Statuses,
    string? Text,
    int Page,
    int PageSize);

public sealed record StaffSearch(string? Text, Guid? DepartmentId, int Page, int PageSize);

/// <summary>Một nhân viên trong danh sách của Phòng TCCB (tài khoản, khoa/phòng chính).</summary>
public sealed record StaffMember(Guid UserId, string UserName, string FullName, string? Title, Guid? DepartmentId, string? DepartmentName);

/// <summary>Nhóm đơn trên trang Duyệt nghỉ phép.</summary>
public enum LeaveView
{
    /// <summary>Đơn đang chờ người xem quyết định.</summary>
    AwaitingMe,

    /// <summary>Mọi đơn trong phạm vi được xem.</summary>
    All,
}

public sealed record LeaveListQuery(
    LeaveView View = LeaveView.AwaitingMe,
    int? Year = null,
    Guid? DepartmentId = null,
    LeaveStatus? Status = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);

public sealed record StaffLeaveQuery(int? Year = null, Guid? DepartmentId = null, string? Search = null, int Page = 1, int PageSize = 20);

/// <summary>Làm đơn nghỉ phép: số ngày không tính ngày nghỉ hằng tuần (giao diện gợi ý số ngày thứ Hai đến thứ Sáu).</summary>
public sealed record CreateLeaveRequest(DateOnly? FromDate, DateOnly? ToDate, decimal? Days, string? Reason);

/// <summary>Quyết định ở cấp đang chờ: không đồng ý phải ghi lý do.</summary>
public sealed record LeaveDecisionRequest(bool Approve, string? Note);

public sealed record LeaveReasonRequest(string? Reason);

/// <summary>Phòng TCCB sửa hồ sơ nhân viên.</summary>
public sealed record UpdateEmployeeProfileRequest(
    string? EmployeeCode, string? Position, string? JobTitle, DateOnly? HireDate, int? AnnualLeaveDays, LeaveTrack? LeaveTrack);

/// <summary>Phòng TCCB chốt số phép năm; <paramref name="Days"/> trống thì bỏ số đã chốt, dùng lại số tạm tính.</summary>
public sealed record SetLeaveEntitlementRequest(decimal? Days, string? Note);

/// <summary>Xuất Đơn xin nghỉ phép năm của các nhân viên (mỗi người một trang tính).</summary>
public sealed record LeaveFormExportRequest(int? Year, IReadOnlyList<Guid>? UserIds);

/// <summary>
/// Số phép của một người trong năm: <paramref name="Entitlement"/> là số Phòng TCCB chốt (<paramref name="Overridden"/>) hoặc số tạm tính
/// <paramref name="SuggestedDays"/>; đã nghỉ là đơn đã duyệt; còn lại = số phép − đã nghỉ (chưa trừ đơn đang chờ).
/// </summary>
public sealed record LeaveBalanceDto(
    int Year,
    decimal Entitlement,
    decimal SuggestedDays,
    bool Overridden,
    string? EntitlementNote,
    decimal UsedDays,
    decimal PendingDays,
    decimal RemainingDays);

/// <summary>Hồ sơ nhân viên; <paramref name="HasProfile"/> sai khi Phòng TCCB chưa ghi (đang dùng giá trị mặc định).</summary>
public sealed record EmployeeProfileDto(
    Guid UserId,
    string UserName,
    string FullName,
    string? Title,
    Guid? DepartmentId,
    string? DepartmentName,
    string? EmployeeCode,
    string? Position,
    string? JobTitle,
    DateOnly? HireDate,
    int AnnualLeaveDays,
    LeaveTrack LeaveTrack,
    bool HasProfile);

/// <summary>Một dòng của danh sách nhân viên (trang Phép năm của Phòng TCCB).</summary>
public sealed record StaffLeaveRowDto(EmployeeProfileDto Profile, LeaveBalanceDto Balance);

/// <summary>Trang Đơn nghỉ phép của tôi: hồ sơ, số phép năm, các đơn trong năm.</summary>
public sealed record LeaveMeDto(
    EmployeeProfileDto Profile, LeaveBalanceDto Balance, IReadOnlyList<LeaveRequestListItemDto> Requests, bool CanRequest);

public sealed record LeaveRequestListItemDto(
    Guid Id,
    string Number,
    Guid UserId,
    string FullName,
    Guid? DepartmentId,
    string? DepartmentName,
    int Year,
    DateOnly RequestedOn,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal Days,
    string Reason,
    LeaveTrack Track,
    LeaveStatus Status,
    LeaveStep? CurrentStep,
    bool NeedsDirector,
    bool Escalated,
    bool CanDecide,
    bool CanEscalate);

/// <summary>Trạng thái của một cấp trên thanh tiến trình.</summary>
public enum LeaveStepState
{
    Waiting,
    Current,
    Approved,
    Declined,
}

public sealed record LeaveStepDto(LeaveStep Step, LeaveStepState State, string? ActorName, DateTimeOffset? AtUtc, string? Note);

public sealed record LeaveEntryDto(Guid Id, LeaveEntryKind Kind, LeaveStep? Step, string Text, string ActorName, DateTimeOffset AtUtc);

/// <summary>Thao tác người xem làm được với đơn.</summary>
public sealed record LeaveActionsDto(bool CanDecide, bool CanCancel, bool CanEscalate);

/// <summary>Chi tiết đơn; <paramref name="Balance"/>: số phép của người làm đơn trong năm của đơn (người duyệt đối chiếu).</summary>
public sealed record LeaveRequestDto(
    Guid Id,
    string Number,
    Guid UserId,
    string FullName,
    Guid? DepartmentId,
    string? DepartmentName,
    int Year,
    DateOnly RequestedOn,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal Days,
    string Reason,
    LeaveTrack Track,
    LeaveStatus Status,
    LeaveStep? CurrentStep,
    bool NeedsDirector,
    bool Escalated,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    IReadOnlyList<LeaveStepDto> Steps,
    IReadOnlyList<LeaveEntryDto> Entries,
    LeaveActionsDto Actions,
    LeaveBalanceDto Balance);

public sealed record LeaveCountsDto(int AwaitingMe);

public sealed record LeaveFormFile(byte[] Content, string ContentType, string FileName);

/// <summary>Dữ liệu file Excel Đơn xin nghỉ phép năm: tên đơn vị lấy từ cấu hình hệ thống.</summary>
public sealed record LeaveFormDocument(string ParentAgency, string HospitalName, int Year, IReadOnlyList<LeaveFormSheet> Sheets);

/// <summary>Một trang tính: phần đầu (họ tên, mã nhân viên, vị trí, ngày vào làm, chức vụ, số phép, khoa/phòng) và các dòng đơn.</summary>
public sealed record LeaveFormSheet(
    string SheetName,
    string FullName,
    string? EmployeeCode,
    string? Position,
    string? JobTitle,
    DateOnly? HireDate,
    decimal Entitlement,
    string? DepartmentName,
    IReadOnlyList<LeaveFormRow> Rows);

/// <summary>
/// Một đơn (một dòng của mẫu). Các ô ký ghi người quyết định và ngày (đã ký trên phần mềm); ô trống là cấp không qua hoặc chưa đến.
/// </summary>
public sealed record LeaveFormRow(
    DateOnly RequestedOn,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal Days,
    string Reason,
    string Requester,
    string? DepartmentAgreed,
    string? DepartmentDeclined,
    string? Nursing,
    string? Hr,
    string? Director,
    string? Notes);
