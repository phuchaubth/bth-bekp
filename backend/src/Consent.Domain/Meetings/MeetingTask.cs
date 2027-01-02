using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Meetings;

/// <summary>
/// Việc giao sau họp (quyết định 85c): người tổ chức, chủ trì hoặc thư ký giao cho một nhân viên (trong hay ngoài cuộc họp), có hạn hoàn
/// thành. Người nhận ghi tiến độ, báo xong; người giao (người tổ chức, chủ trì, thư ký) xác nhận hoàn thành hoặc trả lại (ghi lý do),
/// sửa, hủy việc. Mỗi thao tác ghi một mốc vào lịch sử (<see cref="Events"/>). Giao cho nhiều người thì mỗi người một việc.
/// </summary>
public sealed class MeetingTask : Entity, IAuditableEntity
{
    public const int TitleMaxLength = 500;
    public const int DetailMaxLength = 2000;
    public const int NoteMaxLength = 1000;

    /// <summary>Số việc tối đa của một cuộc họp.</summary>
    public const int MaxPerMeeting = 300;

    /// <summary>Hạn còn từ 0 đến 2 ngày là sắp đến hạn (nhắc trên menu).</summary>
    public const int DueSoonDays = 2;

    /// <summary>Hạn xa nhất: 2 năm sau ngày giao.</summary>
    public const int MaxDueDays = 730;

    private readonly List<MeetingTaskEvent> _events = [];

    private MeetingTask(Guid id)
        : base(id)
    {
    }

    public Guid MeetingId { get; private set; }

    /// <summary>Nội dung công việc.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Yêu cầu chi tiết, sản phẩm cần nộp.</summary>
    public string? Detail { get; private set; }

    public Guid AssigneeUserId { get; private set; }

    public string AssigneeName { get; private set; } = string.Empty;

    /// <summary>Khoa/phòng chính của người nhận lúc giao.</summary>
    public Guid? AssigneeDepartmentId { get; private set; }

    public DateOnly DueDate { get; private set; }

    public MeetingTaskStatus Status { get; private set; }

    public Guid AssignedByUserId { get; private set; }

    public string AssignedByName { get; private set; } = string.Empty;

    public DateTimeOffset AssignedAtUtc { get; private set; }

    /// <summary>Ghi chú tiến độ, báo xong gần nhất của người nhận.</summary>
    public string? LastNote { get; private set; }

    public DateTimeOffset? ReportedAtUtc { get; private set; }

    public string? ConfirmedByName { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>Lần cuối người nhận mở việc (việc mới giao chưa xem thì nhắc trên menu).</summary>
    public DateTimeOffset? SeenAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<MeetingTaskEvent> Events => _events;

    /// <summary>Còn phải làm: mới giao hoặc đang làm.</summary>
    public bool IsOpen => Status is MeetingTaskStatus.Assigned or MeetingTaskStatus.InProgress;

    public bool IsClosed => Status is MeetingTaskStatus.Done or MeetingTaskStatus.Cancelled;

    /// <summary>Quá hạn: còn phải làm mà đã qua ngày hạn (giờ Việt Nam).</summary>
    public bool IsOverdue(DateOnly today) => IsOpen && today > DueDate;

    /// <summary>Sắp đến hạn: còn phải làm, hạn trong <see cref="DueSoonDays"/> ngày tới (kể cả hôm nay).</summary>
    public bool IsDueSoon(DateOnly today) => IsOpen && DueDate >= today && DueDate.DayNumber - today.DayNumber <= DueSoonDays;

    /// <summary>Việc mới giao người nhận chưa mở.</summary>
    public bool IsUnseen => Status == MeetingTaskStatus.Assigned && SeenAtUtc is null;

    /// <summary>Giao việc: phải có nội dung; hạn từ hôm nay đến 2 năm sau.</summary>
    public static MeetingTask Assign(
        Guid meetingId,
        string? title,
        string? detail,
        MeetingPerson assignee,
        DateOnly dueDate,
        MeetingActor by,
        DateOnly today,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(assignee);
        ArgumentNullException.ThrowIfNull(by);
        if (assignee.UserId == Guid.Empty)
        {
            throw new DomainException("Chọn người thực hiện.");
        }

        var task = new MeetingTask(Guid.CreateVersion7())
        {
            MeetingId = meetingId,
            AssigneeUserId = assignee.UserId,
            AssigneeName = PersonnelText.Clip(assignee.Name, Meeting.NameMaxLength),
            AssigneeDepartmentId = assignee.DepartmentId,
            Status = MeetingTaskStatus.Assigned,
            AssignedByUserId = by.UserId,
            AssignedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength),
            AssignedAtUtc = nowUtc,
        };
        task.SetContent(title, detail, dueDate, today);
        task.UpdatedAtUtc = nowUtc;
        task.AddEvent(MeetingTaskEventKind.Assigned, null, by, nowUtc);
        return task;
    }

    /// <summary>Người giao sửa nội dung, hạn của việc chưa xong, chưa hủy; đổi hạn thì hạn mới không trước hôm nay.</summary>
    public void Edit(string? title, string? detail, DateOnly dueDate, MeetingActor by, DateOnly today, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureNotClosed("sửa");
        var oldDue = DueDate;
        SetContent(title, detail, dueDate, dueDate == oldDue ? null : today);
        UpdatedAtUtc = nowUtc;
        AddEvent(
            MeetingTaskEventKind.Edited,
            dueDate == oldDue ? null : $"Đổi hạn từ {PersonnelText.Date(oldDue)} sang {PersonnelText.Date(dueDate)}",
            by,
            nowUtc);
    }

