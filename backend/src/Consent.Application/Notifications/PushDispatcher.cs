using Consent.Application.Abstractions;

namespace Consent.Application.Notifications;

/// <summary>Số trình duyệt đã gửi được, bỏ (đã hủy hoặc lỗi quá nhiều lần), gửi lỗi trong một lần gửi.</summary>
public sealed record PushDispatchResult(int Sent, int Removed, int Failed);

/// <summary>
/// Gửi một thông báo tới mọi trình duyệt của các tài khoản nhận có chọn loại đó (quyết định 98). Địa chỉ dịch vụ thông báo báo không còn
/// (404, 410) thì bỏ ngay; lỗi tạm thời đếm số lần, quá <see cref="Domain.Notifications.PushSubscription.MaxFailures"/> lần liên tiếp thì bỏ.
/// </summary>
public sealed class PushDispatcher(IPushSubscriptionRepository subscriptions, IPushSender sender, IUnitOfWork unitOfWork, IPushBadgeSource badges)
{
    /// <summary>Số yêu cầu gửi cùng lúc tới dịch vụ thông báo.</summary>
    public const int Parallelism = 8;

    public async Task<PushDispatchResult> DispatchAsync(PushDispatch dispatch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        if (!sender.IsEnabled)
        {
            return new PushDispatchResult(0, 0, 0);
        }

        var targets = (await subscriptions.ListForActiveUsersAsync(dispatch.UserIds, cancellationToken).ConfigureAwait(false))
            .Where(s => s.Wants(dispatch.Payload.Topic))
            .ToList();
        if (targets.Count == 0)
        {
            return new PushDispatchResult(0, 0, 0);
        }

        var payloads = await PayloadsAsync(dispatch.Payload, targets.Select(t => t.UserId), cancellationToken).ConfigureAwait(false);
        var statuses = new PushSendStatus[targets.Count];
        await Parallel.ForEachAsync(
                Enumerable.Range(0, targets.Count),
                new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
                async (i, ct) => statuses[i] = await SendSafeAsync(targets[i], payloads[targets[i].UserId], ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        int sent = 0, removed = 0, failed = 0;
        var changed = false;
        for (var i = 0; i < targets.Count; i++)
        {
            var subscription = targets[i];
            switch (statuses[i])
            {
                case PushSendStatus.Sent:
                    sent++;
                    if (subscription.FailureCount > 0)
                    {
                        subscription.RecordSuccess();
                        changed = true;
                    }

                    break;
                case PushSendStatus.Gone:
                    removed++;
                    subscriptions.Remove(subscription);
                    changed = true;
                    break;
                default:
                    failed++;
                    if (subscription.RecordFailure())
                    {
                        removed++;
                        subscriptions.Remove(subscription);
                    }

                    changed = true;
                    break;
            }
        }

        if (changed)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new PushDispatchResult(sent, removed, failed);
    }

    /// <summary>Nội dung gửi từng người: tin Trao đổi nội bộ kèm số tin chưa đọc của chính người đó, đếm ngay trước khi gửi.</summary>
    private async Task<Dictionary<Guid, PushPayload>> PayloadsAsync(PushPayload payload, IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, PushPayload>();
        foreach (var userId in userIds.Distinct())
        {
            result[userId] = payload.Topic == Domain.Notifications.PushTopics.Chat
                ? payload with { Badge = await badges.CountAsync(userId, cancellationToken).ConfigureAwait(false) }
                : payload;
        }

        return result;
    }

    private async Task<PushSendStatus> SendSafeAsync(
        Domain.Notifications.PushSubscription subscription, PushPayload payload, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.SendAsync(PushTarget.Of(subscription), payload, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return PushSendStatus.Failed;
        }
    }
}
