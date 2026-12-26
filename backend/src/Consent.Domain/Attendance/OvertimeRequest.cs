using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Đề nghị làm thêm giờ của một nhân viên (quyết định 81d). Người chấm công khoa/phòng hoặc Trưởng khoa lập một lần cho một hay nhiều
/// người cùng khoảng giờ (cùng <see cref="BatchId"/>): ngày, giờ bắt đầu – kết thúc (giờ kết thúc không sau giờ bắt đầu là sáng hôm sau),
/// nội dung công việc, thanh toán hay nghỉ bù. Thường lập và duyệt trước khi làm; việc đột xuất lập sau (<see cref="IsLate"/>). Trưởng
/// khoa duyệt, làm thêm giờ của Trưởng khoa do Ban Giám đốc duyệt; không ai duyệt làm thêm giờ của chính mình. Giờ được tính lấy từ
/// điểm danh (<see cref="OvertimeHours"/>), không lưu ở đây.
/// </summary>
public sealed class OvertimeRequest : Entity, IAuditableEntity
{
    public const int ContentMaxLength = 500;
    public const int NoteMaxLength = 500;
    public const int ActorNameMaxLength = 200;

    private OvertimeRequest(Guid id)
        : base(id)
    {
    }

    /// <summary>Đợt lập: các đề nghị lập cùng một lần cho nhiều người.</summary>
    public Guid BatchId { get; private set; }

    /// <summary>Khoa/phòng lập đề nghị (bảng chấm công của khoa/phòng này khóa đề nghị theo kỳ).</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Người làm thêm giờ.</summary>
    public Guid UserId { get; private set; }

    public DateOnly Date { get; private set; }

    public TimeOnly StartTime { get; private set; }

    /// <summary>Giờ kết thúc; không sau <see cref="StartTime"/> là giờ của ngày hôm sau.</summary>
    public TimeOnly EndTime { get; private set; }

    public string Content { get; private set; } = string.Empty;

    public OvertimeCompensation Compensation { get; private set; }

    /// <summary>Lập sau khi đã bắt đầu làm (việc đột xuất).</summary>
    public bool IsLate { get; private set; }

