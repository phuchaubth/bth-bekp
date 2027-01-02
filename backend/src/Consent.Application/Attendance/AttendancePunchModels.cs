using System.Security.Cryptography;
using System.Text;
using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Kho dữ liệu điểm danh vào/ra (quyết định 81b).</summary>
public interface IAttendancePunchRepository
{
    /// <summary>Các cơ sở (theo dõi thay đổi), theo thứ tự rồi tên.</summary>
    Task<IReadOnlyList<AttendanceCampus>> ListCampusesAsync(CancellationToken cancellationToken);

    void AddCampus(AttendanceCampus campus);

    void RemoveCampus(AttendanceCampus campus);

    /// <summary>Cài đặt chấm công của các khoa/phòng đã khai báo (theo dõi thay đổi).</summary>
    Task<IReadOnlyList<AttendanceDepartmentRule>> ListDepartmentRulesAsync(CancellationToken cancellationToken);

    void AddDepartmentRule(AttendanceDepartmentRule rule);

    /// <summary>Người được miễn điểm danh (theo dõi thay đổi).</summary>
    Task<IReadOnlyList<AttendanceExemption>> ListExemptionsAsync(CancellationToken cancellationToken);

    void AddExemption(AttendanceExemption exemption);

    void RemoveExemption(AttendanceExemption exemption);

    /// <summary>Điện thoại đăng ký theo điều kiện (theo dõi thay đổi), mới đăng ký trước.</summary>
    Task<IReadOnlyList<AttendanceDevice>> ListDevicesAsync(AttendanceDeviceSearch search, CancellationToken cancellationToken);

    Task<AttendanceDevice?> GetDeviceAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Điện thoại có mã băm khóa này (khóa điện thoại gửi kèm khi điểm danh).</summary>
    Task<AttendanceDevice?> FindDeviceAsync(string tokenHash, CancellationToken cancellationToken);

    void AddDevice(AttendanceDevice device);

    /// <summary>Lượt điểm danh của các tài khoản trong khoảng ngày (cả hai đầu), theo thời điểm.</summary>
    Task<IReadOnlyList<AttendancePunch>> ListPunchesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void AddPunch(AttendancePunch punch);

    /// <summary>Số thứ tự lớn nhất của mã QR đã dùng trong bước (quyết định 94); <c>null</c> khi chưa dùng mã nào.</summary>
    Task<int?> MaxUsedQrSeqAsync(AttendanceQrKind kind, Guid scopeId, long step, CancellationToken cancellationToken);

    /// <summary>Mã QR (loại, đối tượng, bước, số thứ tự) đã được dùng.</summary>
    Task<bool> IsQrUsedAsync(AttendanceQrKind kind, Guid scopeId, long step, int seq, CancellationToken cancellationToken);

    /// <summary>Ghi mã QR đã dùng; lưu cùng lượt điểm danh. Trùng mã (người khác vừa dùng) thì lưu báo xung đột.</summary>
    void AddQrUse(AttendanceQrUse use);

    /// <summary>Giải trình theo điều kiện, mới nhất trước.</summary>
    Task<IReadOnlyList<AttendanceExplanation>> ListExplanationsAsync(AttendanceExplanationSearch search, CancellationToken cancellationToken);

    Task<AttendanceExplanation?> GetExplanationAsync(Guid id, CancellationToken cancellationToken);

    void AddExplanation(AttendanceExplanation explanation);
}

/// <summary>Điều kiện tìm điện thoại; điều kiện để trống là không lọc.</summary>
public sealed record AttendanceDeviceSearch(Guid? UserId = null, IReadOnlyCollection<AttendanceDeviceStatus>? Statuses = null);

/// <summary>Điều kiện tìm giải trình; điều kiện để trống là không lọc.</summary>
public sealed record AttendanceExplanationSearch(
    IReadOnlyCollection<Guid>? UserIds = null,
    IReadOnlyCollection<Guid>? DepartmentIds = null,
    AttendanceExplanationStatus? Status = null,
    DateOnly? From = null,
    DateOnly? To = null);

/// <summary>Dựng sổ điểm danh (quyết định 81b) cho các nhân viên trong khoảng ngày: lịch theo khoa/phòng chính, người được miễn, lượt điểm danh.</summary>
internal static class AttendancePunchPlans
{
    public static async Task<AttendancePunchBook> BookAsync(
        IAttendancePunchRepository punches,
        DateOnly? punchFromDate,
        IReadOnlyCollection<AttendanceStaff> staff,
        DateOnly from,
        DateOnly to,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        var rules = (await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.DepartmentId);
        var exempt = (await punches.ListExemptionsAsync(cancellationToken).ConfigureAwait(false)).Select(e => e.UserId).ToHashSet();
        var plans = staff
            .GroupBy(s => s.UserId)
            .ToDictionary(g => g.Key, g => new AttendanceMemberPlan(Schedule(g.First().DepartmentId, campuses, rules), exempt.Contains(g.Key)));
        var times = staff.Count == 0
            ? []
            : (await punches.ListPunchesAsync([.. plans.Keys], from, to, cancellationToken).ConfigureAwait(false)).Select(p => p.ToTime());
        return new AttendancePunchBook(punchFromDate, today, plans, times);
    }

    /// <summary>
    /// Lịch làm việc theo khoa/phòng chính: cơ sở khoa/phòng được gán (chưa gán hoặc cơ sở đã xóa thì cơ sở đầu danh mục; chưa có cơ sở
    /// nào thì giờ mặc định), thứ Bảy theo khoa/phòng (chưa khai báo: không làm).
    /// </summary>
    public static AttendanceWorkSchedule Schedule(
        Guid? departmentId,
        IReadOnlyList<AttendanceCampus> campuses,
        IReadOnlyDictionary<Guid, AttendanceDepartmentRule> rules)
    {
        var rule = departmentId is { } d ? rules.GetValueOrDefault(d) : null;
        var campus = CampusOf(rule, campuses);
        return new AttendanceWorkSchedule(campus?.Hours ?? AttendanceWorkHours.Default, rule?.Saturday ?? AttendanceSaturday.None);
    }

    public static AttendanceCampus? CampusOf(AttendanceDepartmentRule? rule, IReadOnlyList<AttendanceCampus> campuses) =>
        (rule?.CampusId is { } id ? campuses.FirstOrDefault(c => c.Id == id) : null) ?? campuses.FirstOrDefault();
}

/// <summary>Khóa cấp cho điện thoại đăng ký điểm danh: chuỗi ngẫu nhiên 256 bit; chỉ lưu mã băm SHA-256.</summary>
internal static class AttendanceDeviceTokens
{
    /// <summary>Độ dài tối đa khóa nhận từ điện thoại (khóa phần mềm cấp dài 43 ký tự).</summary>
    public const int MaxLength = 100;

    public static string Create() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    /// <summary>Khóa đúng dạng (chữ, số, "-", "_"); khóa sai dạng coi như không có.</summary>
    public static string? Normalize(string? token)
    {
        var trimmed = token?.Trim();
        return trimmed is { Length: > 0 and <= MaxLength } && trimmed.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? trimmed : null;
    }
}
