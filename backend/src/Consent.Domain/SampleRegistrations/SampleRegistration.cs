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

/// <summary>Trạng thái phiếu đăng ký gửi mẫu (quyết định 119), tính theo giờ hiện tại và hạn nhận mẫu đang đặt.</summary>
public enum SampleRegistrationStatus
{
    /// <summary>Chờ nhận mẫu: chưa thu hồi, bệnh viện chưa nhận mẫu, còn trong hạn nhận mẫu.</summary>
    Pending,

    /// <summary>Quá hạn: bệnh viện chưa nhận mẫu mà đã quá hạn nhận mẫu kể từ lúc lập phiếu.</summary>
    Expired,

    /// <summary>Bệnh viện đã nhận mẫu.</summary>
    Received,

    /// <summary>Đã thu hồi (đơn vị thu hồi, hoặc bệnh viện thu hồi phiếu lập nhầm).</summary>
    Cancelled,
}

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118, theo mẫu "Phiếu đăng ký thông tin người
/// bệnh" QT-KNGT/BM03 rút gọn): người bệnh không tới khám, đơn vị gửi mẫu lập phiếu trên web, máy tính bảng hoặc điện thoại trước
/// khi gửi mẫu; bệnh viện xem, in, xuất danh sách theo đơn vị. Không có chữ ký. Lập nhầm thì thu hồi có lý do (phiếu giữ lại, ghi
/// người thu hồi), không xóa. Số căn cước, số thẻ BHYT, số điện thoại lưu dạng bản mã.
/// <para>
/// Quyết định 119: bệnh viện ghi nhận mẫu theo phiếu (mẫu không có phiếu còn hạn thì không ghi nhận được). Phiếu chỉ có giá trị nhận
/// mẫu trong một số giờ kể từ lúc lập (<see cref="DefaultValidHours"/> giờ, bệnh viện chỉnh được); quá hạn thì đơn vị lập phiếu mới.
/// Đơn vị sửa phiếu khi còn chờ nhận mẫu, thu hồi phiếu khi bệnh viện chưa nhận mẫu; đã nhận mẫu thì phiếu không sửa, không thu hồi
/// được (bệnh viện ghi nhận nhầm thì hủy nhận mẫu).
/// </para>
/// </summary>
public sealed partial class SampleRegistration : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 30;

    /// <summary>Dạng số thứ tự trong số phiếu <c>CLS-{năm}-{số thứ tự}</c>: sáu chữ số, thêm số 0 ở đầu.</summary>
    public const string NumberSequenceFormat = "000000";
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

    /// <summary>Hạn nhận mẫu mặc định: số giờ kể từ lúc lập phiếu.</summary>
    public const int DefaultValidHours = 24;

    public const int MinValidHours = 1;

    /// <summary>Hạn nhận mẫu dài nhất đặt được: 30 ngày.</summary>
    public const int MaxValidHours = 720;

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

    /// <summary>Lúc bệnh viện ghi nhận mẫu theo phiếu này; <c>null</c> là chưa nhận mẫu.</summary>
    public DateTimeOffset? ReceivedAtUtc { get; private set; }

    public Guid? ReceivedByUserId { get; private set; }

    /// <summary>Họ tên người nhận mẫu lúc nhận (hiện cho đơn vị, in trên phiếu, xuất trong danh sách).</summary>
    public string? ReceivedByName { get; private set; }

    public bool IsReceived => ReceivedAtUtc is not null;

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

    /// <summary>Hạn nhận mẫu: sau giờ này bệnh viện không ghi nhận mẫu theo phiếu được nữa.</summary>
    /// <param name="validHours">Số giờ phiếu có giá trị kể từ lúc lập (tham số của bệnh viện).</param>
    public DateTimeOffset ReceiveDeadlineUtc(int validHours) => CreatedAtUtc.AddHours(ValidHoursOrThrow(validHours));

    /// <summary>Trạng thái phiếu lúc <paramref name="nowUtc"/>: đúng hạn nhận mẫu vẫn còn chờ nhận mẫu, sau hạn là quá hạn.</summary>
    public SampleRegistrationStatus StatusAt(DateTimeOffset nowUtc, int validHours)
    {
        if (IsCancelled)
        {
            return SampleRegistrationStatus.Cancelled;
        }

        if (IsReceived)
        {
            return SampleRegistrationStatus.Received;
        }

        return nowUtc > ReceiveDeadlineUtc(validHours) ? SampleRegistrationStatus.Expired : SampleRegistrationStatus.Pending;
    }

    /// <summary>
    /// Sửa thông tin người bệnh (đơn vị nhập sai), chỉ khi phiếu còn chờ nhận mẫu: phiếu đã thu hồi, đã nhận mẫu, đã quá hạn không sửa
    /// được. Sửa không kéo dài hạn nhận mẫu (hạn tính từ lúc lập).
    /// </summary>
    public void Update(SampleRegistrationDetails details, Guid userId, DateTimeOffset nowUtc, DateOnly today, int validHours)
    {
        switch (StatusAt(nowUtc, validHours))
        {
            case SampleRegistrationStatus.Cancelled:
                throw new DomainException("Phiếu đã thu hồi, không sửa được.");
            case SampleRegistrationStatus.Received:
                throw new DomainException("Bệnh viện đã nhận mẫu, phiếu không sửa được.");
            case SampleRegistrationStatus.Expired:
                throw new DomainException(ExpiredMessage(validHours, "không sửa được"));
            default:
                break;
        }

        Apply(details, today);
        UpdatedByUserId = userId;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Thu hồi phiếu (lập nhầm, không gửi mẫu nữa), có lý do, khi bệnh viện chưa nhận mẫu; phiếu quá hạn vẫn thu hồi được. Phiếu giữ
    /// lại (danh sách lọc được, xuất có ghi đã thu hồi), không sửa, không nhận mẫu được nữa.
    /// </summary>
    public void Cancel(string? reason, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        if (IsCancelled)
        {
            throw new DomainException("Phiếu đã thu hồi.");
        }

        if (IsReceived)
        {
            throw new DomainException("Bệnh viện đã nhận mẫu, phiếu không thu hồi được.");
        }

        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người thu hồi phiếu.");
        }

        CancelReason = PersonnelText.RequiredMultiline(reason, CancelReasonMaxLength, "Lý do thu hồi");
        CancelledAtUtc = nowUtc;
        CancelledByUserId = userId;
        CancelledByName = PersonnelText.Clip(userName ?? string.Empty, ActorNameMaxLength);
        UpdatedByUserId = userId;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Bệnh viện ghi nhận mẫu theo phiếu: chỉ phiếu còn chờ nhận mẫu (chưa thu hồi, chưa nhận, còn hạn). Không tính là sửa phiếu
    /// (<see cref="UpdatedAtUtc"/> giữ nguyên).
    /// </summary>
    public void Receive(Guid userId, string userName, DateTimeOffset nowUtc, int validHours)
    {
        switch (StatusAt(nowUtc, validHours))
        {
            case SampleRegistrationStatus.Cancelled:
                throw new DomainException("Phiếu đã thu hồi, không nhận mẫu được.");
            case SampleRegistrationStatus.Received:
                throw new DomainException("Phiếu này đã được nhận mẫu.");
            case SampleRegistrationStatus.Expired:
                throw new DomainException(ExpiredMessage(validHours, "không nhận mẫu được"));
            default:
                break;
        }

        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người nhận mẫu.");
        }

        ReceivedAtUtc = nowUtc;
        ReceivedByUserId = userId;
        ReceivedByName = PersonnelText.Clip(userName ?? string.Empty, ActorNameMaxLength);
    }

    /// <summary>
    /// Hủy nhận mẫu (bệnh viện ghi nhận nhầm phiếu), có lý do: phiếu trở lại chờ nhận mẫu, hoặc quá hạn nếu đã quá hạn nhận mẫu. Phiếu
    /// không lưu lần nhận đã hủy: người hủy, lý do, người và giờ đã nhận ghi ở nhật ký hệ thống.
    /// </summary>
    /// <returns>Lý do đã chuẩn hóa, để ghi nhật ký.</returns>
    public string UndoReceive(string? reason)
    {
        if (!IsReceived)
        {
            throw new DomainException("Phiếu chưa được nhận mẫu.");
        }

        var cleaned = PersonnelText.RequiredMultiline(reason, CancelReasonMaxLength, "Lý do hủy nhận mẫu");
        ReceivedAtUtc = null;
        ReceivedByUserId = null;
        ReceivedByName = null;
        return cleaned;
    }

    /// <summary>Số giờ hạn nhận mẫu hợp lệ (<see cref="MinValidHours"/> đến <see cref="MaxValidHours"/>).</summary>
    public static bool IsValidHours(int validHours) => validHours is >= MinValidHours and <= MaxValidHours;

    /// <summary>
    /// Số phiếu người nhận mẫu gõ để tra, đã chuẩn hóa: bỏ khoảng trắng, chữ in hoa; trống hoặc dài quá <see cref="NumberMaxLength"/>
    /// thì <c>null</c>.
    /// </summary>
    public static string? NormalizeNumber(string? value)
    {
        var text = string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        return text.Length is 0 or > NumberMaxLength ? null : text;
    }

    /// <summary>
    /// Người nhận mẫu chỉ gõ số thứ tự của phiếu (ví dụ <c>15</c> hoặc <c>000015</c> cho <c>CLS-2026-000015</c>): trả về đuôi số phiếu
    /// cần tìm (<c>-000015</c>). Không phải toàn chữ số thì <c>null</c> (tìm đúng cả số phiếu).
    /// </summary>
    /// <param name="normalized">Số đã qua <see cref="NormalizeNumber"/>.</param>
    public static string? NumberSuffixOf(string normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        if (normalized.Length == 0 || !normalized.All(char.IsAsciiDigit))
        {
            return null;
        }

        return "-" + normalized.TrimStart('0').PadLeft(NumberSequenceFormat.Length, '0');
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

    private static int ValidHoursOrThrow(int validHours) =>
        IsValidHours(validHours)
            ? validHours
            : throw new DomainException($"Hạn nhận mẫu từ {MinValidHours} đến {MaxValidHours} giờ.");

    private static string ExpiredMessage(int validHours, string consequence) =>
        $"Phiếu đã quá hạn nhận mẫu ({validHours} giờ kể từ lúc lập), {consequence}. Đơn vị gửi mẫu lập phiếu mới.";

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
