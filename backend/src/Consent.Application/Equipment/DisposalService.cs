using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Thanh lý thiết bị CNTT (quyết định 70, phần 70d; SRS 4.8, QĐ-03). Phòng CNTT lập hồ sơ (tài sản chuyển Chờ thanh lý; chặn tài sản
/// đang có phiếu sửa chữa chưa xong, đang trong phiếu điều chuyển, thuộc đợt kiểm kê đang mở); kỹ thuật viên hoặc Phòng CNTT ghi nhận
/// tháo ổ lưu trữ của thiết bị có ổ; lãnh đạo duyệt (số, ngày quyết định) hoặc không duyệt; Phòng CNTT ghi kết quả thực hiện và ghi giảm
/// (chặn khi còn thiết bị chưa ghi nhận tháo ổ), phiếu bảo trì chưa làm của tài sản tự bỏ qua. Phòng CNTT, kỹ thuật viên, lãnh đạo xem.
/// </summary>
public sealed class DisposalService(
    IDisposalRepository disposals,
    IEquipmentRepository equipment,
    IRepairRepository repairs,
    ITransferRepository transfers,
    IInventoryRepository inventories,
    IMaintenanceRepository maintenance,
    IDisposalNumberGenerator numbers,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    private const string Warehouse = EquipmentText.Warehouse;

    private static readonly DisposalStatus[] ActiveStatuses = [DisposalStatus.PendingApproval, DisposalStatus.Approved];

    private static readonly DisposalStatus[] ClosedStatuses = [DisposalStatus.Completed, DisposalStatus.Rejected, DisposalStatus.Cancelled];

    private bool Manages => currentUser.HasPermission(Permissions.EquipmentManage);

    private bool Director => currentUser.HasPermission(Permissions.EquipmentDirector);

    private bool CanWork => currentUser.HasPermission(Permissions.EquipmentRepair) || Manages;

    public async Task<Result<PagedResult<DisposalListItemDto>>> ListAsync(DisposalListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.SeesAll(currentUser))
        {
            return Forbidden();
        }

        if (!Enum.IsDefined(query.View))
        {
            return Error.ValidationField("view", "Nhóm hồ sơ không hợp lệ.");
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var statuses = query.View switch
        {
            DisposalView.Active => ActiveStatuses,
            DisposalView.Closed => ClosedStatuses,
            _ => null,
        };
        var text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var found = await disposals.SearchAsync(new DisposalSearch(text, statuses, query.AssetId, page, pageSize), cancellationToken).ConfigureAwait(false);
        return new PagedResult<DisposalListItemDto>([.. found.Items.Select(ToListItem)], found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>Ổ lưu trữ đã tháo khi thanh lý (QĐ-03): theo dõi ổ còn lưu kho đến khi hủy vật lý.</summary>
    public async Task<Result<IReadOnlyList<RecoveredDisk>>> ListDisksAsync(bool storedOnly, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.SeesAll(currentUser))
        {
            return Forbidden();
        }

        return Result<IReadOnlyList<RecoveredDisk>>.Success(await disposals.ListDisksAsync(storedOnly, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<DisposalDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.SeesAll(currentUser))
        {
            return Forbidden();
        }

        var disposal = await disposals.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return disposal is null ? NotFound() : await ToDetailAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DisposalDto>> CreateAsync(CreateDisposalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        var ids = (request.AssetIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.ValidationField("assetIds", "Chọn tài sản cần thanh lý.");
        }

        if (ids.Count > DisposalCase.MaxAssets)
        {
            return Error.ValidationField("assetIds", $"Mỗi hồ sơ tối đa {DisposalCase.MaxAssets} tài sản.");
        }

        var assets = await equipment.ListAssetsForUpdateAsync(ids, cancellationToken).ConfigureAwait(false);
        if (assets.Count != ids.Count)
        {
            return Error.ValidationField("assetIds", "Có tài sản không còn trong danh mục.");
        }

        var openRepairs = await repairs.FindOpenNumbersAsync(ids, cancellationToken).ConfigureAwait(false);
        if (openRepairs.Count > 0)
        {
            return Blocked(
                "equipment.repair_open",
                assets,
                openRepairs,
                "đang có phiếu sửa chữa chưa xong",
                "nghiệm thu hoặc hủy phiếu sửa chữa trước khi thanh lý.");
        }

        var moving = await transfers.FindActiveAsync(ids, cancellationToken).ConfigureAwait(false);
        if (moving.Count > 0)
        {
            return Blocked("equipment.transfer_busy", assets, moving, "đang nằm trong phiếu điều chuyển chưa xong", "bàn giao hoặc hủy phiếu điều chuyển trước.");
        }

        var counting = await inventories.FindOpenAuditsAsync(ids, cancellationToken).ConfigureAwait(false);
        if (counting.Count > 0)
        {
            return Blocked("equipment.inventory_open", assets, counting, "thuộc đợt kiểm kê đang mở", "khóa sổ đợt kiểm kê trước.");
        }

        var storage = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.HasStorage);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        DisposalCase disposal;
        try
        {
            var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
            disposal = DisposalCase.Create(
                number, [.. assets.Select(a => new DisposalAsset(a, storage.GetValueOrDefault(a.TypeId)))], request.Reason, actor, now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        disposals.Add(disposal);
        foreach (var item in disposal.Items)
        {
            AddEvent(item.AssetId, disposal, $"Đề xuất thanh lý (hồ sơ {disposal.Number}): {disposal.Reason}", actor, now);
        }

        return await SaveAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ghi nhận (hoặc sửa) việc tháo ổ lưu trữ của một tài sản trong hồ sơ: kỹ thuật viên hoặc Phòng CNTT.</summary>
    public async Task<Result<DisposalDto>> RecordDiskAsync(Guid id, Guid assetId, RecordDiskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanWork)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị ghi nhận tháo ổ lưu trữ.");
        }

        var disposal = await disposals.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (disposal is null)
        {
            return NotFound();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            disposal.RecordDisk(
                assetId,
                new DiskRemoval(
                    request.Serial,
                    request.RemovedBy,
                    request.RemovedOn,
                    request.StoragePlace,
                    request.Handling ?? DiskHandling.Stored,
                    request.DestroyedOn,
                    request.DestructionMinutes),
                actor,
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        return await SaveAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lãnh đạo duyệt theo quyết định (số, ngày).</summary>
    public async Task<Result<DisposalDto>> ApproveAsync(Guid id, ApproveDisposalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Director)
        {
            return DirectorOnly();
        }

        var disposal = await disposals.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (disposal is null)
        {
            return NotFound();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            disposal.Approve(request.DecisionNumber, request.DecisionDate, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        return await SaveAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lãnh đạo không duyệt (có lý do): tài sản về trạng thái trước.</summary>
    public async Task<Result<DisposalDto>> RejectAsync(Guid id, DisposalReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Director
            ? await CloseAsync(id, (disposal, assets, actor, now) => disposal.Reject(request.Reason, assets, actor, now), "Không thanh lý", cancellationToken)
                .ConfigureAwait(false)
            : DirectorOnly();
    }

    /// <summary>Phòng CNTT hủy hồ sơ chưa ghi giảm (có lý do): tài sản về trạng thái trước.</summary>
    public async Task<Result<DisposalDto>> CancelAsync(Guid id, DisposalReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Manages
            ? await CloseAsync(id, (disposal, assets, actor, now) => disposal.Cancel(request.Reason, assets, actor, now), "Hủy đề xuất thanh lý", cancellationToken)
                .ConfigureAwait(false)
            : ManageOnly();
    }

    /// <summary>Ghi kết quả thực hiện và ghi giảm: tài sản Đã thanh lý, phiếu bảo trì chưa làm của tài sản tự bỏ qua.</summary>
    public async Task<Result<DisposalDto>> CompleteAsync(Guid id, CompleteDisposalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        var disposal = await disposals.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (disposal is null)
        {
            return NotFound();
        }

        if (request.Method is null)
        {
            return Error.ValidationField("method", "Chọn hình thức thanh lý.");
        }

        var ids = disposal.Items.Select(i => i.AssetId).ToList();
        var assets = await equipment.ListAssetsForUpdateAsync(ids, cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            disposal.Complete(
                new DisposalCompletion(request.Method.Value, request.DisposedOn, request.Recipient, request.Proceeds ?? 0, request.Note), assets, actor, now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        var today = DateOnly.FromDateTime(now.ToOffset(ConsentFormService.VietnamOffset).DateTime);
        foreach (var order in await maintenance.ListOpenForAssetsAsync(ids, cancellationToken).ConfigureAwait(false))
        {
            order.Skip($"Thiết bị đã thanh lý (hồ sơ {disposal.Number}).", actor, today, now);
        }

        var text = $"Thanh lý, ghi giảm (hồ sơ {disposal.Number}, quyết định số {disposal.DecisionNumber}): "
            + $"{EquipmentText.LowerFirst(DisposalLabels.Method(request.Method.Value))} ngày {disposal.DisposedOn:dd/MM/yyyy}"
            + (disposal.Recipient is { } recipient ? $", {recipient}." : ".");
        foreach (var item in disposal.Items)
        {
            AddEvent(item.AssetId, disposal, text, actor, now);
        }

        return await SaveAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<DisposalDto>> CloseAsync(
        Guid id, Action<DisposalCase, IReadOnlyCollection<Asset>, RepairActor, DateTimeOffset> close, string eventText, CancellationToken cancellationToken)
    {
        var disposal = await disposals.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (disposal is null)
        {
            return NotFound();
        }

        var assets = await equipment.ListAssetsForUpdateAsync([.. disposal.Items.Select(i => i.AssetId)], cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            close(disposal, assets, actor, now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        foreach (var item in disposal.Items)
        {
            AddEvent(item.AssetId, disposal, $"{eventText} (hồ sơ {disposal.Number}): {disposal.CloseReason}; tài sản về trạng thái {EquipmentText.LowerFirst(Asset.StatusLabel(item.PreviousStatus))}.", actor, now);
        }

        return await SaveAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    private void AddEvent(Guid assetId, DisposalCase disposal, string text, RepairActor actor, DateTimeOffset now) =>
        equipment.Add(AssetEvent.Create(assetId, AssetEventKind.Disposal, text, actor.UserId, actor.Name, now, disposal.Id, disposal.Number));

    private async Task<Result<DisposalDto>> SaveAsync(DisposalCase disposal, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("equipment.disposal_changed", "Hồ sơ hoặc tài sản vừa được người khác thay đổi: tải lại rồi thử lại.");
        }

        return await ToDetailAsync(disposal, cancellationToken).ConfigureAwait(false);
    }

    private static Error Blocked(string code, IEnumerable<Asset> assets, IReadOnlyDictionary<Guid, string> found, string what, string advice)
    {
        var codes = assets.Where(a => found.ContainsKey(a.Id)).Select(a => a.Code).Order(StringComparer.Ordinal);
        var refs = found.Values.Distinct().Order(StringComparer.Ordinal);
        return Error.BusinessRule(code, $"Tài sản {string.Join(", ", codes)} {what} ({string.Join(", ", refs)}): {advice}");
    }

    private static DisposalListItemDto ToListItem(DisposalCase d)
    {
        var codes = d.Items.Select(i => i.AssetCode).Order(StringComparer.Ordinal).ToList();
        var summary = string.Join(", ", codes.Take(3)) + (codes.Count > 3 ? $" và {codes.Count - 3} tài sản khác" : string.Empty);
        return new DisposalListItemDto(
            d.Id, d.Number, d.Reason, d.Items.Count, summary, d.TotalCost, d.Status, d.MissingDiskRecords.Count, d.CreatedAtUtc, d.CreatedByName,
            d.DecisionNumber, d.CompletedAtUtc);
    }

    private async Task<DisposalDto> ToDetailAsync(DisposalCase d, CancellationToken cancellationToken)
    {
        var names = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Name);
        var active = d.IsActive;
        return new DisposalDto(
            d.Id,
            d.Number,
            d.Reason,
            d.Status,
            d.TotalCost,
            d.CreatedAtUtc,
            d.CreatedByName,
            d.DecisionNumber,
            d.DecisionDate,
            d.ApprovedByName,
            d.ApprovedAtUtc,
            d.Method,
            d.DisposedOn,
            d.Recipient,
            d.Proceeds,
            d.CompletionNote,
            d.CompletedByName,
            d.CompletedAtUtc,
            d.CloseReason,
            d.ClosedAtUtc,
            d.MissingDiskRecords.Count,
            [.. d.Items
                .OrderBy(i => i.AssetCode, StringComparer.Ordinal)
                .Select(i => new DisposalItemDto(
                    i.AssetId,
                    i.AssetCode,
                    i.AssetName,
                    i.SerialNumber,
                    i.Cost,
                    i.DepartmentId is { } department ? names.GetValueOrDefault(department, "Khoa không còn trong danh mục") : Warehouse,
                    i.PreviousStatus,
                    i.HasStorage,
                    i.DiskSerial,
                    i.DiskRemovedBy,
                    i.DiskRemovedOn,
                    i.DiskStoragePlace,
                    i.DiskHandling,
                    i.DestroyedOn,
                    i.DestructionMinutes))],
            [.. d.Entries.OrderBy(e => e.AtUtc).ThenBy(e => e.Id).Select(e => new DisposalEntryDto(e.Id, e.Kind, e.Text, e.ActorName, e.AtUtc))],
            new DisposalActionsDto(
                RecordDisk: CanWork && d.Items.Any(i => i.HasStorage)
                    && (active || (d.Status == DisposalStatus.Completed && d.Items.Any(i => i.DiskHandling == DiskHandling.Stored))),
                Decide: Director && d.Status == DisposalStatus.PendingApproval && currentUser.UserId != d.CreatedByUserId,
                Cancel: Manages && active,
                Complete: Manages && d.Status == DisposalStatus.Approved));
    }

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
            ("Lý do thanh lý", "reason"), ("Lý do không duyệt", "reason"), ("Lý do hủy", "reason"), ("Chọn tài sản", "assetIds"),
            ("Mỗi hồ sơ tối đa", "assetIds"), ("Một tài sản chỉ chọn", "assetIds"), ("Serial ổ lưu trữ", "serial"), ("Người tháo ổ", "removedBy"),
            ("ngày tháo ổ", "removedOn"), ("Nơi lưu ổ", "storagePlace"), ("ngày hủy ổ", "destroyedOn"), ("Ngày hủy ổ", "destroyedOn"),
            ("Số biên bản hủy ổ", "destructionMinutes"), ("Số quyết định", "decisionNumber"), ("ngày quyết định", "decisionDate"),
            ("Hình thức thanh lý", "method"), ("ngày thực hiện", "disposedOn"), ("Giá trị thu về", "proceeds"),
            ("Đơn vị mua, tiếp nhận", "recipient"), ("Ghi chú", "note"),
        ];
        var match = fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + EquipmentText.LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : EquipmentErrors.Rule(exception);
    }

    private static Error Forbidden() => Error.Forbidden("equipment.forbidden", "Thanh lý dành cho phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo.");

    private static Error ManageOnly() => Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị lập, hủy hồ sơ và ghi giảm thanh lý.");

    private static Error DirectorOnly() => Error.Forbidden("equipment.forbidden", "Lãnh đạo duyệt hồ sơ thanh lý.");

    private static Error NotFound() => Error.NotFound("equipment.disposal_not_found", "Không tìm thấy hồ sơ thanh lý.");
}
