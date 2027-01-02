using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Notifications;
using Consent.Application.Settings;
using Consent.Domain.Auditing;
using Consent.Domain.Chat;
using Consent.Domain.Notifications;
using Consent.Shared;

namespace Consent.Application.Chat;

/// <summary>
/// Chat nội bộ (quyết định 145). Chỉ nhân viên: tài khoản đơn vị gửi mẫu, kiosk, màn hình không dùng được và không ai tìm thấy. Mỗi yêu
/// cầu đều kiểm tra người gọi đang ở trong cuộc trò chuyện; quản trị hệ thống không có đường đọc tin của người khác. Nội dung mã hóa
/// trong CSDL, không ghi vào nhật ký, không có trong thông báo đẩy.
/// </summary>
public sealed partial class ChatService(
    IChatRepository chat,
    IDepartmentRepository departments,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock,
    ChatSettingsService settings,
    PushNotifier push,
    ChatPresence presence,
    ChatRevealGuard revealGuard,
    ChatDutyFinder duty)
{
    public const int DefaultTake = 50;
    public const int MaxTake = 1000;
    private const int MaxFound = 30;
    private const int MaxBusyHours = 24;
    private const int MinSearch = 2;
    private const int MaxSearch = 100;
    public const int MaxSearchFound = 50;

    /// <summary>Mỗi lần tìm đọc tối đa ngần này tin mới nhất, để một cuộc trò chuyện rất dài không giữ máy chủ lâu.</summary>
    private const int MaxSearched = 20_000;

    /// <summary>Tin ưu tiên chưa đọc được nhắc lại mỗi khoảng này, tới hết <see cref="PriorityRepeatFor"/> hoặc tới khi đọc.</summary>
    public static readonly TimeSpan PriorityRepeatEvery = TimeSpan.FromMinutes(2);

    public static readonly TimeSpan PriorityRepeatFor = TimeSpan.FromMinutes(20);

    public static readonly IReadOnlyList<string> DefaultQuickReplies = ["Đã nhận", "Đang tới", "Đang bận, gọi lại sau", "Đồng ý", "Cảm ơn"];

    private const string Unknown = "Không rõ";

    private static readonly Error Forbidden = Error.Forbidden("chat.forbidden", "Tài khoản này không dùng Trao đổi nội bộ.");

    private static readonly Error Disabled = Error.Forbidden("chat.disabled", "Trao đổi nội bộ đang tắt.");

    private static readonly Error NotFound = Error.NotFound("chat.not_found", "Không tìm thấy cuộc trò chuyện, hoặc bạn không còn ở trong đó.");

    private static readonly Error RevealDisabled = Error.BusinessRule("chat.reveal_disabled", "Bệnh viện chưa cho mở phần che của hình.");

    private static readonly Error NotAdmin = Error.Forbidden("chat.not_admin", "Chỉ người quản lý nhóm làm được việc này.");

    /// <summary>Chat đang bật và số tin chưa đọc, cho nút Chat trên mọi trang.</summary>
    public async Task<Result<ChatStatusDto>> StatusAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me || !currentUser.IsStaff)
        {
            return Forbidden;
        }

        var config = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!config.Enabled)
        {
            return new ChatStatusDto(false, 0, 0, false, 0);
        }

        await chat.EnsureDepartmentsAsync(me, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var (total, priority) = await chat.CountUnreadAsync(me, clock.UtcNow - PriorityRepeatFor, cancellationToken).ConfigureAwait(false);
        return new ChatStatusDto(true, total, priority, config.AllowReveal, config.EscalateMinutes);
    }

    public async Task<Result<IReadOnlyList<ChatConversationDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var (me, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        await chat.EnsureDepartmentsAsync(me, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var rows = await chat.ListAsync(me, cancellationToken).ConfigureAwait(false);
        var ids = rows.SelectMany(r => new[] { r.OtherUserId, r.Last?.SenderId }).OfType<Guid>().Distinct().ToList();
        var people = (await chat.ListPeopleAsync(ids, cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var names = rows.Any(r => r.DepartmentId is not null)
            ? (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name)
            : [];
        return Result.Success<IReadOnlyList<ChatConversationDto>>([.. rows.Select(row =>
        {
            var other = row.OtherUserId is { } otherId ? people.GetValueOrDefault(otherId) : null;
            return new ChatConversationDto(
                row.Id,
                row.Kind,
                row.Kind switch
                {
                    ChatConversationKind.Direct => other?.FullName ?? Unknown,
                    ChatConversationKind.Department => names.GetValueOrDefault(row.DepartmentId ?? Guid.Empty) ?? Unknown,
                    _ => row.Name ?? Unknown,
                },
                other is null ? null : ToDto(other, config),
                Preview(row, people, me),
                row.LastActivityAtUtc,
                row.Unread,
                row.HasPriority,
                row.IsAdmin,
                row.IsEmergency);
        })]);
    }

    public async Task<Result<IReadOnlyList<ChatPersonDto>>> SearchPeopleAsync(string? text, CancellationToken cancellationToken)
    {
        var (me, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        var found = await chat.SearchStaffAsync(text, me, MaxFound, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<ChatPersonDto>>([.. found.Select(p => ToDto(p, config))]);
    }

    /// <summary>Mở cuộc nhắn riêng với một nhân viên; đã có thì mở lại đúng cuộc đó.</summary>
    public async Task<Result<ChatIdDto>> OpenDirectAsync(Guid otherId, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (otherId == me || !await AreStaffAsync([otherId], cancellationToken).ConfigureAwait(false))
        {
            return Error.ValidationField("userId", "Không nhắn được cho tài khoản này.");
        }

        return new ChatIdDto(await chat.GetOrCreateDirectAsync(me, otherId, clock.UtcNow, cancellationToken).ConfigureAwait(false));
    }

    /// <param name="knownVersion">Phiên bản máy trạm đang giữ: không có gì mới thì không gửi lại các tin.</param>
    public async Task<Result<ChatThreadDto>> ThreadAsync(Guid id, int? take, long? knownVersion, CancellationToken cancellationToken)
    {
        var (me, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return NotFound;
        }

        presence.Seen(me, id, clock.UtcNow);
        var readers = await chat.ListReadersAsync(access.Conversation, cancellationToken).ConfigureAwait(false);
        readers = [.. readers.Where(r => r.UserId != me)];
        // Gửi kèm mọi lần: người được chuyển đọc tin thì cuộc trò chuyện này không đổi phiên bản.
        var escalations = access.Conversation.Kind == ChatConversationKind.Direct
            ? await chat.ListEscalationsAsync(id, me, cancellationToken).ConfigureAwait(false)
            : [];
        // Tin tự động có trạng thái lấy từ phiếu lúc xem: phiếu đổi mà cuộc trò chuyện không đổi phiên bản thì vẫn phải gửi lại.
        if (knownVersion == access.Conversation.Version
            && !await chat.HasLinkedSinceAsync(id, clock.UtcNow - LinkedFor, cancellationToken).ConfigureAwait(false))
        {
            return new ChatThreadDto(access.Conversation.Version, null, false, readers, escalations);
        }

        var wanted = Math.Clamp(take ?? DefaultTake, 1, MaxTake);
        var messages = await chat.ListMessagesAsync(id, access.FromSequence, wanted + 1, cancellationToken).ConfigureAwait(false);
        var hasMore = messages.Count > wanted;
        var shown = hasMore ? messages.Skip(1).ToList() : [.. messages];
        var critical = await chat.ListCriticalAsync(
            [.. shown.Select(m => m.CriticalNotificationId).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false);
        var examinations = await chat.ListExaminationsAsync(
            [.. shown.Select(m => m.ExaminationAlertId).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false);
        var signingTimes = await chat.ListSigningTimesAsync(
            [.. shown.Select(m => m.SigningTimeRequestId).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false);
        // Tin gốc trước lúc người này vào nhóm thì không trích: họ không được xem tin đó.
        var quoted = (await chat.ListMessagesByIdAsync(id, [.. shown.Select(m => m.ReplyToId).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false))
            .Where(m => m.Sequence > access.FromSequence)
            .ToDictionary(m => m.Id);
        var names = (await chat.ListPeopleAsync(
                [.. shown.Concat(quoted.Values).Select(m => m.SenderId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.FullName);
        return new ChatThreadDto(
            access.Conversation.Version,
            [.. shown.Select(m => new ChatMessageDto(
                m.Id, m.Sequence, m.SenderId, names.GetValueOrDefault(m.SenderId) ?? Unknown, m.Text, m.ImageId, m.SentAtUtc, m.RecalledAtUtc is not null,
                m.IsPriority, m.IsForwarded, config.AllowReveal && m.RevealUntilUtc > clock.UtcNow ? m.RevealUntilUtc : null,
                m.EscalatedFromId is not null,
                m is { ReplyToId: { } replyTo, RecalledAtUtc: null } ? Quote(quoted.GetValueOrDefault(replyTo), names) : null,
                m.CriticalNotificationId is { } notificationId ? critical.GetValueOrDefault(notificationId) : null,
                m.ExaminationAlertId is { } alertId ? examinations.GetValueOrDefault(alertId) : null,
                m.SigningTimeRequestId is { } requestId && signingTimes.TryGetValue(requestId, out var status) ? status : null))],
            hasMore && wanted < MaxTake,
            readers,
            escalations);
    }

    public async Task<Result> SendAsync(Guid id, SendChatMessageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (me, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (request.ClientId == Guid.Empty)
        {
            return Result.Failure(Error.ValidationField("clientId", "Thiếu mã tin nhắn."));
        }

        var text = request.Text?.Trim();
        if (text?.Length > ChatMessage.TextMaxLength)
        {
            return Result.Failure(Error.ValidationField("text", $"Tin nhắn tối đa {ChatMessage.TextMaxLength} ký tự."));
        }

        ChatImageFile? image = null;
        if (!string.IsNullOrEmpty(request.Image))
        {
            var parsed = LogoImage.Parse(request.Image, "hình");
            if (!parsed.IsSuccess)
            {
                return Result.Failure(parsed.Error!);
            }

            image = new ChatImageFile(parsed.Value.Content, parsed.Value.ContentType);
        }
        else if (string.IsNullOrEmpty(text))
        {
            return Result.Failure(Error.ValidationField("text", "Nhập nội dung tin nhắn."));
        }

        ChatImageFile? original = null;
        if (!string.IsNullOrEmpty(request.Original))
        {
            if (!config.AllowReveal || image is null)
            {
                return Result.Failure(RevealDisabled);
            }

            var parsed = LogoImage.Parse(request.Original, "hình");
            if (!parsed.IsSuccess)
            {
                return Result.Failure(parsed.Error!);
            }

            original = new ChatImageFile(parsed.Value.Content, parsed.Value.ContentType);
        }

        if (request.ReplyToId is { } replyTo
            && (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access
                || await chat.FindMessageAsync(id, replyTo, cancellationToken).ConfigureAwait(false) is not { } source
                || source.Sequence <= access.FromSequence))
        {
            return Result.Failure(Error.NotFound("chat.message_not_found", "Tin bạn đang trả lời không còn, hoặc đã thu hồi. Bỏ phần trả lời rồi gửi lại."));
        }

        return await DeliverAsync(
            id, me, new ChatDraft(request.ClientId, text, image, request.Priority, false, original, ReplyToId: request.ReplyToId), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tìm chữ trong các tin còn lưu mà người này được xem của một cuộc trò chuyện (quyết định 154), không phân biệt hoa thường, dấu.
    /// Chữ mã hóa trong CSDL nên giải mã rồi so từng tin, mới nhất trước.
    /// </summary>
    public async Task<Result<ChatSearchDto>> SearchAsync(Guid id, SearchChatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        var wanted = ChatTextSearch.Fold(ChatTextSearch.Compose((request.Text ?? string.Empty).Trim()));
        if (wanted.Length is < MinSearch or > MaxSearch)
        {
            return Error.ValidationField("text", $"Nhập từ {MinSearch} đến {MaxSearch} ký tự để tìm.");
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return NotFound;
        }

        List<(ChatTextRow Row, string Text, int At)> found = [];
        var read = 0;
        var complete = true;
        await foreach (var row in chat.ReadTextsAsync(id, access.FromSequence, MaxSearched + 1).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (++read > MaxSearched)
            {
                complete = false;
                break;
            }

            var text = ChatTextSearch.Compose(row.Text);
            var at = ChatTextSearch.Fold(text).IndexOf(wanted, StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            found.Add((row, text, at));
            if (found.Count > MaxSearchFound)
            {
                break;
            }
        }

        var names = (await chat.ListPeopleAsync([.. found.Select(f => f.Row.SenderId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.FullName);
        return new ChatSearchDto(
            [.. found.Take(MaxSearchFound).Select(f => new ChatFoundDto(
                f.Row.Id, f.Row.Sequence, names.GetValueOrDefault(f.Row.SenderId) ?? Unknown, f.Row.SentAtUtc, f.Text, f.At,
                access.Conversation.LastSequence - f.Row.Sequence is var newer and < MaxTake ? (int)newer + 1 : null))],
            found.Count > MaxSearchFound,
            complete);
    }

    /// <summary>Chuyển tiếp một tin mình đang xem được sang cuộc trò chuyện khác mình có tham gia. Không ghi tin gốc của ai; hình chỉ chuyển bản đã che.</summary>
    public async Task<Result> ForwardAsync(Guid id, Guid messageId, ForwardChatMessageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (request.ClientId == Guid.Empty)
        {
            return Result.Failure(Error.ValidationField("clientId", "Thiếu mã tin nhắn."));
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access
            || await chat.FindMessageAsync(id, messageId, cancellationToken).ConfigureAwait(false) is not { } source
            || source.Sequence <= access.FromSequence)
        {
            return Result.Failure(Error.NotFound("chat.message_not_found", "Không tìm thấy tin nhắn, hoặc tin đã thu hồi."));
        }

        ChatImageFile? image = null;
        if (source.ImageId is { } imageId)
        {
            if (await chat.GetImageAsync(imageId, cancellationToken).ConfigureAwait(false) is not { } picture)
            {
                return Result.Failure(Error.NotFound("chat.message_not_found", "Hình trong tin này không còn."));
            }

            image = new ChatImageFile(picture.Content, picture.ContentType);
        }

        return await DeliverAsync(request.TargetId, me, new ChatDraft(request.ClientId, source.Text, image, false, true), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> DeliverAsync(Guid id, Guid me, ChatDraft draft, CancellationToken cancellationToken)
    {
        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return Result.Failure(NotFound);
        }

        if (access.Conversation.Kind == ChatConversationKind.Direct)
        {
            var other = (await chat.ListMemberRowsAsync(id, cancellationToken).ConfigureAwait(false)).First(m => m.UserId != me).UserId;
            if (!await AreStaffAsync([other], cancellationToken).ConfigureAwait(false))
            {
                return Result.Failure(Error.BusinessRule("chat.recipient_inactive", "Tài khoản này đã ngưng sử dụng, không nhắn được."));
            }
        }

        var sent = await chat.AppendAsync(id, me, draft, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (!sent.Duplicate && push.IsEnabled)
        {
            // Tin nào cũng báo, kể cả khi còn tin chưa đọc (quyết định 150); đang mở đúng cuộc trò chuyện thì thôi. Không ghi người gửi,
            // nội dung. Tin ưu tiên thì báo cả người đang bật Không làm phiền.
            var recipients = await chat.ListRecipientsAsync(access.Conversation, me, cancellationToken).ConfigureAwait(false);
            recipients = [.. recipients.Where(r => !presence.IsViewing(r, id, clock.UtcNow))];
            if (!draft.IsPriority)
            {
                var busy = await chat.ListBusyAsync(recipients, clock.UtcNow, cancellationToken).ConfigureAwait(false);
                recipients = [.. recipients.Except(busy)];
            }

            push.Notify(recipients, draft.IsPriority ? PriorityPush : NormalPush);
        }

        return Result.Success();
    }

    /// <summary>Nhắc lại tin ưu tiên chưa đọc; tiến trình nền gọi mỗi <see cref="PriorityRepeatEvery"/>.</summary>
    public async Task RemindPriorityAsync(CancellationToken cancellationToken)
    {
        if (!push.IsEnabled || !(await settings.GetAsync(cancellationToken).ConfigureAwait(false)).Enabled)
        {
            return;
        }

        // Tin vừa gửi đã được báo ngay lúc gửi.
        var now = clock.UtcNow;
        var waiting = await chat.ListWaitingPriorityAsync(now - PriorityRepeatFor, now - (PriorityRepeatEvery / 2), cancellationToken).ConfigureAwait(false);
        push.Notify(waiting, PriorityPush);
    }

    /// <summary>Không làm phiền và các câu trả lời nhanh của chính mình.</summary>
    public async Task<Result<ChatPreferenceDto>> PreferenceAsync(CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        return error is null ? ToDto(await chat.FindPreferenceAsync(me, cancellationToken).ConfigureAwait(false)) : error;
    }

    public Task<Result<ChatPreferenceDto>> SetBusyAsync(SetChatBusyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Hours is < 1 or > MaxBusyHours
            ? Task.FromResult<Result<ChatPreferenceDto>>(Error.ValidationField("hours", $"Chọn từ 1 đến {MaxBusyHours} giờ."))
            : ChangePreferenceAsync(p => p.SetBusy(request.Hours is { } hours ? clock.UtcNow.AddHours(hours) : null), cancellationToken);
    }

    public Task<Result<ChatPreferenceDto>> SetQuickRepliesAsync(SetChatQuickRepliesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var replies = request.Replies?.Select(r => (r ?? string.Empty).ReplaceLineEndings(" ").Trim()).Where(r => r.Length > 0).Distinct().ToList();
        return replies is { Count: 0 or > ChatPreference.MaxQuickReplies } || replies?.Exists(r => r.Length > ChatPreference.QuickReplyMaxLength) == true
            ? Task.FromResult<Result<ChatPreferenceDto>>(Error.ValidationField(
                "replies", $"Nhập từ 1 đến {ChatPreference.MaxQuickReplies} câu, mỗi câu tối đa {ChatPreference.QuickReplyMaxLength} ký tự."))
            : ChangePreferenceAsync(p => p.SetQuickReplies(replies), cancellationToken);
    }

    private async Task<Result<ChatPreferenceDto>> ChangePreferenceAsync(Action<ChatPreference> change, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (await chat.FindPreferenceAsync(me, cancellationToken).ConfigureAwait(false) is not { } preference)
        {
            preference = ChatPreference.Create(me);
            chat.Add(preference);
        }

        change(preference);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(preference);
    }

    public async Task<Result> MarkReadAsync(Guid id, long sequence, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return Result.Failure(NotFound);
        }

        await chat.MarkReadAsync(id, me, Math.Min(sequence, access.Conversation.LastSequence), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Thu hồi tin của mình: nội dung và hình bị xóa hẳn, mọi người thấy "Tin nhắn đã thu hồi".</summary>
    public async Task<Result> RecallAsync(Guid id, Guid messageId, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (await chat.FindMessageAsync(id, messageId, cancellationToken).ConfigureAwait(false)
            is { CriticalNotificationId: not null } or { ExaminationAlertId: not null } or { SigningTimeRequestId: not null })
        {
            return Result.Failure(Error.BusinessRule("chat.critical_message", "Tin này do phần mềm tự gửi, không thu hồi được."));
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is null
            || !await chat.RecallAsync(id, messageId, me, clock.UtcNow, cancellationToken).ConfigureAwait(false))
        {
            return Result.Failure(Error.NotFound("chat.message_not_found", "Không tìm thấy tin nhắn của bạn, hoặc tin đã thu hồi."));
        }

        // Các bản phần mềm đã tự chuyển cũng mất nội dung.
        foreach (var copy in await chat.ListCopiesAsync(messageId, cancellationToken).ConfigureAwait(false))
        {
            await chat.RecallAsync(copy.ConversationId, copy.MessageId, me, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }

        Audit("Chat.MessageRecalled", id, new { messageId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<ChatImageFile>> ImageAsync(Guid imageId, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        return await chat.GetImageAsync(imageId, cancellationToken).ConfigureAwait(false) is { } image
            && await chat.FindAccessAsync(image.ConversationId, me, cancellationToken).ConfigureAwait(false) is { } access
            && image.Sequence > access.FromSequence
            ? new ChatImageFile(image.Content, image.ContentType)
            : NotFound;
    }

    /// <summary>
    /// Mở phần che của hình: người gọi đang ở trong cuộc trò chuyện và nhập lại đúng mật khẩu tài khoản của mình. Ghi nhật ký xong mới trả
    /// hình; nhập sai cũng ghi.
    /// </summary>
    public async Task<Result<ChatImageFile>> RevealAsync(Guid id, Guid messageId, RevealChatImageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (me, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (!config.AllowReveal)
        {
            return RevealDisabled;
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access
            || await chat.FindMessageAsync(id, messageId, cancellationToken).ConfigureAwait(false) is not { ImageId: { } imageId } message
            || message.Sequence <= access.FromSequence
            || !(message.RevealUntilUtc > clock.UtcNow))
        {
            return Error.NotFound("chat.original_not_found", "Hình này không mở phần che được nữa.");
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            return Error.ValidationField("password", "Nhập mật khẩu của bạn.");
        }

        if (revealGuard.TryBegin(me, clock.UtcNow) is not { } left)
        {
            return Error.BusinessRule(
                "chat.reveal_locked", $"Nhập sai mật khẩu quá {ChatRevealGuard.MaxFailures} lần. Thử lại sau {ChatRevealGuard.BlockFor.TotalMinutes:0} phút.");
        }

        if (await users.GetByIdAsync(me, cancellationToken).ConfigureAwait(false) is not { } user
            || passwordHasher.Verify(user.PasswordHash, request.Password) == PasswordVerification.Failed)
        {
            Audit("Chat.ImageRevealFailed", id, new { messageId });
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Error.ValidationField("password", left > 0
                ? $"Mật khẩu không đúng. Còn {left} lần thử."
                : $"Mật khẩu không đúng. Thử lại sau {ChatRevealGuard.BlockFor.TotalMinutes:0} phút.");
        }

        revealGuard.Succeeded(me);
        if (await chat.GetOriginalAsync(imageId, clock.UtcNow, cancellationToken).ConfigureAwait(false) is not { } original)
        {
            return Error.NotFound("chat.original_not_found", "Hình này không mở phần che được nữa.");
        }

        if (await chat.FindRevealAsync(imageId, me, cancellationToken).ConfigureAwait(false) is not { } reveal)
        {
            reveal = ChatImageReveal.Create(imageId, me);
            chat.Add(reveal);
        }

        reveal.Opened(clock.UtcNow);
        Audit("Chat.ImageRevealed", id, new { messageId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ChatImageFile(original.Content, original.ContentType);
    }

    /// <summary>Ai đã mở phần che của hình mình gửi; chỉ người gửi xem được.</summary>
    public async Task<Result<IReadOnlyList<ChatRevealDto>>> RevealsAsync(Guid id, Guid messageId, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        return await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not null
            && await chat.FindMessageAsync(id, messageId, cancellationToken).ConfigureAwait(false) is { ImageId: { } imageId } message
            && message.SenderId == me
            ? Result.Success(await chat.ListRevealsAsync(imageId, cancellationToken).ConfigureAwait(false))
            : NotFound;
    }

    public async Task<Result<IReadOnlyList<ChatMemberDto>>> MembersAsync(Guid id, CancellationToken cancellationToken)
    {
        var (me, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return NotFound;
        }

        var members = await chat.ListMembersAsync(access.Conversation, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<ChatMemberDto>>([.. members.Select(m => new ChatMemberDto(ToDto(m.Person, config), m.IsAdmin))]);
    }

    public async Task<Result<ChatIdDto>> CreateGroupAsync(CreateChatGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        var others = (request.MemberIds ?? []).Where(m => m != me).Distinct().ToList();
        if (NameError(request.Name) is { } nameError)
        {
            return nameError;
        }

        if (others.Count == 0)
        {
            return Error.ValidationField("memberIds", "Chọn ít nhất một người.");
        }

        if (await MembersErrorAsync(others, 1, cancellationToken).ConfigureAwait(false) is { } membersError)
        {
            return membersError;
        }

        var now = clock.UtcNow;
        var group = ChatConversation.CreateGroup(request.Name!, now);
        chat.Add(group);
        chat.Add(ChatMember.Create(group.Id, me, isAdmin: true, 0, now));
        foreach (var other in others)
        {
            chat.Add(ChatMember.Create(group.Id, other, isAdmin: false, 0, now));
        }

        Audit("Chat.GroupCreated", group.Id, new { memberIds = others });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ChatIdDto(group.Id);
    }

    public async Task<Result> RenameGroupAsync(Guid id, RenameChatGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (access, _, error) = await ManageAsync(id, cancellationToken).ConfigureAwait(false);
        if ((error ?? NameError(request.Name)) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        access!.Conversation.Rename(request.Name!);
        Audit("Chat.GroupRenamed", id, null);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Thêm người: người mới chỉ xem được tin từ lúc vào nhóm.</summary>
    public async Task<Result> AddMembersAsync(Guid id, AddChatMembersRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (access, _, error) = await ManageAsync(id, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        var current = await chat.ListMemberRowsAsync(id, cancellationToken).ConfigureAwait(false);
        var added = (request.MemberIds ?? []).Distinct().Where(m => current.All(c => c.UserId != m)).ToList();
        if (added.Count == 0)
        {
            return Result.Failure(Error.ValidationField("memberIds", "Chọn người chưa có trong nhóm."));
        }

        if (await MembersErrorAsync(added, current.Count, cancellationToken).ConfigureAwait(false) is { } membersError)
        {
            return Result.Failure(membersError);
        }

        foreach (var userId in added)
        {
            chat.Add(ChatMember.Create(id, userId, isAdmin: false, access!.Conversation.LastSequence, clock.UtcNow));
        }

        Audit("Chat.MembersAdded", id, new { memberIds = added });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Người quản lý bớt một người, hoặc một người tự rời nhóm. Người quản lý cuối cùng rời thì người vào sớm nhất quản lý thay.</summary>
    public async Task<Result> RemoveMemberAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return Result.Failure(NotFound);
        }

        if (access.Conversation.Kind != ChatConversationKind.Group || (userId != me && !access.IsAdmin))
        {
            return Result.Failure(NotAdmin);
        }

        var members = await chat.ListMemberRowsAsync(id, cancellationToken).ConfigureAwait(false);
        if (members.FirstOrDefault(m => m.UserId == userId) is not { } leaving)
        {
            return Result.Failure(Error.NotFound("chat.member_not_found", "Người này không còn trong nhóm."));
        }

        var remaining = members.Where(m => m.UserId != userId).OrderBy(m => m.JoinedAtUtc).ThenBy(m => m.UserId).ToList();
        if (remaining.Count > 0 && remaining.TrueForAll(m => !m.IsAdmin))
        {
            remaining[0].MakeAdmin();
        }

        chat.Remove(leaving);
        Audit(userId == me ? "Chat.MemberLeft" : "Chat.MemberRemoved", id, new { memberId = userId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Xóa tin quá thời hạn lưu; chạy nền, kể cả khi Chat đang tắt.</summary>
    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        await chat.PurgeOriginalsAsync(clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var config = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        return await chat.PurgeAsync(clock.UtcNow.AddDays(-config.RetentionDays), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tin tự động gửi trong khoảng này còn được cập nhật trạng thái khi khung trò chuyện đang mở.</summary>
    private static readonly TimeSpan LinkedFor = TimeSpan.FromDays(1);

    // Không ghi người gửi, nội dung: màn hình khóa điện thoại ai cũng đọc được.
    internal static readonly PushPayload NormalPush = new(PushTopics.Chat, "Trao đổi nội bộ", "Bạn có tin nhắn mới.", "/?chat=1", "chat");

    internal static readonly PushPayload PriorityPush =
        new(PushTopics.Chat, "Trao đổi nội bộ: tin ưu tiên", "Bạn có tin nhắn ưu tiên chưa đọc.", "/?chat=1", "chat-uu-tien", Urgent: true);

    private ChatPreferenceDto ToDto(ChatPreference? p) => new(
        p?.BusyUntilUtc > clock.UtcNow ? p.BusyUntilUtc : null, p?.QuickReplies?.Split('\n') ?? DefaultQuickReplies);

    private static Error? NameError(string? name) => name?.Trim().Length is >= 1 and <= ChatConversation.NameMaxLength
        ? null
        : Error.ValidationField("name", $"Tên nhóm phải có từ 1 đến {ChatConversation.NameMaxLength} ký tự.");

    private async Task<Error?> MembersErrorAsync(List<Guid> added, int existing, CancellationToken cancellationToken)
    {
        if (added.Count + existing > ChatConversation.MaxMembers)
        {
            return Error.ValidationField("memberIds", $"Nhóm tối đa {ChatConversation.MaxMembers} người.");
        }

        return await AreStaffAsync(added, cancellationToken).ConfigureAwait(false)
            ? null
            : Error.ValidationField("memberIds", "Có tài khoản không dùng được Trao đổi nội bộ hoặc đã ngưng sử dụng.");
    }

    private async Task<bool> AreStaffAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await chat.ListPeopleAsync(ids, cancellationToken).ConfigureAwait(false)).Count(p => p.CanChat) == ids.Count;

    private async Task<(Guid Me, ChatSettingsDto Config, Error? Error)> EnterAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me || !currentUser.IsStaff)
        {
            return (Guid.Empty, null!, Forbidden);
        }

        var config = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        return (me, config, config.Enabled ? null : Disabled);
    }

    private async Task<(ChatAccess? Access, Guid Me, Error? Error)> ManageAsync(Guid id, CancellationToken cancellationToken)
    {
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return (null, me, error);
        }

        var access = await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false);
        return access is null ? (null, me, NotFound)
            : access.Conversation.Kind != ChatConversationKind.Group || !access.IsAdmin ? (null, me, NotAdmin)
            : (access, me, null);
    }

    private static ChatReplyDto Quote(ChatMessage? source, Dictionary<Guid, string> names) => source is null
        ? new(null, null, "Tin gốc không còn")
        : new(source.Sequence, names.GetValueOrDefault(source.SenderId) ?? Unknown,
            Excerpt(source.Text, source.ImageId is not null, source.RecalledAtUtc is not null, 160));

    private static string Excerpt(string? content, bool hasImage, bool recalled, int length)
    {
        var text = (recalled ? "Tin nhắn đã thu hồi" : content ?? (hasImage ? "[Hình ảnh]" : string.Empty)).ReplaceLineEndings(" ");
        return text.Length > length ? text[..length] + "…" : text;
    }

    private static string? Preview(ChatConversationRow row, Dictionary<Guid, ChatPerson> people, Guid me)
    {
        if (row.Last is not { } last)
        {
            return null;
        }

        var text = Excerpt(last.Text, last.HasImage, last.Recalled, 80);
        return last.SenderId == me ? "Bạn: " + text
            : row.Kind == ChatConversationKind.Direct ? text
            : $"{people.GetValueOrDefault(last.SenderId)?.FullName ?? Unknown}: {text}";
    }

    /// <summary>Chỉ đưa ra email thuộc tên miền Teams của bệnh viện: email cá nhân trong hồ sơ tài khoản không lộ cho người khác.</summary>
    private ChatPersonDto ToDto(ChatPerson p, ChatSettingsDto config) => new(
        p.Id, p.FullName, p.Title, p.DepartmentName,
        p.CanChat && config.TeamsDomain is { } domain && p.Email?.EndsWith("@" + domain, StringComparison.OrdinalIgnoreCase) == true ? p.Email : null,
        p.CanChat,
        p.BusyUntilUtc > clock.UtcNow ? p.BusyUntilUtc : null);

    /// <summary>Nhật ký chỉ có mã cuộc trò chuyện, mã người, mã tin; không có nội dung, tên nhóm.</summary>
    private void Audit(string action, Guid conversationId, object? details) => Audit(action, nameof(ChatConversation), conversationId, details);

    private void Audit(string action, string entityName, Guid entityId, object? details) => auditLogs.Add(AuditLog.Create(
        clock.UtcNow,
        action,
        new AuditActor(currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId),
        entityName,
        entityId.ToString(),
        details is null ? null : JsonSerializer.Serialize(details)));
}
