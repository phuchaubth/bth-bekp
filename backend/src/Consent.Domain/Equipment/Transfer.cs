using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Trạng thái phiếu điều chuyển (quyết định 70, phần 70d; QĐ-02 của ứng dụng Quản lý trang thiết bị CNTT).</summary>
public enum TransferStatus
{
    /// <summary>Chờ trưởng khoa đi duyệt.</summary>
    PendingSourceHead,

    /// <summary>Chờ Phòng CNTT duyệt.</summary>
    PendingIt,

    /// <summary>Chờ lãnh đạo duyệt (tổng nguyên giá từ ngưỡng).</summary>
    PendingDirector,

    /// <summary>Đã duyệt đủ các cấp, chờ kỹ thuật viên bàn giao.</summary>
    Approved,

    /// <summary>Đã bàn giao: khoa, vị trí của tài sản đã cập nhật.</summary>
    Completed,

    /// <summary>Bị từ chối ở một cấp (kết thúc phiếu).</summary>
    Rejected,

    /// <summary>Người lập hoặc Phòng CNTT hủy trước khi bàn giao.</summary>
    Cancelled,
}

/// <summary>Cấp duyệt điều chuyển theo QĐ-02.</summary>
public enum TransferStep
{
    /// <summary>Trưởng khoa đi (bỏ qua khi tài sản ở kho Phòng CNTT hoặc chính trưởng khoa đi lập phiếu).</summary>
    SourceHead,

    /// <summary>Phòng CNTT.</summary>
    It,

    /// <summary>Lãnh đạo (khi tổng nguyên giá từ ngưỡng tham số).</summary>
    Director,
}

/// <summary>Loại dòng nhật ký của phiếu điều chuyển.</summary>
public enum TransferEntryKind
{
    Created,
    Approved,
    Rejected,
    Cancelled,
    Completed,
}

/// <summary>Tên tiếng Việt (nhật ký phiếu, thông báo lỗi).</summary>
public static class TransferLabels
{
    public static string Status(TransferStatus status) => status switch
    {
        TransferStatus.PendingSourceHead => "Chờ trưởng khoa đi duyệt",
        TransferStatus.PendingIt => "Chờ phòng quản lý thiết bị duyệt",
        TransferStatus.PendingDirector => "Chờ lãnh đạo duyệt",
        TransferStatus.Approved => "Đã duyệt, chờ bàn giao",
        TransferStatus.Completed => "Đã bàn giao",
        TransferStatus.Rejected => "Bị từ chối",
        TransferStatus.Cancelled => "Đã hủy",
        _ => status.ToString(),
    };

    public static string Step(TransferStep step) => step switch
    {
        TransferStep.SourceHead => "Trưởng khoa đi",
        TransferStep.It => "Phòng quản lý thiết bị",
        TransferStep.Director => "Lãnh đạo",
        _ => step.ToString(),
    };
}

