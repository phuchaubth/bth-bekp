using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;

namespace Consent.Application.Notifications;

/// <summary>
/// Nghiệp vụ gọi sau khi đã lưu thay đổi để báo cho người liên quan (quyết định 98). Không báo cho chính người đang thao tác; tắt thông
/// báo đẩy thì không làm gì. Chỉ đưa vào hàng đợi, không chờ gửi xong.
/// </summary>
public sealed class PushNotifier(IPushSender sender, PushQueue queue, ICurrentUser currentUser, PushAudience audience)
{
    public bool IsEnabled => sender.IsEnabled;

    public void Notify(IEnumerable<Guid> userIds, PushPayload payload)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentNullException.ThrowIfNull(payload);
        if (!sender.IsEnabled)
        {
            return;
        }

        var me = currentUser.UserId;
        var recipients = userIds.Where(id => id != Guid.Empty && id != me).Distinct().ToList();
        if (recipients.Count > 0)
        {
            queue.TryEnqueue(new PushDispatch(recipients, payload));
        }
    }

    public void Notify(Guid userId, PushPayload payload) => Notify([userId], payload);

    /// <summary>
    /// Báo cho các tài khoản đang sử dụng có một trong <paramref name="permissions"/> và thỏa <paramref name="who"/> (xét như lúc họ đăng
    /// nhập). Gọi sau khi đã lưu: lỗi khi tìm người nhận không làm hỏng thao tác vừa lưu, chỉ là không gửi thông báo.
    /// </summary>
    public async Task NotifyAsync(
        IReadOnlyCollection<string> permissions, Func<PushRecipient, bool> who, PushPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(who);
        if (!sender.IsEnabled)
        {
            return;
        }

        IReadOnlyList<PushRecipient> recipients;
        try
        {
            recipients = await audience.WithAnyPermissionAsync(permissions, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        Notify(recipients.Where(who).Select(r => r.Id), payload);
    }

    /// <summary>Báo cho người có quyền và thuộc khoa/phòng <paramref name="departmentId"/> (khoa chính hoặc khoa kiêm nhiệm).</summary>
    public Task NotifyDepartmentAsync(
        IReadOnlyCollection<string> permissions, Guid departmentId, PushPayload payload, CancellationToken cancellationToken) =>
        NotifyAsync(permissions, r => r.DepartmentIds.Contains(departmentId), payload, cancellationToken);
}

/// <summary>
/// Người nhận thông báo xét theo vai trò và khoa/phòng như lúc họ đăng nhập (<see cref="ICurrentUser"/> dựng từ tài khoản), để dùng lại
/// đúng quy tắc "ai được duyệt, ai được xem" sẵn có của từng nghiệp vụ.
/// </summary>
public sealed class PushAudience(IPushSender sender, IRoleRepository roles, IUserRepository users)
{
    /// <summary>
    /// Tài khoản đang sử dụng có ít nhất một quyền trong <paramref name="permissions"/>. Tắt thông báo đẩy thì trả về rỗng, không truy
    /// vấn CSDL.
    /// </summary>
    public async Task<IReadOnlyList<PushRecipient>> WithAnyPermissionAsync(
        IReadOnlyCollection<string> permissions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        if (!sender.IsEnabled || permissions.Count == 0)
        {
            return [];
        }

        var allRoles = await roles.ListAsync(cancellationToken).ConfigureAwait(false);
        var rolePermissions = allRoles.ToDictionary(r => r.Id, r => PermissionResolver.Resolve([r]));
        var roleIds = rolePermissions.Where(p => p.Value.Any(permissions.Contains)).Select(p => p.Key).ToList();
        var candidates = await users.ListActiveInRolesAsync(roleIds, cancellationToken).ConfigureAwait(false);
        var roleCodes = allRoles.ToDictionary(r => r.Id, r => r.Code);
        return [.. candidates
            .Where(u => !u.IsDeleted)
            .Select(u => new PushRecipient(
                u,
                u.RoleIds.Where(rolePermissions.ContainsKey).SelectMany(id => rolePermissions[id]).ToHashSet(StringComparer.Ordinal),
                u.RoleIds.Where(roleCodes.ContainsKey).Select(id => roleCodes[id]).ToHashSet(StringComparer.Ordinal)))];
    }

    public Task<IReadOnlyList<PushRecipient>> WithAnyPermissionAsync(string permission, CancellationToken cancellationToken) =>
        WithAnyPermissionAsync([permission], cancellationToken);
}

/// <summary>Một người nhận nhìn như người đang đăng nhập: quyền, vai trò, khoa/phòng của tài khoản.</summary>
public sealed class PushRecipient(User user, IReadOnlySet<string> permissions, IReadOnlySet<string> roleCodes) : ICurrentUser
{
    public bool IsAuthenticated => true;

    public Guid? UserId => user.Id;

    public string? UserName => user.UserName;

    public Guid? DepartmentId => user.DepartmentId;

    public IReadOnlyList<Guid> DepartmentIds => user.DepartmentIds;

    public bool HasPermission(string permission) => permissions.Contains(permission);

    public bool IsStaff => PermissionCatalog.IsStaff(permissions);

    public bool IsInRole(string roleCode) => roleCodes.Contains(roleCode);

    public IReadOnlyList<Guid> SigningFormIds => [];

    public Guid? SigningSessionId => null;

    public bool IsSigningOnDevice => false;

    public Guid Id => user.Id;
}
