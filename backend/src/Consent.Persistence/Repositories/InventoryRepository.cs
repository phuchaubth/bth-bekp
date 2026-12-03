using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho đợt kiểm kê thiết bị CNTT (quyết định 70, phần 70c).</summary>
internal sealed class InventoryRepository(ConsentDbContext db) : IInventoryRepository
{
    public void Add(InventoryAudit audit) => db.EquipmentInventories.Add(audit);

    public async Task<IReadOnlyList<InventoryAudit>> ListAsync(CancellationToken cancellationToken) =>
        await db.EquipmentInventories
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, InventoryCounts>> CountLinesAsync(CancellationToken cancellationToken) =>
        await db.EquipmentInventoryLines
            .GroupBy(l => l.AuditId)
            .Select(g => new
            {
                g.Key,
                Listed = g.Count(l => l.Listed),
                Found = g.Count(l => l.Listed && l.Found),
                Extra = g.Count(l => !l.Listed),
            })
            .ToDictionaryAsync(g => g.Key, g => new InventoryCounts(g.Listed, g.Found, g.Extra), cancellationToken)
            .ConfigureAwait(false);

    public Task<InventoryAudit?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentInventories.Include(a => a.Lines).AsSplitQuery().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> FindOpenAuditsAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken)
    {
        var ids = assetIds.ToList();
        var rows = await db.EquipmentInventoryLines
            .Where(l => l.Listed && l.AssetId != null && ids.Contains(l.AssetId.Value))
            .Join(db.EquipmentInventories.Where(a => a.Status == InventoryStatus.Open), l => l.AuditId, a => a.Id, (l, a) => new { AssetId = l.AssetId!.Value, a.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => g.First().Name);
    }
}
