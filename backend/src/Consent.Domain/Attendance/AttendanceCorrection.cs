using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Đề nghị sửa công (quyết định 81): nhân viên thấy ô của mình sai (ví dụ trực T mà bảng ghi X) thì đề nghị ký hiệu đúng cho một buổi
/// hoặc cả ngày, ghi lý do. Người chấm công của khoa duyệt (phần mềm ghi ký hiệu vào bảng chấm công còn ở khoa) hoặc không duyệt kèm
/// lý do; nhân viên tự hủy khi đề nghị còn chờ. Lưu ký hiệu đang có lúc đề nghị để người duyệt so.
/// </summary>
public sealed class AttendanceCorrection : Entity, IAuditableEntity
{
    public const int ReasonMaxLength = 500;
    public const int ActorNameMaxLength = 200;

    private AttendanceCorrection(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    public string RequestedByName { get; private set; } = string.Empty;

    public Guid DepartmentId { get; private set; }

    public DateOnly Date { get; private set; }

    public AttendanceCorrectionPart Part { get; private set; }

    /// <summary>Ký hiệu hai buổi lúc đề nghị, dạng "Sáng/Chiều".</summary>
    public string CurrentCodes { get; private set; } = string.Empty;

    public string RequestedCode { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public AttendanceCorrectionStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    /// <summary>Các buổi được đề nghị sửa.</summary>
    public IReadOnlyList<AttendanceHalf> Halves => Part switch
    {
        AttendanceCorrectionPart.Morning => [AttendanceHalf.Morning],
        AttendanceCorrectionPart.Afternoon => [AttendanceHalf.Afternoon],
        _ => [AttendanceHalf.Morning, AttendanceHalf.Afternoon],
    };

    /// <param name="currentMorning">Ký hiệu buổi sáng đang có trên bảng chấm công (null là ô trống).</param>
    /// <param name="currentAfternoon">Ký hiệu buổi chiều đang có.</param>
    /// <param name="requestedCode">Ký hiệu đề nghị, đã kiểm tra với danh mục (đã đổi sang biến thể đúng ngày).</param>
    /// <param name="today">Ngày hôm nay theo giờ bệnh viện.</param>
    public static AttendanceCorrection Create(
        AttendanceActor requester,
        Guid departmentId,
        DateOnly date,
        AttendanceCorrectionPart part,
        string? currentMorning,
        string? currentAfternoon,
        string? requestedCode,
        string? reason,
        DateOnly today,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(requester);
        if (requester.UserId == Guid.Empty || departmentId == Guid.Empty)
        {
            throw new DomainException("Nhân viên hoặc khoa/phòng không hợp lệ.");
        }

        if (!Enum.IsDefined(part))
        {
            throw new DomainException("Chọn buổi cần sửa: sáng, chiều hoặc cả ngày.");
        }

        if (date > today)
        {
            throw new DomainException("Chỉ đề nghị sửa công của hôm nay hoặc ngày đã qua.");
        }

        var code = AttendanceSymbol.NormalizeCode(requestedCode) ?? throw new DomainException("Chọn ký hiệu đề nghị.");
        return new AttendanceCorrection(Guid.CreateVersion7())
        {
            UserId = requester.UserId,
            RequestedByName = Truncate(requester.Name),
            DepartmentId = departmentId,
            Date = date,
            Part = part,
            CurrentCodes = $"{currentMorning}/{currentAfternoon}",
            RequestedCode = code,
            Reason = Text(reason, "Nhập lý do đề nghị sửa công."),
            Status = AttendanceCorrectionStatus.Pending,
            CreatedAtUtc = nowUtc,
        };
    }

    /// <summary>Người chấm công của khoa duyệt; ghi chú không bắt buộc. Nghiệp vụ ghi ký hiệu vào bảng chấm công.</summary>
    public void Approve(AttendanceActor by, string? note, DateTimeOffset nowUtc)
    {
        Decide(by, AttendanceCorrectionStatus.Approved, string.IsNullOrWhiteSpace(note) ? null : Text(note, string.Empty), nowUtc);
    }

    /// <summary>Không duyệt: phải ghi lý do để nhân viên biết.</summary>
    public void Reject(AttendanceActor by, string? note, DateTimeOffset nowUtc)
    {
        Decide(by, AttendanceCorrectionStatus.Rejected, Text(note, "Nhập lý do không duyệt đề nghị sửa công."), nowUtc);
    }

    /// <summary>Nhân viên tự hủy đề nghị còn chờ.</summary>
    public void Cancel(Guid userId, DateTimeOffset nowUtc)
    {
        if (userId != UserId)
        {
            throw new DomainException("Chỉ người đề nghị hủy được đề nghị sửa công.");
        }

        EnsurePending();
        Status = AttendanceCorrectionStatus.Cancelled;
        DecidedAtUtc = nowUtc;
    }

    private void Decide(AttendanceActor by, AttendanceCorrectionStatus status, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsurePending();
        Status = status;
        DecidedByUserId = by.UserId;
        DecidedByName = Truncate(by.Name);
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }

    private void EnsurePending()
    {
        if (Status != AttendanceCorrectionStatus.Pending)
        {
            throw new DomainException("Đề nghị sửa công đã được xử lý hoặc đã hủy.");
        }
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
