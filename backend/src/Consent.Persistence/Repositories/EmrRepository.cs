using Consent.Application.ConsentForms;
using Consent.Application.Emr;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Consent.Domain.OutpatientAssessments;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class EmrRepository(ConsentDbContext db) : IEmrRepository
{
    private const int HoursPerDay = 24;

    public async Task<IReadOnlyList<EmrFilingPlace>> ListPlacesAsync(EmrTarget target, CancellationToken cancellationToken) =>
        await db.EmrFilingPlaces.AsNoTracking().Where(p => p.Target == target).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<EmrFilingPlace?> GetPlaceAsync(
        EmrTarget target, EmrFormKind formKind, string templateCode, CancellationToken cancellationToken) =>
        db.EmrFilingPlaces.FirstOrDefaultAsync(
            p => p.Target == target && p.FormKind == formKind && p.TemplateCode == templateCode, cancellationToken);

    public void Add(EmrFilingPlace place) => db.EmrFilingPlaces.Add(place);

    public void Remove(EmrFilingPlace place) => db.EmrFilingPlaces.Remove(place);

    public Task<HisAccountLink?> GetLinkAsync(EmrTarget target, Guid userId, CancellationToken cancellationToken) =>
        db.HisAccountLinks.FirstOrDefaultAsync(l => l.Target == target && l.UserId == userId, cancellationToken);

    public void Add(HisAccountLink link) => db.HisAccountLinks.Add(link);

    public void Remove(HisAccountLink link) => db.HisAccountLinks.Remove(link);

    public Task<EmrSubmission?> GetSubmissionAsync(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken) =>
        db.EmrSubmissions.FirstOrDefaultAsync(
            s => s.FormId == formId && s.Target == target && s.FormKind == formKind && s.SignedAtUtc == signedAtUtc, cancellationToken);

    public Task<EmrSubmission?> GetSubmissionAsync(Guid id, CancellationToken cancellationToken, bool forChange = false) =>
        (forChange ? db.EmrSubmissions : db.EmrSubmissions.AsNoTracking()).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EmrSubmission>> ListSubmissionsAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        formIds.Count == 0
            ? []
            : await db.EmrSubmissions.AsNoTracking()
                .Where(s => s.Target == target && s.FormKind == formKind && formIds.Contains(s.FormId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    public void Add(EmrSubmission submission) => db.EmrSubmissions.Add(submission);

    public Task<bool> IsSignedVersionAsync(
        EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken) =>
        formKind == EmrFormKind.Assessment
            ? db.OutpatientAssessments.AnyAsync(
                a => a.Id == formId && a.Status == OutpatientAssessmentStatus.Completed && a.CompletedAtUtc == signedAtUtc, cancellationToken)
            : db.ConsentForms.AnyAsync(
                f => f.Id == formId && f.Status == ConsentFormStatus.Completed && f.CompletedAtUtc == signedAtUtc, cancellationToken);

    public async Task<IReadOnlyList<string>> ListOwnAttachmentIdsAsync(
        EmrTarget target, string encounterNo, string documentTypeId, bool inpatient, CancellationToken cancellationToken) =>
        await db.EmrSubmissions
            .Where(s => s.EncounterNo == encounterNo && s.Target == target && s.DocumentTypeId == documentTypeId && s.RemovedAtUtc == null
                && (s.FolderInpatient ?? false) == inpatient)
            .Select(s => s.AttachmentId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<EmrDueForm>> ListDueAsync(
        EmrAutoSearch search, DateTimeOffset signedUntilUtc, DateTimeOffset nowUtc, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var target = search.Target;
        var staleBefore = nowUtc - EmrSubmission.StaleAfter;
        var due = new List<(DateTimeOffset? TriedAtUtc, EmrDueForm Form)>();
        foreach (var kind in search.Templates.Select(t => t.Kind).Distinct())
        {
            var rows = await (
                    from x in SendingThemselves(search, kind)
                    where x.Form.SignedAtUtc <= signedUntilUtc
                        && (x.Submission == null
                            || (x.Submission.Status == EmrSubmissionStatus.Waiting && x.Submission.NextAttemptAtUtc <= nowUtc)
                            || (x.Submission.Status == EmrSubmissionStatus.Sending && x.Submission.StartedAtUtc <= staleBefore))
                    join u in db.Users.Where(u => u.IsActive && u.DeletedAtUtc == null) on x.Form.SignerId equals (Guid?)u.Id
                    join l in db.HisAccountLinks.Where(l => l.Target == target) on x.Form.SignerId equals (Guid?)l.UserId
                    orderby x.Submission == null ? 0 : 1, x.Submission == null ? x.Form.SignedAtUtc : x.Submission.UpdatedAtUtc
                    select new
                    {
                        x.Form.FormId,
                        x.Form.SignedAtUtc,
                        SignerId = u.Id,
                        u.FullName,
                        TriedAtUtc = x.Submission == null ? (DateTimeOffset?)null : x.Submission.UpdatedAtUtc,
                    })
                .Take(take)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            due.AddRange(rows.Select(r => (r.TriedAtUtc, new EmrDueForm(kind, r.FormId, r.SignedAtUtc, r.SignerId, r.FullName))));
        }

        return [.. due.OrderBy(d => d.TriedAtUtc is not null).ThenBy(d => d.TriedAtUtc ?? d.Form.SignedAtUtc).Select(d => d.Form).Take(take)];
    }

    public async Task<int> CountAwaitingLinkAsync(EmrAutoSearch search, Guid signerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var count = 0;
        foreach (var kind in search.Templates.Select(t => t.Kind).Distinct())
        {
            count += await SendingThemselves(search, kind)
                .Where(x => x.Form.SignerId == signerId
                    && (x.Submission == null
                        || x.Submission.Status == EmrSubmissionStatus.Waiting
                        || x.Submission.Status == EmrSubmissionStatus.Sending))
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        return count;
    }

    public async Task<IReadOnlyList<EmrSigner>> ListSignersAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        formIds.Count == 0
            ? []
            : await (
                    from f in Signed(formKind, EmrFormScope.Everything(target))
                    where formIds.Contains(f.FormId)
                    join u in db.Users on f.SignerId equals (Guid?)u.Id
                    select new EmrSigner(
                        f.FormId,
                        u.Id,
                        u.FullName,
                        u.IsActive && u.DeletedAtUtc == null,
                        db.HisAccountLinks.Any(l => l.Target == target && l.UserId == u.Id)))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    public async Task<IReadOnlyList<EmrFormGroup>> CountFormsAsync(
        EmrFormScope scope,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        DateTimeOffset? autoFromUtc,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var target = scope.Target;
        var staleBefore = nowUtc - EmrSubmission.StaleAfter;
        var autoFrom = autoFromUtc ?? DateTimeOffset.MaxValue;
        var groups = new List<EmrFormGroup>();
        foreach (var kind in KindsOf(scope))
        {
            var rows = await (
                    from f in Signed(kind, scope)
                    where f.SignedAtUtc >= fromUtc && f.SignedAtUtc < toUtc
                    join p in db.Patients on f.PatientId equals p.Id
                    join s in Submissions(target, kind) on new { f.FormId, f.SignedAtUtc } equals new { s.FormId, s.SignedAtUtc } into submissions
                    from s in submissions.DefaultIfEmpty()
                    join u in db.Users.Where(u => u.IsActive && u.DeletedAtUtc == null) on f.SignerId equals (Guid?)u.Id into signers
                    from u in signers.DefaultIfEmpty()
                    join l in db.HisAccountLinks.Where(l => l.Target == target) on f.SignerId equals (Guid?)l.UserId into links
                    from l in links.DefaultIfEmpty()
                    select new
                    {
                        f.TemplateCode,
                        Day = EF.Functions.DateDiffHour(fromUtc, f.SignedAtUtc) / HoursPerDay,
                        AfterStart = f.SignedAtUtc >= autoFrom,
                        f.HasEncounter,
                        HasPatientCode = p.PatientCode != null,
                        Status = s == null ? (EmrSubmissionStatus?)null : s.Status,
                        InProgress = s != null && s.Status == EmrSubmissionStatus.Sending && s.StartedAtUtc > staleBefore,
                        SignerActive = u != null,
                        SignerLinked = l != null,
                    })
                .GroupBy(x => x)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            groups.AddRange(rows.Select(r => new EmrFormGroup(
                kind, r.Key.TemplateCode, r.Key.Day, r.Key.AfterStart, r.Key.HasEncounter, r.Key.HasPatientCode, r.Key.Status, r.Key.InProgress,
                r.Key.SignerActive, r.Key.SignerLinked, r.Count)));
        }

        return groups;
    }

    public async Task<IReadOnlyList<EmrSubmission>> ListUnconfirmedAsync(
        EmrTarget target, DateTimeOffset nowUtc, int take, CancellationToken cancellationToken)
    {
        var staleBefore = nowUtc - EmrSubmission.StaleAfter;
        EmrSubmissionStatus[] unfinished = [EmrSubmissionStatus.Sending, EmrSubmissionStatus.Failed, EmrSubmissionStatus.Waiting];
        return await db.EmrSubmissions
            .Where(s => unfinished.Contains(s.Status) && s.Target == target && s.HisEmployeeId != null
                && (s.Status != EmrSubmissionStatus.Sending || s.StartedAtUtc <= staleBefore)
                && (s.FormKind == EmrFormKind.Assessment
                    ? db.OutpatientAssessments.Any(a => a.Id == s.FormId
                        && (a.Status != OutpatientAssessmentStatus.Completed || a.CompletedAtUtc != s.SignedAtUtc))
                    : db.ConsentForms.Any(f => f.Id == s.FormId && f.Status != ConsentFormStatus.Completed)))
            .OrderBy(s => s.UpdatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<EmrRemovalDto>> ListRemovalsAsync(EmrFormScope scope, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var removals = new List<EmrRemovalDto>();
        foreach (var kind in KindsOf(scope))
        {
            var rows = await (
                    from x in Removals(kind, scope)
                    join p in db.Patients on x.PatientId equals p.Id
                    join d in db.Departments on x.DepartmentId equals d.Id
                    orderby x.SinceUtc descending
                    select new { Removal = x, p.FullName, p.PatientCode, Department = d.Name })
                .Take(take)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            removals.AddRange(rows.Select(r => new EmrRemovalDto(
                r.Removal.Submission.Id,
                kind,
                r.Removal.Submission.FormId,
                r.Removal.FormNo,
                r.FullName,
                r.PatientCode,
                r.Removal.TemplateCode,
                r.Removal.TemplateName ?? OutpatientAssessmentDefinitions.NameOf(r.Removal.TemplateCode),
                r.Department,
                r.Removal.Submission.EncounterNo ?? r.Removal.EncounterNo,
                r.Removal.Submission.DocumentTypeName,
                r.Removal.Submission.FolderName,
                r.Removal.Submission.FolderInpatient,
                r.Removal.Submission.AttachmentId,
                r.Removal.Submission.SentAtUtc ?? r.Removal.Submission.UpdatedAtUtc,
                r.Removal.Submission.StartedByName,
                r.Removal.Cause,
                r.Removal.CausedAtUtc,
                r.Removal.CausedByName,
                r.Removal.CauseNote)));
        }

        return [.. removals.OrderByDescending(r => r.CausedAtUtc > r.SentAtUtc ? r.CausedAtUtc : r.SentAtUtc).Take(take)];
    }

    public async Task<EmrRemovalTotals> CountRemovalsAsync(EmrFormScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var totals = new EmrRemovalTotals(0, null);
        foreach (var kind in KindsOf(scope))
        {
            var found = await Removals(kind, scope)
                .GroupBy(_ => 1)
                .Select(g => new { Count = g.Count(), Newest = g.Max(x => x.SinceUtc) })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (found is not null)
            {
                totals = new EmrRemovalTotals(
                    totals.Count + found.Count,
                    totals.NewestAtUtc > found.Newest ? totals.NewestAtUtc : found.Newest);
            }
        }

        return totals;
    }

    private static IEnumerable<EmrFormKind> KindsOf(EmrFormScope scope)
    {
        if (scope.Consents)
        {
            yield return EmrFormKind.ConsentForm;
        }

        if (scope.Assessments)
        {
            yield return EmrFormKind.Assessment;
        }
    }

    private IQueryable<EmrSubmission> Submissions(EmrTarget target, EmrFormKind kind) =>
        db.EmrSubmissions.AsNoTracking().Where(s => s.Target == target && s.FormKind == kind);

    private IQueryable<ConsentForm> Consents(EmrFormScope scope, ConsentFormStatus status) => ConsentFormFilters.Apply(db, new ConsentFormSearch(
        status, TemplateId: null, PatientId: null, scope.DepartmentId, FromUtc: null, ToUtc: null, Keyword: null, Page: 1, PageSize: 1,
        scope.AllDepartments, scope.DepartmentIds, scope.UserId));

    private IQueryable<OutpatientAssessment> Assessments(EmrFormScope scope)
    {
        var assessments = db.OutpatientAssessments.AsNoTracking();
        if (!scope.AllDepartments)
        {
            var departmentIds = scope.DepartmentIds;
            assessments = assessments.Where(a => departmentIds.Contains(a.DepartmentId));
        }

        return scope.DepartmentId is { } departmentId ? assessments.Where(a => a.DepartmentId == departmentId) : assessments;
    }

    /// <summary>Phiếu đang ở trạng thái đã ký hoàn tất của một loại, chỉ những cột cần để biết có gửi được không.</summary>
    private IQueryable<SignedForm> Signed(EmrFormKind kind, EmrFormScope scope) => kind == EmrFormKind.Assessment
        ? from a in Assessments(scope)
          where a.Status == OutpatientAssessmentStatus.Completed && a.CompletedAtUtc != null
          select new SignedForm
          {
              FormId = a.Id,
              SignedAtUtc = a.CompletedAtUtc!.Value,
              TemplateCode = a.Kind == OutpatientAssessmentKind.Doctor ? OutpatientAssessmentDefinitions.DoctorCode : OutpatientAssessmentDefinitions.Code,
              PatientId = a.PatientId,
              HasEncounter = a.EncounterNo != null,
              SignerId = a.CompletedByUserId,
          }
        : from f in Consents(scope, ConsentFormStatus.Completed)
          where f.CompletedAtUtc != null
          join t in db.ConsentTemplates on f.TemplateId equals t.Id
          join s in db.Set<ConsentSignature>().Where(s => s.Role == ConsentSignerRole.Hospital) on f.Id equals s.FormId into signatures
          from s in signatures.DefaultIfEmpty()
          select new SignedForm
          {
              FormId = f.Id,
              SignedAtUtc = f.CompletedAtUtc!.Value,
              TemplateCode = t.Code,
              PatientId = f.PatientId,
              HasEncounter = f.EncounterNo != null,
              SignerId = s.UserId,
          };

    /// <summary>Phiếu thuộc diện tự gửi và đủ điều kiện, kèm lần gửi của đúng bản ký đó (nếu có).</summary>
    private IQueryable<SignedFormAttempt> SendingThemselves(EmrAutoSearch search, EmrFormKind kind)
    {
        var from = search.FromUtc;
        var codes = search.Templates.Where(t => t.Kind == kind).Select(t => t.Code).ToList();
        var forms = Signed(kind, EmrFormScope.Everything(search.Target))
            .Where(f => f.SignedAtUtc >= from && codes.Contains(f.TemplateCode) && f.HasEncounter);
        if (search.NeedsPatientCode)
        {
            forms = forms.Where(f => db.Patients.Any(p => p.Id == f.PatientId && p.PatientCode != null));
        }

        return from f in forms
               join s in Submissions(search.Target, kind) on new { f.FormId, f.SignedAtUtc } equals new { s.FormId, s.SignedAtUtc } into submissions
               from s in submissions.DefaultIfEmpty()
               select new SignedFormAttempt { Form = f, Submission = s };
    }

    /// <summary>
    /// Bản còn trên HIS mà phiếu không còn đúng bản đó. Đi từ phiếu đã thu hồi, đã mở lại (rất ít) chứ không đi từ các lần gửi.
    /// </summary>
    private IQueryable<Removal> Removals(EmrFormKind kind, EmrFormScope scope)
    {
        var onHis = Submissions(scope.Target, kind).Where(s => s.Status == EmrSubmissionStatus.Sent && s.RemovedAtUtc == null);
        return kind == EmrFormKind.Assessment
            ? from a in Assessments(scope)
              where a.ReopenedAtUtc != null
              join s in onHis on a.Id equals s.FormId
              where a.Status != OutpatientAssessmentStatus.Completed || a.CompletedAtUtc != s.SignedAtUtc
              select new Removal
              {
                  Submission = s,
                  FormNo = a.Number,
                  PatientId = a.PatientId,
                  DepartmentId = a.DepartmentId,
                  TemplateCode = a.Kind == OutpatientAssessmentKind.Doctor ? OutpatientAssessmentDefinitions.DoctorCode : OutpatientAssessmentDefinitions.Code,
                  TemplateName = null,
                  EncounterNo = a.EncounterNo,
                  Cause = a.Status == OutpatientAssessmentStatus.Completed ? EmrRemovalCause.SignedAgain : EmrRemovalCause.Reopened,
                  CausedAtUtc = a.ReopenedAtUtc,
                  CausedByName = a.ReopenedByName,
                  CauseNote = a.ReopenReason,
                  SinceUtc = s.SentAtUtc > a.ReopenedAtUtc ? s.SentAtUtc : a.ReopenedAtUtc,
              }
            : from f in Consents(scope, ConsentFormStatus.Revoked)
              where f.RevokedAtUtc != null
              join s in onHis on f.Id equals s.FormId
              join t in db.ConsentTemplates on f.TemplateId equals t.Id
              select new Removal
              {
                  Submission = s,
                  FormNo = f.FormNo,
                  PatientId = f.PatientId,
                  DepartmentId = f.DepartmentId,
                  TemplateCode = t.Code,
                  TemplateName = t.Name,
                  EncounterNo = f.EncounterNo,
                  Cause = EmrRemovalCause.Revoked,
                  CausedAtUtc = f.RevokedAtUtc,
                  CausedByName = null,
                  CauseNote = f.RevokeReason,
                  SinceUtc = s.SentAtUtc > f.RevokedAtUtc ? s.SentAtUtc : f.RevokedAtUtc,
              };
    }

    private sealed class SignedForm
    {
        public Guid FormId { get; init; }

        public DateTimeOffset SignedAtUtc { get; init; }

        public required string TemplateCode { get; init; }

        public Guid PatientId { get; init; }

        public bool HasEncounter { get; init; }

        public Guid? SignerId { get; init; }
    }

    private sealed class SignedFormAttempt
    {
        public required SignedForm Form { get; init; }

        public EmrSubmission? Submission { get; init; }
    }

    private sealed class Removal
    {
        public required EmrSubmission Submission { get; init; }

        public required string FormNo { get; init; }

        public Guid PatientId { get; init; }

        public Guid DepartmentId { get; init; }

        public required string TemplateCode { get; init; }

        public string? TemplateName { get; init; }

        public string? EncounterNo { get; init; }

        public EmrRemovalCause Cause { get; init; }

        public DateTimeOffset? CausedAtUtc { get; init; }

        public string? CausedByName { get; init; }

        public string? CauseNote { get; init; }

        /// <summary>Phải gỡ từ lúc này: lúc phiếu thay đổi, hoặc lúc biết chắc bản đó đã lên HIS nếu biết sau.</summary>
        public DateTimeOffset? SinceUtc { get; init; }
    }
}
