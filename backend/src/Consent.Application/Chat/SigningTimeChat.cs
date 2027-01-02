using Consent.Application.SigningTimes;
using Consent.Domain.Authorization;
using Consent.Domain.SigningTimes;

namespace Consent.Application.Chat;

/// <summary>
/// Đề xuất thời gian ký chờ duyệt thì nhắn riêng từng người duyệt của bước đó, đứng tên người đề xuất để người duyệt trả lời được
/// (quyết định 182). Báo lên điện thoại như tin thường. Tin chỉ có số phiếu, không có lý do vì lý do là chữ tự gõ.
/// </summary>
public sealed class SigningTimeChat(ChatSettingsService settings, ChatStaffFinder staff, ChatNotifier notifier) : ISigningTimeChat
{
    public async Task<IReadOnlySet<Guid>> NotifyApproversAsync(SigningTimeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var told = new HashSet<Guid>();
        try
        {
            if (!(await settings.GetAsync(cancellationToken).ConfigureAwait(false)).Enabled
                || (await staff.ReachableAsync([request.RequestedByUserId], new HashSet<Guid>(), cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                return told;
            }

            var approvers = request.Status == SigningTimeStatus.PendingDepartment
                ? await staff.WithPermissionAsync(Permissions.SigningTimeApproveDepartment, request.DepartmentId, cancellationToken).ConfigureAwait(false)
                : await staff.WithPermissionAsync(Permissions.SigningTimeApprovePlanning, null, cancellationToken).ConfigureAwait(false);
            // Không tự duyệt đề xuất của mình; một người không duyệt cả hai bước.
            HashSet<Guid> except = [request.RequestedByUserId, request.DepartmentDecidedByUserId ?? Guid.Empty];
            var text = $"Tin tự động: đề xuất thời gian ký chờ bạn duyệt. {request.SubjectTitle}, số {request.SubjectNumber}.";
            foreach (var person in await staff.ReachableAsync(approvers, except, cancellationToken).ConfigureAwait(false))
            {
                await notifier.SendAsync(
                    request.RequestedByUserId,
                    person.Id,
                    new ChatDraft(Guid.CreateVersion7(), text, null, false, false, SigningTimeRequestId: request.Id),
                    cancellationToken).ConfigureAwait(false);
                told.Add(person.Id);
            }
        }
#pragma warning disable CA1031 // Đề xuất đã lưu: không nhắn được thì người chưa nhận tin vẫn được báo theo cách cũ.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
        }

        return told;
    }
}
