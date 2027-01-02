using System.Security.Cryptography;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Notifications;
using Consent.Domain.Auditing;
using Consent.Domain.Chat;

namespace Consent.Application.Chat;

/// <summary>
/// Tự chuyển tin ưu tiên nhắn riêng chưa ai đọc (quyết định 152): hết thời gian chờ thì chuyển cho những người khác đang trực, hết thêm
/// một lần chờ nữa thì chuyển cho Trưởng khoa. Bản chuyển nằm trong cuộc nhắn riêng giữa người gửi và người được chuyển, nên trả lời là
/// về đúng người gửi. Có một người đọc thì dừng.
/// </summary>
public sealed class ChatEscalator(
    IChatRepository chat,
    IUserRepository users,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    IClock clock,
    ChatSettingsService settings,
    ChatDutyFinder duty,
    ChatStaffFinder staff,
    PushNotifier push)
{
    private const int OnDutyStep = 1;
    private const int HeadStep = ChatMessage.LastEscalationStep;

    /// <summary>Máy chủ dừng lâu hơn thế này thì không chuyển tin cũ nữa: báo muộn vài giờ chỉ gây nhầm.</summary>
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(2);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var config = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!config.Enabled || config.EscalateMinutes == 0)
        {
            return;
        }

        var now = clock.UtcNow;
        var due = now.AddMinutes(-config.EscalateMinutes);
        var waiting = (await chat.ListUnreadPriorityAsync(now - GiveUpAfter, due, cancellationToken).ConfigureAwait(false))
            .Where(m => m.WaitingSinceUtc <= due)
            .ToList();
        if (waiting.Count == 0)
        {
            return;
        }

        var onDuty = await duty.ListAsync(config, cancellationToken).ConfigureAwait(false);
        foreach (var message in waiting)
        {
            await EscalateAsync(message, onDuty, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task EscalateAsync(ChatUnreadPriority message, IReadOnlyList<ChatOnDuty> onDuty, CancellationToken cancellationToken)
    {
        var recipient = await users.GetByIdAsync(message.RecipientId, cancellationToken).ConfigureAwait(false);
        // Người nhận đang trực thì theo đúng lịch trực đó; không trực thì theo khoa/phòng chính của người nhận.
        var shifts = onDuty.Where(d => d.UserId == message.RecipientId).ToList();
        var rosterIds = shifts.Select(s => s.RosterId).ToHashSet();
        var departments = shifts.Select(s => s.DepartmentId).OfType<Guid>().ToHashSet();
        if (departments.Count == 0 && recipient?.DepartmentId is { } home)
        {
            departments.Add(home);
        }

        var done = (await chat.ListCopiesAsync(message.MessageId, cancellationToken).ConfigureAwait(false)).Select(c => c.RecipientId).ToHashSet();
        done.UnionWith([message.SenderId, message.RecipientId]);

        var step = message.Step + 1;
        var targets = new List<Guid>();
        if (step == OnDutyStep)
        {
            targets = await StaffAsync(
                onDuty.Where(d => rosterIds.Count > 0 ? rosterIds.Contains(d.RosterId) : d.DepartmentId is { } id && departments.Contains(id))
                    .Select(d => d.UserId),
                done,
                cancellationToken).ConfigureAwait(false);
            // Không có ai khác đang trực: chuyển thẳng cho Trưởng khoa, không chờ thêm.
            step = targets.Count == 0 ? HeadStep : step;
        }

        if (step == HeadStep)
        {
            targets = await StaffAsync(await staff.HeadsAsync(departments, cancellationToken).ConfigureAwait(false), done, cancellationToken).ConfigureAwait(false);
        }

        var delivered = new List<Guid>();
        foreach (var target in targets)
        {
            if (await CopyAsync(message, target, step, cancellationToken).ConfigureAwait(false))
            {
                delivered.Add(target);
            }
        }

        // Ghi bước sau khi đã gửi: dịch vụ dừng giữa chừng thì lần sau làm lại, mã tin cố định nên không gửi trùng.
        await chat.SetEscalationStepAsync(message.MessageId, step, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        auditLogs.Add(AuditLog.Create(
            clock.UtcNow, "Chat.MessageEscalated", AuditActor.System, nameof(ChatMessage), message.MessageId.ToString(),
            JsonSerializer.Serialize(new { step, recipientIds = targets })));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        push.Notify(delivered, ChatService.PriorityPush);
    }

    private async Task<bool> CopyAsync(ChatUnreadPriority message, Guid target, int step, CancellationToken cancellationToken)
    {
        var conversationId = await chat.GetOrCreateDirectAsync(message.SenderId, target, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        // Đọc lại nội dung ngay trước khi gửi: tin vừa bị thu hồi thì không chuyển.
        if (await chat.FindMessageByIdAsync(message.MessageId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return false;
        }

        ChatImageFile? image = null;
        if (source.ImageId is { } imageId && await chat.GetImageAsync(imageId, cancellationToken).ConfigureAwait(false) is { } picture)
        {
            image = new ChatImageFile(picture.Content, picture.ContentType);
        }

        if (image is null && string.IsNullOrWhiteSpace(source.Text))
        {
            return false;
        }

        var draft = new ChatDraft(ClientIdOf(message.MessageId, target), source.Text, image, true, false, null, message.MessageId, step);
        return !(await chat.AppendAsync(conversationId, message.SenderId, draft, clock.UtcNow, cancellationToken).ConfigureAwait(false)).Duplicate;
    }

    private async Task<List<Guid>> StaffAsync(IEnumerable<Guid> ids, HashSet<Guid> except, CancellationToken cancellationToken) =>
        [.. (await staff.ReachableAsync(ids, except, cancellationToken).ConfigureAwait(false)).Select(p => p.Id)];

    private static Guid ClientIdOf(Guid messageId, Guid target) =>
        new(SHA256.HashData([.. messageId.ToByteArray(), .. target.ToByteArray()]).AsSpan(0, 16));
}
