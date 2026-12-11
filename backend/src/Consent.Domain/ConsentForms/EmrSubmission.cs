using Consent.Domain.Common;

namespace Consent.Domain.ConsentForms;

/// <summary>Trạng thái gửi PDF của một phiếu lên hồ sơ bệnh án điện tử (EMR) của HIS (quyết định 111).</summary>
public enum EmrSubmissionStatus
{
    /// <summary>Đang gửi, hoặc lần gửi bị gián đoạn (máy chủ dừng giữa chừng): lần sau kiểm tra trên HIS trước khi gửi lại.</summary>
    Sending = 0,

    /// <summary>HIS đã ghi bản đính kèm.</summary>
    Sent = 1,

    /// <summary>Lần gửi gần nhất lỗi; gửi lại được (kiểm tra trên HIS trước).</summary>
    Failed = 2,
}

/// <summary>
/// Lần gửi PDF phiếu đã ký lên EMR của HIS (quyết định 111), mỗi phiếu một bản ghi. Mã đính kèm (<see cref="AttachmentId"/>, UUID v4)
/// sinh một lần và giữ qua các lần gửi lại: HIS lưu mã này cùng bản đính kèm, nên trước mỗi lần gửi lại phần mềm hỏi HIS đã có mã
/// này chưa, tránh đính kèm hai lần khi lần trước đã ghi vào HIS mà chưa kịp ghi nhận ở phần mềm.
/// </summary>
public sealed class EmrSubmission : Entity
{
    public const int AttachmentIdLength = 36;
    public const int EmployeeIdMaxLength = 50;
    public const int FileNameMaxLength = 200;
    public const int FilePathMaxLength = 1000;
    public const int ErrorMaxLength = 500;

    /// <summary>Lần gửi "đang gửi" quá thời gian này coi là bị gián đoạn, người khác gửi tiếp được.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    private EmrSubmission(Guid id, Guid formId, string attachmentId)
        : base(id)
    {
        FormId = formId;
        AttachmentId = attachmentId;
    }

    public Guid FormId { get; private set; }

    /// <summary>Mã của bản đính kèm trên HIS (UUID v4, chữ thường, có gạch nối).</summary>
    public string AttachmentId { get; private set; }

    public EmrSubmissionStatus Status { get; private set; }

    /// <summary>Lần gửi gần nhất bắt đầu lúc, do ai.</summary>
    public DateTimeOffset StartedAtUtc { get; private set; }

    public Guid StartedByUserId { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    public Guid? SentByUserId { get; private set; }

    /// <summary>Mã nhân viên trên HIS của người gửi (HIS trả về khi xác thực), ghi vào người tạo bản đính kèm.</summary>
    public string? HisEmployeeId { get; private set; }

    /// <summary>Tên tệp gửi lên dịch vụ lưu tệp của HIS.</summary>
    public string? FileName { get; private set; }

    /// <summary>Đường dẫn dịch vụ lưu tệp trả về (HIS dùng để mở tệp).</summary>
    public string? FilePath { get; private set; }

    /// <summary>SHA-256 (hex) của đúng tệp đã gửi (bản đã ký số nếu có ký số).</summary>
    public string? SentPdfSha256 { get; private set; }

    /// <summary>Tệp gửi đi đã ký số bằng chứng thư số của người gửi.</summary>
    public bool DigitallySigned { get; private set; }

    /// <summary>Lỗi của lần gửi gần nhất (khi <see cref="Status"/> là <see cref="EmrSubmissionStatus.Failed"/>).</summary>
    public string? Error { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Lần gửi đang chạy (chưa quá <see cref="StaleAfter"/>): người khác không gửi trùng.</summary>
    public bool IsInProgress(DateTimeOffset nowUtc) => Status == EmrSubmissionStatus.Sending && nowUtc - StartedAtUtc < StaleAfter;

    /// <summary>Bắt đầu gửi được: chưa gửi xong và không có lần gửi khác đang chạy.</summary>
    public bool CanStart(DateTimeOffset nowUtc) => Status != EmrSubmissionStatus.Sent && !IsInProgress(nowUtc);

    /// <summary>Lần gửi đầu tiên của phiếu: sinh mã đính kèm mới.</summary>
    public static EmrSubmission Start(Guid formId, Guid userId, DateTimeOffset nowUtc)
    {
        if (formId == Guid.Empty || userId == Guid.Empty)
        {
            throw new DomainException("Thiếu phiếu hoặc người gửi.");
        }

        var submission = new EmrSubmission(Guid.CreateVersion7(), formId, Guid.NewGuid().ToString("D"));
        submission.Begin(userId, nowUtc);
        return submission;
    }

    /// <summary>Gửi lại (lần trước lỗi hoặc bị gián đoạn): giữ mã đính kèm cũ.</summary>
    public void Restart(Guid userId, DateTimeOffset nowUtc)
    {
        if (!CanStart(nowUtc))
        {
            throw new DomainException(Status == EmrSubmissionStatus.Sent ? "Phiếu đã gửi lên EMR." : "Phiếu đang được gửi lên EMR.");
        }

        Begin(userId, nowUtc);
    }

    /// <summary>
    /// Đã tải tệp lên dịch vụ lưu tệp, sắp ghi bản đính kèm vào HIS: ghi lại tệp và người gửi trên HIS, để lần gửi lại (nếu gián
    /// đoạn) biết tệp nào đã gửi.
    /// </summary>
    public void Uploaded(
        string fileName, string filePath, string sha256, bool digitallySigned, string hisEmployeeId, DateTimeOffset nowUtc)
    {
        EnsureSending();
        FileName = Text(fileName, FileNameMaxLength, "Tên tệp");
        FilePath = Text(filePath, FilePathMaxLength, "Đường dẫn tệp");
        SentPdfSha256 = Text(sha256, 64, "Mã băm tệp");
        DigitallySigned = digitallySigned;
        HisEmployeeId = Text(hisEmployeeId, EmployeeIdMaxLength, "Mã nhân viên HIS");
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>HIS đã ghi bản đính kèm (vừa ghi, hoặc kiểm tra thấy đã có từ lần gửi trước).</summary>
    public void MarkSent(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureSending();
        Status = EmrSubmissionStatus.Sent;
        SentAtUtc = nowUtc;
        SentByUserId = userId;
        Error = null;
        UpdatedAtUtc = nowUtc;
    }

    public void MarkFailed(string error, DateTimeOffset nowUtc)
    {
        EnsureSending();
        var text = error?.Trim() ?? string.Empty;
        Status = EmrSubmissionStatus.Failed;
        Error = text.Length == 0 ? "Gửi lỗi." : text.Length > ErrorMaxLength ? text[..ErrorMaxLength] : text;
        UpdatedAtUtc = nowUtc;
    }

    private void Begin(Guid userId, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người gửi.");
        }

        Status = EmrSubmissionStatus.Sending;
        StartedAtUtc = nowUtc;
        StartedByUserId = userId;
        Error = null;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureSending()
    {
        if (Status != EmrSubmissionStatus.Sending)
        {
            throw new DomainException("Lần gửi EMR chưa bắt đầu.");
        }
    }

    private static string Text(string value, int maxLength, string label)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new DomainException($"{label} không được trống.");
        }

        return text.Length > maxLength ? throw new DomainException($"{label} tối đa {maxLength} ký tự.") : text;
    }
}