    /// <summary>Người nhận ghi tiến độ (việc còn phải làm): phải ghi nội dung.</summary>
    public void Progress(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (!IsOpen)
        {
            throw new DomainException(Status == MeetingTaskStatus.Reported
                ? "Việc đã báo xong, đang chờ xác nhận."
                : "Việc đã xong hoặc đã hủy, không ghi tiến độ được.");
        }

        var text = PersonnelText.RequiredMultiline(note, NoteMaxLength, "Tiến độ");
        Status = MeetingTaskStatus.InProgress;
        LastNote = text;
        SeenAtUtc ??= nowUtc;
        UpdatedAtUtc = nowUtc;
        AddEvent(MeetingTaskEventKind.Progress, text, by, nowUtc);
    }

    /// <summary>Người nhận báo xong (việc còn phải làm): phải ghi kết quả; chờ người giao xác nhận.</summary>
    public void Report(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (!IsOpen)
        {
            throw new DomainException(Status == MeetingTaskStatus.Reported
                ? "Việc đã báo xong, đang chờ xác nhận."
                : "Việc đã xong hoặc đã hủy.");
        }

        var text = PersonnelText.RequiredMultiline(note, NoteMaxLength, "Kết quả thực hiện");
        Status = MeetingTaskStatus.Reported;
        LastNote = text;
        ReportedAtUtc = nowUtc;
        SeenAtUtc ??= nowUtc;
        UpdatedAtUtc = nowUtc;
        AddEvent(MeetingTaskEventKind.Reported, text, by, nowUtc);
    }

    /// <summary>Người giao xác nhận hoàn thành (việc chưa xong, chưa hủy, kể cả khi người nhận chưa báo xong).</summary>
    public void Confirm(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureNotClosed("xác nhận");
        var text = PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú");
        Status = MeetingTaskStatus.Done;
        ConfirmedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        CompletedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
        AddEvent(MeetingTaskEventKind.Confirmed, text, by, nowUtc);
    }

    /// <summary>Người giao trả lại việc đã báo xong: phải ghi lý do; người nhận làm tiếp.</summary>
    public void Return(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != MeetingTaskStatus.Reported)
        {
            throw new DomainException("Chỉ trả lại được việc người nhận đã báo xong.");
        }

        var text = PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do trả lại");
        Status = MeetingTaskStatus.InProgress;
        ReportedAtUtc = null;
        UpdatedAtUtc = nowUtc;
        AddEvent(MeetingTaskEventKind.Returned, text, by, nowUtc);
    }

    /// <summary>Người giao hủy việc chưa xong: phải ghi lý do.</summary>
    public void Cancel(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureNotClosed("hủy");
        var text = PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do hủy việc");
        Status = MeetingTaskStatus.Cancelled;
        UpdatedAtUtc = nowUtc;
        AddEvent(MeetingTaskEventKind.Cancelled, text, by, nowUtc);
    }

    /// <summary>Người nhận mở việc.</summary>
    public void See(DateTimeOffset nowUtc) => SeenAtUtc ??= nowUtc;

    /// <summary>Việc còn nhận file (người nhận, người giao đính kèm): chưa xong, chưa hủy.</summary>
    public void EnsureNotClosed(string action)
    {
        if (Status == MeetingTaskStatus.Done)
        {
            throw new DomainException($"Việc đã hoàn thành, không {action} được.");
        }

        if (Status == MeetingTaskStatus.Cancelled)
        {
            throw new DomainException($"Việc đã hủy, không {action} được.");
        }
    }

    /// <param name="today">Ngày để kiểm tra hạn không trước hôm nay; <c>null</c> khi giữ hạn cũ (không kiểm tra lại).</param>
    private void SetContent(string? title, string? detail, DateOnly dueDate, DateOnly? today)
    {
        if (today is { } day)
        {
            if (dueDate < day)
            {
                throw new DomainException("Hạn hoàn thành không được trước hôm nay.");
            }

            if (dueDate.DayNumber - day.DayNumber > MaxDueDays)
            {
                throw new DomainException("Hạn hoàn thành tối đa 2 năm.");
            }
        }

        Title = PersonnelText.RequiredMultiline(title, TitleMaxLength, "Nội dung công việc");
        Detail = PersonnelText.Multiline(detail, DetailMaxLength, "Yêu cầu chi tiết");
        DueDate = dueDate;
    }

    private void AddEvent(MeetingTaskEventKind kind, string? note, MeetingActor by, DateTimeOffset nowUtc) =>
        _events.Add(MeetingTaskEvent.Create(Id, kind, note, by, nowUtc));
}

/// <summary>Một mốc trong lịch sử của việc: giao, sửa, tiến độ, báo xong, trả lại, xác nhận, hủy.</summary>
public sealed class MeetingTaskEvent : Entity
{
    private MeetingTaskEvent(Guid id)
        : base(id)
    {
    }

    public Guid TaskId { get; private set; }

    public MeetingTaskEventKind Kind { get; private set; }

    public string? Note { get; private set; }

    public Guid ByUserId { get; private set; }

    public string ByName { get; private set; } = string.Empty;

    public DateTimeOffset AtUtc { get; private set; }

    internal static MeetingTaskEvent Create(Guid taskId, MeetingTaskEventKind kind, string? note, MeetingActor by, DateTimeOffset nowUtc) =>
        new(Guid.CreateVersion7())
        {
            TaskId = taskId,
            Kind = kind,
            Note = note,
            ByUserId = by.UserId,
            ByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength),
            AtUtc = nowUtc,
        };
}
