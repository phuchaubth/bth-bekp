using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>Phiếu xét tới: loại phiếu và khoa mà người dùng xem được, như danh sách phiếu.</summary>
/// <param name="Consents">Gồm phiếu người bệnh ký.</param>
/// <param name="Assessments">Gồm phiếu nhận định.</param>
/// <param name="AllDepartments">Mọi khoa; <c>false</c> thì chỉ <paramref name="DepartmentIds"/> và phiếu người bệnh ký do <paramref name="UserId"/> lập.</param>
/// <param name="DepartmentId">Chỉ khoa này (người dùng đang lọc).</param>
public sealed record EmrFormScope(
    EmrTarget Target,
    bool Consents,
    bool Assessments,
    bool AllDepartments,
    IReadOnlyList<Guid> DepartmentIds,
    Guid? UserId,
    Guid? DepartmentId = null)
{
    /// <summary>Mọi phiếu, cho việc phần mềm tự làm.</summary>
    public static EmrFormScope Everything(EmrTarget target) => new(target, true, true, true, [], null);
}

/// <summary>Phiếu thuộc diện tự gửi và đủ điều kiện gửi (quyết định 206).</summary>
/// <param name="FromUtc">Ký hoàn tất từ lúc này.</param>
/// <param name="Templates">Mẫu có nơi lưu dùng được ở cây ngoại trú.</param>
/// <param name="NeedsPatientCode">Hồ sơ phải có sẵn mã y tế, vì không tra được mã từ HIS.</param>
public sealed record EmrAutoSearch(
    EmrTarget Target, DateTimeOffset FromUtc, IReadOnlyCollection<(EmrFormKind Kind, string Code)> Templates, bool NeedsPatientCode);

/// <summary>Một phiếu tới lượt tự gửi, đứng tên người ký.</summary>
public sealed record EmrDueForm(EmrFormKind Kind, Guid FormId, DateTimeOffset SignedAtUtc, Guid SignerId, string SignerName);

/// <summary>Người ký hoàn tất một phiếu.</summary>
/// <param name="Active">Tài khoản còn sử dụng.</param>
/// <param name="Linked">Đã liên kết tài khoản HIS.</param>
public sealed record EmrSigner(Guid FormId, Guid UserId, string Name, bool Active, bool Linked);

/// <summary>Số phiếu giống nhau về mọi điều quyết định trạng thái trên HIS (phiếu đã hoàn tất thì luôn có PDF).</summary>
/// <param name="Day">Ngày ký: số ngày tính từ đầu khoảng đang đếm.</param>
/// <param name="AfterStart">Ký từ lúc bắt đầu tự gửi.</param>
public sealed record EmrFormGroup(
    EmrFormKind Kind,
    string TemplateCode,
    int Day,
    bool AfterStart,
    bool HasEncounter,
    bool HasPatientCode,
    EmrSubmissionStatus? Status,
    bool InProgress,
    bool SignerActive,
    bool SignerLinked,
    int Count);

/// <summary>Số bản cần gỡ trên HIS và lúc bản mới nhất phát sinh.</summary>
public sealed record EmrRemovalTotals(int Count, DateTimeOffset? NewestAtUtc);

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

    /// <param name="forChange">Đọc để sửa; mặc định chỉ để xem.</param>
    Task<EmrSubmission?> GetSubmissionAsync(Guid id, CancellationToken cancellationToken, bool forChange = false);

    /// <summary>Mọi lần gửi (kể cả của các bản ký trước) của những phiếu đã cho; chỉ để đọc.</summary>
    Task<IReadOnlyList<EmrSubmission>> ListSubmissionsAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken);

    void Add(EmrSubmission submission);

    /// <summary>Phiếu vẫn hoàn tất với đúng lần ký này: chưa thu hồi, chưa mở lại, chưa ký lại. Luôn hỏi CSDL.</summary>
    Task<bool> IsSignedVersionAsync(
        EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Mã đính kèm phần mềm đã ghi (hoặc ghi mà chưa rõ kết quả) cho lượt tiếp nhận này, cùng loại tài liệu, mà chưa có ai ghi nhận là đã gỡ
    /// trên HIS. HIS có thật hay không thì phải hỏi từng mã. Chỉ tính cùng cây: HIS có thể mở lượt mới lúc nhập viện và đếm file theo lượt mới,
    /// file đã gửi vào hồ sơ ngoại trú không nằm trong số đó.
    /// </summary>
    Task<IReadOnlyList<string>> ListOwnAttachmentIdsAsync(
        EmrTarget target, string encounterNo, string documentTypeId, bool inpatient, CancellationToken cancellationToken);

    /// <summary>
    /// Phiếu tới lượt tự gửi: ký trước <paramref name="signedUntilUtc"/>, người ký còn dùng tài khoản và đã liên kết HIS, chưa gửi lần nào hoặc
    /// đã tới lúc thử lại. Phiếu chưa thử lần nào đi trước, theo giờ ký; rồi tới phiếu thử lâu nhất.
    /// </summary>
    Task<IReadOnlyList<EmrDueForm>> ListDueAsync(
        EmrAutoSearch search, DateTimeOffset signedUntilUtc, DateTimeOffset nowUtc, int take, CancellationToken cancellationToken);

    /// <summary>Số phiếu người này đã ký mà chưa lên HIS vì họ chưa liên kết tài khoản.</summary>
    Task<int> CountAwaitingLinkAsync(EmrAutoSearch search, Guid signerId, CancellationToken cancellationToken);

    /// <summary>Người ký của những phiếu đang ở trạng thái hoàn tất.</summary>
    Task<IReadOnlyList<EmrSigner>> ListSignersAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken);

    /// <summary>Đếm phiếu ký hoàn tất trong khoảng thời gian, gom theo ngày và các điều quyết định trạng thái trên HIS.</summary>
    /// <param name="autoFromUtc">Lúc bắt đầu tự gửi; <c>null</c> khi không tự gửi.</param>
    Task<IReadOnlyList<EmrFormGroup>> CountFormsAsync(
        EmrFormScope scope, DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset? autoFromUtc, DateTimeOffset nowUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lần ghi vào HIS chưa rõ kết quả mà phiếu không còn đúng bản đó (đã thu hồi, mở lại, ký lại): không ai gửi lại nữa nên phải hỏi HIS.
    /// </summary>
    Task<IReadOnlyList<EmrSubmission>> ListUnconfirmedAsync(
        EmrTarget target, DateTimeOffset nowUtc, int take, CancellationToken cancellationToken);

    /// <summary>Bản còn trên HIS mà phiếu đã thu hồi, đang mở lại hoặc đã ký lại; mới phát sinh trước.</summary>
    Task<IReadOnlyList<EmrRemovalDto>> ListRemovalsAsync(EmrFormScope scope, int take, CancellationToken cancellationToken);

    Task<EmrRemovalTotals> CountRemovalsAsync(EmrFormScope scope, CancellationToken cancellationToken);
}
