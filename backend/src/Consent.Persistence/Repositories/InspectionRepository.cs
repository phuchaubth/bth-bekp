using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho lịch kiểm định và các lần kiểm định (quyết định 74).</summary>
internal sealed class InspectionRepository(ConsentDbContext db) : IInspectionRepository
{
    public void Add(InspectionSchedule schedule) => db.EquipmentInspectionSchedules.Add(schedule);

    public void Add(InspectionRecord record) => db.EquipmentInspectionRecords.Add(record);

    public void Remove(InspectionSchedule schedule) => db.EquipmentInspectionSchedules.Remove(schedule);

    public Task<InspectionSchedule?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentInspectionSchedules.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<InspectionSchedule>> ListForAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        await db.EquipmentInspectionSchedules.AsNoTracking().Where(s => s.AssetId == assetId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<InspectionRecord>> ListRecordsAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        await db.EquipmentInspectionRecords
            .AsNoTracking()
            .Where(r => r.AssetId == assetId)
            .OrderByDescending(r => r.PerformedOn)
            .ThenByDescending(r => r.RecordedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> HasRecordsAsync(Guid scheduleId, CancellationToken cancellationToken) =>
        db.EquipmentInspectionRecords.AnyAsync(r => r.ScheduleId == scheduleId, cancellationToken);

    public async Task<IReadOnlyCollection<Guid>> AssetsWithKindAsync(
        IReadOnlyCollection<Guid> assetIds, InspectionKind kind, CancellationToken cancellationToken)
    {
        var ids = assetIds.ToList();
        return await db.EquipmentInspectionSchedules
            .Where(s => s.Kind == kind && ids.Contains(s.AssetId))
            .Select(s => s.AssetId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<PagedResult<InspectionRow>> SearchAsync(InspectionSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = Rows(search.Scope, search.Group);
        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(x => x.Asset.DepartmentId == departmentId);
        }

        if (search.WarehouseOnly)
        {
            query = query.Where(x => x.Asset.DepartmentId == null);
        }

        if (search.Kind is { } kind)
        {
            query = query.Where(x => x.Schedule.Kind == kind);
        }

        var until = search.AttentionUntil;
        query = search.View switch
        {
            InspectionView.Attention => query.Where(x =>
                x.Schedule.IsActive && (x.Schedule.LastResult == InspectionResult.Fail || x.Schedule.DueDate <= until)),
            InspectionView.Active => query.Where(x => x.Schedule.IsActive),
            InspectionView.Paused => query.Where(x => !x.Schedule.IsActive),
            _ => query,
        };

        if (search.Text is { } text)
        {
            query = query.Where(x =>
                x.Asset.Code.Contains(text)
                || x.Asset.Name.Contains(text)
                || (x.Asset.SerialNumber != null && x.Asset.SerialNumber.Contains(text))
                || (x.Schedule.LastCertificateNumber != null && x.Schedule.LastCertificateNumber.Contains(text)));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var ordered = search.View is InspectionView.Attention or InspectionView.Active
            ? query.OrderBy(x => x.Schedule.DueDate).ThenBy(x => x.Asset.Code)
            : query.OrderBy(x => x.Asset.Code).ThenBy(x => x.Schedule.Kind);
        var items = await ordered
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<InspectionRow>([.. items.Select(x => new InspectionRow(x.Schedule, x.Asset))], search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<InspectionRow>> ListActiveAsync(
        IReadOnlyCollection<Guid>? scope, EquipmentGroup? group, CancellationToken cancellationToken)
    {
        var items = await Rows(scope, group).Where(x => x.Schedule.IsActive).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. items.Select(x => new InspectionRow(x.Schedule, x.Asset))];
    }

    public async Task<IReadOnlyList<InspectionCoverageRow>> ListCoverageAsync(InspectionCoverageSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var typeIds = search.TypeIds.ToList();
        if (typeIds.Count == 0)
        {
            return [];
        }

        var assets = db.EquipmentAssets.AsNoTracking().Where(a => a.Status != AssetStatus.Disposed && typeIds.Contains(a.TypeId));
        if (search.Scope is not null)
        {
            var ids = search.Scope.ToList();
            assets = assets.Where(a => a.DepartmentId != null && ids.Contains(a.DepartmentId.Value));
        }

        if (search.DepartmentId is { } departmentId)
        {
            assets = assets.Where(a => a.DepartmentId == departmentId);
        }

        if (search.WarehouseOnly)
        {
            assets = assets.Where(a => a.DepartmentId == null);
        }

        if (search.Text is { } text)
        {
            assets = assets.Where(a => a.Code.Contains(text) || a.Name.Contains(text) || (a.SerialNumber != null && a.SerialNumber.Contains(text)));
        }

        var list = await assets.ToListAsync(cancellationToken).ConfigureAwait(false);
        var scheduled = await (
                from schedule in db.EquipmentInspectionSchedules.AsNoTracking()
                join asset in assets on schedule.AssetId equals asset.Id
                select new { schedule.AssetId, schedule.Kind })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var kinds = scheduled.ToLookup(x => x.AssetId, x => x.Kind);
        return [.. list.Select(a => new InspectionCoverageRow(a, [.. kinds[a.Id]]))];
    }

    /// <summary>Lịch kèm thiết bị chưa thanh lý, theo phạm vi khoa và nhóm của loại thiết bị, chỉ đọc.</summary>
    private IQueryable<ScheduleAsset> Rows(IReadOnlyCollection<Guid>? scope, EquipmentGroup? group)
    {
        var query =
            from schedule in db.EquipmentInspectionSchedules.AsNoTracking()
            join asset in db.EquipmentAssets.AsNoTracking() on schedule.AssetId equals asset.Id
            where asset.Status != AssetStatus.Disposed
            select new ScheduleAsset { Schedule = schedule, Asset = asset };
        if (scope is not null)
        {
            var ids = scope.ToList();
            query = query.Where(x => x.Asset.DepartmentId != null && ids.Contains(x.Asset.DepartmentId.Value));
        }

        if (group is { } value)
        {
            query = query.Where(x => db.EquipmentTypes.Any(t => t.Id == x.Asset.TypeId && t.Group == value));
        }

        return query;
    }

    private sealed class ScheduleAsset
    {
        public required InspectionSchedule Schedule { get; init; }

        public required Asset Asset { get; init; }
    }
}
