using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Giải trình đi trễ, về sớm (quyết định 81b): ngày đi trễ hoặc về sớm quá số phút cho phép của cơ sở vẫn tính công nhưng nhân viên
/// phải giải trình; người chấm công của khoa/phòng chính chấp nhận hoặc không chấp nhận (kèm lý do). Cuối tháng đếm số lần chưa được
/// chấp nhận (chưa giải trình, đang chờ, không chấp nhận). Mỗi người một giải trình cho mỗi loại (trễ, sớm) mỗi ngày.
/// </summary>
public sealed class AttendanceExplanation : Entity, IAuditableEntity
{
    public const int ReasonMaxLength = 500;
    public const int ActorNameMaxLength = 200;

    private AttendanceExplanation(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    public string RequestedByName { get; private set; } = string.Empty;

    /// <summary>Khoa/phòng chính của nhân viên lúc giải trình: người chấm công của khoa/phòng này duyệt.</summary>
    public Guid DepartmentId { get; private set; }

    public DateOnly Date { get; private set; }

    public AttendanceExplanationKind Kind { get; private set; }

    /// <summary>Số phút đi trễ hoặc về sớm lúc giải trình.</summary>
    public int Minutes { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public AttendanceExplanationStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    /// <param name="requester">Nhân viên giải trình.</param>
    /// <param name="departmentId">Khoa/phòng chính của nhân viên.</param>
    /// <param name="date">Ngày đi trễ, về sớm.</param>
    /// <param name="kind">Đi trễ hay về sớm.</param>
    /// <param name="minutes">Số phút đi trễ, về sớm theo điểm danh (phải lớn hơn 0).</param>
    /// <param name="reason">Lý do.</param>
    /// <param name="today">Hôm nay theo giờ bệnh viện.</param>
    /// <param name="nowUtc">Thời điểm hiện tại.</param>
    public static AttendanceExplanation Create(
        AttendanceActor requester,
        Guid departmentId,
        DateOnly date,
        AttendanceExplanationKind kind,
        int minutes,
        string? reason,
        DateOnly today,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(requester);
        if (requester.UserId == Guid.Empty || departmentId == Guid.Empty)
        {
            throw new DomainException("Nhân viên hoặc khoa/phòng không hợp lệ.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("Chọn giải trình đi trễ hay về sớm.");
        }

        if (date > today)
        {
            throw new DomainException("Chỉ giải trình cho hôm nay hoặc ngày đã qua.");
        }

        if (minutes <= 0)
        {
            throw new DomainException("Ngày này không đi trễ, về sớm: không cần giải trình.");
        }

        return new AttendanceExplanation(Guid.CreateVersion7())
        {
            UserId = requester.UserId,
            RequestedByName = Truncate(requester.Name),
            DepartmentId = departmentId,
            Date = date,
            Kind = kind,
            Minutes = minutes,
            Reason = Text(reason, "Nhập lý do đi trễ, về sớm."),
            Status = AttendanceExplanationStatus.Pending,
            CreatedAtUtc = nowUtc,
        };
    }

    /// <summary>Người chấm công chấp nhận; ghi chú không bắt buộc.</summary>
    public void Accept(AttendanceActor by, string? note, DateTimeOffset nowUtc) =>
        Decide(by, AttendanceExplanationStatus.Accepted, string.IsNullOrWhiteSpace(note) ? null : Text(note, string.Empty), nowUtc);

    /// <summary>Không chấp nhận: phải ghi lý do để nhân viên biết.</summary>
    public void Reject(AttendanceActor by, string? note, DateTimeOffset nowUtc) =>
        Decide(by, AttendanceExplanationStatus.Rejected, Text(note, "Nhập lý do không chấp nhận giải trình."), nowUtc);

    private void Decide(AttendanceActor by, AttendanceExplanationStatus status, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != AttendanceExplanationStatus.Pending)
        {
            throw new DomainException("Giải trình đã được xử lý.");
        }

        Status = status;
        DecidedByUserId = by.UserId;
        DecidedByName = Truncate(by.Name);
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }

    private static string Text(string? value, string requiredMessage)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(requiredMessage);
        }

        if (trimmed.Length > ReasonMaxLength)
        {
            throw new DomainException($"Lý do, ghi chú tối đa {ReasonMaxLength} ký tự.");
        }

        return trimmed;
    }

    private static string Truncate(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > ActorNameMaxLength ? trimmed[..ActorNameMaxLength] : trimmed;
    }
}
