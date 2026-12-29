using Consent.Application.SigningTimes;
using Consent.Domain.SigningTimes;

namespace Consent.Application.Tests.Fakes;

internal sealed class InMemorySigningTimeRepository(InMemoryStore store) : ISigningTimeRepository
{
    public void Add(SigningTimeRequest request) => store.SigningTimeRequests.Add(request);

    public Task<SigningTimeRequest?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.SigningTimeRequests.Find(r => r.Id == id));

    public Task<SigningTimeRequest?> FindOpenAsync(Guid subjectId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(store.SigningTimeRequests.Find(r => r.SubjectId == subjectId && r.RequestedByUserId == userId && r.IsOpen));

    public Task<IReadOnlyList<SigningTimeRequest>> ListBySubjectAsync(Guid subjectId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SigningTimeRequest>>(
            [.. store.SigningTimeRequests.Where(r => r.SubjectId == subjectId).OrderByDescending(r => r.RequestedAtUtc)]);

    public Task<IReadOnlyList<SigningTimeRequest>> ListAsync(
        IReadOnlyList<Guid>? departmentIds, bool pending, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SigningTimeRequest>>(
            [.. store.SigningTimeRequests
                .Where(r => (departmentIds is null || departmentIds.Contains(r.DepartmentId)) && r.IsPending == pending)
                .OrderByDescending(r => r.RequestedAtUtc)
                .Take(take)]);
}

/// <summary>Trao đổi nội bộ giả lập: <see cref="Reaches"/> là những người nhắn được.</summary>
internal sealed class FakeSigningTimeChat : ISigningTimeChat
{
    public HashSet<Guid> Reaches { get; } = [];

    public List<SigningTimeStatus> Notified { get; } = [];

    public Task<IReadOnlySet<Guid>> NotifyApproversAsync(SigningTimeRequest request, CancellationToken cancellationToken)
    {
        Notified.Add(request.Status);
        return Task.FromResult<IReadOnlySet<Guid>>(Reaches);
    }
}
