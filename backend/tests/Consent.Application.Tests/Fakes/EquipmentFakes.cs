using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Tests.Fakes;

/// <summary>Kho tài sản CNTT trong bộ nhớ (quyết định 70).</summary>
internal sealed class InMemoryEquipmentRepository(InMemoryStore store) : IEquipmentRepository
{
    public void Add(EquipmentType type) => store.EquipmentTypes.Add(type);

    public void Add(Asset asset) => store.Assets.Add(asset);

    public void Add(AssetEvent assetEvent) => store.AssetEvents.Add(assetEvent);

    public Task<IReadOnlyList<EquipmentType>> ListTypesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EquipmentType>>([.. store.EquipmentTypes]);

    public Task<EquipmentType?> GetTypeAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.EquipmentTypes.Find(t => t.Id == id));

    public Task<bool> TypeCodeExistsAsync(string code, Guid? excludeId, CancellationToken cancellationToken) =>
        Task.FromResult(store.EquipmentTypes.Exists(t => t.Code == code && t.Id != excludeId));

    public Task<IReadOnlyDictionary<Guid, int>> CountAssetsByTypeAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(store.Assets
            .Where(a => a.Status != AssetStatus.Disposed)
            .GroupBy(a => a.TypeId)
            .ToDictionary(g => g.Key, g => g.Count()));

    public Task<Asset?> GetAssetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.Assets.Find(a => a.Id == id));

    public Task<Asset?> FindAssetByCodeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(store.Assets.Find(a => a.Code == code));

    public Task<bool> AssetCodeExistsAsync(string code, Guid? excludeId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Assets.Exists(a => a.Code == code && a.Id != excludeId));

    public Task<PagedResult<Asset>> SearchAssetsAsync(AssetSearch search, CancellationToken cancellationToken)
    {
        static bool Has(string? value, string text) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);
        var query = store.Assets.AsEnumerable();
        if (search.Scope is { } scope)
        {
            query = query.Where(a => a.DepartmentId is { } d && scope.Contains(d));
        }

        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(a => a.DepartmentId == departmentId);
        }

        if (search.WarehouseOnly)
        {
            query = query.Where(a => a.DepartmentId is null);
        }

        if (search.TypeId is { } typeId)
        {
            query = query.Where(a => a.TypeId == typeId);
        }

        if (search.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        if (search.Group is { } group)
        {
            query = query.Where(a => store.EquipmentTypes.Exists(t => t.Id == a.TypeId && t.Group == group));
        }

        if (search.Text is { } text)
        {
            query = query.Where(a => Has(a.Code, text) || Has(a.Name, text) || Has(a.SerialNumber, text) || Has(a.Location, text)
                || Has(a.AssignedTo, text) || Has(a.Configuration.Hostname, text) || Has(a.Configuration.IpAddress, text));
        }

        var all = query.OrderBy(a => a.Code, StringComparer.Ordinal).ToList();
        return Task.FromResult(new PagedResult<Asset>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public async Task<IReadOnlyList<Asset>> ListAssetsForExportAsync(AssetSearch search, int take, CancellationToken cancellationToken) =>
        (await SearchAssetsAsync(search with { Page = 1, PageSize = take }, cancellationToken).ConfigureAwait(false)).Items;

    public Task<IReadOnlyCollection<string>> FindExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<string>>([.. store.Assets.Where(a => codes.Contains(a.Code)).Select(a => a.Code)]);

    public Task<IReadOnlyDictionary<string, string>> FindCodesBySerialAsync(
        IReadOnlyCollection<string> serials, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in store.Assets.Where(a => a.SerialNumber is not null).OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            if (serials.Contains(asset.SerialNumber!, StringComparer.OrdinalIgnoreCase))
            {
                result.TryAdd(asset.SerialNumber!, asset.Code);
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, string>>(result);
    }

    public Task<IReadOnlyList<Asset>> ListAssetsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Asset>>([.. store.Assets.Where(a => ids.Contains(a.Id))]);

    public Task<IReadOnlyList<Asset>> ListAssetsForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ListAssetsAsync(ids, cancellationToken);

    public Task<IReadOnlyList<AssetEvent>> ListEventsAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssetEvent>>([.. store.AssetEvents
            .Where(e => e.AssetId == assetId)
            .OrderByDescending(e => e.AtUtc)
            .ThenByDescending(e => e.Id)
            .Take(take)]);

    public Task<IReadOnlyList<Asset>> ListInUseByTypesAsync(IReadOnlyCollection<Guid> typeIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Asset>>(
            [.. store.Assets.Where(a => typeIds.Contains(a.TypeId) && a.Status == AssetStatus.InUse).OrderBy(a => a.Code, StringComparer.Ordinal)]);

    public Task<IReadOnlyList<Asset>> ListForInventoryAsync(
        IReadOnlyCollection<Guid>? departmentIds, bool includeWarehouse, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Asset>>(
        [
            .. store.Assets
                .Where(a => a.Status != AssetStatus.Disposed)
                .Where(a => departmentIds is null
                    || (a.DepartmentId is { } d && departmentIds.Contains(d))
                    || (includeWarehouse && a.DepartmentId is null))
                .OrderBy(a => a.Code, StringComparer.Ordinal),
        ]);
}

/// <summary>Số thứ tự mã tài sản tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialAssetNumbers : IAssetNumberGenerator
{
    private long _next;

    public Task<long> NextAsync(CancellationToken cancellationToken) => Task.FromResult(++_next);
}

/// <summary>Kho phiếu sửa chữa và lịch tính hạn trong bộ nhớ (quyết định 70, phần 70b).</summary>
internal sealed class InMemoryRepairRepository(InMemoryStore store) : IRepairRepository
{
    private static readonly RepairStatus[] OpenStatuses =
    [
        RepairStatus.New, RepairStatus.Received, RepairStatus.InProgress, RepairStatus.WaitingParts, RepairStatus.SentToVendor,
    ];

    public void Add(RepairTicket ticket) => store.RepairTickets.Add(ticket);

    public void Add(EquipmentHoliday holiday) => store.EquipmentHolidays.Add(holiday);

    public void Remove(EquipmentHoliday holiday) => store.EquipmentHolidays.Remove(holiday);

    public void Add(EquipmentCriticalDepartment department) => store.CriticalDepartments.Add(department);

    public void Remove(EquipmentCriticalDepartment department) => store.CriticalDepartments.Remove(department);

    public Task<RepairTicket?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.RepairTickets.Find(t => t.Id == id));

    public Task<RepairTicket?> FindOpenForAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        Task.FromResult(store.RepairTickets.Find(t => t.AssetId == assetId && t.IsOpen));

    public Task<IReadOnlyDictionary<Guid, string>> FindOpenNumbersAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(store.RepairTickets
            .Where(t => t.IsOpen && assetIds.Contains(t.AssetId))
            .GroupBy(t => t.AssetId)
            .ToDictionary(g => g.Key, g => g.First().Number));

    public Task<PagedResult<RepairTicket>> SearchAsync(RepairSearch search, CancellationToken cancellationToken)
    {
        static bool Has(string? value, string text) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);
        var query = store.RepairTickets.AsEnumerable();
        if (search.Scope is { } scope)
        {
            query = query.Where(t => (t.DepartmentId is { } d && scope.Contains(d)) || (search.IncludeReporter is { } me && t.ReporterUserId == me));
        }

        query = search.View switch
        {
            RepairView.Open => query.Where(t => OpenStatuses.Contains(t.Status)),
            RepairView.Overdue => query.Where(t => OpenStatuses.Contains(t.Status) && t.PausedAtUtc is null && t.DueAtUtc < search.NowUtc),
            RepairView.AwaitingAcceptance => query.Where(t => t.Status == RepairStatus.Completed),
            RepairView.Closed => query.Where(t => t.Status is RepairStatus.Accepted or RepairStatus.Cancelled),
            _ => query,
        };
        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(t => t.DepartmentId == departmentId);
        }

        if (search.TechnicianUserId is { } technician)
        {
            query = query.Where(t => t.TechnicianUserId == technician);
        }

        if (search.AssetId is { } assetId)
        {
            query = query.Where(t => t.AssetId == assetId);
        }

        if (search.Priority is { } priority)
        {
            query = query.Where(t => t.Priority == priority);
        }

        if (search.Group is { } group)
        {
            query = query.Where(t => store.Assets.Exists(a => a.Id == t.AssetId
                && store.EquipmentTypes.Exists(type => type.Id == a.TypeId && type.Group == group)));
        }

        if (!string.IsNullOrEmpty(search.Text))
        {
            query = query.Where(t => Has(t.Number, search.Text) || Has(t.AssetCode, search.Text) || Has(t.AssetName, search.Text)
                || Has(t.Description, search.Text) || Has(t.ReporterName, search.Text) || Has(t.TechnicianName, search.Text));
        }

        var all = (search.View is RepairView.Open or RepairView.Overdue
            ? query.OrderBy(t => t.DueAtUtc).ThenBy(t => t.Number, StringComparer.Ordinal)
            : query.OrderByDescending(t => t.ReportedAtUtc).ThenByDescending(t => t.Number, StringComparer.Ordinal)).ToList();
        return Task.FromResult(new PagedResult<RepairTicket>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<RepairTicket>> ListCompletedBeforeAsync(DateTimeOffset completedBeforeUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RepairTicket>>(
            [.. store.RepairTickets.Where(t => t.Status == RepairStatus.Completed && t.CompletedAtUtc <= completedBeforeUtc)]);

    public Task<IReadOnlyList<RepairTicket>> ListForSummaryAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RepairTicket>>(
        [
            .. store.RepairTickets
                .Where(t => (t.ReportedAtUtc >= fromUtc && t.ReportedAtUtc < toUtc)
                    || (t.CompletedAtUtc is { } c && c >= fromUtc && c < toUtc)
                    || t.IsOpen)
                .Where(t => scope is null || (t.DepartmentId is { } d && scope.Contains(d))),
        ]);

    public Task<IReadOnlyList<RepairTicket>> ListForAssetAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RepairTicket>>(
            [.. store.RepairTickets.Where(t => t.AssetId == assetId).OrderByDescending(t => t.ReportedAtUtc).Take(take)]);

    public Task<IReadOnlyList<EquipmentHoliday>> ListHolidaysAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EquipmentHoliday>>([.. store.EquipmentHolidays]);

    public Task<IReadOnlyList<EquipmentCriticalDepartment>> ListCriticalDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EquipmentCriticalDepartment>>([.. store.CriticalDepartments]);
}

/// <summary>Số phiếu sửa chữa tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialRepairNumbers : IRepairNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        _next++;
        return Task.FromResult(string.Create(CultureInfo.InvariantCulture, $"SC-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{_next:000000}"));
    }
}

/// <summary>Kho kế hoạch và phiếu bảo trì định kỳ trong bộ nhớ (quyết định 70, phần 70c).</summary>
internal sealed class InMemoryMaintenanceRepository(InMemoryStore store) : IMaintenanceRepository
{
    public void Add(MaintenancePlan plan) => store.MaintenancePlans.Add(plan);

    public void Add(MaintenanceOrder order) => store.MaintenanceOrders.Add(order);

    public Task<IReadOnlyList<MaintenancePlan>> ListPlansAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MaintenancePlan>>([.. store.MaintenancePlans]);

    public Task<MaintenancePlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.MaintenancePlans.Find(p => p.Id == id));

    public Task<MaintenanceOrder?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.MaintenanceOrders.Find(o => o.Id == id));

    public Task<PagedResult<MaintenanceOrder>> SearchAsync(MaintenanceSearch search, CancellationToken cancellationToken)
    {
        static bool Has(string? value, string text) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);
        var query = store.MaintenanceOrders.AsEnumerable();
        if (search.Scope is { } scope)
        {
            query = query.Where(o => o.DepartmentId is { } d && scope.Contains(d));
        }

        query = search.View switch
        {
            MaintenanceView.Open => query.Where(o => o.Status == MaintenanceStatus.Open),
            MaintenanceView.Overdue => query.Where(o => o.Status == MaintenanceStatus.Open && o.DueDate < search.Today),
            MaintenanceView.Closed => query.Where(o => o.Status != MaintenanceStatus.Open),
            _ => query,
        };
        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(o => o.DepartmentId == departmentId);
        }

        if (search.PlanId is { } planId)
        {
            query = query.Where(o => o.PlanId == planId);
        }

        if (search.AssetId is { } assetId)
        {
            query = query.Where(o => o.AssetId == assetId);
        }

        if (!string.IsNullOrEmpty(search.Text))
        {
            query = query.Where(o => Has(o.Number, search.Text) || Has(o.AssetCode, search.Text) || Has(o.AssetName, search.Text)
                || Has(o.PlanName, search.Text));
        }

        var all = (search.View is MaintenanceView.Open or MaintenanceView.Overdue
            ? query.OrderBy(o => o.DueDate).ThenBy(o => o.Number, StringComparer.Ordinal)
            : query.OrderByDescending(o => o.DueDate).ThenByDescending(o => o.Number, StringComparer.Ordinal)).ToList();
        return Task.FromResult(new PagedResult<MaintenanceOrder>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<MaintenanceHistory>> ListHistoryAsync(IReadOnlyCollection<Guid> planIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MaintenanceHistory>>(
        [
            .. store.MaintenanceOrders
                .Where(o => planIds.Contains(o.PlanId))
                .GroupBy(o => (o.PlanId, o.AssetId))
                .Select(g => new MaintenanceHistory(
                    g.Key.PlanId,
                    g.Key.AssetId,
                    g.Max(o => o.DueDate),
                    g.Max(o => o.ClosedOn),
                    g.Any(o => o.Status == MaintenanceStatus.Open))),
        ]);

    public Task<IReadOnlyList<MaintenanceOrder>> ListForSummaryAsync(
        DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? scope, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MaintenanceOrder>>(
        [
            .. store.MaintenanceOrders
                .Where(o => (o.DueDate >= from && o.DueDate <= to)
                    || (o.ClosedOn is { } c && c >= from && c <= to)
                    || o.Status == MaintenanceStatus.Open)
                .Where(o => scope is null || (o.DepartmentId is { } d && scope.Contains(d))),
        ]);

    public Task<IReadOnlyDictionary<Guid, int>> CountOpenByPlanAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(store.MaintenanceOrders
            .Where(o => o.Status == MaintenanceStatus.Open)
            .GroupBy(o => o.PlanId)
            .ToDictionary(g => g.Key, g => g.Count()));

    public Task<IReadOnlyList<MaintenanceOrder>> ListOpenForAssetsAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MaintenanceOrder>>(
            [.. store.MaintenanceOrders.Where(o => o.Status == MaintenanceStatus.Open && assetIds.Contains(o.AssetId))]);
}

/// <summary>Số phiếu bảo trì tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialMaintenanceNumbers : IMaintenanceNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        _next++;
        return Task.FromResult(string.Create(CultureInfo.InvariantCulture, $"BT-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{_next:000000}"));
    }
}

