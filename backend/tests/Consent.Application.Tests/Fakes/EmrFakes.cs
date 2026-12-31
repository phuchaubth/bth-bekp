using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Domain.Emr;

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

    public Task<EmrSubmission?> GetSubmissionAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.EmrSubmissions.Find(s => s.Id == id));

    public Task<IReadOnlyList<EmrSubmission>> ListSubmissionsAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmrSubmission>>(
            [.. store.EmrSubmissions.Where(s => s.Target == target && s.FormKind == formKind && formIds.Contains(s.FormId))]);

    public void Add(EmrSubmission submission) => store.EmrSubmissions.Add(submission);
}

/// <summary>
/// HIS giả lập: xác thực, tra lượt tiếp nhận, lưu tệp, ghi bản đính kèm đều thành công trừ khi test đặt khác. Bản đính kèm đã ghi nằm ở
/// <see cref="Attachments"/>; HIS "đã có" mã đính kèm khi mã đó có trong danh sách này.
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

    public List<(string EncounterNo, string PatientCode, string DocumentTypeId, bool Inpatient)> Lookups { get; } = [];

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
        string encounterNo, string patientCode, string documentTypeId, bool inpatient, CancellationToken cancellationToken)
    {
        OnFindRecord?.Invoke();
        Lookups.Add((encounterNo, patientCode, documentTypeId, inpatient));
        return Task.FromResult(Record);
    }

    public Task<EmrCheckResult> IsAttachedAsync(string attachmentId, CancellationToken cancellationToken)
    {
        Checks.Add(attachmentId);
        return Task.FromResult(CheckOverride
            ?? new(Attachments.Any(a => a.AttachmentId == attachmentId) ? EmrCheckStatus.Attached : EmrCheckStatus.NotAttached));
    }

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        Uploads.Add((fileName, content));
        return Task.FromResult(UploadStatus == EmrUploadStatus.Uploaded
            ? new EmrUploadResult(EmrUploadStatus.Uploaded, $"https://files.invalid/d/{Uploads.Count}")
            : EmrUploadResult.Of(UploadStatus, UploadReason));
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
