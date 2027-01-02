using System.Globalization;
using Consent.Application.Personnel;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Tests.Fakes;

/// <summary>Kho hồ sơ nhân viên, số phép năm, đơn nghỉ phép trong bộ nhớ (quyết định 78).</summary>
internal sealed class InMemoryPersonnelRepository(InMemoryStore store) : IPersonnelRepository
{
    private static readonly LeaveStatus[] ActiveStatuses =
        [LeaveStatus.PendingDepartment, LeaveStatus.PendingNursing, LeaveStatus.PendingHr, LeaveStatus.PendingDirector, LeaveStatus.Approved];

    public void Add(EmployeeProfile profile) => store.EmployeeProfiles.Add(profile);

    public void Add(LeaveEntitlement entitlement) => store.LeaveEntitlements.Add(entitlement);

    public void Remove(LeaveEntitlement entitlement) => store.LeaveEntitlements.Remove(entitlement);

    public void Add(LeaveRequest request) => store.LeaveRequests.Add(request);

    public Task<EmployeeProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(store.EmployeeProfiles.Find(p => p.UserId == userId));

    public Task<IReadOnlyList<EmployeeProfile>> ListProfilesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmployeeProfile>>([.. store.EmployeeProfiles.Where(p => userIds.Contains(p.UserId))]);

    public Task<bool> EmployeeCodeTakenAsync(string employeeCode, Guid exceptUserId, CancellationToken cancellationToken) =>
        Task.FromResult(store.EmployeeProfiles.Exists(p => p.EmployeeCode == employeeCode && p.UserId != exceptUserId));

    public Task<LeaveEntitlement?> GetEntitlementAsync(Guid userId, int year, CancellationToken cancellationToken) =>
        Task.FromResult(store.LeaveEntitlements.Find(e => e.UserId == userId && e.Year == year));

    public Task<IReadOnlyList<LeaveEntitlement>> ListEntitlementsAsync(IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LeaveEntitlement>>([.. store.LeaveEntitlements.Where(e => e.Year == year && userIds.Contains(e.UserId))]);

    public Task<LeaveRequest?> GetRequestAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.LeaveRequests.Find(r => r.Id == id));

    public Task<IReadOnlyList<LeaveRequest>> ListRequestsAsync(IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LeaveRequest>>([.. store.LeaveRequests.Where(r => r.Year == year && userIds.Contains(r.UserId))]);

    public Task<IReadOnlyList<LeaveRequest>> ListPendingAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LeaveRequest>>([.. store.LeaveRequests.Where(r => r.IsPending)]);

    public Task<PagedResult<LeaveRequest>> SearchAsync(LeaveRequestSearch search, CancellationToken cancellationToken)
    {
        var query = store.LeaveRequests.AsEnumerable();
        if (!search.All)
        {
            query = query.Where(r => (search.OwnerId is { } owner && r.UserId == owner)
                || (r.DepartmentId is { } department && search.Departments.Contains(department))
                || (search.HeadNurses && r.Track == LeaveTrack.HeadNurse));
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
            query = query.Where(r => statuses.Contains(r.Status));
        }

        if (search.Text is { } text)
        {
            query = query.Where(r => r.Number.Contains(text, StringComparison.OrdinalIgnoreCase)
                || r.FullName.Contains(text, StringComparison.OrdinalIgnoreCase)
                || r.Reason.Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        var all = query.OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id).ToList();
        return Task.FromResult(new PagedResult<LeaveRequest>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<LeaveRequest>> FindOverlapsAsync(
        Guid userId, DateOnly fromDate, DateOnly toDate, Guid? exceptId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LeaveRequest>>(
        [
            .. store.LeaveRequests.Where(r => r.UserId == userId
                && ActiveStatuses.Contains(r.Status)
                && r.FromDate <= toDate
                && r.ToDate >= fromDate
                && r.Id != exceptId),
        ]);

    public Task<PagedResult<StaffMember>> SearchStaffAsync(StaffSearch search, CancellationToken cancellationToken)
    {
        var query = store.Users.Where(u => !u.IsDeleted && u.IsActive && u.RoleIds.Any(CanRequest));
        if (search.DepartmentId is { } departmentId)
        {
            query = query.Where(u => u.DepartmentId == departmentId);
        }

        if (search.Text is { } text)
        {
            query = query.Where(u => u.FullName.Contains(text, StringComparison.OrdinalIgnoreCase)
                || u.UserName.Contains(text, StringComparison.OrdinalIgnoreCase)
                || store.EmployeeProfiles.Exists(p => p.UserId == u.Id && p.EmployeeCode is { } code && code.Contains(text, StringComparison.OrdinalIgnoreCase)));
        }

        var all = query.OrderBy(u => u.FullName, StringComparer.Ordinal).ThenBy(u => u.UserName, StringComparer.Ordinal).Select(Member).ToList();
        return Task.FromResult(new PagedResult<StaffMember>(
            [.. all.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)], search.Page, search.PageSize, all.Count));
    }

    public Task<IReadOnlyList<StaffMember>> ListStaffAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StaffMember>>([.. store.Users.Where(u => !u.IsDeleted && userIds.Contains(u.Id)).Select(Member)]);

    private bool CanRequest(Guid roleId) => store.Roles.Find(r => r.Id == roleId)?.PermissionCodes.Contains(Permissions.LeaveRequest) == true;

    private StaffMember Member(User user) => new(
        user.Id, user.UserName, user.FullName, user.Title, user.DepartmentId, store.Departments.Find(d => d.Id == user.DepartmentId)?.Name);
}

/// <summary>Số đơn nghỉ phép tăng dần như sequence.</summary>
internal sealed class SequentialLeaveNumbers : ILeaveNumberGenerator
{
    private int _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        _next++;
        return Task.FromResult(string.Create(CultureInfo.InvariantCulture, $"NP-{nowUtc.ToOffset(TimeSpan.FromHours(7)).Year}-{_next:000000}"));
    }
}

/// <summary>Giữ lại dữ liệu file Excel Đơn xin nghỉ phép năm để test xem nội dung.</summary>
internal sealed class CapturingLeaveFormWriter : ILeaveFormWorkbookWriter
{
    public LeaveFormDocument? Last { get; private set; }

    public byte[] Write(LeaveFormDocument document)
    {
        Last = document;
        return [0x50, 0x4B];
    }
}
