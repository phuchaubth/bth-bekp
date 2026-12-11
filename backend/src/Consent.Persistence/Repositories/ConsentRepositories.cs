using System.Runtime.CompilerServices;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Emr;
using Consent.Application.Exports;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Exports;
using Consent.Domain.Patients;
using Consent.Persistence.Configurations;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class TemplateEmrMappingRepository(ConsentDbContext db) : ITemplateEmrMappingRepository
{
    public async Task<IReadOnlyList<TemplateEmrMapping>> ListAsync(CancellationToken cancellationToken) =>
        await db.TemplateEmrMappings.ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<TemplateEmrMapping?> GetByTemplateAsync(Guid templateId, CancellationToken cancellationToken) =>
        db.TemplateEmrMappings.FirstOrDefaultAsync(m => m.TemplateId == templateId, cancellationToken);

    public void Add(TemplateEmrMapping mapping) => db.TemplateEmrMappings.Add(mapping);

    public void Remove(TemplateEmrMapping mapping) => db.TemplateEmrMappings.Remove(mapping);
}

internal sealed class EmrSubmissionRepository(ConsentDbContext db) : IEmrSubmissionRepository
{
    public Task<EmrSubmission?> GetByFormAsync(Guid formId, CancellationToken cancellationToken) =>
        db.EmrSubmissions.FirstOrDefaultAsync(s => s.FormId == formId, cancellationToken);

    public async Task<IReadOnlyList<EmrQueueRecord>> ListQueueAsync(EmrQueueSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var scope = new ConsentFormSearch(
            ConsentFormStatus.Completed, null, null, null, null, null, null, 1, 1,
            search.ScopeAll, search.ScopeDepartmentIds, search.ScopeUserId);
        var fromUtc = search.FromUtc;
        var toUtc = search.ToUtc;
        var rows =
            from f in ConsentFormFilters.Apply(db, scope)
            where f.CompletedAtUtc >= fromUtc && f.CompletedAtUtc < toUtc
            join p in db.Patients on f.PatientId equals p.Id
            join t in db.ConsentTemplates on f.TemplateId equals t.Id
            join d in db.Departments on f.DepartmentId equals d.Id
            join m in db.TemplateEmrMappings on f.TemplateId equals m.TemplateId into mappings
            from m in mappings.DefaultIfEmpty()
            join s in db.EmrSubmissions on f.Id equals s.FormId into submissions
            from s in submissions.DefaultIfEmpty()
            join u in db.Users on s.SentByUserId equals (Guid?)u.Id into senders
            from u in senders.DefaultIfEmpty()
            orderby f.CompletedAtUtc, f.FormNo
            select new EmrQueueRecord(
                f.Id,
                f.FormNo,
                p.FullName,
                p.PatientCode,
                t.Code,
                t.Name,
                d.Name,
                f.CompletedAtUtc!.Value,
                f.EncounterNo,
                f.SignedPdfKey != null,
                m != null ? m.DocumentTypeName : null,
                m != null ? m.FolderName : null,
                s != null ? (EmrSubmissionStatus?)s.Status : null,
                s != null ? (DateTimeOffset?)s.StartedAtUtc : null,
                s != null ? s.SentAtUtc : null,
                u != null ? u.FullName : null,
                s != null ? s.Error : null);
        return await rows.AsNoTracking().Take(search.Limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(EmrSubmission submission) => db.EmrSubmissions.Add(submission);

    public void Forget(EmrSubmission submission) => db.Entry(submission).State = EntityState.Detached;
}

internal sealed class ConsentTemplateRepository(ConsentDbContext db) : IConsentTemplateRepository
{
    public async Task<IReadOnlyList<ConsentTemplate>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await db.ConsentTemplates.Include(t => t.Versions)
            .Where(t => includeInactive || t.IsActive)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<ConsentTemplate?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.ConsentTemplates.Include(t => t.Versions).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken) =>
        db.ConsentTemplates.AnyAsync(t => t.Code == code, cancellationToken);

    public Task<ConsentTemplateVersion?> GetVersionAsync(Guid versionId, CancellationToken cancellationToken) =>
        db.Set<ConsentTemplateVersion>().FirstOrDefaultAsync(v => v.Id == versionId, cancellationToken);

    public void Add(ConsentTemplate template) => db.ConsentTemplates.Add(template);
}

internal sealed class RemoteSigningLinkRepository(ConsentDbContext db) : IRemoteSigningLinkRepository
{
    public Task<RemoteSigningLink?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.RemoteSigningLinks.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<RemoteSigningLink?> FindByCodeHashAsync(string codeHash, CancellationToken cancellationToken) =>
        db.RemoteSigningLinks.FirstOrDefaultAsync(l => l.CodeHash == codeHash, cancellationToken);

