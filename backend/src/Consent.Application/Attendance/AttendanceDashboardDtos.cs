using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>
/// Số liệu của dashboard chấm công (quyết định 89) trong một ngày. <paramref name="Staff"/>: số nhân viên (khoa/phòng chính);
/// <paramref name="Required"/>: phải điểm danh (trừ người không phải làm ngày này, người được miễn); <paramref name="Present"/>: đã
/// vào; <paramref name="Late"/>, <paramref name="Early"/>: trong số đã vào, đi trễ, về sớm quá số phút cho phép;
/// <paramref name="Excused"/>: vắng có lý do; <paramref name="Missing"/>: chưa điểm danh, trong đó <paramref name="NotDueYet"/> người
/// chưa đến giờ làm; <paramref name="Rate"/>: tỉ lệ có mặt (%) = đã vào ÷ (phải điểm danh − vắng có lý do), một chữ số thập phân, null
/// khi không có ai phải có mặt.
/// </summary>
public sealed record AttendanceDashboardTotalsDto(
    int Staff,
    int Required,
    int Present,
    int Late,
    int Early,
    int Excused,
    int Missing,
    int NotDueYet,
    decimal? Rate);

/// <summary>Một dòng của bảng các khoa/phòng (dashboard toàn viện).</summary>
public sealed record AttendanceDashboardDepartmentDto(Guid DepartmentId, string DepartmentName, AttendanceDashboardTotalsDto Totals);

/// <summary>Lý do vắng một buổi: ký hiệu, tên ký hiệu, nguồn (Leave: đơn nghỉ phép; Duty: lịch trực; Manual: người chấm công ghi).</summary>
public sealed record AttendanceDashboardReasonDto(AttendanceHalf Half, string Code, string Name, AttendanceCellSource Source);

/// <summary>Một nhân viên của khoa/phòng trong ngày (dashboard của khoa/phòng), xếp vào một nhóm.</summary>
public sealed record AttendanceDashboardPersonDto(
    Guid UserId,
    string FullName,
    string? Title,
    AttendancePresenceGroup Group,
    bool Exempt,
    bool Late,
    bool Early,
    bool NotDueYet,
    AttendancePunchDayStatus Status,
    TimeOnly? In,
    TimeOnly? Out,
    int LateMinutes,
    int EarlyMinutes,
    IReadOnlyList<AttendanceDashboardReasonDto> Reasons);

/// <summary>
/// Một lượt điểm danh trong nhật ký: <paramref name="IsIn"/> là lượt vào (lần đầu trong ngày; ngày đã qua chỉ có một lần điểm danh
/// sau giữa giờ làm thì là lượt ra, như cách tính công); khoa/phòng chính của người điểm danh; nơi quét mã QR (khoa/phòng) hoặc bấm trên
/// điện thoại; <paramref name="LateMinutes"/>, <paramref name="EarlyMinutes"/>: đi trễ ở lượt vào, về sớm ở lượt ra cuối, chỉ khi quá
/// số phút cho phép (0 là không).
/// </summary>
public sealed record AttendanceDashboardLogDto(
    DateTimeOffset OccurredAtUtc,
    TimeOnly Time,
    Guid UserId,
    string FullName,
    Guid? HomeDepartmentId,
    string? HomeDepartmentName,
    bool IsIn,
    AttendancePunchMethod Method,
    Guid? PunchDepartmentId,
    string? PunchDepartmentName,
    int LateMinutes,
    int EarlyMinutes);

/// <summary>
/// Dashboard chấm công trong một ngày (quyết định 89): toàn viện (<paramref name="DepartmentId"/> null, kèm bảng các khoa/phòng) hoặc
/// một khoa/phòng (kèm nhân viên theo nhóm). Nhật ký điểm danh mới nhất trước, tối đa
/// <see cref="AttendanceDashboardService.LogLimit"/> lượt trên tổng <paramref name="LogTotal"/> lượt.
/// </summary>
public sealed record AttendanceDashboardDto(
    Guid? DepartmentId,
    string? DepartmentName,
    DateOnly Date,
    bool IsToday,
    DateOnly? PunchFromDate,
    DateTimeOffset GeneratedAtUtc,
    AttendanceDashboardTotalsDto Totals,
    IReadOnlyList<AttendanceDashboardDepartmentDto> Departments,
    IReadOnlyList<AttendanceDashboardPersonDto> People,
    IReadOnlyList<AttendanceDashboardLogDto> Log,
    int LogTotal);

public sealed record AttendanceDashboardTrendDayDto(DateOnly Date, AttendanceDashboardTotalsDto Totals);

/// <summary>Xu hướng 7 ngày đến ngày đang xem (cả ngày không ai phải điểm danh: Chủ nhật, ngày lễ).</summary>
public sealed record AttendanceDashboardTrendDto(Guid? DepartmentId, IReadOnlyList<AttendanceDashboardTrendDayDto> Days);
