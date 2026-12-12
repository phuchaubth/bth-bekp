using System.Text.RegularExpressions;
using Consent.Domain.Common;
using Consent.Domain.Patients;
using Consent.Domain.Personnel;

namespace Consent.Domain.SampleRegistrations;

/// <summary>Thông tin người bệnh khi lập hoặc sửa phiếu đăng ký (12 mục của mẫu, quyết định 118).</summary>
public sealed record SampleRegistrationDetails(
    string? FullName,
    Gender? Gender,
    DateOnly? DateOfBirth,
    string? Ethnicity,
    string? Religion,
    string? EducationLevel,
    string? CitizenId,
    string? HealthInsuranceNumber,
    string? Occupation,
    string? PermanentAddress,
    string? CurrentAddress,
    string? PhoneNumber);

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118, theo mẫu "Phiếu đăng ký thông tin người
/// bệnh" QT-KNGT/BM03 rút gọn): người bệnh không tới khám, đơn vị gửi mẫu lập phiếu trên web, máy tính bảng hoặc điện thoại trước
/// khi gửi mẫu; bệnh viện xem, in, xuất danh sách theo đơn vị. Không có chữ ký. Lập nhầm thì hủy có lý do (phiếu giữ lại, ghi người
/// hủy), không xóa. Số căn cước, số thẻ BHYT, số điện thoại lưu dạng bản mã.
/// </summary>
public sealed partial class SampleRegistration : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 30;
    public const int FullNameMaxLength = 200;
    public const int EthnicityMaxLength = 50;
    public const int ReligionMaxLength = 50;
    public const int EducationLevelMaxLength = 50;
    public const int CitizenIdMinLength = 6;
    public const int CitizenIdMaxLength = 20;
    public const int OccupationMaxLength = 100;
    public const int AddressMaxLength = 300;
    public const int PhoneNumberMaxLength = 20;
    public const int PhoneMinDigits = 8;
    public const int PhoneMaxDigits = 15;
    public const int CancelReasonMaxLength = 500;
    public const int ActorNameMaxLength = 200;

    /// <summary>Năm sinh sớm nhất nhận được (nhập nhầm năm).</summary>
    public const int MinBirthYear = 1900;

    /// <summary>Dân tộc có ô chọn riêng trên mẫu; dân tộc khác ghi rõ.</summary>
    public const string KinhEthnicity = "Kinh";

    /// <summary>Tôn giáo có ô chọn riêng trên mẫu (đúng thứ tự trên mẫu); tôn giáo khác ghi rõ.</summary>
    public static IReadOnlyList<string> ListedReligions { get; } = ["Phật giáo", "Không", "Thiên chúa giáo"];

    private SampleRegistration(Guid id)
        : base(id)
    {
    }

    /// <summary>Số phiếu, ví dụ <c>CLS-2026-000015</c>: đơn vị ghi kèm mẫu gửi tới để bệnh viện đối chiếu.</summary>
    public string Number { get; private set; } = string.Empty;

    public Guid SampleUnitId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public Gender Gender { get; private set; }

    public DateOnly DateOfBirth { get; private set; }

    /// <summary>"Kinh" hoặc dân tộc khác do người lập ghi rõ.</summary>
    public string Ethnicity { get; private set; } = string.Empty;

    /// <summary>Một trong <see cref="ListedReligions"/> hoặc tôn giáo khác do người lập ghi rõ.</summary>
    public string Religion { get; private set; } = string.Empty;

    public string? EducationLevel { get; private set; }

    /// <summary>Số căn cước, mã số định danh cá nhân (12 chữ số) hoặc số hộ chiếu.</summary>
    [SensitiveData]
    public string? CitizenId { get; private set; }

    [SensitiveData]
    public string? HealthInsuranceNumber { get; private set; }

    public string? Occupation { get; private set; }

    public string PermanentAddress { get; private set; } = string.Empty;

    public string? CurrentAddress { get; private set; }

    [SensitiveData]
    public string PhoneNumber { get; private set; } = string.Empty;

    public Guid CreatedByUserId { get; private set; }

    /// <summary>Họ tên người lập lúc lập phiếu (in trên phiếu, xuất trong danh sách).</summary>
    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public Guid? CancelledByUserId { get; private set; }

    public string? CancelledByName { get; private set; }

    public string? CancelReason { get; private set; }

    public bool IsCancelled => CancelledAtUtc is not null;

    /// <param name="today">Ngày hôm nay theo giờ Việt Nam: ngày sinh không được sau ngày này.</param>
    public static SampleRegistration Create(
        string number,
        Guid sampleUnitId,
        SampleRegistrationDetails details,
        Guid createdByUserId,
        string createdByName,
        DateTimeOffset nowUtc,
        DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Length > NumberMaxLength)
        {
            throw new DomainException("Số phiếu không hợp lệ.");
        }

        if (sampleUnitId == Guid.Empty)
        {
            throw new DomainException("Thiếu đơn vị gửi mẫu.");
        }

        if (createdByUserId == Guid.Empty)
        {
            throw new DomainException("Thiếu người lập phiếu.");
        }

        var registration = new SampleRegistration(Guid.CreateVersion7())
        {
            Number = number.Trim(),
            SampleUnitId = sampleUnitId,
            CreatedByUserId = createdByUserId,
            CreatedByName = PersonnelText.Clip(createdByName ?? string.Empty, ActorNameMaxLength),
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        registration.Apply(details, today);
        return registration;
    }

    /// <summary>Sửa thông tin người bệnh (đơn vị nhập sai). Phiếu đã hủy không sửa được.</summary>
    public void Update(SampleRegistrationDetails details, Guid userId, DateTimeOffset nowUtc, DateOnly today)
    {
        if (IsCancelled)
        {
            throw new DomainException("Phiếu đã hủy, không sửa được.");
        }

        Apply(details, today);
        UpdatedByUserId = userId;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Hủy phiếu lập nhầm, có lý do. Phiếu giữ lại (danh sách lọc được, xuất có ghi đã hủy), không sửa được nữa.</summary>
    public void Cancel(string? reason, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        if (IsCancelled)
        {
            throw new DomainException("Phiếu đã hủy.");
        }

        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người hủy phiếu.");
        }

        CancelReason = PersonnelText.RequiredMultiline(reason, CancelReasonMaxLength, "Lý do hủy");
        CancelledAtUtc = nowUtc;
        CancelledByUserId = userId;
        CancelledByName = PersonnelText.Clip(userName ?? string.Empty, ActorNameMaxLength);
        UpdatedByUserId = userId;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Số căn cước, số hộ chiếu đã chuẩn hóa để lưu và tra cứu: bỏ khoảng trắng, chữ in hoa; trống thì <c>null</c>.</summary>
    public static string? NormalizeCitizenId(string? value)
    {
        var text = string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        return text.Length == 0 ? null : text;
    }

    /// <summary>Từ khóa có dạng số căn cước hoặc số hộ chiếu (tìm phiếu theo số qua chỉ mục mù).</summary>
    public static bool LooksLikeCitizenId(string? value) =>
        NormalizeCitizenId(value) is { } text && CitizenIdRegex().IsMatch(text) && text.Any(char.IsAsciiDigit);

    private void Apply(SampleRegistrationDetails details, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(details);
        FullName = PersonnelText.Required(details.FullName, FullNameMaxLength, "Họ và tên");
        if (details.Gender is not { } gender || !Enum.IsDefined(gender))
        {
            throw new DomainException("Chọn giới tính.");
        }

        if (details.DateOfBirth is not { } dateOfBirth)
        {
            throw new DomainException("Nhập ngày sinh.");
        }

        if (dateOfBirth > today || dateOfBirth.Year < MinBirthYear)
        {
            throw new DomainException($"Ngày sinh phải từ năm {MinBirthYear} đến hôm nay.");
        }

        var ethnicity = PersonnelText.Required(details.Ethnicity, EthnicityMaxLength, "Dân tộc");
        var religion = PersonnelText.Required(details.Religion, ReligionMaxLength, "Tôn giáo");
        var citizenId = ValidCitizenId(details.CitizenId, dateOfBirth, gender);
        var healthInsurance = ValidHealthInsuranceNumber(details.HealthInsuranceNumber);
        var phone = ValidPhoneNumber(details.PhoneNumber);

        Gender = gender;
        DateOfBirth = dateOfBirth;
        Ethnicity = string.Equals(ethnicity, KinhEthnicity, StringComparison.OrdinalIgnoreCase) ? KinhEthnicity : ethnicity;
        Religion = ListedReligions.FirstOrDefault(r => string.Equals(r, religion, StringComparison.OrdinalIgnoreCase)) ?? religion;
        EducationLevel = PersonnelText.Optional(details.EducationLevel, EducationLevelMaxLength, "Trình độ văn hóa");
        CitizenId = citizenId;
        HealthInsuranceNumber = healthInsurance;
        Occupation = PersonnelText.Optional(details.Occupation, OccupationMaxLength, "Nghề nghiệp");
        PermanentAddress = PersonnelText.Required(details.PermanentAddress, AddressMaxLength, "Địa chỉ thường trú");
        CurrentAddress = PersonnelText.Optional(details.CurrentAddress, AddressMaxLength, "Chỗ ở hiện nay");
        PhoneNumber = phone;
    }

    /// <summary>
    /// 12 chữ số là số căn cước, mã số định danh cá nhân: kiểm tra mã tỉnh, năm sinh, giới tính như hồ sơ người bệnh. Có chữ là số hộ
    /// chiếu: chữ không dấu và chữ số (có ít nhất một chữ số, để tìm được theo số), từ <see cref="CitizenIdMinLength"/> đến
    /// <see cref="CitizenIdMaxLength"/> ký tự.
    /// </summary>
    private static string? ValidCitizenId(string? value, DateOnly dateOfBirth, Gender gender)
    {
        if (NormalizeCitizenId(value) is not { } text)
        {
            return null;
        }

        if (text.All(char.IsAsciiDigit))
        {
            if (text.Length != CitizenIdNumber.Length)
            {
                throw new DomainException("Số căn cước, mã số định danh cá nhân gồm 12 chữ số; số hộ chiếu thì nhập cả chữ và số.");
            }

            return CitizenIdNumber.CheckConsistency(text, dateOfBirth, gender) is { } error ? throw new DomainException(error) : text;
        }

        return LooksLikeCitizenId(text)
            ? text
            : throw new DomainException(
                $"Số hộ chiếu từ {CitizenIdMinLength} đến {CitizenIdMaxLength} ký tự, chỉ gồm chữ không dấu và chữ số (có ít nhất một chữ số).");
    }

    private static string? ValidHealthInsuranceNumber(string? value)
    {
        var text = string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        if (text.Length == 0)
        {
            return null;
        }

        return Patients.HealthInsuranceNumber.IsValid(text) ? text : throw new DomainException(Patients.HealthInsuranceNumber.FormatMessage);
    }

    /// <summary>Số điện thoại: bỏ khoảng trắng, dấu chấm, gạch ngang, ngoặc; giữ dấu + đầu số; 8 đến 15 chữ số.</summary>
    private static string ValidPhoneNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException("Nhập số điện thoại liên lạc.");
        }

        var text = string.Concat(value.Trim().Where(c => c is not (' ' or '.' or '-' or '(' or ')')));
        var digits = text.StartsWith('+') ? text[1..] : text;
        return digits.Length is >= PhoneMinDigits and <= PhoneMaxDigits && digits.All(char.IsAsciiDigit)
            ? text
            : throw new DomainException($"Số điện thoại gồm {PhoneMinDigits} đến {PhoneMaxDigits} chữ số.");
    }

    [GeneratedRegex("^[A-Z0-9]{6,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex CitizenIdRegex();
}
