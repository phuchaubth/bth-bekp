using Consent.Application.Equipment;
using Consent.Domain.Equipment;

namespace Consent.Application.Tests.Fakes;

/// <summary>Kho dữ liệu hao mòn tài sản cố định trong bộ nhớ (quyết định 91).</summary>
internal sealed class InMemoryDepreciationRepository(InMemoryStore store) : IDepreciationRepository
{
    public void Add(DepreciationRegulation regulation) => store.DepreciationRegulations.Add(regulation);

    public void Remove(DepreciationRegulation regulation) => store.DepreciationRegulations.Remove(regulation);

    public void Add(DepreciationCategory category) => store.DepreciationCategories.Add(category);

    public void Remove(DepreciationCategory category) => store.DepreciationCategories.Remove(category);

    public void Add(DepreciationTypeMapping mapping) => store.DepreciationMappings.Add(mapping);

    public void Remove(DepreciationTypeMapping mapping) => store.DepreciationMappings.Remove(mapping);

    public void Add(AssetFinance finance) => store.AssetFinances.Add(finance);

    public void Add(AssetCostChange change) => store.AssetCostChanges.Add(change);

    public void Remove(AssetCostChange change) => store.AssetCostChanges.Remove(change);

    public void Add(DepreciationPeriod period) => store.DepreciationPeriods.Add(period);

    public void Remove(DepreciationPeriod period) => store.DepreciationPeriods.Remove(period);

    public void AddLines(IEnumerable<DepreciationLine> lines) => store.DepreciationLines.AddRange(lines);

    public void RemoveLines(IEnumerable<DepreciationLine> lines)
    {
        var ids = lines.Select(l => l.Id).ToHashSet();
        store.DepreciationLines.RemoveAll(l => ids.Contains(l.Id));
    }

    public Task<IReadOnlyList<DepreciationRegulation>> ListRegulationsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DepreciationRegulation>>([.. store.DepreciationRegulations.OrderBy(r => r.AppliesFromYear)]);

    public Task<IReadOnlyList<DepreciationCategory>> ListCategoriesAsync(Guid regulationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DepreciationCategory>>(
            [.. store.DepreciationCategories.Where(c => c.RegulationId == regulationId).OrderBy(c => c.SortOrder).ThenBy(c => c.Code, StringComparer.Ordinal)]);

    public Task<IReadOnlyList<DepreciationTypeMapping>> ListMappingsAsync(Guid regulationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DepreciationTypeMapping>>([.. store.DepreciationMappings.Where(m => m.RegulationId == regulationId)]);

    public Task<IReadOnlyList<DepreciationPeriod>> ListPeriodsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DepreciationPeriod>>([.. store.DepreciationPeriods.OrderByDescending(p => p.Year)]);

    public Task<IReadOnlyList<DepreciationLine>> ListLinesAsync(Guid periodId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DepreciationLine>>([.. store.DepreciationLines.Where(l => l.PeriodId == periodId)]);

    public Task<IReadOnlyList<DepreciationLine>> ListLinesForUpdateAsync(Guid periodId, CancellationToken cancellationToken) =>
        ListLinesAsync(periodId, cancellationToken);

    public Task<IReadOnlyList<DepreciationLine>> ListLinesForAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DepreciationLine>>([.. store.DepreciationLines.Where(l => l.AssetId == assetId).OrderByDescending(l => l.Year)]);

    public Task<AssetFinance?> GetFinanceAsync(Guid assetId, CancellationToken cancellationToken) =>
        Task.FromResult(store.AssetFinances.Find(f => f.AssetId == assetId));

    public Task<IReadOnlyList<AssetFinance>> ListFinancesForUpdateAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssetFinance>>([.. store.AssetFinances.Where(f => assetIds.Contains(f.AssetId))]);

    public Task<IReadOnlyList<AssetFinance>> ListFinancesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssetFinance>>([.. store.AssetFinances]);

    public Task<IReadOnlyList<AssetCostChange>> ListCostChangesAsync(Guid? assetId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssetCostChange>>(
            [.. store.AssetCostChanges.Where(c => assetId is null || c.AssetId == assetId).OrderBy(c => c.ChangedOn).ThenBy(c => c.RecordedAtUtc)]);

    public Task<AssetCostChange?> GetCostChangeAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AssetCostChanges.Find(c => c.Id == id));

    public Task<IReadOnlyList<Asset>> ListAllAssetsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Asset>>([.. store.Assets]);

    public Task<IReadOnlyDictionary<Guid, DateOnly>> ListDisposedOnAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, DateOnly>>(store.Disposals
            .Where(d => d.DisposedOn is not null)
            .SelectMany(d => d.Items.Select(i => (i.AssetId, DisposedOn: d.DisposedOn!.Value)))
            .GroupBy(x => x.AssetId)
            .ToDictionary(g => g.Key, g => g.Max(x => x.DisposedOn)));
}
