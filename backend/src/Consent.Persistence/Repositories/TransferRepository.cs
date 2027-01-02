using Consent.Application.Equipment;
using Consent.Application.ConsentForms;
using Consent.Domain.Equipment;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho phiếu điều chuyển thiết bị CNTT (quyết định 70, phần 70d).</summary>
internal sealed class TransferRepository(ConsentDbContext db) : ITransferRepository
{
    private static readonly TransferStatus[] ActiveStatuses =
        [TransferStatus.PendingSourceHead, TransferStatus.PendingIt, TransferStatus.PendingDirector, TransferStatus.Approved];

    public void Add(TransferTicket ticket) => db.EquipmentTransfers.Add(ticket);

    public Task<TransferTicket?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentTransfers.Include(t => t.Items).Include(t => t.Entries).AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<PagedResult<TransferTicket>> SearchAsync(TransferSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.EquipmentTransfers.AsNoTracking();
        if (search.Scope is { } scope)
        {
            // Khoa thấy phiếu có khoa mình là nơi đi hoặc nơi đến, và phiếu do chính mình lập.
            var ids = scope.ToList();
            var creator = search.IncludeCreator;
            query = query.Where(t => (t.FromDepartmentId != null && ids.Contains(t.FromDepartmentId.Value))
                || (t.ToDepartmentId != null && ids.Contains(t.ToDepartmentId.Value))
                || (creator != null && t.CreatedByUserId == creator));
        }

        if (search.Statuses is { } statuses)
        {
            var list = statuses.ToList();
            query = query.Where(t => list.Contains(t.Status));
        }

        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(t => t.FromDepartmentId == departmentId || t.ToDepartmentId == departmentId);
        }

        if (search.AssetId is { } assetId)
        {
            query = query.Where(t => t.Items.Any(i => i.AssetId == assetId));
        }

        if (!string.IsNullOrEmpty(search.Text))
        {
            var text = search.Text;
            query = query.Where(t => t.Number.Contains(text) || t.Items.Any(i => i.AssetCode.Contains(text) || i.AssetName.Contains(text)));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenByDescending(t => t.Id)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .Include(t => t.Items)
            .Include(t => t.Entries)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<TransferTicket>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<TransferTicket>> ListActiveAsync(CancellationToken cancellationToken) =>
        await db.EquipmentTransfers
            .AsNoTracking()
            .Where(t => ActiveStatuses.Contains(t.Status))
            .Include(t => t.Items)
            .Include(t => t.Entries)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, string>> FindActiveAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken)
    {
        var ids = assetIds.ToList();
        var rows = await db.EquipmentTransferItems
            .Where(i => i.Active && ids.Contains(i.AssetId))
            .Join(db.EquipmentTransfers, i => i.TransferId, t => t.Id, (i, t) => new { i.AssetId, t.Number })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => g.First().Number);
    }
}

/// <summary>Số phiếu điều chuyển <c>DC-{năm}-{số thứ tự}</c> từ sequence (năm theo giờ Việt Nam).</summary>
internal sealed class TransferNumberGenerator(ConsentDbContext db) : ITransferNumberGenerator
{
    public const string SequenceName = "EquipmentTransferNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu sửa chữa: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.EquipmentTransferNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"DC-{year}-{values.Single():000000}";
    }
}
