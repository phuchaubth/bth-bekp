using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Trạng thái hồ sơ thanh lý (quyết định 70, phần 70d; SRS 4.8, QĐ-03 của ứng dụng Quản lý trang thiết bị CNTT).</summary>
public enum DisposalStatus
{
    /// <summary>Chờ lãnh đạo duyệt: tài sản đang Chờ thanh lý.</summary>
    PendingApproval,

    /// <summary>Lãnh đạo đã duyệt (có số, ngày quyết định), chờ Phòng CNTT thực hiện và ghi giảm.</summary>
    Approved,

    /// <summary>Đã thanh lý, ghi giảm: tài sản Đã thanh lý.</summary>
    Completed,

    /// <summary>Lãnh đạo không duyệt: tài sản về trạng thái trước.</summary>
    Rejected,

    /// <summary>Phòng CNTT hủy hồ sơ trước khi ghi giảm: tài sản về trạng thái trước.</summary>
    Cancelled,
}

/// <summary>Hình thức thanh lý.</summary>
public enum DisposalMethod
{
    Sale,
    Destruction,
    Handover,
    Other,
}

/// <summary>Xử lý ổ lưu trữ đã tháo (QĐ-03).</summary>
public enum DiskHandling
{
    /// <summary>Lưu kho Phòng CNTT (theo dõi đến khi hủy).</summary>
    Stored,

    /// <summary>Đã hủy vật lý, có biên bản.</summary>
    Destroyed,
}

/// <summary>Loại dòng nhật ký của hồ sơ thanh lý.</summary>
public enum DisposalEntryKind
{
    Created,
    DiskRecorded,
    Approved,
    Rejected,
    Cancelled,
    Completed,
}

/// <summary>Tài sản đưa vào hồ sơ và loại của nó có ổ lưu trữ dữ liệu không (bắt buộc ghi nhận tháo ổ, QĐ-03).</summary>
public sealed record DisposalAsset(Asset Asset, bool HasStorage);

/// <summary>Ghi nhận tháo ổ lưu trữ (QĐ-03): serial ổ, người tháo, ngày tháo, nơi lưu, xử lý sau đó (hủy vật lý thì có ngày và số biên bản).</summary>
public sealed record DiskRemoval(
    string? Serial,
    string? RemovedBy,
    DateOnly? RemovedOn,
    string? StoragePlace,
    DiskHandling Handling,
    DateOnly? DestroyedOn,
    string? DestructionMinutes);

/// <summary>Kết quả thực hiện thanh lý: hình thức, ngày, đơn vị mua hoặc tiếp nhận, giá trị thu, ghi chú.</summary>
public sealed record DisposalCompletion(DisposalMethod Method, DateOnly? DisposedOn, string? Recipient, decimal Proceeds, string? Note);

/// <summary>Tên tiếng Việt (nhật ký, thông báo lỗi, lý lịch thiết bị).</summary>
public static class DisposalLabels
{
    public static string Status(DisposalStatus status) => status switch
    {
        DisposalStatus.PendingApproval => "Chờ lãnh đạo duyệt",
        DisposalStatus.Approved => "Đã duyệt, chờ thực hiện",
        DisposalStatus.Completed => "Đã thanh lý",
        DisposalStatus.Rejected => "Không được duyệt",
        DisposalStatus.Cancelled => "Đã hủy",
        _ => status.ToString(),
    };

    public static string Method(DisposalMethod method) => method switch
    {
        DisposalMethod.Sale => "Bán",
        DisposalMethod.Destruction => "Tiêu hủy",
        DisposalMethod.Handover => "Chuyển giao cho đơn vị khác",
        DisposalMethod.Other => "Khác",
        _ => method.ToString(),
    };

    public static string Handling(DiskHandling handling) => handling switch
    {
        DiskHandling.Stored => "Lưu kho",
        DiskHandling.Destroyed => "Hủy vật lý",
        _ => handling.ToString(),
    };
}

