using Consent.Application.Abstractions;
using Consent.Domain.Emr;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Application.Emr;

/// <summary>
/// Một lượt của hàng tự gửi phiếu đã ký lên HIS (quyết định 206), chạy mỗi phút. Không quét HIS: chỉ gọi HIS khi có phiếu tới lượt hoặc có lần ghi
/// chưa rõ kết quả. Hai phiếu liên tiếp gặp lỗi mà phiếu khác cũng có thể gặp thì thôi thử tiếp; lượt đó không gửi được phiếu nào thì cả hàng nghỉ rồi
/// thử lại thưa dần (<see cref="EmrQueueState"/>). Một phiếu lỗi riêng thì phiếu đó xuống cuối hàng.
/// </summary>
public sealed class EmrQueueRunner(IServiceScopeFactory scopes, EmrQueueState state, IClock clock)
{
    /// <summary>Số phiếu nhiều nhất mỗi lượt; còn thì lượt sau làm tiếp.</summary>
    internal const int MaxPerRun = 50;

    private const int FailuresInARow = 2;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var errors = new List<Exception>();
        if (await InScopeAsync((EmrSettingsService settings) => settings.IsActiveAsync(cancellationToken)).ConfigureAwait(false))
        {
            if (!state.IsResting(clock.UtcNow))
            {
                await TryAsync(() => ConfirmAbandonedAsync(cancellationToken), errors, cancellationToken).ConfigureAwait(false);
            }

            if (!state.IsResting(clock.UtcNow))
            {
                await TryAsync(() => SendDueAsync(errors, cancellationToken), errors, cancellationToken).ConfigureAwait(false);
            }

            state.Ran(clock.UtcNow);
        }
        else
        {
            state.Resume();
        }

        // Tắt công tắc rồi vẫn báo: phiếu thu hồi mà bản cũ còn trên HIS thì vẫn phải có người gỡ.
        if (state.TakeNoticeCheck(clock.UtcNow))
        {
            await TryAsync(() => InScopeAsync((EmrNotices notices) => notices.NotifyAsync(cancellationToken)), errors, cancellationToken).ConfigureAwait(false);
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(errors);
        }
    }

    private async Task ConfirmAbandonedAsync(CancellationToken cancellationToken)
    {
        var last = await InScopeAsync((EmrAutoSender sender) => sender.ConfirmAbandonedAsync(MaxPerRun, cancellationToken)).ConfigureAwait(false);
        if (last?.Status == EmrCheckStatus.Unavailable)
        {
            state.Rest(
                $"Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa{EmrReason.InBrackets(last.Reason)}.",
                last.Fault == EmrFault.Configuration,
                unanswered: true,
                clock.UtcNow);
        }
        else if (last is not null)
        {
            state.Answered();
        }
    }

    private async Task SendDueAsync(List<Exception> errors, CancellationToken cancellationToken)
    {
        var due = await InScopeAsync((EmrAutoSender sender) => sender.ListDueAsync(MaxPerRun, cancellationToken)).ConfigureAwait(false);
        var failures = 0;
        var sent = false;
        var answered = false;
        EmrSendStep? lastFailure = null;
        foreach (var form in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var failed = errors.Count;
            EmrSendStep? step = null;
            await TryAsync(
                async () => step = await InScopeAsync((EmrAutoSender sender) => sender.SendAsync(form, cancellationToken)).ConfigureAwait(false),
                errors,
                cancellationToken).ConfigureAwait(false);
            if (errors.Count > failed)
            {
                await TryAsync(() => InScopeAsync((EmrAutoSender sender) => sender.PostponeAsync(form, cancellationToken)), errors, cancellationToken).ConfigureAwait(false);
            }

            if (step is null)
            {
                continue;
            }

            sent |= step.Item.Outcome == EmrSendOutcome.Sent;
            answered |= step.OnlyThisForm;
            (failures, lastFailure) = step.OthersMayFail ? (failures + 1, step) : (0, null);
            if (failures == FailuresInARow)
            {
                break;
            }
        }

        if (lastFailure is not null && !sent)
        {
            state.Rest(lastFailure.Item.Message, lastFailure.Problem == EmrProblem.Configuration, lastFailure.Unanswered, clock.UtcNow);
        }
        else if (answered)
        {
            state.Answered();
        }
    }

    private async Task<TResult> InScopeAsync<TService, TResult>(Func<TService, Task<TResult>> run)
        where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TService>()).ConfigureAwait(false);
    }

    private async Task InScopeAsync<TService>(Func<TService, Task> run)
        where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        await run(scope.ServiceProvider.GetRequiredService<TService>()).ConfigureAwait(false);
    }

    private static async Task TryAsync(Func<Task> run, List<Exception> errors, CancellationToken cancellationToken)
    {
        try
        {
            await run().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Một việc lỗi không được làm các việc sau không chạy; người gọi ghi nhật ký.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            errors.Add(exception);
        }
    }
}
