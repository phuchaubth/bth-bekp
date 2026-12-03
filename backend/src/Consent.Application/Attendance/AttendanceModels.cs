using System.Globalization;
using Consent.Domain.Attendance;
using Consent.Domain.Settings;

namespace Consent.Application.Attendance;

/// <summary>Kho dữ liệu chấm công (quyết định 81).</summary>
public interface IAttendanceRepository
{
    /// <summary>Danh mục ký hiệu (theo dõi thay đổi để sửa), theo thứ tự hiển thị.</summary>
    Task<IReadOnlyList<AttendanceSymbol>> ListSymbolsAsync(CancellationToken cancellationToken);

    void AddSymbol(AttendanceSymbol symbol);

    /// <summary>Ngày lễ trong khoảng (cả hai đầu), theo ngày.</summary>
    Task<IReadOnlyList<AttendanceHoliday>> ListHolidaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<AttendanceHoliday?> GetHolidayAsync(Guid id, CancellationToken cancellationToken);

    void AddHoliday(AttendanceHoliday holiday);

    void RemoveHoliday(AttendanceHoliday holiday);

    /// <summary>Bảng chấm công của khoa trong tháng, kèm dòng nhân viên và ô đã ghi (theo dõi thay đổi).</summary>
    Task<AttendanceSheet?> GetSheetAsync(Guid departmentId, int year, int month, CancellationToken cancellationToken);

    /// <summary>Bảng chấm công theo mã, kèm dòng nhân viên và ô đã ghi (theo dõi thay đổi).</summary>
    Task<AttendanceSheet?> GetSheetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Các bảng chấm công của tháng (không kèm ô), để Phòng TCCB theo dõi khoa nào đã gửi.</summary>
    Task<IReadOnlyList<AttendanceSheetSummary>> ListSheetsAsync(int year, int month, CancellationToken cancellationToken);

    void AddSheet(AttendanceSheet sheet);

    /// <summary>
    /// Nhân viên mặc định của bảng chấm công khoa: tài khoản đang sử dụng có khoa/phòng chính là khoa này, trừ tài khoản kiosk,
    /// màn hình theo dõi, màn hình điểm danh; xếp theo họ tên.
    /// </summary>
    Task<IReadOnlyList<AttendanceStaff>> ListDepartmentStaffAsync(Guid departmentId, CancellationToken cancellationToken);

