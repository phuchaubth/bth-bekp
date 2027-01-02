using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Điều kiện lọc danh sách tài sản trên giao diện; <paramref name="Group"/> là nhóm CNTT hoặc y tế (quyết định 74).</summary>
public sealed record AssetListQuery(
    string? Search,
    Guid? DepartmentId,
    bool WarehouseOnly,
    Guid? TypeId,
    AssetStatus? Status,
    int Page = 1,
    int PageSize = Paging.DefaultPageSize,
    EquipmentGroup? Group = null);

/// <summary>
/// Tài sản (quyết định 70; thiết bị CNTT và y tế, quyết định 74): danh sách và hồ sơ theo phạm vi khoa, phòng quản lý thiết bị lập
/// và sửa hồ sơ (mã tự sinh theo mẫu), kỹ thuật viên cập nhật cấu hình, in tem QR. Mọi thay đổi ghi vào dòng thời gian của tài sản và nhật ký hệ thống.
/// </summary>
public sealed class AssetService(
    IEquipmentRepository equipment,
    IAssetNumberGenerator numbers,
    IDepartmentRepository departments,
    IUserRepository users,
    EquipmentSettingsService settings,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    IDepreciationRepository? depreciation = null)
{
    /// <summary>Số sự kiện mới nhất hiện trên hồ sơ.</summary>
    public const int EventLimit = 200;

    /// <summary>Số tem tối đa một lần in.</summary>
    public const int LabelLimit = 200;

    private const string Warehouse = EquipmentText.Warehouse;

    private static readonly Error NoAccess = Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");
    private static readonly Error OtherDepartment = Error.Forbidden("equipment.other_department", "Thiết bị thuộc khoa khác, không xem được.");
    private static readonly Error ManageOnly = Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị được lập, sửa hồ sơ tài sản.");
    private static readonly Error NotFound = Error.NotFound("equipment.asset_not_found", "Không tìm thấy tài sản.");

    private bool CanManage => currentUser.HasPermission(Permissions.EquipmentManage);

    private bool CanConfigure => CanManage || currentUser.HasPermission(Permissions.EquipmentRepair);

    public async Task<Result<PagedResult<AssetListItemDto>>> ListAsync(AssetListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var scope = EquipmentAccess.Scope(currentUser);
        if ((query.DepartmentId is { } department && scope is not null && !scope.Contains(department)) || (query.WarehouseOnly && scope is not null))
        {
            return OtherDepartment;
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var search = new AssetSearch(
            string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            scope,
            query.DepartmentId,
            query.WarehouseOnly,
            query.TypeId,
            query.Status,
            page,
            pageSize,
            query.Group is { } group && Enum.IsDefined(group) ? group : null);
        var found = await equipment.SearchAssetsAsync(search, cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var warnDays = (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).WarrantyWarnDays;
        var today = Today();
        var items = found.Items.Select(a => new AssetListItemDto(
                a.Id,
                a.Code,
                a.Name,
                a.TypeId,
                types.TryGetValue(a.TypeId, out var type) ? type.Name : string.Empty,
                type?.Group ?? EquipmentGroup.It,
                a.Model,
                a.SerialNumber,
                a.DepartmentId,
                DepartmentName(a.DepartmentId, names),
                a.Location,
                a.AssignedTo,
                a.Status,
                a.WarrantyUntil,
                ExpiringSoon(a, today, warnDays),
                a.Configuration.Hostname,
                a.Configuration.IpAddress))
            .ToList();
        return new PagedResult<AssetListItemDto>(items, found.Page, found.PageSize, found.TotalCount);
    }

    public async Task<Result<AssetDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var asset = await equipment.GetAssetAsync(id, cancellationToken).ConfigureAwait(false);
        return asset is null ? NotFound
            : !EquipmentAccess.CanSee(currentUser, asset.DepartmentId) ? OtherDepartment
            : await ToDetailAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Hồ sơ theo mã (quét tem QR hoặc gõ mã).</summary>
    public async Task<Result<AssetDetailDto>> GetByCodeAsync(string code, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var normalized = EquipmentText.NormalizeCode(code);
        var asset = EquipmentText.IsAssetCode(normalized)
            ? await equipment.FindAssetByCodeAsync(normalized, cancellationToken).ConfigureAwait(false)
            : null;
        return asset is null ? NotFound
            : !EquipmentAccess.CanSee(currentUser, asset.DepartmentId) ? OtherDepartment
            : await ToDetailAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dữ liệu in tem QR của các tài sản đã chọn (phòng quản lý thiết bị), theo thứ tự mã.</summary>
    public async Task<Result<IReadOnlyList<AssetLabelDto>>> LabelsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (!CanManage)
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị in tem tài sản.");
        }

        if (ids.Count is 0 or > LabelLimit)
        {
            return Error.ValidationField("ids", $"Chọn từ 1 đến {LabelLimit} tài sản để in tem.");
        }

        var assets = await equipment.ListAssetsAsync([.. ids.Distinct()], cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Name);
        return assets
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => new AssetLabelDto(a.Id, a.Code, a.Name, types.GetValueOrDefault(a.TypeId, string.Empty), DepartmentName(a.DepartmentId, names), a.Location))
            .ToList();
    }

    public async Task<Result<AssetDetailDto>> CreateAsync(SaveAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        var checkedRequest = await ValidateAsync(request, null, cancellationToken).ConfigureAwait(false);
        if (checkedRequest.Error is { } invalid)
        {
            return invalid;
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var codeResult = await CodeForAsync(request.Code, checkedRequest.Type!, checkedRequest.Department, current, cancellationToken)
            .ConfigureAwait(false);
        if (codeResult.Error is { } codeError)
        {
            return codeError;
        }

        try
        {
            var now = clock.UtcNow;
            var asset = Asset.Create(codeResult.Code!, Details(request), request.Status!.Value, Configuration(request.Configuration), now);
            var (actorId, actorName) = await ActorAsync(cancellationToken).ConfigureAwait(false);
            var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
            equipment.Add(asset);
            equipment.Add(AssetEvent.Create(
                asset.Id,
                AssetEventKind.Created,
                $"Lập hồ sơ tài sản: {asset.Name} ({checkedRequest.Type!.Name}), {DepartmentName(asset.DepartmentId, names) ?? Warehouse}, {EquipmentText.LowerFirst(Asset.StatusLabel(asset.Status))}.",
                actorId,
                actorName,
                now));
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return await ToDetailAsync(asset, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return EquipmentErrors.Rule(ex);
        }
        catch (ConflictException)
        {
            return Error.ValidationField("code", "Mã tài sản đã có.");
        }
    }

    public async Task<Result<AssetDetailDto>> UpdateAsync(Guid id, SaveAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        if (await equipment.GetAssetAsync(id, cancellationToken).ConfigureAwait(false) is not { } asset)
        {
            return NotFound;
        }

        var checkedRequest = await ValidateAsync(request, asset, cancellationToken).ConfigureAwait(false);
        if (checkedRequest.Error is { } invalid)
        {
            return invalid;
        }

        if ((request.Cost ?? 0) != asset.Cost && await LastClosedDepreciationYearAsync(asset.Id, cancellationToken).ConfigureAwait(false) is { } closedYear)
        {
            return Error.BusinessRule(
                "equipment.cost_locked",
                $"Tài sản đã có hao mòn năm {closedYear} chốt: nguyên giá do Phòng Tài chính kế toán ghi ở Thay đổi nguyên giá, không sửa trên hồ sơ.");
        }

        try
        {
            var now = clock.UtcNow;
            var changes = asset.Update(Details(request), request.Status!.Value, now);
            var configurationChanges = request.Configuration is null
                ? []
                : asset.UpdateConfiguration(Configuration(request.Configuration), now);
            var (actorId, actorName) = await ActorAsync(cancellationToken).ConfigureAwait(false);
            if (changes.Count > 0)
            {
                equipment.Add(AssetEvent.Create(
                    asset.Id, AssetEventKind.Updated, "Sửa hồ sơ: " + await DescribeAsync(changes, cancellationToken).ConfigureAwait(false), actorId, actorName, now));
            }

            if (configurationChanges.Count > 0)
            {
                equipment.Add(AssetEvent.Create(
                    asset.Id, AssetEventKind.ConfigurationChanged, "Đổi cấu hình: " + DescribeConfiguration(configurationChanges), actorId, actorName, now));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return await ToDetailAsync(asset, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return EquipmentErrors.Rule(ex);
        }
    }

    /// <summary>Cập nhật cấu hình máy (phòng quản lý thiết bị, kỹ thuật viên), ví dụ sau khi nâng cấp RAM hoặc cài lại hệ điều hành.</summary>
    public async Task<Result<AssetDetailDto>> UpdateConfigurationAsync(Guid id, SaveAssetConfigurationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanConfigure)
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị, kỹ thuật viên cập nhật cấu hình máy.");
        }

        if (await equipment.GetAssetAsync(id, cancellationToken).ConfigureAwait(false) is not { } asset)
        {
            return NotFound;
        }

        if (ValidateConfiguration(request) is { } invalid)
        {
            return invalid;
        }

        try
        {
            var now = clock.UtcNow;
            var changes = asset.UpdateConfiguration(Configuration(request), now);
            if (changes.Count > 0)
            {
                var (actorId, actorName) = await ActorAsync(cancellationToken).ConfigureAwait(false);
                equipment.Add(AssetEvent.Create(
                    asset.Id, AssetEventKind.ConfigurationChanged, "Đổi cấu hình: " + DescribeConfiguration(changes), actorId, actorName, now));
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            return await ToDetailAsync(asset, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return EquipmentErrors.Rule(ex);
        }
    }

    /// <summary>Hôm nay theo giờ bệnh viện.</summary>
    internal DateOnly Today() => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Năm chốt hao mòn gần nhất có tài sản này (quyết định 91); chưa có thì <c>null</c>.</summary>
    private async Task<int?> LastClosedDepreciationYearAsync(Guid assetId, CancellationToken cancellationToken)
    {
        if (depreciation is null)
        {
            return null;
        }

        var closed = (await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false)).Where(p => p.IsClosed).Select(p => p.Year).ToHashSet();
        if (closed.Count == 0)
        {
            return null;
        }

        var lines = await depreciation.ListLinesForAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
        return lines.Where(l => closed.Contains(l.Year)).Select(l => (int?)l.Year).Max();
    }

    internal static string? DepartmentName(Guid? id, IReadOnlyDictionary<Guid, string> names) =>
        id is { } value ? names.GetValueOrDefault(value) : null;

    internal static bool ExpiringSoon(Asset asset, DateOnly today, int warnDays) =>
        warnDays > 0 && asset.WarrantyUntil is { } until && until >= today && until <= today.AddDays(warnDays) && !asset.IsDisposed;

    private static AssetDetails Details(SaveAssetRequest request) => new(
        request.Name ?? string.Empty,
        request.TypeId ?? Guid.Empty,
        request.Manufacturer,
        request.Model,
        request.SerialNumber,
        request.DepartmentId,
        request.Location,
        request.AssignedTo,
        request.PurchaseDate,
        request.InServiceDate,
        request.Cost ?? 0,
        request.Supplier,
        request.WarrantyUntil,
        request.ContractNumber,
        request.Notes);

    private static AssetConfiguration Configuration(SaveAssetConfigurationRequest? request) =>
        request is null
            ? AssetConfiguration.Empty
            : AssetConfiguration.Create(
                request.Hostname,
                request.IpAddress,
                request.MacAddress,
                request.Cpu,
                request.Ram,
                request.Storage,
                request.OperatingSystem,
                request.License,
                request.Software,
                request.Detail);

    private static Error? ValidateConfiguration(SaveAssetConfigurationRequest? request)
    {
        if (request?.IpAddress is { } ip && !string.IsNullOrWhiteSpace(ip) && !AssetConfiguration.IsIpAddress(ip.Trim()))
        {
            return Error.ValidationField("ipAddress", "Địa chỉ IP không đúng dạng (ví dụ 192.168.1.20).");
        }

        return request?.MacAddress is { } mac && !string.IsNullOrWhiteSpace(mac) && !AssetConfiguration.IsMacAddress(mac.Trim())
            ? Error.ValidationField("macAddress", "Địa chỉ MAC phải có 12 chữ số hệ 16 (ví dụ AA:BB:CC:DD:EE:FF).")
            : null;
    }

    private async Task<(Error? Error, EquipmentType? Type, Department? Department)> ValidateAsync(
        SaveAssetRequest request, Asset? existing, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return (Error.ValidationField("name", "Nhập tên tài sản."), null, null);
        }

        if (request.TypeId is not { } typeId || await equipment.GetTypeAsync(typeId, cancellationToken).ConfigureAwait(false) is not { } type)
        {
            return (Error.ValidationField("typeId", "Chọn loại thiết bị."), null, null);
        }

        if (!type.IsActive && existing?.TypeId != type.Id)
        {
            return (Error.ValidationField("typeId", "Loại thiết bị đã ngưng sử dụng."), null, null);
        }

        Department? department = null;
        if (request.DepartmentId is { } departmentId)
        {
            department = await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
            if (department is null || (!department.IsActive && existing?.DepartmentId != departmentId))
            {
                return (Error.ValidationField("departmentId", "Khoa không có hoặc đã ngưng sử dụng."), null, null);
            }
        }

        if (request.Status is not { } status || !Enum.IsDefined(status))
        {
            return (Error.ValidationField("status", "Chọn trạng thái."), null, null);
        }

        var unchangedWorkflowStatus = existing is not null && existing.Status == status;
        if (!Asset.ManualStatuses.Contains(status) && !unchangedWorkflowStatus)
        {
            return (Error.ValidationField("status", "Chọn trạng thái Trong kho, Đang sử dụng hoặc Hỏng."), null, null);
        }

        if (existing is not null && existing.Status != status && !Asset.ManualStatuses.Contains(existing.Status))
        {
            return (Error.ValidationField(
                "status", $"Tài sản đang {EquipmentText.LowerFirst(Asset.StatusLabel(existing.Status))}: trạng thái do phiếu đang mở quyết định."), null, null);
        }

        if (status == AssetStatus.InUse && request.DepartmentId is null)
        {
            return (Error.ValidationField("departmentId", "Thiết bị đang sử dụng phải có khoa sử dụng."), null, null);
        }

        if (request.Cost is < 0 or > Asset.MaxCost)
        {
            return (Error.ValidationField("cost", "Nguyên giá không hợp lệ."), null, null);
        }

        if (request.PurchaseDate is { } bought && request.InServiceDate is { } used && used < bought)
        {
            return (Error.ValidationField("inServiceDate", "Ngày đưa vào sử dụng không được trước ngày mua."), null, null);
        }

        return (ValidateConfiguration(request.Configuration), type, department);
    }

    private async Task<(Error? Error, string? Code)> CodeForAsync(
        string? typed, EquipmentType type, Department? department, EquipmentSettings current, CancellationToken cancellationToken)
    {
        var code = EquipmentText.NormalizeCode(typed);
        if (code.Length > 0)
        {
            if (!EquipmentText.IsAssetCode(code))
            {
                return (Error.ValidationField(
                    "code", $"Mã tài sản: 1 đến {Asset.CodeMaxLength} ký tự gồm chữ cái không dấu, chữ số và - _ . /, bắt đầu bằng chữ hoặc số."), null);
            }

            return await equipment.AssetCodeExistsAsync(code, null, cancellationToken).ConfigureAwait(false)
                ? (Error.ValidationField("code", "Mã tài sản đã có."), null)
                : (null, code);
        }

        if (!current.AutoAssetCode)
        {
            return (Error.ValidationField("code", "Nhập mã tài sản."), null);
        }

        var generated = await AssetCodes.GenerateAsync(numbers, equipment, current, type, department, Today().Year, null, cancellationToken)
            .ConfigureAwait(false);
        return generated is null
            ? (Error.Conflict("equipment.code_conflict", "Không sinh được mã tài sản không trùng, hãy nhập mã."), null)
            : (null, generated);
    }

    private async Task<AssetDetailDto> ToDetailAsync(Asset asset, CancellationToken cancellationToken)
    {
        var type = await equipment.GetTypeAsync(asset.TypeId, cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var events = await equipment.ListEventsAsync(asset.Id, EventLimit, cancellationToken).ConfigureAwait(false);
        var warnDays = (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).WarrantyWarnDays;
        var today = Today();
        var c = asset.Configuration;
        return new AssetDetailDto(
            asset.Id,
            asset.Code,
            asset.Name,
            asset.TypeId,
            type?.Name ?? string.Empty,
            type?.Group ?? EquipmentGroup.It,
            type?.HasStorage ?? false,
            asset.Manufacturer,
            asset.Model,
            asset.SerialNumber,
            asset.DepartmentId,
            DepartmentName(asset.DepartmentId, names),
            asset.Location,
            asset.AssignedTo,
            asset.Status,
            asset.PurchaseDate,
            asset.InServiceDate,
            asset.Cost,
            asset.Supplier,
            asset.WarrantyUntil,
            asset.IsUnderWarranty(today),
            ExpiringSoon(asset, today, warnDays),
            asset.AgeYears(today),
            type?.LifespanYears ?? EquipmentType.DefaultLifespanYears,
            asset.ContractNumber,
            asset.Notes,
            new AssetConfigurationDto(c.Hostname, c.IpAddress, c.MacAddress, c.Cpu, c.Ram, c.Storage, c.OperatingSystem, c.License, c.Software, c.Detail),
            asset.CreatedAtUtc,
            asset.UpdatedAtUtc,
            [.. events.Select(e => new AssetEventDto(e.Id, e.Kind, e.AtUtc, e.Description, e.ActorName, e.ReferenceId, e.ReferenceNumber))],
            CanManage && !asset.IsDisposed,
            CanConfigure && !asset.IsDisposed);
    }

    private async Task<string> DescribeAsync(IReadOnlyList<FieldChange> changes, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id.ToString(), t => t.Name);
        string Show(string key, string? value) => value is null ? "(trống)" : key switch
        {
            nameof(Asset.DepartmentId) => Guid.TryParse(value, out var id) ? names.GetValueOrDefault(id, value) : value,
            nameof(Asset.TypeId) => types.GetValueOrDefault(value, value),
            nameof(Asset.Status) => Enum.TryParse<AssetStatus>(value, out var status) ? Asset.StatusLabel(status) : value,
            nameof(Asset.Cost) => FormatMoney(value),
            nameof(Asset.PurchaseDate) or nameof(Asset.InServiceDate) or nameof(Asset.WarrantyUntil) => FormatDate(value),
            nameof(Asset.Notes) => value.Length <= 80 ? value : value[..79] + "…",
            _ => value,
        };
        return string.Join("; ", changes.Select(c => c.Key == nameof(Asset.DepartmentId) && c.Before is null
            ? $"{c.Label}: {Warehouse} → {Show(c.Key, c.After)}"
            : c.Key == nameof(Asset.DepartmentId) && c.After is null
                ? $"{c.Label}: {Show(c.Key, c.Before)} → {Warehouse}"
                : $"{c.Label}: {Show(c.Key, c.Before)} → {Show(c.Key, c.After)}")) + ".";
    }

    /// <summary>Các trường cấu hình đổi; chi tiết cấu hình (nhiều dòng, dài) chỉ ghi là nhập mới, cập nhật hay xóa.</summary>
    internal static string DescribeConfiguration(IReadOnlyList<FieldChange> changes) =>
        string.Join("; ", changes.Select(c => c.Key == nameof(AssetConfiguration.Detail)
            ? $"{c.Label}: " + (c.Before is null ? "nhập mới" : c.After is null ? "xóa" : "cập nhật")
            : $"{c.Label}: {Short(c.Before)} → {Short(c.After)}")) + ".";

    private static string Short(string? value) => value is null ? "(trống)" : value.Length <= 80 ? value : value[..79] + "…";

    private static string FormatMoney(string value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? amount.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN")) + " đ"
            : value;

    private static string FormatDate(string value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : value;

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<(Guid? Id, string Name)> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return (currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }
}
