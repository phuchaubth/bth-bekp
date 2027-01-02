using Consent.Application.Abstractions;
using Consent.Domain.Authorization;

namespace Consent.Application.Equipment;

/// <summary>
/// Phạm vi dữ liệu của phân hệ thiết bị CNTT (quyết định 70): Phòng CNTT, kỹ thuật viên, lãnh đạo và người có quyền xem toàn viện
/// thấy mọi khoa và kho, Phòng TCKT (quyết định 91) cũng vậy; nhân viên khoa, trưởng khoa chỉ thấy thiết bị của các khoa mình.
/// </summary>
public static class EquipmentAccess
{
    public static IReadOnlyList<string> AnyPermission { get; } =
    [
        Permissions.EquipmentReport, Permissions.EquipmentApprove, Permissions.EquipmentRepair, Permissions.EquipmentManage,
        Permissions.EquipmentDirector, Permissions.EquipmentFinance,
    ];

    public static bool CanUse(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return AnyPermission.Any(user.HasPermission);
    }

    public static bool SeesAll(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.HasPermission(Permissions.EquipmentManage)
            || user.HasPermission(Permissions.EquipmentRepair)
            || user.HasPermission(Permissions.EquipmentDirector)
            || user.HasPermission(Permissions.EquipmentFinance)
            || (CanUse(user) && user.HasPermission(Permissions.ScopeAllDepartments));
    }

    /// <summary>Các khoa được xem; <c>null</c> là mọi khoa và kho Phòng CNTT.</summary>
    public static IReadOnlyCollection<Guid>? Scope(ICurrentUser user) => SeesAll(user) ? null : user.DepartmentIds;

    /// <summary>Thiết bị của khoa này (<c>null</c> là trong kho) có trong phạm vi người dùng không.</summary>
    public static bool CanSee(ICurrentUser user, Guid? departmentId)
    {
        ArgumentNullException.ThrowIfNull(user);
        return SeesAll(user) || (departmentId is { } id && CanUse(user) && user.DepartmentIds.Contains(id));
    }
}
