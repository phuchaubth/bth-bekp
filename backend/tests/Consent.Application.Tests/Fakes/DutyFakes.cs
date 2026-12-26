using Consent.Application.Attendance;
using Consent.Domain.Attendance;

namespace Consent.Application.Tests.Fakes;

/// <summary>Kho lịch trực và đề nghị đổi trực trong bộ nhớ (quyết định 81c).</summary>
internal sealed class InMemoryDutyRosterRepository(InMemoryStore store) : IDutyRosterRepository
{
    public Task<DutyRoster?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.DutyRosters.FirstOrDefault(r => r.Id == id));

    /// <summary>Phạm vi so không phân biệt hoa thường như collation của cột trong SQL Server.</summary>
    public Task<DutyRoster?> FindAsync(string scopeKey, int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult(store.DutyRosters.FirstOrDefault(r =>
            string.Equals(r.ScopeKey, scopeKey, StringComparison.OrdinalIgnoreCase) && r.Year == year && r.Month == month));

    public Task<IReadOnlyList<DutyRosterSummary>> ListAsync(int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DutyRosterSummary>>([.. store.DutyRosters.Where(r => r.Year == year && r.Month == month).Select(Summary)]);

    public Task<IReadOnlyList<DutyRosterSummary>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DutyRosterSummary>>([.. store.DutyRosters.Where(r => ids.Contains(r.Id)).Select(Summary)]);

    public Task<IReadOnlyList<DutyRoster>> ListApprovedAsync(int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DutyRoster>>(
            [.. store.DutyRosters.Where(r => r.Year == year && r.Month == month && r.Status == DutyRosterStatus.Approved)]);

    public Task<IReadOnlyList<DutyRosterSummary>> ListApprovedOfMemberAsync(
        Guid userId, int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DutyRosterSummary>>(
        [
            .. store.DutyRosters
                .Where(r => r.Year == year && r.Month == month && r.Status == DutyRosterStatus.Approved && r.HasMember(userId))
                .Select(Summary),
        ]);

    public Task<IReadOnlyList<DutyRosterDay>> ListApprovedDaysAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DutyRosterDay>>(
        [
            .. store.DutyRosters
                .Where(r => r.Status == DutyRosterStatus.Approved)
                .SelectMany(r => r.Entries
                    .Where(e => userIds.Contains(e.UserId) && e.Date >= from && e.Date <= to)
                    .Select(e => new DutyRosterDay(r.Id, r.Kind, r.DepartmentId, r.Title, e.UserId, e.Date, e.Code, r.ApprovedAtUtc))),
        ]);

    public Task<IReadOnlyList<DutyRosterDay>> ListApprovedDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        ListApprovedDaysAsync([.. store.DutyRosters.SelectMany(r => r.Entries).Select(e => e.UserId).Distinct()], from, to, cancellationToken);

    public void Add(DutyRoster roster) => store.DutyRosters.Add(roster);

    public void Remove(DutyRoster roster) => store.DutyRosters.Remove(roster);

    public Task<DutySwapRequest?> GetSwapAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.DutySwapRequests.FirstOrDefault(s => s.Id == id));

    public Task<IReadOnlyList<DutySwapRequest>> ListSwapsAsync(DutySwapSearch search, CancellationToken cancellationToken)
    {
        var rosters = store.DutyRosters.ToDictionary(r => r.Id);
        return Task.FromResult<IReadOnlyList<DutySwapRequest>>(
        [
            .. store.DutySwapRequests
                .Where(s => search.ParticipantUserId is not { } user || s.RequesterUserId == user || s.CounterpartUserId == user)
                .Where(s => search.RosterId is not { } roster || s.RosterId == roster)
                .Where(s => search.Year is not { } year || (rosters.TryGetValue(s.RosterId, out var r) && r.Year == year))
                .Where(s => search.Month is not { } month || (rosters.TryGetValue(s.RosterId, out var r) && r.Month == month))
                .Where(s => search.Status is not { } status || s.Status == status)
                .OrderByDescending(s => s.CreatedAtUtc)
                .ThenByDescending(s => s.Id)
                .Take(500),
        ]);
    }

    public Task<IReadOnlyList<DutySwapRequest>> ListPendingSwapsAsync(Guid rosterId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DutySwapRequest>>([.. store.DutySwapRequests.Where(s => s.RosterId == rosterId && s.IsPending)]);

    public Task<bool> HasSwapsAsync(Guid rosterId, CancellationToken cancellationToken) =>
        Task.FromResult(store.DutySwapRequests.Exists(s => s.RosterId == rosterId));

    public void AddSwap(DutySwapRequest swap) => store.DutySwapRequests.Add(swap);

    public Task<int> CountSwapsAsync(DutySwapStatus status, Guid? counterpartUserId, CancellationToken cancellationToken) =>
        Task.FromResult(store.DutySwapRequests.Count(s => s.Status == status && (counterpartUserId is not { } user || s.CounterpartUserId == user)));

    public Task<int> CountRostersAsync(DutyRosterStatus status, CancellationToken cancellationToken) =>
        Task.FromResult(store.DutyRosters.Count(r => r.Status == status));

    private static DutyRosterSummary Summary(DutyRoster r) =>
        new(r.Id, r.Kind, r.DepartmentId, r.Title, r.Year, r.Month, r.Status, r.MemberIds.Count, r.Entries.Count, r.SubmittedAtUtc,
            r.ApprovedAtUtc, r.ReturnReason);
}

/// <summary>Giữ lại tài liệu lịch trực cần in (test xem nội dung), trả về vài byte giả.</summary>
internal sealed class CapturingDutyRosterPdf : IDutyRosterPdfRenderer
{
    public List<DutyRosterDocument> Documents { get; } = [];

    public DutyRosterDocument Last => Documents[^1];

    public byte[] Render(DutyRosterDocument document)
    {
        Documents.Add(document);
        return "%PDF-duty"u8.ToArray();
    }
}
