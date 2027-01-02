using Consent.Application.OutpatientAssessments;
using System.Runtime.CompilerServices;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Exports;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Emr;
using Consent.Domain.Exports;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Patients;
using Consent.Persistence.Configurations;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>
/// Phiếu đã hoàn tất để xuất PDF ra thư mục theo quy tắc đặt tên (quyết định 113), kèm trạng thái đã xuất ra thư mục (quyết định
/// 114).
/// </summary>
internal sealed class PdfExportRepository(ConsentDbContext db) : IPdfExportRepository
{
    public async Task<IReadOnlyList<PdfExportRecord>> ListAsync(PdfExportSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var scope = new ConsentFormSearch(
            ConsentFormStatus.Completed, search.TemplateId, null, search.DepartmentId, null, null, null, 1, 1,
            search.ScopeAll, search.ScopeDepartmentIds, search.ScopeUserId);
        var fromUtc = search.FromUtc;
        var toUtc = search.ToUtc;
        var forms = ConsentFormFilters.Apply(db, scope).Where(f => f.CompletedAtUtc >= fromUtc && f.CompletedAtUtc < toUtc);
        forms = search.Exported switch
        {
            true => forms.Where(f => db.ConsentFormPdfExports.Any(x => x.FormId == f.Id)),
            false => forms.Where(f => !db.ConsentFormPdfExports.Any(x => x.FormId == f.Id)),
            null => forms,
        };
        if (search.NotOnHis is { } target)
        {
            forms = forms.Where(f => !db.EmrSubmissions.Any(s => s.FormId == f.Id && s.Target == target && s.FormKind == EmrFormKind.ConsentForm
                && s.SignedAtUtc == f.CompletedAtUtc && s.Status == EmrSubmissionStatus.Sent));
        }

        return await Records(forms).Take(search.Limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<PdfExportRecord?> GetAsync(Guid formId, CancellationToken cancellationToken) =>
        Records(db.ConsentForms.AsNoTracking().Where(f => f.Id == formId && f.CompletedAtUtc != null))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ConsentFormPdfExport?> GetExportAsync(Guid formId, CancellationToken cancellationToken) =>
        db.ConsentFormPdfExports.FirstOrDefaultAsync(x => x.FormId == formId, cancellationToken);

    public async Task<IReadOnlyList<PdfPatientCodeCandidate>> ListPatientCodeCandidatesAsync(
        IReadOnlyCollection<Guid> formIds,
        bool scopeAll,
        IReadOnlyList<Guid> scopeDepartmentIds,
        Guid? scopeUserId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        var scope = new ConsentFormSearch(
            ConsentFormStatus.Completed, null, null, null, null, null, null, 1, 1, scopeAll, scopeDepartmentIds, scopeUserId);
        var ids = formIds.ToList();
        return await (
                from f in ConsentFormFilters.Apply(db, scope)
                join p in db.Patients on f.PatientId equals p.Id
                where ids.Contains(f.Id) && f.EncounterNo != null && f.EncounterReceivedAt != null && p.PatientCode == null
                orderby f.CompletedAtUtc, f.FormNo
                select new PdfPatientCodeCandidate(f.Id, f.PatientId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(ConsentFormPdfExport export) => db.ConsentFormPdfExports.Add(export);

    /// <summary>
    /// Phiếu kèm người bệnh, mẫu, khoa, lần xuất ra thư mục gần nhất (nếu có) và người xuất; theo thứ tự hoàn tất (sắp xếp trước
    /// khi dựng bản ghi để EF dịch được sang SQL).
    /// </summary>
    private IQueryable<PdfExportRecord> Records(IQueryable<ConsentForm> forms) =>
        from f in forms
        join p in db.Patients on f.PatientId equals p.Id
        join t in db.ConsentTemplates on f.TemplateId equals t.Id
        join d in db.Departments on f.DepartmentId equals d.Id
        join x in db.ConsentFormPdfExports on f.Id equals x.FormId into exports
        from x in exports.DefaultIfEmpty()
        join u in db.Users on x.LastExportedByUserId equals u.Id into exporters
        from u in exporters.DefaultIfEmpty()
        orderby f.CompletedAtUtc, f.FormNo
        select new PdfExportRecord(
            f.Id,
            f.FormNo,
            p.FullName,
            p.PatientCode,
            t.Code,
            t.Name,
            d.Code,
            d.Name,
            f.CompletedAtUtc!.Value,
            f.EncounterNo,
            f.SignedPdfKey != null ? f.SignedPdfSha256 : null,
            x != null ? x.LastExportedAtUtc : null,
            x != null ? x.ExportCount : 0,
            x != null ? x.LastPath : null,
            u != null ? u.FullName : null);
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

    public Task<bool> HasEverBeenPublishedAsync(
        string code, IReadOnlyList<Guid>? departmentIds, CancellationToken cancellationToken)
    {
        var templates = db.ConsentTemplates.AsNoTracking()
            .Where(t => t.Code == code && t.Versions.Any(v => v.Status != TemplateVersionStatus.Draft));
        if (departmentIds is not null)
        {
            templates = templates.Where(t => t.DepartmentId == null || departmentIds.Contains(t.DepartmentId.Value));
        }

        return templates.AnyAsync(cancellationToken);
    }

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

    public async Task<IReadOnlyList<LinkedEncounter>> ListLinkedEncountersAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var forms = await db.ConsentForms.AsNoTracking()
            .Where(f => f.PatientId == patientId
                        && f.Status == ConsentFormStatus.Completed
                        && f.EncounterNo != null
                        && f.EncounterReceivedAt != null)
            .Select(f => new LinkedEncounter(f.EncounterNo!, f.EncounterReceivedAt!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var assessments = await db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.PatientId == patientId
                        && a.Status == OutpatientAssessmentStatus.Completed
                        && a.EncounterNo != null
                        && a.EncounterReceivedAt != null)
            .Select(a => new LinkedEncounter(a.EncounterNo!, a.EncounterReceivedAt!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. forms, .. assessments];
    }

    public async Task<IReadOnlyList<RegistrationFormRecord>> ListByTemplateAsync(
        Guid patientId, Guid templateId, CancellationToken cancellationToken) =>
        await db.ConsentForms.AsNoTracking()
            .Where(f => f.PatientId == patientId && f.TemplateId == templateId
                && f.Status != ConsentFormStatus.Cancelled && f.Status != ConsentFormStatus.Revoked)
            .OrderBy(f => f.CreatedAtUtc)
            .Select(f => new RegistrationFormRecord(
                f.Id,
                f.FormNo,
                f.Status,
                f.Signatures.Any(s => s.Role == ConsentSignerRole.Patient || s.Role == ConsentSignerRole.Representative),
                f.EncounterNo,
                f.DepartmentId,
                f.CreatedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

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
                r.Form.UpdatedAtUtc,
                r.Form.Status == ConsentFormStatus.PendingSignature
                    && r.Form.Signatures.Any(s => s.Role == ConsentSignerRole.Patient || s.Role == ConsentSignerRole.Representative)))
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
    /// Tìm theo họ tên (quyết định 116): mỗi chữ của từ khóa phải có trong họ tên, không cần liền nhau, thứ tự nào cũng được
    /// ("pham dung", "Dung Phạm" đều khớp "Phạm Thị Dung"); xét tối đa <see cref="MaxNameWords"/> chữ đầu.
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

        if (query.Stage is { } stage)
        {
            // Quyết định 117: phiếu đang chờ ký, người bệnh chưa ký hoặc đã ký xong (chờ bệnh viện ký xác nhận).
            var patientSigned = stage == ConsentSigningStage.AwaitingHospital;
            forms = forms.Where(f => f.Status == ConsentFormStatus.PendingSignature
                && f.Signatures.Any(s => s.Role == ConsentSignerRole.Patient || s.Role == ConsentSignerRole.Representative) == patientSigned);
        }

        if (query.TemplateId is { } templateId)
        {
            forms = forms.Where(f => f.TemplateId == templateId);
        }

        if (query.Inpatient is { } inpatient)
        {
            // Quyết định 202: giấy cam kết nhập viện có danh sách riêng, nhận ra bằng mã mẫu. Viết thành hai điều kiện để SQL Server dùng
            // được chỉ mục theo mẫu: câu hỏi hiện menu Nội trú chạy mỗi lần mở trang, không được đọc hết phiếu của khoa.
            var inpatientTemplateIds = db.ConsentTemplates.AsNoTracking()
                .Where(t => t.Code == DefaultConsentTemplates.InpatientAdmissionCode)
                .Select(t => t.Id);
            forms = inpatient
                ? forms.Where(f => inpatientTemplateIds.Contains(f.TemplateId))
                : forms.Where(f => !inpatientTemplateIds.Contains(f.TemplateId));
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
            var byName = db.Patients.AsNoTracking();
            foreach (var word in NameWords(keyword))
            {
                byName = byName.Where(p => p.FullName.Contains(word));
            }

            var namedPatientIds = byName.Select(p => p.Id);
            forms = forms.Where(f => f.FormNo.Contains(keyword)
                || namedPatientIds.Contains(f.PatientId)
                || db.Patients.Any(p => p.Id == f.PatientId
                    && (p.PatientCode == keyword
                        || (citizenIdHash != null && EF.Property<string?>(p, PatientConfiguration.CitizenIdHash) == citizenIdHash))));
        }

        return forms;
    }

    /// <summary>Số chữ tối đa của từ khóa được xét khi tìm theo họ tên (họ tên người Việt hiếm khi quá 6 chữ).</summary>
    internal const int MaxNameWords = 6;

    /// <summary>Các chữ của từ khóa (tách theo khoảng trắng, bỏ chữ trùng), tối đa <see cref="MaxNameWords"/> chữ.</summary>
    internal static IReadOnlyList<string> NameWords(string keyword) =>
        keyword.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxNameWords)
            .ToList();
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
