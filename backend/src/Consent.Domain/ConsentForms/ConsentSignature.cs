using Consent.Domain.Common;

namespace Consent.Domain.ConsentForms;

/// <summary>Quyết định của người bệnh (hoặc người đại diện) ghi nhận khi ký.</summary>
public enum ConsentDecision
{
    Agreed,
    Refused,
}

/// <summary>Vai trò của người ký trên phiếu.</summary>
public enum ConsentSignerRole
{
    Patient,
    Representative,

    /// <summary>Xác nhận cuối của phía bệnh viện (vai trò cấu hình trên mẫu); hoàn tất phiếu.</summary>
    Hospital,

    /// <summary>Một bước xác nhận trung gian của nhân viên theo vai trò (ví dụ điều dưỡng trước bác sĩ), xem <see cref="ConsentSignature.StepKey"/>.</summary>
    Staff,
}

/// <summary>
/// Cách ký: <see cref="Handwritten"/> (người bệnh/người đại diện ký tay trong phiên ký),
/// <see cref="AccountConfirmation"/> (nhân viên đăng nhập bằng tài khoản và ký tay khi xác nhận; phiếu hoàn tất trước
/// quyết định 17 có thể không kèm ảnh), hoặc <see cref="Fingerprint"/> (người bệnh điểm chỉ thay chữ ký, tại kiosk theo
/// quyết định 130 hoặc trên máy của nhân viên theo quyết định 132).
/// </summary>
public enum ConsentSignatureMethod
{
    Handwritten,
    AccountConfirmation,

    /// <summary>
    /// Người bệnh điểm chỉ: ảnh xám một ngón tay thay ảnh chữ ký, kèm <see cref="ConsentSignature.Finger"/> và
    /// <see cref="ConsentSignature.FingerprintConsentVersion"/>.
    /// </summary>
    Fingerprint,
}

/// <summary>
/// Một chữ ký trên phiếu. Chữ ký tay chỉ lưu ảnh PNG đã chuẩn hóa (không lưu nét ký, thời gian từng nét), ảnh được mã
/// hóa khi lưu và luôn bị che trong nhật ký audit. Nhân viên phía bệnh viện xác nhận bằng tài khoản đăng nhập kèm chữ ký
/// tay (quyết định 17). Người bệnh có thể điểm chỉ thay chữ ký (quyết định 130, 132): ảnh dấu vân tay lưu, mã hóa và che
/// như ảnh chữ ký; không lưu mẫu vân tay, không đối chiếu.
/// </summary>
public sealed class ConsentSignature : Entity, IAuditableEntity
{
    public const int NameMaxLength = 200;
    public const int TitleMaxLength = 100;
    public const int DeviceMaxLength = 300;
    public const int StepKeyMaxLength = 50;

    /// <summary>Lời xác nhận của người ký, ví dụ "Tôi đã nghe, hiểu và đồng ý".</summary>
    public const int StatementMaxLength = 300;

    /// <summary>Độ dài tối đa của phiên bản câu đồng ý lấy dấu vân tay (quyết định 130).</summary>
    public const int FingerprintConsentVersionMaxLength = 20;

    private ConsentSignature(
        Guid id,
        Guid formId,
        ConsentSignerRole role,
        ConsentSignatureMethod method,
        string signerName,
        string? signerTitle,
        Guid? userId,
        byte[]? imagePng,
        string? device,
        DateTimeOffset signedAtUtc,
        string? stepKey = null)
        : base(id)
    {
        StepKey = stepKey;
        FormId = formId;
        Role = role;
        Method = method;
        SignerName = signerName;
        SignerTitle = signerTitle;
        UserId = userId;
        ImagePng = imagePng;
        Device = device;
        SignedAtUtc = signedAtUtc;
    }

    public Guid FormId { get; private set; }

    public ConsentSignerRole Role { get; private set; }

    public ConsentSignatureMethod Method { get; private set; }

    /// <summary>Họ tên người ký (người bệnh, người đại diện, hoặc nhân viên xác nhận).</summary>
    public string SignerName { get; private set; }

    /// <summary>Chức danh của nhân viên xác nhận phía bệnh viện.</summary>
    public string? SignerTitle { get; private set; }

    /// <summary>Nhân viên xác nhận (phía bệnh viện) hoặc nhân viên mở phiên ký (phía người bệnh).</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Ảnh chữ ký tay hoặc ảnh điểm chỉ (PNG đã kiểm tra, chuẩn hóa ở máy chủ).</summary>
    [SensitiveData]
    public byte[]? ImagePng { get; private set; }

    /// <summary>Thiết bị dùng để ký (User-Agent của trình duyệt, đã cắt ngắn).</summary>
    public string? Device { get; private set; }

    /// <summary>Giờ ký thực tế của máy chủ.</summary>
    public DateTimeOffset SignedAtUtc { get; private set; }

    /// <summary>Giờ ký đã được Trưởng khoa và Phòng KHTH duyệt (quyết định 176), in trên phiếu thay giờ thực tế; chỉ có với nhân viên.</summary>
    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    /// <summary>Giờ ghi trên phiếu: giờ được duyệt nếu có, không thì giờ ký thực tế.</summary>
    public DateTimeOffset RecordedAtUtc => ApprovedAtUtc ?? SignedAtUtc;

    /// <summary>Bước xác nhận theo định nghĩa mẫu (chỉ với <see cref="ConsentSignerRole.Staff"/>).</summary>
    public string? StepKey { get; private set; }

