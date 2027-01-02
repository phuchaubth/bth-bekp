using Consent.Domain.Common;
using Consent.Domain.ConsentForms;

namespace Consent.Domain.Emr;

/// <summary>Trạng thái đẩy PDF của một lần ký phiếu lên HIS.</summary>
public enum EmrSubmissionStatus
{
    /// <summary>Đang gửi, hoặc lần gửi bị gián đoạn (máy chủ dừng giữa chừng): lần sau kiểm tra trên HIS trước khi gửi lại.</summary>
    Sending,

    /// <summary>HIS đã ghi bản đính kèm.</summary>
    Sent,

    /// <summary>Lần gửi gần nhất lỗi; gửi lại được (kiểm tra trên HIS trước). Phần mềm không tự gửi lại, phải có người xem.</summary>
    Failed,

    /// <summary>
    /// Chưa gửi được vì còn chờ HIS (HIS không trả lời, chưa có bệnh án nội trú…): phần mềm tự gửi lại từ lúc
    /// <see cref="EmrSubmission.NextAttemptAtUtc"/> (quyết định 206).
    /// </summary>
    Waiting,

    /// <summary>
    /// Không gửi bản này: có người quyết định như vậy (HIS đã có file, người bệnh không nhập viện…), hoặc phiếu đã mở lại, thu hồi trước khi
    /// lên HIS. Phần mềm không tự gửi, người dùng vẫn gửi tay lại được.
    /// </summary>
    Skipped,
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

    /// <summary>Lần gửi gần nhất bắt đầu lúc.</summary>
    public DateTimeOffset StartedAtUtc { get; private set; }

    /// <summary>
    /// Người đứng tên bản trên HIS (<see cref="HisEmployeeId"/>), tức người của lần <b>ghi</b> gần nhất: lần sau chỉ hỏi lại mà HIS báo đã có file thì
    /// file vẫn đứng tên người cũ. Chưa ghi lần nào thì là người của lần gửi gần nhất.
    /// </summary>
    public Guid StartedByUserId { get; private set; }

    public string StartedByName { get; private set; }

    /// <summary>Lần đó do phần mềm tự gửi, đứng tên người ký phiếu (quyết định 206); <c>false</c> là có người bấm gửi.</summary>
    public bool Automatic { get; private set; }

    /// <summary>Phần mềm tự gửi lại từ lúc này; chỉ có khi <see cref="Status"/> là <see cref="EmrSubmissionStatus.Waiting"/>.</summary>
    public DateTimeOffset? NextAttemptAtUtc { get; private set; }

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

    /// <summary>
    /// Số tiếp nhận, ID loại tài liệu và ID thư mục của lần ghi đó: khi HIS báo lượt này đã có file cùng loại ở vị trí đó thì biết file nào là
    /// của chính phần mềm. <c>null</c> khi chưa ghi lần nào, hoặc gửi trước quyết định 206 (ID thư mục: trước quyết định 207).
    /// </summary>
    public string? EncounterNo { get; private set; }

    public string? DocumentTypeId { get; private set; }

    public string? FolderId { get; private set; }

    /// <summary>Khóa của đúng bản PDF gửi đi trong kho tài liệu, để đối chiếu và để lần thử lại gửi đúng bản đó.</summary>
    public string? PdfKey { get; private set; }

    /// <summary>SHA-256 (hex) của bản PDF gửi đi.</summary>
    public string? PdfSha256 { get; private set; }

    /// <summary>Tên tệp gửi lên dịch vụ lưu tệp của HIS.</summary>
    public string? FileName { get; private set; }

    /// <summary>Đường dẫn dịch vụ lưu tệp trả về (HIS dùng để mở tệp).</summary>
    public string? FilePath { get; private set; }

    /// <summary>Vì sao bản này chưa lên HIS (lỗi, đang chờ gì) hoặc vì sao không gửi.</summary>
    public string? Error { get; private set; }

    /// <summary>Có người ghi nhận đã gỡ bản này trên HIS (phiếu mở lại hoặc thu hồi sau khi gửi); phần mềm không tự gỡ được.</summary>
    public DateTimeOffset? RemovedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Bản này đang nằm trên HIS (chưa có ai ghi nhận là đã gỡ).</summary>
    public bool IsOnHis => Status == EmrSubmissionStatus.Sent && RemovedAtUtc is null;

    /// <summary>Lần gửi đang chạy (chưa quá <see cref="StaleAfter"/>): người khác không gửi trùng.</summary>
    public bool IsInProgress(DateTimeOffset nowUtc) => Status == EmrSubmissionStatus.Sending && nowUtc - StartedAtUtc < StaleAfter;

    /// <summary>Phần mềm không tự gửi nữa: lỗi phải có người xem, hoặc có người đánh dấu không gửi. Gửi tay thì vẫn được.</summary>
    public bool IsLeftToPeople => Status is EmrSubmissionStatus.Failed or EmrSubmissionStatus.Skipped;

    /// <summary>Bắt đầu gửi được: chưa gửi xong và không có lần gửi khác đang chạy.</summary>
    public bool CanStart(DateTimeOffset nowUtc) => Status != EmrSubmissionStatus.Sent && !IsInProgress(nowUtc);

    /// <summary>Lần gửi đầu tiên của một bản ký: sinh mã đính kèm mới.</summary>
    public static EmrSubmission Start(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, Guid userId, string userName, bool automatic, DateTimeOffset nowUtc)
    {
        if (formId == Guid.Empty)
        {
            throw new DomainException("Thiếu phiếu cần gửi.");
        }

        var submission = new EmrSubmission(Guid.CreateVersion7(), target, formKind, formId, signedAtUtc, Guid.NewGuid().ToString("D"));
        submission.Begin(userId, userName, automatic, nowUtc);
        return submission;
    }

