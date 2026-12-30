using Consent.Domain.Chat;
using Consent.Domain.SigningTimes;

namespace Consent.Application.Chat;

/// <summary>Nhân viên nhìn từ Chat. <paramref name="Email"/> chỉ dùng trong máy chủ để dựng địa chỉ Teams.</summary>
public sealed record ChatPerson(Guid Id, string FullName, string? Title, string? DepartmentName, string? Email, bool CanChat, DateTimeOffset? BusyUntilUtc);

/// <param name="BusyUntilUtc">Có khi người này đang bật Không làm phiền.</param>
/// <param name="TeamsEmail">Có khi email của người này thuộc tên miền Teams đã cấu hình: giao diện hiện nút "Mở Teams".</param>
public sealed record ChatPersonDto(Guid Id, string FullName, string? Title, string? DepartmentName, string? TeamsEmail, bool CanChat, DateTimeOffset? BusyUntilUtc);

/// <param name="AllowReveal">Người gửi được chọn "Che, cho mở xem".</param>
/// <param name="EscalateMinutes">Tin ưu tiên nhắn riêng chưa đọc sau mấy phút thì tự chuyển; 0 là không chuyển.</param>
/// <param name="Priority">Số tin ưu tiên chưa đọc gửi trong khoảng thời gian còn nhắc lại: phần mềm đang mở thì kêu chuông.</param>
public sealed record ChatStatusDto(bool Enabled, int Unread, int Priority, bool AllowReveal, int EscalateMinutes);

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
    bool IsAdmin,
    bool IsEmergency);

public sealed record ChatConversationDto(
    Guid Id,
    ChatConversationKind Kind,
    string Title,
    ChatPersonDto? Other,
    string? LastText,
    DateTimeOffset LastActivityAtUtc,
    int Unread,
    bool HasPriority,
    bool CanManage,
    bool IsEmergency);

/// <param name="Escalated">Tin do phần mềm tự chuyển vì người nhận trước chưa đọc.</param>
/// <param name="RevealUntilUtc">Có khi còn mở được phần che của hình (nhập lại mật khẩu).</param>
public sealed record ChatMessageDto(
    Guid Id, long Sequence, Guid SenderId, string SenderName, string? Text, Guid? ImageId, DateTimeOffset SentAtUtc, bool Recalled,
    bool Priority, bool Forwarded, DateTimeOffset? RevealUntilUtc, bool Escalated, ChatReplyDto? ReplyTo, ChatCriticalDto? Critical,
    ChatExaminationDto? Examination = null, SigningTimeStatus? SigningTime = null);

/// <summary>Lần báo kết quả nguy cấp của một tin tự gửi (quyết định 156) đang tới đâu, lấy từ hồ sơ lúc xem.</summary>
public enum ChatCriticalState
{
    Waiting,
    Received,
    Returned,
    Cancelled,
}

/// <param name="By">Người đã nhận, trả lại hoặc hủy.</param>
public sealed record ChatCriticalDto(Guid ResultId, ChatCriticalState State, string? By, DateTimeOffset? AtUtc);

/// <summary>Đoạn trích của tin được trả lời (quyết định 154), lấy từ tin gốc lúc xem.</summary>
/// <param name="Sequence"><c>null</c> khi tin gốc đã xóa hoặc người xem vào nhóm sau tin đó: không có tên người gửi, nội dung.</param>
public sealed record ChatReplyDto(long? Sequence, string? SenderName, string Text);

/// <param name="Text">Từ cần tìm; gửi trong thân yêu cầu để không nằm trong nhật ký truy cập của máy chủ web.</param>
public sealed record SearchChatRequest(string? Text);

/// <param name="MatchAt">Vị trí chữ tìm thấy trong <paramref name="Text"/>.</param>
/// <param name="OpenTake">Cần tải mấy tin mới nhất thì tới tin này; <c>null</c> khi quá xa, màn hình không tải tới được.</param>
public sealed record ChatFoundDto(Guid Id, long Sequence, string SenderName, DateTimeOffset SentAtUtc, string Text, int MatchAt, int? OpenTake);

/// <param name="HasMore">Còn tin khác có từ này.</param>
/// <param name="Complete"><c>false</c>: cuộc trò chuyện quá dài, chưa tìm tới các tin cũ nhất.</param>
public sealed record ChatSearchDto(IReadOnlyList<ChatFoundDto> Items, bool HasMore, bool Complete);

/// <summary>Một tin ưu tiên của mình đã tự chuyển tới đâu (quyết định 152).</summary>
/// <param name="Step">1: người trực còn lại; 2: Trưởng khoa, hết bước.</param>
public sealed record ChatEscalationDto(Guid MessageId, int Step, IReadOnlyList<ChatEscalatedPersonDto> People);

public sealed record ChatEscalatedPersonDto(string FullName, int Step, bool Read);