/// <summary>Kho đợt kiểm kê trong bộ nhớ (quyết định 70, phần 70c).</summary>
internal sealed class InMemoryInventoryRepository(InMemoryStore store) : IInventoryRepository
{
    public void Add(InventoryAudit audit) => store.InventoryAudits.Add(audit);

    public Task<IReadOnlyList<InventoryAudit>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InventoryAudit>>([.. store.InventoryAudits.OrderByDescending(a => a.CreatedAtUtc)]);

    public Task<IReadOnlyDictionary<Guid, InventoryCounts>> CountLinesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, InventoryCounts>>(store.InventoryAudits.ToDictionary(
            a => a.Id,
            a => new InventoryCounts(a.Lines.Count(l => l.Listed), a.Lines.Count(l => l.Listed && l.Found), a.Lines.Count(l => !l.Listed))));

    public Task<InventoryAudit?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.InventoryAudits.Find(a => a.Id == id));

    public Task<IReadOnlyDictionary<Guid, string>> FindOpenAuditsAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(store.InventoryAudits
            .Where(a => a.Status == InventoryStatus.Open)
            .SelectMany(a => a.Lines.Where(l => l.Listed && l.AssetId is { } id && assetIds.Contains(id)).Select(l => (AssetId: l.AssetId!.Value, a.Name)))
            .GroupBy(x => x.AssetId)
            .ToDictionary(g => g.Key, g => g.First().Name));
}

