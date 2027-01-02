using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>
/// Từng việc của hàng tự gửi (quyết định 206): tìm phiếu tới lượt, gửi một phiếu, hỏi lại HIS về lần ghi chưa rõ kết quả.
/// <see cref="EmrQueueRunner"/> gọi mỗi việc trong một phạm vi riêng, để phiếu lỗi không làm hỏng phiếu sau.
/// </summary>
public sealed class EmrAutoSender(
    EmrAutoForms forms,
    EmrFormReader reader,
    EmrSender sender,
    EmrSettingsService settings,
    IEmrGateway gateway,
    IEmrRepository emr,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    internal async Task<IReadOnlyList<EmrDueForm>> ListDueAsync(int take, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        return await forms.CurrentAsync(cancellationToken).ConfigureAwait(false) is { } current
            ? await emr.ListDueAsync(current.Search, now.AddMinutes(-current.WaitMinutes), now, take, cancellationToken).ConfigureAwait(false)
            : [];
    }

    /// <summary>
    /// Gửi một phiếu tới lượt, đứng tên người ký. Từ lúc liệt kê tới lúc gửi có thể đã đổi nhiều thứ, nên hỏi lại hết: công tắc, phiếu còn đúng bản
    /// ký đó không, người ký còn dùng tài khoản và còn liên kết HIS không. Không còn đủ thì bỏ qua (<c>null</c>).
    /// </summary>
    internal async Task<EmrSendStep?> SendAsync(EmrDueForm due, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(due);
        if (gateway.Target is not { } target
            || await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false) is not { } auto
            || await reader.LoadAsync(new EmrFormKey(due.Kind, due.FormId), cancellationToken).ConfigureAwait(false) is not { } form
            || form.SignedAtUtc != due.SignedAtUtc
            || form.SignerUserId is not { } signerId
            || await users.GetByIdAsync(signerId, cancellationToken).ConfigureAwait(false) is not { IsActive: true, IsDeleted: false } signer
            || await emr.GetLinkAsync(target, signerId, cancellationToken).ConfigureAwait(false) is not { } link)
        {
            return null;
        }

        return await sender.SendAsync(
            form, new EmrSendOrder(target, signerId, signer.FullName, link.EmployeeId, Automatic: true, Auto: auto), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gửi phiếu này thì phần mềm gặp lỗi không lường trước: ghi lại để phiếu xuống cuối hàng, không chặn các phiếu khác và không mất dấu.
    /// </summary>
    internal async Task PostponeAsync(EmrDueForm due, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(due);
        if (gateway.Target is not { } target)
        {
            return;
        }

        var now = clock.UtcNow;
        var submission = await emr.GetSubmissionAsync(target, due.Kind, due.FormId, due.SignedAtUtc, cancellationToken).ConfigureAwait(false);
        if (submission is null)
        {
            submission = EmrSubmission.Start(
                target, due.Kind, due.FormId, due.SignedAtUtc, due.SignerId, due.SignerName, automatic: true, now);
            emr.Add(submission);
        }
        else if (submission.IsLeftToPeople || submission.Status == EmrSubmissionStatus.Sent)
        {
            return;
        }
        else if (submission.CanStart(now))
        {
            submission.Restart(due.SignerId, due.SignerName, automatic: true, now);
        }

        submission.MarkWaiting(
            "Phần mềm gặp lỗi khi gửi phiếu này, sẽ tự thử lại. Vẫn lỗi thì báo quản trị hệ thống.", now + EmrSender.RetryAfter(now - due.SignedAtUtc), now);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Hỏi HIS về những lần ghi chưa rõ kết quả mà phiếu đã thu hồi, mở lại hoặc ký lại: HIS có thì thành bản cần gỡ, không có thì thôi.
    /// </summary>
    /// <returns>Câu trả lời cuối cùng, không trả lời được thì dừng ở đó; <c>null</c> khi không có gì phải hỏi.</returns>
    internal async Task<EmrCheckResult?> ConfirmAbandonedAsync(int take, CancellationToken cancellationToken)
    {
        if (gateway.Target is not { } target)
        {
            return null;
        }

        EmrCheckResult? check = null;
        foreach (var submission in await emr.ListUnconfirmedAsync(target, clock.UtcNow, take, cancellationToken).ConfigureAwait(false))
        {
            if (await reader.LoadAsync(new EmrFormKey(submission.FormKind, submission.FormId), cancellationToken).ConfigureAwait(false) is not { } form)
            {
                continue;
            }

            check = await sender.ConfirmAsync(form, submission, cancellationToken).ConfigureAwait(false);
            if (check.Status == EmrCheckStatus.Unavailable)
            {
                return check;
            }

            if (check.Status == EmrCheckStatus.NotAttached)
            {
                submission.Skip("Phiếu đã thu hồi hoặc mở lại trước khi lên HIS.", clock.UtcNow);
            }

            await SaveAsync(cancellationToken).ConfigureAwait(false);
        }

        return check;
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            // Có người vừa gửi đúng phiếu này: họ đã ghi kết quả mới hơn.
            unitOfWork.RejectChanges();
        }
    }
}
