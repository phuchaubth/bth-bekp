using Consent.Domain.Common;

namespace Consent.Domain.Emr;

/// <summary>Trạng thái đẩy PDF của một lần ký phiếu lên HIS.</summary>
public enum EmrSubmissionStatus
{
    /// <summary>Đang gửi, hoặc lần gửi bị gián đoạn (máy chủ dừng giữa chừng): lần sau kiểm tra trên HIS trước khi gửi lại.</summary>
    Sending,

    /// <summary>HIS đã ghi bản đính kèm.</summary>
    Sent,

    /// <summary>Lần gửi gần nhất lỗi; gửi lại được (kiểm tra trên HIS trước).</summary>
    Failed,
}

/// <summary>
/// Lần gửi PDF của một phiếu đã ký lên bệnh án trên HIS (quyết định 196), mỗi lần ký một bản ghi trên mỗi HIS: phiếu nhận định mở lại rồi
/// ký lại là bản mới, gửi thành bản đính kèm mới. Mã đính kèm (<see cref="AttachmentId"/>, UUID v4) sinh một lần và giữ qua các lần thử:
/// HIS lưu mã này cùng bản đính kèm, nên trước mỗi lần thử lại phần mềm hỏi HIS đã có mã này chưa, tránh đính kèm hai lần khi lần trước
/// đã ghi vào HIS mà chưa kịp ghi nhận ở phần mềm.
/// </summary>
public sealed class EmrSubmission : Entity
{
    public const int AttachmentIdLength = 36;
    public const int FileNameMaxLength = 200;
    public const int FilePathMaxLength = 1000;
    public const int PdfKeyMaxLength = 300;
    public const int NameMaxLength = 200;
    public const int ErrorMaxLength = 500;

    /// <summary>Lần gửi "đang gửi" quá thời gian này coi là bị gián đoạn, người khác gửi tiếp được.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    private EmrSubmission(Guid id, EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, string attachmentId)
        : base(id)
    {
        Target = target;
        FormKind = formKind;
        FormId = formId;
        SignedAtUtc = signedAtUtc;
        AttachmentId = attachmentId;
        StartedByName = string.Empty;
    }

    public EmrTarget Target { get; private set; }

    public EmrFormKind FormKind { get; private set; }

    public Guid FormId { get; private set; }

    /// <summary>Lúc ký hoàn tất bản đang gửi: phân biệt các lần ký của cùng một phiếu.</summary>
    public DateTimeOffset SignedAtUtc { get; private set; }

    /// <summary>Mã của bản đính kèm trên HIS (UUID v4, chữ thường, có gạch nối), dùng để đối chiếu.</summary>
    public string AttachmentId { get; private set; }

    public EmrSubmissionStatus Status { get; private set; }

    /// <summary>Lần gửi gần nhất bắt đầu lúc, do ai.</summary>
    public DateTimeOffset StartedAtUtc { get; private set; }

    public Guid StartedByUserId { get; private set; }

