using Consent.Domain.Authorization;
using Consent.Domain.Identity;

namespace Consent.Application.Roles;

public sealed record PermissionDto(string Code, string Name, string Group)
{
    public static PermissionDto From(PermissionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new PermissionDto(definition.Code, definition.Name, definition.Group);
    }
}

/// <param name="IsLocked">Quyền cố định, không sửa được trên ma trận phân quyền (Quản trị hệ thống, Kiosk, Đơn vị gửi mẫu CLS).</param>
public sealed record RoleDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    bool IsSystem,
    bool IsAdministrator,
    IReadOnlyList<string> Permissions,
    bool IsLocked = false)
{
    public static RoleDto From(Role role)
    {
        ArgumentNullException.ThrowIfNull(role);
        IReadOnlyList<string> permissions = role.IsAdministrator
            ? [.. PermissionCatalog.AdministratorCodes.Order(StringComparer.Ordinal)]
            : [.. role.PermissionCodes.Order(StringComparer.Ordinal)];
        return new RoleDto(
            role.Id, role.Code, role.Name, role.Description, role.IsSystem, role.IsAdministrator, permissions,
            role.IsAdministrator || role.IsKiosk || role.IsSampleUnit);
    }
}

public sealed record UpdateRolePermissionsRequest(IReadOnlyList<string> Permissions);

/// <summary>Thêm vai trò (quyết định 40). Mã vai trò do máy chủ sinh từ tên (<see cref="RoleCodes.FromName"/>).</summary>
public sealed record CreateRoleRequest(string Name, string? Description, IReadOnlyList<string>? Permissions);

/// <summary>Đổi tên, mô tả của vai trò; mã vai trò giữ nguyên.</summary>
public sealed record UpdateRoleRequest(string Name, string? Description);
