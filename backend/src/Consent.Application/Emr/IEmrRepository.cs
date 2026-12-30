using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>Dữ liệu của việc đẩy PDF lên HIS (quyết định 196): nơi lưu theo mẫu phiếu, liên kết tài khoản HIS, các lần gửi.</summary>
public interface IEmrRepository
{
    Task<IReadOnlyList<EmrFilingPlace>> ListPlacesAsync(EmrTarget target, CancellationToken cancellationToken);

    Task<EmrFilingPlace?> GetPlaceAsync(EmrTarget target, EmrFormKind formKind, string templateCode, CancellationToken cancellationToken);

    void Add(EmrFilingPlace place);

    void Remove(EmrFilingPlace place);

    Task<HisAccountLink?> GetLinkAsync(EmrTarget target, Guid userId, CancellationToken cancellationToken);

    void Add(HisAccountLink link);

    void Remove(HisAccountLink link);

    /// <summary>Lần gửi của đúng bản ký này; <c>null</c> khi chưa gửi lần nào.</summary>
    Task<EmrSubmission?> GetSubmissionAsync(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken);

    Task<EmrSubmission?> GetSubmissionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Mọi lần gửi (kể cả của các bản ký trước) của những phiếu đã cho; chỉ để đọc.</summary>
    Task<IReadOnlyList<EmrSubmission>> ListSubmissionsAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken);

    void Add(EmrSubmission submission);
}