/// <summary>Kho phiếu điều chuyển trong bộ nhớ (quyết định 70, phần 70d).</summary>
internal sealed class InMemoryTransferRepository(InMemoryStore store) : ITransferRepository
{
    public void Add(TransferTicket ticket) => store.Transfers.Add(ticket);

    public Task<TransferTicket?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(store.Transfers.Find(t => t.Id == id));

    public Task<PagedResult<TransferTicket>> SearchAsync(TransferSearch search, CancellationToken cancellationToken)
    {
        var query = store.Transfers.AsEnumerable();
        if (search.Scope is { } scope)
        {
            query = query.Where(t => (t.FromDepartmentId is { } from && scope.Contains(from))
                || (t.ToDepartmentId is { } to && scope.Contains(to))
                || (search.IncludeCreator is { } creator && t.CreatedByUserId == creator));
        }

        if (search.Statuses is { } statuses)
        {
            query = query.Where(t => statuses.Contains(t.Status));
        }

        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(t => t.FromDepartmentId == departmentId || t.ToDepartmentId == departmentId);
        }

        if (search.AssetId is { } assetId)
        {
            query = query.Where(t => t.Items.Any(i => i.AssetId == assetId));
        }

        if (search.Text is { } text)
        {
            query = query.Where(t => t.Number.Contains(text, StringComparison.OrdinalIgnoreCase)
                || t.Items.Any(i => i.AssetCode.Contains(text, StringComparison.OrdinalIgnoreCase) || i.AssetName.Contains(text, StringComparison.OrdinalIgnoreCase)));
        }

