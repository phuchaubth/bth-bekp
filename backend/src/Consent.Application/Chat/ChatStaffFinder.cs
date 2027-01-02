using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;

namespace Consent.Application.Chat;

/// <summary>Tìm người nhận tin tự chuyển theo vai trò (quyết định 152, 156); không tính quản trị hệ thống có mọi quyền mặc nhiên.</summary>
public sealed class ChatStaffFinder(IChatRepository chat, IUserRepository users, IRoleRepository roles)
{
    /// <summary>Trưởng khoa: người duyệt làm thêm giờ của khoa/phòng, như quyết định 81d.</summary>
    public async Task<IReadOnlyList<Guid>> HeadsAsync(IReadOnlySet<Guid> departments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(departments);
        return departments.Count == 0
            ? []
            : [.. (await WithPermissionAsync(Permissions.OvertimeApprove, cancellationToken).ConfigureAwait(false))
                .Where(u => u.DepartmentIds.Any(departments.Contains))
                .Select(u => u.Id)];
    }

    /// <summary>Phòng KHTH: người duyệt lịch trực.</summary>
    public async Task<IReadOnlyList<Guid>> PlanningOfficeAsync(CancellationToken cancellationToken) =>
        [.. (await WithPermissionAsync(Permissions.DutyApprove, cancellationToken).ConfigureAwait(false)).Select(u => u.Id)];

    /// <summary>Người có quyền này, thuộc khoa/phòng <paramref name="departmentId"/> khi có.</summary>
    public async Task<IReadOnlyList<Guid>> WithPermissionAsync(string permission, Guid? departmentId, CancellationToken cancellationToken) =>
        [.. (await WithPermissionAsync(permission, cancellationToken).ConfigureAwait(false))
            .Where(u => departmentId is not { } id || u.DepartmentIds.Contains(id))
            .Select(u => u.Id)];

    /// <summary>Trong các tài khoản này, những người nhận được tin (đang sử dụng, là nhân viên).</summary>
    public async Task<IReadOnlyList<ChatPerson>> ReachableAsync(
        IEnumerable<Guid> ids, IReadOnlySet<Guid> except, CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => !except.Contains(id)).Distinct().ToList();
        return wanted.Count == 0
            ? []
            : [.. (await chat.ListPeopleAsync(wanted, cancellationToken).ConfigureAwait(false)).Where(p => p.CanChat)];
    }

    private async Task<IReadOnlyList<User>> WithPermissionAsync(string permission, CancellationToken cancellationToken)
    {
        var roleIds = (await roles.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => r.Code != SystemRoles.Administrator && PermissionResolver.Resolve([r]).Contains(permission))
            .Select(r => r.Id)
            .ToList();
        return roleIds.Count == 0 ? [] : await users.ListActiveInRolesAsync(roleIds, cancellationToken).ConfigureAwait(false);
    }
}