/// <summary>Tin ưu tiên nhắn riêng chưa ai đọc, còn bước để chuyển.</summary>
public sealed record ChatUnreadPriority(Guid MessageId, Guid SenderId, Guid RecipientId, int Step, DateTimeOffset WaitingSinceUtc);

/// <summary>Người đang trực theo một lịch trực đã duyệt.</summary>
public sealed record ChatOnDuty(Guid RosterId, Guid? DepartmentId, string? Title, Guid UserId, DateTimeOffset UntilUtc);

public sealed record ChatDutyPersonDto(ChatPersonDto Person, DateTimeOffset UntilUtc);

/// <param name="Title">Tên khoa/phòng, hoặc tên lịch trực toàn viện.</param>
public sealed record ChatDutyGroupDto(string Title, bool IsHospital, IReadOnlyList<ChatDutyPersonDto> People);

public sealed record ChatEmergencyTeamDto(Guid Id, string Name, int MemberCount);

/// <summary>Nhóm cấp cứu với người trong nhóm, cho trang cấu hình.</summary>
public sealed record ChatEmergencyTeamDetailDto(Guid Id, string Name, IReadOnlyList<ChatPersonDto> Members);

public sealed record SaveChatEmergencyTeamRequest(string? Name, IReadOnlyList<Guid>? MemberIds);

/// <param name="Place">Nơi cần hỗ trợ: gửi trong tin nhắn (mã hóa), không có trong thông báo đẩy.</param>
public sealed record CallChatEmergencyRequest(Guid ClientId, string? Place);

/// <param name="FromSequence">Người vào nhóm sau tin số này: không tính vào số người đã đọc của các tin trước đó.</param>
public sealed record ChatReaderDto(Guid UserId, string FullName, long LastReadSequence, long FromSequence);

/// <param name="Messages"><c>null</c> khi không có gì mới so với phiên bản máy trạm đang giữ.</param>
public sealed record ChatThreadDto(long Version, IReadOnlyList<ChatMessageDto>? Messages, bool HasMore, IReadOnlyList<ChatReaderDto> Readers,
    IReadOnlyList<ChatEscalationDto> Escalations);

public sealed record ChatMemberDto(ChatPersonDto Person, bool IsAdmin);

/// <param name="Original">Hình gốc chưa che, chỉ gửi khi người gửi chọn "Che, cho mở xem".</param>
public sealed record SendChatMessageRequest(Guid ClientId, string? Text, string? Image, bool Priority = false, string? Original = null,
    Guid? ReplyToId = null);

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

/// <summary>Việc mà một tin tự động về phiếu nhận định nhắc làm.</summary>
public enum ChatAssessmentTask
{
    /// <summary>Bác sĩ chưa lập phiếu (quyết định 181).</summary>
    DoctorMissing,

    /// <summary>Lượt chưa có phiếu điều dưỡng (quyết định 184).</summary>
    NurseMissing,

    /// <summary>Phiếu điều dưỡng chưa ký (quyết định 184).</summary>
    NurseUnsigned,
}

/// <param name="Done">Việc đã làm xong: đã có phiếu, hoặc phiếu đã ký.</param>
/// <param name="AssessmentId">Phiếu chưa ký.</param>
public sealed record ChatExaminationDto(Guid PatientId, bool Done, ChatAssessmentTask Task = ChatAssessmentTask.DoctorMissing, Guid? AssessmentId = null);

public sealed record ChatIdDto(Guid Id);

public sealed record ChatImageFile(byte[] Content, string ContentType);

/// <summary>Quyền của một người trong một cuộc trò chuyện tại thời điểm hỏi.</summary>
public sealed record ChatAccess(ChatConversation Conversation, bool IsAdmin, long FromSequence);

/// <summary>Tin vừa ghi: số tin và người nào trước đó không còn tin chưa đọc (chỉ báo đẩy cho những người này, tránh báo dồn dập).</summary>
public sealed record ChatAppended(long Sequence, bool Duplicate);

/// <summary>Nội dung cần ghi thành một tin.</summary>
public sealed record ChatDraft(Guid ClientId, string? Text, ChatImageFile? Image, bool IsPriority, bool IsForwarded, ChatImageFile? Original = null,
    Guid? EscalatedFromId = null, int EscalationStep = 0, Guid? ReplyToId = null, Guid? CriticalNotificationId = null,
    Guid? ExaminationAlertId = null, Guid? SigningTimeRequestId = null);