    /// <summary>Lời xác nhận người bệnh/người đại diện ghi khi ký (nếu mẫu có ô này), in trên PDF ngay trên chữ ký.</summary>
    public string? Statement { get; private set; }

    /// <summary>Ngón tay đã điểm chỉ; chỉ có khi <see cref="Method"/> là <see cref="ConsentSignatureMethod.Fingerprint"/>.</summary>
    public FingerPosition? Finger { get; private set; }

    /// <summary>
    /// Phiên bản câu đồng ý lấy dấu vân tay người bệnh đã đọc và bấm đồng ý; chỉ có khi <see cref="Method"/> là
    /// <see cref="ConsentSignatureMethod.Fingerprint"/>. Mỗi phiên bản ứng với một nội dung cố định trong mã nguồn.
    /// </summary>
    public string? FingerprintConsentVersion { get; private set; }

    internal static ConsentSignature Handwritten(
        Guid formId,
        ConsentSignerRole role,
        string signerName,
        byte[] imagePng,
        string? device,
        Guid? staffUserId,
        DateTimeOffset nowUtc,
        string? statement = null)
    {
        var cleanStatement = CleanStatement(statement);
        if (role == ConsentSignerRole.Hospital)
        {
            throw new DomainException("Phía bệnh viện xác nhận bằng tài khoản, không ký tay.");
        }

        if (imagePng is not { Length: > 0 })
        {
            throw new DomainException("Thiếu ảnh chữ ký.");
        }

        return new ConsentSignature(
            Guid.CreateVersion7(),
            formId,
            role,
            ConsentSignatureMethod.Handwritten,
            RequireName(signerName),
            null,
            staffUserId,
            imagePng,
            Truncate(device, DeviceMaxLength),
            nowUtc) { Statement = cleanStatement };
    }

    /// <summary>
    /// Người bệnh điểm chỉ thay chữ ký (quyết định 130). Chỉ vai trò người bệnh; người đại diện và phía bệnh viện vẫn ký
    /// tay. Ảnh đã được kiểm tra ở tầng ứng dụng (PNG xám, không cắt, không tô màu).
    /// </summary>
    internal static ConsentSignature Fingerprint(
        Guid formId,
        ConsentSignerRole role,
        string signerName,
        byte[] imagePng,
        FingerPosition finger,
        string consentVersion,
        string? device,
        Guid? staffUserId,
        DateTimeOffset nowUtc,
        string? statement = null)
    {
        var cleanStatement = CleanStatement(statement);
        if (role != ConsentSignerRole.Patient)
        {
            throw new DomainException("Chỉ người bệnh được điểm chỉ thay chữ ký.");
        }

        if (!Enum.IsDefined(finger))
        {
            throw new DomainException("Ngón tay điểm chỉ không hợp lệ.");
        }

        var version = consentVersion?.Trim() ?? string.Empty;
        if (version.Length is 0 or > FingerprintConsentVersionMaxLength)
        {
            throw new DomainException("Phiên bản câu đồng ý lấy dấu vân tay không hợp lệ.");
        }

        return new ConsentSignature(
            Guid.CreateVersion7(),
            formId,
            role,
            ConsentSignatureMethod.Fingerprint,
            RequireName(signerName),
            null,
            staffUserId,
            RequireImage(imagePng),
            Truncate(device, DeviceMaxLength),
            nowUtc)
        {
            Statement = cleanStatement,
            Finger = finger,
            FingerprintConsentVersion = version,
        };
    }

    internal static ConsentSignature AccountConfirmation(
        Guid formId, Guid userId, string name, string? title, byte[] imagePng, DateTimeOffset nowUtc, DateTimeOffset? approvedAtUtc) =>
        new(
            Guid.CreateVersion7(),
            formId,
            ConsentSignerRole.Hospital,
            ConsentSignatureMethod.AccountConfirmation,
            RequireName(name),
            Truncate(title, TitleMaxLength),
            userId,
            RequireImage(imagePng),
            null,
            nowUtc) { ApprovedAtUtc = approvedAtUtc };

    internal static ConsentSignature StepConfirmation(
        Guid formId, string stepKey, Guid userId, string name, string? title, byte[] imagePng, DateTimeOffset nowUtc, DateTimeOffset? approvedAtUtc)
    {
        var key = stepKey?.Trim() ?? string.Empty;
        if (key.Length is 0 or > StepKeyMaxLength)
        {
            throw new DomainException("Bước xác nhận không hợp lệ.");
        }

        return new(
            Guid.CreateVersion7(),
            formId,
            ConsentSignerRole.Staff,
            ConsentSignatureMethod.AccountConfirmation,
            RequireName(name),
            Truncate(title, TitleMaxLength),
            userId,
            RequireImage(imagePng),
            null,
            nowUtc,
            key) { ApprovedAtUtc = approvedAtUtc };
    }

    private static string? CleanStatement(string? statement)
    {
        var cleanStatement = string.IsNullOrWhiteSpace(statement) ? null : statement.Trim();
        return cleanStatement is { Length: > StatementMaxLength }
            ? throw new DomainException($"Lời xác nhận tối đa {StatementMaxLength} ký tự.")
            : cleanStatement;
    }

    private static byte[] RequireImage(byte[] imagePng) =>
        imagePng is { Length: > 0 } ? imagePng : throw new DomainException("Thiếu ảnh chữ ký.");

    private static string RequireName(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length is 0 or > NameMaxLength ? throw new DomainException("Họ tên người ký không hợp lệ.") : trimmed;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }
}
