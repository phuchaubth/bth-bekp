using Consent.Application.Exports;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Emr;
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
        Guid patientId, OutpatientAssessmentKind kind, IReadOnlyCollection<string> encounterNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OutpatientAssessment>>([.. store.OutpatientAssessments
            .Where(a => a.PatientId == patientId && a.Kind == kind && a.EncounterNo is not null && encounterNumbers.Contains(a.EncounterNo))]);

    public Task<OutpatientAssessment?> FindLatestCompletedAsync(Guid patientId, CancellationToken cancellationToken) =>
        Task.FromResult(store.OutpatientAssessments
            .Where(a => a.PatientId == patientId && a.Kind == OutpatientAssessmentKind.Nurse && a.IsCompleted)
            .OrderByDescending(a => a.CompletedAtUtc)
            .FirstOrDefault());

    public Task<PagedResult<OutpatientAssessmentRow>> SearchAsync(
        OutpatientAssessmentSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        store.LastAssessmentSearch = search;
        var rows = store.OutpatientAssessments
            .Where(a => search.DepartmentIds is null || search.DepartmentIds.Contains(a.DepartmentId))
            .Where(a => search.Status is null || a.Status == search.Status)
            .Where(a => search.Kind is null || a.Kind == search.Kind)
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

    public Task<IReadOnlyList<Consent.Application.Reports.OutpatientTimelineRecord>> ListTimelineAsync(
        OutpatientAssessmentSearch search, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Consent.Application.Reports.OutpatientTimelineRecord>>([.. store.OutpatientAssessments
            .Where(a => search.DepartmentIds is null || search.DepartmentIds.Contains(a.DepartmentId))
            .Where(a => a.Kind == search.Kind && a.CreatedAtUtc >= search.FromUtc && a.CreatedAtUtc < search.ToUtc)
            .Select(a => new Consent.Application.Reports.OutpatientTimelineRecord(
                a.Id, a.Number, a.EncounterReceivedAt, a.CreatedAtUtc, null, a.CompletedAtUtc))]);

    public Task<IReadOnlyList<PdfExportRecord>> ListForExportAsync(PdfExportSearch search, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PdfExportRecord>>([.. Completed(search.ScopeAll ? null : search.ScopeDepartmentIds)
            .Where(a => a.CompletedAtUtc >= search.FromUtc && a.CompletedAtUtc < search.ToUtc)
            .Where(a => search.DepartmentId is null || a.DepartmentId == search.DepartmentId)
            .Where(a => search.Exported is null || (a.LastExportedAtUtc >= a.CompletedAtUtc) == search.Exported)
            .Where(a => search.NotOnHis is not { } target || !store.EmrSubmissions.Exists(s =>
                s.FormId == a.Id && s.Target == target && s.SignedAtUtc == a.CompletedAtUtc && s.Status == EmrSubmissionStatus.Sent))
            .Take(search.Limit)
            .Select(Record)]);

    public Task<PdfExportRecord?> GetForExportAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Completed(null).Where(a => a.Id == id).Select(Record).FirstOrDefault());

    public Task<IReadOnlyList<PdfPatientCodeCandidate>> ListPatientCodeCandidatesAsync(
        IReadOnlyCollection<Guid> ids, IReadOnlyList<Guid>? departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PdfPatientCodeCandidate>>([.. Completed(departmentIds)
            .Where(a => ids.Contains(a.Id) && a.EncounterNo is not null && a.EncounterReceivedAt is not null)
            .Where(a => store.Patients.Single(p => p.Id == a.PatientId).PatientCode is null)
            .Select(a => new PdfPatientCodeCandidate(a.Id, a.PatientId))]);

    private IEnumerable<OutpatientAssessment> Completed(IReadOnlyList<Guid>? departmentIds) => store.OutpatientAssessments
        .Where(a => a.IsCompleted && (departmentIds is null || departmentIds.Contains(a.DepartmentId)))
        .OrderBy(a => a.CompletedAtUtc)
        .ThenBy(a => a.Number, StringComparer.Ordinal);

    private PdfExportRecord Record(OutpatientAssessment a)
    {
        var patient = store.Patients.Single(p => p.Id == a.PatientId);
        var department = store.Departments.Single(d => d.Id == a.DepartmentId);
        return new PdfExportRecord(
            a.Id, a.Number, patient.FullName, patient.PatientCode, OutpatientAssessmentDefinitions.CodeOf(a.Kind), string.Empty, department.Code, department.Name,
            a.CompletedAtUtc!.Value, a.EncounterNo, null, a.LastExportedAtUtc, a.ExportCount, a.LastExportedPath,
            store.Users.FirstOrDefault(u => u.Id == a.LastExportedByUserId)?.FullName);
    }
}

/// <summary>Số phiếu tăng dần như sequence của SQL Server.</summary>
internal sealed class SequentialAssessmentNumbers : IOutpatientAssessmentNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(OutpatientAssessmentKind kind, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult($"{(kind == OutpatientAssessmentKind.Doctor ? "NDBS" : "NDNT")}-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{++_next:000000}");
}
