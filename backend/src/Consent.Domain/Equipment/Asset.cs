using System.Globalization;
using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Thông tin hồ sơ tài sản do Phòng CNTT nhập (mọi trường trừ mã, trạng thái và cấu hình).</summary>
public sealed record AssetDetails(
    string Name,
    Guid TypeId,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    Guid? DepartmentId,
    string? Location,
    string? AssignedTo,
    DateOnly? PurchaseDate,
    DateOnly? InServiceDate,
    decimal Cost,
    string? Supplier,
    DateOnly? WarrantyUntil,
    string? ContractNumber,
    string? Notes);

/// <summary>
/// Tài sản (thiết bị) CNTT của bệnh viện (quyết định 70): hồ sơ, khoa đang sử dụng, trạng thái, cấu hình. Không xóa hồ sơ: thiết
/// bị hỏng không dùng nữa thì thanh lý; mọi thay đổi ghi vào dòng thời gian <see cref="AssetEvent"/>.
/// </summary>
public sealed class Asset : Entity, IAuditableEntity
{
    public const int CodeMaxLength = 40;
    public const int NameMaxLength = 250;
    public const int ManufacturerMaxLength = 100;
    public const int ModelMaxLength = 100;
    public const int SerialMaxLength = 100;
    public const int LocationMaxLength = 200;
    public const int AssignedToMaxLength = 100;
    public const int SupplierMaxLength = 200;
    public const int ContractMaxLength = 50;
    public const int NotesMaxLength = 1000;

    /// <summary>Nguyên giá tối đa (VNĐ), chặn gõ nhầm thêm chữ số.</summary>
    public const decimal MaxCost = 100_000_000_000m;

    /// <summary>Trạng thái người quản lý chọn được khi lập, sửa hồ sơ.</summary>
    public static IReadOnlySet<AssetStatus> ManualStatuses { get; } = new HashSet<AssetStatus> { AssetStatus.InStock, AssetStatus.InUse, AssetStatus.Broken };

    private Asset(Guid id)
        : base(id)
    {
    }

    /// <summary>Mã tài sản (dán trên tem QR), không trùng.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public Guid TypeId { get; private set; }

    public string? Manufacturer { get; private set; }

    public string? Model { get; private set; }

    public string? SerialNumber { get; private set; }

    /// <summary>Khoa/phòng đang sử dụng; <c>null</c> là thiết bị trong kho Phòng CNTT.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Vị trí đặt máy (phòng, quầy…).</summary>
    public string? Location { get; private set; }

    /// <summary>Người sử dụng chính (ghi tên, không gắn tài khoản).</summary>
    public string? AssignedTo { get; private set; }

    public AssetStatus Status { get; private set; }

    public DateOnly? PurchaseDate { get; private set; }

    public DateOnly? InServiceDate { get; private set; }

    /// <summary>Nguyên giá (VNĐ).</summary>
    public decimal Cost { get; private set; }

    public string? Supplier { get; private set; }

    public DateOnly? WarrantyUntil { get; private set; }

    /// <summary>Số hợp đồng hoặc hóa đơn mua.</summary>
    public string? ContractNumber { get; private set; }

    public string? Notes { get; private set; }

    public AssetConfiguration Configuration { get; private set; } = AssetConfiguration.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsDisposed => Status == AssetStatus.Disposed;

    public static Asset Create(string code, AssetDetails details, AssetStatus status, AssetConfiguration configuration, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(configuration);
        var normalizedCode = EquipmentText.NormalizeCode(code);
        if (!EquipmentText.IsAssetCode(normalizedCode))
        {
            throw new DomainException($"Mã tài sản: 1 đến {CodeMaxLength} ký tự gồm chữ cái không dấu, chữ số và - _ . /, bắt đầu bằng chữ hoặc số.");
        }

        RequireManualStatus(status);
        var asset = new Asset(Guid.CreateVersion7()) { Code = normalizedCode, CreatedAtUtc = nowUtc, UpdatedAtUtc = nowUtc };
        asset.Apply(details, status);
        asset.Configuration = configuration;
        return asset;
    }

