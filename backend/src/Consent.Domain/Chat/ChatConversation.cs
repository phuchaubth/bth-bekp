using Consent.Domain.Common;

namespace Consent.Domain.Chat;

/// <summary>Loại cuộc trò chuyện nội bộ (quyết định 145).</summary>
public enum ChatConversationKind
{
    /// <summary>Hai người nhắn riêng.</summary>
    Direct,

    /// <summary>Nhóm do nhân viên tạo, có danh sách thành viên.</summary>
    Group,

    /// <summary>Nhóm có sẵn của một khoa/phòng: thành viên là nhân viên đang thuộc khoa/phòng đó, đổi khoa thì tự đổi theo.</summary>
    Department,
}

/// <summary>
/// Một cuộc trò chuyện nội bộ (quyết định 145). <see cref="LastSequence"/> đánh số tin trong cuộc trò chuyện; <see cref="Version"/> tăng
/// khi có tin mới hoặc thu hồi tin, để màn hình đang mở chỉ tải lại khi có thay đổi. Hai số này do kho dữ liệu tăng trong một giao dịch.
/// </summary>
public sealed class ChatConversation : Entity
{
    public const int NameMaxLength = 100;
    public const int DirectKeyLength = 65;

    /// <summary>Số thành viên tối đa của một nhóm tự tạo, tính cả người tạo.</summary>
    public const int MaxMembers = 200;

    private ChatConversation(Guid id)
        : base(id)
    {
    }

    public ChatConversationKind Kind { get; private set; }

    /// <summary>Tên nhóm tự tạo; nhắn riêng và nhóm khoa lấy tên người, tên khoa.</summary>
    public string? Name { get; private set; }

    /// <summary>Khóa của cặp hai người (<see cref="DirectKeyOf"/>): mỗi cặp chỉ có một cuộc trò chuyện.</summary>
    public string? DirectKey { get; private set; }

    public Guid? DepartmentId { get; private set; }

    /// <summary>Mở ra từ một lần gọi nhóm cấp cứu (quyết định 152); hết hạn lưu tin thì xóa cả cuộc trò chuyện.</summary>
    public bool IsEmergency { get; private set; }

    public long LastSequence { get; private set; }

    public long Version { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset LastActivityAtUtc { get; private set; }

    public static ChatConversation CreateGroup(string name, DateTimeOffset nowUtc) =>
        new(Guid.CreateVersion7())
        {
            Kind = ChatConversationKind.Group,
            Name = RequireName(name),
            CreatedAtUtc = nowUtc,
            LastActivityAtUtc = nowUtc,
        };

    /// <summary>Cuộc trò chuyện của một lần gọi nhóm cấp cứu. Mã do máy người gọi sinh: bấm hai lần, mất mạng gửi lại thì vẫn là một.</summary>
    public static ChatConversation CreateEmergency(Guid id, string name, DateTimeOffset nowUtc) =>
        new(id)
        {
            Kind = ChatConversationKind.Group,
            Name = RequireName(name),
            IsEmergency = true,
            CreatedAtUtc = nowUtc,
            LastActivityAtUtc = nowUtc,
        };

    public void Rename(string name) => Name = RequireName(name);

    /// <summary>Khóa giống nhau dù ai là người mở trước.</summary>
    public static string DirectKeyOf(Guid a, Guid b)
    {
        if (a == b || a == Guid.Empty || b == Guid.Empty)
        {
            throw new DomainException("Nhắn riêng cần hai người khác nhau.");
        }

        var (first, second) = string.CompareOrdinal(a.ToString("N"), b.ToString("N")) < 0 ? (a, b) : (b, a);
        return $"{first:N}:{second:N}";
    }

    private static string RequireName(string name)
    {
        var value = (name ?? string.Empty).Trim();
        return value.Length is 0 or > NameMaxLength
            ? throw new DomainException($"Tên nhóm phải có từ 1 đến {NameMaxLength} ký tự.")
            : value;
    }
}

/// <summary>
/// Thành viên cuộc trò chuyện và tin đã đọc. Với nhóm khoa thì dòng này chỉ ghi tin đã đọc: ai được xem do khoa/phòng của tài khoản
/// quyết định.
/// </summary>
public sealed class ChatMember
{
    private ChatMember()
    {
    }

    public Guid ConversationId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Người quản lý nhóm: đổi tên, thêm, bớt thành viên.</summary>
    public bool IsAdmin { get; private set; }

    public DateTimeOffset JoinedAtUtc { get; private set; }

