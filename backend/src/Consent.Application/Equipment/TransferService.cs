using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Điều chuyển thiết bị CNTT (quyết định 70, phần 70d; SRS 4.7, QĐ-02). Phòng CNTT lập phiếu cho mọi tài sản, trưởng khoa lập cho tài
/// sản đang ở khoa mình; duyệt trưởng khoa đi → Phòng CNTT → lãnh đạo (tổng nguyên giá từ ngưỡng tham số), người lập không tự duyệt,
/// mỗi người duyệt một cấp. Chặn tài sản đang trong phiếu khác (BR-DC-01), đang sửa chữa trừ khi về kho (BR-DC-02), đang kiểm kê
/// (BR-KK-02), chờ thanh lý hoặc đã thanh lý. Kỹ thuật viên hoặc Phòng CNTT bàn giao: tài sản chuyển sang nơi đến, ghi lý lịch.
/// Phòng CNTT, kỹ thuật viên, lãnh đạo thấy mọi phiếu; khoa thấy phiếu có khoa mình là nơi đi hoặc nơi đến.
/// </summary>
public sealed class TransferService(
    ITransferRepository transfers,
    IEquipmentRepository equipment,
    IInventoryRepository inventories,
    ITransferNumberGenerator numbers,
    EquipmentSettingsService settings,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    private const string Warehouse = EquipmentText.Warehouse;

    private static readonly TransferStatus[] ActiveStatuses =
        [TransferStatus.PendingSourceHead, TransferStatus.PendingIt, TransferStatus.PendingDirector, TransferStatus.Approved];

    private static readonly TransferStatus[] ClosedStatuses = [TransferStatus.Completed, TransferStatus.Rejected, TransferStatus.Cancelled];

    private bool Manages => currentUser.HasPermission(Permissions.EquipmentManage);

    private bool DepartmentHead => currentUser.HasPermission(Permissions.EquipmentApprove);

    private bool Director => currentUser.HasPermission(Permissions.EquipmentDirector);

    private bool CanWork => currentUser.HasPermission(Permissions.EquipmentRepair) || Manages;

    public async Task<Result<PagedResult<TransferListItemDto>>> ListAsync(TransferListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        if (!Enum.IsDefined(query.View))
        {
            return Error.ValidationField("view", "Nhóm phiếu không hợp lệ.");
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        if (query.View == TransferView.Mine)
        {
            // Phiếu chờ duyệt ít: lọc theo quyền duyệt trong bộ nhớ (quyền theo cấp, người lập, người đã duyệt cấp trước).
            var mine = (await transfers.ListActiveAsync(cancellationToken).ConfigureAwait(false))
                .Where(t => CanSee(t) && CanDecide(t))
                .Where(t => query.DepartmentId is not { } department || t.FromDepartmentId == department || t.ToDepartmentId == department)
                .Where(t => query.AssetId is not { } asset || t.Items.Any(i => i.AssetId == asset))
                .Where(t => text is null || Matches(t, text))
                .OrderByDescending(t => t.CreatedAtUtc)
                .ToList();
            return new PagedResult<TransferListItemDto>(
                [.. mine.Skip((page - 1) * pageSize).Take(pageSize).Select(t => ToListItem(t, names))], page, pageSize, mine.Count);
        }

        var statuses = query.View switch
        {
            TransferView.Active => ActiveStatuses,
            TransferView.AwaitingHandover => [TransferStatus.Approved],
            TransferView.Closed => ClosedStatuses,
            _ => null,
        };
        var found = await transfers.SearchAsync(
                new TransferSearch(text, EquipmentAccess.Scope(currentUser), currentUser.UserId, statuses, query.DepartmentId, query.AssetId, page, pageSize),
                cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<TransferListItemDto>([.. found.Items.Select(t => ToListItem(t, names))], found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>Số phiếu chờ người xem duyệt, chờ bàn giao, còn hiệu lực (ô số trên trang, huy hiệu menu).</summary>
    public async Task<Result<TransferCountsDto>> CountsAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var active = (await transfers.ListActiveAsync(cancellationToken).ConfigureAwait(false)).Where(CanSee).ToList();
        return new TransferCountsDto(active.Count(CanDecide), active.Count(t => t.Status == TransferStatus.Approved), active.Count);
    }

    public async Task<Result<TransferDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var ticket = await transfers.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        return CanSee(ticket) ? await ToDetailAsync(ticket, cancellationToken).ConfigureAwait(false) : OtherDepartment();
    }

    public async Task<Result<TransferDto>> CreateAsync(CreateTransferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages && !DepartmentHead)
        {
            return Error.Forbidden("equipment.forbidden", "Phòng quản lý thiết bị hoặc trưởng khoa lập phiếu điều chuyển.");
        }

        var ids = (request.AssetIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.ValidationField("assetIds", "Chọn tài sản cần điều chuyển.");
        }

        if (ids.Count > TransferTicket.MaxAssets)
        {
            return Error.ValidationField("assetIds", $"Mỗi phiếu tối đa {TransferTicket.MaxAssets} tài sản.");
        }

        var assets = await equipment.ListAssetsAsync(ids, cancellationToken).ConfigureAwait(false);
        if (assets.Count != ids.Count)
        {
            return Error.ValidationField("assetIds", "Có tài sản không còn trong danh mục.");
        }

        if (!Manages && !assets.All(a => a.DepartmentId is { } department && currentUser.DepartmentIds.Contains(department)))
        {
            return Error.Forbidden("equipment.other_department", "Trưởng khoa chỉ lập phiếu cho thiết bị đang ở khoa mình.");
        }

        Guid? destination = null;
        if (request.ToWarehouse != true)
        {
            if (request.ToDepartmentId is not { } toId)
            {
                return Error.ValidationField("toDepartmentId", "Chọn khoa nhận (hoặc kho thiết bị).");
            }

            var active = await departments.ListAsync(includeInactive: false, cancellationToken).ConfigureAwait(false);
            if (!active.Any(d => d.Id == toId))
            {
                return Error.ValidationField("toDepartmentId", "Khoa nhận không có trong danh mục hoặc đã ngừng sử dụng.");
            }

            destination = toId;
        }

        var busy = await transfers.FindActiveAsync(ids, cancellationToken).ConfigureAwait(false);
        if (busy.Count > 0)
        {
            return Error.BusinessRule(
                "equipment.transfer_busy",
                $"Tài sản {Codes(assets, busy.Keys)} đang nằm trong phiếu điều chuyển {string.Join(", ", busy.Values.Distinct().Order(StringComparer.Ordinal))} chưa xong.");
        }

        var counting = await inventories.FindOpenAuditsAsync(ids, cancellationToken).ConfigureAwait(false);
        if (counting.Count > 0)
        {
            return InventoryOpen(assets, counting);
        }

        var values = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var from = assets[0].DepartmentId;
        TransferTicket ticket;
        try
        {
            var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
            ticket = TransferTicket.Create(
                number,
                assets,
                destination,
                request.ToLocation,
                request.ReceiverName,
                request.Reason,
                request.ExpectedDate,
                values.TransferDirectorThreshold,
                creatorIsSourceHead: DepartmentHead && from is { } source && currentUser.DepartmentIds.Contains(source),
                actor,
                now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        transfers.Add(ticket);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("equipment.transfer_busy", "Tài sản vừa được đưa vào phiếu điều chuyển khác: tải lại rồi thử lại.");
        }

        return await ToDetailAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<TransferDto>> ApproveAsync(Guid id, ApproveTransferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecideAsync(id, (ticket, actor, now) => ticket.Approve(request.Comment, actor, now), cancellationToken);
    }

    public Task<Result<TransferDto>> RejectAsync(Guid id, TransferReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecideAsync(id, (ticket, actor, now) => ticket.Reject(request.Reason, actor, now), cancellationToken);
    }

    /// <summary>Hủy phiếu chưa bàn giao: người lập hoặc Phòng CNTT.</summary>
    public async Task<Result<TransferDto>> CancelAsync(Guid id, TransferReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var ticket = found.Value;
        if (ticket.IsActive && !CanCancel(ticket))
        {
            return Error.Forbidden("equipment.forbidden", "Người lập phiếu hoặc phòng quản lý thiết bị hủy phiếu.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ticket.Cancel(request.Reason, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        return await SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bàn giao phiếu đã duyệt đủ: tài sản chuyển sang nơi đến, ghi lý lịch từng tài sản.</summary>
    public async Task<Result<TransferDto>> CompleteAsync(Guid id, CompleteTransferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanWork)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị bàn giao thiết bị.");
        }

        var ticket = await transfers.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        var ids = ticket.Items.Select(i => i.AssetId).ToList();
        var assets = await equipment.ListAssetsForUpdateAsync(ids, cancellationToken).ConfigureAwait(false);
        if (ticket.Status == TransferStatus.Approved)
        {
            var counting = await inventories.FindOpenAuditsAsync(ids, cancellationToken).ConfigureAwait(false);
            if (counting.Count > 0)
            {
                return InventoryOpen(assets, counting);
            }
        }

        var conditions = (request.Items ?? [])
            .GroupBy(i => i.AssetId)
            .ToDictionary(g => g.Key, g => g.Last().Condition);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            ticket.Complete(assets, conditions, request.Note, actor, now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var item in ticket.Items)
        {
            equipment.Add(AssetEvent.Create(
                item.AssetId, AssetEventKind.Transfer, EventText(ticket, item, names), actor.UserId, actor.Name, now, ticket.Id, ticket.Number));
        }

        return await SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<TransferDto>> DecideAsync(
        Guid id, Action<TransferTicket, RepairActor, DateTimeOffset> decide, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var ticket = found.Value;
        if (ticket.CurrentStep is not null && !CanDecide(ticket))
        {
            return DecideForbidden(ticket);
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            decide(ticket, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        return await SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<TransferTicket>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var ticket = await transfers.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        return CanSee(ticket) ? ticket : OtherDepartment();
    }

    private async Task<Result<TransferDto>> SaveAsync(TransferTicket ticket, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("equipment.transfer_changed", "Phiếu vừa được người khác xử lý: tải lại để xem trạng thái mới.");
        }

        return await ToDetailAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    private Error DecideForbidden(TransferTicket ticket)
    {
        if (currentUser.UserId is { } me && ticket.CreatedByUserId == me)
        {
            return Error.Forbidden("equipment.transfer_self", "Người lập phiếu không tự duyệt phiếu của mình.");
        }

        if (currentUser.UserId is { } user && ticket.Entries.Any(e => e.Kind == TransferEntryKind.Approved && e.ActorUserId == user))
        {
            return Error.Forbidden("equipment.transfer_twice", "Mỗi người chỉ duyệt một cấp của phiếu.");
        }

        return Error.Forbidden(
            "equipment.transfer_step",
            $"Phiếu đang {EquipmentText.LowerFirst(TransferLabels.Status(ticket.Status))}: bạn không có quyền duyệt cấp này.");
    }

    private bool CanSee(TransferTicket ticket) =>
        EquipmentAccess.SeesAll(currentUser)
        || (currentUser.UserId is { } me && ticket.CreatedByUserId == me)
        || (EquipmentAccess.CanUse(currentUser)
            && ((ticket.FromDepartmentId is { } from && currentUser.DepartmentIds.Contains(from))
                || (ticket.ToDepartmentId is { } to && currentUser.DepartmentIds.Contains(to))));

    private bool CanDecide(TransferTicket ticket) =>
        ticket.CanDecide(currentUser.UserId, DepartmentHead, Manages, Director, currentUser.DepartmentIds);

    private bool CanCancel(TransferTicket ticket) =>
        ticket.IsActive && (Manages || (currentUser.UserId is { } me && ticket.CreatedByUserId == me));

    private static bool Matches(TransferTicket ticket, string text) =>
        ticket.Number.Contains(text, StringComparison.OrdinalIgnoreCase)
        || ticket.Items.Any(i => i.AssetCode.Contains(text, StringComparison.OrdinalIgnoreCase)
            || i.AssetName.Contains(text, StringComparison.OrdinalIgnoreCase));

    private static string Codes(IEnumerable<Asset> assets, IEnumerable<Guid> ids)
    {
        var set = ids.ToHashSet();
        return string.Join(", ", assets.Where(a => set.Contains(a.Id)).Select(a => a.Code).Order(StringComparer.Ordinal));
    }

    private static Error InventoryOpen(IEnumerable<Asset> assets, IReadOnlyDictionary<Guid, string> audits) =>
        Error.BusinessRule(
            "equipment.inventory_open",
            $"Tài sản {Codes(assets, audits.Keys)} thuộc đợt kiểm kê đang mở ({string.Join(", ", audits.Values.Distinct().Order(StringComparer.Ordinal))}): khóa sổ đợt kiểm kê rồi mới điều chuyển.");

    private static string EventText(TransferTicket ticket, TransferItem item, IReadOnlyDictionary<Guid, string> names)
    {
        var parts = new List<string> { $"Điều chuyển từ {Place(ticket.FromDepartmentId, names)} sang {Place(ticket.ToDepartmentId, names)}" };
        if (ticket.ToLocation is { } location)
        {
            parts.Add($"vị trí {location}");
        }

        if (ticket.ReceiverName is { } receiver)
        {
            parts.Add($"người nhận {receiver}");
        }

        var text = string.Join(", ", parts);
        return item.Condition is { } condition ? $"{text}; tình trạng khi giao: {condition}." : text + ".";
    }

    private TransferListItemDto ToListItem(TransferTicket t, IReadOnlyDictionary<Guid, string> names)
    {
        var codes = t.Items.Select(i => i.AssetCode).Order(StringComparer.Ordinal).ToList();
        var summary = string.Join(", ", codes.Take(3)) + (codes.Count > 3 ? $" và {codes.Count - 3} tài sản khác" : string.Empty);
        return new TransferListItemDto(
            t.Id,
            t.Number,
            t.FromDepartmentId,
            Place(t.FromDepartmentId, names),
            t.ToDepartmentId,
            Place(t.ToDepartmentId, names),
            t.Items.Count,
            summary,
            t.TotalCost,
            t.Status,
            t.CurrentStep,
            t.NeedsDirector,
            t.ExpectedDate,
            t.CreatedAtUtc,
            t.CreatedByName,
            t.CompletedAtUtc,
            CanDecide(t));
    }

    private async Task<TransferDto> ToDetailAsync(TransferTicket t, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var approvals = t.Entries
            .Where(e => e.Kind == TransferEntryKind.Approved && e.Step is not null)
            .GroupBy(e => e.Step!.Value)
            .ToDictionary(g => g.Key, g => g.Last());
        var rejected = t.Entries.FirstOrDefault(e => e.Kind == TransferEntryKind.Rejected);
        var steps = t.Steps
            .Select(step => approvals.TryGetValue(step, out var approved)
                ? new TransferStepDto(step, TransferStepState.Approved, approved.ActorName, approved.AtUtc)
                : rejected is not null && rejected.Step == step
                    ? new TransferStepDto(step, TransferStepState.Rejected, rejected.ActorName, rejected.AtUtc)
                    : new TransferStepDto(step, t.CurrentStep == step ? TransferStepState.Current : TransferStepState.Waiting, null, null))
            .ToList();
        return new TransferDto(
            t.Id,
            t.Number,
            t.FromDepartmentId,
            Place(t.FromDepartmentId, names),
            t.ToDepartmentId,
            Place(t.ToDepartmentId, names),
            t.ToLocation,
            t.ReceiverName,
            t.Reason,
            t.ExpectedDate,
            t.TotalCost,
            t.DirectorThreshold,
            t.NeedsDirector,
            t.Status,
            t.CurrentStep,
            t.CreatedAtUtc,
            t.CreatedByName,
            t.ApprovedAtUtc,
            t.CompletedAtUtc,
            t.CompletedByName,
            t.HandoverNote,
            t.ClosedAtUtc,
            t.CloseReason,
            [.. t.Items
                .OrderBy(i => i.AssetCode, StringComparer.Ordinal)
                .Select(i => new TransferItemDto(i.AssetId, i.AssetCode, i.AssetName, i.SerialNumber, i.Cost, i.FromLocation, i.Condition))],
            steps,
            [.. t.Entries
                .OrderBy(e => e.AtUtc)
                .ThenBy(e => e.Id)
                .Select(e => new TransferEntryDto(e.Id, e.Kind, e.Step, e.Text, e.ActorName, e.AtUtc))],
            new TransferActionsDto(CanDecide(t), CanCancel(t), t.Status == TransferStatus.Approved && CanWork));
    }

    private static string Place(Guid? departmentId, IReadOnlyDictionary<Guid, string> names) =>
        departmentId is { } id ? names.GetValueOrDefault(id, "Khoa không còn trong danh mục") : Warehouse;

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<RepairActor> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return new RepairActor(currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    /// <summary>Lỗi của thực thể gắn vào ô tương ứng trên giao diện (theo đầu thông báo); còn lại là lỗi nghiệp vụ.</summary>
    private static Error FieldError(DomainException exception)
    {
        (string Prefix, string Field)[] fields =
        [
            ("Lý do điều chuyển", "reason"), ("Lý do từ chối", "reason"), ("Lý do hủy", "reason"), ("Vị trí mới", "toLocation"),
            ("Người nhận", "receiverName"), ("Ý kiến", "comment"), ("Ghi chú bàn giao", "note"), ("Tình trạng", "items"),
            ("Chọn tài sản", "assetIds"), ("Mỗi phiếu tối đa", "assetIds"), ("Một tài sản chỉ chọn", "assetIds"),
            ("Các tài sản phải cùng nơi đi", "assetIds"), ("Nơi đến phải khác nơi đi", "toDepartmentId"), ("Khoa nhận", "toDepartmentId"),
        ];
        var match = fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + EquipmentText.LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : EquipmentErrors.Rule(exception);
    }

    private static Error Forbidden() => Error.Forbidden("equipment.forbidden", "Bạn không có quyền dùng phân hệ trang thiết bị.");

    private static Error OtherDepartment() => Error.Forbidden("equipment.other_department", "Phiếu điều chuyển không liên quan đến khoa của bạn.");

    private static Error NotFound() => Error.NotFound("equipment.transfer_not_found", "Không tìm thấy phiếu điều chuyển.");
}
