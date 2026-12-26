using Consent.Domain.Documents;

namespace Consent.Application.Documents;

/// <summary>Kho dữ liệu trình ký văn bản (quyết định 93).</summary>
public interface IDocRepository
{
    void Add(DocRequest request);

    void Add(DocFile file);

    void Remove(DocFile file);

    void Add(DocUpload upload);

    void Add(DocUploadChunk chunk);

    /// <summary>Bỏ lượt tải (các phần đã gửi xóa theo).</summary>
    void Remove(DocUpload upload);

    /// <summary>Số thứ tự kế tiếp của hồ sơ trong năm (số lớn nhất + 1).</summary>
    Task<int> NextNumberAsync(int year, CancellationToken cancellationToken);

    /// <summary>Một hồ sơ kèm các bước ký và nhật ký (theo dõi thay đổi để lưu).</summary>
    Task<DocRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Các hồ sơ theo bộ lọc kèm các bước ký (không kèm nhật ký, không theo dõi thay đổi), mới trước.</summary>
    Task<IReadOnlyList<DocRequest>> ListAsync(DocListFilter filter, CancellationToken cancellationToken);

    /// <summary>Số hồ sơ đang chờ người này xử lý (xem <see cref="DocBox.Todo"/>).</summary>
    Task<int> CountTodoAsync(Guid userId, bool isClerk, CancellationToken cancellationToken);

    /// <summary>Mọi file của hồ sơ, sớm trước (không theo dõi thay đổi).</summary>
    Task<IReadOnlyList<DocFile>> ListFilesAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Một file (theo dõi thay đổi để xóa).</summary>
    Task<DocFile?> GetFileAsync(Guid fileId, CancellationToken cancellationToken);

