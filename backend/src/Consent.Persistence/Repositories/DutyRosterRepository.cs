using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho lịch trực và đề nghị đổi trực (quyết định 81c).</summary>
internal sealed class DutyRosterRepository(ConsentDbContext db) : IDutyRosterRepository
{
    /// <summary>Số đề nghị đổi trực tối đa mỗi lần tìm.</summary>
    private const int SwapLimit = 500;

    public Task<DutyRoster?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Rosters().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<DutyRoster?> FindAsync(string scopeKey, int year, int month, CancellationToken cancellationToken) =>
        Rosters().FirstOrDefaultAsync(r => r.ScopeKey == scopeKey && r.Year == year && r.Month == month, cancellationToken);

    public async Task<IReadOnlyList<DutyRosterSummary>> ListAsync(int year, int month, CancellationToken cancellationToken) =>
        await Summaries(db.DutyRosters.Where(r => r.Year == year && r.Month == month)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DutyRosterSummary>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Count == 0
            ? []
            : await Summaries(db.DutyRosters.Where(r => ids.Contains(r.Id))).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutyRoster>> ListApprovedAsync(int year, int month, CancellationToken cancellationToken) =>
        await Rosters().AsNoTracking()
            .Where(r => r.Year == year && r.Month == month && r.Status == DutyRosterStatus.Approved)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<DutyRosterSummary>> ListApprovedOfMemberAsync(
        Guid userId, int year, int month, CancellationToken cancellationToken) =>
        await Summaries(db.DutyRosters.Where(r => r.Year == year && r.Month == month && r.Status == DutyRosterStatus.Approved
                && r.Members.Any(m => m.UserId == userId && !m.Excluded)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<DutyRosterDay>> ListApprovedDaysAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await ApprovedDays(db.DutyRosterEntries.Where(e => userIds.Contains(e.UserId) && e.Date >= from && e.Date <= to))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutyRosterDay>> ListApprovedDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await ApprovedDays(db.DutyRosterEntries.Where(e => e.Date >= from && e.Date <= to)).ToListAsync(cancellationToken).ConfigureAwait(false);

    private IQueryable<DutyRosterDay> ApprovedDays(IQueryable<DutyRosterEntry> entries) =>
        entries.AsNoTracking().Join(
            db.DutyRosters.Where(r => r.Status == DutyRosterStatus.Approved),
            e => e.RosterId,
            r => r.Id,
            (e, r) => new DutyRosterDay(r.Id, r.Kind, r.DepartmentId, r.Title, e.UserId, e.Date, e.Code, r.ApprovedAtUtc));

    public void Add(DutyRoster roster) => db.DutyRosters.Add(roster);

    public void Remove(DutyRoster roster) => db.DutyRosters.Remove(roster);

    public Task<DutySwapRequest?> GetSwapAsync(Guid id, CancellationToken cancellationToken) =>
        db.DutySwapRequests.Include(s => s.Items).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DutySwapRequest>> ListSwapsAsync(DutySwapSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.DutySwapRequests.AsNoTracking();
        if (search.ParticipantUserId is { } userId)
        {
            query = query.Where(s => s.RequesterUserId == userId || s.CounterpartUserId == userId);
        }

        if (search.RosterId is { } rosterId)
        {
            query = query.Where(s => s.RosterId == rosterId);
        }

        if (search.Year is { } year)
        {
            query = query.Where(s => db.DutyRosters.Any(r => r.Id == s.RosterId && r.Year == year));
        }

        if (search.Month is { } month)
        {
            query = query.Where(s => db.DutyRosters.Any(r => r.Id == s.RosterId && r.Month == month));
        }

        if (search.Status is { } status)
        {
            query = query.Where(s => s.Status == status);
        }

        return await query.OrderByDescending(s => s.CreatedAtUtc)
            .ThenByDescending(s => s.Id)
            .Take(SwapLimit)
            .Include(s => s.Items)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutySwapRequest>> ListPendingSwapsAsync(Guid rosterId, CancellationToken cancellationToken) =>
        await db.DutySwapRequests.Include(s => s.Items)
            .Where(s => s.RosterId == rosterId && (s.Status == DutySwapStatus.PendingCounterpart || s.Status == DutySwapStatus.PendingApproval))
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> HasSwapsAsync(Guid rosterId, CancellationToken cancellationToken) =>
        db.DutySwapRequests.AnyAsync(s => s.RosterId == rosterId, cancellationToken);

    public void AddSwap(DutySwapRequest swap) => db.DutySwapRequests.Add(swap);

    public Task<int> CountSwapsAsync(DutySwapStatus status, Guid? counterpartUserId, CancellationToken cancellationToken) =>
        counterpartUserId is { } userId
            ? db.DutySwapRequests.CountAsync(s => s.Status == status && s.CounterpartUserId == userId, cancellationToken)
            : db.DutySwapRequests.CountAsync(s => s.Status == status, cancellationToken);

    public Task<int> CountRostersAsync(DutyRosterStatus status, CancellationToken cancellationToken) =>
        db.DutyRosters.CountAsync(r => r.Status == status, cancellationToken);

    private IQueryable<DutyRoster> Rosters() => db.DutyRosters.Include(r => r.Members).Include(r => r.Entries).AsSplitQuery();

    private static IQueryable<DutyRosterSummary> Summaries(IQueryable<DutyRoster> query) =>
        query.AsNoTracking().Select(r => new DutyRosterSummary(
            r.Id,
            r.Kind,
            r.DepartmentId,
            r.Title,
            r.Year,
            r.Month,
            r.Status,
            r.Members.Count(m => !m.Excluded),
            r.Entries.Count,
            r.SubmittedAtUtc,
            r.ApprovedAtUtc,
            r.ReturnReason));
}
