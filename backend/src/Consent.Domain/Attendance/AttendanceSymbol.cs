using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Ký hiệu chấm công (quyết định 81): mã ghi vào ô nửa ngày của bảng chấm công, tên, nhóm cột tổng (<see cref="AttendanceCategory"/>).
/// Ký hiệu trực có biến thể theo loại ngày (T ngày thường, T1 cuối tuần, T2 ngày lễ): cùng <see cref="Family"/>, khác
/// <see cref="DayKind"/>; khi ghi ô, phần mềm tự đổi sang biến thể đúng ngày. Mã không đổi sau khi tạo (ô đã ghi giữ mã), không
/// trùng (không phân biệt chữ hoa, chữ thường). Danh mục mặc định theo trang Ký hiệu của mẫu bảng chấm công bệnh viện.
/// </summary>
public sealed class AttendanceSymbol : Entity, IAuditableEntity
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 200;

    private AttendanceSymbol(Guid id)
        : base(id)
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public AttendanceCategory Category { get; private set; }

    /// <summary>Làm việc có độc hại (ĐH): đếm vào ngày công hưởng phụ cấp độc hại.</summary>
    public bool Hazard { get; private set; }

    /// <summary>Mã gốc của nhóm biến thể theo ngày (T cho T, T1, T2); null là ký hiệu không có biến thể.</summary>
    public string? Family { get; private set; }

    public AttendanceDayKind DayKind { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>
    /// Mức hưởng thu nhập tăng thêm đề xuất cho người nghỉ ký hiệu này cả kỳ, không trừ ngày (quyết định 81e: mặc định thai sản TS,
    /// dưỡng sức DS, đi học không làm việc H1 là 0,5 tức 50%); null là không áp dụng. Chỉ ký hiệu thuộc nhóm không tính thu nhập tăng
    /// thêm (<see cref="NotCountedForBonus"/>) mới có; đổi sang nhóm khác thì bỏ.
    /// </summary>
    public decimal? FullPeriodBonusRate { get; private set; }

    /// <summary>Thuộc nhóm cộng vào cột "Tổng ngày công không tính TNTT" (đi học không làm việc, nghỉ không lương, hưởng BHXH).</summary>
    public bool NotCountedForBonus => IsNotCountedForBonus(Category);

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static AttendanceSymbol Create(
        string? code,
        string? name,
        AttendanceCategory category,
        bool hazard,
        string? family,
        AttendanceDayKind dayKind,
        int sortOrder,
        DateTimeOffset nowUtc,
        Guid? id = null,
        decimal? fullPeriodBonusRate = null)
    {
        var symbol = new AttendanceSymbol(id ?? Guid.CreateVersion7())
        {
            Code = NormalizeCode(code) ?? throw new DomainException(CodeInvalidMessage),
            IsActive = true,
            CreatedAtUtc = nowUtc,
        };
        symbol.Set(name, category, hazard, family, dayKind, sortOrder, nowUtc);
        symbol.SetFullPeriodBonusRate(fullPeriodBonusRate, nowUtc);
        return symbol;
    }

    /// <summary>Nhóm cột tổng cộng vào "Tổng ngày công không tính TNTT" (cột BV = BR + BT + BU của mẫu).</summary>
    public static bool IsNotCountedForBonus(AttendanceCategory category) =>
        category is AttendanceCategory.StudyNoWork or AttendanceCategory.UnpaidLeave or AttendanceCategory.SocialInsurance;

    public const string FullPeriodRateCategoryMessage =
        "Chỉ ký hiệu thuộc nhóm không tính thu nhập tăng thêm (đi học không làm việc, nghỉ không lương, hưởng BHXH) mới đặt được mức hưởng khi nghỉ cả kỳ.";

    /// <summary>Đặt mức hưởng thu nhập tăng thêm khi nghỉ ký hiệu này cả kỳ (null là không áp dụng).</summary>
    public void SetFullPeriodBonusRate(decimal? rate, DateTimeOffset nowUtc)
    {
        if (rate is { } value)
        {
            if (!NotCountedForBonus)
            {
                throw new DomainException(FullPeriodRateCategoryMessage);
            }

            IncomeBonus.EnsureRate(value, "Mức hưởng khi nghỉ cả kỳ");
        }

        if (FullPeriodBonusRate != rate)
        {
            FullPeriodBonusRate = rate;
            UpdatedAtUtc = nowUtc;
        }
    }

    public void Update(
        string? name,
        AttendanceCategory category,
        bool hazard,
        string? family,
        AttendanceDayKind dayKind,
        int sortOrder,
        bool isActive,
        DateTimeOffset nowUtc)
    {
        Set(name, category, hazard, family, dayKind, sortOrder, nowUtc);
        IsActive = isActive;
    }

    public const string CodeInvalidMessage = "Mã ký hiệu gồm chữ (có thể có dấu), chữ số, tối đa 10 ký tự, không có khoảng trắng.";

    public const string NameRequiredMessage = "Nhập tên ký hiệu.";

    public const string FamilyInvalidMessage = "Mã gốc của biến thể gồm chữ, chữ số, tối đa 10 ký tự.";

    public const string DayKindNeedsFamilyMessage = "Chọn loại ngày cho ký hiệu có biến thể theo ngày (nhập mã gốc).";

    /// <summary>Mã đã cắt khoảng trắng hai đầu; null khi rỗng hoặc có ký tự không phải chữ, chữ số.</summary>
    public static string? NormalizeCode(string? code)
    {
        var value = code?.Trim().Normalize(System.Text.NormalizationForm.FormC);
        if (string.IsNullOrEmpty(value) || value.Length > CodeMaxLength || !value.All(char.IsLetterOrDigit))
        {
            return null;
        }

        return value;
    }

    /// <summary>Hai mã ký hiệu trùng nhau: không phân biệt chữ hoa, chữ thường (như COUNTIF của Excel).</summary>
    public static bool SameCode(string? a, string? b) =>
        a is not null && b is not null
        && string.Equals(a.Normalize(System.Text.NormalizationForm.FormC), b.Normalize(System.Text.NormalizationForm.FormC), StringComparison.OrdinalIgnoreCase);

    private void Set(
        string? name,
        AttendanceCategory category,
        bool hazard,
        string? family,
        AttendanceDayKind dayKind,
        int sortOrder,
        DateTimeOffset nowUtc)
    {
        var trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName))
        {
            throw new DomainException(NameRequiredMessage);
        }

        if (trimmedName.Length > NameMaxLength)
        {
            throw new DomainException($"Tên ký hiệu tối đa {NameMaxLength} ký tự.");
        }

        if (!Enum.IsDefined(category) || !Enum.IsDefined(dayKind))
        {
            throw new DomainException("Nhóm hoặc loại ngày của ký hiệu không hợp lệ.");
        }

        string? normalizedFamily = null;
        if (!string.IsNullOrWhiteSpace(family))
        {
            normalizedFamily = NormalizeCode(family) ?? throw new DomainException(FamilyInvalidMessage);
            if (dayKind == AttendanceDayKind.Any)
            {
                throw new DomainException(DayKindNeedsFamilyMessage);
            }
        }
        else
        {
            dayKind = AttendanceDayKind.Any;
        }

        Name = trimmedName;
        Category = category;
        if (!IsNotCountedForBonus(category))
        {
            FullPeriodBonusRate = null;
        }

        Hazard = hazard;
        Family = normalizedFamily;
        DayKind = dayKind;
        SortOrder = sortOrder;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Một dòng của danh mục mặc định (trang Ký hiệu của mẫu bảng chấm công).</summary>
    public sealed record Default(
        Guid Id,
        string Code,
        string Name,
        AttendanceCategory Category,
        bool Hazard = false,
        string? Family = null,
        AttendanceDayKind DayKind = AttendanceDayKind.Any,
        decimal? FullPeriodBonusRate = null);

    /// <summary>
    /// Danh mục mặc định theo trang Ký hiệu của mẫu bảng chấm công bệnh viện, theo thứ tự trang Ký hiệu. Migration
    /// <c>AddAttendance</c> ghi đúng các dòng này, <c>AddIncomeBonus</c> đặt mức hưởng khi nghỉ cả kỳ (test tích hợp so khớp). Thứ tự
    /// hiển thị là thứ tự trong danh sách.
    /// </summary>
    public static IReadOnlyList<Default> Defaults { get; } =
    [
        new(Seed(1), "N", "Trực ca 1: 12g/12g ngày thường", AttendanceCategory.DutyShift, Family: "N", DayKind: AttendanceDayKind.Weekday),
        new(Seed(2), "N1", "Trực ca 1: 12g/12g ngày cuối tuần", AttendanceCategory.DutyShift, Family: "N", DayKind: AttendanceDayKind.Weekend),
        new(Seed(3), "N2", "Trực ca 1: 12g/12g ngày lễ", AttendanceCategory.DutyShift, Family: "N", DayKind: AttendanceDayKind.Holiday),
        new(Seed(4), "Đ", "Trực ca 2: 12g/12g ngày thường", AttendanceCategory.DutyShift, Family: "Đ", DayKind: AttendanceDayKind.Weekday),
        new(Seed(5), "Đ1", "Trực ca 2: 12g/12g ngày cuối tuần", AttendanceCategory.DutyShift, Family: "Đ", DayKind: AttendanceDayKind.Weekend),
        new(Seed(6), "Đ2", "Trực ca 2: 12g/12g ngày lễ", AttendanceCategory.DutyShift, Family: "Đ", DayKind: AttendanceDayKind.Holiday),
        new(Seed(7), "T", "Trực 24g/24g ngày thường", AttendanceCategory.Duty24, Family: "T", DayKind: AttendanceDayKind.Weekday),
        new(Seed(8), "T1", "Trực 24g/24g ngày cuối tuần", AttendanceCategory.Duty24, Family: "T", DayKind: AttendanceDayKind.Weekend),
        new(Seed(9), "T2", "Trực 24g/24g ngày lễ", AttendanceCategory.Duty24, Family: "T", DayKind: AttendanceDayKind.Holiday),
        new(Seed(10), "HC", "Trực hành chánh thứ 7, Chủ nhật", AttendanceCategory.DutyShift, Family: "HC", DayKind: AttendanceDayKind.Weekend),
        new(Seed(11), "HC1", "Trực hành chánh ngày lễ", AttendanceCategory.DutyShift, Family: "HC", DayKind: AttendanceDayKind.Holiday),
        new(Seed(12), "T16", "Trực từ 16g hôm nay (ngày chấm công) đến 08g00 hôm sau", AttendanceCategory.DutyShift),
        new(Seed(13), "X", "Đi làm hành chính ngày thường", AttendanceCategory.TimeWork),
        new(Seed(14), "H", "Đi học có tham gia công tác", AttendanceCategory.PaidOther),
        new(Seed(15), "H1", "Đi học KHÔNG tham gia công tác", AttendanceCategory.StudyNoWork, FullPeriodBonusRate: HalfRate),
        new(Seed(16), "ĐH", "Làm việc có độc hại (không thường xuyên)", AttendanceCategory.TimeWork, Hazard: true),
        new(Seed(17), "CK", "Chuyển khoa", AttendanceCategory.NotCounted),
        new(Seed(18), "B", "Nghỉ bù trực 24/24", AttendanceCategory.CompensatoryRest),
        new(Seed(19), "B1", "Nghỉ bù trực 12/24", AttendanceCategory.CompensatoryRest),
        new(Seed(20), "BL", "Nghỉ bù trực bù lễ", AttendanceCategory.CompensatoryRest),
        new(Seed(21), "L", "Nghỉ lễ", AttendanceCategory.PaidOther),
        new(Seed(22), "CT", "Đi công tác", AttendanceCategory.PaidOther),
        new(Seed(23), "HN", "Hội nghị", AttendanceCategory.PaidOther),
        new(Seed(24), "P", "Phép năm", AttendanceCategory.PaidPersonalLeave),
        new(Seed(25), "Pdd", "Phép đi đường", AttendanceCategory.PaidPersonalLeave),
        new(Seed(26), "Pc", "Phép cưới (bản thân cưới, con cưới)", AttendanceCategory.PaidPersonalLeave),
        new(Seed(27), "Ptg", "Phép tang (tứ thân phụ mẫu, vợ chồng hoặc con mất)", AttendanceCategory.PaidPersonalLeave),
        new(Seed(28), "NKL", "Nghỉ không hưởng lương", AttendanceCategory.UnpaidLeave),
        new(Seed(29), "O", "Nghỉ ốm hưởng BHXH (bản thân ốm)", AttendanceCategory.SocialInsurance),
        new(Seed(30), "CO", "Nghỉ ốm hưởng BHXH (con ốm, ...)", AttendanceCategory.SocialInsurance),
        new(Seed(31), "TS", "Nghỉ thai sản hưởng BHXH", AttendanceCategory.SocialInsurance, FullPeriodBonusRate: HalfRate),
        new(Seed(32), "DS", "Nghỉ dưỡng sức hưởng BHXH", AttendanceCategory.SocialInsurance, FullPeriodBonusRate: HalfRate),
        new(Seed(33), "KT", "Khám thai", AttendanceCategory.SocialInsurance),
    ];

    /// <summary>Tạo các ký hiệu mặc định (test, dữ liệu mẫu); thứ tự hiển thị theo danh sách.</summary>
    public static IReadOnlyList<AttendanceSymbol> CreateDefaults(DateTimeOffset nowUtc) =>
        [.. Defaults.Select((d, i) => Create(d.Code, d.Name, d.Category, d.Hazard, d.Family, d.DayKind, (i + 1) * 10, nowUtc, d.Id, d.FullPeriodBonusRate))];

    /// <summary>Mức hưởng mặc định khi nghỉ cả kỳ thai sản, dưỡng sức, đi học không làm việc: 50%.</summary>
    private const decimal HalfRate = 0.5m;

    private static Guid Seed(int number) => Guid.Parse($"01938a00-0000-7000-8000-{number:D12}");
}
