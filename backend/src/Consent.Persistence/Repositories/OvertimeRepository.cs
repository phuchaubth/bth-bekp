using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho đề nghị làm thêm giờ (quyết định 81d).</summary>
internal sealed class OvertimeRepository(ConsentDbContext db) : IOvertimeRepository
{
    public Task<OvertimeRequest?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.OvertimeRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OvertimeRequest>> ListAsync(OvertimeSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        IQueryable<OvertimeRequest> query = db.OvertimeRequests;
        if (search.Ids is { } ids)
        {
            query = query.Where(r => ids.Contains(r.Id));
        }

        if (search.UserIds is { } userIds)
        {
            query = query.Where(r => userIds.Contains(r.UserId));
        }

        if (search.DepartmentIds is { } departmentIds)
        {
            query = query.Where(r => departmentIds.Contains(r.DepartmentId));
        }

        if (search.Statuses is { } statuses)
        {
            query = query.Where(r => statuses.Contains(r.Status));
        }

        if (search.From is { } from)
        {
            query = query.Where(r => r.Date >= from);
        }

        if (search.To is { } to)
        {
            query = query.Where(r => r.Date <= to);
        }

        return await query.OrderBy(r => r.Date).ThenBy(r => r.StartTime).ThenBy(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(OvertimeRequest request) => db.OvertimeRequests.Add(request);
}