    /// <summary>Bản ký chưa gửi lần nào mà có người quyết định không gửi.</summary>
    public static EmrSubmission StartSkipped(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, Guid userId, string userName, string reason, DateTimeOffset nowUtc)
    {
        var submission = Start(target, formKind, formId, signedAtUtc, userId, userName, automatic: false, nowUtc);
        submission.Stop(EmrSubmissionStatus.Skipped, EmrText.Required(reason, ErrorMaxLength, "Lý do không gửi"), nowUtc);
        return submission;
    }

    /// <summary>Gửi lại (lần trước lỗi hoặc bị gián đoạn): giữ mã đính kèm, bản PDF và tệp đã tải lên.</summary>
    public void Restart(Guid userId, string userName, bool automatic, DateTimeOffset nowUtc)
    {
        if (!CanStart(nowUtc))
        {
            throw new DomainException(Status == EmrSubmissionStatus.Sent ? "Phiếu đã có trên HIS." : "Phiếu đang được gửi lên HIS.");
        }

        Begin(userId, userName, automatic, nowUtc);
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

    /// <summary>Sắp ghi vào HIS: ghi ở đâu, lượt nào, ai đứng tên người tạo bản đính kèm.</summary>
    public void UsePlace(
        EmrFilingPlace place, string encounterNo, string hisEmployeeId, Guid userId, string userName, bool automatic, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(place);
        EnsureSending();
        InNameOf(userId, userName, automatic);
        HisEmployeeId = EmrText.Required(hisEmployeeId, HisAccountLink.EmployeeIdMaxLength, "Mã nhân viên HIS");
        DocumentTypeName = place.DocumentTypeName;
        FolderName = place.FolderName;
        FolderInpatient = place.FolderInpatient;
        EncounterNo = EmrText.Required(encounterNo, ConsentEncounter.NumberMaxLength, "Số tiếp nhận");
        DocumentTypeId = place.DocumentTypeId;
        FolderId = place.FolderId;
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
        Stop(EmrSubmissionStatus.Failed, error, nowUtc);
    }

    /// <summary>Chưa gửi được nhưng không cần ai xem: phần mềm tự gửi lại từ <paramref name="nextAttemptAtUtc"/>.</summary>
    public void MarkWaiting(string reason, DateTimeOffset nextAttemptAtUtc, DateTimeOffset nowUtc)
    {
        EnsureSending();
        Stop(EmrSubmissionStatus.Waiting, reason, nowUtc);
        NextAttemptAtUtc = nextAttemptAtUtc;
    }

    /// <summary>
    /// Đã gọi HIS ghi bản này nhưng chưa biết kết quả (mất kết nối, máy chủ dừng đúng lúc ghi). Phiếu không còn đúng bản ký này thì không ai gửi
    /// lại nữa, nên phải hỏi HIS: có thì xem như đã gửi để đưa vào danh sách cần gỡ.
    /// </summary>
    public bool IsUnconfirmed(DateTimeOffset nowUtc) =>
        HisEmployeeId is not null && Status is not (EmrSubmissionStatus.Sent or EmrSubmissionStatus.Skipped) && !IsInProgress(nowUtc);

    /// <summary>Hỏi lại thì thấy HIS đã có bản này từ lần ghi chưa rõ kết quả.</summary>
    public void ConfirmOnHis(DateTimeOffset nowUtc)
    {
        if (!IsUnconfirmed(nowUtc))
        {
            throw new DomainException("Bản này không chờ hỏi lại HIS.");
        }

        Status = EmrSubmissionStatus.Sent;
        SentAtUtc = nowUtc;
        NextAttemptAtUtc = null;
        Error = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Không gửi bản này, kèm lý do.</summary>
    public void Skip(string reason, DateTimeOffset nowUtc)
    {
        if (!CanStart(nowUtc))
        {
            throw new DomainException(Status == EmrSubmissionStatus.Sent ? "Phiếu đã có trên HIS." : "Phiếu đang được gửi lên HIS.");
        }

        Stop(EmrSubmissionStatus.Skipped, EmrText.Required(reason, ErrorMaxLength, "Lý do không gửi"), nowUtc);
    }

    /// <summary>Người phụ trách ghi nhận đã gỡ bản này trên HIS.</summary>
    public void MarkRemoved(DateTimeOffset nowUtc)
    {
        if (!IsOnHis)
        {
            throw new DomainException("Bản này không còn trên HIS.");
        }

        RemovedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    private void Stop(EmrSubmissionStatus status, string reason, DateTimeOffset nowUtc)
    {
        var text = reason?.Trim() ?? string.Empty;
        Status = status;
        Error = text.Length == 0 ? "Gửi lỗi." : text.Length > ErrorMaxLength ? text[..ErrorMaxLength] : text;
        NextAttemptAtUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    private void Begin(Guid userId, string userName, bool automatic, DateTimeOffset nowUtc)
    {
        if (HisEmployeeId is null)
        {
            InNameOf(userId, userName, automatic);
        }

        Status = EmrSubmissionStatus.Sending;
        StartedAtUtc = nowUtc;
        NextAttemptAtUtc = null;
        Error = null;
        UpdatedAtUtc = nowUtc;
    }

    private void InNameOf(Guid userId, string userName, bool automatic)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người gửi.");
        }

        StartedByUserId = userId;
        StartedByName = EmrText.Required(userName, NameMaxLength, "Tên người gửi");
        Automatic = automatic;
    }

    private void EnsureSending()
    {
        if (Status != EmrSubmissionStatus.Sending)
        {
            throw new DomainException("Lần gửi lên HIS chưa bắt đầu.");
        }
    }
}