    Task<DocUpload?> GetUploadAsync(Guid uploadId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DocUploadChunk>> ListChunksAsync(Guid uploadId, CancellationToken cancellationToken);

    Task<bool> HasChunkAsync(Guid uploadId, int index, CancellationToken cancellationToken);

    /// <summary>Xóa các lượt tải bắt đầu trước <paramref name="beforeUtc"/> (bỏ dở).</summary>
    Task<int> DeleteUploadsBeforeAsync(DateTimeOffset beforeUtc, CancellationToken cancellationToken);

    /// <summary>Xóa các lượt tải dở của một người, chỉ giữ <paramref name="keepNewest"/> lượt mới nhất.</summary>
    Task<int> DeleteOlderUploadsAsync(Guid userId, int keepNewest, CancellationToken cancellationToken);

    /// <summary>
    /// Nhân viên đang sử dụng có vai trò mang quyền <c>documents.use</c> (chọn làm người soạn, người ký), xếp theo họ tên; lọc theo mã tài
    /// khoản hoặc chữ tìm (họ tên, tên đăng nhập, chức danh).
    /// </summary>
    Task<IReadOnlyList<DocPersonDto>> ListPeopleAsync(
        IReadOnlyCollection<Guid>? userIds, string? text, int? take, CancellationToken cancellationToken);
}

/// <summary>
/// Hộp hồ sơ: chờ tôi xử lý (việc soạn được giao hoặc bị trả lại, tới lượt tôi ký, văn thư chờ ban hành); tôi soạn; tôi giao; trình tới tôi
/// ký (mọi lần trình); tất cả (văn thư, người theo dõi).
/// </summary>
public enum DocBox
{
    Todo = 0,
    Mine = 1,
    Assigned = 2,
    Signing = 3,
    All = 4,
}

public sealed record DocListFilter(DocBox Box, Guid UserId, bool IsClerk, DocStatus? Status, string? Text, int Take);

public sealed record DocPersonDto(Guid UserId, string FullName, string UserName, string? Title, Guid? DepartmentId, string? DepartmentName);

/// <summary>Một dòng danh sách hồ sơ. <paramref name="WaitingSinceUtc"/>: lúc người đang giữ lượt nhận hồ sơ.</summary>
public sealed record DocListItemDto(
    Guid Id,
    string Code,
    string Title,
    DocType DocType,
    DocStatus Status,
    int Round,
    string DrafterName,
    string? RequestedByName,
    string? DepartmentName,
    DateOnly? DueDate,
    bool IsOverdue,
    string? CurrentSignerName,
    int StepsDone,
    int StepsTotal,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? WaitingSinceUtc,
    DateTimeOffset? ApprovedAtUtc,
    DateTimeOffset? IssuedAtUtc,
    string? IssuedNumber,
    DateOnly? IssuedDate,
    bool NeedsMe);

public sealed record DocStepDto(
    Guid Id,
    int Round,
    int Order,
    Guid SignerUserId,
    string SignerName,
    string? SignerTitle,
    DocStepStatus Status,
    DateTimeOffset? ReceivedAtUtc,
    DateTimeOffset? DecidedAtUtc,
    string? Comment,
    bool CanAttach);

public sealed record DocFileDto(
    Guid Id,
    DocFileKind Kind,
    int Round,
    Guid? StepId,
    string FileName,
    long SizeBytes,
    string UploadedByName,
    DateTimeOffset UploadedAtUtc,
    bool CanRemove);

public sealed record DocEventDto(DocEventKind Kind, int Round, string? Note, string ByName, DateTimeOffset AtUtc);

/// <summary>Việc người đang xem được làm trên hồ sơ lúc này.</summary>
public sealed record DocCapabilitiesDto(
    bool Accept,
    bool Edit,
    bool EditDueDate,
    bool AddDraft,
    bool Submit,
    bool Withdraw,
    bool Decide,
    bool AddIssued,
    bool Issue,
    bool Cancel);

/// <summary>Hồ sơ đầy đủ: thông tin, các bước ký của mọi lần trình, file, nhật ký, việc được làm.</summary>
public sealed record DocDetailDto(
    DocListItemDto Info,
    string? Summary,
    Guid DrafterUserId,
    Guid? RequestedByUserId,
    DateTimeOffset? AcceptedAtUtc,
    DateTimeOffset? FirstSubmittedAtUtc,
    string? IssuedByName,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByName,
    string? CancelReason,
    IReadOnlyList<DocStepDto> Steps,
    IReadOnlyList<DocFileDto> Files,
    IReadOnlyList<DocEventDto> Events,
    DocCapabilitiesDto Can);

/// <summary>Số hồ sơ chờ tôi xử lý (hiện trên menu) và việc tôi được làm trong phân hệ.</summary>
public sealed record DocSummaryDto(int Todo, bool CanAssign, bool CanIssue, bool CanSeeAll);

/// <summary>Lập hồ sơ: <paramref name="DrafterUserId"/> trống là tự soạn; có là giao người đó soạn (cần quyền giao, bắt buộc có hạn).</summary>
public sealed record SaveDocRequest(string? Title, DocType DocType, string? Summary, DateOnly? DueDate, Guid? DrafterUserId = null);

/// <summary>Trình ký: người ký theo thứ tự, lời trình.</summary>
public sealed record SubmitDocRequest(IReadOnlyList<Guid>? SignerUserIds, string? Note);

/// <summary>Ý kiến khi đồng ý, trả lại; lý do khi rút, hủy.</summary>
public sealed record DocNoteRequest(string? Note);

public sealed record IssueDocRequest(string? Number, DateOnly? IssuedDate);

public sealed record StartDocUploadRequest(string? FileName, long Size, DocFileKind Kind, Guid? StepId = null);

/// <summary>Lượt tải: gửi lần lượt <paramref name="ChunkCount"/> phần, mỗi phần đúng <paramref name="ChunkBytes"/> byte (phần cuối ít hơn).</summary>
public sealed record DocUploadDto(Guid UploadId, int ChunkBytes, int ChunkCount);

public sealed record DocUploadChunkRequest(string? Content);

public sealed record DocDownload(byte[] Content, string ContentType, string FileName);
