using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Trạng thái đợt kiểm kê.</summary>
public enum InventoryStatus
{
    /// <summary>Đang kiểm kê: quét tem, ghi nhận được.</summary>
    Open,

    /// <summary>Đã khóa sổ: không sửa kết quả.</summary>
    Closed,
}

/// <summary>Tình trạng thực tế ghi khi kiểm kê.</summary>
public enum InventoryCondition
{
    /// <summary>Tốt, đang dùng được.</summary>
    Good,

    /// <summary>Hỏng.</summary>
    Broken,

    /// <summary>Không sử dụng (để không, không ai dùng).</summary>
    Unused,
}

/// <summary>Kết quả đối chiếu một dòng kiểm kê với sổ sách (SRS FR-KK-09).</summary>
public enum InventoryResult
{
    /// <summary>Chưa kiểm (đợt đang mở).</summary>
    Pending,

    /// <summary>Thấy đúng khoa, tình trạng phù hợp sổ.</summary>
    Matched,

    /// <summary>Có trên sổ, không tìm thấy (đợt đã khóa sổ).</summary>
    Missing,

    /// <summary>Thấy nhưng không có trong danh sách của đợt (ngoài phạm vi hoặc chưa có hồ sơ).</summary>
    Extra,

    /// <summary>Thấy ở khoa khác khoa trên sổ.</summary>
    WrongLocation,

    /// <summary>Thấy đúng khoa nhưng tình trạng khác sổ (hỏng mà sổ ghi đang dùng…).</summary>
    WrongCondition,
}

/// <summary>Kết quả ghi khi quét tem hoặc tìm theo mã.</summary>
/// <param name="FoundDepartmentId">Khoa nơi thấy thiết bị; <c>null</c> là kho Phòng CNTT.</param>
public sealed record InventoryFinding(Guid? FoundDepartmentId, InventoryCondition Condition, bool NeedsRelabel, string? Note);

/// <summary>
/// Đợt kiểm kê thiết bị CNTT (quyết định 70, phần 70c; SRS 4.9): lập đợt thì chốt danh sách tài sản trên sổ trong phạm vi (FR-KK-02),
/// tổ kiểm kê quét tem hoặc tìm theo mã để ghi nhận (mỗi tài sản một dòng, quét lại thì cập nhật — BR-KK-01), ghi tài sản thừa; khóa
/// sổ thì không sửa được nữa. Kết quả không tự thay đổi sổ tài sản (BR-KK-03): Phòng CNTT xử lý chênh lệch sau.
/// </summary>
public sealed class InventoryAudit : Entity, IAuditableEntity
{
    public const int NameMaxLength = 200;
    public const int ScopeMaxLength = 1000;
    public const int NoteMaxLength = 1000;

    private readonly List<InventoryLine> _lines = [];