/// <summary>
/// Hồ sơ thanh lý thiết bị CNTT (quyết định 70, phần 70d; SRS 4.8, QĐ-03): Phòng CNTT lập hồ sơ cho các tài sản hỏng, lạc hậu (tài sản
/// chuyển Chờ thanh lý, khóa điều chuyển, báo hỏng); thiết bị có ổ lưu trữ phải ghi nhận tháo ổ (serial, người tháo, nơi lưu, xử lý)
/// trước khi ghi giảm; lãnh đạo duyệt (số, ngày quyết định) hoặc không duyệt; Phòng CNTT ghi kết quả thực hiện và ghi giảm (tài sản Đã
/// thanh lý). Không duyệt hoặc hủy thì tài sản về trạng thái trước. Mỗi thao tác ghi một dòng nhật ký.
/// </summary>
public sealed class DisposalCase : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 20;
    public const int ReasonMaxLength = 1000;
    public const int NoteMaxLength = 1000;
    public const int DecisionMaxLength = 50;
    public const int RecipientMaxLength = 200;

    /// <summary>Số tài sản tối đa của một hồ sơ.</summary>
    public const int MaxAssets = 100;

    private readonly List<DisposalItem> _items = [];
    private readonly List<DisposalEntry> _entries = [];

    private DisposalCase(Guid id)
        : base(id)
    {
    }

    public string Number { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public DisposalStatus Status { get; private set; }

    /// <summary>Tổng nguyên giá các tài sản lúc lập hồ sơ.</summary>
    public decimal TotalCost { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string? DecisionNumber { get; private set; }

    public DateOnly? DecisionDate { get; private set; }

    public string? ApprovedByName { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public DisposalMethod? Method { get; private set; }

    public DateOnly? DisposedOn { get; private set; }

    public string? Recipient { get; private set; }

    /// <summary>Giá trị thu về (đồng).</summary>
    public decimal Proceeds { get; private set; }

    public string? CompletionNote { get; private set; }

    public string? CompletedByName { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>Lý do không duyệt hoặc hủy.</summary>
    public string? CloseReason { get; private set; }

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<DisposalItem> Items => _items;

    public IReadOnlyList<DisposalEntry> Entries => _entries;

    /// <summary>Hồ sơ còn hiệu lực (chưa ghi giảm, chưa bị từ chối, chưa hủy).</summary>
    public bool IsActive => Status is DisposalStatus.PendingApproval or DisposalStatus.Approved;

    /// <summary>Tài sản có ổ lưu trữ chưa ghi nhận tháo ổ (chặn ghi giảm, QĐ-03).</summary>
    public IReadOnlyList<DisposalItem> MissingDiskRecords => [.. _items.Where(i => i.HasStorage && !i.DiskRecorded)];

    /// <summary>Lập hồ sơ: tài sản chưa thanh lý, không nằm trong hồ sơ khác, không đang sửa chữa; tài sản chuyển Chờ thanh lý.</summary>
    public static DisposalCase Create(string number, IReadOnlyCollection<DisposalAsset> assets, string? reason, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(assets);
        CheckActor(by);
        if (assets.Count == 0)
        {
            throw new DomainException("Chọn tài sản cần thanh lý.");
        }

        if (assets.Count > MaxAssets)
        {
            throw new DomainException($"Mỗi hồ sơ tối đa {MaxAssets} tài sản.");
        }

        if (assets.Select(a => a.Asset.Id).Distinct().Count() != assets.Count)
        {
            throw new DomainException("Một tài sản chỉ chọn một lần.");
        }

        var ordered = assets.OrderBy(a => a.Asset.Code, StringComparer.Ordinal).ToList();
        foreach (var (asset, _) in ordered)
        {
            if (asset.Status is AssetStatus.Disposed or AssetStatus.PendingDisposal or AssetStatus.UnderRepair)
            {
                throw new DomainException($"Tài sản {asset.Code} {EquipmentText.LowerFirst(Asset.StatusLabel(asset.Status))}, không đưa vào hồ sơ thanh lý được.");
            }
        }

        var disposal = new DisposalCase(Guid.CreateVersion7())
        {
            Number = EquipmentText.Required(number, NumberMaxLength, "Số hồ sơ"),
            Reason = EquipmentText.RequiredMultiline(reason, ReasonMaxLength, "Lý do thanh lý"),
            Status = DisposalStatus.PendingApproval,
            TotalCost = ordered.Sum(a => a.Asset.Cost),
            CreatedByUserId = by.UserId,
            CreatedByName = Clip(by.Name, RepairTicket.NameMaxLength),
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        foreach (var (asset, hasStorage) in ordered)
        {
            disposal._items.Add(DisposalItem.Create(disposal.Id, asset, hasStorage));
            asset.SetStatus(AssetStatus.PendingDisposal, nowUtc);
        }

        disposal.Log(DisposalEntryKind.Created, $"Lập hồ sơ thanh lý {assets.Count} tài sản: {disposal.Reason}", by, nowUtc);
        return disposal;
    }

    /// <summary>
    /// Ghi nhận (hoặc sửa) việc tháo ổ lưu trữ của một tài sản có ổ, khi hồ sơ chưa bị từ chối, hủy. Sau khi ghi giảm vẫn ghi được hủy
    /// vật lý ổ đang lưu kho (theo dõi ổ thu hồi đến khi hủy); ổ đã hủy thì không sửa.
    /// </summary>
    public DisposalItem RecordDisk(Guid assetId, DiskRemoval removal, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(removal);
        CheckActor(by);
        if (Status is DisposalStatus.Rejected or DisposalStatus.Cancelled)
        {
            throw new DomainException($"Hồ sơ {EquipmentText.LowerFirst(DisposalLabels.Status(Status))}, không ghi nhận tháo ổ được.");
        }

        var item = _items.FirstOrDefault(i => i.AssetId == assetId) ?? throw new DomainException("Tài sản không có trong hồ sơ.");
        if (!item.HasStorage)
        {
            throw new DomainException($"Tài sản {item.AssetCode} không thuộc loại có ổ lưu trữ.");
        }

        if (item.DiskHandling == DiskHandling.Destroyed)
        {
            throw new DomainException($"Ổ lưu trữ của {item.AssetCode} đã hủy vật lý, không sửa được.");
        }

        if (Status == DisposalStatus.Completed && (removal.Handling != DiskHandling.Destroyed || !item.DiskRecorded))
        {
            throw new DomainException("Hồ sơ đã thanh lý: chỉ ghi được hủy vật lý ổ đang lưu kho.");
        }

        item.RecordDisk(removal);
        var text = removal.Handling == DiskHandling.Destroyed
            ? $"Ổ lưu trữ của {item.AssetCode} (serial {item.DiskSerial}): hủy vật lý ngày {item.DestroyedOn:dd/MM/yyyy}, biên bản {item.DestructionMinutes}."
            : $"Tháo ổ lưu trữ của {item.AssetCode} (serial {item.DiskSerial}), người tháo {item.DiskRemovedBy}, ngày {item.DiskRemovedOn:dd/MM/yyyy}, lưu tại {item.DiskStoragePlace}.";
        Log(DisposalEntryKind.DiskRecorded, text, by, nowUtc);
        return item;
    }

    /// <summary>Lãnh đạo duyệt: số và ngày quyết định thanh lý bắt buộc; người lập không tự duyệt.</summary>
    public void Approve(string? decisionNumber, DateOnly? decisionDate, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        Require(DisposalStatus.PendingApproval);
        RequireNotCreator(by);
        var number = EquipmentText.Required(decisionNumber, DecisionMaxLength, "Số quyết định");
        if (decisionDate is null)
        {
            throw new DomainException("Nhập ngày quyết định.");
        }

        DecisionNumber = number;
        DecisionDate = decisionDate;
        ApprovedByName = Clip(by.Name, RepairTicket.NameMaxLength);
        ApprovedAtUtc = nowUtc;
        Status = DisposalStatus.Approved;
        Log(DisposalEntryKind.Approved, $"Duyệt thanh lý theo quyết định số {number} ngày {decisionDate:dd/MM/yyyy}.", by, nowUtc);
    }

    /// <summary>Lãnh đạo không duyệt (bắt buộc lý do): tài sản về trạng thái trước.</summary>
    public void Reject(string? reason, IReadOnlyCollection<Asset> assets, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        Require(DisposalStatus.PendingApproval);
        RequireNotCreator(by);
        var text = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do không duyệt");
        Close(DisposalStatus.Rejected, text, assets, nowUtc);
        Log(DisposalEntryKind.Rejected, $"Không duyệt thanh lý: {text}", by, nowUtc);
    }

    /// <summary>Hủy hồ sơ chưa ghi giảm (bắt buộc lý do): tài sản về trạng thái trước.</summary>
    public void Cancel(string? reason, IReadOnlyCollection<Asset> assets, RepairActor by, DateTimeOffset nowUtc)
    {
        CheckActor(by);
        Require(DisposalStatus.PendingApproval, DisposalStatus.Approved);
        var text = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy");
        Close(DisposalStatus.Cancelled, text, assets, nowUtc);
        Log(DisposalEntryKind.Cancelled, $"Hủy hồ sơ: {text}", by, nowUtc);
    }

    /// <summary>
    /// Ghi kết quả thực hiện và ghi giảm: hồ sơ đã duyệt, mọi tài sản có ổ lưu trữ đã ghi nhận tháo ổ (QĐ-03); tài sản chuyển Đã thanh lý.
    /// </summary>
    public void Complete(DisposalCompletion completion, IReadOnlyCollection<Asset> assets, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(completion);
        CheckActor(by);
        Require(DisposalStatus.Approved);
        var missing = MissingDiskRecords;
        if (missing.Count > 0)
        {
            throw new DomainException(
                $"Chưa ghi nhận tháo ổ lưu trữ của {string.Join(", ", missing.Select(i => i.AssetCode))}: ghi nhận tháo ổ trước khi ghi giảm (QĐ-03).");
        }

        if (!Enum.IsDefined(completion.Method))
        {
            throw new DomainException("Hình thức thanh lý không hợp lệ.");
        }

        if (completion.DisposedOn is null)
        {
            throw new DomainException("Nhập ngày thực hiện.");
        }

        if (completion.Proceeds is < 0 or > Asset.MaxCost)
        {
            throw new DomainException("Giá trị thu về không hợp lệ.");
        }

        var recipient = EquipmentText.Optional(completion.Recipient, RecipientMaxLength, "Đơn vị mua, tiếp nhận");
        var note = EquipmentText.Multiline(completion.Note, NoteMaxLength, "Ghi chú");
        var byId = Match(assets);
        foreach (var item in _items)
        {
            byId[item.AssetId].SetStatus(AssetStatus.Disposed, nowUtc);
        }

        Method = completion.Method;
        DisposedOn = completion.DisposedOn;
        Recipient = recipient;
        Proceeds = decimal.Round(completion.Proceeds, 0, MidpointRounding.AwayFromZero);
        CompletionNote = note;
        CompletedByName = Clip(by.Name, RepairTicket.NameMaxLength);
        CompletedAtUtc = nowUtc;
        Status = DisposalStatus.Completed;
        var text = $"Thanh lý, ghi giảm: {EquipmentText.LowerFirst(DisposalLabels.Method(completion.Method))} ngày {completion.DisposedOn:dd/MM/yyyy}";
        if (recipient is not null)
        {
            text += $", {recipient}";
        }

        Log(DisposalEntryKind.Completed, note is null ? text + "." : $"{text}: {note}", by, nowUtc);
    }

    private void Close(DisposalStatus status, string reason, IReadOnlyCollection<Asset> assets, DateTimeOffset nowUtc)
    {
        var byId = Match(assets);
        foreach (var item in _items)
        {
            byId[item.AssetId].SetStatus(item.PreviousStatus, nowUtc);
        }

        CloseReason = reason;
        ClosedAtUtc = nowUtc;
        Status = status;
    }

    /// <summary>Đúng các tài sản của hồ sơ, vẫn đang Chờ thanh lý.</summary>
    private Dictionary<Guid, Asset> Match(IReadOnlyCollection<Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        var byId = assets.ToDictionary(a => a.Id);
        if (byId.Count != _items.Count || _items.Any(i => !byId.ContainsKey(i.AssetId)))
        {
            throw new DomainException("Danh sách tài sản không khớp hồ sơ.");
        }

        var moved = _items.Where(i => byId[i.AssetId].Status != AssetStatus.PendingDisposal).Select(i => i.AssetCode).ToList();
        return moved.Count == 0
            ? byId
            : throw new DomainException($"Tài sản {string.Join(", ", moved)} không còn ở trạng thái Chờ thanh lý.");
    }

    private void RequireNotCreator(RepairActor by)
    {
        if (by.UserId is null || by.UserId == CreatedByUserId)
        {
            throw new DomainException("Người lập hồ sơ không tự duyệt hồ sơ của mình.");
        }
    }

    private void Require(params DisposalStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new DomainException($"Hồ sơ {EquipmentText.LowerFirst(DisposalLabels.Status(Status))}, không làm được thao tác này.");
        }
    }

    private void Log(DisposalEntryKind kind, string text, RepairActor actor, DateTimeOffset nowUtc)
    {
        _entries.Add(DisposalEntry.Create(Id, kind, text, actor, nowUtc));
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
/// Một tài sản trong hồ sơ thanh lý: chép mã, tên, serial, nguyên giá, khoa, trạng thái trước (khôi phục khi không duyệt, hủy) lúc lập; ghi
/// nhận tháo ổ lưu trữ với loại có ổ (QĐ-03).
/// </summary>
public sealed class DisposalItem : Entity
{
    public const int SerialMaxLength = 100;
    public const int PersonMaxLength = 200;
    public const int PlaceMaxLength = 200;
    public const int MinutesMaxLength = 50;

    /// <summary>Nơi lưu ổ mặc định khi không ghi.</summary>
    public const string DefaultStoragePlace = EquipmentText.Warehouse;

    private DisposalItem(Guid id)
        : base(id)
    {
    }

    public Guid DisposalId { get; private set; }

    public Guid AssetId { get; private set; }

    public string AssetCode { get; private set; } = string.Empty;

    public string AssetName { get; private set; } = string.Empty;

    public string? SerialNumber { get; private set; }

    public decimal Cost { get; private set; }

    /// <summary>Khoa sử dụng lúc lập hồ sơ; <c>null</c> là kho Phòng CNTT.</summary>
    public Guid? DepartmentId { get; private set; }

    public AssetStatus PreviousStatus { get; private set; }

    /// <summary>Loại thiết bị có ổ lưu trữ dữ liệu (máy tính, máy chủ…): bắt buộc ghi nhận tháo ổ.</summary>
    public bool HasStorage { get; private set; }

    public bool DiskRecorded => DiskSerial is not null;

    public string? DiskSerial { get; private set; }

    public string? DiskRemovedBy { get; private set; }

    public DateOnly? DiskRemovedOn { get; private set; }

    public string? DiskStoragePlace { get; private set; }

    public DiskHandling? DiskHandling { get; private set; }

    public DateOnly? DestroyedOn { get; private set; }

    public string? DestructionMinutes { get; private set; }

    internal static DisposalItem Create(Guid disposalId, Asset asset, bool hasStorage) => new(Guid.CreateVersion7())
    {
        DisposalId = disposalId,
        AssetId = asset.Id,
        AssetCode = asset.Code,
        AssetName = asset.Name,
        SerialNumber = asset.SerialNumber,
        Cost = asset.Cost,
        DepartmentId = asset.DepartmentId,
        PreviousStatus = asset.Status,
        HasStorage = hasStorage,
    };

    internal void RecordDisk(DiskRemoval removal)
    {
        var serial = EquipmentText.Required(removal.Serial, SerialMaxLength, "Serial ổ lưu trữ");
        var removedBy = EquipmentText.Required(removal.RemovedBy, PersonMaxLength, "Người tháo ổ");
        if (removal.RemovedOn is null)
        {
            throw new DomainException("Nhập ngày tháo ổ.");
        }

        var place = EquipmentText.Optional(removal.StoragePlace, PlaceMaxLength, "Nơi lưu ổ") ?? DefaultStoragePlace;
        if (!Enum.IsDefined(removal.Handling))
        {
            throw new DomainException("Cách xử lý ổ không hợp lệ.");
        }

        DateOnly? destroyedOn = null;
        string? minutes = null;
        if (removal.Handling == Equipment.DiskHandling.Destroyed)
        {
            destroyedOn = removal.DestroyedOn ?? throw new DomainException("Nhập ngày hủy ổ.");
            if (destroyedOn < removal.RemovedOn)
            {
                throw new DomainException("Ngày hủy ổ không được trước ngày tháo.");
            }

            minutes = EquipmentText.Required(removal.DestructionMinutes, MinutesMaxLength, "Số biên bản hủy ổ");
        }

        DiskSerial = serial;
        DiskRemovedBy = removedBy;
        DiskRemovedOn = removal.RemovedOn;
        DiskStoragePlace = place;
        DiskHandling = removal.Handling;
        DestroyedOn = destroyedOn;
        DestructionMinutes = minutes;
    }
}

/// <summary>Một dòng nhật ký của hồ sơ thanh lý.</summary>
public sealed class DisposalEntry : Entity
{
    public const int TextMaxLength = 1500;

    private DisposalEntry(Guid id)
        : base(id)
    {
    }

    public Guid DisposalId { get; private set; }

    public DisposalEntryKind Kind { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public Guid? ActorUserId { get; private set; }

    public string ActorName { get; private set; } = string.Empty;

    public DateTimeOffset AtUtc { get; private set; }

    internal static DisposalEntry Create(Guid disposalId, DisposalEntryKind kind, string text, RepairActor actor, DateTimeOffset atUtc)
    {
        var trimmed = text.Trim();
        var name = actor.Name.Trim();
        return new DisposalEntry(Guid.CreateVersion7())
        {
            DisposalId = disposalId,
            Kind = kind,
            Text = trimmed.Length <= TextMaxLength ? trimmed : string.Concat(trimmed.AsSpan(0, TextMaxLength - 1), "…"),
            ActorUserId = actor.UserId,
            ActorName = name.Length <= RepairTicket.NameMaxLength ? name : name[..RepairTicket.NameMaxLength],
            AtUtc = atUtc,
        };
    }
}
