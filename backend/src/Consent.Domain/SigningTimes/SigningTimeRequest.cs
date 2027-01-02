using Consent.Domain.Common;

namespace Consent.Domain.SigningTimes;

/// <summary>Loại phiếu được đề xuất thời gian ký.</summary>
public enum SigningTimeSubject
{
    /// <summary>Phiếu đăng ký khám bệnh ngoại trú, phiếu đồng thuận: phần ký của nhân viên bệnh viện.</summary>
    ConsentForm,

    /// <summary>Phiếu nhận định ban đầu ngoại trú (điều dưỡng, bác sĩ).</summary>
    Assessment,
}

public enum SigningTimeStatus
{
    /// <summary>Chờ Trưởng khoa của khoa/phòng trên phiếu.</summary>
    PendingDepartment,

    /// <summary>Trưởng khoa đã duyệt, chờ Phòng KHTH.</summary>
    PendingPlanning,

    /// <summary>Đã duyệt đủ hai bước, người đề xuất ký được với giờ này.</summary>
    Approved,

    Rejected,

    /// <summary>Người đề xuất rút lại, hoặc phiếu không còn chờ người đề xuất ký.</summary>
    Closed,

    /// <summary>Đã dùng để ký; mỗi đề xuất dùng một lần.</summary>
    Used,
}

