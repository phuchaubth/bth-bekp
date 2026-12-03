using System.Text.RegularExpressions;
using Consent.Domain.Attendance;
using Consent.Domain.Common;

namespace Consent.Domain.Personnel;

/// <summary>
/// Hồ sơ nhân viên do Phòng Tổ chức cán bộ ghi (quyết định 78): mã nhân viên, vị trí, chức vụ, ngày vào làm (in lên Đơn xin nghỉ phép
/// năm), số ngày phép năm cơ bản và đối tượng duyệt nghỉ phép. Mỗi tài khoản một hồ sơ; tài khoản chưa có hồ sơ dùng giá trị mặc định
/// (12 ngày phép, viên chức, người lao động). Dùng chung cho các phân hệ nhân sự sau này (chấm công). Phần thu nhập tăng thêm (quyết
/// định 81e: Mã TCKT, mức hưởng, ngày nghỉ việc, nhóm riêng) do Phòng TCCB ghi ở trang Thu nhập tăng thêm.
/// </summary>
public sealed partial class EmployeeProfile : Entity, IAuditableEntity
{
    public const int EmployeeCodeMaxLength = 20;
    public const int PositionMaxLength = 100;
    public const int JobTitleMaxLength = 100;
    public const int FinanceCodeMaxLength = 20;

    /// <summary>Số ngày phép năm của người làm công việc trong điều kiện bình thường (Bộ luật Lao động 2019, điều 113).</summary>
    public const int DefaultAnnualLeaveDays = 12;

    public const int MinAnnualLeaveDays = 1;
    public const int MaxAnnualLeaveDays = 30;

    private static readonly DateOnly EarliestHireDate = new(1950, 1, 1);