        var all = query.OrderByDescending(t => t.CreatedAtUtc).ThenByDescending(t => t.Id).ToList();
        return Task.FromResult(new PagedResult<TransferTicket>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<TransferTicket>> ListActiveAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TransferTicket>>([.. store.Transfers.Where(t => t.IsActive)]);

    public Task<IReadOnlyDictionary<Guid, string>> FindActiveAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(store.Transfers
            .SelectMany(t => t.Items.Where(i => i.Active && assetIds.Contains(i.AssetId)).Select(i => (i.AssetId, t.Number)))
            .GroupBy(x => x.AssetId)
            .ToDictionary(g => g.Key, g => g.First().Number));
}

/// <summary>Kho hồ sơ thanh lý trong bộ nhớ (quyết định 70, phần 70d).</summary>
internal sealed class InMemoryDisposalRepository(InMemoryStore store) : IDisposalRepository
{
    public void Add(DisposalCase disposal) => store.Disposals.Add(disposal);

    public Task<DisposalCase?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(store.Disposals.Find(d => d.Id == id));

    public Task<PagedResult<DisposalCase>> SearchAsync(DisposalSearch search, CancellationToken cancellationToken)
    {
        var query = store.Disposals.AsEnumerable();
        if (search.Statuses is { } statuses)
        {
            query = query.Where(d => statuses.Contains(d.Status));
        }

        if (search.AssetId is { } assetId)
        {
            query = query.Where(d => d.Items.Any(i => i.AssetId == assetId));
        }

        if (search.Text is { } text)
        {
            query = query.Where(d => d.Number.Contains(text, StringComparison.OrdinalIgnoreCase)
                || d.Items.Any(i => i.AssetCode.Contains(text, StringComparison.OrdinalIgnoreCase) || i.AssetName.Contains(text, StringComparison.OrdinalIgnoreCase)));
        }

        var all = query.OrderByDescending(d => d.CreatedAtUtc).ThenByDescending(d => d.Id).ToList();
        return Task.FromResult(new PagedResult<DisposalCase>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<RecoveredDisk>> ListDisksAsync(bool storedOnly, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecoveredDisk>>(
        [
            .. store.Disposals
                .SelectMany(d => d.Items.Where(i => i.DiskRecorded && (!storedOnly || i.DiskHandling == DiskHandling.Stored)).Select(i => (d, i)))
                .OrderByDescending(x => x.i.DiskRemovedOn)
                .ThenBy(x => x.i.AssetCode, StringComparer.Ordinal)
                .Select(x => new RecoveredDisk(
                    x.d.Id, x.d.Number, x.d.Status, x.i.AssetId, x.i.AssetCode, x.i.AssetName, x.i.DiskSerial!, x.i.DiskRemovedBy!, x.i.DiskRemovedOn!.Value,
                    x.i.DiskStoragePlace!, x.i.DiskHandling!.Value, x.i.DestroyedOn, x.i.DestructionMinutes)),
        ]);
}

/// <summary>Số hồ sơ thanh lý tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialDisposalNumbers : IDisposalNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        _next++;
        return Task.FromResult(string.Create(CultureInfo.InvariantCulture, $"TL-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{_next:000000}"));
    }
}

/// <summary>Số phiếu điều chuyển tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialTransferNumbers : ITransferNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        _next++;
        return Task.FromResult(string.Create(CultureInfo.InvariantCulture, $"DC-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{_next:000000}"));
    }
}

