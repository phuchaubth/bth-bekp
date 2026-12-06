using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho dữ liệu hao mòn tài sản cố định (quyết định 91).</summary>
internal sealed class DepreciationRepository(ConsentDbContext db) : IDepreciationRepository
{
    public void Add(DepreciationRegulation regulation) => db.EquipmentDepreciationRegulations.Add(regulation);

    public void Remove(DepreciationRegulation regulation) => db.EquipmentDepreciationRegulations.Remove(regulation);

    public void Add(DepreciationCategory category) => db.EquipmentDepreciationCategories.Add(category);

    public void Remove(DepreciationCategory category) => db.EquipmentDepreciationCategories.Remove(category);

    public void Add(DepreciationTypeMapping mapping) => db.EquipmentDepreciationTypeMappings.Add(mapping);

    public void Remove(DepreciationTypeMapping mapping) => db.EquipmentDepreciationTypeMappings.Remove(mapping);

    public void Add(AssetFinance finance) => db.EquipmentAssetFinances.Add(finance);

    public void Add(AssetCostChange change) => db.EquipmentAssetCostChanges.Add(change);

    public void Remove(AssetCostChange change) => db.EquipmentAssetCostChanges.Remove(change);

    public void Add(DepreciationPeriod period) => db.EquipmentDepreciationPeriods.Add(period);

    public void Remove(DepreciationPeriod period) => db.EquipmentDepreciationPeriods.Remove(period);

    public void AddLines(IEnumerable<DepreciationLine> lines) => db.EquipmentDepreciationLines.AddRange(lines);

    public void RemoveLines(IEnumerable<DepreciationLine> lines) => db.EquipmentDepreciationLines.RemoveRange(lines);

    public async Task<IReadOnlyList<DepreciationRegulation>> ListRegulationsAsync(CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationRegulations.OrderBy(r => r.AppliesFromYear).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DepreciationCategory>> ListCategoriesAsync(Guid regulationId, CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationCategories
            .Where(c => c.RegulationId == regulationId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<DepreciationTypeMapping>> ListMappingsAsync(Guid regulationId, CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationTypeMappings.Where(m => m.RegulationId == regulationId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DepreciationPeriod>> ListPeriodsAsync(CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationPeriods.OrderByDescending(p => p.Year).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DepreciationLine>> ListLinesAsync(Guid periodId, CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationLines.AsNoTracking().Where(l => l.PeriodId == periodId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DepreciationLine>> ListLinesForUpdateAsync(Guid periodId, CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationLines.Where(l => l.PeriodId == periodId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DepreciationLine>> ListLinesForAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        await db.EquipmentDepreciationLines
            .AsNoTracking()
            .Where(l => l.AssetId == assetId)
            .OrderByDescending(l => l.Year)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<AssetFinance?> GetFinanceAsync(Guid assetId, CancellationToken cancellationToken) =>
        db.EquipmentAssetFinances.FirstOrDefaultAsync(f => f.AssetId == assetId, cancellationToken);

    public async Task<IReadOnlyList<AssetFinance>> ListFinancesForUpdateAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken)
    {
        var ids = assetIds.ToList();
        return await db.EquipmentAssetFinances.Where(f => ids.Contains(f.AssetId)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AssetFinance>> ListFinancesAsync(CancellationToken cancellationToken) =>
        await db.EquipmentAssetFinances.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AssetCostChange>> ListCostChangesAsync(Guid? assetId, CancellationToken cancellationToken) =>
        await db.EquipmentAssetCostChanges
            .AsNoTracking()
            .Where(c => assetId == null || c.AssetId == assetId)
            .OrderBy(c => c.ChangedOn)
            .ThenBy(c => c.RecordedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<AssetCostChange?> GetCostChangeAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentAssetCostChanges.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Asset>> ListAllAssetsAsync(CancellationToken cancellationToken) =>
        await db.EquipmentAssets.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, DateOnly>> ListDisposedOnAsync(CancellationToken cancellationToken)
    {
        var rows = await db.EquipmentDisposals
            .AsNoTracking()
            .Where(d => d.DisposedOn != null)
            .SelectMany(d => d.Items.Select(i => new { i.AssetId, DisposedOn = d.DisposedOn!.Value }))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => g.Max(r => r.DisposedOn));
    }
}
