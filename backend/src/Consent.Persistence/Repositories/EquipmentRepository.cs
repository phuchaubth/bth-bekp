using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho tài sản (quyết định 70; thiết bị CNTT và y tế, quyết định 74).</summary>
internal sealed class EquipmentRepository(ConsentDbContext db) : IEquipmentRepository
{
    public void Add(EquipmentType type) => db.EquipmentTypes.Add(type);

    public void Add(Asset asset) => db.EquipmentAssets.Add(asset);

    public void Add(AssetEvent assetEvent) => db.EquipmentAssetEvents.Add(assetEvent);

    public async Task<IReadOnlyList<EquipmentType>> ListTypesAsync(CancellationToken cancellationToken) =>
        await db.EquipmentTypes.ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<EquipmentType?> GetTypeAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentTypes.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<bool> TypeCodeExistsAsync(string code, Guid? excludeId, CancellationToken cancellationToken) =>
        db.EquipmentTypes.AnyAsync(t => t.Code == code && t.Id != excludeId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountAssetsByTypeAsync(CancellationToken cancellationToken) =>
        await db.EquipmentAssets
            .Where(a => a.Status != AssetStatus.Disposed)
            .GroupBy(a => a.TypeId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken)
            .ConfigureAwait(false);

    public Task<Asset?> GetAssetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentAssets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Asset?> FindAssetByCodeAsync(string code, CancellationToken cancellationToken) =>
        db.EquipmentAssets.FirstOrDefaultAsync(a => a.Code == code, cancellationToken);

    public Task<bool> AssetCodeExistsAsync(string code, Guid? excludeId, CancellationToken cancellationToken) =>
        db.EquipmentAssets.AnyAsync(a => a.Code == code && a.Id != excludeId, cancellationToken);

    public async Task<PagedResult<Asset>> SearchAssetsAsync(AssetSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = Filter(search);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderBy(a => a.Code)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<Asset>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<Asset>> ListAssetsForExportAsync(AssetSearch search, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        return await Filter(search).OrderBy(a => a.Code).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<string>> FindExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        var list = codes.Distinct(StringComparer.Ordinal).ToList();
        return list.Count == 0
            ? []
            : await db.EquipmentAssets.Where(a => list.Contains(a.Code)).Select(a => a.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, string>> FindCodesBySerialAsync(
        IReadOnlyCollection<string> serials, CancellationToken cancellationToken)
    {
        var list = serials.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (list.Count == 0)
        {
            return result;
        }

        // Đối chiếu trên SQL Server theo collation của cột (mặc định không phân biệt hoa thường), rồi gom lại không phân biệt hoa thường.
        var found = await db.EquipmentAssets
            .Where(a => a.SerialNumber != null && list.Contains(a.SerialNumber))
            .OrderBy(a => a.Code)
            .Select(a => new { Serial = a.SerialNumber!, a.Code })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var item in found)
        {
            result.TryAdd(item.Serial, item.Code);
        }

        return result;
    }

    /// <summary>Điều kiện tìm tài sản dùng chung cho danh sách (chia trang) và xuất Excel.</summary>
    private IQueryable<Asset> Filter(AssetSearch search)
    {
        var query = db.EquipmentAssets.AsNoTracking();
        if (search.Scope is { } scope)
        {
            var ids = scope.ToList();
            query = query.Where(a => a.DepartmentId != null && ids.Contains(a.DepartmentId.Value));
        }

        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(a => a.DepartmentId == departmentId);
        }

        if (search.WarehouseOnly)
        {
            query = query.Where(a => a.DepartmentId == null);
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
            query = query.Where(a => db.EquipmentTypes.Any(t => t.Id == a.TypeId && t.Group == group));
        }

        if (search.Text is { } text)
        {
            query = query.Where(a =>
                a.Code.Contains(text)
                || a.Name.Contains(text)
                || (a.SerialNumber != null && a.SerialNumber.Contains(text))
                || (a.Location != null && a.Location.Contains(text))
                || (a.AssignedTo != null && a.AssignedTo.Contains(text))
                || (a.Configuration.Hostname != null && a.Configuration.Hostname.Contains(text))
                || (a.Configuration.IpAddress != null && a.Configuration.IpAddress.Contains(text)));
        }

        return query;
    }

    public async Task<IReadOnlyList<Asset>> ListAssetsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.ToList();
        return await db.EquipmentAssets.AsNoTracking().Where(a => list.Contains(a.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Asset>> ListAssetsForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.ToList();
        return await db.EquipmentAssets.Where(a => list.Contains(a.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AssetEvent>> ListEventsAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        await db.EquipmentAssetEvents
            .AsNoTracking()
            .Where(e => e.AssetId == assetId)
            .OrderByDescending(e => e.AtUtc)
            .ThenByDescending(e => e.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Asset>> ListInUseByTypesAsync(IReadOnlyCollection<Guid> typeIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(typeIds);
        if (typeIds.Count == 0)
        {
            return [];
        }

        var ids = typeIds.ToList();
        return await db.EquipmentAssets
            .AsNoTracking()
            .Where(a => ids.Contains(a.TypeId) && a.Status == AssetStatus.InUse)
            .OrderBy(a => a.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Asset>> ListForInventoryAsync(
        IReadOnlyCollection<Guid>? departmentIds, bool includeWarehouse, CancellationToken cancellationToken)
    {
        var query = db.EquipmentAssets.AsNoTracking().Where(a => a.Status != AssetStatus.Disposed);
        if (departmentIds is not null)
        {
            var ids = departmentIds.ToList();
            query = query.Where(a => (a.DepartmentId != null && ids.Contains(a.DepartmentId.Value)) || (includeWarehouse && a.DepartmentId == null));
        }

        return await query.OrderBy(a => a.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Số thứ tự mã tài sản tự sinh từ sequence của SQL Server (không trùng khi lập đồng thời).</summary>
internal sealed class AssetNumberGenerator(ConsentDbContext db) : IAssetNumberGenerator
{
    public const string SequenceName = "EquipmentAssetNumbers";

    public async Task<long> NextAsync(CancellationToken cancellationToken)
    {
        // Như số phiếu: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.EquipmentAssetNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return values.Single();
    }
}
