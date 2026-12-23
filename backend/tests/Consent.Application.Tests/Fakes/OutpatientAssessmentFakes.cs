using Consent.Application.OutpatientAssessments;
using Consent.Domain.OutpatientAssessments;
using Consent.Shared;

namespace Consent.Application.Tests.Fakes;

/// <summary>Phiếu nhận định ban đầu ngoại trú trong bộ nhớ (quyết định 137), lọc như kho thật.</summary>
internal sealed class InMemoryOutpatientAssessmentRepository(InMemoryStore store) : IOutpatientAssessmentRepository
{
    public void Add(OutpatientAssessment assessment) => store.OutpatientAssessments.Add(assessment);

    public void Remove(OutpatientAssessment assessment) => store.OutpatientAssessments.Remove(assessment);

    public Task<OutpatientAssessment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.OutpatientAssessments.Find(a => a.Id == id));

    public Task<IReadOnlyList<OutpatientAssessment>> ListByEncountersAsync(
        Guid patientId, IReadOnlyCollection<string> encounterNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OutpatientAssessment>>([.. store.OutpatientAssessments
            .Where(a => a.PatientId == patientId && a.EncounterNo is not null && encounterNumbers.Contains(a.EncounterNo))]);

    public Task<OutpatientAssessment?> FindLatestCompletedAsync(Guid patientId, CancellationToken cancellationToken) =>
        Task.FromResult(store.OutpatientAssessments
            .Where(a => a.PatientId == patientId && a.IsCompleted)
            .OrderByDescending(a => a.CompletedAtUtc)
            .FirstOrDefault());

    public Task<PagedResult<OutpatientAssessmentRow>> SearchAsync(
        OutpatientAssessmentSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        store.LastAssessmentSearch = search;
        var rows = store.OutpatientAssessments
            .Where(a => search.DepartmentIds is null || search.DepartmentIds.Contains(a.DepartmentId))
            .Where(a => search.Status is null || a.Status == search.Status)
            .Where(a => search.FromUtc is null || a.CreatedAtUtc >= search.FromUtc)
            .Where(a => search.ToUtc is null || a.CreatedAtUtc < search.ToUtc)
            .Select(a =>
            {
                var patient = store.Patients.Single(p => p.Id == a.PatientId);
                return new OutpatientAssessmentRow(
                    a, patient.FullName, patient.PatientCode, patient.DateOfBirth, store.Departments.Single(d => d.Id == a.DepartmentId).Name);
            })
            .Where(r => search.Keyword is null
                || r.Assessment.Number.Contains(search.Keyword, StringComparison.OrdinalIgnoreCase)
                || string.Equals(r.PatientCode, search.Keyword, StringComparison.OrdinalIgnoreCase)
                || search.Keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .All(word => r.PatientName.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(r => r.Assessment.CreatedAtUtc)
            .ThenByDescending(r => r.Assessment.Number, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(new PagedResult<OutpatientAssessmentRow>([.. rows.Skip((page - 1) * pageSize).Take(pageSize)], page, pageSize, rows.Count));
    }
}

/// <summary>Số phiếu tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialAssessmentNumbers : IOutpatientAssessmentNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult($"NDNT-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{++_next:000000}");
}
