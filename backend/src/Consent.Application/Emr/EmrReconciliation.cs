using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Domain.Emr;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>
/// Đối chiếu phiếu đã ký với HIS (quyết định 206): mỗi ngày bao nhiêu phiếu ký xong, bao nhiêu đã lên HIS, và những bản trên HIS phải gỡ vì phiếu đã
/// thu hồi, mở lại hoặc ký lại. Người dùng chỉ thấy phiếu của khoa mình như ở danh sách phiếu.
/// </summary>
public sealed class EmrReconciliation(
    EmrFormAccess access,
    IEmrGateway gateway,
    IEmrRepository emr,
    EmrSettingsService settings,
    EmrSender sender,
    EmrQueueState queue,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    /// <summary>Số bản cần gỡ nhiều nhất trong một danh sách; gỡ bớt thì các bản cũ hơn hiện ra.</summary>
    public const int MaxRemovals = 500;

    private static readonly Error NothingToRemove = Error.BusinessRule(
        "emr.nothing_to_remove", "Bản này không còn trong danh sách cần gỡ. Tải lại danh sách.");

    public async Task<Result<EmrSummaryDto>> SummarizeAsync(DateOnly? from, DateOnly? to, Guid? departmentId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var range = EmrFilingService.DaysOf(from, to, now);
        if (range.IsFailure)
        {
            return range.Error!;
        }

        var (first, last) = range.Value;
        if (gateway.Target is not { } target)
        {
            return new EmrSummaryDto(null, false, null, first, last, [], 0);
        }

        var auto = await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false);
        var scope = access.ScopeOf(target, departmentId);
        var counts = (await CountAsync(
                scope, EmrSettingsService.StartOfDayUtc(first), EmrSettingsService.StartOfDayUtc(last.AddDays(1)), auto, cancellationToken).ConfigureAwait(false))
            .ToLookup(c => c.Day);
        var days = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1)
            .Reverse()
            .Select(day =>
            {
                int Of(params EmrFormState[] states) => counts[day].Where(c => states.Contains(c.State)).Sum(c => c.Count);
                return new EmrDayDto(
                    first.AddDays(day),
                    counts[day].Sum(c => c.Count),
                    Of(EmrFormState.Sent),
                    Of(EmrFormState.Waiting, EmrFormState.Sending),
                    Of(EmrFormState.AwaitingLink),
                    Of(EmrFormState.Ready),
                    Of(EmrFormState.Failed),
                    Of(EmrFormState.NotReady),
                    Of(EmrFormState.Skipped));
            })
            .ToList();
        return new EmrSummaryDto(
            target,
            await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false),
            queue.Describe(auto, now),
            first,
            last,
            days,
            (await emr.CountRemovalsAsync(scope, cancellationToken).ConfigureAwait(false)).Count);
    }

    /// <summary>
    /// Đếm phiếu ký trong khoảng thời gian theo trạng thái và theo từng 24 giờ kể từ <paramref name="fromUtc"/>. <c>HasPlace</c>: mẫu phiếu đã chọn
    /// nơi lưu trên HIS.
    /// </summary>
    internal async Task<IReadOnlyList<(int Day, EmrFormState State, bool HasPlace, int Count)>> CountAsync(
        EmrFormScope scope, DateTimeOffset fromUtc, DateTimeOffset toUtc, EmrAutoSettings? auto, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var places = (await emr.ListPlacesAsync(scope.Target, cancellationToken).ConfigureAwait(false)).ToDictionary(p => (p.FormKind, p.TemplateCode));
        var groups = await emr.CountFormsAsync(scope, fromUtc, toUtc, auto?.EarliestSigning(now), now, cancellationToken).ConfigureAwait(false);
        return
        [
            .. groups.Select(g =>
            {
                var place = places.GetValueOrDefault((g.Kind, g.TemplateCode));
                var facts = new EmrFormFacts(
                    g.Status,
                    g.InProgress,
                    sender.MissingFor(place, g.HasEncounter, g.HasPatientCode, hasPdf: true) is null,
                    SendsItself: g.AfterStart && place is { FolderInpatient: false },
                    g.SignerActive,
                    g.SignerLinked);
                return (g.Day, facts.State, place is not null, g.Count);
            }),
        ];
    }

    public async Task<IReadOnlyList<EmrRemovalDto>> ListRemovalsAsync(CancellationToken cancellationToken) =>
        gateway.Target is { } target
            ? await emr.ListRemovalsAsync(access.ScopeOf(target), MaxRemovals, cancellationToken).ConfigureAwait(false)
            : [];

    /// <summary>Người phụ trách đã gỡ một bản trên HIS: đưa ra khỏi danh sách, có ghi nhật ký.</summary>
    public async Task<Result> MarkRemovedAsync(Guid submissionId, CancellationToken cancellationToken)
    {
        var submission = await emr.GetSubmissionAsync(submissionId, cancellationToken, forChange: true).ConfigureAwait(false);
        if (submission is null
            || await access.LoadAsync(new EmrFormKey(submission.FormKind, submission.FormId), cancellationToken).ConfigureAwait(false) is not { } form)
        {
            return Result.Failure(Error.NotFound("emr.submission_not_found", "Không tìm thấy lần gửi này."));
        }

        if (!submission.IsOnHis || submission.SignedAtUtc == form.SignedAtUtc)
        {
            return Result.Failure(NothingToRemove);
        }

        submission.MarkRemoved(clock.UtcNow);
        form.Audit(AuditActions.EmrCopyRemoved, new { number = form.FormNo, attachmentId = submission.AttachmentId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