    private InventoryAudit(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Phạm vi dạng chữ (tên các khoa, hoặc toàn viện) lúc lập đợt.</summary>
    public string ScopeLabel { get; private set; } = string.Empty;

    public string? Note { get; private set; }

    public InventoryStatus Status { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public string? ClosedByName { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<InventoryLine> Lines => _lines;

    /// <summary>Lập đợt và chốt danh sách tài sản trên sổ (chưa thanh lý) trong phạm vi.</summary>
    public static InventoryAudit Open(
        string? name, string scopeLabel, string? note, IReadOnlyCollection<Asset> assets, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(by);
        var audit = new InventoryAudit(Guid.CreateVersion7())
        {
            Name = EquipmentText.Required(name, NameMaxLength, "Tên đợt kiểm kê"),
            ScopeLabel = EquipmentText.Required(scopeLabel, ScopeMaxLength, "Phạm vi"),
            Note = EquipmentText.Multiline(note, NoteMaxLength, "Ghi chú"),
            Status = InventoryStatus.Open,
            CreatedByUserId = by.UserId,
            CreatedByName = EquipmentText.Required(by.Name, RepairTicket.NameMaxLength, "Người lập"),
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        var listed = assets.Where(a => !a.IsDisposed).ToList();
        if (listed.Count == 0)
        {
            throw new DomainException("Phạm vi không có tài sản nào trên sổ.");
        }

        foreach (var asset in listed.OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            audit._lines.Add(InventoryLine.Expected(audit.Id, asset));
        }

        return audit;
    }

    public InventoryLine? LineFor(Guid assetId) => _lines.FirstOrDefault(l => l.AssetId == assetId);

    /// <summary>
    /// Ghi nhận một tài sản có hồ sơ (quét tem, tìm theo mã). Có trong danh sách thì cập nhật dòng đó; không có (ngoài phạm vi, đã
    /// thanh lý) thì thêm dòng thừa. Trả về dòng và việc đã ghi trước đó chưa (quét lại).
    /// </summary>
    public (InventoryLine Line, bool Again) Record(Asset asset, InventoryFinding finding, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(asset);
        RequireOpen();
        var line = LineFor(asset.Id);
        if (line is null)
        {
            line = InventoryLine.Unlisted(Id, asset);
            _lines.Add(line);
        }

        var again = line.Found;
        line.Record(finding, by, nowUtc);
        return (line, again);
    }

    /// <summary>Ghi tài sản thừa chưa có hồ sơ (tem không đọc được, không có mã trong phần mềm): bắt buộc mô tả.</summary>
    public InventoryLine RecordUnknown(string? code, string? description, InventoryFinding finding, RepairActor by, DateTimeOffset nowUtc)
    {
        RequireOpen();
        var line = InventoryLine.Unknown(Id, code, description);
        line.Record(finding, by, nowUtc);
        _lines.Add(line);
        return line;
    }

    /// <summary>Khóa sổ: không quét, sửa kết quả được nữa; tài sản chưa thấy tính là thiếu.</summary>
    public void Close(RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        RequireOpen();
        Status = InventoryStatus.Closed;
        ClosedAtUtc = nowUtc;
        ClosedByName = EquipmentText.Required(by.Name, RepairTicket.NameMaxLength, "Người khóa sổ");
        UpdatedAtUtc = nowUtc;
    }

    public InventoryResult ResultOf(InventoryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.ResultWhen(Status == InventoryStatus.Closed);
    }

    private void RequireOpen()
    {
        if (Status != InventoryStatus.Open)
        {
            throw new DomainException("Đợt kiểm kê đã khóa sổ.");
        }
    }
}

/// <summary>
/// Một dòng kiểm kê: tài sản trên sổ lúc lập đợt (mã, tên, khoa, vị trí, trạng thái) và kết quả thấy thực tế (nơi thấy, tình trạng,
/// cần in lại tem, người ghi, lúc ghi). Dòng thừa là tài sản không có trong danh sách hoặc chưa có hồ sơ.
/// </summary>
public sealed class InventoryLine : Entity
{
    public const int DescriptionMaxLength = 500;
    public const int NoteMaxLength = 500;

    private InventoryLine(Guid id)
        : base(id)
    {
    }

    public Guid AuditId { get; private set; }

    /// <summary>Tài sản có hồ sơ; trống là tài sản thừa chưa có hồ sơ.</summary>
    public Guid? AssetId { get; private set; }

    /// <summary>Mã trên tem (tài sản chưa có hồ sơ có thể không có mã).</summary>
    public string? Code { get; private set; }

    /// <summary>Tên tài sản trên sổ, hoặc mô tả tài sản thừa chưa có hồ sơ.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Có trong danh sách sổ sách của đợt.</summary>
    public bool Listed { get; private set; }

    public Guid? BookDepartmentId { get; private set; }

    public string? BookLocation { get; private set; }

    public AssetStatus? BookStatus { get; private set; }

    public bool Found { get; private set; }

    /// <summary>Khoa nơi thấy; <c>null</c> là kho Phòng CNTT.</summary>
    public Guid? FoundDepartmentId { get; private set; }

    public InventoryCondition? Condition { get; private set; }

    public bool NeedsRelabel { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset? FoundAtUtc { get; private set; }

    public Guid? FoundByUserId { get; private set; }

    public string? FoundByName { get; private set; }

    /// <summary>Thấy ở khoa khác khoa trên sổ.</summary>
    public bool WrongLocation => Found && Listed && FoundDepartmentId != BookDepartmentId;

    /// <summary>
    /// Tình trạng khác sổ: thấy hỏng mà sổ không ghi hỏng (hay đang sửa, chờ thanh lý); thấy tốt mà sổ ghi hỏng; không ai dùng mà sổ
    /// ghi đang sử dụng.
    /// </summary>
    public bool WrongCondition => Found && Listed && BookStatus is { } book && Condition switch
    {
        InventoryCondition.Broken => book is not (AssetStatus.Broken or AssetStatus.UnderRepair or AssetStatus.PendingDisposal),
        InventoryCondition.Good => book == AssetStatus.Broken,
        InventoryCondition.Unused => book == AssetStatus.InUse,
        _ => false,
    };

    /// <summary>Kết quả đối chiếu: đợt đã khóa sổ thì dòng chưa thấy là thiếu, đợt đang mở là chưa kiểm.</summary>
    public InventoryResult ResultWhen(bool closed) =>
        !Listed ? InventoryResult.Extra
        : !Found ? (closed ? InventoryResult.Missing : InventoryResult.Pending)
        : WrongLocation ? InventoryResult.WrongLocation
        : WrongCondition ? InventoryResult.WrongCondition
        : InventoryResult.Matched;

    internal static InventoryLine Expected(Guid auditId, Asset asset) =>
        new(Guid.CreateVersion7())
        {
            AuditId = auditId,
            AssetId = asset.Id,
            Code = asset.Code,
            Name = asset.Name,
            Listed = true,
            BookDepartmentId = asset.DepartmentId,
            BookLocation = asset.Location,
            BookStatus = asset.Status,
        };

    internal static InventoryLine Unlisted(Guid auditId, Asset asset) =>
        new(Guid.CreateVersion7())
        {
            AuditId = auditId,
            AssetId = asset.Id,
            Code = asset.Code,
            Name = asset.Name,
            Listed = false,
            BookDepartmentId = asset.DepartmentId,
            BookLocation = asset.Location,
            BookStatus = asset.Status,
        };

    internal static InventoryLine Unknown(Guid auditId, string? code, string? description) =>
        new(Guid.CreateVersion7())
        {
            AuditId = auditId,
            Code = EquipmentText.Optional(code, Asset.CodeMaxLength, "Mã trên tem"),
            Name = EquipmentText.Required(description, DescriptionMaxLength, "Mô tả tài sản thừa"),
            Listed = false,
        };

    internal void Record(InventoryFinding finding, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(by);
        if (!Enum.IsDefined(finding.Condition))
        {
            throw new DomainException("Tình trạng không hợp lệ.");
        }

        if (finding.FoundDepartmentId == Guid.Empty)
        {
            throw new DomainException("Khoa nơi thấy không hợp lệ.");
        }

        Note = EquipmentText.Optional(finding.Note, NoteMaxLength, "Ghi chú");
        Found = true;
        FoundDepartmentId = finding.FoundDepartmentId;
        Condition = finding.Condition;
        NeedsRelabel = finding.NeedsRelabel;
        FoundAtUtc = nowUtc;
        FoundByUserId = by.UserId;
        var name = by.Name.Trim();
        FoundByName = name.Length <= RepairTicket.NameMaxLength ? name : name[..RepairTicket.NameMaxLength];
    }
}
