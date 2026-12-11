using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;

namespace Consent.Application.Tests.Fakes;

internal sealed class InMemoryTemplateEmrMappingRepository(InMemoryStore store) : ITemplateEmrMappingRepository
{
    public Task<IReadOnlyList<TemplateEmrMapping>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TemplateEmrMapping>>([.. store.TemplateEmrMappings]);

    public Task<TemplateEmrMapping?> GetByTemplateAsync(Guid templateId, CancellationToken cancellationToken) =>
        Task.FromResult(store.TemplateEmrMappings.FirstOrDefault(m => m.TemplateId == templateId));

    public void Add(TemplateEmrMapping mapping) => store.TemplateEmrMappings.Add(mapping);

    public void Remove(TemplateEmrMapping mapping) => store.TemplateEmrMappings.Remove(mapping);
}

internal sealed class InMemoryEmrSubmissionRepository(InMemoryStore store) : IEmrSubmissionRepository
{
    /// <summary>
    /// <see cref="InMemoryStore.EmrSubmissionReadIsStale"/>: đọc như trước khi người khác vừa lưu lần gửi của phiếu (giả lập hai người bấm
    /// gửi cùng lúc).
    /// </summary>
    public Task<EmrSubmission?> GetByFormAsync(Guid formId, CancellationToken cancellationToken) =>
        Task.FromResult(store.EmrSubmissionReadIsStale ? null : store.EmrSubmissions.FirstOrDefault(s => s.FormId == formId));

    public Task<IReadOnlyList<EmrQueueRecord>> ListQueueAsync(EmrQueueSearch search, CancellationToken cancellationToken)
    {
        var rows =
            from f in store.ConsentForms
            where f.Status == ConsentFormStatus.Completed && f.CompletedAtUtc >= search.FromUtc && f.CompletedAtUtc < search.ToUtc
            where search.ScopeAll || search.ScopeDepartmentIds.Contains(f.DepartmentId) || f.CreatedByUserId == search.ScopeUserId
            join p in store.Patients on f.PatientId equals p.Id
            join t in store.ConsentTemplates on f.TemplateId equals t.Id
            join d in store.Departments on f.DepartmentId equals d.Id
            let m = store.TemplateEmrMappings.FirstOrDefault(x => x.TemplateId == f.TemplateId)
            let s = store.EmrSubmissions.FirstOrDefault(x => x.FormId == f.Id)
            let u = s?.SentByUserId is { } sentBy ? store.Users.FirstOrDefault(x => x.Id == sentBy) : null
            orderby f.CompletedAtUtc, f.FormNo
            select new EmrQueueRecord(
                f.Id, f.FormNo, p.FullName, p.PatientCode, t.Code, t.Name, d.Name, f.CompletedAtUtc!.Value, f.EncounterNo, f.SignedPdfKey != null,
                m?.DocumentTypeName, m?.FolderName, s?.Status, s?.StartedAtUtc, s?.SentAtUtc, u?.FullName, s?.Error);
        return Task.FromResult<IReadOnlyList<EmrQueueRecord>>([.. rows.Take(search.Limit)]);
    }

    public void Add(EmrSubmission submission) => store.PendingEmrSubmissions.Add(submission);

    public void Forget(EmrSubmission submission) => store.PendingEmrSubmissions.Remove(submission);
}

/// <summary>
/// HIS giả lập: xác thực, tra lượt tiếp nhận, lưu tệp, ghi bản đính kèm đều thành công trừ khi test đặt khác. Bản đính kèm đã ghi nằm ở
/// <see cref="Attachments"/>; HIS "đã có" mã đính kèm khi mã đó có trong danh sách này.
/// </summary>
internal sealed class FakeEmrGateway : IEmrGateway
{
    public bool IsEnabled { get; set; } = true;

    public HisLoginResult Login { get; set; } = new(HisLoginStatus.Success, "701", "Nhân viên mẫu (giả lập)");

    public EmrRecordResult Record { get; set; } = new(EmrRecordStatus.Found, "101", "201");

    /// <summary>Đặt để giả lập lỗi khi hỏi HIS đã có bản đính kèm chưa.</summary>
    public EmrCheckStatus? CheckOverride { get; set; }

    public EmrUploadStatus UploadStatus { get; set; } = EmrUploadStatus.Uploaded;

    public EmrWriteResult Write { get; set; } = new(EmrWriteStatus.Written);

    public List<(string UserName, string Password)> Logins { get; } = [];

    public List<(string EncounterNo, string PatientCode)> Lookups { get; } = [];

    public List<string> Checks { get; } = [];

    public List<(string FileName, byte[] Content)> Uploads { get; } = [];

    public List<EmrAttachment> Attachments { get; } = [];

    /// <summary>Mọi lần gọi ghi bản đính kèm, kể cả lần báo lỗi.</summary>
    public List<EmrAttachment> AttachAttempts { get; } = [];

    public Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        Logins.Add((username, password));
        return Task.FromResult(Login);
    }

    public Task<EmrRecordResult> FindRecordAsync(string encounterNo, string patientCode, CancellationToken cancellationToken)
    {
        Lookups.Add((encounterNo, patientCode));
        return Task.FromResult(Record);
    }

    public Task<EmrCheckStatus> IsAttachedAsync(string attachmentId, CancellationToken cancellationToken)
    {
        Checks.Add(attachmentId);
        return Task.FromResult(CheckOverride
            ?? (Attachments.Any(a => a.AttachmentId == attachmentId) ? EmrCheckStatus.Attached : EmrCheckStatus.NotAttached));
    }

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        Uploads.Add((fileName, content));
        return Task.FromResult(UploadStatus == EmrUploadStatus.Uploaded
            ? new EmrUploadResult(EmrUploadStatus.Uploaded, $"https://files.invalid/d/{Uploads.Count}")
            : EmrUploadResult.Of(UploadStatus));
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

/// <summary>Ký số giả lập: bản ký là PDF gốc thêm phần đầu "%PDF-ky-so", để test thấy tệp gửi đi là bản đã ký.</summary>
internal sealed class FakeDigitalSigner : IDigitalSigner
{
    public bool IsEnabled { get; set; }

    public DigitalSignStatus Status { get; set; } = DigitalSignStatus.Signed;

    public List<DigitalSignRequest> Requests { get; } = [];

    public static byte[] Signed(byte[] pdf) => [.. "%PDF-ky-so "u8, .. pdf];

    public Task<DigitalSignResult> SignPdfAsync(DigitalSignRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Status == DigitalSignStatus.Signed
            ? new DigitalSignResult(DigitalSignStatus.Signed, Signed(request.Pdf))
            : DigitalSignResult.Of(Status));
    }
}
