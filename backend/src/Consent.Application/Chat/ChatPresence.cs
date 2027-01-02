using System.Collections.Concurrent;

namespace Consent.Application.Chat;

/// <summary>
/// Ai đang mở cuộc trò chuyện nào (chỉ trong bộ nhớ). Người đang xem thấy tin ngay trên màn hình nên không gửi thêm thông báo đẩy từng
/// tin. Mất khi khởi động lại dịch vụ: nhiều nhất là thêm một thông báo.
/// </summary>
public sealed class ChatPresence
{
    /// <summary>Màn hình đang mở hỏi tin khoảng 3 giây một lần.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Guid, (Guid ConversationId, DateTimeOffset AtUtc)> _seen = new();

    public void Seen(Guid userId, Guid conversationId, DateTimeOffset nowUtc) => _seen[userId] = (conversationId, nowUtc);

    public bool IsViewing(Guid userId, Guid conversationId, DateTimeOffset nowUtc) =>
        _seen.TryGetValue(userId, out var seen) && seen.ConversationId == conversationId && nowUtc - seen.AtUtc < Window;
}
