using Consent.Domain.Chat;

namespace Consent.Application.Chat;

/// <summary>Nhân viên nhìn từ Chat. <paramref name="Email"/> chỉ dùng trong máy chủ để dựng địa chỉ Teams.</summary>
public sealed record ChatPerson(Guid Id, string FullName, string? Title, string? DepartmentName, string? Email, bool CanChat, DateTimeOffset? BusyUntilUtc);

/// <param name="BusyUntilUtc">Có khi người này đang bật Không làm phiền.</param>
/// <param name="TeamsEmail">Có khi email của người này thuộc tên miền Teams đã cấu hình: giao diện hiện nút "Mở Teams".</param>
public sealed record ChatPersonDto(Guid Id, string FullName, string? Title, string? DepartmentName, string? TeamsEmail, bool CanChat, DateTimeOffset? BusyUntilUtc);

/// <param name="AllowReveal">Người gửi được chọn "Che, cho mở xem".</param>
/// <param name="Priority">Số tin ưu tiên chưa đọc gửi trong khoảng thời gian còn nhắc lại: phần mềm đang mở thì kêu chuông.</param>
public sealed record ChatStatusDto(bool Enabled, int Unread, int Priority, bool AllowReveal);

public sealed record ChatPreview(Guid SenderId, string? Text, bool HasImage, bool Recalled);

/// <summary>Cuộc trò chuyện trong danh sách của một người, đọc từ kho dữ liệu.</summary>
public sealed record ChatConversationRow(
    Guid Id,
    ChatConversationKind Kind,
    string? Name,
    Guid? DepartmentId,
    Guid? OtherUserId,
    ChatPreview? Last,
    DateTimeOffset LastActivityAtUtc,
    int Unread,
    bool HasPriority,
    bool IsAdmin);

public sealed record ChatConversationDto(
    Guid Id,
    ChatConversationKind Kind,
    string Title,
    ChatPersonDto? Other,
    string? LastText,
    DateTimeOffset LastActivityAtUtc,
    int Unread,
    bool HasPriority,
    bool CanManage);

/// <param name="RevealUntilUtc">Có khi còn mở được phần che của hình (nhập lại mật khẩu).</param>
public sealed record ChatMessageDto(
    Guid Id, long Sequence, Guid SenderId, string SenderName, string? Text, Guid? ImageId, DateTimeOffset SentAtUtc, bool Recalled,
    bool Priority, bool Forwarded, DateTimeOffset? RevealUntilUtc);

/// <param name="FromSequence">Người vào nhóm sau tin số này: không tính vào số người đã đọc của các tin trước đó.</param>
public sealed record ChatReaderDto(Guid UserId, string FullName, long LastReadSequence, long FromSequence);

/// <param name="Messages"><c>null</c> khi không có gì mới so với phiên bản máy trạm đang giữ.</param>
public sealed record ChatThreadDto(long Version, IReadOnlyList<ChatMessageDto>? Messages, bool HasMore, IReadOnlyList<ChatReaderDto> Readers);

public sealed record ChatMemberDto(ChatPersonDto Person, bool IsAdmin);

/// <param name="Original">Hình gốc chưa che, chỉ gửi khi người gửi chọn "Che, cho mở xem".</param>
public sealed record SendChatMessageRequest(Guid ClientId, string? Text, string? Image, bool Priority = false, string? Original = null);

public sealed record RevealChatImageRequest(string? Password);

/// <summary>Ai đã mở phần che, mấy lần, lần cuối lúc nào.</summary>
public sealed record ChatRevealDto(string FullName, int Count, DateTimeOffset LastAtUtc);

public sealed record ForwardChatMessageRequest(Guid ClientId, Guid TargetId);

public sealed record ChatPreferenceDto(DateTimeOffset? BusyUntilUtc, IReadOnlyList<string> QuickReplies);

/// <param name="Hours">Bật Không làm phiền trong mấy giờ; <c>null</c> là tắt.</param>
public sealed record SetChatBusyRequest(int? Hours);

/// <param name="Replies"><c>null</c>: dùng lại các câu có sẵn.</param>
public sealed record SetChatQuickRepliesRequest(IReadOnlyList<string>? Replies);

public sealed record CreateChatGroupRequest(string? Name, IReadOnlyList<Guid>? MemberIds);

public sealed record RenameChatGroupRequest(string? Name);

public sealed record AddChatMembersRequest(IReadOnlyList<Guid>? MemberIds);

public sealed record MarkChatReadRequest(long Sequence);

public sealed record ChatIdDto(Guid Id);

public sealed record ChatImageFile(byte[] Content, string ContentType);

/// <summary>Quyền của một người trong một cuộc trò chuyện tại thời điểm hỏi.</summary>
public sealed record ChatAccess(ChatConversation Conversation, bool IsAdmin, long FromSequence);

