using System.Globalization;
using Consent.Domain.Attendance;
using Consent.Domain.Settings;

namespace Consent.Application.Attendance;

/// <summary>Kho đề nghị làm thêm giờ (quyết định 81d).</summary>
public interface IOvertimeRepository
{
    /// <summary>Đề nghị theo mã (theo dõi thay đổi).</summary>
    Task<OvertimeRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Đề nghị theo điều kiện (theo dõi thay đổi), theo ngày rồi giờ bắt đầu.</summary>
    Task<IReadOnlyList<OvertimeRequest>> ListAsync(OvertimeSearch search, CancellationToken cancellationToken);

    void Add(OvertimeRequest request);
}

/// <summary>Điều kiện tìm đề nghị làm thêm giờ; điều kiện để trống là không lọc. Ngày tính theo ngày của đề nghị.</summary>
public sealed record OvertimeSearch(
    IReadOnlyCollection<Guid>? Ids = null,
    IReadOnlyCollection<Guid>? UserIds = null,
    IReadOnlyCollection<Guid>? DepartmentIds = null,
    IReadOnlyCollection<OvertimeStatus>? Statuses = null,
    DateOnly? From = null,
    DateOnly? To = null);

/// <summary>Dựng PDF bảng tổng hợp làm thêm giờ (tầng Infrastructure).</summary>
public interface IOvertimeSummaryPdfRenderer
{
    byte[] Render(OvertimeSummaryDocument document);
}

/// <summary>Ghi bảng tổng hợp làm thêm giờ của một khoa/phòng ra Excel cùng khung bản in, có chỗ ký (tầng Infrastructure).</summary>
public interface IOvertimeSummaryWorkbookWriter
{
    byte[] Write(OvertimeSummaryDocument document);
}

/// <summary>
/// Bảng tổng hợp làm thêm giờ của một khoa/phòng để in (PDF A4 ngang) và xuất Excel cùng khung: mỗi người một dòng, giờ thanh toán theo
/// loại ngày và ban ngày, ban đêm, giờ nghỉ bù;
/// <paramref name="StatusText"/> in chữ đỏ khi bảng chưa chốt (còn đề nghị chờ duyệt, giờ tạm tính); <paramref name="Signers"/>: chức danh
/// ký cuối trang.
/// </summary>
public sealed record OvertimeSummaryDocument(
    string ParentAgency,
    string HospitalName,
    Settings.LogoImage? Logo,
    string Title,
    string Subtitle,
    string? StatusText,
    IReadOnlyList<OvertimeSummaryDocumentRow> Rows,
    OvertimeSummaryDocumentRow Totals,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Signers,
    string PrintedText);

/// <summary>
/// Một dòng in: số thứ tự, họ tên, chức danh, 6 cột giờ thanh toán (ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết; mỗi loại ban ngày, ban
/// đêm), cộng thanh toán, nghỉ bù, tổng cộng (số giờ thập phân, 2,75 là 2 giờ 45 phút; trống là không có giờ), ghi chú.
/// </summary>
public sealed record OvertimeSummaryDocumentRow(string Number, string FullName, string? Title, IReadOnlyList<decimal?> Hours, string? Note);

/// <summary>Đọc, ghi mức cảnh báo làm thêm giờ trong cấu hình hệ thống (khóa <c>Attendance.Overtime*Hours</c>).</summary>
internal static class OvertimeSettings
{
    public const string WorkdayKey = AttendanceSettings.KeyPrefix + "OvertimeWorkdayHours";

    public const string RestDayKey = AttendanceSettings.KeyPrefix + "OvertimeRestDayHours";

    public const string MonthKey = AttendanceSettings.KeyPrefix + "OvertimeMonthHours";

    public const string YearKey = AttendanceSettings.KeyPrefix + "OvertimeYearHours";

    /// <summary>Mức đã lưu; thiếu, sai dạng hoặc ngoài khoảng cho phép thì dùng mức mặc định của mức đó.</summary>
    public static OvertimeLimits Read(IEnumerable<SystemSetting> stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var all = stored.ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        var defaults = OvertimeLimits.Default;
        return new OvertimeLimits(
            Hours(all, WorkdayKey, OvertimeLimits.MaxDayHours, defaults.WorkdayHours),
            Hours(all, RestDayKey, OvertimeLimits.MaxDayHours, defaults.RestDayHours),
            Hours(all, MonthKey, OvertimeLimits.MaxMonthHours, defaults.MonthHours),
            Hours(all, YearKey, OvertimeLimits.MaxYearHours, defaults.YearHours));
    }

    public static IEnumerable<KeyValuePair<string, string>> Values(OvertimeLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        yield return new(WorkdayKey, limits.WorkdayHours.ToString(CultureInfo.InvariantCulture));
        yield return new(RestDayKey, limits.RestDayHours.ToString(CultureInfo.InvariantCulture));
        yield return new(MonthKey, limits.MonthHours.ToString(CultureInfo.InvariantCulture));
        yield return new(YearKey, limits.YearHours.ToString(CultureInfo.InvariantCulture));
    }

    private static int Hours(Dictionary<string, string> all, string key, int max, int fallback) =>
        all.TryGetValue(key, out var raw)
        && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours)
        && hours >= 1 && hours <= max
            ? hours
            : fallback;
}

/// <summary>
/// Người duyệt làm thêm giờ của từng khoa/phòng (quyết định 81d): tài khoản đang sử dụng có quyền
/// <see cref="Domain.Authorization.Permissions.OvertimeApprove"/> (vai trò Trưởng khoa, kể cả vai trò Quản trị hệ thống) và khoa/phòng
/// đó trong các khoa/phòng của tài khoản. Làm thêm giờ của chính những người này, hoặc của khoa/phòng chưa có ai như vậy, do Ban Giám đốc
/// duyệt.
/// </summary>
internal sealed class OvertimeHeads(IEnumerable<(Guid UserId, Guid DepartmentId)> pairs)
{
    private readonly HashSet<(Guid UserId, Guid DepartmentId)> _pairs = [.. pairs];

    public bool IsHead(Guid userId, Guid departmentId) => _pairs.Contains((userId, departmentId));

    public bool HasHead(Guid departmentId) => _pairs.Any(p => p.DepartmentId == departmentId);

    public OvertimeApprovalLevel LevelOf(Guid userId, Guid departmentId) =>
        IsHead(userId, departmentId) || !HasHead(departmentId) ? OvertimeApprovalLevel.Director : OvertimeApprovalLevel.Department;
}
