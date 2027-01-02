using Consent.Application.ConsentForms;
using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho kế hoạch và phiếu bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c).</summary>
internal sealed class MaintenanceRepository(ConsentDbContext db) : IMaintenanceRepository
{
    public void Add(MaintenancePlan plan) => db.EquipmentMaintenancePlans.Add(plan);

    public void Add(MaintenanceOrder order) => db.EquipmentMaintenanceOrders.Add(order);

    public async Task<IReadOnlyList<MaintenancePlan>> ListPlansAsync(CancellationToken cancellationToken) =>
        await db.EquipmentMaintenancePlans.ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MaintenancePlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentMaintenancePlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<MaintenanceOrder?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentMaintenanceOrders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<PagedResult<MaintenanceOrder>> SearchAsync(MaintenanceSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.EquipmentMaintenanceOrders.AsNoTracking().Include(o => o.Items).AsQueryable();
        if (search.Scope is { } scope)
        {
            var ids = scope.ToList();
            query = query.Where(o => o.DepartmentId != null && ids.Contains(o.DepartmentId.Value));
        }

        var today = search.Today;
        query = search.View switch
        {
            MaintenanceView.Open => query.Where(o => o.Status == MaintenanceStatus.Open),
            MaintenanceView.Overdue => query.Where(o => o.Status == MaintenanceStatus.Open && o.DueDate < today),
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
            var text = search.Text;
            query = query.Where(o =>
                o.Number.Contains(text) || o.AssetCode.Contains(text) || o.AssetName.Contains(text) || o.PlanName.Contains(text));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        // Chưa làm: hạn gần nhất trước; còn lại: hạn mới nhất trước.
        var ordered = search.View is MaintenanceView.Open or MaintenanceView.Overdue
            ? query.OrderBy(o => o.DueDate).ThenBy(o => o.Number)
            : query.OrderByDescending(o => o.DueDate).ThenByDescending(o => o.Number);
        var items = await ordered
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<MaintenanceOrder>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<MaintenanceHistory>> ListHistoryAsync(IReadOnlyCollection<Guid> planIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(planIds);
        var ids = planIds.ToList();
        var rows = await db.EquipmentMaintenanceOrders
            .AsNoTracking()
            .Where(o => ids.Contains(o.PlanId))
            .GroupBy(o => new { o.PlanId, o.AssetId })
            .Select(g => new
            {
                g.Key.PlanId,
                g.Key.AssetId,
                LastDue = g.Max(o => o.DueDate),
                LastClosed = g.Max(o => o.ClosedOn),
                Open = g.Count(o => o.Status == MaintenanceStatus.Open),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(r => new MaintenanceHistory(r.PlanId, r.AssetId, r.LastDue, r.LastClosed, r.Open > 0))];
    }

    public async Task<IReadOnlyList<MaintenanceOrder>> ListForSummaryAsync(
        DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? scope, CancellationToken cancellationToken)
    {
        var query = db.EquipmentMaintenanceOrders.AsNoTracking().Include(o => o.Items).Where(o =>
            (o.DueDate >= from && o.DueDate <= to)
            || (o.ClosedOn != null && o.ClosedOn >= from && o.ClosedOn <= to)
            || o.Status == MaintenanceStatus.Open);
        if (scope is not null)
        {
            var ids = scope.ToList();
            query = query.Where(o => o.DepartmentId != null && ids.Contains(o.DepartmentId.Value));
        }

        return await query.AsSplitQuery().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountOpenByPlanAsync(CancellationToken cancellationToken) =>
        await db.EquipmentMaintenanceOrders
            .Where(o => o.Status == MaintenanceStatus.Open)
            .GroupBy(o => o.PlanId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MaintenanceOrder>> ListOpenForAssetsAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken)
    {
        var ids = assetIds.ToList();
        return await db.EquipmentMaintenanceOrders
            .Where(o => o.Status == MaintenanceStatus.Open && ids.Contains(o.AssetId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Số phiếu bảo trì <c>BT-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence của SQL Server.</summary>
internal sealed class MaintenanceNumberGenerator(ConsentDbContext db) : IMaintenanceNumberGenerator
{
    public const string SequenceName = "EquipmentMaintenanceNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu sửa chữa: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.EquipmentMaintenanceNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"BT-{year}-{values.Single():000000}";
    }
}
