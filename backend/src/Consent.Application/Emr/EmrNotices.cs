using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Notifications;
using Consent.Domain.Emr;
using Consent.Domain.Notifications;

namespace Consent.Application.Emr;

/// <summary>Việc đẩy lên HIS đang cần người phụ trách.</summary>
/// <param name="Removals">Bản phải gỡ trên HIS.</param>
/// <param name="Failed">Phiếu tự gửi bị lỗi, phần mềm không tự gửi lại.</param>
/// <param name="Overdue">Phiếu ký quá 24 giờ mà chưa lên HIS vì lý do khác; <paramref name="AwaitingLink"/> là số phiếu trong đó chờ người ký liên kết.</param>
internal sealed record EmrTroubles(EmrRemovalTotals Removals, int Failed, int Overdue, int AwaitingLink, EmrQueueStop? Stop)
{
    public bool Any => Removals.Count + Failed + Overdue > 0 || Stop is { NeedsFix: true };
}

/// <summary>
/// Báo người phụ trách khi việc đẩy lên HIS cần người xem (quyết định 206): gộp thành một tin, chỉ có số lượng, không có thông tin người bệnh. Mỗi ngày
/// nhiều nhất một tin nhắc; báo thêm ngay khi có bản mới phải gỡ trên HIS hoặc hàng dừng vì sai cấu hình. Không báo ban đêm.
/// </summary>
public sealed class EmrNotices(
    EmrSettingsService settings,
    EmrReconciliation reconciliation,
    IEmrGateway gateway,
    IEmrRepository emr,
    EmrQueueState queue,
    PushNotifier push,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    private const int FirstHour = 8;
    private const int LastHour = 20;

    /// <summary>Ký quá thế này mà chưa lên HIS thì báo.</summary>
    internal static readonly TimeSpan OverdueAfter = TimeSpan.FromHours(24);

    /// <summary>Lỗi cấu hình thoáng qua (HIS khởi động lại, CNTT đang sửa) thì chưa báo.</summary>
    internal static readonly TimeSpan StoppedFor = TimeSpan.FromMinutes(30);

    public async Task NotifyAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var local = now.ToOffset(ConsentFormService.VietnamOffset);
        if (gateway.Target is not { } target || local.Hour is < FirstHour or >= LastHour)
        {
            return;
        }

        var recipients = await settings.AlertRecipientsAsync(cancellationToken).ConfigureAwait(false);
        if (recipients.Count == 0)
        {
            return;
        }

        var troubles = await FindAsync(target, cancellationToken).ConfigureAwait(false);
        if (!IsDue(troubles, await settings.LastNoticeAsync(cancellationToken).ConfigureAwait(false), now))
        {
            return;
        }

        // Ghi nhận trước rồi mới báo: lỡ lỗi giữa chừng thì mất một tin, không báo dồn dập mỗi lượt.
        await settings.RecordNoticeAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        push.Notify(recipients, Compose(troubles, now));
    }

    private async Task<EmrTroubles> FindAsync(EmrTarget target, CancellationToken cancellationToken)
    {
        var scope = EmrFormScope.Everything(target);
        var removals = await emr.CountRemovalsAsync(scope, cancellationToken).ConfigureAwait(false);
        var auto = await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false);
        if (auto?.EarliestSigning(clock.UtcNow) is not { } from)
        {
            return new EmrTroubles(removals, 0, 0, 0, null);
        }

        var recent = await reconciliation.CountAsync(scope, from, clock.UtcNow, auto, cancellationToken).ConfigureAwait(false);
        var old = await reconciliation.CountAsync(scope, from, clock.UtcNow - OverdueAfter, auto, cancellationToken).ConfigureAwait(false);

        // Mẫu chưa chọn nơi lưu là mẫu bệnh viện chưa dùng với HIS: ngày nào cũng nhắc thì tin báo hết tác dụng. Trang Đẩy lên HIS vẫn hiện các phiếu đó.
        int Late(params EmrFormState[] states) => old.Where(c => c.HasPlace && states.Contains(c.State)).Sum(c => c.Count);
        return new EmrTroubles(
            removals,
            recent.Where(c => c.State == EmrFormState.Failed).Sum(c => c.Count),
            Late(EmrFormState.Waiting, EmrFormState.Sending, EmrFormState.AwaitingLink, EmrFormState.NotReady, EmrFormState.Ready),
            Late(EmrFormState.AwaitingLink),
            queue.Stop);
    }

    internal static bool IsDue(EmrTroubles troubles, DateTimeOffset? lastNoticeAtUtc, DateTimeOffset nowUtc)
    {
        var fixNeededAt = troubles.Stop is { NeedsFix: true } stop && stop.SinceUtc + StoppedFor <= nowUtc ? stop.SinceUtc + StoppedFor : (DateTimeOffset?)null;
        if (lastNoticeAtUtc is not { } last)
        {
            return troubles.Any && (fixNeededAt is not null || troubles with { Stop = null } is { Any: true });
        }

        return troubles.Removals.NewestAtUtc > last
            || fixNeededAt > last
            || (EmrSettingsService.VietnamDay(last) < EmrSettingsService.VietnamDay(nowUtc)
                && (fixNeededAt is not null || troubles with { Stop = null } is { Any: true }));
    }

    internal static PushPayload Compose(EmrTroubles troubles, DateTimeOffset nowUtc)
    {
        var lines = new List<string>();
        if (troubles.Stop is { NeedsFix: true })
        {
            lines.Add("Phần mềm đang dừng gửi vì sai cấu hình hoặc thiếu quyền trên HIS");
        }

        if (troubles.Removals.Count > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{troubles.Removals.Count} bản cần gỡ trên HIS"));
        }

        if (troubles.Failed > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{troubles.Failed} phiếu gửi lỗi"));
        }

        if (troubles.Overdue > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{troubles.Overdue} phiếu ký quá 24 giờ chưa lên HIS")
                + (troubles.AwaitingLink > 0
                    ? string.Create(CultureInfo.InvariantCulture, $" ({troubles.AwaitingLink} phiếu chờ người ký liên kết tài khoản HIS)")
                    : string.Empty));
        }

        var today = EmrSettingsService.VietnamDay(nowUtc);
        var url = troubles.Removals.Count > 0
            ? "/day-len-his?tab=can-go"
            : string.Create(
                CultureInfo.InvariantCulture, $"/day-len-his?tab=doi-chieu&tu={today.AddDays(1 - EmrFilingService.MaxDays):yyyy-MM-dd}&den={today:yyyy-MM-dd}");
        return new PushPayload(PushTopics.Work, "Đẩy lên HIS cần xử lý", string.Join("; ", lines) + ".", url, "emr-notice");
    }
}
