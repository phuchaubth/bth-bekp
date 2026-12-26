using Consent.Application.Abstractions;
using Consent.Application.Notifications;

namespace Consent.Application.Chat;

/// <summary>Số trên biểu tượng phần mềm là số tin Trao đổi nội bộ chưa đọc, như số ở nút trong phần mềm (quyết định 150).</summary>
public sealed class ChatPushBadge(IChatRepository chat, IClock clock) : IPushBadgeSource
{
    public async Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        (await chat.CountUnreadAsync(userId, clock.UtcNow, cancellationToken).ConfigureAwait(false)).Total;
}
