using System.Globalization;
using Consent.Application.ConsentForms;
using Consent.Application.Exports;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Reports;
using Consent.Domain.Emr;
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
        Guid patientId, OutpatientAssessmentKind kind, IReadOnlyCollection<string> encounterNumbers, CancellationToken cancellationToken)
    {
        if (encounterNumbers.Count == 0)
        {
            return [];
        }

        return await db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.Kind == kind && a.EncounterNo != null && encounterNumbers.Contains(a.EncounterNo))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<OutpatientAssessment?> FindLatestCompletedAsync(Guid patientId, CancellationToken cancellationToken) =>
        db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.Kind == OutpatientAssessmentKind.Nurse && a.Status == OutpatientAssessmentStatus.Completed)
            .OrderByDescending(a => a.CompletedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<OutpatientAssessmentRow>> SearchAsync(
        OutpatientAssessmentSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = Filter(search);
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

    public async Task<IReadOnlyList<OutpatientTimelineRecord>> ListTimelineAsync(OutpatientAssessmentSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        return await Filter(search)
            .Select(a => new OutpatientTimelineRecord(a.Id, a.Number, a.EncounterReceivedAt, a.CreatedAtUtc, null, a.CompletedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private IQueryable<OutpatientAssessment> Filter(OutpatientAssessmentSearch search)
    {
        var query = db.OutpatientAssessments.AsNoTracking();
        if (search.DepartmentIds is { } departmentIds)
        {
            query = query.Where(a => departmentIds.Contains(a.DepartmentId));
        }

        if (search.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        if (search.Kind is { } kind)
        {
            query = query.Where(a => a.Kind == kind);
        }

        if (search.FromUtc is { } fromUtc)
        {
            query = query.Where(a => a.CreatedAtUtc >= fromUtc);
        }

        if (search.ToUtc is { } toUtc)
        {
            query = query.Where(a => a.CreatedAtUtc < toUtc);
        }

        return query;
    }

    public async Task<IReadOnlyList<PdfExportRecord>> ListForExportAsync(PdfExportSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var fromUtc = search.FromUtc;
        var toUtc = search.ToUtc;
        var query = Completed(search.ScopeAll ? null : search.ScopeDepartmentIds)
            .Where(a => a.CompletedAtUtc >= fromUtc && a.CompletedAtUtc < toUtc);
        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(a => a.DepartmentId == departmentId);
        }

        // Ký lại sau lần xuất gần nhất: file đã xuất là bản cũ, tính là chưa xuất.
        query = search.Exported switch
        {
            true => query.Where(a => a.LastExportedAtUtc != null && a.LastExportedAtUtc >= a.CompletedAtUtc),
            false => query.Where(a => a.LastExportedAtUtc == null || a.LastExportedAtUtc < a.CompletedAtUtc),
            null => query,
        };
        if (search.NotOnHis is { } target)
        {
            query = query.Where(a => !db.EmrSubmissions.Any(s => s.FormId == a.Id && s.Target == target && s.FormKind == EmrFormKind.Assessment
                && s.SignedAtUtc == a.CompletedAtUtc && s.Status == EmrSubmissionStatus.Sent));
        }

        return await ExportRecords(query).Take(search.Limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<PdfExportRecord?> GetForExportAsync(Guid id, CancellationToken cancellationToken) =>
        ExportRecords(Completed(null).Where(a => a.Id == id)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PdfPatientCodeCandidate>> ListPatientCodeCandidatesAsync(
        IReadOnlyCollection<Guid> ids, IReadOnlyList<Guid>? departmentIds, CancellationToken cancellationToken)
    {
        var wanted = ids.ToList();
        return await (
                from a in Completed(departmentIds)
                join p in db.Patients on a.PatientId equals p.Id
                where wanted.Contains(a.Id) && a.EncounterNo != null && a.EncounterReceivedAt != null && p.PatientCode == null
                orderby a.CompletedAtUtc, a.Number
                select new PdfPatientCodeCandidate(a.Id, a.PatientId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private IQueryable<OutpatientAssessment> Completed(IReadOnlyList<Guid>? departmentIds)
    {
        var query = db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.Status == OutpatientAssessmentStatus.Completed && a.CompletedAtUtc != null);
        return departmentIds is null ? query : query.Where(a => departmentIds.Contains(a.DepartmentId));
    }

    /// <summary>Chỉ đọc các cột cần cho danh sách xuất (không giải mã nội dung phiếu, chữ ký); theo thứ tự hoàn tất.</summary>
    private IQueryable<PdfExportRecord> ExportRecords(IQueryable<OutpatientAssessment> query) =>
        from a in query
        join p in db.Patients on a.PatientId equals p.Id
        join d in db.Departments on a.DepartmentId equals d.Id
        join u in db.Users on a.LastExportedByUserId equals (Guid?)u.Id into exporters
        from u in exporters.DefaultIfEmpty()
        orderby a.CompletedAtUtc, a.Number
        select new PdfExportRecord(
            a.Id,
            a.Number,
            p.FullName,
            p.PatientCode,
            a.Kind == OutpatientAssessmentKind.Doctor ? OutpatientAssessmentDefinitions.DoctorCode : OutpatientAssessmentDefinitions.Code,
            string.Empty,
            d.Code,
            d.Name,
            a.CompletedAtUtc!.Value,
            a.EncounterNo,
            null,
            a.LastExportedAtUtc,
            a.ExportCount,
            a.LastExportedPath,
            u != null ? u.FullName : null);
}

/// <summary>Số phiếu <c>NDNT-{năm}-{số thứ tự}</c> (bác sĩ: <c>NDBS-…</c>), số thứ tự lấy chung từ một sequence của SQL Server.</summary>
internal sealed class OutpatientAssessmentNumberGenerator(ConsentDbContext db) : IOutpatientAssessmentNumberGenerator
{
    public const string SequenceName = "OutpatientAssessmentNumbers";

    public async Task<string> NextAsync(OutpatientAssessmentKind kind, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu đồng thuận: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.OutpatientAssessmentNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"{(kind == OutpatientAssessmentKind.Doctor ? "NDBS" : "NDNT")}-{year}-{values.Single().ToString(OutpatientAssessment.NumberSequenceFormat, CultureInfo.InvariantCulture)}";
    }
}
