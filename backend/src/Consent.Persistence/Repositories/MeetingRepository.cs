using Consent.Application.Meetings;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Meetings;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho phòng họp, nhóm mời và cuộc họp (quyết định 85).</summary>
internal sealed class MeetingRepository(ConsentDbContext db) : IMeetingRepository
{
    private static readonly MeetingRoomStatus[] HoldingStatuses = [MeetingRoomStatus.Pending, MeetingRoomStatus.Approved];

    public void Add(MeetingRoom room) => db.MeetingRooms.Add(room);

    public void Add(MeetingGroup group) => db.MeetingGroups.Add(group);

    public void Add(Meeting meeting) => db.Meetings.Add(meeting);

    public async Task<IReadOnlyList<MeetingRoom>> ListRoomsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await db.MeetingRooms
            .AsNoTracking()
            .Where(r => includeInactive || r.IsActive)
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<MeetingRoom?> GetRoomAsync(Guid id, CancellationToken cancellationToken) =>
        db.MeetingRooms.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> RoomNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        db.MeetingRooms.AnyAsync(r => r.Name == name && r.Id != exceptId, cancellationToken);

    public async Task<IReadOnlyList<MeetingGroup>> ListGroupsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await db.MeetingGroups
            .AsNoTracking()
            .Where(g => includeInactive || g.IsActive)
            .Include(g => g.Members)
            .OrderBy(g => g.Name)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<MeetingGroup?> GetGroupAsync(Guid id, CancellationToken cancellationToken) =>
        db.MeetingGroups.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public Task<bool> GroupNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        db.MeetingGroups.AnyAsync(g => g.Name == name && g.Id != exceptId, cancellationToken);