/// <summary>
/// Đề xuất thời gian ký (quyết định 176): nhân viên quên ký đúng lúc thì đề xuất giờ ký kèm lý do; Trưởng khoa rồi Phòng KHTH duyệt thì
/// mới ký được với giờ đó. Bản in ghi giờ được duyệt; giờ ký thực tế (<see cref="UsedAtUtc"/>), lý do và người duyệt luôn được giữ lại.
/// Không ai duyệt đề xuất của mình, một người không duyệt cả hai bước. Đề xuất không bị xóa.
/// </summary>
public sealed class SigningTimeRequest : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 30;
    public const int TextMaxLength = 200;
    public const int StepKeyMaxLength = 50;
    public const int ReasonMinLength = 5;
    public const int ReasonMaxLength = 500;

    private SigningTimeRequest(Guid id)
        : base(id)
    {
    }

    public SigningTimeSubject Subject { get; private set; }

    public Guid SubjectId { get; private set; }

    /// <summary>Số phiếu, để người duyệt nhận ra phiếu; không ghi thông tin người bệnh.</summary>
    public string SubjectNumber { get; private set; } = string.Empty;

    public string SubjectTitle { get; private set; } = string.Empty;

    /// <summary>Bước xác nhận trung gian của mẫu; <c>null</c> khi là lần ký hoàn tất phiếu.</summary>
    public string? StepKey { get; private set; }

    public string StepLabel { get; private set; } = string.Empty;

    public Guid DepartmentId { get; private set; }

    public Guid RequestedByUserId { get; private set; }

    public string RequestedByName { get; private set; } = string.Empty;

    public DateTimeOffset RequestedAtUtc { get; private set; }

    /// <summary>Giờ ký đề xuất, tính đến phút như trên bản in.</summary>
    public DateTimeOffset ProposedAtUtc { get; private set; }

    /// <summary>Mốc sớm nhất được phép lúc đề xuất (lập phiếu, người bệnh ký, bước trước ký), để người duyệt đối chiếu.</summary>
    public DateTimeOffset EarliestAtUtc { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public SigningTimeStatus Status { get; private set; }

    public Guid? DepartmentDecidedByUserId { get; private set; }

    public string? DepartmentDecidedByName { get; private set; }

    public DateTimeOffset? DepartmentDecidedAtUtc { get; private set; }

    /// <summary>Ý kiến khi duyệt, không bắt buộc (quyết định 178).</summary>
    public string? DepartmentNote { get; private set; }

    public Guid? PlanningDecidedByUserId { get; private set; }

    public string? PlanningDecidedByName { get; private set; }

    public DateTimeOffset? PlanningDecidedAtUtc { get; private set; }

    public string? PlanningNote { get; private set; }

    public string? RejectReason { get; private set; }

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    /// <summary>Giờ ký thực tế của máy chủ khi dùng đề xuất này để ký.</summary>
    public DateTimeOffset? UsedAtUtc { get; private set; }

    public bool IsPending => Status is SigningTimeStatus.PendingDepartment or SigningTimeStatus.PendingPlanning;

    /// <summary>Còn hiệu lực: đang chờ duyệt hoặc đã duyệt chưa dùng.</summary>
    public bool IsOpen => IsPending || Status == SigningTimeStatus.Approved;

    public static DateTimeOffset ToMinute(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerMinute), TimeSpan.Zero);

    /// <summary>Giờ ký phải từ mốc sớm nhất đến hiện tại; trả về câu báo lỗi khi không hợp lệ.</summary>
    public static string? ValidateTime(DateTimeOffset proposedAt, DateTimeOffset earliestAt, DateTimeOffset nowUtc)
    {
        var proposed = ToMinute(proposedAt);
        return proposed > nowUtc
            ? "Thời gian ký không được sau thời điểm hiện tại."
            : proposed < ToMinute(earliestAt)
                ? "Thời gian ký không được trước lúc lập phiếu, lúc người bệnh ký hoặc lúc bước trước đã ký."
                : null;
    }

    public static SigningTimeRequest Create(
        SigningTimeTarget target, DateTimeOffset proposedAt, string? reason, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.SubjectId == Guid.Empty || target.DepartmentId == Guid.Empty || userId == Guid.Empty || !Enum.IsDefined(target.Subject))
        {
            throw new DomainException("Đề xuất thời gian ký phải có phiếu, khoa/phòng và người đề xuất.");
        }

        if (ValidateTime(proposedAt, target.EarliestAtUtc, nowUtc) is { } error)
        {
            throw new DomainException(error);
        }

        return new SigningTimeRequest(Guid.CreateVersion7())
        {
            Subject = target.Subject,
            SubjectId = target.SubjectId,
            SubjectNumber = Require(target.Number, NumberMaxLength, "Số phiếu"),
            SubjectTitle = Require(target.Title, TextMaxLength, "Tên phiếu"),
            StepKey = target.StepKey,
            StepLabel = Require(target.StepLabel, TextMaxLength, "Phần ký"),
            DepartmentId = target.DepartmentId,
            RequestedByUserId = userId,
            RequestedByName = Require(userName, TextMaxLength, "Họ tên người đề xuất"),
            RequestedAtUtc = nowUtc,
            ProposedAtUtc = ToMinute(proposedAt),
            EarliestAtUtc = target.EarliestAtUtc,
            Reason = RequireReason(reason),
            Status = SigningTimeStatus.PendingDepartment,
        };
    }

    public void Approve(string? note, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Ensure(clean is null || clean.Length <= ReasonMaxLength, $"Ý kiến tối đa {ReasonMaxLength} ký tự.");
        RecordDecision(userId, userName, nowUtc);
        if (Status == SigningTimeStatus.PendingDepartment)
        {
            (DepartmentNote, Status) = (clean, SigningTimeStatus.PendingPlanning);
        }
        else
        {
            (PlanningNote, Status) = (clean, SigningTimeStatus.Approved);
        }
    }

    public void Reject(string? reason, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        var clean = RequireReason(reason);
        RecordDecision(userId, userName, nowUtc);
        RejectReason = clean;
        Status = SigningTimeStatus.Rejected;
    }

    public void Close(DateTimeOffset nowUtc)
    {
        Ensure(IsOpen, "Đề xuất đã kết thúc.");
        Status = SigningTimeStatus.Closed;
        ClosedAtUtc = nowUtc;
    }

    public void Use(DateTimeOffset nowUtc)
    {
        Ensure(Status == SigningTimeStatus.Approved, "Đề xuất chưa được duyệt đủ hai bước.");
        Status = SigningTimeStatus.Used;
        UsedAtUtc = nowUtc;
    }

    private void RecordDecision(Guid userId, string userName, DateTimeOffset nowUtc)
    {
        Ensure(IsPending, "Đề xuất không còn chờ duyệt.");
        Ensure(userId != Guid.Empty && userId != RequestedByUserId, "Không tự duyệt đề xuất của mình.");
        Ensure(userId != DepartmentDecidedByUserId, "Hai bước duyệt phải do hai người khác nhau.");
        var name = Require(userName, TextMaxLength, "Họ tên người duyệt");
        if (Status == SigningTimeStatus.PendingDepartment)
        {
            (DepartmentDecidedByUserId, DepartmentDecidedByName, DepartmentDecidedAtUtc) = (userId, name, nowUtc);
        }
        else
        {
            (PlanningDecidedByUserId, PlanningDecidedByName, PlanningDecidedAtUtc) = (userId, name, nowUtc);
        }
    }

    private static string RequireReason(string? reason)
    {
        var value = (reason ?? string.Empty).Trim();
        return value.Length is < ReasonMinLength or > ReasonMaxLength
            ? throw new DomainException($"Lý do từ {ReasonMinLength} đến {ReasonMaxLength} ký tự.")
            : value;
    }

    private static string Require(string? text, int maxLength, string name)
    {
        var value = (text ?? string.Empty).Trim();
        return value.Length == 0 ? throw new DomainException($"{name} không hợp lệ.") : value.Length > maxLength ? value[..maxLength] : value;
    }

    private static void Ensure(bool allowed, string message)
    {
        if (!allowed)
        {
            throw new DomainException(message);
        }
    }
}

/// <summary>
/// Phần ký đang chờ một nhân viên: phiếu nào, bước nào, giờ ký sớm nhất được phép. <paramref name="LimitStart"/>: mốc tính hạn ký;
/// <paramref name="LimitStartIsFinal"/> là <c>false</c> khi lúc ký mới chọn lượt tiếp nhận nên mốc còn thay đổi.
/// </summary>
public sealed record SigningTimeTarget(
    SigningTimeSubject Subject,
    Guid SubjectId,
    string Number,
    string Title,
    string? StepKey,
    string StepLabel,
    Guid DepartmentId,
    DateTimeOffset EarliestAtUtc,
    SigningLimitStart LimitStart,
    bool LimitStartIsFinal);

/// <summary>Mốc tính hạn ký: lúc tiếp nhận người bệnh, hoặc lúc lập phiếu khi phiếu không gắn lượt tiếp nhận.</summary>
public readonly record struct SigningLimitStart(DateTimeOffset AtUtc, bool FromEncounter)
{
    public static SigningLimitStart Of(DateTimeOffset? receivedAt, DateTimeOffset createdAtUtc) =>
        receivedAt is { } received ? new(received.ToUniversalTime(), true) : new(createdAtUtc, false);
}