    /// <summary>Chỉ xem được tin sau số này: người vào nhóm sau không xem tin trước lúc vào.</summary>
    public long FromSequence { get; private set; }

    public long LastReadSequence { get; private set; }

    public static ChatMember Create(Guid conversationId, Guid userId, bool isAdmin, long fromSequence, DateTimeOffset nowUtc) =>
        new()
        {
            ConversationId = conversationId,
            UserId = userId,
            IsAdmin = isAdmin,
            FromSequence = fromSequence,
            LastReadSequence = fromSequence,
            JoinedAtUtc = nowUtc,
        };

    public void MakeAdmin() => IsAdmin = true;
}

/// <summary>Một tin nhắn. Chữ và hình lưu dạng mã hóa; thu hồi thì xóa hẳn nội dung, chỉ còn dấu vết "đã thu hồi".</summary>
public sealed class ChatMessage : Entity
{
    public const int TextMaxLength = 4000;

    /// <summary>Bước tự chuyển cuối cùng: Trưởng khoa.</summary>
    public const int LastEscalationStep = 2;

    private ChatMessage(Guid id)
        : base(id)
    {
    }

    public Guid ConversationId { get; private set; }

    public long Sequence { get; private set; }

    public Guid SenderId { get; private set; }

    /// <summary>Mã do máy người gửi sinh: gửi lại vì mất mạng thì không thành hai tin.</summary>
    public Guid ClientId { get; private set; }

    [SensitiveData]
    public string? Text { get; private set; }

    public Guid? ImageId { get; private set; }

    /// <summary>Tin ưu tiên: tô đỏ, đứng đầu danh sách, nhắc lại tới khi đọc.</summary>
    public bool IsPriority { get; private set; }

    /// <summary>Tin chuyển tiếp từ cuộc trò chuyện khác (không ghi của ai).</summary>
    public bool IsForwarded { get; private set; }

    /// <summary>
    /// Tin gốc: đã tự chuyển tới bước nào (0 chưa, 1 người trực còn lại, 2 Trưởng khoa, hết bước). Bản chuyển: do bước nào tạo ra.
    /// </summary>
    public int EscalationStep { get; private set; }

    public DateTimeOffset? EscalatedAtUtc { get; private set; }

    /// <summary>Có khi tin này do phần mềm tự chuyển từ một tin ưu tiên chưa ai đọc (quyết định 152): mã tin gốc.</summary>
    public Guid? EscalatedFromId { get; private set; }

    /// <summary>Tin này trả lời tin nào trong cùng cuộc trò chuyện (quyết định 154). Chỉ giữ mã: tin gốc thu hồi, xóa thì đoạn trích mất theo.</summary>
    public Guid? ReplyToId { get; private set; }

    /// <summary>
    /// Có khi tin do phần mềm tự gửi cho một lần báo kết quả nguy cấp (quyết định 156). Hồ sơ được nhận, trả lại hoặc hủy thì tin thôi ưu tiên.
    /// </summary>
    public Guid? CriticalNotificationId { get; private set; }

    /// <summary>Có khi phần mềm tự nhắc bác sĩ (quyết định 181) hoặc điều dưỡng (quyết định 184) làm phiếu nhận định: mã lần nhắc ở một trong hai bảng.</summary>
    public Guid? ExaminationAlertId { get; private set; }

    /// <summary>Có khi phần mềm tự nhắn người duyệt thời gian ký (quyết định 182).</summary>
    public Guid? SigningTimeRequestId { get; private set; }

    /// <summary>Có khi người gửi cho mở phần che của hình: tới lúc này thì hình gốc bị xóa.</summary>
    public DateTimeOffset? RevealUntilUtc { get; private set; }

    public DateTimeOffset SentAtUtc { get; private set; }

    public DateTimeOffset? RecalledAtUtc { get; private set; }