    public Task<Meeting?> GetMeetingAsync(Guid id, CancellationToken cancellationToken) =>
        db.Meetings.Include(m => m.Invitees).FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Meeting>> ListSeriesAsync(Guid seriesId, CancellationToken cancellationToken) =>
        await db.Meetings
            .Where(m => m.SeriesId == seriesId)
            .Include(m => m.Invitees)
            .OrderBy(m => m.StartsAtUtc)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Meeting>> FindRoomConflictsAsync(
        Guid roomId, DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc, IReadOnlyCollection<Guid> exceptIds, CancellationToken cancellationToken)
    {
        var except = exceptIds.ToList();
        return await db.Meetings
            .AsNoTracking()
            .Where(m => m.RoomId == roomId
                && m.Status == MeetingStatus.Scheduled
                && HoldingStatuses.Contains(m.RoomStatus)
                && m.StartsAtUtc < endsAtUtc
                && m.EndsAtUtc > startsAtUtc
                && !except.Contains(m.Id))
            .OrderBy(m => m.StartsAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Meeting>> ListRoomScheduleAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await db.Meetings
            .AsNoTracking()
            .Where(m => m.RoomId != null
                && m.Status == MeetingStatus.Scheduled
                && HoldingStatuses.Contains(m.RoomStatus)
                && m.StartsAtUtc < toUtc
                && m.EndsAtUtc > fromUtc)
            .OrderBy(m => m.StartsAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlySet<Guid>> ParticipatingAsync(Guid userId, IReadOnlyCollection<Guid> meetingIds, CancellationToken cancellationToken)
    {
        if (meetingIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = meetingIds.ToList();
        var found = await db.Meetings
            .AsNoTracking()
            .Where(m => ids.Contains(m.Id)
                && (m.OrganizerUserId == userId
                    || m.ChairUserId == userId
                    || m.SecretaryUserId == userId
                    || m.Invitees.Any(i => i.UserId == userId)))
            .Select(m => m.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return found.ToHashSet();
    }

    public async Task<IReadOnlyList<Meeting>> ListForUserAsync(
        Guid userId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await db.Meetings
            .AsNoTracking()
            .Where(m => m.StartsAtUtc < toUtc
                && m.EndsAtUtc > fromUtc
                && (m.OrganizerUserId == userId
                    || m.ChairUserId == userId
                    || m.SecretaryUserId == userId
                    || m.Invitees.Any(i => i.UserId == userId)))
            .Include(m => m.Invitees)
            .OrderBy(m => m.StartsAtUtc)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Meeting>> ListOpenAsync(DateTimeOffset nowUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await db.Meetings
            .AsNoTracking()
            .Where(m => m.Kind == MeetingKind.Open && m.Status == MeetingStatus.Scheduled && m.EndsAtUtc > nowUtc && m.StartsAtUtc < toUtc)
            .Include(m => m.Invitees)
            .OrderBy(m => m.StartsAtUtc)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Meeting>> ListPendingRoomsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        await db.Meetings
            .AsNoTracking()
            .Where(m => m.RoomStatus == MeetingRoomStatus.Pending && m.Status == MeetingStatus.Scheduled && m.EndsAtUtc > nowUtc)
            .Include(m => m.Invitees)
            .OrderBy(m => m.StartsAtUtc)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MeetingPersonDto>> ListPeopleAsync(MeetingPeopleFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var roleIds = db.Roles.Where(r => r.Permissions.Any(p => p.PermissionCode == Permissions.MeetingsUse)).Select(r => r.Id);
        var users = db.Users.AsNoTracking()
            .Where(u => u.DeletedAtUtc == null && u.IsActive && u.Roles.Any(ur => roleIds.Contains(ur.RoleId)));
        if (filter.UserIds is { } userIds)
        {
            var ids = userIds.ToList();
            users = users.Where(u => ids.Contains(u.Id));
        }

        if (filter.DepartmentIds is { } departmentIds)
        {
            var ids = departmentIds.ToList();
            users = users.Where(u => u.DepartmentId != null && ids.Contains(u.DepartmentId.Value));
        }

        if (filter.RoleIds is { } withRoles)
        {
            var ids = withRoles.ToList();
            users = users.Where(u => u.Roles.Any(ur => ids.Contains(ur.RoleId)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var text = filter.Text.Trim();
            users = users.Where(u => u.FullName.Contains(text) || u.UserName.Contains(text) || (u.Title != null && u.Title.Contains(text)));
        }

        var ordered = users.OrderBy(u => u.FullName).ThenBy(u => u.UserName);
        var query = filter.Take is { } take ? ordered.Take(take) : ordered;
        return await query
            .Select(u => new MeetingPersonDto(
                u.Id,
                u.FullName,
                u.UserName,
                u.Title,
                u.DepartmentId,
                db.Departments.Where(d => d.Id == u.DepartmentId).Select(d => d.Name).FirstOrDefault()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MeetingRoleDto>> ListRolesAsync(CancellationToken cancellationToken) =>
        await db.Roles
            .AsNoTracking()
            .Where(r => r.Permissions.Any(p => p.PermissionCode == Permissions.MeetingsUse))
            .OrderBy(r => r.Name)
            .Select(r => new MeetingRoleDto(
                r.Id,
                r.Name,
                db.Users.Count(u => u.DeletedAtUtc == null && u.IsActive && u.Roles.Any(ur => ur.RoleId == r.Id))))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<MeetingRoom?> GetRoomByScreenAsync(Guid screenUserId, CancellationToken cancellationToken) =>
        db.MeetingRooms.AsNoTracking().FirstOrDefaultAsync(r => r.ScreenUserId == screenUserId, cancellationToken);

    public async Task<IReadOnlyList<MeetingScreenAccountDto>> ListScreenAccountsAsync(CancellationToken cancellationToken)
    {
        // Vai trò Quản trị hệ thống có mọi quyền nhưng không phải tài khoản màn hình.
        var roleIds = db.Roles
            .Where(r => r.Code != SystemRoles.Administrator && r.Permissions.Any(p => p.PermissionCode == Permissions.MeetingsScreen))
            .Select(r => r.Id);
        return await db.Users
            .AsNoTracking()
            .Where(u => u.DeletedAtUtc == null && u.IsActive && u.Roles.Any(ur => roleIds.Contains(ur.RoleId)))
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.UserName)
            .Select(u => new MeetingScreenAccountDto(
                u.Id,
                u.FullName,
                u.UserName,
                db.MeetingRooms.Where(r => r.ScreenUserId == u.Id).Select(r => (Guid?)r.Id).FirstOrDefault(),
                db.MeetingRooms.Where(r => r.ScreenUserId == u.Id).Select(r => r.Name).FirstOrDefault()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
