using Consent.Application.SigningTimes;
using Consent.Domain.SigningTimes;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class SigningTimeRepository(ConsentDbContext db) : ISigningTimeRepository
{
    public void Add(SigningTimeRequest request) => db.SigningTimeRequests.Add(request);

    public Task<SigningTimeRequest?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.SigningTimeRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<SigningTimeRequest?> FindOpenAsync(Guid subjectId, Guid userId, CancellationToken cancellationToken) =>
        db.SigningTimeRequests.FirstOrDefaultAsync(
            r => r.SubjectId == subjectId
                && r.RequestedByUserId == userId
                && (r.Status == SigningTimeStatus.PendingDepartment
                    || r.Status == SigningTimeStatus.PendingPlanning
                    || r.Status == SigningTimeStatus.Approved),
            cancellationToken);

    public async Task<IReadOnlyList<SigningTimeRequest>> ListBySubjectAsync(Guid subjectId, CancellationToken cancellationToken) =>
        await db.SigningTimeRequests.AsNoTracking()
            .Where(r => r.SubjectId == subjectId)
            .OrderByDescending(r => r.RequestedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<SigningTimeRequest>> ListAsync(
        IReadOnlyList<Guid>? departmentIds, bool pending, int take, CancellationToken cancellationToken)
    {
        var query = db.SigningTimeRequests.AsNoTracking();
        if (departmentIds is not null)
        {
            query = query.Where(r => departmentIds.Contains(r.DepartmentId));
        }

        return await query
            .Where(r => (r.Status == SigningTimeStatus.PendingDepartment || r.Status == SigningTimeStatus.PendingPlanning) == pending)
            .OrderByDescending(r => r.RequestedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
