using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Tests.Fakes;

/// <summary>Kho lịch kiểm định trong bộ nhớ (quyết định 74), điều kiện lọc như bản SQL Server.</summary>
internal sealed class InMemoryInspectionRepository(InMemoryStore store) : IInspectionRepository
{
    public void Add(InspectionSchedule schedule) => store.InspectionSchedules.Add(schedule);

    public void Add(InspectionRecord record) => store.InspectionRecords.Add(record);

    public void Remove(InspectionSchedule schedule) => store.InspectionSchedules.Remove(schedule);

    public Task<InspectionSchedule?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.InspectionSchedules.Find(s => s.Id == id));

    public Task<IReadOnlyList<InspectionSchedule>> ListForAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InspectionSchedule>>([.. store.InspectionSchedules.Where(s => s.AssetId == assetId)]);

    public Task<IReadOnlyList<InspectionRecord>> ListRecordsAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InspectionRecord>>(
            [.. store.InspectionRecords.Where(r => r.AssetId == assetId).OrderByDescending(r => r.PerformedOn).ThenByDescending(r => r.RecordedAtUtc).Take(take)]);

    public Task<bool> HasRecordsAsync(Guid scheduleId, CancellationToken cancellationToken) =>
        Task.FromResult(store.InspectionRecords.Exists(r => r.ScheduleId == scheduleId));

    public Task<IReadOnlyCollection<Guid>> AssetsWithKindAsync(
        IReadOnlyCollection<Guid> assetIds, InspectionKind kind, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<Guid>>([.. store.InspectionSchedules.Where(s => s.Kind == kind && assetIds.Contains(s.AssetId)).Select(s => s.AssetId)]);

    public Task<PagedResult<InspectionRow>> SearchAsync(InspectionSearch search, CancellationToken cancellationToken)
    {
        static bool Has(string? value, string text) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);
        var query = Rows(search.Scope, search.Group);
        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(r => r.Asset.DepartmentId == departmentId);
        }

        if (search.WarehouseOnly)
        {
            query = query.Where(r => r.Asset.DepartmentId is null);
        }

        if (search.Kind is { } kind)
        {
            query = query.Where(r => r.Schedule.Kind == kind);
        }

        query = search.View switch
        {
            InspectionView.Attention => query.Where(r =>
                r.Schedule.IsActive && (r.Schedule.LastResult == InspectionResult.Fail || r.Schedule.DueDate <= search.AttentionUntil)),
            InspectionView.Active => query.Where(r => r.Schedule.IsActive),
            InspectionView.Paused => query.Where(r => !r.Schedule.IsActive),
            _ => query,
        };

        if (search.Text is { } text)
        {
            query = query.Where(r => Has(r.Asset.Code, text) || Has(r.Asset.Name, text) || Has(r.Asset.SerialNumber, text)
                || Has(r.Schedule.LastCertificateNumber, text));
        }

        var all = (search.View is InspectionView.Attention or InspectionView.Active
            ? query.OrderBy(r => r.Schedule.DueDate).ThenBy(r => r.Asset.Code, StringComparer.Ordinal)
            : query.OrderBy(r => r.Asset.Code, StringComparer.Ordinal).ThenBy(r => r.Schedule.Kind)).ToList();
        return Task.FromResult(new PagedResult<InspectionRow>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<InspectionRow>> ListActiveAsync(
        IReadOnlyCollection<Guid>? scope, EquipmentGroup? group, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InspectionRow>>([.. Rows(scope, group).Where(r => r.Schedule.IsActive)]);

    public Task<IReadOnlyList<InspectionCoverageRow>> ListCoverageAsync(InspectionCoverageSearch search, CancellationToken cancellationToken)
    {
        static bool Has(string? value, string text) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);
        var assets = store.Assets.Where(a => a.Status != AssetStatus.Disposed && search.TypeIds.Contains(a.TypeId));
        if (search.Scope is not null)
        {
            assets = assets.Where(a => a.DepartmentId is { } d && search.Scope.Contains(d));
        }

        if (search.DepartmentId is { } departmentId)
        {
            assets = assets.Where(a => a.DepartmentId == departmentId);
        }

        if (search.WarehouseOnly)
        {
            assets = assets.Where(a => a.DepartmentId is null);
        }

        if (search.Text is { } text)
        {
            assets = assets.Where(a => Has(a.Code, text) || Has(a.Name, text) || Has(a.SerialNumber, text));
        }

        return Task.FromResult<IReadOnlyList<InspectionCoverageRow>>(
            [.. assets.Select(a => new InspectionCoverageRow(a, [.. store.InspectionSchedules.Where(s => s.AssetId == a.Id).Select(s => s.Kind)]))]);
    }

    private IEnumerable<InspectionRow> Rows(IReadOnlyCollection<Guid>? scope, EquipmentGroup? group)
    {
        var rows = store.InspectionSchedules
            .Join(store.Assets, s => s.AssetId, a => a.Id, (s, a) => new InspectionRow(s, a))
            .Where(r => r.Asset.Status != AssetStatus.Disposed);
        if (scope is not null)
        {
            rows = rows.Where(r => r.Asset.DepartmentId is { } d && scope.Contains(d));
        }

        if (group is { } value)
        {
            rows = rows.Where(r => store.EquipmentTypes.Exists(t => t.Id == r.Asset.TypeId && t.Group == value));
        }

        return rows;
    }
}