    /// <summary>
    /// Sửa hồ sơ. Trạng thái chỉ đổi giữa Trong kho, Đang sử dụng, Hỏng; tài sản đang sửa chữa, chờ thanh lý giữ nguyên trạng thái
    /// (truyền đúng trạng thái hiện tại). Tài sản đã thanh lý không sửa được. Trả về các trường đã đổi.
    /// </summary>
    public IReadOnlyList<FieldChange> Update(AssetDetails details, AssetStatus status, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        EnsureNotDisposed();
        if (status != Status)
        {
            if (!ManualStatuses.Contains(Status))
            {
                throw new DomainException($"Tài sản đang {EquipmentText.LowerFirst(StatusLabel(Status))}: trạng thái do phiếu đang mở quyết định.");
            }

            RequireManualStatus(status);
        }

        var before = Snapshot();
        Apply(details, status);
        var changes = Diff(before, Snapshot());
        if (changes.Count > 0)
        {
            UpdatedAtUtc = nowUtc;
        }

        return changes;
    }

    /// <summary>Thay cấu hình; trả về các trường đã đổi (rỗng là không đổi gì).</summary>
    public IReadOnlyList<FieldChange> UpdateConfiguration(AssetConfiguration configuration, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        EnsureNotDisposed();
        var changes = Configuration.Compare(configuration);
        if (changes.Count > 0)
        {
            Configuration = configuration;
            UpdatedAtUtc = nowUtc;
        }

        return changes;
    }

