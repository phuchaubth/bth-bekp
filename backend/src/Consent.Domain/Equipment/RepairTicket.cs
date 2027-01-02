using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Người thao tác trên phiếu (tài khoản và họ tên lúc thao tác).</summary>
public sealed record RepairActor(Guid? UserId, string Name);

/// <summary>Kết quả xử lý khi kỹ thuật viên báo hoàn thành.</summary>
/// <param name="Fixed">Sửa được: thiết bị về Đang sử dụng (hoặc Trong kho); không sửa được: thiết bị chuyển Hỏng.</param>
public sealed record RepairCompletion(
    bool Fixed,
    RepairCause? Cause,
    string? CauseNote,
    string? Resolution,
    RepairAction? Action,
    decimal LaborHours,
    decimal ExternalCost);

/// <summary>Dời hạn khi hết tạm dừng: (hạn cũ, lúc bắt đầu dừng, lúc làm tiếp) → hạn mới.</summary>
public delegate DateTimeOffset RepairDueShift(DateTimeOffset dueUtc, DateTimeOffset pausedAtUtc, DateTimeOffset resumedAtUtc);

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT (quyết định 70), như ứng dụng Quản lý trang thiết bị CNTT: khoa báo hỏng, kỹ thuật viên tiếp nhận,
/// xử lý (tạm dừng khi chờ linh kiện, gửi hãng: đồng hồ SLA dừng, hết dừng thì dời hạn), hoàn thành; người báo hoặc trưởng khoa
/// nghiệm thu (QĐ-01: kỹ thuật viên không tự nghiệm thu), quá số ngày không phản hồi thì tự nghiệm thu. Mỗi thao tác ghi một dòng
/// nhật ký của phiếu.
/// </summary>
public sealed class RepairTicket : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 20;
    public const int DescriptionMaxLength = 2000;
    public const int PhoneMaxLength = 20;
    public const int NameMaxLength = 200;
    public const int NoteMaxLength = 1000;
    public const int ResolutionMaxLength = 2000;
    public const int VendorTicketMaxLength = 50;
    public const decimal MaxLaborHours = 1000m;
    public const decimal MaxCost = 10_000_000_000m;

    private readonly List<RepairTicketEntry> _entries = [];

    private RepairTicket(Guid id)
        : base(id)
    {
    }

    public string Number { get; private set; } = string.Empty;

    public Guid AssetId { get; private set; }

    /// <summary>Mã, tên tài sản lúc báo (mã không đổi; tên có thể sửa sau).</summary>
    public string AssetCode { get; private set; } = string.Empty;

    public string AssetName { get; private set; } = string.Empty;

    /// <summary>Khoa sử dụng thiết bị lúc báo; trống là thiết bị trong kho Phòng CNTT.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Khoa trọng yếu lúc báo (hạn xử lý rút ngắn, có thể tính 24/7).</summary>
    public bool Critical { get; private set; }

    public Guid? ReporterUserId { get; private set; }

    public string ReporterName { get; private set; } = string.Empty;

    public string? ContactPhone { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public RepairPriority Priority { get; private set; }

    public RepairStatus Status { get; private set; }

    /// <summary>Trạng thái thiết bị trước khi báo hỏng (khôi phục khi hủy phiếu, sửa xong thiết bị trong kho về kho).</summary>
    public AssetStatus PreviousAssetStatus { get; private set; }

    public DateTimeOffset ReportedAtUtc { get; private set; }

    public DateTimeOffset DueAtUtc { get; private set; }

    public DateTimeOffset? ReceivedAtUtc { get; private set; }

    public DateTimeOffset? StartedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public DateTimeOffset? AcceptedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    /// <summary>Đồng hồ SLA đang dừng từ lúc này (chờ linh kiện, gửi hãng khi tham số cho dừng).</summary>
    public DateTimeOffset? PausedAtUtc { get; private set; }

    /// <summary>Tổng thời gian đã dừng (giây), trừ khỏi thời gian xử lý.</summary>
    public long PausedSeconds { get; private set; }

    public Guid? TechnicianUserId { get; private set; }

    public string? TechnicianName { get; private set; }

    public RepairMethod? Method { get; private set; }

    public string? VendorTicketNumber { get; private set; }

    public DateTimeOffset? SentToVendorAtUtc { get; private set; }

    public DateOnly? VendorPromisedDate { get; private set; }

    public DateTimeOffset? ReturnedFromVendorAtUtc { get; private set; }

    public bool? Fixed { get; private set; }

    public RepairCause? Cause { get; private set; }

    public string? CauseNote { get; private set; }

    public string? Resolution { get; private set; }

    public RepairAction? Action { get; private set; }

    public decimal LaborHours { get; private set; }

    public decimal ExternalCost { get; private set; }

    public Guid? AcceptedByUserId { get; private set; }

    public string? AcceptedByName { get; private set; }

    public bool AutoAccepted { get; private set; }

    public int? Rating { get; private set; }

    public string? Feedback { get; private set; }

    /// <summary>Số lần khoa không đồng ý nghiệm thu, trả lại kỹ thuật viên.</summary>
    public int ReturnCount { get; private set; }

    public string? CancelReason { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<RepairTicketEntry> Entries => _entries;

    /// <summary>Phiếu còn việc (chưa nghiệm thu, chưa hủy): thiết bị không báo hỏng thêm, không điều chuyển, thanh lý.</summary>
    public bool IsOpen => Status is not (RepairStatus.Accepted or RepairStatus.Cancelled);

    public bool IsClosed => !IsOpen;

    public bool IsPaused => PausedAtUtc is not null;

    /// <summary>Quá hạn: chưa hoàn thành, đồng hồ không dừng, đã qua hạn.</summary>
    public bool IsOverdue(DateTimeOffset nowUtc) =>
        Status is RepairStatus.New or RepairStatus.Received or RepairStatus.InProgress or RepairStatus.WaitingParts or RepairStatus.SentToVendor
        && !IsPaused
        && nowUtc > DueAtUtc;

    public bool CompletedOnTime => CompletedAtUtc is { } completed && completed <= DueAtUtc;

    /// <summary>Hãng đã quá ngày hẹn trả mà thiết bị chưa về.</summary>
    public bool VendorLate(DateOnly today) => Status == RepairStatus.SentToVendor && VendorPromisedDate is { } promised && promised < today;

    /// <summary>Thời gian xử lý hiệu dụng: từ lúc báo đến lúc hoàn thành, trừ thời gian tạm dừng.</summary>
    public TimeSpan? ResolutionTime => CompletedAtUtc is { } completed
        ? TimeSpan.FromSeconds(Math.Max(0, (completed - ReportedAtUtc).TotalSeconds - PausedSeconds))
        : null;

    public static RepairTicket Report(
        string number,
        Asset asset,
        string? description,
        RepairPriority priority,
        string? contactPhone,
        bool critical,
        DateTimeOffset dueAtUtc,
        RepairActor reporter,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(asset);
        CheckActor(reporter);
        if (!Enum.IsDefined(priority))
        {
            throw new DomainException("Mức ưu tiên không hợp lệ.");
        }

        if (!Asset.ManualStatuses.Contains(asset.Status))
        {
            throw new DomainException($"Thiết bị đang {EquipmentText.LowerFirst(Asset.StatusLabel(asset.Status))}, không báo hỏng được.");
        }

        if (dueAtUtc <= nowUtc)
        {
            throw new DomainException("Hạn xử lý phải sau lúc báo.");
        }

        var ticket = new RepairTicket(Guid.CreateVersion7())
        {
            Number = EquipmentText.Required(number, NumberMaxLength, "Số phiếu"),
            AssetId = asset.Id,
            AssetCode = asset.Code,
            AssetName = asset.Name,
            DepartmentId = asset.DepartmentId,
            Critical = critical,
            ReporterUserId = reporter.UserId,
            ReporterName = Clip(reporter.Name, NameMaxLength),
            ContactPhone = EquipmentText.Optional(contactPhone, PhoneMaxLength, "Số điện thoại liên hệ"),
            Description = EquipmentText.RequiredMultiline(description, DescriptionMaxLength, "Mô tả sự cố"),
            Priority = priority,
            Status = RepairStatus.New,
            PreviousAssetStatus = asset.Status,
            ReportedAtUtc = nowUtc,
            DueAtUtc = dueAtUtc,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        ticket.Log(RepairEntryKind.Reported, $"Báo hỏng, mức {EquipmentText.LowerFirst(RepairLabels.Priority(priority))}: {ticket.Description}", reporter, nowUtc);
        return ticket;
    }

    /// <summary>
    /// Kỹ thuật viên tiếp nhận (hoặc Phòng CNTT giao, giao lại); đổi mức ưu tiên thì máy chủ tính lại hạn từ lúc báo
    /// (<paramref name="dueAtUtc"/>).
    /// </summary>
    public void Receive(RepairActor technician, RepairMethod method, RepairPriority priority, DateTimeOffset dueAtUtc, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(technician);
        CheckActor(by);
        Require(RepairStatus.New, RepairStatus.Received);
        if (technician.UserId is null)
        {
            throw new DomainException("Chọn kỹ thuật viên.");
        }

        if (!Enum.IsDefined(method) || !Enum.IsDefined(priority))
        {
            throw new DomainException("Hình thức xử lý hoặc mức ưu tiên không hợp lệ.");
        }

        var reassigned = TechnicianUserId is not null && TechnicianUserId != technician.UserId;
        var priorityChanged = priority != Priority;
        TechnicianUserId = technician.UserId;
        TechnicianName = Clip(technician.Name, NameMaxLength);
        Method = method;
        if (priorityChanged)
        {
            Priority = priority;
            DueAtUtc = dueAtUtc;
        }

        ReceivedAtUtc ??= nowUtc;
        Status = RepairStatus.Received;
        var text = technician.UserId == by.UserId
            ? $"Tiếp nhận, {EquipmentText.LowerFirst(RepairLabels.Method(method))}"
            : $"{(reassigned ? "Giao lại" : "Giao")} cho {TechnicianName}, {EquipmentText.LowerFirst(RepairLabels.Method(method))}";
        if (priorityChanged)
        {
            text += $"; đổi mức ưu tiên thành {EquipmentText.LowerFirst(RepairLabels.Priority(priority))}";
        }

        Log(RepairEntryKind.Received, text + ".", by, nowUtc);
    }

    /// <summary>Bắt đầu xử lý, hoặc làm tiếp sau khi chờ linh kiện, nhận thiết bị từ hãng về.</summary>
    public void Start(RepairActor by, DateTimeOffset nowUtc, RepairDueShift? shiftDue)
    {
        CheckActor(by);
        Require(RepairStatus.Received, RepairStatus.WaitingParts, RepairStatus.SentToVendor);
        var text = Status switch
        {
            RepairStatus.WaitingParts => "Có linh kiện, làm tiếp",
            RepairStatus.SentToVendor => "Nhận thiết bị từ hãng về, làm tiếp",
            _ => "Bắt đầu xử lý",
        };
        if (Status == RepairStatus.SentToVendor)
        {
            ReturnedFromVendorAtUtc = nowUtc;
        }

        EndPause(nowUtc, shiftDue);
        StartedAtUtc ??= nowUtc;
        Status = RepairStatus.InProgress;
        Log(RepairEntryKind.Started, text + ".", by, nowUtc);
    }

    /// <summary>
    /// Chờ linh kiện hoặc gửi hãng, bảo hành; <paramref name="stopClock"/> (tham số) dừng đồng hồ SLA trong thời gian chờ.
    /// </summary>
    public void Pause(
        RepairStatus reason,
        bool stopClock,
        string? vendorTicketNumber,
        DateOnly? vendorPromisedDate,
        string? note,
        RepairActor by,
        DateTimeOffset nowUtc)
    {
        CheckActor(by);
        if (reason is not (RepairStatus.WaitingParts or RepairStatus.SentToVendor))
        {
            throw new DomainException("Chỉ tạm dừng khi chờ linh kiện hoặc gửi hãng.");
        }

        Require(RepairStatus.Received, RepairStatus.InProgress, RepairStatus.WaitingParts, RepairStatus.SentToVendor);
        if (Status == reason)
        {
            throw new DomainException($"Phiếu đang {EquipmentText.LowerFirst(RepairLabels.Status(reason))}.");
        }

        var noteText = EquipmentText.Multiline(note, NoteMaxLength, "Ghi chú");
        var parts = new List<string> { reason == RepairStatus.WaitingParts ? "Chờ linh kiện" : "Gửi hãng, bảo hành" };
        if (reason == RepairStatus.SentToVendor)
        {
            VendorTicketNumber = EquipmentText.Optional(vendorTicketNumber, VendorTicketMaxLength, "Số phiếu của hãng");
            VendorPromisedDate = vendorPromisedDate;
            SentToVendorAtUtc = nowUtc;
            ReturnedFromVendorAtUtc = null;
            if (VendorTicketNumber is not null)
            {
                parts.Add($"số phiếu hãng {VendorTicketNumber}");
            }

            if (vendorPromisedDate is { } promised)
            {
                parts.Add($"hẹn trả {promised:dd/MM/yyyy}");
            }
        }

        if (noteText is not null)
        {
            parts.Add(noteText);
        }

        StartedAtUtc ??= nowUtc;
        if (stopClock)
        {
            PausedAtUtc ??= nowUtc;
            parts.Add("đồng hồ SLA dừng");
        }

        Status = reason;
        Log(RepairEntryKind.Paused, string.Join(", ", parts) + ".", by, nowUtc);
    }

    public void Complete(RepairCompletion completion, RepairActor by, DateTimeOffset nowUtc, RepairDueShift? shiftDue)
    {
        ArgumentNullException.ThrowIfNull(completion);
        CheckActor(by);
        Require(RepairStatus.Received, RepairStatus.InProgress, RepairStatus.WaitingParts, RepairStatus.SentToVendor);
        var resolution = EquipmentText.RequiredMultiline(completion.Resolution, ResolutionMaxLength, "Biện pháp khắc phục");
        if (completion.Cause is { } cause && !Enum.IsDefined(cause))
        {
            throw new DomainException("Nhóm nguyên nhân không hợp lệ.");
        }

        if (completion.Action is { } action && !Enum.IsDefined(action))
        {
            throw new DomainException("Hành động khắc phục không hợp lệ.");
        }

        if (completion.LaborHours < 0 || completion.LaborHours > MaxLaborHours)
        {
            throw new DomainException($"Giờ công từ 0 đến {MaxLaborHours:0}.");
        }

        if (completion.ExternalCost < 0 || completion.ExternalCost > MaxCost)
        {
            throw new DomainException("Chi phí thuê ngoài không hợp lệ.");
        }

        if (Status == RepairStatus.SentToVendor)
        {
            ReturnedFromVendorAtUtc = nowUtc;
        }

        EndPause(nowUtc, shiftDue);
        Fixed = completion.Fixed;
        Cause = completion.Cause;
        CauseNote = EquipmentText.Multiline(completion.CauseNote, NoteMaxLength, "Nguyên nhân");
        Resolution = resolution;
        Action = completion.Action;
        LaborHours = Math.Round(completion.LaborHours, 2);
        ExternalCost = Math.Round(completion.ExternalCost, 0);
        StartedAtUtc ??= nowUtc;
        CompletedAtUtc = nowUtc;
        Status = RepairStatus.Completed;
        var outcome = completion.Fixed ? "Hoàn thành" : "Hoàn thành, không sửa được (thiết bị chuyển Hỏng)";
        Log(RepairEntryKind.Completed, $"{outcome}: {resolution}", by, nowUtc);
    }

    /// <summary>
    /// QĐ-01: người báo hỏng hoặc trưởng khoa (quyền nghiệm thu) của khoa có thiết bị được nghiệm thu; kỹ thuật viên xử lý phiếu không
    /// tự nghiệm thu.
    /// </summary>
    public bool CanAccept(Guid? userId, bool departmentHead, IReadOnlyCollection<Guid> userDepartments)
    {
        ArgumentNullException.ThrowIfNull(userDepartments);
        if (userId is null || userId == TechnicianUserId)
        {
            return false;
        }

        return userId == ReporterUserId || (departmentHead && DepartmentId is { } department && userDepartments.Contains(department));
    }

    public void Accept(RepairActor by, int? rating, string? feedback, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        Require(RepairStatus.Completed);
        if (rating is < 1 or > 5)
        {
            throw new DomainException("Đánh giá từ 1 đến 5 sao.");
        }

        Rating = rating;
        Feedback = EquipmentText.Multiline(feedback, NoteMaxLength, "Ý kiến");
        AcceptedByUserId = by.UserId;
        AcceptedByName = Clip(by.Name, NameMaxLength);
        AcceptedAtUtc = nowUtc;
        AutoAccepted = false;
        Status = RepairStatus.Accepted;
        var text = rating is { } stars ? $"Nghiệm thu, đánh giá {stars}/5" : "Nghiệm thu";
        Log(RepairEntryKind.Accepted, Feedback is null ? text + "." : $"{text}: {Feedback}", by, nowUtc);
    }

    /// <summary>QĐ-01: hoàn thành quá <paramref name="days"/> ngày mà khoa không phản hồi thì tự nghiệm thu; 0 là tắt.</summary>
    public bool AutoAccept(int days, DateTimeOffset nowUtc)
    {
        if (days <= 0 || Status != RepairStatus.Completed || CompletedAtUtc is not { } completed || completed.AddDays(days) > nowUtc)
        {
            return false;
        }

        AcceptedByUserId = null;
        AcceptedByName = $"Hệ thống (tự nghiệm thu sau {days} ngày)";
        AcceptedAtUtc = nowUtc;
        AutoAccepted = true;
        Status = RepairStatus.Accepted;
        Log(RepairEntryKind.Accepted, $"Tự nghiệm thu: khoa không phản hồi sau {days} ngày.", new RepairActor(null, "Hệ thống"), nowUtc);
        return true;
    }

    /// <summary>Khoa không đồng ý nghiệm thu: trả lại kỹ thuật viên (về Đang xử lý), ghi lý do.</summary>
    public void Return(string? reason, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        Require(RepairStatus.Completed);
        var text = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do trả lại");
        CompletedAtUtc = null;
        Fixed = null;
        ReturnCount++;
        Status = RepairStatus.InProgress;
        Log(RepairEntryKind.Returned, $"Không đồng ý nghiệm thu, trả lại kỹ thuật viên: {text}", by, nowUtc);
    }

    /// <summary>Hủy phiếu (báo nhầm, trùng); phiếu đã hoàn thành thì không hủy.</summary>
    public void Cancel(string? reason, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        Require(RepairStatus.New, RepairStatus.Received, RepairStatus.InProgress, RepairStatus.WaitingParts, RepairStatus.SentToVendor);
        var text = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy");
        PausedAtUtc = null;
        CancelReason = text;
        CancelledAtUtc = nowUtc;
        Status = RepairStatus.Cancelled;
        Log(RepairEntryKind.Cancelled, $"Hủy phiếu: {text}", by, nowUtc);
    }

    /// <summary>Trạng thái thiết bị khi phiếu hoàn thành: sửa được thì về như trước (trong kho) hoặc Đang sử dụng; không thì Hỏng.</summary>
    public AssetStatus AssetStatusAfterCompletion => Fixed == false
        ? AssetStatus.Broken
        : PreviousAssetStatus == AssetStatus.InStock ? AssetStatus.InStock : AssetStatus.InUse;

    private void EndPause(DateTimeOffset nowUtc, RepairDueShift? shiftDue)
    {
        if (PausedAtUtc is not { } paused)
        {
            return;
        }

        PausedSeconds += (long)Math.Max(0, (nowUtc - paused).TotalSeconds);
        if (shiftDue is not null)
        {
            DueAtUtc = shiftDue(DueAtUtc, paused, nowUtc);
        }

        PausedAtUtc = null;
    }

    private void Require(params RepairStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new DomainException($"Phiếu đang {EquipmentText.LowerFirst(RepairLabels.Status(Status))}, không làm được thao tác này.");
        }
    }

    private void Log(RepairEntryKind kind, string text, RepairActor actor, DateTimeOffset nowUtc)
    {
        _entries.Add(RepairTicketEntry.Create(Id, kind, text, actor, nowUtc));
        UpdatedAtUtc = nowUtc;
    }

    private static void CheckActor(RepairActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (string.IsNullOrWhiteSpace(actor.Name))
        {
            throw new DomainException("Thiếu người thao tác.");
        }
    }

    private static string Clip(string value, int maxLength)
    {
        var text = value.Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}

/// <summary>Một dòng nhật ký của phiếu sửa chữa (ai, lúc nào, làm gì).</summary>
public sealed class RepairTicketEntry : Entity
{
    public const int TextMaxLength = 2500;

    private RepairTicketEntry(Guid id)
        : base(id)
    {
    }

    public Guid TicketId { get; private set; }

    public RepairEntryKind Kind { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public Guid? ActorUserId { get; private set; }

    public string ActorName { get; private set; } = string.Empty;

    public DateTimeOffset AtUtc { get; private set; }

    internal static RepairTicketEntry Create(Guid ticketId, RepairEntryKind kind, string text, RepairActor actor, DateTimeOffset atUtc)
    {
        var trimmed = text.Trim();
        var name = actor.Name.Trim();
        return new RepairTicketEntry(Guid.CreateVersion7())
        {
            TicketId = ticketId,
            Kind = kind,
            Text = trimmed.Length <= TextMaxLength ? trimmed : string.Concat(trimmed.AsSpan(0, TextMaxLength - 1), "…"),
            ActorUserId = actor.UserId,
            ActorName = name.Length <= RepairTicket.NameMaxLength ? name : name[..RepairTicket.NameMaxLength],
            AtUtc = atUtc,
        };
    }
}
