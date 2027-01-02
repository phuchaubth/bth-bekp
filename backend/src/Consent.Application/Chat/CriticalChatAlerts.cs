using System.Security.Cryptography;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Attendance;
using Consent.Application.ConsentForms;
using Consent.Application.CriticalResults;
using Consent.Application.Notifications;
using Consent.Domain.Attendance;
using Consent.Domain.Auditing;
using Consent.Domain.CriticalResults;
using Consent.Domain.Notifications;

namespace Consent.Application.Chat;

/// <summary>
/// Kết quả nguy cấp báo qua Trao đổi nội bộ (quyết định 156). Khoa cận lâm sàng vừa báo thì gửi tin vào nhóm của khoa nhận; khoa chưa bấm
/// xác nhận đã nhận thì cứ sau mỗi lần chờ lại chuyển: người đang trực của khoa, Trưởng khoa, rồi Phòng KHTH (giờ hành chánh) hoặc trực
/// lãnh đạo (ngoài giờ) cùng khoa cận lâm sàng, sau đó nhắc lại. Chỉ dừng khi hồ sơ đã được xác nhận, trả lại hoặc hủy; đọc tin chưa tính.
/// Tin không có tên, mã người bệnh, giá trị kết quả vì nhóm khoa có người không được xem hồ sơ.
/// </summary>
public sealed class CriticalChatAlerts(
    IChatRepository chat,
    ICriticalResultRepository critical,
    IDepartmentRepository departments,
    IAttendanceRepository attendance,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    IClock clock,
    ChatSettingsService settings,
    ChatDutyFinder duty,
    ChatStaffFinder staff,
    PushNotifier push)
{
    /// <summary>Lần báo ghi lâu hơn thế này thì thôi chuyển, thôi nhắc: hồ sơ bỏ quên không làm phiền lãnh đạo cả ngày.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(2);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var config = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!config.Enabled)
        {
            return;
        }

        // Kể cả khi vừa tắt chức năng: tin đã gửi vẫn phải thôi báo đỏ khi khoa đã nhận.
        await chat.SettleCriticalAsync(cancellationToken).ConfigureAwait(false);
        if (!config.CriticalEnabled)
        {
            return;
        }

        var since = clock.UtcNow - GiveUpAfter;
        var waiting = (await critical.ListAwaitingAcknowledgementAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => r.CurrentNotification is { } n && n.RecordedAtUtc > since)
            .ToList();
        if (waiting.Count == 0)
        {
            return;
        }

        var names = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        List<Exception> errors = [];
        foreach (var result in waiting)
        {
            try
            {
                await AdvanceAsync(result, result.CurrentNotification!, config, names, cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Một hồ sơ lỗi không được làm các hồ sơ khác không được báo; lượt sau làm lại.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                errors.Add(ex);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(errors);
        }
    }

    /// <summary>Giờ hành chánh: thứ Hai đến thứ Sáu, không phải ngày lễ, trong khoảng giờ đã cấu hình.</summary>
    public static bool IsOfficeTime(DateTime local, AttendanceCalendar calendar, ChatSettingsDto config)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(config);
        var time = TimeOnly.FromDateTime(local);
        var (start, end) = config.OfficeHours();
        return calendar.IsWorkingDay(DateOnly.FromDateTime(local)) && start <= time && time < end;
    }

    private async Task AdvanceAsync(
        CriticalResult result, CriticalNotification notification, ChatSettingsDto config, IReadOnlyDictionary<Guid, string> names,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var sending = names.GetValueOrDefault(result.SendingDepartmentId) ?? "Khoa cận lâm sàng";
        var receiving = names.GetValueOrDefault(notification.ReceivingDepartmentId) ?? "khoa nhận";
        var route = $"{sending} báo cho {receiving} lúc {notification.NotifiedAtUtc.ToOffset(ConsentFormService.VietnamOffset):HH:mm}";
        var last = notification.Escalations.MaxBy(e => e.Step);
        if (last is null)
        {
            // Không báo đẩy riêng: khoa nhận đã có thông báo "Kết quả nguy cấp mới" của hồ sơ.
            var group = await chat.GetOrCreateDepartmentAsync(notification.ReceivingDepartmentId, now, cancellationToken).ConfigureAwait(false);
            await SendAsync(
                notification, group, $"KẾT QUẢ NGUY CẤP {result.Number}: {route}. Mở hồ sơ để xem và bấm xác nhận đã nhận.", cancellationToken)
                .ConfigureAwait(false);
            await RecordAsync(notification, CriticalEscalationStep.Department, [], cancellationToken).ConfigureAwait(false);
            return;
        }

        if (now - (last.RemindedAtUtc ?? last.AtUtc) < TimeSpan.FromMinutes(config.CriticalMinutes))
        {
            return;
        }

        var except = new HashSet<Guid> { notification.NotifiedByUserId };
        var onDuty = await duty.ListAsync(config, cancellationToken).ConfigureAwait(false);
        var urgent = new PushPayload(
            PushTopics.Critical, "KẾT QUẢ NGUY CẤP CHƯA AI NHẬN", $"{route}. Bấm để xem.", "/?chat=1", $"critical-chat-{notification.Id:N}", Urgent: true);
        var again = urgent with { Title = "Gọi lại kết quả nguy cấp", Url = "/ket-qua-nguy-cap/khoa-bao", Body = $"{receiving} chưa xác nhận đã nhận. Hãy gọi điện hoặc tới khoa." };

        if (last.Step == CriticalEscalationStep.Leadership)
        {
            if (await critical.MarkRemindedAsync(notification.Id, last.RemindedAtUtc, now, cancellationToken).ConfigureAwait(false))
            {
                var remind = await LeadersAsync(config, onDuty, except, now, cancellationToken).ConfigureAwait(false);
                push.Notify(remind.Select(p => p.Id), urgent);
                push.Notify(notification.NotifiedByUserId, again);
            }

            return;
        }

        var step = last.Step;
        IReadOnlyList<ChatPerson> targets;
        do
        {
            // Bước không có ai để báo thì qua ngay bước sau, không chờ thêm.
            step++;
            targets = step switch
            {
                CriticalEscalationStep.OnDuty => await staff.ReachableAsync(
                    onDuty.Where(d => d.DepartmentId == notification.ReceivingDepartmentId).Select(d => d.UserId), except, cancellationToken).ConfigureAwait(false),
                CriticalEscalationStep.Head => await staff.ReachableAsync(
                    await staff.HeadsAsync(new HashSet<Guid> { notification.ReceivingDepartmentId }, cancellationToken).ConfigureAwait(false),
                    except,
                    cancellationToken).ConfigureAwait(false),
                _ => await LeadersAsync(config, onDuty, except, now, cancellationToken).ConfigureAwait(false),
            };
        }
        while (targets.Count == 0 && step < CriticalEscalationStep.Leadership);

        var people = targets.Select(p => p.FullName).Order(StringComparer.CurrentCulture).ToList();
        foreach (var target in targets)
        {
            var direct = await chat.GetOrCreateDirectAsync(notification.NotifiedByUserId, target.Id, now, cancellationToken).ConfigureAwait(false);
            await SendAsync(
                notification,
                direct,
                $"KẾT QUẢ NGUY CẤP {result.Number} CHƯA AI NHẬN: {route}, khoa chưa xác nhận đã nhận. "
                    + (step == CriticalEscalationStep.Leadership ? "Đề nghị chỉ đạo khoa nhận ngay." : "Mở hồ sơ để xem và xác nhận ngay."),
                cancellationToken).ConfigureAwait(false);
        }

        if (step == CriticalEscalationStep.Leadership)
        {
            var lab = await chat.GetOrCreateDepartmentAsync(result.SendingDepartmentId, now, cancellationToken).ConfigureAwait(false);
            await SendAsync(
                notification,
                lab,
                $"KẾT QUẢ NGUY CẤP {result.Number}: {receiving} CHƯA AI NHẬN, GỌI ĐIỆN NGAY hoặc cử người tới khoa. "
                    + (people.Count == 0 ? "Không tìm được Phòng KHTH hay trực lãnh đạo trên phần mềm để báo." : $"Đã báo: {string.Join(", ", people)}."),
                cancellationToken).ConfigureAwait(false);
        }

        if (!await RecordAsync(notification, step, people, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        push.Notify(targets.Select(p => p.Id), urgent);
        if (step == CriticalEscalationStep.Leadership)
        {
            push.Notify(notification.NotifiedByUserId, again);
        }
    }

    /// <summary>Giờ hành chánh là Phòng KHTH; ngoài giờ, hoặc Phòng KHTH không có ai, là lịch trực lãnh đạo đã duyệt.</summary>
    private async Task<IReadOnlyList<ChatPerson>> LeadersAsync(
        ChatSettingsDto config, IReadOnlyList<ChatOnDuty> onDuty, HashSet<Guid> except, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var local = nowUtc.ToOffset(ConsentFormService.VietnamOffset).DateTime;
        var today = DateOnly.FromDateTime(local);
        var calendar = new AttendanceCalendar(
            (await attendance.ListHolidaysAsync(today, today, cancellationToken).ConfigureAwait(false)).Select(h => h.Date));
        if (IsOfficeTime(local, calendar, config))
        {
            var office = await staff.ReachableAsync(
                await staff.PlanningOfficeAsync(cancellationToken).ConfigureAwait(false), except, cancellationToken).ConfigureAwait(false);
            if (office.Count > 0)
            {
                return office;
            }
        }

        var title = Fold(config.LeaderRoster);
        return await staff.ReachableAsync(
            onDuty.Where(d => d.DepartmentId is null && d.Title is { } name && Fold(name) == title).Select(d => d.UserId), except, cancellationToken)
            .ConfigureAwait(false);
    }

    private static string Fold(string text) => ChatTextSearch.Fold(ChatTextSearch.Compose(text.Trim()));

    private Task<ChatAppended> SendAsync(CriticalNotification notification, Guid conversationId, string text, CancellationToken cancellationToken) =>
        // Mã tin cố định theo lần báo và cuộc trò chuyện, nội dung khác bước thì khác mã: dịch vụ dừng giữa chừng rồi làm lại không gửi trùng.
        chat.AppendAsync(
            conversationId,
            notification.NotifiedByUserId,
            new ChatDraft(ClientIdOf(notification.Id, conversationId, text), text, null, true, false, CriticalNotificationId: notification.Id),
            clock.UtcNow,
            cancellationToken);

    private async Task<bool> RecordAsync(
        CriticalNotification notification, CriticalEscalationStep step, IReadOnlyCollection<string> people, CancellationToken cancellationToken)
    {
        if (!await critical.RecordEscalationAsync(CriticalEscalation.Create(notification.Id, step, people, clock.UtcNow), cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        auditLogs.Add(AuditLog.Create(
            clock.UtcNow, "Critical.Escalated", AuditActor.System, nameof(CriticalResult), notification.ResultId.ToString(),
            JsonSerializer.Serialize(new { step = step.ToString(), recipients = people.Count })));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static Guid ClientIdOf(Guid notificationId, Guid conversationId, string text) =>
        new(SHA256.HashData([.. notificationId.ToByteArray(), .. conversationId.ToByteArray(), .. System.Text.Encoding.UTF8.GetBytes(text)]).AsSpan(0, 16));
}
