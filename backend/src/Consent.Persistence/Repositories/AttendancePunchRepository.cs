using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho dữ liệu điểm danh vào/ra (quyết định 81b).</summary>
internal sealed class AttendancePunchRepository(ConsentDbContext db) : IAttendancePunchRepository
{
    /// <summary>Số giải trình tối đa trả về một lần.</summary>
    private const int ExplanationLimit = 1000;

    public async Task<IReadOnlyList<AttendanceCampus>> ListCampusesAsync(CancellationToken cancellationToken) =>
        await db.AttendanceCampuses.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddCampus(AttendanceCampus campus) => db.AttendanceCampuses.Add(campus);

    public void RemoveCampus(AttendanceCampus campus) => db.AttendanceCampuses.Remove(campus);

    public async Task<IReadOnlyList<AttendanceDepartmentRule>> ListDepartmentRulesAsync(CancellationToken cancellationToken) =>
        await db.AttendanceDepartmentRules.ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddDepartmentRule(AttendanceDepartmentRule rule) => db.AttendanceDepartmentRules.Add(rule);

    public async Task<IReadOnlyList<AttendanceExemption>> ListExemptionsAsync(CancellationToken cancellationToken) =>
        await db.AttendanceExemptions.ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddExemption(AttendanceExemption exemption) => db.AttendanceExemptions.Add(exemption);

    public void RemoveExemption(AttendanceExemption exemption) => db.AttendanceExemptions.Remove(exemption);

    public async Task<IReadOnlyList<AttendanceDevice>> ListDevicesAsync(AttendanceDeviceSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.AttendanceDevices.AsQueryable();
        if (search.UserId is { } userId)
        {
            query = query.Where(d => d.UserId == userId);
        }

        if (search.Statuses is { } statuses)
        {
            query = query.Where(d => statuses.Contains(d.Status));
        }

        return await query.OrderByDescending(d => d.RegisteredAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<AttendanceDevice?> GetDeviceAsync(Guid id, CancellationToken cancellationToken) =>
        db.AttendanceDevices.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<AttendanceDevice?> FindDeviceAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.AttendanceDevices.AsNoTracking().FirstOrDefaultAsync(d => d.TokenHash == tokenHash, cancellationToken);

    public void AddDevice(AttendanceDevice device) => db.AttendanceDevices.Add(device);

    public async Task<IReadOnlyList<AttendancePunch>> ListPunchesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await db.AttendancePunches.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId) && p.Date >= from && p.Date <= to)
                .OrderBy(p => p.OccurredAtUtc)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public void AddPunch(AttendancePunch punch) => db.AttendancePunches.Add(punch);

    public async Task<int?> MaxUsedQrSeqAsync(AttendanceQrKind kind, Guid scopeId, long step, CancellationToken cancellationToken) =>
        await db.AttendanceQrUses.AsNoTracking()
            .Where(u => u.Kind == kind && u.ScopeId == scopeId && u.Step == step)
            .MaxAsync(u => (int?)u.Seq, cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> IsQrUsedAsync(AttendanceQrKind kind, Guid scopeId, long step, int seq, CancellationToken cancellationToken) =>
        db.AttendanceQrUses.AsNoTracking()
            .AnyAsync(u => u.Kind == kind && u.ScopeId == scopeId && u.Step == step && u.Seq == seq, cancellationToken);

    public void AddQrUse(AttendanceQrUse use) => db.AttendanceQrUses.Add(use);

    public async Task<IReadOnlyList<AttendanceExplanation>> ListExplanationsAsync(AttendanceExplanationSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.AttendanceExplanations.AsNoTracking();
        if (search.UserIds is { } userIds)
        {
            query = query.Where(e => userIds.Contains(e.UserId));
        }

        if (search.DepartmentIds is { } departmentIds)
        {
            query = query.Where(e => departmentIds.Contains(e.DepartmentId));
        }

        if (search.Status is { } status)
        {
            query = query.Where(e => e.Status == status);
        }

        if (search.From is { } from)
        {
            query = query.Where(e => e.Date >= from);
        }

        if (search.To is { } to)
        {
            query = query.Where(e => e.Date <= to);
        }

        return await query.OrderByDescending(e => e.CreatedAtUtc).Take(ExplanationLimit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<AttendanceExplanation?> GetExplanationAsync(Guid id, CancellationToken cancellationToken) =>
        db.AttendanceExplanations.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public void AddExplanation(AttendanceExplanation explanation) => db.AttendanceExplanations.Add(explanation);
}