    public void Add(RemoteSigningLink link) => db.RemoteSigningLinks.Add(link);
}

internal sealed class ConsentFormRepository(ConsentDbContext db, IBlindIndexer blindIndexer) : IConsentFormRepository
{
    public Task<ConsentForm?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.ConsentForms.Include(f => f.Signatures).FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ConsentForm>> ListByBundleAsync(Guid bundleId, CancellationToken cancellationToken) =>
        await db.ConsentForms.Include(f => f.Signatures)
            .Where(f => f.BundleId == bundleId)
            .OrderBy(f => f.FormNo)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<EncounterFormRecord>> ListByEncountersAsync(
        Guid patientId, IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken)
    {
        if (encounterNos.Count == 0)
        {
            return [];
        }

        return await (
                from f in db.ConsentForms.AsNoTracking()
                join t in db.ConsentTemplates.AsNoTracking() on f.TemplateId equals t.Id
                where f.PatientId == patientId && f.EncounterNo != null && encounterNos.Contains(f.EncounterNo)
                orderby f.FormNo
                select new EncounterFormRecord(f.EncounterNo!, f.Id, f.FormNo, t.Name, f.Status))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ConsentForm?> FindLatestCompletedAsync(
        Guid patientId, Guid templateId, Guid departmentId, DateTimeOffset completedSinceUtc, CancellationToken cancellationToken) =>
        db.ConsentForms.AsNoTracking()
            .Where(f => f.PatientId == patientId && f.TemplateId == templateId && f.DepartmentId == departmentId
                && f.Status == ConsentFormStatus.Completed && f.CompletedAtUtc >= completedSinceUtc)
            .OrderByDescending(f => f.CompletedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ConsentFormRef?> FindReplacementAsync(Guid formId, CancellationToken cancellationToken) =>
        db.ConsentForms.AsNoTracking()
            .Where(f => f.ReplacesFormId == formId)
            .Select(f => new ConsentFormRef(f.Id, f.FormNo))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<ConsentFormListItemDto>> SearchAsync(ConsentFormSearch query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows =
            from f in ConsentFormFilters.Apply(db, query, blindIndexer)
            join p in db.Patients on f.PatientId equals p.Id
            join t in db.ConsentTemplates on f.TemplateId equals t.Id
            join v in db.Set<ConsentTemplateVersion>() on f.TemplateVersionId equals v.Id
            join d in db.Departments on f.DepartmentId equals d.Id
            join u in db.Users on f.CreatedByUserId equals u.Id
            select new { Form = f, Patient = p, Template = t, Version = v, Department = d, Creator = u };

        var total = await rows.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await rows
            .OrderByDescending(r => r.Form.CreatedAtUtc)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(r => new ConsentFormListItemDto(
                r.Form.Id,
                r.Form.FormNo,
                r.Form.Status,
                r.Template.Id,
                r.Template.Code,
                r.Template.Name,
                r.Version.VersionNo,
                r.Patient.Id,
                r.Patient.FullName,
                r.Patient.PatientCode,
                r.Department.Id,
                r.Department.Name,
                r.Creator.FullName,
                r.Form.CreatedAtUtc,
                r.Form.UpdatedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<ConsentFormListItemDto>(items, query.Page, query.PageSize, total);
    }

    public Task<int> CountAsync(ConsentFormSearch query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ConsentFormFilters.Apply(db, query, blindIndexer).CountAsync(cancellationToken);
    }

    public async IAsyncEnumerable<ConsentFormExportRecord> StreamForExportAsync(
        ConsentFormSearch query, bool includeData, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows =
            from f in ConsentFormFilters.Apply(db, query, blindIndexer)
            join p in db.Patients on f.PatientId equals p.Id
            join t in db.ConsentTemplates on f.TemplateId equals t.Id
            join v in db.Set<ConsentTemplateVersion>() on f.TemplateVersionId equals v.Id
            join d in db.Departments on f.DepartmentId equals d.Id
            join u in db.Users on f.CreatedByUserId equals u.Id
            join r in db.Set<LegalRepresentative>() on f.RepresentativeId equals (Guid?)r.Id into representatives
            from r in representatives.DefaultIfEmpty()
            orderby f.CreatedAtUtc, f.FormNo
            select new ConsentFormExportRecord
            {
                Id = f.Id,
                FormNo = f.FormNo,
                Status = f.Status,
                TemplateCode = t.Code,
                TemplateName = t.Name,
                TemplateVersionId = v.Id,
                TemplateVersionNo = v.VersionNo,
                DepartmentName = d.Name,
                CreatedByName = u.FullName,
                CreatedAtUtc = f.CreatedAtUtc,
                SubmittedAtUtc = f.SubmittedAtUtc,
                CompletedAtUtc = f.CompletedAtUtc,
                CancelledAtUtc = f.CancelledAtUtc,
                CancelReason = f.CancelReason,
                RevokedAtUtc = f.RevokedAtUtc,
                RevokeReason = f.RevokeReason,
                Decision = f.Decision,
                SignerKind = f.SignerKind,
                PatientId = p.Id,
                PatientName = p.FullName,
                PatientCode = p.PatientCode,
                PatientDateOfBirth = p.DateOfBirth,
                PatientGender = p.Gender,
                PatientCitizenId = p.CitizenId,
                PatientPhoneNumber = p.PhoneNumber,
                PatientAddress = p.CurrentAddress ?? p.PermanentAddress,
                RepresentativeId = r == null ? null : r.Id,
                RepresentativeName = r == null ? null : r.FullName,
                RepresentativeRelationship = r == null ? null : r.Relationship,
                RepresentativeCitizenId = r == null ? null : r.CitizenId,
                RepresentativePhoneNumber = r == null ? null : r.PhoneNumber,
                SnapshotJson = f.SnapshotJson,
                PatientSignedAtUtc = f.Signatures.Where(s => (s.Role == ConsentSignerRole.Patient || s.Role == ConsentSignerRole.Representative))
                    .Select(s => (DateTimeOffset?)s.SignedAtUtc).FirstOrDefault(),
                HospitalSignerName = f.Signatures.Where(s => s.Role == ConsentSignerRole.Hospital)
                    .Select(s => s.SignerName).FirstOrDefault(),
                HospitalSignerTitle = f.Signatures.Where(s => s.Role == ConsentSignerRole.Hospital)
                    .Select(s => s.SignerTitle).FirstOrDefault(),
                ReplacesFormNo = db.ConsentForms.Where(o => o.Id == f.ReplacesFormId).Select(o => o.FormNo).FirstOrDefault(),
                SignedPdfSha256 = f.SignedPdfSha256,
                DataJson = includeData ? f.DataJson : null,
            };

        var page = rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).AsAsyncEnumerable();
        await foreach (var record in page.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return record;
        }
    }

    public void Add(ConsentForm form) => db.ConsentForms.Add(form);
}

/// <summary>Phạm vi khoa và bộ lọc phiếu dùng chung cho tìm kiếm, xuất dữ liệu và thống kê (không gồm phân trang).</summary>
internal static class ConsentFormFilters
{
    /// <summary>Họ tên dùng collation không phân biệt dấu (tìm "pham thi dung" khớp "Phạm Thị Dung").</summary>
    /// <remarks>
    /// Từ khóa là số CCCD (12 chữ số) và có <paramref name="blindIndexer"/>: khớp cả người bệnh có số CCCD đó (qua chỉ mục mù,
    /// như tìm người bệnh) — nhân viên quét mã QR trên CCCD ở danh sách phiếu để ra phiếu của người bệnh (quyết định 110).
    /// </remarks>
    public static IQueryable<ConsentForm> Apply(ConsentDbContext db, ConsentFormSearch query, IBlindIndexer? blindIndexer = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        var forms = db.ConsentForms.AsNoTracking();
        if (!query.ScopeAll)
        {
            var departmentIds = query.ScopeDepartmentIds;
            forms = forms.Where(f => departmentIds.Contains(f.DepartmentId) || f.CreatedByUserId == query.ScopeUserId);
        }

        if (query.Status is { } status)
        {
            forms = forms.Where(f => f.Status == status);
        }

        if (query.TemplateId is { } templateId)
        {
            forms = forms.Where(f => f.TemplateId == templateId);
        }

        if (query.PatientId is { } patientId)
        {
            forms = forms.Where(f => f.PatientId == patientId);
        }

        if (query.DepartmentId is { } departmentId)
        {
            forms = forms.Where(f => f.DepartmentId == departmentId);
        }

        if (query.FromUtc is { } fromUtc)
        {
            forms = forms.Where(f => f.CreatedAtUtc >= fromUtc);
        }

        if (query.ToUtc is { } toUtc)
        {
            forms = forms.Where(f => f.CreatedAtUtc < toUtc);
        }

        if (query.Keyword is { } keyword)
        {
            var citizenIdHash = blindIndexer is not null && CitizenIdNumber.HasValidFormat(keyword) ? blindIndexer.Compute(keyword) : null;
            forms = forms.Where(f => f.FormNo.Contains(keyword)
                || db.Patients.Any(p => p.Id == f.PatientId
                    && (p.FullName.Contains(keyword)
                        || p.PatientCode == keyword
                        || (citizenIdHash != null && EF.Property<string?>(p, PatientConfiguration.CitizenIdHash) == citizenIdHash))));
        }

        return forms;
    }
}

internal sealed class ExportJobRepository(ConsentDbContext db) : IExportJobRepository
{
    public void Add(ExportJob job) => db.ExportJobs.Add(job);

    public async Task<PagedResult<ExportJobRecord>> SearchAsync(ExportJobSearch query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var jobs = db.ExportJobs.AsNoTracking();
        if (query.RequestedByUserId is { } userId)
        {
            jobs = jobs.Where(j => j.RequestedByUserId == userId);
        }

        var total = await jobs.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await (
                from j in jobs
                join u in db.Users on j.RequestedByUserId equals u.Id
                orderby j.RequestedAtUtc descending, j.Id descending
                select new ExportJobRecord(
                    j.Id, j.RequestedAtUtc, j.RequestedByUserId, u.FullName, j.Format, j.FiltersJson, j.Columns, j.IncludesContent,
                    j.IncludesSensitiveData, j.RowCount, j.FileName, j.FileSizeBytes, j.FileSha256, j.DurationMs))
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<ExportJobRecord>(items, query.Page, query.PageSize, total);
    }
}

/// <summary>Số phiếu <c>PDT-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence của SQL Server (không trùng kể cả khi lập đồng thời).</summary>
internal sealed class ConsentFormNumberGenerator(ConsentDbContext db) : IConsentFormNumberGenerator
{
    public const string SequenceName = "ConsentFormNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Không ghép thêm toán tử LINQ (như SingleAsync): EF sẽ bọc câu lệnh thành truy vấn con, nơi SQL Server
        // không cho phép NEXT VALUE FOR.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.ConsentFormNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var next = values.Single();
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"PDT-{year}-{next:000000}";
    }
}
