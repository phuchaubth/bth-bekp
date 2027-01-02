using Consent.Application.ConsentForms;
using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho hồ sơ thanh lý thiết bị CNTT (quyết định 70, phần 70d).</summary>
internal sealed class DisposalRepository(ConsentDbContext db) : IDisposalRepository
{
    public void Add(DisposalCase disposal) => db.EquipmentDisposals.Add(disposal);

    public Task<DisposalCase?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.EquipmentDisposals.Include(d => d.Items).Include(d => d.Entries).AsSplitQuery().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<PagedResult<DisposalCase>> SearchAsync(DisposalSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.EquipmentDisposals.AsNoTracking();
        if (search.Statuses is { } statuses)
        {
            var list = statuses.ToList();
            query = query.Where(d => list.Contains(d.Status));
        }

        if (search.AssetId is { } assetId)
        {
            query = query.Where(d => d.Items.Any(i => i.AssetId == assetId));
        }

        if (!string.IsNullOrEmpty(search.Text))
        {
            var text = search.Text;
            query = query.Where(d => d.Number.Contains(text) || d.Items.Any(i => i.AssetCode.Contains(text) || i.AssetName.Contains(text)));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(d => d.CreatedAtUtc)
            .ThenByDescending(d => d.Id)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .Include(d => d.Items)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<DisposalCase>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<RecoveredDisk>> ListDisksAsync(bool storedOnly, CancellationToken cancellationToken)
    {
        var items = db.EquipmentDisposalItems.AsNoTracking().Where(i => i.DiskSerial != null);
        if (storedOnly)
        {
            items = items.Where(i => i.DiskHandling == DiskHandling.Stored);
        }

        var rows = await items
            .Join(
                db.EquipmentDisposals.AsNoTracking(),
                i => i.DisposalId,
                d => d.Id,
                (i, d) => new
                {
                    d.Id,
                    d.Number,
                    d.Status,
                    i.AssetId,
                    i.AssetCode,
                    i.AssetName,
                    i.DiskSerial,
                    i.DiskRemovedBy,
                    i.DiskRemovedOn,
                    i.DiskStoragePlace,
                    i.DiskHandling,
                    i.DestroyedOn,
                    i.DestructionMinutes,
                })
            .OrderByDescending(r => r.DiskRemovedOn)
            .ThenBy(r => r.AssetCode)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. rows.Select(r => new RecoveredDisk(
                r.Id, r.Number, r.Status, r.AssetId, r.AssetCode, r.AssetName, r.DiskSerial!, r.DiskRemovedBy!, r.DiskRemovedOn!.Value,
                r.DiskStoragePlace!, r.DiskHandling!.Value, r.DestroyedOn, r.DestructionMinutes)),
        ];
    }
}

/// <summary>Số hồ sơ thanh lý <c>TL-{năm}-{số thứ tự}</c> từ sequence (năm theo giờ Việt Nam).</summary>
internal sealed class DisposalNumberGenerator(ConsentDbContext db) : IDisposalNumberGenerator
{
    public const string SequenceName = "EquipmentDisposalNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu sửa chữa: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.EquipmentDisposalNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"TL-{year}-{values.Single():000000}";
    }
}
