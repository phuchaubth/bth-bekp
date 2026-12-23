using System.Globalization;
using Consent.Application.ConsentForms;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.OutpatientAssessments;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class OutpatientAssessmentRepository(ConsentDbContext db) : IOutpatientAssessmentRepository
{
    public void Add(OutpatientAssessment assessment) => db.OutpatientAssessments.Add(assessment);

    public void Remove(OutpatientAssessment assessment) => db.OutpatientAssessments.Remove(assessment);

    public Task<OutpatientAssessment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.OutpatientAssessments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OutpatientAssessment>> ListByEncountersAsync(
        Guid patientId, IReadOnlyCollection<string> encounterNumbers, CancellationToken cancellationToken)
    {
        if (encounterNumbers.Count == 0)
        {
            return [];
        }

        return await db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.EncounterNo != null && encounterNumbers.Contains(a.EncounterNo))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<OutpatientAssessment?> FindLatestCompletedAsync(Guid patientId, CancellationToken cancellationToken) =>
        db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.Status == OutpatientAssessmentStatus.Completed)
            .OrderByDescending(a => a.CompletedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<OutpatientAssessmentRow>> SearchAsync(
        OutpatientAssessmentSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.OutpatientAssessments.AsNoTracking();
        if (search.DepartmentIds is { } departmentIds)
        {
            query = query.Where(a => departmentIds.Contains(a.DepartmentId));
        }

        if (search.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        if (search.FromUtc is { } fromUtc)
        {
            query = query.Where(a => a.CreatedAtUtc >= fromUtc);
        }

        if (search.ToUtc is { } toUtc)
        {
            query = query.Where(a => a.CreatedAtUtc < toUtc);
        }

        if (search.Keyword is { } keyword)
        {
            // Họ tên: mỗi chữ của từ khóa phải có trong họ tên, không phân biệt dấu (như tìm phiếu đồng thuận, quyết định 116).
            var byName = db.Patients.AsNoTracking();
            foreach (var word in ConsentFormFilters.NameWords(keyword))
            {
                byName = byName.Where(p => p.FullName.Contains(word));
            }

            var namedPatientIds = byName.Select(p => p.Id);
            query = query.Where(a => a.Number.Contains(keyword)
                || namedPatientIds.Contains(a.PatientId)
                || db.Patients.Any(p => p.Id == a.PatientId && p.PatientCode == keyword));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Number)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Join(db.Patients.AsNoTracking(), a => a.PatientId, p => p.Id, (a, p) => new { a, p.FullName, p.PatientCode, p.DateOfBirth })
            .Join(db.Departments.AsNoTracking(), x => x.a.DepartmentId, d => d.Id, (x, d) => new { x.a, x.FullName, x.PatientCode, x.DateOfBirth, d.Name })
            .OrderByDescending(x => x.a.CreatedAtUtc)
            .ThenByDescending(x => x.a.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<OutpatientAssessmentRow>(
            [.. rows.Select(x => new OutpatientAssessmentRow(x.a, x.FullName, x.PatientCode, x.DateOfBirth, x.Name))], page, pageSize, total);
    }
}

/// <summary>Số phiếu <c>NDNT-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence của SQL Server.</summary>
internal sealed class OutpatientAssessmentNumberGenerator(ConsentDbContext db) : IOutpatientAssessmentNumberGenerator
{
    public const string SequenceName = "OutpatientAssessmentNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu đồng thuận: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.OutpatientAssessmentNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"NDNT-{year}-{values.Single().ToString(OutpatientAssessment.NumberSequenceFormat, CultureInfo.InvariantCulture)}";
    }
}