    /// <summary>
    /// Phòng TCKT ghi nguyên giá theo sổ kế toán hoặc theo một lần thay đổi nguyên giá (quyết định 91). Số nguyên không âm; tài sản
    /// đã thanh lý không đổi được.
    /// </summary>
    public void SetCost(decimal cost, DateTimeOffset nowUtc)
    {
        EnsureNotDisposed();
        if (cost < 0 || cost > MaxCost || cost != decimal.Truncate(cost))
        {
            throw new DomainException("Nguyên giá: số nguyên không âm (VNĐ), không vượt mức tối đa.");
        }

        Cost = cost;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Nghiệp vụ (sửa chữa, thanh lý) đổi trạng thái tài sản.</summary>
    public void SetStatus(AssetStatus status, DateTimeOffset nowUtc)
    {
        EnsureNotDisposed();
        if (!Enum.IsDefined(status))
        {
            throw new DomainException("Trạng thái tài sản không hợp lệ.");
        }

        Status = status;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Bàn giao theo phiếu điều chuyển: sang khoa khác hoặc về kho Phòng CNTT (<paramref name="departmentId"/> là <c>null</c>). Vị trí,
    /// người sử dụng lấy theo phiếu (trống là xóa). Về kho thì thiết bị đang sử dụng chuyển Trong kho; từ kho ra khoa thì thiết bị trong
    /// kho chuyển Đang sử dụng; hỏng, đang sửa giữ nguyên trạng thái.
    /// </summary>
    public void MoveTo(Guid? departmentId, string? location, string? assignedTo, DateTimeOffset nowUtc)
    {
        EnsureNotDisposed();
        if (departmentId == Guid.Empty)
        {
            throw new DomainException("Khoa nhận không hợp lệ.");
        }

        var newLocation = EquipmentText.Optional(location, LocationMaxLength, "Vị trí");
        var newAssignedTo = EquipmentText.Optional(assignedTo, AssignedToMaxLength, "Người sử dụng");
        DepartmentId = departmentId;
        Location = newLocation;
        AssignedTo = newAssignedTo;
        Status = (departmentId, Status) switch
        {
            (null, AssetStatus.InUse) => AssetStatus.InStock,
            (not null, AssetStatus.InStock) => AssetStatus.InUse,
            _ => Status,
        };
        UpdatedAtUtc = nowUtc;
    }

    public bool IsUnderWarranty(DateOnly today) => WarrantyUntil is { } until && until >= today;

    /// <summary>Số năm đã sử dụng, tính từ ngày đưa vào sử dụng (không có thì ngày mua).</summary>
    public int? AgeYears(DateOnly today)
    {
        var start = InServiceDate ?? PurchaseDate;
        return start is null || start.Value > today ? null : (int)((today.DayNumber - start.Value.DayNumber) / 365.25);
    }

    public static string StatusLabel(AssetStatus status) => status switch
    {
        AssetStatus.InStock => "Trong kho",
        AssetStatus.InUse => "Đang sử dụng",
        AssetStatus.Broken => "Hỏng",
        AssetStatus.UnderRepair => "Đang sửa chữa",
        AssetStatus.PendingDisposal => "Chờ thanh lý",
        AssetStatus.Disposed => "Đã thanh lý",
        _ => status.ToString(),
    };

    private static void RequireManualStatus(AssetStatus status)
    {
        if (!ManualStatuses.Contains(status))
        {
            throw new DomainException("Chọn trạng thái Trong kho, Đang sử dụng hoặc Hỏng.");
        }
    }

    private void EnsureNotDisposed()
    {
        if (IsDisposed)
        {
            throw new DomainException("Tài sản đã thanh lý, không sửa được nữa.");
        }
    }

    private void Apply(AssetDetails details, AssetStatus status)
    {
        if (details.TypeId == Guid.Empty)
        {
            throw new DomainException("Chọn loại thiết bị.");
        }

        if (details.DepartmentId == Guid.Empty)
        {
            throw new DomainException("Khoa sử dụng không hợp lệ.");
        }

        if (status == AssetStatus.InUse && details.DepartmentId is null)
        {
            throw new DomainException("Thiết bị đang sử dụng phải có khoa sử dụng.");
        }

        if (details.Cost is < 0 or > MaxCost)
        {
            throw new DomainException("Nguyên giá không hợp lệ.");
        }

        if (details.PurchaseDate is { } bought && details.InServiceDate is { } used && used < bought)
        {
            throw new DomainException("Ngày đưa vào sử dụng không được trước ngày mua.");
        }

        var name = EquipmentText.Required(details.Name, NameMaxLength, "Tên tài sản");
        var manufacturer = EquipmentText.Optional(details.Manufacturer, ManufacturerMaxLength, "Hãng sản xuất");
        var model = EquipmentText.Optional(details.Model, ModelMaxLength, "Model");
        var serial = EquipmentText.Optional(details.SerialNumber, SerialMaxLength, "Số serial");
        var location = EquipmentText.Optional(details.Location, LocationMaxLength, "Vị trí");
        var assignedTo = EquipmentText.Optional(details.AssignedTo, AssignedToMaxLength, "Người sử dụng");
        var supplier = EquipmentText.Optional(details.Supplier, SupplierMaxLength, "Nhà cung cấp");
        var contract = EquipmentText.Optional(details.ContractNumber, ContractMaxLength, "Số hợp đồng/hóa đơn");
        var notes = EquipmentText.Multiline(details.Notes, NotesMaxLength, "Ghi chú");

        Name = name;
        TypeId = details.TypeId;
        Manufacturer = manufacturer;
        Model = model;
        SerialNumber = serial;
        DepartmentId = details.DepartmentId;
        Location = location;
        AssignedTo = assignedTo;
        Status = status;
        PurchaseDate = details.PurchaseDate;
        InServiceDate = details.InServiceDate;
        Cost = decimal.Round(details.Cost, 0, MidpointRounding.AwayFromZero);
        Supplier = supplier;
        WarrantyUntil = details.WarrantyUntil;
        ContractNumber = contract;
        Notes = notes;
    }

    /// <summary>Giá trị các trường hồ sơ dạng chữ (ngày ISO, số nguyên, mã khoa/loại), để so sánh khi sửa.</summary>
    private Dictionary<string, (string Label, string? Value)> Snapshot() => new(StringComparer.Ordinal)
    {
        [nameof(Name)] = ("Tên tài sản", Name),
        [nameof(TypeId)] = ("Loại thiết bị", TypeId.ToString()),
        [nameof(Manufacturer)] = ("Hãng sản xuất", Manufacturer),
        [nameof(Model)] = ("Model", Model),
        [nameof(SerialNumber)] = ("Số serial", SerialNumber),
        [nameof(DepartmentId)] = ("Khoa sử dụng", DepartmentId?.ToString()),
        [nameof(Location)] = ("Vị trí", Location),
        [nameof(AssignedTo)] = ("Người sử dụng", AssignedTo),
        [nameof(Status)] = ("Trạng thái", Status.ToString()),
        [nameof(PurchaseDate)] = ("Ngày mua", PurchaseDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        [nameof(InServiceDate)] = ("Ngày đưa vào sử dụng", InServiceDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        [nameof(Cost)] = ("Nguyên giá", Cost.ToString("0", CultureInfo.InvariantCulture)),
        [nameof(Supplier)] = ("Nhà cung cấp", Supplier),
        [nameof(WarrantyUntil)] = ("Hạn bảo hành", WarrantyUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        [nameof(ContractNumber)] = ("Số hợp đồng/hóa đơn", ContractNumber),
        [nameof(Notes)] = ("Ghi chú", Notes),
    };

    private static List<FieldChange> Diff(
        Dictionary<string, (string Label, string? Value)> before, Dictionary<string, (string Label, string? Value)> after) =>
    [
        .. before
            .Where(pair => !string.Equals(pair.Value.Value, after[pair.Key].Value, StringComparison.Ordinal))
            .Select(pair => new FieldChange(pair.Key, pair.Value.Label, pair.Value.Value, after[pair.Key].Value)),
    ];
}
