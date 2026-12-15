using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Domain.Authorization;

namespace Consent.Application.Attendance;

/// <summary>
/// Ai duyệt giải trình đi trễ, về sớm và đề nghị sửa công (quyết định 88). Không ai duyệt được giải trình, đề nghị của chính mình.
/// Người chấm công khoa/phòng (<see cref="Permissions.AttendanceDepartment"/>: vai trò Người chấm công khoa/phòng, Trưởng khoa)
/// duyệt của khoa/phòng mình. Phòng TCCB (<see cref="Permissions.AttendanceManage"/>) duyệt được giải trình, đề nghị của người chấm
/// công khoa/phòng đó, để khoa chỉ có một người chấm công vẫn có người duyệt.
/// </summary>
internal static class AttendanceApprovers
{
    /// <summary>Câu báo khi người chấm công bấm duyệt giải trình, đề nghị của chính mình.</summary>
    public const string OwnRequestMessage =
        "Không tự duyệt được giải trình, đề nghị sửa công của mình: người chấm công khác, Trưởng khoa của khoa/phòng hoặc Phòng TCCB duyệt.";

    /// <summary>Người dùng đang đăng nhập duyệt được giải trình, đề nghị của <paramref name="requesterId"/> thuộc khoa/phòng này không.</summary>
    public static bool CanDecide(ICurrentUser user, Guid requesterId, Guid departmentId, AttendanceKeepers keepers)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(keepers);
        if (user.UserId is not { } me || me == requesterId)
        {
            return false;
        }

        if (user.HasPermission(Permissions.AttendanceDepartment) && user.DepartmentIds.Contains(departmentId))
        {
            return true;
        }

        return user.HasPermission(Permissions.AttendanceManage) && keepers.Keeps(requesterId, departmentId);
    }

    /// <summary>
    /// Người chấm công khoa/phòng đang sử dụng (vai trò có quyền <see cref="Permissions.AttendanceDepartment"/>, kể cả vai trò Quản trị
    /// hệ thống), mỗi người kèm các khoa/phòng của tài khoản. Chỉ Phòng TCCB cần; người khác nhận danh sách trống.
    /// </summary>
    public static async Task<AttendanceKeepers> KeepersAsync(
        ICurrentUser user, IRoleRepository roles, IUserRepository users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.HasPermission(Permissions.AttendanceManage))
        {
            return AttendanceKeepers.None;
        }

        var roleIds = (await roles.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => PermissionResolver.Resolve([r]).Contains(Permissions.AttendanceDepartment))
            .Select(r => r.Id)
            .ToList();
        var keepers = await users.ListActiveInRolesAsync(roleIds, cancellationToken).ConfigureAwait(false);
        return new AttendanceKeepers(keepers.SelectMany(u => u.DepartmentIds.Select(d => (u.Id, d))));
    }
}

/// <summary>Các cặp (người chấm công, khoa/phòng của tài khoản đó).</summary>
internal sealed class AttendanceKeepers(IEnumerable<(Guid UserId, Guid DepartmentId)> pairs)
{
    private readonly HashSet<(Guid UserId, Guid DepartmentId)> _pairs = [.. pairs];

    public static AttendanceKeepers None { get; } = new([]);

    public bool Keeps(Guid userId, Guid departmentId) => _pairs.Contains((userId, departmentId));
}
