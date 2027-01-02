using Consent.Domain.SigningTimes;

namespace Consent.Application.SigningTimes;

public sealed record CreateSigningTimeRequest(SigningTimeSubject Subject, Guid SubjectId, DateTimeOffset ProposedAt, string? Reason);

/// <param name="Reason">Lý do không duyệt (bắt buộc), hoặc ý kiến khi duyệt (không bắt buộc, quyết định 178).</param>
public sealed record DecideSigningTimeRequest(bool Approve, string? Reason);

public sealed record SigningTimeDto(
    Guid Id,
    SigningTimeSubject Subject,
    Guid SubjectId,
    string SubjectNumber,
    string SubjectTitle,
    string StepLabel,
    string DepartmentName,
    string RequestedByName,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset ProposedAtUtc,
    DateTimeOffset EarliestAtUtc,
    string Reason,
    SigningTimeStatus Status,
    string? DepartmentDecidedByName,
    DateTimeOffset? DepartmentDecidedAtUtc,
    string? DepartmentNote,
    string? PlanningDecidedByName,
    DateTimeOffset? PlanningDecidedAtUtc,
    string? PlanningNote,
    string? RejectReason,
    DateTimeOffset? UsedAtUtc,
    bool CanDecide,
    bool CanWithdraw);

/// <summary>
/// Đề xuất thời gian ký của một phiếu. <paramref name="Current"/>: đề xuất còn hiệu lực của người đang đăng nhập;
/// <paramref name="EarliestAtUtc"/> chỉ có khi người đang đăng nhập đang đến lượt ký; <paramref name="Limit"/> có thêm khi bệnh viện đặt hạn ký.
/// <paramref name="OrderIssue"/>: ký lúc này là sai thứ tự thời gian; <paramref name="OrderBlocks"/>: phải được duyệt mới ký được.
/// </summary>
public sealed record SubjectSigningTimesDto(
    bool CanPropose, DateTimeOffset? EarliestAtUtc, SigningTimeDto? Current, IReadOnlyList<SigningTimeDto> Items, int BackdateMinutes, SigningLimitDto? Limit,
    string? OrderIssue, bool OrderBlocks);

/// <summary>
/// Hạn ký của phiếu (quyết định 178). <paramref name="Blocked"/>: đã quá hạn và chưa được duyệt nên chưa ký được. <paramref name="Overdue"/>
/// mà chưa <paramref name="Blocked"/>: mới tính tạm theo lúc lập phiếu, lúc ký chọn lượt tiếp nhận mới biết chắc.
/// </summary>
public sealed record SigningLimitDto(int Minutes, DateTimeOffset StartAtUtc, bool FromEncounter, DateTimeOffset DeadlineAtUtc, bool Overdue, bool Blocked);

/// <summary>Nhắn người duyệt qua Trao đổi nội bộ (quyết định 182).</summary>
public interface ISigningTimeChat
{
    /// <summary>Trả về những người đã được nhắn; Trao đổi nội bộ đang tắt thì rỗng.</summary>
    Task<IReadOnlySet<Guid>> NotifyApproversAsync(SigningTimeRequest request, CancellationToken cancellationToken);
}

public interface ISigningTimeRepository
{
    void Add(SigningTimeRequest request);

    Task<SigningTimeRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Đề xuất còn hiệu lực của một người trên một phiếu (nhiều nhất một).</summary>
    Task<SigningTimeRequest?> FindOpenAsync(Guid subjectId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Mọi đề xuất của một phiếu, mới nhất trước.</summary>
    Task<IReadOnlyList<SigningTimeRequest>> ListBySubjectAsync(Guid subjectId, CancellationToken cancellationToken);

    /// <summary>
    /// Đề xuất mới nhất trước. <paramref name="departmentIds"/> <c>null</c> là mọi khoa/phòng;
    /// <paramref name="pending"/>: chỉ đề xuất đang chờ duyệt, hoặc chỉ đề xuất không còn chờ.
    /// </summary>
    Task<IReadOnlyList<SigningTimeRequest>> ListAsync(
        IReadOnlyList<Guid>? departmentIds, bool pending, int take, CancellationToken cancellationToken);
}