public sealed record ChatTextRow(Guid Id, long Sequence, Guid SenderId, DateTimeOffset SentAtUtc, string Text);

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

    /// <summary>Nhóm có sẵn của khoa/phòng; chưa ai trong khoa mở lần nào thì tạo.</summary>
    Task<Guid> GetOrCreateDepartmentAsync(Guid departmentId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Tin kết quả nguy cấp mà khoa đã nhận, đã trả lại hoặc hồ sơ đã hủy: thôi ưu tiên, màn hình đang mở tải lại.</summary>
    Task SettleCriticalAsync(CancellationToken cancellationToken);

    /// <summary>Trạng thái các lần báo kết quả nguy cấp, theo mã lần báo.</summary>
    Task<IReadOnlyDictionary<Guid, ChatCriticalDto>> ListCriticalAsync(IReadOnlyCollection<Guid> notificationIds, CancellationToken cancellationToken);

    /// <summary>Người bệnh của các tin nhắc làm phiếu nhận định (quyết định 181, 184), theo mã lần nhắc.</summary>
    Task<IReadOnlyDictionary<Guid, ChatExaminationDto>> ListExaminationsAsync(IReadOnlyCollection<Guid> alertIds, CancellationToken cancellationToken);

    /// <summary>Trạng thái hiện tại của các đề xuất thời gian ký (quyết định 182).</summary>
    Task<IReadOnlyDictionary<Guid, SigningTimeStatus>> ListSigningTimesAsync(IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken);

    /// <summary>Từ lúc này trở đi có tin nhắc bác sĩ hoặc tin đề xuất thời gian ký.</summary>
    Task<bool> HasLinkedSinceAsync(Guid conversationId, DateTimeOffset sinceUtc, CancellationToken cancellationToken);

    /// <summary>Các tin mới nhất người này được xem, tin cũ trước.</summary>
    Task<IReadOnlyList<ChatMessage>> ListMessagesAsync(Guid conversationId, long fromSequence, int take, CancellationToken cancellationToken);

    /// <summary>Các tin theo mã trong cuộc trò chuyện này, kể cả tin đã thu hồi.</summary>
    Task<IReadOnlyList<ChatMessage>> ListMessagesByIdAsync(Guid conversationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Tin có chữ, chưa thu hồi, mới nhất trước; đọc dần từng tin vì chữ mã hóa nên không tìm được bằng SQL.</summary>
    IAsyncEnumerable<ChatTextRow> ReadTextsAsync(Guid conversationId, long fromSequence, int take);

    Task<IReadOnlyList<ChatReaderDto>> ListReadersAsync(ChatConversation conversation, CancellationToken cancellationToken);

    /// <summary>Đánh số và ghi tin trong một giao dịch; hai người gửi cùng lúc thì tin vẫn theo đúng thứ tự.</summary>
    Task<ChatAppended> AppendAsync(
        Guid conversationId, Guid senderId, ChatDraft draft, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Tin chưa thu hồi trong cuộc trò chuyện này; <c>null</c> khi không có.</summary>
    Task<ChatMessage?> FindMessageAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken);

    /// <summary>Người đang có tin ưu tiên chưa đọc gửi trong khoảng này.</summary>
    Task<IReadOnlyList<Guid>> ListWaitingPriorityAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Tin chưa thu hồi theo mã, không xét cuộc trò chuyện: chỉ cho tiến trình nền.</summary>
    Task<ChatMessage?> FindMessageByIdAsync(Guid messageId, CancellationToken cancellationToken);

    /// <summary>
    /// Tin ưu tiên nhắn riêng gửi trong khoảng này mà người nhận chưa đọc, chưa ai đọc bản chuyển, còn bước để chuyển.
    /// </summary>
    Task<IReadOnlyList<ChatUnreadPriority>> ListUnreadPriorityAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Ghi tin đã chuyển tới bước này.</summary>
    Task SetEscalationStepAsync(Guid messageId, int step, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Các tin của người này trong cuộc trò chuyện đã tự chuyển (mới nhất trước, tối đa 20 tin).</summary>
    Task<IReadOnlyList<ChatEscalationDto>> ListEscalationsAsync(Guid conversationId, Guid senderId, CancellationToken cancellationToken);

    /// <summary>Các bản tự chuyển chưa thu hồi của một tin.</summary>
    Task<IReadOnlyList<(Guid ConversationId, Guid MessageId, Guid RecipientId)>> ListCopiesAsync(Guid messageId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatEmergencyTeam>> ListTeamsAsync(CancellationToken cancellationToken);

    Task<ChatEmergencyTeam?> GetTeamAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid conversationId, CancellationToken cancellationToken);

    void Add(ChatEmergencyTeam team);

    void Remove(ChatEmergencyTeam team);

    Task<ChatPreference?> FindPreferenceAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Trong các người này, ai đang bật Không làm phiền.</summary>
    Task<IReadOnlyList<Guid>> ListBusyAsync(IReadOnlyCollection<Guid> userIds, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    void Add(ChatPreference preference);

    /// <summary>Người đang ở trong cuộc trò chuyện, chưa kể người gửi.</summary>
    Task<IReadOnlyList<Guid>> ListRecipientsAsync(ChatConversation conversation, Guid exceptUserId, CancellationToken cancellationToken);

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