/// <summary>Tin vừa ghi: số tin và người nào trước đó không còn tin chưa đọc (chỉ báo đẩy cho những người này, tránh báo dồn dập).</summary>
public sealed record ChatAppended(long Sequence, bool Duplicate);

/// <summary>Nội dung cần ghi thành một tin.</summary>
public sealed record ChatDraft(Guid ClientId, string? Text, ChatImageFile? Image, bool IsPriority, bool IsForwarded, ChatImageFile? Original = null);

public interface IChatRepository
{
    /// <summary>Tạo nhóm khoa và dòng "đã đọc" còn thiếu cho các khoa/phòng của người này.</summary>
    Task EnsureDepartmentsAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Số tin chưa đọc, và trong đó số tin ưu tiên gửi sau <paramref name="prioritySinceUtc"/>.</summary>
    Task<(int Total, int Priority)> CountUnreadAsync(Guid userId, DateTimeOffset prioritySinceUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatConversationRow>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary><c>null</c> khi không có cuộc trò chuyện này hoặc người này không ở trong đó.</summary>
    Task<ChatAccess?> FindAccessAsync(Guid conversationId, Guid userId, CancellationToken cancellationToken);

    Task<Guid> GetOrCreateDirectAsync(Guid userId, Guid otherId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Các tin mới nhất người này được xem, tin cũ trước.</summary>
    Task<IReadOnlyList<ChatMessage>> ListMessagesAsync(Guid conversationId, long fromSequence, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatReaderDto>> ListReadersAsync(ChatConversation conversation, CancellationToken cancellationToken);

    /// <summary>Đánh số và ghi tin trong một giao dịch; hai người gửi cùng lúc thì tin vẫn theo đúng thứ tự.</summary>
    Task<ChatAppended> AppendAsync(
        Guid conversationId, Guid senderId, ChatDraft draft, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Tin chưa thu hồi trong cuộc trò chuyện này; <c>null</c> khi không có.</summary>
    Task<ChatMessage?> FindMessageAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken);

    /// <summary>Người đang có tin ưu tiên chưa đọc gửi trong khoảng này.</summary>
    Task<IReadOnlyList<Guid>> ListWaitingPriorityAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task<ChatPreference?> FindPreferenceAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Trong các người này, ai đang bật Không làm phiền.</summary>
    Task<IReadOnlyList<Guid>> ListBusyAsync(IReadOnlyCollection<Guid> userIds, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    void Add(ChatPreference preference);

    /// <summary>Người đang ở trong cuộc trò chuyện, chưa kể người gửi, đã đọc hết các tin trước <paramref name="sequence"/>.</summary>
    Task<IReadOnlyList<Guid>> ListCaughtUpAsync(ChatConversation conversation, long sequence, Guid exceptUserId, CancellationToken cancellationToken);

    Task MarkReadAsync(Guid conversationId, Guid userId, long sequence, CancellationToken cancellationToken);

    /// <summary>Thu hồi tin của chính người này; <c>false</c> khi không có tin đó.</summary>
    Task<bool> RecallAsync(Guid conversationId, Guid messageId, Guid senderId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<ChatImage?> GetImageAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Hình gốc còn hạn giữ.</summary>
    Task<ChatImageOriginal?> GetOriginalAsync(Guid imageId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<ChatImageReveal?> FindRevealAsync(Guid imageId, Guid userId, CancellationToken cancellationToken);

    void Add(ChatImageReveal reveal);

    Task<IReadOnlyList<ChatRevealDto>> ListRevealsAsync(Guid imageId, CancellationToken cancellationToken);

    /// <summary>Xóa hình gốc hết hạn giữ.</summary>
    Task PurgeOriginalsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<(ChatPerson Person, bool IsAdmin)>> ListMembersAsync(ChatConversation conversation, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatMember>> ListMemberRowsAsync(Guid conversationId, CancellationToken cancellationToken);

    /// <summary>Nhân viên đang sử dụng: không có tài khoản đơn vị gửi mẫu, kiosk, màn hình.</summary>
    Task<IReadOnlyList<ChatPerson>> SearchStaffAsync(string? text, Guid exceptUserId, int take, CancellationToken cancellationToken);

    /// <summary>Thông tin các tài khoản, kể cả tài khoản đã ngưng (để hiện tên trên tin cũ).</summary>
    Task<IReadOnlyList<ChatPerson>> ListPeopleAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    void Add(ChatConversation conversation);

    void Add(ChatMember member);

    void Remove(ChatMember member);

    /// <summary>Xóa tin, hình gửi trước <paramref name="beforeUtc"/>; trả về số tin đã xóa.</summary>
    Task<int> PurgeAsync(DateTimeOffset beforeUtc, CancellationToken cancellationToken);
}
