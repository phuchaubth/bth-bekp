using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>Một ngày của đề nghị đổi trực, kèm ô của hai người lúc đề nghị (để biết lịch có đổi khác trước khi duyệt).</summary>
public sealed record DutySwapDay(DateOnly Date, string? RequesterCode, string? CounterpartCode);

/// <summary>
/// Đề nghị đổi trực (quyết định 81c) trên lịch trực đã duyệt: người đề nghị chọn người cùng lịch và các ngày đổi cho nhau (ngày người
/// này trực, người kia không thì người kia trực thay); người được đề nghị đồng ý trên phần mềm; người duyệt lịch (Phòng KHTH) duyệt thì
/// lịch đổi theo, bảng chấm công điền theo lịch mới (ô chưa ghi tay). Đề nghị đã duyệt là lịch sử đổi trực của lịch.
/// </summary>
public sealed class DutySwapRequest : Entity, IAuditableEntity
{
    public const int ReasonMaxLength = 500;
    public const int NoteMaxLength = 500;
    public const int ActorNameMaxLength = 200;
    public const int MaxDays = 31;

    private readonly List<DutySwapItem> _items = [];

    private DutySwapRequest(Guid id)
        : base(id)
    {
    }

    public Guid RosterId { get; private set; }

    public Guid RequesterUserId { get; private set; }

    public string RequesterName { get; private set; } = string.Empty;

    public Guid CounterpartUserId { get; private set; }