    /// <summary>
    /// Tìm nhân viên để thêm vào bảng chấm công: tài khoản đang sử dụng (trừ kiosk, màn hình theo dõi, màn hình điểm danh) có họ tên hoặc tên đăng nhập chứa
    /// <paramref name="text"/> (để trống: mọi người), theo họ tên, tối đa <paramref name="take"/> người.
    /// </summary>
    Task<IReadOnlyList<AttendanceStaff>> SearchStaffAsync(string? text, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Nhân viên mọi khoa/phòng (dashboard chấm công toàn viện, quyết định 89): như <see cref="ListDepartmentStaffAsync"/> nhưng mọi
    /// tài khoản có khoa/phòng chính.
    /// </summary>
    Task<IReadOnlyList<AttendanceStaff>> ListAllStaffAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Ô người chấm công đã ghi trong khoảng ngày (cả hai đầu) trên bảng chấm công của khoa/phòng <paramref name="departmentId"/> (null:
    /// mọi khoa/phòng), chỉ ô của người còn trên bảng, kèm khoa/phòng của bảng (dashboard chấm công, quyết định 89).
    /// </summary>
    Task<IReadOnlyList<AttendanceSheetMark>> ListMarksAsync(Guid? departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Tài khoản chưa xóa theo mã (kể cả đã ngưng sử dụng: dòng cũ của bảng vẫn hiện tên).</summary>
    Task<IReadOnlyList<AttendanceStaff>> ListStaffAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Đơn nghỉ phép năm đã duyệt của các tài khoản có ngày nghỉ trùng khoảng.</summary>
    Task<IReadOnlyList<AttendanceLeave>> ListApprovedLeavesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Ô lịch trực đã duyệt (quyết định 81c) của các tài khoản trong khoảng ngày, lịch duyệt trước đứng trước (trùng ngày thì lịch duyệt
    /// sau ghi đè khi điền bảng chấm công).
    /// </summary>
    Task<IReadOnlyList<AttendanceDutyDay>> ListApprovedDutiesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Xác nhận công của các tài khoản trong khoảng ngày.</summary>
    Task<IReadOnlyList<AttendanceConfirmation>> ListConfirmationsAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void AddConfirmation(AttendanceConfirmation confirmation);

    /// <summary>Đề nghị sửa công (theo dõi thay đổi).</summary>
    Task<AttendanceCorrection?> GetCorrectionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Đề nghị sửa công theo điều kiện, mới nhất trước.</summary>
    Task<IReadOnlyList<AttendanceCorrection>> ListCorrectionsAsync(AttendanceCorrectionSearch search, CancellationToken cancellationToken);

    void AddCorrection(AttendanceCorrection correction);
}

/// <summary>Điều kiện tìm đề nghị sửa công; điều kiện để trống là không lọc.</summary>
public sealed record AttendanceCorrectionSearch(
    Guid? UserId = null,
    IReadOnlyCollection<Guid>? DepartmentIds = null,
    AttendanceCorrectionStatus? Status = null,
    DateOnly? From = null,
    DateOnly? To = null);

/// <summary>Một nhân viên trên bảng chấm công.</summary>
public sealed record AttendanceStaff(Guid UserId, string FullName, string? Title, Guid? DepartmentId);

/// <summary>Ô người chấm công đã ghi và khoa/phòng của bảng chấm công chứa ô đó.</summary>
public sealed record AttendanceSheetMark(Guid DepartmentId, AttendanceMark Mark);

/// <summary>Tóm tắt một bảng chấm công trong danh sách của Phòng TCCB.</summary>
public sealed record AttendanceSheetSummary(
    Guid Id,
    Guid DepartmentId,
    AttendanceSheetStatus Status,
    int MemberCount,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    string? ReturnReason);

/// <summary>
/// Tham số chấm công (Cấu hình hệ thống, khóa <c>Attendance.*</c>): ngày bắt đầu kỳ; ngày bắt đầu tính công theo điểm danh vào/ra
/// (quyết định 81b, trống là chưa dùng điểm danh).
/// </summary>
public sealed record AttendanceSettings(int PeriodStartDay, DateOnly? PunchFromDate = null)
{
    public const string KeyPrefix = SettingKeys.AttendancePrefix;

    public const string PeriodStartDayKey = KeyPrefix + "PeriodStartDay";

    public const string PunchFromDateKey = KeyPrefix + "PunchFromDate";

    public const string UpdatedByKey = KeyPrefix + "UpdatedBy";

    /// <summary>Dạng lưu ngày bắt đầu tính công theo điểm danh.</summary>
    public const string DateFormat = "yyyy-MM-dd";

    public static AttendanceSettings Default { get; } = new(AttendanceCalendar.DefaultPeriodStartDay);

    /// <summary>Đọc từ cấu hình hệ thống; thiếu hoặc sai dạng thì dùng mặc định.</summary>
    public static AttendanceSettings Read(IEnumerable<SystemSetting> stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var all = stored.ToList();
        var raw = all.FirstOrDefault(s => s.Key == PeriodStartDayKey)?.Value;
        var startDay = int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var day)
            && day is >= AttendanceCalendar.MinPeriodStartDay and <= AttendanceCalendar.MaxPeriodStartDay
            ? day
            : Default.PeriodStartDay;
        var punchFrom = DateOnly.TryParseExact(
            all.FirstOrDefault(s => s.Key == PunchFromDateKey)?.Value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : (DateOnly?)null;
        return new AttendanceSettings(startDay, punchFrom);
    }
}