    private EmployeeProfile(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>Mã nhân viên (in hoa), không trùng giữa các hồ sơ.</summary>
    public string? EmployeeCode { get; private set; }

    /// <summary>Vị trí việc làm, ví dụ "Điều dưỡng hạng IV".</summary>
    public string? Position { get; private set; }

    /// <summary>Chức vụ, ví dụ "Điều dưỡng trưởng khoa".</summary>
    public string? JobTitle { get; private set; }

    public DateOnly? HireDate { get; private set; }

    /// <summary>Số ngày phép năm cơ bản: 12, 14 hoặc 16 ngày theo điều kiện lao động (chưa cộng thâm niên).</summary>
    public int AnnualLeaveDays { get; private set; }

    public LeaveTrack LeaveTrack { get; private set; }

    /// <summary>Mã nhân viên ở Phòng Tài chính kế toán (Mã TCKT, in hoa): cột Mã TCKT của trang TH1, TH2; không trùng giữa các hồ sơ.</summary>
    public string? FinanceCode { get; private set; }

    /// <summary>Mức hưởng thu nhập tăng thêm mặc định: 1 (bác sĩ hợp đồng thường 0,7); Phòng TCCB sửa được từng tháng.</summary>
    public decimal BonusRate { get; private set; } = IncomeBonus.DefaultRate;

    /// <summary>
    /// Ngày nghỉ việc: ngày đầu tiên không còn làm việc. Kỳ có ngày này vẫn có tên trên bảng thu nhập tăng thêm (ghi "Nghỉ việc từ …", không
    /// tính từ ngày này đến hết kỳ); từ kỳ sau không còn tên.
    /// </summary>
    public DateOnly? TerminationDate { get; private set; }

    /// <summary>Nhóm thu nhập tăng thêm riêng (ví dụ nhân viên hợp đồng); null là theo nhóm của khoa/phòng.</summary>
    public Guid? BonusGroupId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static EmployeeProfile Create(Guid userId, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Tài khoản không hợp lệ.");
        }

        return new EmployeeProfile(Guid.CreateVersion7())
        {
            UserId = userId,
            AnnualLeaveDays = DefaultAnnualLeaveDays,
            LeaveTrack = LeaveTrack.Staff,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
    }

    public void Update(
        string? employeeCode,
        string? position,
        string? jobTitle,
        DateOnly? hireDate,
        int annualLeaveDays,
        LeaveTrack leaveTrack,
        DateOnly today,
        DateTimeOffset nowUtc)
    {
        var code = NormalizeCode(employeeCode);
        if (code is not null && !CodePattern().IsMatch(code))
        {
            throw new DomainException($"Mã nhân viên: chữ cái không dấu, chữ số và các dấu - _ . /, tối đa {EmployeeCodeMaxLength} ký tự.");
        }

        var positionText = PersonnelText.Optional(position, PositionMaxLength, "Vị trí");
        var jobTitleText = PersonnelText.Optional(jobTitle, JobTitleMaxLength, "Chức vụ");
        if (hireDate is { } hired && (hired < EarliestHireDate || hired > today.AddYears(1)))
        {
            throw new DomainException("Ngày vào làm không hợp lệ.");
        }

        if (annualLeaveDays is < MinAnnualLeaveDays or > MaxAnnualLeaveDays)
        {
            throw new DomainException($"Số ngày phép năm từ {MinAnnualLeaveDays} đến {MaxAnnualLeaveDays} ngày.");
        }

        if (!Enum.IsDefined(leaveTrack))
        {
            throw new DomainException("Chọn đối tượng duyệt nghỉ phép.");
        }

        EmployeeCode = code;
        Position = positionText;
        JobTitle = jobTitleText;
        HireDate = hireDate;
        AnnualLeaveDays = annualLeaveDays;
        LeaveTrack = leaveTrack;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phần thu nhập tăng thêm của hồ sơ (Phòng TCCB, trang Thu nhập tăng thêm).</summary>
    public void UpdateBonus(
        string? financeCode,
        decimal bonusRate,
        DateOnly? terminationDate,
        Guid? bonusGroupId,
        DateOnly today,
        DateTimeOffset nowUtc)
    {
        var code = FinanceCodeOf(financeCode);
        IncomeBonus.EnsureRate(bonusRate, "Mức hưởng");
        if (terminationDate is { } left)
        {
            if (left < EarliestHireDate || left > today.AddYears(1))
            {
                throw new DomainException("Ngày nghỉ việc không hợp lệ.");
            }

            if (HireDate is { } hired && left <= hired)
            {
                throw new DomainException(TerminationBeforeHireMessage);
            }
        }

        if (bonusGroupId == Guid.Empty)
        {
            throw new DomainException("Nhóm thu nhập tăng thêm không hợp lệ.");
        }

        FinanceCode = code;
        BonusRate = bonusRate;
        TerminationDate = terminationDate;
        BonusGroupId = bonusGroupId;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Ghi Mã TCKT (nhập từ file Excel Mã nhân viên – Mã TCKT).</summary>
    public void SetFinanceCode(string? financeCode, DateTimeOffset nowUtc)
    {
        FinanceCode = FinanceCodeOf(financeCode);
        UpdatedAtUtc = nowUtc;
    }

    public const string TerminationBeforeHireMessage = "Ngày nghỉ việc phải sau ngày vào làm.";

    public const string FinanceCodeInvalidMessage = "Mã TCKT: chữ cái không dấu, chữ số và các dấu - _ . /, tối đa 20 ký tự.";

    /// <summary>Mã TCKT đã chuẩn hóa (in hoa); trống là null; sai dạng thì báo lỗi.</summary>
    public static string? FinanceCodeOf(string? value)
    {
        var code = NormalizeCode(value);
        return code is not null && !CodePattern().IsMatch(code) ? throw new DomainException(FinanceCodeInvalidMessage) : code;
    }

    /// <summary>Chuẩn hóa mã nhân viên do người dùng gõ: bỏ khoảng trắng hai đầu, chữ in hoa; trống là <c>null</c>.</summary>
    public static string? NormalizeCode(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._/-]{0,19}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
