using Consent.Domain.Authorization;
using Consent.Domain.Identity;

namespace Consent.Application.Auth;

public static class PermissionResolver
{
    /// <summary>
    /// Hợp các quyền của mọi vai trò. Vai trò Quản trị hệ thống luôn có toàn quyền quản trị (<see cref="PermissionCatalog.AdministratorCodes"/>:
    /// mọi quyền trừ dùng phần mềm từ ngoài mạng bệnh viện, quyền này đến từ vai trò khác gán thêm).
    /// </summary>
    public static IReadOnlyList<string> Resolve(IEnumerable<Role> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var codes = roles.SelectMany(r => r.IsAdministrator
            ? PermissionCatalog.AdministratorCodes
            : r.PermissionCodes.Where(PermissionCatalog.IsDefined));
        return [.. codes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }
}
