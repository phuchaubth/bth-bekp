using Consent.Application.Abstractions;
using Consent.Application.Notifications;
using Consent.Domain.Notifications;

namespace Consent.Application.Tests.Fakes;

internal sealed class InMemoryPushSubscriptionRepository(InMemoryStore store) : IPushSubscriptionRepository
{
    public Task<PushSubscription?> GetByEndpointAsync(string endpoint, CancellationToken cancellationToken) =>
        Task.FromResult(store.PushSubscriptions.Find(s => s.Endpoint == endpoint));

    public Task<IReadOnlyList<PushSubscription>> ListByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PushSubscription>>([.. store.PushSubscriptions.Where(s => s.UserId == userId).OrderByDescending(s => s.UpdatedAtUtc)]);

    public Task<IReadOnlyList<PushSubscription>> ListForActiveUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PushSubscription>>(
            [.. store.PushSubscriptions.Where(s => userIds.Contains(s.UserId) && store.Users.Any(u => u.Id == s.UserId && u.IsActive && !u.IsDeleted))]);

    public void Add(PushSubscription subscription) => store.PushSubscriptions.Add(subscription);

    public void Remove(PushSubscription subscription) => store.PushSubscriptions.Remove(subscription);
}

/// <summary>Dịch vụ gửi thông báo giả: chỉ nhận địa chỉ của dịch vụ thông báo giả lập, trả kết quả theo địa chỉ.</summary>
internal sealed class FakePushSender : IPushSender
{
    public const string AllowedPrefix = "https://push.gia-lap.example/";

    public bool IsEnabled { get; set; } = true;

    public string? PublicKey => IsEnabled ? "khoa-cong-khai-gia-lap" : null;

    /// <summary>Kết quả gửi theo địa chỉ; không có thì <see cref="PushSendStatus.Sent"/>.</summary>
    public Dictionary<string, PushSendStatus> Results { get; } = [];

    public HashSet<string> Throwing { get; } = [];

    public List<(PushTarget Target, PushPayload Payload)> Sent { get; } = [];

    public bool IsAllowedEndpoint(string endpoint) => endpoint.StartsWith(AllowedPrefix, StringComparison.Ordinal);

    public Task<PushSendStatus> SendAsync(PushTarget target, PushPayload payload, CancellationToken cancellationToken)
    {
        if (Throwing.Contains(target.Endpoint))
        {
            throw new InvalidOperationException("lỗi gửi (giả lập)");
        }

        lock (Sent)
        {
            Sent.Add((target, payload));
        }

        return Task.FromResult(Results.TryGetValue(target.Endpoint, out var status) ? status : PushSendStatus.Sent);
    }
}

internal sealed class FakePushBadges : IPushBadgeSource
{
    public Dictionary<Guid, int> Counts { get; } = [];

    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Counts[userId]);
}
