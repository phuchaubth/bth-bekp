using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Kiểm kê thiết bị CNTT bằng tem QR (quyết định 70, phần 70c; SRS 4.9). Phòng CNTT lập đợt theo khoa (hoặc toàn viện), lúc lập chốt
/// danh sách tài sản trên sổ; tổ kiểm kê (kỹ thuật viên, Phòng CNTT) quét tem hoặc gõ mã để ghi nơi thấy, tình trạng, cần in lại
/// tem, ghi tài sản thừa; khóa sổ thì đối chiếu khớp, thiếu, thừa, sai vị trí, sai tình trạng và ghi vào lý lịch thiết bị. Kết quả
/// không tự sửa sổ tài sản (BR-KK-03). Kỹ thuật viên, Phòng CNTT, lãnh đạo xem.
/// </summary>
public sealed class InventoryService(
    IInventoryRepository inventories,
    IEquipmentRepository equipment,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    private const string Warehouse = EquipmentText.Warehouse;

    private bool CanWork => currentUser.HasPermission(Permissions.EquipmentRepair) || currentUser.HasPermission(Permissions.EquipmentManage);

    private bool Manages => currentUser.HasPermission(Permissions.EquipmentManage);

    public async Task<Result<IReadOnlyList<InventoryAuditListItemDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.SeesAll(currentUser))
        {
            return Forbidden();
        }

        var audits = await inventories.ListAsync(cancellationToken).ConfigureAwait(false);
        var counts = await inventories.CountLinesAsync(cancellationToken).ConfigureAwait(false);
        return audits
            .Select(a =>
            {
                var c = counts.GetValueOrDefault(a.Id, new InventoryCounts(0, 0, 0));
                return new InventoryAuditListItemDto(
                    a.Id, a.Name, a.ScopeLabel, a.Status, a.CreatedAtUtc, a.CreatedByName, a.ClosedAtUtc, c.Listed, c.Found, c.Extra);
            })
            .ToList();
    }

    public async Task<Result<InventoryAuditDto>> OpenAsync(OpenInventoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        var known = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        var chosen = (request.DepartmentIds ?? []).Distinct().ToList();
        if (chosen.Any(id => !known.ContainsKey(id)))
        {
            return Error.ValidationField("departmentIds", "Khoa không có trong danh mục.");
        }

        var wholeHospital = chosen.Count == 0 && request.IncludeWarehouse != true;
        var assets = await equipment.ListForInventoryAsync(wholeHospital ? null : chosen, wholeHospital || request.IncludeWarehouse == true, cancellationToken)
            .ConfigureAwait(false);
        var scope = wholeHospital
            ? "Toàn viện (mọi khoa và kho thiết bị)"
            : string.Join(", ", chosen.Select(id => known[id]).Order(StringComparer.Ordinal).Concat(request.IncludeWarehouse == true ? [Warehouse] : []));
        if (scope.Length > InventoryAudit.ScopeMaxLength)
        {
            scope = string.Concat(scope.AsSpan(0, InventoryAudit.ScopeMaxLength - 1), "…");
        }

        InventoryAudit audit;
        try
        {
            audit = InventoryAudit.Open(request.Name, scope, request.Note, assets, await ActorAsync(cancellationToken).ConfigureAwait(false), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        inventories.Add(audit);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(audit, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<InventoryAuditDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.SeesAll(currentUser))
        {
            return Forbidden();
        }

        var audit = await inventories.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return audit is null ? NotFound() : await ToDetailAsync(audit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Quét tem hoặc gõ mã: mã chưa có trong phần mềm thì báo để ghi là tài sản thừa chưa có hồ sơ.</summary>
    public async Task<Result<InventoryScanDto>> ScanAsync(Guid id, ScanInventoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanWork)
        {
            return WorkOnly();
        }

        var audit = await inventories.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (audit is null)
        {
            return NotFound();
        }

        var code = EquipmentText.NormalizeCode(request.Code);
        if (code.Length == 0)
        {
            return Error.ValidationField("code", "Quét tem hoặc nhập mã tài sản.");
        }

        var asset = await equipment.FindAssetByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("equipment.inventory_unknown_code", $"Không có tài sản mã {code} trong phần mềm: ghi là tài sản thừa chưa có hồ sơ.");
        }

        var place = await PlaceAsync(request.FoundDepartmentId, request.FoundInWarehouse, cancellationToken).ConfigureAwait(false);
        if (place.IsFailure)
        {
            return place.Error!;
        }

        var listed = audit.LineFor(asset.Id);
        var foundAt = place.Value.Given ? place.Value.DepartmentId : listed?.BookDepartmentId ?? asset.DepartmentId;
        (InventoryLine Line, bool Again) recorded;
        try
        {
            recorded = audit.Record(
                asset,
                new InventoryFinding(foundAt, request.Condition ?? InventoryCondition.Good, request.NeedsRelabel ?? false, request.Note),
                await ActorAsync(cancellationToken).ConfigureAwait(false),
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return new InventoryScanDto(ToLine(audit, recorded.Line, names), recorded.Again);
    }

    public async Task<Result<InventoryScanDto>> RecordUnknownAsync(Guid id, UnknownInventoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanWork)
        {
            return WorkOnly();
        }

        var audit = await inventories.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (audit is null)
        {
            return NotFound();
        }

        var place = await PlaceAsync(request.FoundDepartmentId, request.FoundInWarehouse, cancellationToken).ConfigureAwait(false);
        if (place.IsFailure)
        {
            return place.Error!;
        }

        if (!place.Value.Given)
        {
            return Error.ValidationField("foundDepartmentId", "Chọn khoa nơi thấy tài sản (hoặc kho thiết bị).");
        }

        var code = EquipmentText.NormalizeCode(request.Code);
        InventoryLine line;
        try
        {
            line = audit.RecordUnknown(
                code.Length == 0 ? null : code,
                request.Description,
                new InventoryFinding(place.Value.DepartmentId, request.Condition ?? InventoryCondition.Good, false, request.Note),
                await ActorAsync(cancellationToken).ConfigureAwait(false),
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return new InventoryScanDto(ToLine(audit, line, names), false);
    }

    /// <summary>Khóa sổ: tài sản chưa thấy là thiếu; ghi kết quả kiểm kê vào lý lịch từng thiết bị có hồ sơ.</summary>
    public async Task<Result<InventoryAuditDto>> CloseAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Manages)
        {
            return ManageOnly();
        }

        var audit = await inventories.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (audit is null)
        {
            return NotFound();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            audit.Close(actor, now);
        }
        catch (DomainException exception)
        {
            return EquipmentErrors.Rule(exception);
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var line in audit.Lines.Where(l => l.AssetId is not null))
        {
            equipment.Add(AssetEvent.Create(line.AssetId!.Value, AssetEventKind.Inventory, EventText(audit, line, names), actor.UserId, actor.Name, now, audit.Id, null));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(audit, cancellationToken).ConfigureAwait(false);
    }

    private static string EventText(InventoryAudit audit, InventoryLine line, IReadOnlyDictionary<Guid, string> names)
    {
        var found = Place(line.FoundDepartmentId, names);
        var text = audit.ResultOf(line) switch
        {
            InventoryResult.Missing => "không tìm thấy",
            InventoryResult.Extra => $"thấy tại {found}, ngoài danh sách của đợt",
            InventoryResult.WrongLocation => $"thấy tại {found}, sổ ghi {Place(line.BookDepartmentId, names)}",
            InventoryResult.WrongCondition => $"tình trạng {ConditionLabel(line.Condition)}, sổ ghi {EquipmentText.LowerFirst(Asset.StatusLabel(line.BookStatus!.Value))}",
            _ => "khớp sổ sách",
        };
        return $"Kiểm kê {audit.Name}: {text}{(line.NeedsRelabel ? "; cần in lại tem" : string.Empty)}.";
    }

    private static string ConditionLabel(InventoryCondition? condition) => condition switch
    {
        InventoryCondition.Broken => "hỏng",
        InventoryCondition.Unused => "không sử dụng",
        _ => "tốt",
    };

    private async Task<Result<(bool Given, Guid? DepartmentId)>> PlaceAsync(Guid? departmentId, bool? warehouse, CancellationToken cancellationToken)
    {
        if (warehouse == true)
        {
            return (true, (Guid?)null);
        }

        if (departmentId is not { } id)
        {
            return (false, (Guid?)null);
        }

        var known = await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false);
        if (!known.Any(d => d.Id == id))
        {
            return Error.ValidationField("foundDepartmentId", "Khoa không có trong danh mục.");
        }

        return (true, (Guid?)id);
    }

    private async Task<InventoryAuditDto> ToDetailAsync(InventoryAudit audit, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var lines = audit.Lines
            .OrderBy(l => l.Listed ? 0 : 1)
            .ThenBy(l => l.Code ?? string.Empty, StringComparer.Ordinal)
            .Select(l => ToLine(audit, l, names))
            .ToList();
        var progress = audit.Lines
            .Where(l => l.Listed)
            .GroupBy(l => l.BookDepartmentId)
            .Select(g => new InventoryProgressDto(g.Key?.ToString() ?? "kho", Place(g.Key, names), g.Count(), g.Count(l => l.Found)))
            .OrderBy(p => p.Label, StringComparer.Ordinal)
            .ToList();
        var results = Enum.GetValues<InventoryResult>().ToDictionary(r => r, r => lines.Count(l => l.Result == r));
        var open = audit.Status == InventoryStatus.Open;
        return new InventoryAuditDto(
            audit.Id,
            audit.Name,
            audit.ScopeLabel,
            audit.Note,
            audit.Status,
            audit.CreatedAtUtc,
            audit.CreatedByName,
            audit.ClosedAtUtc,
            audit.ClosedByName,
            results,
            lines.Count(l => l.NeedsRelabel),
            progress,
            lines,
            new InventoryActionsDto(open && CanWork, open && Manages));
    }

    private static InventoryLineDto ToLine(InventoryAudit audit, InventoryLine l, IReadOnlyDictionary<Guid, string> names) =>
        new(
            l.Id,
            l.AssetId,
            l.Code,
            l.Name,
            l.Listed,
            l.BookDepartmentId,
            l.Listed || l.AssetId is not null ? Place(l.BookDepartmentId, names) : null,
            l.BookLocation,
            l.BookStatus,
            l.Found,
            l.FoundDepartmentId,
            l.Found ? Place(l.FoundDepartmentId, names) : null,
            l.Condition,
            l.NeedsRelabel,
            l.Note,
            l.FoundAtUtc,
            l.FoundByName,
            audit.ResultOf(l),
            l.WrongLocation,
            l.WrongCondition);

    private static string Place(Guid? departmentId, IReadOnlyDictionary<Guid, string> names) =>
        departmentId is { } id ? names.GetValueOrDefault(id, "Khoa không còn trong danh mục") : Warehouse;

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<RepairActor> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return new RepairActor(currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    /// <summary>Lỗi của thực thể gắn vào ô tương ứng trên giao diện (theo tên trường trong thông báo); còn lại là lỗi nghiệp vụ.</summary>
    private static Error FieldError(DomainException exception)
    {
        (string Prefix, string Field)[] fields =
        [
            ("Tên đợt kiểm kê", "name"), ("Ghi chú", "note"), ("Mô tả tài sản thừa", "description"), ("Mã trên tem", "code"),
            ("Tình trạng", "condition"), ("Khoa nơi thấy", "foundDepartmentId"),
        ];
        var match = fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + EquipmentText.LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : EquipmentErrors.Rule(exception);
    }

    private static Error Forbidden() => Error.Forbidden("equipment.forbidden", "Kiểm kê dành cho phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo.");

    private static Error ManageOnly() => Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị lập đợt, khóa sổ kiểm kê.");

    private static Error WorkOnly() => Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị ghi nhận kiểm kê.");

    private static Error NotFound() => Error.NotFound("equipment.inventory_not_found", "Không tìm thấy đợt kiểm kê.");
}
