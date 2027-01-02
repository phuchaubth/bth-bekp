using System.Globalization;
using Consent.Application.ConsentForms;
using Consent.Domain.Common;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Personnel;

/// <summary>Dựng hồ sơ, số phép, câu báo lỗi dùng chung cho các dịch vụ nghỉ phép (quyết định 78).</summary>
internal static class LeaveDtos
{
    public static EmployeeProfileDto Profile(StaffMember member, EmployeeProfile? profile) => new(
        member.UserId,
        member.UserName,
        member.FullName,
        member.Title,
        member.DepartmentId,
        member.DepartmentName,
        profile?.EmployeeCode,
        profile?.Position,
        profile?.JobTitle,
        profile?.HireDate,
        profile?.AnnualLeaveDays ?? EmployeeProfile.DefaultAnnualLeaveDays,
        profile?.LeaveTrack ?? LeaveTrack.Staff,
        profile is not null);

    /// <summary>Số phép của một người trong năm từ hồ sơ, số Phòng TCCB chốt và các đơn của người đó.</summary>
    public static LeaveBalanceDto Balance(int year, EmployeeProfile? profile, LeaveEntitlement? entitlement, IEnumerable<LeaveRequest> requests)
    {
        var suggested = LeavePolicy.SuggestedDays(year, profile?.HireDate, profile?.AnnualLeaveDays ?? EmployeeProfile.DefaultAnnualLeaveDays);
        var total = entitlement?.Days ?? suggested;
        var inYear = requests.Where(r => r.Year == year).ToList();
        var used = inYear.Where(r => r.Status == LeaveStatus.Approved).Sum(r => r.Days);
        var pending = inYear.Where(r => r.IsPending).Sum(r => r.Days);
        return new LeaveBalanceDto(year, total, suggested, entitlement is not null, entitlement?.Note, used, pending, total - used);
    }

    public static DateOnly VietnamDate(DateTimeOffset utc) => DateOnly.FromDateTime(utc.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    public static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    public static bool ValidYear(int year) => year is >= LeavePolicy.MinYear and <= LeavePolicy.MaxYear;

    /// <summary>Lỗi của thực thể gắn vào ô tương ứng trên giao diện (theo đầu câu báo); còn lại là lỗi nghiệp vụ.</summary>
    public static Error FieldError(DomainException exception)
    {
        (string Prefix, string Field)[] fields =
        [
            ("Đến ngày", "toDate"), ("Mỗi đơn chỉ nghỉ trong một năm", "toDate"), ("Thời gian nghỉ", "fromDate"), ("Số ngày nghỉ", "days"),
            ("Lý do nghỉ phép", "reason"), ("Lý do hủy", "reason"), ("Ý kiến", "note"), ("Lý do không đồng ý", "note"),
            ("Mã nhân viên", "employeeCode"), ("Vị trí", "position"), ("Chức vụ", "jobTitle"), ("Ngày vào làm", "hireDate"),
            ("Số ngày phép năm", "annualLeaveDays"), ("Chọn đối tượng", "leaveTrack"), ("Số phép năm", "days"), ("Ghi chú", "note"),
        ];
        var match = fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : Error.BusinessRule("leave.rule", exception.Message);
    }
}
