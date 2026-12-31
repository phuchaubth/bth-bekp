using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Application.Notifications;
using Consent.Domain.Authorization;
using Consent.Domain.Notifications;

namespace Consent.Application.Emr;

/// <param name="ReceivesNotices">
/// Có thiết bị nhận loại thông báo <see cref="PushTopics.Work"/>, loại mà việc đẩy lên HIS dùng; không có thì phần mềm báo mà người này không thấy.
/// </param>
public sealed record EmrPersonDto(Guid Id, string FullName, string? Title, bool ReceivesNotices);

/// <summary>
/// Người phụ trách việc đẩy lên HIS, nhận báo lỗi (quyết định 206): tài khoản đang sử dụng mở trang Đẩy lên HIS thấy được phiếu của mọi khoa,
/// cả hai loại. Báo cho người chỉ thấy phiếu khoa mình thì họ mở ra danh sách trống.
/// </summary>
public sealed class EmrContacts(IRoleRepository roles, IUserRepository users, IPushSubscriptionRepository subscriptions, IPushSender push)
{
    private static readonly string[] ReadsAssessments =
        [Permissions.AssessmentsRead, Permissions.AssessmentsRecord, Permissions.AssessmentsRecordDoctor];

    /// <summary>Theo họ tên.</summary>
    public async Task<IReadOnlyList<EmrPersonDto>> ListAsync(CancellationToken cancellationToken)
    {
        var byId = (await roles.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id);
        var senders = byId.Values.Where(r => PermissionResolver.Resolve([r]).Contains(Permissions.EmrSend)).Select(r => r.Id).ToList();
        if (senders.Count == 0)
        {
            return [];
        }

        var people = (await users.ListActiveInRolesAsync(senders, cancellationToken).ConfigureAwait(false))
            .Where(u =>
            {
                var permissions = PermissionResolver.Resolve(u.RoleIds.Where(byId.ContainsKey).Select(id => byId[id]));
                return !u.IsDeleted && permissions.Contains(Permissions.ScopeAllDepartments) && permissions.Contains(Permissions.ConsentsRead)
                    && ReadsAssessments.Any(permissions.Contains);
            })
            .OrderBy(u => u.FullName, StringComparer.Ordinal)
            .ToList();
        var reachable = push.IsEnabled && people.Count > 0
            ? (await subscriptions.ListForActiveUsersAsync([.. people.Select(p => p.Id)], cancellationToken).ConfigureAwait(false))
                .Where(s => s.Wants(PushTopics.Work))
                .Select(s => s.UserId)
                .ToHashSet()
            : [];
        return [.. people.Select(p => new EmrPersonDto(p.Id, p.FullName, p.Title, reachable.Contains(p.Id)))];
    }
}
