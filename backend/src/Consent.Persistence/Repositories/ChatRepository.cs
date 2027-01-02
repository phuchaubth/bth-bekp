using Consent.Application.Chat;
using Consent.Domain.Authorization;
using Consent.Domain.Chat;
using Consent.Domain.CriticalResults;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class ChatRepository(ConsentDbContext db) : IChatRepository
{
    private const int PurgeBatch = 2000;
    private const string DirectKind = nameof(ChatConversationKind.Direct);
    private const string DepartmentKind = nameof(ChatConversationKind.Department);

    public async Task EnsureDepartmentsAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var missing = await db.Departments.AsNoTracking()
            .Where(d => db.Users.Any(u => u.Id == userId && (u.DepartmentId == d.Id || u.AdditionalDepartments.Any(x => x.DepartmentId == d.Id)))
                && !db.ChatMembers.Any(m => m.UserId == userId && db.ChatConversations.Any(c => c.Id == m.ConversationId && c.DepartmentId == d.Id)))
            .Select(d => d.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var departmentId in missing)
        {
            await CreateDepartmentAsync(departmentId, nowUtc, cancellationToken).ConfigureAwait(false);
            // Tin khoa gửi trước lần mở đầu tiên tính là chưa đọc.
            await db.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO dbo.ChatMembers (ConversationId, UserId, IsAdmin, JoinedAtUtc, FromSequence, LastReadSequence)
                 SELECT c.Id, {userId}, 0, {nowUtc}, 0, 0 FROM dbo.ChatConversations c
                 WHERE c.DepartmentId = {departmentId} AND NOT EXISTS (
                     SELECT 1 FROM dbo.ChatMembers WITH (UPDLOCK, HOLDLOCK) WHERE ConversationId = c.Id AND UserId = {userId});
                 """,
                cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Nhiều người cùng khoa mở lần đầu cùng lúc: có khóa nên chỉ tạo một nhóm.</summary>
    private Task<int> CreateDepartmentAsync(Guid departmentId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        return db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO dbo.ChatConversations (Id, Kind, IsEmergency, DepartmentId, LastSequence, Version, CreatedAtUtc, LastActivityAtUtc)
             SELECT {id}, {DepartmentKind}, 0, {departmentId}, 0, 0, {nowUtc}, {nowUtc}
             WHERE NOT EXISTS (SELECT 1 FROM dbo.ChatConversations WITH (UPDLOCK, HOLDLOCK) WHERE DepartmentId = {departmentId});
             """,
            cancellationToken);
    }

    public async Task<Guid> GetOrCreateDepartmentAsync(Guid departmentId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        await CreateDepartmentAsync(departmentId, nowUtc, cancellationToken).ConfigureAwait(false);
        return await db.ChatConversations.Where(c => c.DepartmentId == departmentId).Select(c => c.Id).SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SettleCriticalAsync(CancellationToken cancellationToken)
    {
        var settled = await db.ChatMessages.AsNoTracking()
            .Where(m => m.IsPriority && m.CriticalNotificationId != null
                && !db.CriticalResults.Any(r => r.Status == CriticalResultStatus.AwaitingAcknowledgement
                    && r.Notifications.Any(n => n.Id == m.CriticalNotificationId && n.RejectedAtUtc == null)))
            .Select(m => new { m.Id, m.ConversationId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var message in settled)
        {
            // Cuộc trò chuyện trước, tin sau: cùng thứ tự khóa với lúc gửi tin.
            await db.Database.ExecuteSqlAsync(
                $"""
                 SET XACT_ABORT ON;
                 BEGIN TRANSACTION;
                 UPDATE dbo.ChatConversations SET Version += 1 WHERE Id = {message.ConversationId};
                 UPDATE dbo.ChatMessages SET IsPriority = 0 WHERE Id = {message.Id};
                 COMMIT;
                 """,
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyDictionary<Guid, ChatExaminationDto>> ListExaminationsAsync(
        IReadOnlyCollection<Guid> alertIds, CancellationToken cancellationToken)
    {
        if (alertIds.Count == 0)
        {
            return new Dictionary<Guid, ChatExaminationDto>();
        }

        var doctors = await db.ExaminationAlerts.AsNoTracking()
            .Where(a => alertIds.Contains(a.Id))
            .Select(a => new
            {
                a.Id,
                a.PatientId,
                Done = db.OutpatientAssessments.Any(d =>
                    d.PatientId == a.PatientId && d.EncounterNo == a.EncounterNo && d.Kind == OutpatientAssessmentKind.Doctor),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var nurses = await db.NurseAssessmentAlerts.AsNoTracking()
            .Where(a => alertIds.Contains(a.Id))
            .Select(a => new
            {
                a.Id,
                a.PatientId,
                a.AssessmentId,
                // Phiếu chưa ký mà đã bị xóa thì cũng hết việc.
                Done = a.AssessmentId != null
                    ? !db.OutpatientAssessments.Any(d => d.Id == a.AssessmentId && d.Status == OutpatientAssessmentStatus.Draft)
                    : db.OutpatientAssessments.Any(d =>
                        d.PatientId == a.PatientId && d.EncounterNo == a.EncounterNo && d.Kind == OutpatientAssessmentKind.Nurse),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return doctors.Select(a => (a.Id, Dto: new ChatExaminationDto(a.PatientId, a.Done)))
            .Concat(nurses.Select(a => (a.Id, Dto: new ChatExaminationDto(
                a.PatientId, a.Done, a.AssessmentId is null ? ChatAssessmentTask.NurseMissing : ChatAssessmentTask.NurseUnsigned, a.AssessmentId))))
            .ToDictionary(a => a.Id, a => a.Dto);
    }

    public async Task<IReadOnlyDictionary<Guid, SigningTimeStatus>> ListSigningTimesAsync(
        IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken) =>
        requestIds.Count == 0
            ? new Dictionary<Guid, SigningTimeStatus>()
            : await db.SigningTimeRequests.AsNoTracking()
                .Where(r => requestIds.Contains(r.Id))
                .Select(r => new { r.Id, r.Status })
                .ToDictionaryAsync(r => r.Id, r => r.Status, cancellationToken)
                .ConfigureAwait(false);

    public Task<bool> HasLinkedSinceAsync(Guid conversationId, DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        db.ChatMessages.AnyAsync(
            m => m.ConversationId == conversationId && m.SentAtUtc >= sinceUtc && (m.ExaminationAlertId != null || m.SigningTimeRequestId != null),
            cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, ChatCriticalDto>> ListCriticalAsync(
        IReadOnlyCollection<Guid> notificationIds, CancellationToken cancellationToken)
    {
        if (notificationIds.Count == 0)
        {
            return new Dictionary<Guid, ChatCriticalDto>();
        }

        var results = await db.CriticalResults.AsNoTracking()
            .Where(r => r.Notifications.Any(n => notificationIds.Contains(n.Id)))
            .Include(r => r.Notifications)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return results
            .SelectMany(r => r.Notifications.Where(n => notificationIds.Contains(n.Id)).Select(n => (n.Id, Dto: r switch
            {
                _ when n.IsRejected => new ChatCriticalDto(r.Id, ChatCriticalState.Returned, n.RejectedByName, n.RejectedAtUtc),
                { IsCancelled: true } => new ChatCriticalDto(r.Id, ChatCriticalState.Cancelled, r.CancelledByName, r.CancelledAtUtc),
                { AcknowledgedAtUtc: not null } => new ChatCriticalDto(r.Id, ChatCriticalState.Received, r.AcknowledgedByName, r.AcknowledgedAtUtc),
                _ => new ChatCriticalDto(r.Id, ChatCriticalState.Waiting, null, null),
            })))
            .ToDictionary(x => x.Id, x => x.Dto);
    }

    public async Task<(int Total, int Priority)> CountUnreadAsync(Guid userId, DateTimeOffset prioritySinceUtc, CancellationToken cancellationToken)
    {
        var counts = await Mine(userId)
            .SelectMany(x => db.ChatMessages.Where(m =>
                m.ConversationId == x.Member.ConversationId && m.Sequence > x.Member.LastReadSequence && m.SenderId != userId && m.RecalledAtUtc == null))
            .GroupBy(m => m.IsPriority && m.SentAtUtc > prioritySinceUtc)
            .Select(g => new { Priority = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return (counts.Sum(c => c.Count), counts.Where(c => c.Priority).Sum(c => c.Count));
    }

    public async Task<IReadOnlyList<ChatConversationRow>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Cuộc nhắn riêng mở ra mà chưa ai nhắn thì không hiện trong danh sách.
        var rows = await Mine(userId)
            .Where(x => x.Conversation.Kind != ChatConversationKind.Direct || x.Conversation.LastSequence > 0)
            .OrderByDescending(x => x.Conversation.LastActivityAtUtc)
            .Select(x => new
            {
                x.Conversation,
                x.Member.IsAdmin,
                Other = db.ChatMembers.Where(m => m.ConversationId == x.Conversation.Id && m.UserId != userId).Select(m => (Guid?)m.UserId).FirstOrDefault(),
                Unread = db.ChatMessages.Count(m =>
                    m.ConversationId == x.Conversation.Id && m.Sequence > x.Member.LastReadSequence && m.SenderId != userId && m.RecalledAtUtc == null),
                HasPriority = db.ChatMessages.Any(m => m.IsPriority
                    && m.ConversationId == x.Conversation.Id && m.Sequence > x.Member.LastReadSequence && m.SenderId != userId && m.RecalledAtUtc == null),
                Last = db.ChatMessages.FirstOrDefault(m =>
                    m.ConversationId == x.Conversation.Id && m.Sequence == x.Conversation.LastSequence && m.Sequence > x.Member.FromSequence),
            })
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(r => new ChatConversationRow(
            r.Conversation.Id,
            r.Conversation.Kind,
            r.Conversation.Name,
            r.Conversation.DepartmentId,
            r.Conversation.Kind == ChatConversationKind.Direct ? r.Other : null,
            r.Last is { } last ? new ChatPreview(last.SenderId, last.Text, last.ImageId is not null, last.RecalledAtUtc is not null) : null,
            r.Conversation.LastActivityAtUtc,
            r.Unread,
            r.HasPriority,
            r.IsAdmin,
            r.Conversation.IsEmergency))];
    }

    public async Task<ChatAccess?> FindAccessAsync(Guid conversationId, Guid userId, CancellationToken cancellationToken)
    {
        if (await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken).ConfigureAwait(false) is not { } conversation)
        {
            return null;
        }

        if (conversation.DepartmentId is { } departmentId)
        {
            return await InDepartment(departmentId).AnyAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false)
                ? new ChatAccess(conversation, false, 0)
                : null;
        }

        var member = await db.ChatMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == userId, cancellationToken)
            .ConfigureAwait(false);
        return member is null ? null : new ChatAccess(conversation, member.IsAdmin, member.FromSequence);
    }

    public async Task<Guid> GetOrCreateDirectAsync(Guid userId, Guid otherId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var key = ChatConversation.DirectKeyOf(userId, otherId);
        var id = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync(
            $"""
             SET XACT_ABORT ON;
             BEGIN TRANSACTION;
             INSERT INTO dbo.ChatConversations (Id, Kind, IsEmergency, DirectKey, LastSequence, Version, CreatedAtUtc, LastActivityAtUtc)
             SELECT {id}, {DirectKind}, 0, {key}, 0, 0, {nowUtc}, {nowUtc}
             WHERE NOT EXISTS (SELECT 1 FROM dbo.ChatConversations WITH (UPDLOCK, HOLDLOCK) WHERE DirectKey = {key});
             INSERT INTO dbo.ChatMembers (ConversationId, UserId, IsAdmin, JoinedAtUtc, FromSequence, LastReadSequence)
             SELECT c.Id, u.Id, 0, {nowUtc}, 0, 0 FROM dbo.ChatConversations c
             CROSS JOIN (VALUES ({userId}), ({otherId})) AS u(Id)
             WHERE c.Id = {id};
             COMMIT;
             """,
            cancellationToken).ConfigureAwait(false);
        return await db.ChatConversations.Where(c => c.DirectKey == key).Select(c => c.Id).SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ChatMessage>> ListMessagesAsync(
        Guid conversationId, long fromSequence, int take, CancellationToken cancellationToken)
    {
        var items = await db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Sequence > fromSequence)
            .OrderByDescending(m => m.Sequence)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        items.Reverse();
        return items;
    }

    public async Task<IReadOnlyList<ChatMessage>> ListMessagesByIdAsync(
        Guid conversationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await db.ChatMessages.AsNoTracking()
                .Where(m => m.ConversationId == conversationId && ids.Contains(m.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    public IAsyncEnumerable<ChatTextRow> ReadTextsAsync(Guid conversationId, long fromSequence, int take) =>
        db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Sequence > fromSequence && m.RecalledAtUtc == null && m.Text != null)
            .OrderByDescending(m => m.Sequence)
            .Take(take)
            .Select(m => new ChatTextRow(m.Id, m.Sequence, m.SenderId, m.SentAtUtc, m.Text!))
            .AsAsyncEnumerable();

    public async Task<IReadOnlyList<ChatReaderDto>> ListReadersAsync(ChatConversation conversation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return await Participants(conversation)
            .OrderBy(u => u.FullName)
            .Select(u => new ChatReaderDto(
                u.Id,
                u.FullName,
                db.ChatMembers.Where(m => m.ConversationId == conversation.Id && m.UserId == u.Id).Select(m => m.LastReadSequence).FirstOrDefault(),
                db.ChatMembers.Where(m => m.ConversationId == conversation.Id && m.UserId == u.Id).Select(m => m.FromSequence).FirstOrDefault()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ChatAppended> AppendAsync(
        Guid conversationId, Guid senderId, ChatDraft draft, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            // Dòng cuộc trò chuyện bị khóa tới khi ghi xong: số tin liên tục, không có tin nào hiện ra sau tin có số lớn hơn.
            var sequence = (await db.Database.SqlQuery<long>(
                    $"UPDATE dbo.ChatConversations SET LastSequence += 1, Version += 1, LastActivityAtUtc = {nowUtc} OUTPUT inserted.LastSequence AS Value WHERE Id = {conversationId}")
                .ToListAsync(ct).ConfigureAwait(false)).Single();
            var existing = await db.ChatMessages.AsNoTracking()
                .Where(m => m.SenderId == senderId && m.ClientId == draft.ClientId)
                .Select(m => (long?)m.Sequence)
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (existing is { } sent)
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                return new ChatAppended(sent, Duplicate: true);
            }

            ChatImage? picture = null;
            if (draft.Image is { } content)
            {
                picture = ChatImage.Create(conversationId, sequence, content.ContentType, content.Content, nowUtc);
                db.ChatImages.Add(picture);
                if (draft.Original is { } original)
                {
                    db.ChatImageOriginals.Add(ChatImageOriginal.Create(picture.Id, original.ContentType, original.Content, nowUtc));
                }
            }

            db.ChatMessages.Add(ChatMessage.Create(
                conversationId, sequence, senderId, draft.ClientId, draft.Text, picture?.Id, draft.IsPriority, draft.IsForwarded,
                draft.Original is null ? null : nowUtc + ChatImageOriginal.KeepFor, nowUtc,
                draft.EscalatedFromId, draft.EscalationStep, draft.ReplyToId, draft.CriticalNotificationId, draft.ExaminationAlertId,
                draft.SigningTimeRequestId));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await MarkReadAsync(conversationId, senderId, sequence, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return new ChatAppended(sequence, Duplicate: false);
        }, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListRecipientsAsync(ChatConversation conversation, Guid exceptUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return await Participants(conversation).Where(u => u.Id != exceptUserId).Select(u => u.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task MarkReadAsync(Guid conversationId, Guid userId, long sequence, CancellationToken cancellationToken) =>
        db.ChatMembers
            .Where(m => m.ConversationId == conversationId && m.UserId == userId && m.LastReadSequence < sequence)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LastReadSequence, sequence), cancellationToken);

    public async Task<bool> RecallAsync(
        Guid conversationId, Guid messageId, Guid senderId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Một câu lệnh gộp trong giao dịch: xóa hẳn chữ và hình, tăng phiên bản để màn hình đang mở tải lại.
        var affected = await db.Database.ExecuteSqlAsync(
            $"""
             SET XACT_ABORT ON;
             BEGIN TRANSACTION;
             UPDATE dbo.ChatConversations SET Version += 1 WHERE Id = {conversationId} AND EXISTS (
                 SELECT 1 FROM dbo.ChatMessages WHERE Id = {messageId} AND ConversationId = {conversationId} AND SenderId = {senderId} AND RecalledAtUtc IS NULL);
             DELETE i FROM dbo.ChatImages i JOIN dbo.ChatMessages m ON m.ImageId = i.Id
                 WHERE m.Id = {messageId} AND m.ConversationId = {conversationId} AND m.SenderId = {senderId};
             UPDATE dbo.ChatMessages SET TextEncrypted = NULL, ImageId = NULL, RevealUntilUtc = NULL, RecalledAtUtc = {nowUtc}
                 WHERE Id = {messageId} AND ConversationId = {conversationId} AND SenderId = {senderId} AND RecalledAtUtc IS NULL;
             COMMIT;
             """,
            cancellationToken).ConfigureAwait(false);
        return affected > 0;
    }

    public Task<ChatMessage?> FindMessageAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken) =>
        db.ChatMessages.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == messageId && m.ConversationId == conversationId && m.RecalledAtUtc == null, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListWaitingPriorityAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var messages = await db.ChatMessages.AsNoTracking()
            .Where(m => m.SentAtUtc > fromUtc && m.SentAtUtc <= toUtc && m.IsPriority && m.RecalledAtUtc == null
                // Tin kết quả nguy cấp có bước chuyển và nhắc riêng (quyết định 156).
                && m.CriticalNotificationId == null
                // Nhắc bác sĩ lập phiếu nhận định chỉ báo một lần (quyết định 181).
                && m.ExaminationAlertId == null)
            .Select(m => new { m.ConversationId, m.Sequence, m.SenderId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var waiting = new HashSet<Guid>();
        foreach (var group in messages.GroupBy(m => m.ConversationId))
        {
            var conversation = await db.ChatConversations.AsNoTracking().SingleAsync(c => c.Id == group.Key, cancellationToken).ConfigureAwait(false);
            var readers = await ListReadersAsync(conversation, cancellationToken).ConfigureAwait(false);
            waiting.UnionWith(readers
                .Where(r => group.Any(m => m.SenderId != r.UserId && m.Sequence > r.LastReadSequence))
                .Select(r => r.UserId));
        }

        return [.. waiting];
    }

    public Task<ChatMessage?> FindMessageByIdAsync(Guid messageId, CancellationToken cancellationToken) =>
        db.ChatMessages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == messageId && m.RecalledAtUtc == null, cancellationToken);

    public async Task<IReadOnlyList<ChatUnreadPriority>> ListUnreadPriorityAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await db.ChatMessages.AsNoTracking()
            .Where(m => m.SentAtUtc > fromUtc && m.SentAtUtc <= toUtc && m.IsPriority && m.RecalledAtUtc == null
                && m.EscalatedFromId == null && m.CriticalNotificationId == null && m.ExaminationAlertId == null
                && m.EscalationStep < ChatMessage.LastEscalationStep
                && db.ChatConversations.Any(c => c.Id == m.ConversationId && c.Kind == ChatConversationKind.Direct))
            .Join(
                db.ChatMembers, m => m.ConversationId, r => r.ConversationId, (m, r) => new { Message = m, Recipient = r })
            .Where(x => x.Recipient.UserId != x.Message.SenderId && x.Recipient.LastReadSequence < x.Message.Sequence
                && !db.ChatMessages.Any(c => c.EscalatedFromId == x.Message.Id && db.ChatMembers.Any(m =>
                    m.ConversationId == c.ConversationId && m.UserId != c.SenderId && m.LastReadSequence >= c.Sequence)))
            .OrderBy(x => x.Message.SentAtUtc)
            .Select(x => new ChatUnreadPriority(
                x.Message.Id, x.Message.SenderId, x.Recipient.UserId, x.Message.EscalationStep, x.Message.EscalatedAtUtc ?? x.Message.SentAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task SetEscalationStepAsync(Guid messageId, int step, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        db.ChatMessages.Where(m => m.Id == messageId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(m => m.EscalationStep, step).SetProperty(m => m.EscalatedAtUtc, (DateTimeOffset?)nowUtc), cancellationToken);

    public async Task<IReadOnlyList<ChatEscalationDto>> ListEscalationsAsync(
        Guid conversationId, Guid senderId, CancellationToken cancellationToken)
    {
        var originals = await db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.SenderId == senderId && m.EscalatedFromId == null && m.EscalationStep > 0
                && m.RecalledAtUtc == null)
            .OrderByDescending(m => m.Sequence)
            .Take(20)
            .Select(m => new { m.Id, m.EscalationStep })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (originals.Count == 0)
        {
            return [];
        }

        var ids = originals.Select(o => (Guid?)o.Id).ToList();
        var copies = await Copies(ids)
            .OrderBy(x => x.Message.EscalationStep)
            .Join(db.Users, x => x.Recipient.UserId, u => u.Id, (x, u) => new
            {
                x.Message.EscalatedFromId,
                x.Message.EscalationStep,
                u.FullName,
                Read = x.Recipient.LastReadSequence >= x.Message.Sequence,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. originals.Select(o => new ChatEscalationDto(
            o.Id,
            o.EscalationStep,
            [.. copies.Where(c => c.EscalatedFromId == o.Id).OrderBy(c => c.EscalationStep).ThenBy(c => c.FullName, StringComparer.CurrentCulture)
                .Select(c => new ChatEscalatedPersonDto(c.FullName, c.EscalationStep, c.Read))]))];
    }

    public async Task<IReadOnlyList<(Guid ConversationId, Guid MessageId, Guid RecipientId)>> ListCopiesAsync(
        Guid messageId, CancellationToken cancellationToken)
    {
        var rows = await Copies([messageId])
            .Select(x => new { x.Message.ConversationId, x.Message.Id, x.Recipient.UserId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(r => (r.ConversationId, r.Id, r.UserId))];
    }

    private sealed class Copy
    {
        public required ChatMessage Message { get; init; }

        public required ChatMember Recipient { get; init; }
    }

    /// <summary>Các bản tự chuyển còn nội dung và người nhận bản đó.</summary>
    private IQueryable<Copy> Copies(IReadOnlyCollection<Guid?> originalIds) =>
        db.ChatMessages.AsNoTracking()
            .Where(m => originalIds.Contains(m.EscalatedFromId) && m.RecalledAtUtc == null)
            .Join(db.ChatMembers, m => m.ConversationId, r => r.ConversationId, (m, r) => new Copy { Message = m, Recipient = r })
            .Where(x => x.Recipient.UserId != x.Message.SenderId);

    public async Task<IReadOnlyList<ChatEmergencyTeam>> ListTeamsAsync(CancellationToken cancellationToken) =>
        await db.ChatEmergencyTeams.AsNoTracking().Include(t => t.Members).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ChatEmergencyTeam?> GetTeamAsync(Guid id, CancellationToken cancellationToken) =>
        db.ChatEmergencyTeams.Include(t => t.Members).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(Guid conversationId, CancellationToken cancellationToken) =>
        db.ChatConversations.AnyAsync(c => c.Id == conversationId, cancellationToken);

    public void Add(ChatEmergencyTeam team) => db.ChatEmergencyTeams.Add(team);

    public void Remove(ChatEmergencyTeam team) => db.ChatEmergencyTeams.Remove(team);

    public Task<ChatPreference?> FindPreferenceAsync(Guid userId, CancellationToken cancellationToken) =>
        db.ChatPreferences.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListBusyAsync(IReadOnlyCollection<Guid> userIds, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        await db.ChatPreferences.Where(p => userIds.Contains(p.UserId) && p.BusyUntilUtc > nowUtc).Select(p => p.UserId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(ChatPreference preference) => db.ChatPreferences.Add(preference);

    public Task<ChatImage?> GetImageAsync(Guid id, CancellationToken cancellationToken) =>
        db.ChatImages.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<ChatImageOriginal?> GetOriginalAsync(Guid imageId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        db.ChatImageOriginals.AsNoTracking().FirstOrDefaultAsync(i => i.ImageId == imageId && i.ExpiresAtUtc > nowUtc, cancellationToken);

    public Task<ChatImageReveal?> FindRevealAsync(Guid imageId, Guid userId, CancellationToken cancellationToken) =>
        db.ChatImageReveals.FirstOrDefaultAsync(r => r.ImageId == imageId && r.UserId == userId, cancellationToken);

    public void Add(ChatImageReveal reveal) => db.ChatImageReveals.Add(reveal);

    public async Task<IReadOnlyList<ChatRevealDto>> ListRevealsAsync(Guid imageId, CancellationToken cancellationToken) =>
        await db.ChatImageReveals.Where(r => r.ImageId == imageId)
            .OrderByDescending(r => r.LastAtUtc)
            .Join(db.Users, r => r.UserId, u => u.Id, (r, u) => new ChatRevealDto(u.FullName, r.Count, r.LastAtUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task PurgeOriginalsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        while (await db.ChatImageOriginals.Where(i => i.ExpiresAtUtc <= nowUtc).OrderBy(i => i.ExpiresAtUtc).Take(100)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0)
        {
        }
    }

    public async Task<IReadOnlyList<(ChatPerson Person, bool IsAdmin)>> ListMembersAsync(ChatConversation conversation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var people = await People(Participants(conversation).OrderBy(u => u.FullName).ThenBy(u => u.UserName), cancellationToken).ConfigureAwait(false);
        var admins = (await db.ChatMembers.Where(m => m.ConversationId == conversation.Id && m.IsAdmin).Select(m => m.UserId)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();
        return [.. people.Select(p => (p, admins.Contains(p.Id)))];
    }

    public async Task<IReadOnlyList<ChatMember>> ListMemberRowsAsync(Guid conversationId, CancellationToken cancellationToken) =>
        await db.ChatMembers.Where(m => m.ConversationId == conversationId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<ChatPerson>> SearchStaffAsync(
        string? text, Guid exceptUserId, int take, CancellationToken cancellationToken)
    {
        var staff = Staff().Where(u => u.Id != exceptUserId);
        if (!string.IsNullOrWhiteSpace(text))
        {
            var term = text.Trim();
            staff = staff.Where(u => u.FullName.Contains(term) || db.Departments.Any(d => d.Id == u.DepartmentId && d.Name.Contains(term)));
        }

        return People(staff.OrderBy(u => u.FullName).ThenBy(u => u.UserName).Take(take), cancellationToken);
    }

    public async Task<IReadOnlyList<ChatPerson>> ListPeopleAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await People(db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)), cancellationToken).ConfigureAwait(false);

    public void Add(ChatConversation conversation) => db.ChatConversations.Add(conversation);

    public void Add(ChatMember member) => db.ChatMembers.Add(member);

    public void Remove(ChatMember member) => db.ChatMembers.Remove(member);

    public async Task<int> PurgeAsync(DateTimeOffset beforeUtc, CancellationToken cancellationToken)
    {
        // Xóa từng phần để không khóa bảng lâu khi giảm số ngày lưu.
        while (await db.ChatImages.Where(i => i.SentAtUtc < beforeUtc).OrderBy(i => i.SentAtUtc).Take(100)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0)
        {
        }

        int total = 0, deleted;
        do
        {
            deleted = await db.ChatMessages.Where(m => m.SentAtUtc < beforeUtc).OrderBy(m => m.SentAtUtc).Take(PurgeBatch)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            total += deleted;
        }
        while (deleted > 0);

        // Mỗi lần gọi nhóm cấp cứu là một cuộc trò chuyện: hết tin thì bỏ khỏi danh sách của mọi người.
        await db.ChatConversations
            .Where(c => c.IsEmergency && c.LastActivityAtUtc < beforeUtc)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return total;
    }

    private sealed class Membership
    {
        public required ChatMember Member { get; init; }

        public required ChatConversation Conversation { get; init; }
    }

    /// <summary>Các cuộc trò chuyện của một người; nhóm khoa thì xét khoa/phòng hiện tại của tài khoản.</summary>
    private IQueryable<Membership> Mine(Guid userId) =>
        db.ChatMembers.Where(m => m.UserId == userId)
            .Join(db.ChatConversations, m => m.ConversationId, c => c.Id, (m, c) => new Membership { Member = m, Conversation = c })
            .Where(x => x.Conversation.DepartmentId == null || db.Users.Any(u => u.Id == userId
                && (u.DepartmentId == x.Conversation.DepartmentId || u.AdditionalDepartments.Any(d => d.DepartmentId == x.Conversation.DepartmentId))));

    private IQueryable<User> InDepartment(Guid departmentId) =>
        Staff().Where(u => u.DepartmentId == departmentId || u.AdditionalDepartments.Any(d => d.DepartmentId == departmentId));

    /// <summary>Người ở trong cuộc trò chuyện; nhóm khoa là nhân viên đang thuộc khoa.</summary>
    private IQueryable<User> Participants(ChatConversation conversation)
    {
        var id = conversation.Id;
        return conversation.DepartmentId is { } departmentId
            ? InDepartment(departmentId)
            : db.Users.AsNoTracking().Where(u => db.ChatMembers.Any(m => m.ConversationId == id && m.UserId == u.Id));
    }

    private async Task<IReadOnlyList<ChatPerson>> People(IQueryable<User> users, CancellationToken cancellationToken) =>
        await users
            .Select(u => new ChatPerson(
                u.Id, u.FullName, u.Title, db.Departments.Where(d => d.Id == u.DepartmentId).Select(d => d.Name).FirstOrDefault(), u.Email,
                Staff().Any(s => s.Id == u.Id),
                db.ChatPreferences.Where(p => p.UserId == u.Id).Select(p => p.BusyUntilUtc).FirstOrDefault()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Nhân viên đang sử dụng: có ít nhất một quyền không thuộc <see cref="PermissionCatalog.NonStaffCodes"/>, như
    /// <see cref="PermissionCatalog.IsStaff"/> lúc đăng nhập. Loại tài khoản đơn vị gửi mẫu, kiosk, màn hình.
    /// </summary>
    private IQueryable<User> Staff()
    {
        string[] outside = [.. PermissionCatalog.NonStaffCodes];
        var staffRoleIds = db.Roles.Where(r => r.Permissions.Any(p => !outside.Contains(p.PermissionCode))).Select(r => r.Id);
        return db.Users.AsNoTracking().Where(u => u.DeletedAtUtc == null && u.IsActive && u.SampleUnitId == null
            && u.Roles.Any(ur => staffRoleIds.Contains(ur.RoleId)));
    }
}