/// <summary>
/// Phiếu điều chuyển thiết bị CNTT (quyết định 70, phần 70d; SRS 4.7, QĐ-02): một hoặc nhiều tài sản cùng nơi đi (một khoa hoặc kho
/// Phòng CNTT) sang một nơi đến khác. Duyệt theo thứ tự trưởng khoa đi → Phòng CNTT → lãnh đạo (khi tổng nguyên giá từ ngưỡng);
/// người lập không tự duyệt, mỗi người duyệt một cấp; từ chối ở cấp nào cũng kết thúc phiếu. Duyệt đủ thì kỹ thuật viên hoặc Phòng
/// CNTT bàn giao: tài sản chuyển sang nơi đến. Mỗi thao tác ghi một dòng nhật ký.
/// </summary>
public sealed class TransferTicket : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 20;
    public const int ReasonMaxLength = 1000;
    public const int NoteMaxLength = 1000;

    /// <summary>Số tài sản tối đa của một phiếu.</summary>
    public const int MaxAssets = 50;

    private readonly List<TransferItem> _items = [];
    private readonly List<TransferEntry> _entries = [];

    private TransferTicket(Guid id)
        : base(id)
    {
    }

    public string Number { get; private set; } = string.Empty;

    /// <summary>Khoa đi; <c>null</c> là kho Phòng CNTT.</summary>
    public Guid? FromDepartmentId { get; private set; }

    /// <summary>Khoa đến; <c>null</c> là kho Phòng CNTT.</summary>
    public Guid? ToDepartmentId { get; private set; }

    /// <summary>Vị trí đặt máy ở nơi đến (trống thì xóa vị trí cũ khi bàn giao).</summary>
    public string? ToLocation { get; private set; }

    /// <summary>Người nhận ở nơi đến, ghi làm người sử dụng của tài sản khi bàn giao.</summary>
    public string? ReceiverName { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public DateOnly? ExpectedDate { get; private set; }

    /// <summary>Tổng nguyên giá các tài sản lúc lập phiếu.</summary>
    public decimal TotalCost { get; private set; }

    /// <summary>Ngưỡng cần lãnh đạo duyệt (tham số) lúc lập phiếu.</summary>
    public decimal DirectorThreshold { get; private set; }

    public bool NeedsDirector { get; private set; }

    /// <summary>Phiếu cần cấp trưởng khoa đi (tài sản ở khoa và người lập không phải trưởng khoa đó).</summary>
    public bool NeedsSourceHead { get; private set; }

    public TransferStatus Status { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public Guid? CompletedByUserId { get; private set; }

    public string? CompletedByName { get; private set; }

    public string? HandoverNote { get; private set; }

    /// <summary>Lúc từ chối hoặc hủy.</summary>
    public DateTimeOffset? ClosedAtUtc { get; private set; }

    /// <summary>Lý do từ chối hoặc hủy.</summary>
    public string? CloseReason { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<TransferItem> Items => _items;

    public IReadOnlyList<TransferEntry> Entries => _entries;

    /// <summary>Phiếu còn hiệu lực (chờ duyệt hoặc chờ bàn giao): tài sản không vào phiếu điều chuyển khác (BR-DC-01).</summary>
    public bool IsActive => Status is TransferStatus.PendingSourceHead or TransferStatus.PendingIt or TransferStatus.PendingDirector or TransferStatus.Approved;

    /// <summary>Cấp đang chờ duyệt; <c>null</c> khi không chờ duyệt.</summary>
    public TransferStep? CurrentStep => Status switch
    {
        TransferStatus.PendingSourceHead => TransferStep.SourceHead,
        TransferStatus.PendingIt => TransferStep.It,
        TransferStatus.PendingDirector => TransferStep.Director,
        _ => null,
    };

    /// <summary>Các cấp phải duyệt theo thứ tự.</summary>
    public IReadOnlyList<TransferStep> Steps =>
    [
        .. NeedsSourceHead ? [TransferStep.SourceHead] : Array.Empty<TransferStep>(),
        TransferStep.It,
        .. NeedsDirector ? [TransferStep.Director] : Array.Empty<TransferStep>(),
    ];

    /// <summary>
    /// Lập phiếu. Tài sản phải cùng nơi đi, chưa thanh lý, không chờ thanh lý; tài sản đang sửa chữa chỉ điều chuyển về kho Phòng CNTT
    /// (BR-DC-02). <paramref name="creatorIsSourceHead"/>: người lập là trưởng khoa đi thì lập phiếu là đồng ý giao, bỏ qua cấp trưởng
    /// khoa.
    /// </summary>
    public static TransferTicket Create(
        string number,
        IReadOnlyCollection<Asset> assets,
        Guid? toDepartmentId,
        string? toLocation,
        string? receiverName,
        string? reason,
        DateOnly? expectedDate,
        decimal directorThreshold,
        bool creatorIsSourceHead,
        RepairActor by,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(assets);
        CheckActor(by);
        if (assets.Count == 0)
        {
            throw new DomainException("Chọn tài sản cần điều chuyển.");
        }

        if (assets.Count > MaxAssets)
        {
            throw new DomainException($"Mỗi phiếu tối đa {MaxAssets} tài sản.");
        }

        if (assets.Select(a => a.Id).Distinct().Count() != assets.Count)
        {
            throw new DomainException("Một tài sản chỉ chọn một lần.");
        }

        var from = assets.First().DepartmentId;
        if (assets.Any(a => a.DepartmentId != from))
        {
            throw new DomainException("Các tài sản phải cùng nơi đi (cùng một khoa hoặc cùng kho thiết bị): lập mỗi nơi một phiếu.");
        }

        if (toDepartmentId == Guid.Empty)
        {
            throw new DomainException("Khoa nhận không hợp lệ.");
        }

        if (toDepartmentId == from)
        {
            throw new DomainException("Nơi đến phải khác nơi đi.");
        }

        foreach (var asset in assets.OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            CheckMovable(asset, toDepartmentId);
        }

        if (directorThreshold < 0)
        {
            throw new DomainException("Ngưỡng cần lãnh đạo duyệt không hợp lệ.");
        }

        var ticket = new TransferTicket(Guid.CreateVersion7())
        {
            Number = EquipmentText.Required(number, NumberMaxLength, "Số phiếu"),
            FromDepartmentId = from,
            ToDepartmentId = toDepartmentId,
            ToLocation = EquipmentText.Optional(toLocation, Asset.LocationMaxLength, "Vị trí mới"),
            ReceiverName = EquipmentText.Optional(receiverName, Asset.AssignedToMaxLength, "Người nhận"),
            Reason = EquipmentText.RequiredMultiline(reason, ReasonMaxLength, "Lý do điều chuyển"),
            ExpectedDate = expectedDate,
            TotalCost = assets.Sum(a => a.Cost),
            DirectorThreshold = directorThreshold,
            NeedsSourceHead = from is not null && !creatorIsSourceHead,
            CreatedByUserId = by.UserId,
            CreatedByName = Clip(by.Name, RepairTicket.NameMaxLength),
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        ticket.NeedsDirector = ticket.TotalCost >= directorThreshold;
        ticket.Status = ticket.NeedsSourceHead ? TransferStatus.PendingSourceHead : TransferStatus.PendingIt;
        foreach (var asset in assets.OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            ticket._items.Add(TransferItem.Create(ticket.Id, asset));
        }

        var text = $"Lập phiếu điều chuyển {assets.Count} tài sản: {ticket.Reason}";
        if (from is not null && creatorIsSourceHead)
        {
            text += " (trưởng khoa đi lập phiếu, không cần duyệt cấp khoa)";
        }

        ticket.Log(TransferEntryKind.Created, null, text, by, nowUtc);
        return ticket;
    }

    /// <summary>
    /// QĐ-02: người xem duyệt (hoặc từ chối) được cấp đang chờ không. Trưởng khoa đi: quyền duyệt và thuộc khoa đi; Phòng CNTT; lãnh
    /// đạo. Người lập không tự duyệt; người đã duyệt một cấp không duyệt cấp khác của cùng phiếu.
    /// </summary>
    public bool CanDecide(Guid? userId, bool departmentHead, bool manage, bool director, IReadOnlyCollection<Guid> userDepartments)
    {
        ArgumentNullException.ThrowIfNull(userDepartments);
        if (userId is null || userId == CreatedByUserId || ApprovedBy(userId.Value))
        {
            return false;
        }

        return Status switch
        {
            TransferStatus.PendingSourceHead => departmentHead && FromDepartmentId is { } from && userDepartments.Contains(from),
            TransferStatus.PendingIt => manage,
            TransferStatus.PendingDirector => director,
            _ => false,
        };
    }

    /// <summary>Duyệt cấp đang chờ; cấp cuối duyệt xong thì phiếu chờ bàn giao.</summary>
    public void Approve(string? comment, RepairActor by, DateTimeOffset nowUtc)
    {
        var step = RequireDecision(by);
        var text = EquipmentText.Multiline(comment, NoteMaxLength, "Ý kiến");
        Status = step switch
        {
            TransferStep.SourceHead => TransferStatus.PendingIt,
            TransferStep.It when NeedsDirector => TransferStatus.PendingDirector,
            _ => TransferStatus.Approved,
        };
        if (Status == TransferStatus.Approved)
        {
            ApprovedAtUtc = nowUtc;
        }

        var label = $"Duyệt cấp {TransferLabels.Step(step)}";
        Log(TransferEntryKind.Approved, step, text is null ? label + "." : $"{label}: {text}", by, nowUtc);
    }

    /// <summary>Từ chối ở cấp đang chờ (bắt buộc lý do): phiếu kết thúc, tài sản không đổi.</summary>
    public void Reject(string? reason, RepairActor by, DateTimeOffset nowUtc)
    {
        var step = RequireDecision(by);
        var text = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do từ chối");
        Close(TransferStatus.Rejected, text, nowUtc);
        Log(TransferEntryKind.Rejected, step, $"Từ chối ở cấp {TransferLabels.Step(step)}: {text}", by, nowUtc);
    }

    /// <summary>Hủy phiếu chưa bàn giao (bắt buộc lý do). Quyền hủy (người lập, Phòng CNTT) do tầng nghiệp vụ kiểm tra.</summary>
    public void Cancel(string? reason, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        RequireActive();
        var text = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy");
        Close(TransferStatus.Cancelled, text, nowUtc);
        Log(TransferEntryKind.Cancelled, null, $"Hủy phiếu: {text}", by, nowUtc);
    }

    /// <summary>
    /// Bàn giao phiếu đã duyệt đủ: kiểm tra lại từng tài sản (vẫn ở nơi đi, chưa thanh lý, đang sửa thì chỉ về kho), ghi tình trạng lúc
    /// bàn giao rồi chuyển tài sản sang nơi đến (vị trí, người nhận theo phiếu).
    /// </summary>
    /// <param name="assets">Đúng các tài sản của phiếu (bản đang theo dõi để lưu thay đổi).</param>
    /// <param name="conditions">Tình trạng lúc bàn giao theo mã tài sản (không ghi là trống).</param>
    public void Complete(
        IReadOnlyCollection<Asset> assets, IReadOnlyDictionary<Guid, string?> conditions, string? note, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(conditions);
        CheckActor(by);
        if (Status != TransferStatus.Approved)
        {
            throw new DomainException($"Phiếu {EquipmentText.LowerFirst(TransferLabels.Status(Status))}, chưa bàn giao được.");
        }

        var byId = assets.ToDictionary(a => a.Id);
        if (byId.Count != _items.Count || _items.Any(i => !byId.ContainsKey(i.AssetId)))
        {
            throw new DomainException("Danh sách tài sản bàn giao không khớp phiếu.");
        }

        if (conditions.Keys.Any(id => _items.All(i => i.AssetId != id)))
        {
            throw new DomainException("Tình trạng ghi cho tài sản không có trong phiếu.");
        }

        foreach (var item in _items)
        {
            var asset = byId[item.AssetId];
            if (asset.DepartmentId != FromDepartmentId)
            {
                throw new DomainException($"Tài sản {item.AssetCode} không còn ở nơi đi của phiếu (hồ sơ đã sửa): hủy phiếu này và lập phiếu mới.");
            }

            CheckMovable(asset, ToDepartmentId);
        }

        var handoverNote = EquipmentText.Multiline(note, NoteMaxLength, "Ghi chú bàn giao");
        var recorded = _items.ToDictionary(
            i => i.Id,
            i => EquipmentText.Optional(conditions.GetValueOrDefault(i.AssetId), TransferItem.ConditionMaxLength, $"Tình trạng {i.AssetCode}"));
        foreach (var item in _items)
        {
            item.Hand(recorded[item.Id]);
            byId[item.AssetId].MoveTo(ToDepartmentId, ToLocation, ReceiverName, nowUtc);
        }

        HandoverNote = handoverNote;
        CompletedAtUtc = nowUtc;
        CompletedByUserId = by.UserId;
        CompletedByName = Clip(by.Name, RepairTicket.NameMaxLength);
        Status = TransferStatus.Completed;
        Log(TransferEntryKind.Completed, null, handoverNote is null ? "Bàn giao xong." : $"Bàn giao xong: {handoverNote}", by, nowUtc);
    }

    private bool ApprovedBy(Guid userId) => _entries.Any(e => e.Kind == TransferEntryKind.Approved && e.ActorUserId == userId);

    private static void CheckMovable(Asset asset, Guid? toDepartmentId)
    {
        if (asset.Status is AssetStatus.Disposed or AssetStatus.PendingDisposal)
        {
            throw new DomainException($"Tài sản {asset.Code} {EquipmentText.LowerFirst(Asset.StatusLabel(asset.Status))}, không điều chuyển được.");
        }

        if (asset.Status == AssetStatus.UnderRepair && toDepartmentId is not null)
        {
            throw new DomainException($"Tài sản {asset.Code} đang sửa chữa: chỉ điều chuyển về kho thiết bị.");
        }
    }

    private TransferStep RequireDecision(RepairActor by)
    {
        CheckActor(by);
        if (CurrentStep is not { } step)
        {
            throw new DomainException($"Phiếu {EquipmentText.LowerFirst(TransferLabels.Status(Status))}, không chờ duyệt.");
        }

        if (by.UserId is null || by.UserId == CreatedByUserId)
        {
            throw new DomainException("Người lập phiếu không tự duyệt phiếu của mình.");
        }

        if (ApprovedBy(by.UserId.Value))
        {
            throw new DomainException("Mỗi người chỉ duyệt một cấp của phiếu.");
        }

        return step;
    }

    private void RequireActive()
    {
        if (!IsActive)
        {
            throw new DomainException($"Phiếu {EquipmentText.LowerFirst(TransferLabels.Status(Status))}, không làm được thao tác này.");
        }
    }

    private void Close(TransferStatus status, string reason, DateTimeOffset nowUtc)
    {
        CloseReason = reason;
        ClosedAtUtc = nowUtc;
        Status = status;
        foreach (var item in _items)
        {
            item.Release();
        }
    }

    private void Log(TransferEntryKind kind, TransferStep? step, string text, RepairActor actor, DateTimeOffset nowUtc)
    {
        _entries.Add(TransferEntry.Create(Id, kind, step, text, actor, nowUtc));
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

/// <summary>
/// Một tài sản trong phiếu điều chuyển: chép mã, tên, serial, nguyên giá, vị trí cũ lúc lập phiếu (in biên bản đúng như lúc lập);
/// <see cref="Active"/> đánh dấu phiếu còn hiệu lực để cơ sở dữ liệu chặn một tài sản nằm trong hai phiếu cùng lúc (BR-DC-01).
/// </summary>
public sealed class TransferItem : Entity
{
    public const int ConditionMaxLength = 500;

    private TransferItem(Guid id)
        : base(id)
    {
    }

    public Guid TransferId { get; private set; }

    public Guid AssetId { get; private set; }

    public string AssetCode { get; private set; } = string.Empty;

    public string AssetName { get; private set; } = string.Empty;

    public string? SerialNumber { get; private set; }

    public decimal Cost { get; private set; }

    public string? FromLocation { get; private set; }

    /// <summary>Tình trạng ghi lúc bàn giao.</summary>
    public string? Condition { get; private set; }

    public bool Active { get; private set; }

    internal static TransferItem Create(Guid transferId, Asset asset) => new(Guid.CreateVersion7())
    {
        TransferId = transferId,
        AssetId = asset.Id,
        AssetCode = asset.Code,
        AssetName = asset.Name,
        SerialNumber = asset.SerialNumber,
        Cost = asset.Cost,
        FromLocation = asset.Location,
        Active = true,
    };

    internal void Hand(string? condition)
    {
        Condition = condition;
        Active = false;
    }

    internal void Release() => Active = false;
}

/// <summary>Một dòng nhật ký của phiếu điều chuyển (ai, lúc nào, cấp nào, làm gì).</summary>
public sealed class TransferEntry : Entity
{
    public const int TextMaxLength = 1500;

    private TransferEntry(Guid id)
        : base(id)
    {
    }

    public Guid TransferId { get; private set; }

    public TransferEntryKind Kind { get; private set; }

    public TransferStep? Step { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public Guid? ActorUserId { get; private set; }

    public string ActorName { get; private set; } = string.Empty;

    public DateTimeOffset AtUtc { get; private set; }

    internal static TransferEntry Create(Guid transferId, TransferEntryKind kind, TransferStep? step, string text, RepairActor actor, DateTimeOffset atUtc)
    {
        var trimmed = text.Trim();
        var name = actor.Name.Trim();
        return new TransferEntry(Guid.CreateVersion7())
        {
            TransferId = transferId,
            Kind = kind,
            Step = step,
            Text = trimmed.Length <= TextMaxLength ? trimmed : string.Concat(trimmed.AsSpan(0, TextMaxLength - 1), "…"),
            ActorUserId = actor.UserId,
            ActorName = name.Length <= RepairTicket.NameMaxLength ? name : name[..RepairTicket.NameMaxLength],
            AtUtc = atUtc,
        };
    }
}