    public OvertimeStatus Status { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    /// <summary>Được duyệt khi vượt mức cảnh báo (người duyệt đã ghi lý do).</summary>
    public bool DecidedOverLimit { get; private set; }

    public Guid? CancelledByUserId { get; private set; }

    public string? CancelledByName { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    /// <summary>Đề nghị còn hiệu lực (chờ duyệt hoặc đã duyệt): tính vào mức cảnh báo, không được trùng giờ.</summary>
    public bool IsActive => Status is OvertimeStatus.Pending or OvertimeStatus.Approved;

    /// <summary>Số phút của khoảng làm thêm.</summary>
    public int PlannedMinutes => OvertimeHours.PlannedMinutes(Date, StartTime, EndTime);

    /// <param name="creator">Người lập.</param>
    /// <param name="isLate">Lập sau khi đã bắt đầu khoảng làm thêm.</param>
    public static OvertimeRequest Create(
        Guid batchId,
        Guid departmentId,
        Guid userId,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        string? content,
        OvertimeCompensation compensation,
        bool isLate,
        AttendanceActor creator,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(creator);
        if (batchId == Guid.Empty || departmentId == Guid.Empty || userId == Guid.Empty || creator.UserId == Guid.Empty)
        {
            throw new DomainException("Khoa/phòng hoặc nhân viên không hợp lệ.");
        }

        ValidateWindow(startTime, endTime);
        if (!Enum.IsDefined(compensation))
        {
            throw new DomainException("Chọn hình thức: thanh toán hoặc nghỉ bù.");
        }

        return new OvertimeRequest(Guid.CreateVersion7())
        {
            BatchId = batchId,
            DepartmentId = departmentId,
            UserId = userId,
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            Content = Text(content, ContentMaxLength, "Nhập nội dung công việc làm thêm.", "Nội dung công việc"),
            Compensation = compensation,
            IsLate = isLate,
            Status = OvertimeStatus.Pending,
            CreatedByUserId = creator.UserId,
            CreatedByName = Truncate(creator.Name),
            CreatedAtUtc = nowUtc,
        };
    }

    /// <summary>Giờ bắt đầu, kết thúc theo phút chẵn và khác nhau (khoảng dài nhất 23 giờ 59 phút, qua đêm được).</summary>
    public static void ValidateWindow(TimeOnly startTime, TimeOnly endTime)
    {
        if (startTime.Second != 0 || startTime.Millisecond != 0 || endTime.Second != 0 || endTime.Millisecond != 0
            || startTime.Microsecond != 0 || endTime.Microsecond != 0)
        {
            throw new DomainException("Giờ bắt đầu, kết thúc làm thêm tính theo phút.");
        }

        if (startTime == endTime)
        {
            throw new DomainException("Giờ kết thúc phải khác giờ bắt đầu (giờ kết thúc trước giờ bắt đầu là sáng hôm sau).");
        }
    }

    /// <summary>
    /// Duyệt. <paramref name="overLimit"/>: người làm thêm đang vượt mức cảnh báo, phải ghi lý do duyệt; còn lại ghi chú không bắt buộc.
    /// </summary>
    public void Approve(AttendanceActor by, string? note, bool overLimit, DateTimeOffset nowUtc)
    {
        var text = overLimit
            ? Text(note, NoteMaxLength, "Vượt mức cảnh báo làm thêm giờ: nhập lý do duyệt.", "Ghi chú")
            : string.IsNullOrWhiteSpace(note) ? null : Text(note, NoteMaxLength, string.Empty, "Ghi chú");
        Decide(by, OvertimeStatus.Approved, text, nowUtc);
        DecidedOverLimit = overLimit;
    }

    /// <summary>Không duyệt: phải ghi lý do.</summary>
    public void Reject(AttendanceActor by, string? note, DateTimeOffset nowUtc)
    {
        Decide(by, OvertimeStatus.Rejected, Text(note, NoteMaxLength, "Nhập lý do không duyệt.", "Lý do"), nowUtc);
    }

    /// <summary>Hủy đề nghị chờ duyệt hoặc đã duyệt (khoa/phòng hủy khi không làm thêm nữa).</summary>
    public void Cancel(AttendanceActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (!IsActive)
        {
            throw new DomainException("Đề nghị làm thêm giờ đã không duyệt hoặc đã hủy.");
        }

        Status = OvertimeStatus.Cancelled;
        CancelledByUserId = by.UserId;
        CancelledByName = Truncate(by.Name);
        CancelledAtUtc = nowUtc;
    }

    /// <summary>Khoảng làm thêm này trùng (giao nhau) với khoảng khác.</summary>
    public bool Overlaps(DateOnly date, TimeOnly startTime, TimeOnly endTime)
    {
        var (start, end) = OvertimeHours.Window(Date, StartTime, EndTime);
        var (otherStart, otherEnd) = OvertimeHours.Window(date, startTime, endTime);
        return start < otherEnd && otherStart < end;
    }

    private void Decide(AttendanceActor by, OvertimeStatus status, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != OvertimeStatus.Pending)
        {
            throw new DomainException("Đề nghị làm thêm giờ đã được xử lý hoặc đã hủy.");
        }

        if (by.UserId == UserId)
        {
            throw new DomainException("Không tự duyệt được làm thêm giờ của mình.");
        }

        Status = status;
        DecidedByUserId = by.UserId;
        DecidedByName = Truncate(by.Name);
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }

    private static string Text(string? value, int maxLength, string requiredMessage, string label)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(requiredMessage);
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException($"{label} tối đa {maxLength} ký tự.");
        }

        return trimmed;
    }

    private static string Truncate(string name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        return trimmed.Length > ActorNameMaxLength ? trimmed[..ActorNameMaxLength] : trimmed;
    }
}