    public string CounterpartName { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public DutySwapStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Lúc người được đề nghị đồng ý hoặc không đồng ý.</summary>
    public DateTimeOffset? AnsweredAtUtc { get; private set; }

    /// <summary>Ý kiến của người được đề nghị khi không đồng ý.</summary>
    public string? AnswerNote { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    /// <summary>Ý kiến của người duyệt (bắt buộc khi không duyệt), hoặc lý do phần mềm hủy đề nghị.</summary>
    public string? DecisionNote { get; private set; }

    public IReadOnlyList<DutySwapItem> Items => _items;

    public bool IsPending => Status is DutySwapStatus.PendingCounterpart or DutySwapStatus.PendingApproval;

    public IReadOnlyList<DateOnly> Dates => [.. _items.Select(i => i.Date).Order()];

    public static DutySwapRequest Create(
        Guid rosterId,
        AttendanceActor requester,
        AttendanceActor counterpart,
        IReadOnlyCollection<DutySwapDay> days,
        string? reason,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(requester);
        ArgumentNullException.ThrowIfNull(counterpart);
        ArgumentNullException.ThrowIfNull(days);
        if (rosterId == Guid.Empty)
        {
            throw new DomainException("Chọn lịch trực.");
        }

        if (requester.UserId == counterpart.UserId)
        {
            throw new DomainException("Chọn người khác để đổi trực.");
        }

        if (days.Count is 0 or > MaxDays)
        {
            throw new DomainException($"Chọn từ 1 đến {MaxDays} ngày đổi trực.");
        }

        if (days.Select(d => d.Date).Distinct().Count() != days.Count)
        {
            throw new DomainException("Ngày đổi trực bị trùng.");
        }

        foreach (var day in days)
        {
            if (day.RequesterCode is null && day.CounterpartCode is null)
            {
                throw new DomainException($"Ngày {day.Date:dd/MM/yyyy} cả hai người đều không có lịch: bỏ ngày này.");
            }

            if (day.RequesterCode is not null && AttendanceSymbol.SameCode(day.RequesterCode, day.CounterpartCode))
            {
                throw new DomainException($"Ngày {day.Date:dd/MM/yyyy} hai người cùng ký hiệu {day.RequesterCode}: đổi không có tác dụng, bỏ ngày này.");
            }
        }

        var request = new DutySwapRequest(Guid.CreateVersion7())
        {
            RosterId = rosterId,
            RequesterUserId = requester.UserId,
            RequesterName = Truncate(requester.Name),
            CounterpartUserId = counterpart.UserId,
            CounterpartName = Truncate(counterpart.Name),
            Reason = Required(reason, "Nhập lý do đổi trực.", ReasonMaxLength),
            Status = DutySwapStatus.PendingCounterpart,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        foreach (var day in days.OrderBy(d => d.Date))
        {
            request._items.Add(new DutySwapItem(request.Id, day.Date, day.RequesterCode, day.CounterpartCode));
        }

        return request;
    }

    /// <summary>Người được đề nghị đồng ý: đề nghị chuyển người duyệt lịch.</summary>
    public void Accept(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureCounterpartTurn(userId);
        Status = DutySwapStatus.PendingApproval;
        AnsweredAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Người được đề nghị không đồng ý (ý kiến không bắt buộc).</summary>
    public void Decline(Guid userId, string? note, DateTimeOffset nowUtc)
    {
        EnsureCounterpartTurn(userId);
        Status = DutySwapStatus.Declined;
        AnsweredAtUtc = nowUtc;
        AnswerNote = Optional(note, NoteMaxLength);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Người đề nghị rút đề nghị còn chờ.</summary>
    public void Cancel(Guid userId, DateTimeOffset nowUtc)
    {
        if (userId != RequesterUserId)
        {
            throw new DomainException("Chỉ người đề nghị mới rút được đề nghị đổi trực.");
        }

        EnsurePending();
        Status = DutySwapStatus.Cancelled;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phần mềm hủy đề nghị còn chờ (lịch bị trả lại khoa), ghi lý do.</summary>
    public void Void(string note, DateTimeOffset nowUtc)
    {
        EnsurePending();
        Status = DutySwapStatus.Cancelled;
        DecisionNote = Optional(note, NoteMaxLength);
        DecidedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Người duyệt lịch duyệt đề nghị đã được người kia đồng ý (lịch đổi theo ở nghiệp vụ).</summary>
    public void Approve(AttendanceActor approver, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(approver);
        EnsureAwaitingApproval();
        Status = DutySwapStatus.Approved;
        Decide(approver, Optional(note, NoteMaxLength), nowUtc);
    }

    /// <summary>Người duyệt lịch không duyệt: phải ghi lý do.</summary>
    public void Reject(AttendanceActor approver, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(approver);
        EnsureAwaitingApproval();
        var reason = Required(note, "Nhập lý do không duyệt đổi trực.", NoteMaxLength);
        Status = DutySwapStatus.Rejected;
        Decide(approver, reason, nowUtc);
    }

    private void Decide(AttendanceActor approver, string? note, DateTimeOffset nowUtc)
    {
        DecidedByUserId = approver.UserId;
        DecidedByName = Truncate(approver.Name);
        DecidedAtUtc = nowUtc;
        DecisionNote = note;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureCounterpartTurn(Guid userId)
    {
        if (userId != CounterpartUserId)
        {
            throw new DomainException("Chỉ người được đề nghị mới trả lời được đề nghị đổi trực.");
        }

        if (Status != DutySwapStatus.PendingCounterpart)
        {
            throw new DomainException("Đề nghị đổi trực không còn chờ bạn trả lời.");
        }
    }

    private void EnsureAwaitingApproval()
    {
        if (Status != DutySwapStatus.PendingApproval)
        {
            throw new DomainException("Đề nghị đổi trực không ở bước chờ duyệt (người được đề nghị chưa đồng ý, hoặc đã xử lý).");
        }
    }

    private void EnsurePending()
    {
        if (!IsPending)
        {
            throw new DomainException("Đề nghị đổi trực đã xử lý xong.");
        }
    }

    private static string Required(string? text, string message, int maxLength)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(message);
        }

        return trimmed.Length > maxLength ? throw new DomainException($"Tối đa {maxLength} ký tự.") : trimmed;
    }

    private static string? Optional(string? text, int maxLength)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > maxLength ? throw new DomainException($"Tối đa {maxLength} ký tự.") : trimmed;
    }

    private static string Truncate(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > ActorNameMaxLength ? trimmed[..ActorNameMaxLength] : trimmed;
    }
}

/// <summary>Một ngày của đề nghị đổi trực: ô của người đề nghị và của người được đề nghị lúc đề nghị.</summary>
public sealed class DutySwapItem
{
    internal DutySwapItem(Guid swapId, DateOnly date, string? requesterCode, string? counterpartCode)
    {
        SwapId = swapId;
        Date = date;
        RequesterCode = requesterCode;
        CounterpartCode = counterpartCode;
    }

    public Guid SwapId { get; private set; }

    public DateOnly Date { get; private set; }

    public string? RequesterCode { get; private set; }

    public string? CounterpartCode { get; private set; }
}
