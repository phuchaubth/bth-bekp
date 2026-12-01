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

        if (search.Text is { } text)
        {
            query = query.Where(a => Has(a.Code, text) || Has(a.Name, text) || Has(a.SerialNumber, text) || Has(a.Location, text)
                || Has(a.AssignedTo, text) || Has(a.Configuration.Hostname, text) || Has(a.Configuration.IpAddress, text));
        }

        var all = query.OrderBy(a => a.Code, StringComparer.Ordinal).ToList();
        return Task.FromResult(new PagedResult<Asset>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<Asset>> ListAssetsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Asset>>([.. store.Assets.Where(a => ids.Contains(a.Id))]);

    public Task<IReadOnlyList<AssetEvent>> ListEventsAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssetEvent>>([.. store.AssetEvents
            .Where(e => e.AssetId == assetId)
            .OrderByDescending(e => e.AtUtc)
            .ThenByDescending(e => e.Id)
            .Take(take)]);
}

/// <summary>Số thứ tự mã tài sản tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialAssetNumbers : IAssetNumberGenerator
{
    private long _next;

    public Task<long> NextAsync(CancellationToken cancellationToken) => Task.FromResult(++_next);
}
