using Consent.Application.Abstractions;
using Consent.Application.Notifications;

namespace Consent.Application.Chat;

/// <summary>
/// Tin riêng do phần mềm tự gửi, xử lý như tin nhắn thường (quyết định 182): không ưu tiên, báo lên điện thoại một câu chung, không báo người
/// đang mở đúng cuộc trò chuyện hoặc đang bật Không làm phiền.
/// </summary>
public sealed class ChatNotifier(IChatRepository chat, ChatPresence presence, PushNotifier push, IClock clock)
{
    public async Task SendAsync(Guid fromUserId, Guid toUserId, ChatDraft draft, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var direct = await chat.GetOrCreateDirectAsync(fromUserId, toUserId, now, cancellationToken).ConfigureAwait(false);
        var sent = await chat.AppendAsync(direct, fromUserId, draft, now, cancellationToken).ConfigureAwait(false);
        if (!sent.Duplicate
            && !presence.IsViewing(toUserId, direct, now)
            && (await chat.ListBusyAsync([toUserId], now, cancellationToken).ConfigureAwait(false)).Count == 0)
        {
            push.Notify(toUserId, ChatService.NormalPush);
        }
    }
}
