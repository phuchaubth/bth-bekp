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
}
