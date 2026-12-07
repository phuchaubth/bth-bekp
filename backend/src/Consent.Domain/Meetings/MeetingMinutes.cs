using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Meetings;

/// <summary>
/// Biên bản cuộc họp (quyết định 85c): người tổ chức, thư ký ghi nội dung và kết luận (bản nháp), gửi chủ trì duyệt; chủ trì duyệt (biên
/// bản khóa, người có tên trong cuộc họp xem được) hoặc trả lại (ghi lý do). Biên bản đã duyệt chỉ chủ trì mở lại được (ghi lý do) để
/// thư ký sửa rồi gửi duyệt lại. Quyền ghi, duyệt do tầng nghiệp vụ kiểm tra theo người tổ chức, thư ký, chủ trì của cuộc họp.
/// </summary>
public sealed class MeetingMinutes : Entity, IAuditableEntity
{
    public const int BodyMaxLength = 20000;
    public const int ConclusionMaxLength = 4000;
    public const int NoteMaxLength = 500;

    private MeetingMinutes(Guid id)
        : base(id)
    {
    }

    public Guid MeetingId { get; private set; }

    /// <summary>Nội dung, diễn biến cuộc họp.</summary>
    public string? Body { get; private set; }

    public string? Conclusion { get; private set; }

    public MeetingMinutesStatus Status { get; private set; }

    /// <summary>Người ghi lần cuối.</summary>
    public string WrittenByName { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public string? SubmittedByName { get; private set; }

    public DateTimeOffset? SubmittedAtUtc { get; private set; }

    /// <summary>Lý do chủ trì trả lại hoặc mở lại lần gần nhất (thư ký xem để sửa).</summary>
    public string? ReturnNote { get; private set; }

    public string? ReturnedByName { get; private set; }

    public DateTimeOffset? ReturnedAtUtc { get; private set; }

    public string? ApprovedByName { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    /// <summary>Thư ký đã ký số biên bản khi gửi duyệt (quyết định 96); bỏ khi chủ trì trả lại hoặc mở lại.</summary>
    public string? SecretarySignedByName { get; private set; }

    public DateTimeOffset? SecretarySignedAtUtc { get; private set; }

    /// <summary>Chủ trì đã ký số biên bản khi duyệt (quyết định 96); bỏ khi mở lại.</summary>
    public string? ChairSignedByName { get; private set; }

    public DateTimeOffset? ChairSignedAtUtc { get; private set; }

    public bool IsApproved => Status == MeetingMinutesStatus.Approved;

    /// <summary>Biên bản đã duyệt có đủ chữ ký số của chủ trì (bản PDF đã ký là bản chính thức).</summary>
    public bool IsDigitallySigned => IsApproved && ChairSignedAtUtc is not null;

    /// <summary>Bản nháp trống của cuộc họp (khi thư ký ghi lần đầu hoặc đính kèm file trước khi ghi).</summary>
    public static MeetingMinutes Start(Guid meetingId, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        return new MeetingMinutes(Guid.CreateVersion7())
        {
            MeetingId = meetingId,
            Status = MeetingMinutesStatus.Draft,
            WrittenByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength),
            UpdatedAtUtc = nowUtc,
        };
    }

    /// <summary>Lưu nội dung, kết luận (bản nháp). Biên bản đã gửi duyệt hoặc đã duyệt thì không sửa được.</summary>
    public void Save(string? body, string? conclusion, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureDraft("sửa");
        Body = PersonnelText.Multiline(body, BodyMaxLength, "Nội dung cuộc họp");
        Conclusion = PersonnelText.Multiline(conclusion, ConclusionMaxLength, "Kết luận");
        WrittenByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Gửi chủ trì duyệt: phải có nội dung và kết luận.</summary>
    public void Submit(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureDraft("gửi duyệt");
        if (Body is null)
        {
            throw new DomainException("Nhập nội dung cuộc họp trước khi gửi chủ trì duyệt.");
        }

        if (Conclusion is null)
        {
            throw new DomainException("Nhập kết luận trước khi gửi chủ trì duyệt.");
        }

        Status = MeetingMinutesStatus.Submitted;
        SubmittedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        SubmittedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Chủ trì duyệt biên bản đang chờ duyệt.</summary>
    public void Approve(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != MeetingMinutesStatus.Submitted)
        {
            throw new DomainException("Biên bản chưa được gửi duyệt.");
        }

        Status = MeetingMinutesStatus.Approved;
        ApprovedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        ApprovedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Chủ trì trả lại biên bản đang chờ duyệt: phải ghi lý do; thư ký sửa rồi gửi lại.</summary>
    public void Return(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != MeetingMinutesStatus.Submitted)
        {
            throw new DomainException("Biên bản chưa được gửi duyệt.");
        }

        SetReturn(PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do trả lại"), by, nowUtc);
    }

    /// <summary>Chủ trì mở lại biên bản đã duyệt để sửa: phải ghi lý do; người dự không xem được cho tới khi duyệt lại.</summary>
    public void Reopen(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != MeetingMinutesStatus.Approved)
        {
            throw new DomainException("Biên bản chưa được duyệt.");
        }

        SetReturn(PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do mở lại biên bản"), by, nowUtc);
        ApprovedByName = null;
        ApprovedAtUtc = null;
    }

    /// <summary>Ghi nhận thư ký đã ký số khi gửi duyệt (gọi ngay sau <see cref="Submit"/>).</summary>
    public void MarkSecretarySigned(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != MeetingMinutesStatus.Submitted)
        {
            throw new DomainException("Biên bản chưa được gửi duyệt.");
        }

        SecretarySignedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        SecretarySignedAtUtc = nowUtc;
    }

    /// <summary>Ghi nhận chủ trì đã ký số khi duyệt (gọi ngay sau <see cref="Approve"/>).</summary>
    public void MarkChairSigned(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != MeetingMinutesStatus.Approved)
        {
            throw new DomainException("Biên bản chưa được duyệt.");
        }

        ChairSignedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        ChairSignedAtUtc = nowUtc;
    }

    /// <summary>Biên bản đang là bản nháp (đính kèm, bỏ file chỉ làm được lúc này).</summary>
    public void EnsureDraft(string action)
    {
        if (Status == MeetingMinutesStatus.Submitted)
        {
            throw new DomainException($"Biên bản đang chờ chủ trì duyệt, không {action} được.");
        }

        if (Status == MeetingMinutesStatus.Approved)
        {
            throw new DomainException($"Biên bản đã duyệt, không {action} được: chủ trì mở lại biên bản để sửa.");
        }
    }

    private void SetReturn(string note, MeetingActor by, DateTimeOffset nowUtc)
    {
        Status = MeetingMinutesStatus.Draft;
        ReturnNote = note;
        ReturnedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        ReturnedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;

        // Nội dung sẽ sửa: chữ ký số cũ không còn giá trị, ký lại khi gửi duyệt, duyệt lần sau.
        SecretarySignedByName = null;
        SecretarySignedAtUtc = null;
        ChairSignedByName = null;
        ChairSignedAtUtc = null;
    }
}