    public static ChatMessage Create(
        Guid conversationId, long sequence, Guid senderId, Guid clientId, string? text, Guid? imageId, bool isPriority, bool isForwarded,
        DateTimeOffset? revealUntilUtc, DateTimeOffset nowUtc, Guid? escalatedFromId = null, int escalationStep = 0,
        Guid? replyToId = null, Guid? criticalNotificationId = null, Guid? examinationAlertId = null,
        Guid? signingTimeRequestId = null)
    {
        if (string.IsNullOrWhiteSpace(text) && imageId is null)
        {
            throw new DomainException("Tin nhắn không có nội dung.");
        }

        return new ChatMessage(Guid.CreateVersion7())
        {
            ConversationId = conversationId,
            Sequence = sequence,
            SenderId = senderId,
            ClientId = clientId,
            Text = string.IsNullOrWhiteSpace(text) ? null : text,
            ImageId = imageId,
            IsPriority = isPriority,
            IsForwarded = isForwarded,
            RevealUntilUtc = imageId is null ? null : revealUntilUtc,
            EscalatedFromId = escalatedFromId,
            EscalationStep = escalationStep,
            ReplyToId = replyToId,
            CriticalNotificationId = criticalNotificationId,
            ExaminationAlertId = examinationAlertId,
            SigningTimeRequestId = signingTimeRequestId,
            SentAtUtc = nowUtc,
        };
    }

    public void Recall(DateTimeOffset nowUtc)
    {
        Text = null;
        ImageId = null;
        RevealUntilUtc = null;
        RecalledAtUtc = nowUtc;
    }
}

/// <summary>Lựa chọn riêng của một người trong Chat: không làm phiền tới lúc nào, các câu trả lời nhanh.</summary>
public sealed class ChatPreference
{
    public const int MaxQuickReplies = 5;
    public const int QuickReplyMaxLength = 100;

    private ChatPreference()
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>Đang bận tới lúc này: không báo đẩy tin thường, người khác thấy trước khi nhắn. Tin ưu tiên vẫn báo.</summary>
    public DateTimeOffset? BusyUntilUtc { get; private set; }

    /// <summary>Mỗi dòng một câu; <c>null</c> thì dùng các câu có sẵn.</summary>
    [SensitiveData]
    public string? QuickReplies { get; private set; }

    public static ChatPreference Create(Guid userId) => new() { UserId = userId };

    public void SetBusy(DateTimeOffset? untilUtc) => BusyUntilUtc = untilUtc;

    public void SetQuickReplies(IReadOnlyList<string>? replies) => QuickReplies = replies is null ? null : string.Join('\n', replies);
}

/// <summary>Hình trong tin nhắn (PNG, JPG), lưu dạng mã hóa.</summary>
public sealed class ChatImage : Entity
{
    private ChatImage(Guid id)
        : base(id)
    {
    }

    public Guid ConversationId { get; private set; }

    /// <summary>Số của tin có hình này, để người vào nhóm sau không xem được hình cũ.</summary>
    public long Sequence { get; private set; }

    public string ContentType { get; private set; } = string.Empty;

    [SensitiveData]
    public byte[] Content { get; private set; } = [];

    public DateTimeOffset SentAtUtc { get; private set; }

    public static ChatImage Create(Guid conversationId, long sequence, string contentType, byte[] content, DateTimeOffset nowUtc) =>
        new(Guid.CreateVersion7())
        {
            ConversationId = conversationId,
            Sequence = sequence,
            ContentType = contentType,
            Content = content,
            SentAtUtc = nowUtc,
        };
}

/// <summary>
/// Hình gốc (chưa che) khi người gửi chọn "Che, cho mở xem": để riêng khỏi hình đã che, mã hóa, chỉ giữ <see cref="KeepFor"/>. Thu hồi
/// hoặc xóa hình đã che thì mất theo.
/// </summary>
public sealed class ChatImageOriginal
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);

    private ChatImageOriginal()
    {
    }

    /// <summary>Hình đã che tương ứng.</summary>
    public Guid ImageId { get; private set; }

    public string ContentType { get; private set; } = string.Empty;

    [SensitiveData]
    public byte[] Content { get; private set; } = [];

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public static ChatImageOriginal Create(Guid imageId, string contentType, byte[] content, DateTimeOffset nowUtc) =>
        new() { ImageId = imageId, ContentType = contentType, Content = content, ExpiresAtUtc = nowUtc + KeepFor };
}

/// <summary>Một người đã mở phần che của một hình: để người gửi biết ai đã xem. Từng lần mở nằm trong nhật ký hệ thống.</summary>
public sealed class ChatImageReveal
{
    private ChatImageReveal()
    {
    }

    public Guid ImageId { get; private set; }

    public Guid UserId { get; private set; }

    public int Count { get; private set; }

    public DateTimeOffset LastAtUtc { get; private set; }

    public static ChatImageReveal Create(Guid imageId, Guid userId) => new() { ImageId = imageId, UserId = userId };

    public void Opened(DateTimeOffset nowUtc)
    {
        Count++;
        LastAtUtc = nowUtc;
    }
}