/// <summary>
/// Bộ đọc Excel giả (quyết định 72): trả về trang tính đã dựng sẵn trong test hoặc ném lỗi định dạng; ghi lại byte và tham số đã
/// nhận để kiểm tra phần giải mã Base64.
/// </summary>
internal sealed class FakeTabularReader : ITabularFileReader
{
    public TabularSheet Sheet { get; set; } = new("Thiết bị", []);

    public string? Failure { get; set; }

    public byte[]? LastContent { get; private set; }

    public string? LastSheetName { get; private set; }

    public int LastMaxRows { get; private set; }

    public TabularSheet ReadXlsx(ReadOnlyMemory<byte> content, string? sheetName, int maxRows)
    {
        LastContent = content.ToArray();
        LastSheetName = sheetName;
        LastMaxRows = maxRows;
        return Failure is { } failure ? throw new TabularFileException(failure) : Sheet;
    }

    /// <summary>Dựng trang tính từ các dòng (dòng đầu là dòng 1 của Excel); dòng trống bỏ qua nhưng vẫn giữ số dòng, như bộ đọc thật.</summary>
    public void Rows(params object?[][] rows) =>
        Sheet = new TabularSheet("Thiết bị", [.. rows.Select((cells, i) => new TabularSheetRow(i + 1, cells)).Where(r => !r.IsEmpty)]);
}

/// <summary>Giữ lại bảng tính hao mòn, thẻ tài sản được in PDF; trả về nội dung giả.</summary>
internal sealed class CapturingDepreciationPdf : IDepreciationPdfRenderer
{
    public List<DepreciationYearDocument> Years { get; } = [];

    public List<AssetCardDocument> Cards { get; } = [];

    public byte[] RenderYear(DepreciationYearDocument document)
    {
        Years.Add(document);
        return "%PDF-giả lập"u8.ToArray();
    }

    public byte[] RenderCard(AssetCardDocument document)
    {
        Cards.Add(document);
        return "%PDF-giả lập"u8.ToArray();
    }
}
