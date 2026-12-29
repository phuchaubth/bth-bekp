using Consent.Domain.SigningTimes;

namespace Consent.Application.SigningTimes;

public sealed record CreateSigningTimeRequest(SigningTimeSubject Subject, Guid SubjectId, DateTimeOffset ProposedAt, string? Reason);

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
    string? PlanningDecidedByName,
    DateTimeOffset? PlanningDecidedAtUtc,
    string? RejectReason,
    DateTimeOffset? UsedAtUtc,
    bool CanDecide,
    bool CanWithdraw);

/// <summary>
/// Đề xuất thời gian ký của một phiếu. <paramref name="Current"/>: đề xuất còn hiệu lực của người đang đăng nhập;
/// <paramref name="EarliestAtUtc"/> chỉ có khi người đang đăng nhập đang đến lượt ký.
/// </summary>
public sealed record SubjectSigningTimesDto(
    bool CanPropose, DateTimeOffset? EarliestAtUtc, SigningTimeDto? Current, IReadOnlyList<SigningTimeDto> Items);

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
