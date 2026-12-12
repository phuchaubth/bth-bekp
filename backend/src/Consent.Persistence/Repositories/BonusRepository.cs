using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho thu nhập tăng thêm (quyết định 81e): nhóm, bảng tháng, lưới bảng chấm công đã duyệt, nhân viên kèm hồ sơ.</summary>
internal sealed class BonusRepository(ConsentDbContext db) : IBonusRepository
{
    public async Task<IReadOnlyList<BonusGroup>> ListGroupsAsync(CancellationToken cancellationToken) =>
        await db.BonusGroups.Include(g => g.Departments).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddGroup(BonusGroup group) => db.BonusGroups.Add(group);

    public void RemoveGroup(BonusGroup group) => db.BonusGroups.Remove(group);

    public async Task<IReadOnlyDictionary<Guid, int>> CountProfilesByGroupAsync(CancellationToken cancellationToken)
    {
        var people = People().Select(u => u.Id);
        return await db.EmployeeProfiles.AsNoTracking()
            .Where(p => p.BonusGroupId != null && people.Contains(p.UserId))
            .GroupBy(p => p.BonusGroupId!.Value)
            .Select(g => new { GroupId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.GroupId, x => x.Count, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<BonusSheet?> GetSheetAsync(int year, int month, CancellationToken cancellationToken) =>
        db.BonusSheets.Include(s => s.Rows).FirstOrDefaultAsync(s => s.Year == year && s.Month == month, cancellationToken);

    public void AddSheet(BonusSheet sheet) => db.BonusSheets.Add(sheet);

    public async Task<IReadOnlyList<BonusLockedGrid>> ListLockedGridsAsync(int year, int month, CancellationToken cancellationToken) =>
        await db.AttendanceSheets.AsNoTracking()
            .Where(s => s.Year == year && s.Month == month && s.Status == AttendanceSheetStatus.Approved && s.LockedGrid != null)
            .Select(s => new BonusLockedGrid(s.DepartmentId, s.FromDate, s.LockedGrid!))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<BonusStaff>> ListStaffAsync(CancellationToken cancellationToken) =>
        await Staff(People()).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<BonusStaff?> GetStaffAsync(Guid userId, CancellationToken cancellationToken) =>
        Staff(People().Where(u => u.Id == userId)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<EmployeeProfile>> ListProfilesForUpdateAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await db.EmployeeProfiles.Where(p => userIds.Contains(p.UserId)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BonusCodeOwner>> ListFinanceCodeOwnersAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        return codes.Count == 0
            ? []
            : await (from p in db.EmployeeProfiles.AsNoTracking()
                     join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                     where p.FinanceCode != null && codes.Contains(p.FinanceCode)
                     select new BonusCodeOwner(u.Id, p.FinanceCode!, u.FullName))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    /// <summary>
    /// Nhân viên của trang Thu nhập tăng thêm: tài khoản chưa xóa (kể cả đang ngưng sử dụng, để ghi ngày nghỉ việc) không phải tài khoản
    /// màn hình hay tài khoản đơn vị gửi mẫu (vai trò chỉ mang quyền <see cref="PermissionCatalog.NonStaffCodes"/>; như danh sách nhân
    /// viên của bảng chấm công).
    /// </summary>
    private IQueryable<User> People()
    {
        string[] screen = [.. PermissionCatalog.NonStaffCodes];
        var screenRoleIds = db.Roles.Where(r => r.Permissions.Any(p => screen.Contains(p.PermissionCode))).Select(r => r.Id);
        var otherRoleIds = db.Roles.Where(r => r.Permissions.Any(p => !screen.Contains(p.PermissionCode))).Select(r => r.Id);
        return db.Users.AsNoTracking().Where(u => u.DeletedAtUtc == null
            && (!u.Roles.Any(ur => screenRoleIds.Contains(ur.RoleId)) || u.Roles.Any(ur => otherRoleIds.Contains(ur.RoleId))));
    }

    private IQueryable<BonusStaff> Staff(IQueryable<User> users) =>
        from u in users
        join p in db.EmployeeProfiles.AsNoTracking() on u.Id equals p.UserId into profiles
        from p in profiles.DefaultIfEmpty()
        orderby u.FullName, u.UserName
        select new BonusStaff(
            u.Id,
            u.FullName,
            u.Title,
            u.DepartmentId,
            u.IsActive,
            p == null ? null : p.EmployeeCode,
            p == null ? null : p.HireDate,
            p == null ? null : p.FinanceCode,
            p == null ? null : p.BonusRate,
            p == null ? null : p.TerminationDate,
            p == null ? null : p.BonusGroupId);
}
