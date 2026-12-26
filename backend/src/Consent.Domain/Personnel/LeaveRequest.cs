using Consent.Domain.Common;

namespace Consent.Domain.Personnel;

/// <summary>Người thao tác trên đơn nghỉ phép (người làm đơn, người duyệt): tài khoản và họ tên lúc thao tác.</summary>
public sealed record LeaveActor(Guid UserId, string Name);

/// <summary>
/// Đơn nghỉ phép năm (quyết định 78, theo mẫu Đơn xin nghỉ phép năm của Phòng TCCB): một lần nghỉ trong một năm, mỗi đơn là một dòng của
/// mẫu. Các cấp duyệt theo đối tượng làm đơn (<see cref="LeaveTrack"/>):
/// <list type="bullet">
/// <item>Viên chức, người lao động: Ban phụ trách khoa/phòng → Phòng TCCB xác nhận.</item>
/// <item>Điều dưỡng trưởng, kỹ thuật viên trưởng: Ban phụ trách khoa/phòng → Phòng Điều dưỡng → Phòng TCCB; Phòng Điều dưỡng không
/// đồng ý thì Phòng TCCB tham mưu, trình Giám đốc quyết định (chú thích (*)).</item>
/// <item>Lãnh đạo khoa/phòng, Ban Giám đốc: Phòng TCCB xác nhận → Giám đốc duyệt (chú thích (**)(1), (2)).</item>
/// </list>
/// Ban phụ trách khoa/phòng không đồng ý do yêu cầu công việc thì người làm đơn trình Giám đốc được (chú thích (**)(3)). Đơn trình Giám
/// đốc: Phòng TCCB ghi ý kiến tham mưu rồi chuyển Giám đốc, Giám đốc quyết định. Không đồng ý phải ghi lý do; người làm đơn không tự duyệt.
/// Mỗi thao tác ghi một dòng nhật ký.
/// </summary>
public sealed class LeaveRequest : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 20;
    public const int NameMaxLength = 200;
    public const int ReasonMaxLength = 200;
    public const int NoteMaxLength = 500;

    private readonly List<LeaveEntry> _entries = [];

    private LeaveRequest(Guid id)
        : base(id)
    {
    }

    /// <summary>Số đơn <c>NP-{năm}-{số thứ tự}</c>.</summary>
    public string Number { get; private set; } = string.Empty;

    public Guid UserId { get; private set; }

    /// <summary>Họ tên người làm đơn lúc làm đơn.</summary>
    public string FullName { get; private set; } = string.Empty;

    /// <summary>Khoa/phòng chính của người làm đơn lúc làm đơn: Ban phụ trách khoa/phòng này duyệt.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Năm phép (năm của ngày nghỉ).</summary>
    public int Year { get; private set; }

    /// <summary>Ngày làm đơn (giờ Việt Nam).</summary>
    public DateOnly RequestedOn { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly ToDate { get; private set; }

    /// <summary>Tổng số ngày nghỉ, không tính ngày nghỉ hằng tuần (tính theo nửa ngày).</summary>
    public decimal Days { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    /// <summary>Đối tượng làm đơn lúc làm đơn (theo hồ sơ nhân viên).</summary>
    public LeaveTrack Track { get; private set; }

    /// <summary>Đơn phải trình Giám đốc duyệt.</summary>
    public bool NeedsDirector { get; private set; }

    /// <summary>Người làm đơn đã trình Giám đốc sau khi khoa/phòng không đồng ý.</summary>
    public bool Escalated { get; private set; }

    public LeaveStatus Status { get; private set; }

    /// <summary>Cấp không đồng ý làm đơn kết thúc (khi <see cref="Status"/> là Không được duyệt).</summary>
    public LeaveStep? RejectedStep { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Lúc đơn kết thúc (duyệt xong, không được duyệt, hủy).</summary>
    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public IReadOnlyList<LeaveEntry> Entries => _entries;

    public bool IsPending => Status is LeaveStatus.PendingDepartment or LeaveStatus.PendingNursing or LeaveStatus.PendingHr or LeaveStatus.PendingDirector;

    /// <summary>Đơn đang chờ duyệt hoặc đã duyệt: không làm đơn khác trùng ngày.</summary>
    public bool IsActive => IsPending || Status == LeaveStatus.Approved;

    /// <summary>Cấp đang chờ; <c>null</c> khi không chờ duyệt.</summary>
    public LeaveStep? CurrentStep => Status switch
    {
        LeaveStatus.PendingDepartment => LeaveStep.Department,
        LeaveStatus.PendingNursing => LeaveStep.Nursing,
        LeaveStatus.PendingHr => LeaveStep.Hr,
        LeaveStatus.PendingDirector => LeaveStep.Director,
        _ => null,
    };

    /// <summary>Ban phụ trách khoa/phòng không đồng ý và người làm đơn chưa trình Giám đốc (chú thích (**)(3)).</summary>
    public bool CanEscalate => Status == LeaveStatus.Rejected && RejectedStep == LeaveStep.Department && !Escalated;

    /// <summary>Các cấp đơn đi qua theo thứ tự (thanh tiến trình, cột ký của mẫu).</summary>
    public IReadOnlyList<LeaveStep> Steps
    {
        get
        {
            var steps = new List<LeaveStep>();
            if (Track is LeaveTrack.Staff or LeaveTrack.HeadNurse)
            {
                steps.Add(LeaveStep.Department);
            }

            if (Track == LeaveTrack.HeadNurse && !Escalated)
            {
                steps.Add(LeaveStep.Nursing);
            }

            steps.Add(LeaveStep.Hr);
            if (NeedsDirector)
            {
                steps.Add(LeaveStep.Director);
            }

            return steps;
        }
    }

    /// <summary>
    /// Làm đơn. Viên chức, người lao động và điều dưỡng trưởng phải có khoa/phòng chính (Ban phụ trách khoa/phòng duyệt); lãnh đạo
    /// khoa/phòng, Ban Giám đốc đi thẳng Phòng TCCB rồi Giám đốc.
    /// </summary>
    public static LeaveRequest Create(
        string number,
        LeaveActor requester,
        Guid? departmentId,
        LeaveTrack track,
        DateOnly requestedOn,
        DateOnly fromDate,
        DateOnly toDate,
        decimal days,
        string? reason,
        DateTimeOffset nowUtc)
    {
        CheckActor(requester);
        if (!Enum.IsDefined(track))
        {
            throw new DomainException("Đối tượng làm đơn không hợp lệ.");
        }

        if (departmentId == Guid.Empty)
        {
            throw new DomainException("Khoa/phòng của người làm đơn không hợp lệ.");
        }

        var throughDepartment = track is LeaveTrack.Staff or LeaveTrack.HeadNurse;
        if (throughDepartment && departmentId is null)
        {
            throw new DomainException("Tài khoản chưa có khoa/phòng chính: nhờ quản trị hệ thống gán khoa/phòng rồi làm đơn.");
        }

        CheckPeriod(requestedOn, fromDate, toDate, days);
        var request = new LeaveRequest(Guid.CreateVersion7())
        {
            Number = PersonnelText.Required(number, NumberMaxLength, "Số đơn"),
            UserId = requester.UserId,
            FullName = PersonnelText.Clip(requester.Name, NameMaxLength),
            DepartmentId = departmentId,
            Year = fromDate.Year,
            RequestedOn = requestedOn,
            FromDate = fromDate,
            ToDate = toDate,
            Days = days,
            Reason = PersonnelText.Required(reason, ReasonMaxLength, "Lý do nghỉ phép"),
            Track = track,
            NeedsDirector = !throughDepartment,
            Status = throughDepartment ? LeaveStatus.PendingDepartment : LeaveStatus.PendingHr,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        request.Log(
            LeaveEntryKind.Submitted,
            null,
            null,
            $"Làm đơn nghỉ {PersonnelText.Days(days)} ngày, từ {PersonnelText.Date(fromDate)} đến {PersonnelText.Date(toDate)}: {request.Reason}",
            requester,
            nowUtc);
        return request;
    }

    /// <summary>
    /// Kiểm tra thời gian nghỉ: từ ngày đến ngày trong cùng một năm (năm trước, năm nay hoặc năm sau của ngày làm đơn), số ngày tính theo
    /// nửa ngày, không quá số ngày của khoảng nghỉ.
    /// </summary>
    public static void CheckPeriod(DateOnly requestedOn, DateOnly fromDate, DateOnly toDate, decimal days)
    {
        if (toDate < fromDate)
        {
            throw new DomainException("Đến ngày phải cùng hoặc sau ngày bắt đầu nghỉ.");
        }

        if (fromDate.Year != toDate.Year)
        {
            throw new DomainException("Mỗi đơn chỉ nghỉ trong một năm: nghỉ qua năm mới thì làm hai đơn.");
        }

        if (Math.Abs(fromDate.Year - requestedOn.Year) > 1)
        {
            throw new DomainException("Thời gian nghỉ chỉ trong năm trước, năm nay hoặc năm sau.");
        }

        if (days <= 0 || decimal.Remainder(days * 2, 1) != 0)
        {
            throw new DomainException("Số ngày nghỉ tính theo nửa ngày (0,5), lớn hơn 0.");
        }

        var span = toDate.DayNumber - fromDate.DayNumber + 1;
        if (days > span)
        {
            throw new DomainException($"Số ngày nghỉ không quá {span} ngày (từ ngày bắt đầu đến ngày kết thúc).");
        }
    }

    /// <summary>
    /// Quyết định ở cấp đang chờ. Không đồng ý phải ghi lý do. Phòng Điều dưỡng không đồng ý thì đơn sang Phòng TCCB tham mưu, trình Giám
    /// đốc; Phòng TCCB với đơn trình Giám đốc chỉ ghi ý kiến tham mưu (đồng ý hay không cũng chuyển Giám đốc); các trường hợp không đồng ý
    /// khác kết thúc đơn.
    /// </summary>
    public void Decide(bool approve, string? note, LeaveActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        if (CurrentStep is not { } step)
        {
            throw new DomainException($"Đơn {PersonnelText.LowerFirst(LeaveLabels.Status(Status))}, không chờ duyệt.");
        }

        if (by.UserId == UserId)
        {
            throw new DomainException("Người làm đơn không tự duyệt đơn của mình.");
        }

        var text = approve
            ? PersonnelText.Multiline(note, NoteMaxLength, "Ý kiến")
            : PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do không đồng ý");
        string? next = null;
        switch (step, approve)
        {
            case (LeaveStep.Department, true):
                Status = Track == LeaveTrack.HeadNurse ? LeaveStatus.PendingNursing : LeaveStatus.PendingHr;
                break;
            case (LeaveStep.Nursing, true):
                Status = LeaveStatus.PendingHr;
                break;
            case (LeaveStep.Nursing, false):
                NeedsDirector = true;
                Status = LeaveStatus.PendingHr;
                next = "chuyển Phòng TCCB tham mưu, trình Giám đốc quyết định";
                break;
            case (LeaveStep.Hr, _) when NeedsDirector:
                Status = LeaveStatus.PendingDirector;
                next = "trình Giám đốc quyết định";
                break;
            case (_, true):
                Status = LeaveStatus.Approved;
                ClosedAtUtc = nowUtc;
                break;
            default:
                Status = LeaveStatus.Rejected;
                RejectedStep = step;
                ClosedAtUtc = nowUtc;
                break;
        }

        var line = LeaveLabels.Decision(step, approve) + (text is null ? string.Empty : ": " + text);
        Log(approve ? LeaveEntryKind.Approved : LeaveEntryKind.Declined, step, text, next is null ? line : $"{line} ({next})", by, nowUtc);
    }

    /// <summary>
    /// Trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý do yêu cầu công việc (chú thích (**)(3)): đơn sang Phòng TCCB tham mưu rồi
    /// Giám đốc quyết định. Chỉ người làm đơn, một lần.
    /// </summary>
    public void Escalate(LeaveActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        if (by.UserId != UserId)
        {
            throw new DomainException("Chỉ người làm đơn trình Giám đốc.");
        }

        if (!CanEscalate)
        {
            throw new DomainException(Escalated
                ? "Đơn đã trình Giám đốc một lần."
                : "Chỉ trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý.");
        }

        Status = LeaveStatus.PendingHr;
        NeedsDirector = true;
        Escalated = true;
        RejectedStep = null;
        ClosedAtUtc = null;
        Log(LeaveEntryKind.Escalated, null, null, "Trình Giám đốc duyệt (Ban phụ trách khoa/phòng không đồng ý): Phòng TCCB tham mưu, Giám đốc quyết định", by, nowUtc);
    }

    /// <summary>
    /// Hủy đơn. Người làm đơn rút đơn đang chờ duyệt, hoặc hủy đơn đã duyệt khi chưa đến ngày nghỉ (ghi lý do); Phòng TCCB
    /// (<paramref name="manager"/>) hủy đơn đang chờ hoặc đã duyệt, phải ghi lý do.
    /// </summary>
    public void Cancel(string? reason, LeaveActor by, bool manager, DateOnly today, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        var own = by.UserId == UserId;
        string? text;
        if (IsPending)
        {
            if (!own && !manager)
            {
                throw new DomainException("Người làm đơn hoặc Phòng TCCB hủy đơn.");
            }

            text = own && !manager
                ? PersonnelText.Multiline(reason, NoteMaxLength, "Lý do hủy")
                : PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy");
        }
        else if (Status == LeaveStatus.Approved)
        {
            if (!manager && !(own && FromDate > today))
            {
                throw new DomainException(own
                    ? "Đơn đã duyệt và đã đến ngày nghỉ: nhờ Phòng TCCB hủy nếu không nghỉ."
                    : "Phòng TCCB hủy đơn đã duyệt.");
            }

            text = PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy");
        }
        else
        {
            throw new DomainException($"Đơn {PersonnelText.LowerFirst(LeaveLabels.Status(Status))}, không hủy được.");
        }

        Status = LeaveStatus.Cancelled;
        ClosedAtUtc = nowUtc;
        Log(LeaveEntryKind.Cancelled, null, text, text is null ? "Hủy đơn" : $"Hủy đơn: {text}", by, nowUtc);
    }

    /// <summary>Quyết định của một cấp (dòng nhật ký đồng ý hoặc không đồng ý cuối cùng của cấp đó); <c>null</c> khi chưa quyết định.</summary>
    public LeaveEntry? DecisionAt(LeaveStep step) =>
        _entries.LastOrDefault(e => e.Step == step && e.Kind is LeaveEntryKind.Approved or LeaveEntryKind.Declined);

    private void Log(LeaveEntryKind kind, LeaveStep? step, string? note, string text, LeaveActor actor, DateTimeOffset nowUtc)
    {
        _entries.Add(LeaveEntry.Create(Id, kind, step, note, text, actor, nowUtc));
        UpdatedAtUtc = nowUtc;
    }

    private static void CheckActor(LeaveActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.UserId == Guid.Empty || string.IsNullOrWhiteSpace(actor.Name))
        {
            throw new DomainException("Thiếu người thao tác.");
        }
    }
}

/// <summary>Một dòng nhật ký của đơn nghỉ phép (ai, lúc nào, cấp nào, quyết định gì, ý kiến).</summary>
public sealed class LeaveEntry : Entity
{
    public const int TextMaxLength = 1000;

    private LeaveEntry(Guid id)
        : base(id)
    {
    }

    public Guid RequestId { get; private set; }

    public LeaveEntryKind Kind { get; private set; }

    public LeaveStep? Step { get; private set; }

    /// <summary>Ý kiến, lý do không đồng ý, lý do hủy (ghi vào cột ghi chú của mẫu).</summary>
    public string? Note { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public Guid ActorUserId { get; private set; }

    public string ActorName { get; private set; } = string.Empty;

    public DateTimeOffset AtUtc { get; private set; }

    internal static LeaveEntry Create(
        Guid requestId, LeaveEntryKind kind, LeaveStep? step, string? note, string text, LeaveActor actor, DateTimeOffset atUtc)
    {
        var trimmed = text.Trim();
        return new LeaveEntry(Guid.CreateVersion7())
        {
            RequestId = requestId,
            Kind = kind,
            Step = step,
            Note = note,
            Text = trimmed.Length <= TextMaxLength ? trimmed : string.Concat(trimmed.AsSpan(0, TextMaxLength - 1), "…"),
            ActorUserId = actor.UserId,
            ActorName = PersonnelText.Clip(actor.Name, LeaveRequest.NameMaxLength),
            AtUtc = atUtc,
        };
    }
}
