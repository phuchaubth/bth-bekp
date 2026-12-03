using Consent.Application.ConsentForms;
using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho phiếu sửa chữa thiết bị CNTT và lịch tính hạn (quyết định 70, phần 70b).</summary>
internal sealed class RepairRepository(ConsentDbContext db) : IRepairRepository
{
    private static readonly RepairStatus[] OpenStatuses =
    [
        RepairStatus.New, RepairStatus.Received, RepairStatus.InProgress, RepairStatus.WaitingParts, RepairStatus.SentToVendor,
    ];

    public void Add(RepairTicket ticket) => db.EquipmentRepairTickets.Add(ticket);

    public void Add(EquipmentHoliday holiday) => db.EquipmentHolidays.Add(holiday);

    public void Remove(EquipmentHoliday holiday) => db.EquipmentHolidays.Remove(holiday);

    public void Add(EquipmentCriticalDepartment department) => db.EquipmentCriticalDepartments.Add(department);

    public void Remove(EquipmentCriticalDepartment department) => db.EquipmentCriticalDepartments.Remove(department);

    public Task<RepairTicket?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentRepairTickets.Include(t => t.Entries).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<RepairTicket?> FindOpenForAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        db.EquipmentRepairTickets.FirstOrDefaultAsync(
            t => t.AssetId == assetId && t.Status != RepairStatus.Accepted && t.Status != RepairStatus.Cancelled,
            cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> FindOpenNumbersAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken)
    {
        var ids = assetIds.ToList();
        var rows = await db.EquipmentRepairTickets
            .AsNoTracking()
            .Where(t => ids.Contains(t.AssetId) && t.Status != RepairStatus.Accepted && t.Status != RepairStatus.Cancelled)
            .Select(t => new { t.AssetId, t.Number })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => g.First().Number);
    }

    public async Task<PagedResult<RepairTicket>> SearchAsync(RepairSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.EquipmentRepairTickets.AsNoTracking();
        if (search.Scope is { } scope)
        {
            // Khoa thấy phiếu của khoa mình và phiếu do chính mình báo.
            var ids = scope.ToList();
            var reporter = search.IncludeReporter;
            query = query.Where(t => (t.DepartmentId != null && ids.Contains(t.DepartmentId.Value)) || (reporter != null && t.ReporterUserId == reporter));
        }

        var now = search.NowUtc;
        query = search.View switch
        {
            RepairView.Open => query.Where(t => OpenStatuses.Contains(t.Status)),
            RepairView.Overdue => query.Where(t => OpenStatuses.Contains(t.Status) && t.PausedAtUtc == null && t.DueAtUtc < now),
            RepairView.AwaitingAcceptance => query.Where(t => t.Status == RepairStatus.Completed),
            RepairView.Closed => query.Where(t => t.Status == RepairStatus.Accepted || t.Status == RepairStatus.Cancelled),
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
            // Nhóm theo loại hiện tại của thiết bị (quyết định 74): đổi nhóm của loại thì phiếu cũ theo nhóm mới.
            var assetIds = db.EquipmentAssets
                .Where(a => db.EquipmentTypes.Any(t => t.Id == a.TypeId && t.Group == group))
                .Select(a => a.Id);
            query = query.Where(t => assetIds.Contains(t.AssetId));
        }

        if (!string.IsNullOrEmpty(search.Text))
        {
            var text = search.Text;
            query = query.Where(t =>
                t.Number.Contains(text)
                || t.AssetCode.Contains(text)
                || t.AssetName.Contains(text)
                || t.Description.Contains(text)
                || t.ReporterName.Contains(text)
                || (t.TechnicianName != null && t.TechnicianName.Contains(text)));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        // Phiếu còn việc: hạn gần nhất trước; còn lại: báo mới nhất trước.
        var ordered = search.View is RepairView.Open or RepairView.Overdue
            ? query.OrderBy(t => t.DueAtUtc).ThenBy(t => t.Number)
            : query.OrderByDescending(t => t.ReportedAtUtc).ThenByDescending(t => t.Number);
        var items = await ordered
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<RepairTicket>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<RepairTicket>> ListCompletedBeforeAsync(DateTimeOffset completedBeforeUtc, CancellationToken cancellationToken) =>
        await db.EquipmentRepairTickets
            .Where(t => t.Status == RepairStatus.Completed && t.CompletedAtUtc != null && t.CompletedAtUtc <= completedBeforeUtc)
            .OrderBy(t => t.CompletedAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<RepairTicket>> ListForSummaryAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? scope, CancellationToken cancellationToken)
    {
        var query = db.EquipmentRepairTickets.AsNoTracking().Where(t =>
            (t.ReportedAtUtc >= fromUtc && t.ReportedAtUtc < toUtc)
            || (t.CompletedAtUtc != null && t.CompletedAtUtc >= fromUtc && t.CompletedAtUtc < toUtc)
            || (t.Status != RepairStatus.Accepted && t.Status != RepairStatus.Cancelled));
        if (scope is not null)
        {
            var ids = scope.ToList();
            query = query.Where(t => t.DepartmentId != null && ids.Contains(t.DepartmentId.Value));
        }

        return await query.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RepairTicket>> ListForAssetAsync(Guid assetId, int take, CancellationToken cancellationToken) =>
        await db.EquipmentRepairTickets
            .AsNoTracking()
            .Where(t => t.AssetId == assetId)
            .OrderByDescending(t => t.ReportedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<EquipmentHoliday>> ListHolidaysAsync(CancellationToken cancellationToken) =>
        await db.EquipmentHolidays.ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<EquipmentCriticalDepartment>> ListCriticalDepartmentsAsync(CancellationToken cancellationToken) =>
        await db.EquipmentCriticalDepartments.ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Số phiếu sửa chữa <c>SC-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence của SQL Server.</summary>
internal sealed class RepairNumberGenerator(ConsentDbContext db) : IRepairNumberGenerator
{
    public const string SequenceName = "EquipmentRepairNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.EquipmentRepairNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"SC-{year}-{values.Single():000000}";
    }
}
