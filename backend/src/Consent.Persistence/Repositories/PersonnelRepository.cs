using Consent.Application.ConsentForms;
using Consent.Application.Personnel;
using Consent.Domain.Authorization;
using Consent.Domain.Personnel;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho hồ sơ nhân viên, số phép năm và đơn nghỉ phép (quyết định 78).</summary>
internal sealed class PersonnelRepository(ConsentDbContext db) : IPersonnelRepository
{
    private static readonly LeaveStatus[] PendingStatuses =
        [LeaveStatus.PendingDepartment, LeaveStatus.PendingNursing, LeaveStatus.PendingHr, LeaveStatus.PendingDirector];

    private static readonly LeaveStatus[] ActiveStatuses = [.. PendingStatuses, LeaveStatus.Approved];

    public void Add(EmployeeProfile profile) => db.EmployeeProfiles.Add(profile);

    public void Add(LeaveEntitlement entitlement) => db.LeaveEntitlements.Add(entitlement);

    public void Remove(LeaveEntitlement entitlement) => db.LeaveEntitlements.Remove(entitlement);

    public void Add(LeaveRequest request) => db.LeaveRequests.Add(request);

    public Task<EmployeeProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        db.EmployeeProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<EmployeeProfile>> ListProfilesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.ToList();
        return await db.EmployeeProfiles.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> EmployeeCodeTakenAsync(string employeeCode, Guid exceptUserId, CancellationToken cancellationToken) =>
        db.EmployeeProfiles.AnyAsync(p => p.EmployeeCode == employeeCode && p.UserId != exceptUserId, cancellationToken);

    public Task<LeaveEntitlement?> GetEntitlementAsync(Guid userId, int year, CancellationToken cancellationToken) =>
        db.LeaveEntitlements.FirstOrDefaultAsync(e => e.UserId == userId && e.Year == year, cancellationToken);

    public async Task<IReadOnlyList<LeaveEntitlement>> ListEntitlementsAsync(
        IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken)
    {
        var ids = userIds.ToList();
        return await db.LeaveEntitlements
            .AsNoTracking()
            .Where(e => e.Year == year && ids.Contains(e.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<LeaveRequest?> GetRequestAsync(Guid id, CancellationToken cancellationToken) =>
        db.LeaveRequests.Include(r => r.Entries).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LeaveRequest>> ListRequestsAsync(
        IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken)
    {
        var ids = userIds.ToList();
        return await db.LeaveRequests
            .AsNoTracking()
            .Where(r => r.Year == year && ids.Contains(r.UserId))
            .Include(r => r.Entries)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LeaveRequest>> ListPendingAsync(CancellationToken cancellationToken) =>
        await db.LeaveRequests
            .AsNoTracking()
            .Where(r => PendingStatuses.Contains(r.Status))
            .Include(r => r.Entries)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<PagedResult<LeaveRequest>> SearchAsync(LeaveRequestSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.LeaveRequests.AsNoTracking();
        if (!search.All)
        {
            // Đơn của mình, đơn của các khoa mình duyệt, đơn của điều dưỡng trưởng (Phòng Điều dưỡng).
            var owner = search.OwnerId;
            var departments = search.Departments.ToList();
            var headNurses = search.HeadNurses;
            query = query.Where(r => (owner != null && r.UserId == owner)
                || (r.DepartmentId != null && departments.Contains(r.DepartmentId.Value))
                || (headNurses && r.Track == LeaveTrack.HeadNurse));
        }

        if (search.Year is { } year)
        {
            query = query.Where(r => r.Year == year);
        }

        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(r => r.DepartmentId == departmentId);
        }

        if (search.Statuses is { } statuses)
        {
            var list = statuses.ToList();
            query = query.Where(r => list.Contains(r.Status));
        }

        if (!string.IsNullOrEmpty(search.Text))
        {
            var text = search.Text;
            query = query.Where(r => r.Number.Contains(text) || r.FullName.Contains(text) || r.Reason.Contains(text));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .Include(r => r.Entries)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<LeaveRequest>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<LeaveRequest>> FindOverlapsAsync(
        Guid userId, DateOnly fromDate, DateOnly toDate, Guid? exceptId, CancellationToken cancellationToken) =>
        await db.LeaveRequests
            .AsNoTracking()
            .Where(r => r.UserId == userId
                && ActiveStatuses.Contains(r.Status)
                && r.FromDate <= toDate
                && r.ToDate >= fromDate
                && (exceptId == null || r.Id != exceptId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<PagedResult<StaffMember>> SearchStaffAsync(StaffSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var roleIds = db.Roles.Where(r => r.Permissions.Any(p => p.PermissionCode == Permissions.LeaveRequest)).Select(r => r.Id);
        var users = db.Users.AsNoTracking()
            .Where(u => u.DeletedAtUtc == null && u.IsActive && u.Roles.Any(ur => roleIds.Contains(ur.RoleId)));
        if (search.DepartmentId is { } departmentId)
        {
            users = users.Where(u => u.DepartmentId == departmentId);
        }

        if (!string.IsNullOrWhiteSpace(search.Text))
        {
            var text = search.Text.Trim();
            users = users.Where(u => u.FullName.Contains(text)
                || u.UserName.Contains(text)
                || (u.Title != null && u.Title.Contains(text))
                || db.EmployeeProfiles.Any(p => p.UserId == u.Id && p.EmployeeCode != null && p.EmployeeCode.Contains(text)));
        }

        var total = await users.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await Project(users.OrderBy(u => u.FullName).ThenBy(u => u.UserName).Skip((search.Page - 1) * search.PageSize).Take(search.PageSize))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<StaffMember>(items, search.Page, search.PageSize, total);
    }

    public async Task<IReadOnlyList<StaffMember>> ListStaffAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.ToList();
        return await Project(db.Users.AsNoTracking().Where(u => u.DeletedAtUtc == null && ids.Contains(u.Id)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private IQueryable<StaffMember> Project(IQueryable<Domain.Identity.User> users) =>
        users.Select(u => new StaffMember(
            u.Id,
            u.UserName,
            u.FullName,
            u.Title,
            u.DepartmentId,
            db.Departments.Where(d => d.Id == u.DepartmentId).Select(d => d.Name).FirstOrDefault()));
}

/// <summary>Số đơn nghỉ phép <c>NP-{năm}-{số thứ tự}</c> từ sequence (năm theo giờ Việt Nam).</summary>
internal sealed class LeaveNumberGenerator(ConsentDbContext db) : ILeaveNumberGenerator
{
    public const string SequenceName = "LeaveRequestNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu sửa chữa: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.LeaveRequestNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"NP-{year}-{values.Single():000000}";
    }
}
