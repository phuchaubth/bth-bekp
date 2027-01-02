using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Application.Tests.Fakes;

internal sealed class InMemoryEmrRepository(InMemoryStore store) : IEmrRepository
{
    public Task<IReadOnlyList<EmrFilingPlace>> ListPlacesAsync(EmrTarget target, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrFilingPlace>>([.. store.EmrFilingPlaces.Where(p => p.Target == target)]);

    public Task<EmrFilingPlace?> GetPlaceAsync(
        EmrTarget target, EmrFormKind formKind, string templateCode, CancellationToken cancellationToken) =>
        Task.FromResult(store.EmrFilingPlaces.Find(p => p.Target == target && p.FormKind == formKind && p.TemplateCode == templateCode));

    public void Add(EmrFilingPlace place) => store.EmrFilingPlaces.Add(place);

    public void Remove(EmrFilingPlace place) => store.EmrFilingPlaces.Remove(place);

    public Task<HisAccountLink?> GetLinkAsync(EmrTarget target, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(store.HisAccountLinks.Find(l => l.Target == target && l.UserId == userId));

    public void Add(HisAccountLink link) => store.HisAccountLinks.Add(link);

    public void Remove(HisAccountLink link) => store.HisAccountLinks.Remove(link);

    public Task<EmrSubmission?> GetSubmissionAsync(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken) =>
        Task.FromResult(store.EmrSubmissions.Find(s =>
            s.Target == target && s.FormKind == formKind && s.FormId == formId && s.SignedAtUtc == signedAtUtc));

    public Task<EmrSubmission?> GetSubmissionAsync(Guid id, CancellationToken cancellationToken, bool forChange = false) =>
        Task.FromResult(store.EmrSubmissions.Find(s => s.Id == id));

    public Task<IReadOnlyList<EmrSubmission>> ListSubmissionsAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrSubmission>>(
            [.. store.EmrSubmissions.Where(s => s.Target == target && s.FormKind == formKind && formIds.Contains(s.FormId))]);

    public void Add(EmrSubmission submission) => store.EmrSubmissions.Add(submission);

    public Task<bool> IsSignedVersionAsync(
        EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken) =>
        Task.FromResult(formKind == EmrFormKind.Assessment
            ? store.OutpatientAssessments.Exists(a => a.Id == formId && a.IsCompleted && a.CompletedAtUtc == signedAtUtc)
            : store.ConsentForms.Exists(f => f.Id == formId && f.Status == ConsentFormStatus.Completed && f.CompletedAtUtc == signedAtUtc));

    public Task<IReadOnlyList<string>> ListOwnAttachmentIdsAsync(
        EmrTarget target, string encounterNo, string documentTypeId, string folderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(
            [.. store.EmrSubmissions
                .Where(s => s.Target == target && s.EncounterNo == encounterNo && s.DocumentTypeId == documentTypeId && s.FolderId == folderId
                    && s.RemovedAtUtc is null)
                .Select(s => s.AttachmentId)]);

    public Task<IReadOnlyList<EmrDueForm>> ListDueAsync(
        EmrAutoSearch search, DateTimeOffset signedUntilUtc, DateTimeOffset nowUtc, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrDueForm>>(
        [
            .. SendingThemselves(search)
                .Where(x => x.Form.SignedAtUtc <= signedUntilUtc && (x.Submission is null
                    || (x.Submission.Status == EmrSubmissionStatus.Waiting && x.Submission.NextAttemptAtUtc <= nowUtc)
                    || (x.Submission.Status == EmrSubmissionStatus.Sending && !x.Submission.IsInProgress(nowUtc))))
                .Select(x => (x.Form, x.Submission, Signer: SignerOf(search.Target, x.Form)))
                .Where(x => x.Signer is { Active: true, Linked: true })
                .OrderBy(x => x.Submission is not null)
                .ThenBy(x => x.Submission?.UpdatedAtUtc ?? x.Form.SignedAtUtc)
                .Take(take)
                .Select(x => new EmrDueForm(x.Form.Kind, x.Form.FormId, x.Form.SignedAtUtc, x.Signer!.UserId, x.Signer.Name)),
        ]);

    public Task<int> CountAwaitingLinkAsync(EmrAutoSearch search, Guid signerId, CancellationToken cancellationToken) =>
        Task.FromResult(SendingThemselves(search).Count(x => x.Form.SignerId == signerId
            && x.Submission?.Status is null or EmrSubmissionStatus.Waiting or EmrSubmissionStatus.Sending));

    public Task<IReadOnlyList<EmrSigner>> ListSignersAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrSigner>>(
            [.. Signed(EmrFormScope.Everything(target)).Where(f => f.Kind == formKind && formIds.Contains(f.FormId)).Select(f => SignerOf(target, f)).OfType<EmrSigner>()]);

    public Task<IReadOnlyList<EmrFormGroup>> CountFormsAsync(
        EmrFormScope scope, DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset? autoFromUtc, DateTimeOffset nowUtc,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrFormGroup>>(
        [
            .. Signed(scope)
                .Where(f => f.SignedAtUtc >= fromUtc && f.SignedAtUtc < toUtc)
                .Select(f =>
                {
                    var submission = SubmissionOf(scope.Target, f);
                    var signer = SignerOf(scope.Target, f);
                    return new EmrFormGroup(
                        f.Kind, f.TemplateCode, (int)((f.SignedAtUtc - fromUtc).TotalHours / 24), f.SignedAtUtc >= autoFromUtc,
                        f.EncounterNo is not null, store.Patients.Single(p => p.Id == f.PatientId).PatientCode is not null,
                        submission?.Status, submission?.IsInProgress(nowUtc) == true, signer?.Active == true, signer?.Linked == true, 1);
                }),
        ]);

    public Task<IReadOnlyList<EmrSubmission>> ListUnconfirmedAsync(
        EmrTarget target, DateTimeOffset nowUtc, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrSubmission>>(
            [.. store.EmrSubmissions.Where(s => s.Target == target && s.IsUnconfirmed(nowUtc) && !IsCurrent(s)).OrderBy(s => s.UpdatedAtUtc).Take(take)]);

    public Task<IReadOnlyList<EmrRemovalDto>> ListRemovalsAsync(EmrFormScope scope, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrRemovalDto>>([.. Removals(scope).OrderByDescending(r => r.CausedAtUtc).Take(take)]);

    public Task<EmrRemovalTotals> CountRemovalsAsync(EmrFormScope scope, CancellationToken cancellationToken)
    {
        var removals = Removals(scope).ToList();
        return Task.FromResult(new EmrRemovalTotals(
            removals.Count, removals.Max(r => r.CausedAtUtc > r.SentAtUtc ? r.CausedAtUtc : (DateTimeOffset?)r.SentAtUtc)));
    }

    private IEnumerable<SignedForm> Signed(EmrFormScope scope)
    {
        bool InScope(Guid departmentId, Guid? createdBy) =>
            (scope.DepartmentId is null || scope.DepartmentId == departmentId)
            && (scope.AllDepartments || scope.DepartmentIds.Contains(departmentId) || (createdBy is not null && createdBy == scope.UserId));
        var consents = store.ConsentForms
            .Where(f => scope.Consents && f.Status == ConsentFormStatus.Completed && InScope(f.DepartmentId, f.CreatedByUserId))
            .Select(f => new SignedForm(
                EmrFormKind.ConsentForm, f.Id, f.CompletedAtUtc!.Value, store.ConsentTemplates.Single(t => t.Id == f.TemplateId).Code, f.PatientId,
                f.EncounterNo, f.HospitalSignature?.UserId));
        var assessments = store.OutpatientAssessments
            .Where(a => scope.Assessments && a.IsCompleted && InScope(a.DepartmentId, null))
            .Select(a => new SignedForm(
                EmrFormKind.Assessment, a.Id, a.CompletedAtUtc!.Value, OutpatientAssessmentDefinitions.CodeOf(a.Kind), a.PatientId, a.EncounterNo,
                a.CompletedByUserId));
        return consents.Concat(assessments);
    }

    private EmrSubmission? SubmissionOf(EmrTarget target, SignedForm form) => store.EmrSubmissions.Find(s =>
        s.Target == target && s.FormKind == form.Kind && s.FormId == form.FormId && s.SignedAtUtc == form.SignedAtUtc);

    private EmrSigner? SignerOf(EmrTarget target, SignedForm form) => store.Users.Find(u => u.Id == form.SignerId) is { } user
        ? new EmrSigner(
            form.FormId, user.Id, user.FullName, user.IsActive && !user.IsDeleted,
            store.HisAccountLinks.Exists(l => l.Target == target && l.UserId == user.Id))
        : null;

    private IEnumerable<(SignedForm Form, EmrSubmission? Submission)> SendingThemselves(EmrAutoSearch search) =>
        Signed(EmrFormScope.Everything(search.Target))
            .Where(f => f.SignedAtUtc >= search.FromUtc && search.Templates.Contains((f.Kind, f.TemplateCode)) && f.EncounterNo is not null)
            .Where(f => !search.NeedsPatientCode || store.Patients.Single(p => p.Id == f.PatientId).PatientCode is not null)
            .Select(f => (f, SubmissionOf(search.Target, f)));

    private bool IsCurrent(EmrSubmission submission) =>
        Signed(EmrFormScope.Everything(submission.Target)).Any(f =>
            f.Kind == submission.FormKind && f.FormId == submission.FormId && f.SignedAtUtc == submission.SignedAtUtc);

    private IEnumerable<EmrRemovalDto> Removals(EmrFormScope scope)
    {
        foreach (var s in store.EmrSubmissions.Where(s => s.Target == scope.Target && s.IsOnHis && !IsCurrent(s)))
        {
            var form = store.ConsentForms.Find(f => f.Id == s.FormId);
            var assessment = store.OutpatientAssessments.Find(a => a.Id == s.FormId);
            var departmentId = form?.DepartmentId ?? assessment!.DepartmentId;
            if (!(form is null ? scope.Assessments : scope.Consents)
                || !(scope.AllDepartments || scope.DepartmentIds.Contains(departmentId) || (form is not null && form.CreatedByUserId == scope.UserId)))
            {
                continue;
            }

            var patient = store.Patients.Single(p => p.Id == (form?.PatientId ?? assessment!.PatientId));
            var template = store.ConsentTemplates.Find(t => t.Id == form?.TemplateId);
            var code = template?.Code ?? OutpatientAssessmentDefinitions.CodeOf(assessment!.Kind);
            yield return new EmrRemovalDto(
                s.Id, s.FormKind, s.FormId, form?.FormNo ?? assessment!.Number, patient.FullName, patient.PatientCode, code,
                template?.Name ?? OutpatientAssessmentDefinitions.NameOf(code), store.Departments.Single(d => d.Id == departmentId).Name, s.EncounterNo,
                s.DocumentTypeName, s.FolderName, s.FolderInpatient, s.AttachmentId, s.SentAtUtc!.Value, s.StartedByName,
                form is not null ? EmrRemovalCause.Revoked : assessment!.IsCompleted ? EmrRemovalCause.SignedAgain : EmrRemovalCause.Reopened,
                form is not null ? form.RevokedAtUtc : assessment!.ReopenedAtUtc, assessment?.ReopenedByName, form?.RevokeReason ?? assessment?.ReopenReason);
        }
    }

    private sealed record SignedForm(
        EmrFormKind Kind, Guid FormId, DateTimeOffset SignedAtUtc, string TemplateCode, Guid PatientId, string? EncounterNo, Guid? SignerId);
}

/// <summary>
/// HIS giả lập: xác thực, tra lượt tiếp nhận, lưu tệp, ghi bản đính kèm đều thành công trừ khi test đặt khác. Bản đính kèm đã ghi nằm ở
/// <see cref="Attachments"/>; HIS "đã có" mã đính kèm khi mã đó có trong danh sách này, ở đúng lượt tiếp nhận được hỏi.
/// </summary>
internal sealed class FakeEmrGateway : IEmrGateway
{
    public EmrTarget? Target { get; set; } = EmrTarget.Test;

    public string? InpatientProblem { get; set; }

    public EmrCatalog Catalog { get; set; } = new(
        true,
        [new("14", "DEMO", "Phiếu mẫu (giả lập)"), new("15", "DEMO2", "Phiếu khác (giả lập)")],
        [
            new("43", "Hồ sơ ngoại trú (giả lập)", "PK"), new("44", "Không nhóm (giả lập)", null),
            new("42", "Bệnh án nội trú (giả lập)", "HS", Inpatient: true),
        ]);

    public HisLoginResult Login { get; set; } = new(HisLoginStatus.Success, "701", "Nhân viên mẫu (giả lập)");

    /// <summary>Lượt này đã có bệnh án nội trú: phiếu thuộc hồ sơ ngoại trú không được dùng tới.</summary>
    public EmrRecordResult Record { get; set; } = new(EmrRecordStatus.Found, "101", "201", InpatientId: "301", InpatientNo: "26.000901");

    /// <summary>Đặt để giả lập lỗi khi hỏi HIS đã có bản đính kèm chưa.</summary>
    public EmrCheckResult? CheckOverride { get; set; }

    public EmrUploadStatus UploadStatus { get; set; } = EmrUploadStatus.Uploaded;

    /// <summary>Lý do kèm theo khi <see cref="UploadStatus"/> báo lỗi.</summary>
    public string? UploadReason { get; set; }

    public EmrWriteResult Write { get; set; } = new(EmrWriteStatus.Written);

    /// <summary>Chạy ngay khi được hỏi lượt tiếp nhận (bước đầu tiên gọi HIS của lần gửi đầu).</summary>
    public Action? OnFindRecord { get; set; }

    public List<(string UserName, string Password)> Logins { get; } = [];

    public List<(string EncounterNo, string PatientCode, string DocumentTypeId, string FolderId, bool Inpatient)> Lookups { get; } = [];

    public List<string> Checks { get; } = [];

    public List<(string FileName, byte[] Content)> Uploads { get; } = [];

    public List<EmrAttachment> Attachments { get; } = [];

    /// <summary>Mọi lần gọi ghi bản đính kèm, kể cả lần báo lỗi.</summary>
    public List<EmrAttachment> AttachAttempts { get; } = [];

    public Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken) => Task.FromResult(Catalog);

    public Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        Logins.Add((username, password));
        return Task.FromResult(Login);
    }

    public Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, string folderId, bool inpatient, CancellationToken cancellationToken)
    {
        OnFindRecord?.Invoke();
        Lookups.Add((encounterNo, patientCode, documentTypeId, folderId, inpatient));
        return Task.FromResult(Record);
    }

    public Task<EmrCheckResult> IsAttachedAsync(string attachmentId, string encounterNo, CancellationToken cancellationToken)
    {
        Checks.Add(attachmentId);
        return Task.FromResult(CheckOverride
            ?? new(Attachments.Any(a => a.AttachmentId == attachmentId && a.EncounterNo == encounterNo)
                ? EmrCheckStatus.Attached
                : EmrCheckStatus.NotAttached));
    }

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        Uploads.Add((fileName, content));
        return Task.FromResult(UploadStatus == EmrUploadStatus.Uploaded
            ? new EmrUploadResult(EmrUploadStatus.Uploaded, $"https://files.invalid/d/{Uploads.Count}")
            : EmrUploadResult.Of(UploadStatus, UploadReason, UploadStatus == EmrUploadStatus.Failed ? EmrFault.Unclear : EmrFault.Temporary));
    }

    public Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken)
    {
        AttachAttempts.Add(attachment);
        if (Write.Status == EmrWriteStatus.Written)
        {
            Attachments.Add(attachment);
        }

        return Task.FromResult(Write);
    }
}

/// <summary>Mỗi phạm vi tạo dịch vụ mới trên cùng kho dữ liệu của <paramref name="ctx"/>.</summary>
internal sealed class EmrScopes(AppTestContext ctx) : IServiceScopeFactory, IServiceScope, IServiceProvider
{
    public IServiceProvider ServiceProvider => this;

    public IServiceScope CreateScope() => this;

    public object? GetService(Type serviceType) =>
        serviceType == typeof(EmrSettingsService) ? ctx.CreateEmrSettingsService()
        : serviceType == typeof(EmrAutoSender) ? ctx.CreateEmrAutoSender()
        : serviceType == typeof(EmrNotices) ? ctx.CreateEmrNotices()
        : null;

    public void Dispose()
    {
    }
}
