using Consent.Application.Abstractions;
using Consent.Application.Auditing;
using Consent.Application.Users;
using Consent.Domain.Auditing;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Notifications;
using Consent.Domain.Settings;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class UserRepository(ConsentDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.Include(u => u.Roles).Include(u => u.AdditionalDepartments)
            .AsSingleQuery()
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByUserNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        db.Users.Include(u => u.Roles).Include(u => u.AdditionalDepartments)
            .AsSingleQuery()
            .FirstOrDefaultAsync(u => u.UserName == normalizedUserName, cancellationToken);

    public Task<User?> GetByHisCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.HisCode == normalizedCode && u.DeletedAtUtc == null, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> ListAvatarsAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(u => u.AvatarCode != null && u.DeletedAtUtc == null)
            .Select(u => new { u.Id, u.AvatarCode })
            .ToDictionaryAsync(u => u.Id, u => u.AvatarCode!, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Có người dùng thuộc khoa (khoa chính hoặc khoa/phòng khác).</summary>
    public Task<bool> AnyInDepartmentAsync(Guid departmentId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(
            u => u.DepartmentId == departmentId || u.AdditionalDepartments.Any(d => d.DepartmentId == departmentId),
            cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => db.Users.AnyAsync(cancellationToken);

    public Task<int> CountActiveUsersInRoleAsync(Guid roleId, Guid? excludeUserId, CancellationToken cancellationToken) =>
        db.Users.CountAsync(
            u => u.IsActive && u.Id != excludeUserId && u.Roles.Any(r => r.RoleId == roleId),
            cancellationToken);

    public Task<int> CountUsersInRoleAsync(Guid roleId, CancellationToken cancellationToken) =>
        db.Users.CountAsync(u => u.Roles.Any(r => r.RoleId == roleId), cancellationToken);

    public async Task<IReadOnlyList<User>> ListActiveInRolesAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        return roleIds.Count == 0
            ? []
            : await db.Users.Include(u => u.Roles).Include(u => u.AdditionalDepartments)
                .AsSingleQuery()
                .Where(u => u.IsActive && u.Roles.Any(r => roleIds.Contains(r.RoleId)))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<PagedResult<UserListItemDto>> SearchAsync(
        UserQuery query, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        // Tài khoản đã xóa không còn trong danh sách quản trị (quyết định 51).
        var users = db.Users.AsNoTracking().Where(u => u.DeletedAtUtc == null);

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim();
            users = users.Where(u => u.FullName.Contains(keyword) || u.UserName.Contains(keyword)
                                     || (u.Title != null && u.Title.Contains(keyword)));
        }

        if (query.DepartmentId is { } departmentId)
        {
            users = users.Where(u => u.DepartmentId == departmentId || u.AdditionalDepartments.Any(d => d.DepartmentId == departmentId));
        }

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        var total = await users.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await users
            .OrderBy(u => u.FullName).ThenBy(u => u.UserName)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(u => new
            {
                u.Id,
                u.UserName,
                u.FullName,
                u.Title,
                u.DepartmentId,
                DepartmentName = db.Departments.Where(d => d.Id == u.DepartmentId).Select(d => d.Name).FirstOrDefault(),
                AdditionalDepartmentNames = db.Departments
                    .Where(d => u.AdditionalDepartments.Any(ud => ud.DepartmentId == d.Id))
                    .OrderBy(d => d.Name)
                    .Select(d => d.Name)
                    .ToList(),
                RoleNames = db.Roles
                    .Where(r => u.Roles.Any(ur => ur.RoleId == r.Id))
                    .OrderBy(r => r.Name)
                    .Select(r => r.Name)
                    .ToList(),
                SampleUnitName = db.SampleUnits.Where(s => s.Id == u.SampleUnitId).Select(s => s.Name).FirstOrDefault(),
                u.IsActive,
                u.LockoutEndUtc,
                u.LastLoginAtUtc,
                u.KioskLookupLockedUntilUtc,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var items = rows.ConvertAll(r => new UserListItemDto(
            r.Id,
            r.UserName,
            r.FullName,
            r.Title,
            r.DepartmentId,
            r.DepartmentName,
            r.RoleNames,
            r.IsActive,
            r.LockoutEndUtc > nowUtc,
            r.LastLoginAtUtc,
            r.KioskLookupLockedUntilUtc > nowUtc,
            r.AdditionalDepartmentNames,
            r.SampleUnitName));
        return new PagedResult<UserListItemDto>(items, query.Page, query.PageSize, total);
    }

    public void Add(User user) => db.Users.Add(user);
}

internal sealed class RoleRepository(ConsentDbContext db) : IRoleRepository
{
    public async Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken) =>
        await db.Roles.Include(r => r.Permissions).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Role?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        return await db.Roles.Include(r => r.Permissions)
            .Where(r => ids.Contains(r.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(Role role) => db.Roles.Add(role);

    public void Remove(Role role) => db.Roles.Remove(role);
}

internal sealed class DepartmentRepository(ConsentDbContext db) : IDepartmentRepository
{
    public async Task<IReadOnlyList<Department>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await db.Departments
            .Where(d => includeInactive || d.IsActive)
            .OrderBy(d => d.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Department?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Departments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<bool> CodeExistsAsync(string normalizedCode, Guid? excludeId, CancellationToken cancellationToken) =>
        db.Departments.AnyAsync(d => d.Code == normalizedCode && d.Id != excludeId, cancellationToken);

    public void Add(Department department) => db.Departments.Add(department);

    public void Remove(Department department) => db.Departments.Remove(department);
}

internal sealed class RefreshTokenRepository(ConsentDbContext db) : IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveByFamilyAsync(Guid familyId, CancellationToken cancellationToken) =>
        await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(RefreshToken token) => db.RefreshTokens.Add(token);
}

internal sealed class AuditLogRepository(ConsentDbContext db) : IAuditLogRepository
{
    public void Add(AuditLog auditLog) => db.AuditLogs.Add(auditLog);

    public async Task<PagedResult<AuditLogDto>> SearchAsync(AuditLogQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var logs = db.AuditLogs.AsNoTracking();

        if (query.UserId is { } userId)
        {
            logs = logs.Where(a => a.UserId == userId);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            logs = logs.Where(a => a.Action == query.Action);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            logs = logs.Where(a => a.EntityType == query.EntityType);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityId))
        {
            logs = logs.Where(a => a.EntityId == query.EntityId);
        }

        if (query.FromUtc is { } from)
        {
            logs = logs.Where(a => a.OccurredAtUtc >= from);
        }

        if (query.ToUtc is { } to)
        {
            logs = logs.Where(a => a.OccurredAtUtc <= to);
        }

        var total = await logs.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await logs
            .OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(a => new AuditLogDto(
                a.Id, a.OccurredAtUtc, a.Action, a.EntityType, a.EntityId, a.UserId, a.UserName, a.IpAddress, a.CorrelationId, a.Details))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<AuditLogDto>(items, query.Page, query.PageSize, total);
    }
}

internal sealed class RemoteAccessRequestRepository(ConsentDbContext db) : IRemoteAccessRequestRepository
{
    public Task<RemoteAccessRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.RemoteAccessRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<RemoteAccessRequest?> GetPendingByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.RemoteAccessRequests.FirstOrDefaultAsync(
            r => r.UserId == userId && r.Status == RemoteAccessRequestStatus.Pending, cancellationToken);

    public Task<int> CountPendingAsync(CancellationToken cancellationToken) =>
        db.RemoteAccessRequests.CountAsync(r => r.Status == RemoteAccessRequestStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<RemoteAccessRequest>> ListPendingAsync(CancellationToken cancellationToken) =>
        await db.RemoteAccessRequests
            .AsNoTracking()
            .Where(r => r.Status == RemoteAccessRequestStatus.Pending)
            .OrderBy(r => r.RequestedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<RemoteAccessRequest>> ListActiveAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        await db.RemoteAccessRequests
            .AsNoTracking()
            .Where(r => r.Status == RemoteAccessRequestStatus.Approved && r.ValidUntilUtc > nowUtc)
            .OrderBy(r => r.ValidUntilUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<RemoteAccessRequest>> ListDecidedAsync(int take, CancellationToken cancellationToken) =>
        await db.RemoteAccessRequests
            .AsNoTracking()
            .Where(r => r.Status != RemoteAccessRequestStatus.Pending)
            .OrderByDescending(r => r.DecidedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(RemoteAccessRequest request) => db.RemoteAccessRequests.Add(request);
}

internal sealed class PushSubscriptionRepository(ConsentDbContext db) : IPushSubscriptionRepository
{
    public Task<PushSubscription?> GetByEndpointAsync(string endpoint, CancellationToken cancellationToken) =>
        db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, cancellationToken);

    public async Task<IReadOnlyList<PushSubscription>> ListByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.PushSubscriptions
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.UpdatedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<PushSubscription>> ListForActiveUsersAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return [];
        }

        var ids = userIds.Distinct().ToList();
        return await db.PushSubscriptions
            .Where(s => ids.Contains(s.UserId) && db.Users.Any(u => u.Id == s.UserId && u.IsActive && u.DeletedAtUtc == null))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(PushSubscription subscription) => db.PushSubscriptions.Add(subscription);

    public void Remove(PushSubscription subscription) => db.PushSubscriptions.Remove(subscription);
}

internal sealed class SystemSettingRepository(ConsentDbContext db) : ISystemSettingRepository
{
    public async Task<IReadOnlyList<SystemSetting>> GetAllAsync(CancellationToken cancellationToken) =>
        await db.SystemSettings.ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SystemSetting setting) => db.SystemSettings.Add(setting);

    public void Remove(SystemSetting setting) => db.SystemSettings.Remove(setting);
}