    public string StartedByName { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    /// <summary>Mã nhân viên trên HIS của người gửi, ghi vào người tạo bản đính kèm.</summary>
    public string? HisEmployeeId { get; private set; }

    /// <summary>
    /// Tên loại tài liệu và thư mục của lần ghi vào HIS, lưu ngay trước khi ghi: sau đó mẫu phiếu có đổi nơi lưu thì file vẫn nằm ở đây.
    /// <c>null</c> khi chưa ghi lần nào, hoặc gửi trước quyết định 205.
    /// </summary>
    public string? DocumentTypeName { get; private set; }

    public string? FolderName { get; private set; }

    /// <summary>Lần ghi đó vào cây bệnh án nội trú; <c>null</c> cùng lúc với <see cref="FolderName"/>.</summary>
    public bool? FolderInpatient { get; private set; }

    /// <summary>Khóa của đúng bản PDF gửi đi trong kho tài liệu, để đối chiếu và để lần thử lại gửi đúng bản đó.</summary>
    public string? PdfKey { get; private set; }

    /// <summary>SHA-256 (hex) của bản PDF gửi đi.</summary>
    public string? PdfSha256 { get; private set; }

    /// <summary>Tên tệp gửi lên dịch vụ lưu tệp của HIS.</summary>
    public string? FileName { get; private set; }

    /// <summary>Đường dẫn dịch vụ lưu tệp trả về (HIS dùng để mở tệp).</summary>
    public string? FilePath { get; private set; }

    /// <summary>Lỗi của lần gửi gần nhất (khi <see cref="Status"/> là <see cref="EmrSubmissionStatus.Failed"/>).</summary>
    public string? Error { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Lần gửi đang chạy (chưa quá <see cref="StaleAfter"/>): người khác không gửi trùng.</summary>
    public bool IsInProgress(DateTimeOffset nowUtc) => Status == EmrSubmissionStatus.Sending && nowUtc - StartedAtUtc < StaleAfter;

    /// <summary>Bắt đầu gửi được: chưa gửi xong và không có lần gửi khác đang chạy.</summary>
    public bool CanStart(DateTimeOffset nowUtc) => Status != EmrSubmissionStatus.Sent && !IsInProgress(nowUtc);

    /// <summary>Lần gửi đầu tiên của một bản ký: sinh mã đính kèm mới.</summary>
    public static EmrSubmission Start(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        if (formId == Guid.Empty)
        {
            throw new DomainException("Thiếu phiếu cần gửi.");
        }

        var submission = new EmrSubmission(Guid.CreateVersion7(), target, formKind, formId, signedAtUtc, Guid.NewGuid().ToString("D"));
        submission.Begin(userId, userName, nowUtc);
        return submission;
    }

    /// <summary>Gửi lại (lần trước lỗi hoặc bị gián đoạn): giữ mã đính kèm, bản PDF và tệp đã tải lên.</summary>
    public void Restart(Guid userId, string userName, DateTimeOffset nowUtc)
    {
        if (!CanStart(nowUtc))
        {
            throw new DomainException(Status == EmrSubmissionStatus.Sent ? "Phiếu đã có trên HIS." : "Phiếu đang được gửi lên HIS.");
        }

        Begin(userId, userName, nowUtc);
    }

    /// <summary>Ghi lại đúng bản PDF sẽ gửi. Đổi bản PDF thì tệp đã tải lên trước đó không dùng lại.</summary>
    public void UsePdf(string pdfKey, string sha256, DateTimeOffset nowUtc)
    {
        EnsureSending();
        var hash = EmrText.Required(sha256, 64, "Mã băm PDF");
        if (hash != PdfSha256)
        {
            FileName = FilePath = null;
        }

        PdfKey = EmrText.Required(pdfKey, PdfKeyMaxLength, "Khóa PDF");
        PdfSha256 = hash;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Tệp cùng tên đã tải lên dịch vụ lưu tệp ở lần thử trước: dùng lại đường dẫn, không tải thêm tệp thừa.</summary>
    public bool HasUploaded(string fileName) => FilePath is not null && string.Equals(FileName, fileName, StringComparison.Ordinal);

    /// <summary>Đã tải tệp lên dịch vụ lưu tệp của HIS.</summary>
    public void Uploaded(string fileName, string filePath, DateTimeOffset nowUtc)
    {
        EnsureSending();
        FileName = EmrText.Required(fileName, FileNameMaxLength, "Tên tệp");
        FilePath = EmrText.Required(filePath, FilePathMaxLength, "Đường dẫn tệp");
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Sắp ghi vào HIS: ghi ở đâu, ai đứng tên người tạo bản đính kèm.</summary>
    public void UsePlace(EmrFilingPlace place, string hisEmployeeId, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(place);
        EnsureSending();
        HisEmployeeId = EmrText.Required(hisEmployeeId, HisAccountLink.EmployeeIdMaxLength, "Mã nhân viên HIS");
        DocumentTypeName = place.DocumentTypeName;
        FolderName = place.FolderName;
        FolderInpatient = place.FolderInpatient;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>HIS đã ghi bản đính kèm (vừa ghi, hoặc kiểm tra thấy đã có từ lần gửi trước).</summary>
    public void MarkSent(DateTimeOffset nowUtc)
    {
        EnsureSending();
        Status = EmrSubmissionStatus.Sent;
        SentAtUtc = nowUtc;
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

    private void Begin(Guid userId, string userName, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người gửi.");
        }

        Status = EmrSubmissionStatus.Sending;
        StartedAtUtc = nowUtc;
        StartedByUserId = userId;
        StartedByName = EmrText.Required(userName, NameMaxLength, "Tên người gửi");
        Error = null;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureSending()
    {
        if (Status != EmrSubmissionStatus.Sending)
        {
            throw new DomainException("Lần gửi lên HIS chưa bắt đầu.");
        }
    }
}
