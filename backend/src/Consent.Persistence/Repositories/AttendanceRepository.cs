using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class AttendanceRepository(ConsentDbContext db) : IAttendanceRepository
{
    public async Task<IReadOnlyList<AttendanceSymbol>> ListSymbolsAsync(CancellationToken cancellationToken) =>
        await db.AttendanceSymbols.OrderBy(s => s.SortOrder).ThenBy(s => s.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void AddSymbol(AttendanceSymbol symbol) => db.AttendanceSymbols.Add(symbol);

    public async Task<IReadOnlyList<AttendanceHoliday>> ListHolidaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.AttendanceHolidays.AsNoTracking().Where(h => h.Date >= from && h.Date <= to).OrderBy(h => h.Date)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<AttendanceHoliday?> GetHolidayAsync(Guid id, CancellationToken cancellationToken) =>
        db.AttendanceHolidays.FirstOrDefaultAsync(h => h.Id == id, cancellationToken);

    public void AddHoliday(AttendanceHoliday holiday) => db.AttendanceHolidays.Add(holiday);

    public void RemoveHoliday(AttendanceHoliday holiday) => db.AttendanceHolidays.Remove(holiday);

    public Task<AttendanceSheet?> GetSheetAsync(Guid departmentId, int year, int month, CancellationToken cancellationToken) =>
        Sheets().FirstOrDefaultAsync(s => s.DepartmentId == departmentId && s.Year == year && s.Month == month, cancellationToken);

    public Task<AttendanceSheet?> GetSheetAsync(Guid id, CancellationToken cancellationToken) =>
        Sheets().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AttendanceSheetSummary>> ListSheetsAsync(int year, int month, CancellationToken cancellationToken) =>
        await db.AttendanceSheets.AsNoTracking()
            .Where(s => s.Year == year && s.Month == month)
            .Select(s => new AttendanceSheetSummary(
                s.Id, s.DepartmentId, s.Status, s.Members.Count(m => !m.Excluded), s.SubmittedAtUtc, s.ApprovedAtUtc, s.ReturnReason))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddSheet(AttendanceSheet sheet) => db.AttendanceSheets.Add(sheet);

    public async Task<IReadOnlyList<AttendanceStaff>> ListDepartmentStaffAsync(Guid departmentId, CancellationToken cancellationToken) =>
        await Staff()
            .Where(u => u.DepartmentId == departmentId)
            .OrderBy(u => u.FullName).ThenBy(u => u.UserName)
            .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<AttendanceStaff>> SearchStaffAsync(string? text, int take, CancellationToken cancellationToken)
    {
        var query = Staff();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var term = text.Trim();
            query = query.Where(u => u.FullName.Contains(term) || u.UserName.Contains(term));
        }

        return await query
            .OrderBy(u => u.FullName).ThenBy(u => u.UserName)
            .Take(take)
            .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AttendanceStaff>> ListAllStaffAsync(CancellationToken cancellationToken) =>
        await Staff()
            .Where(u => u.DepartmentId != null)
            .OrderBy(u => u.FullName).ThenBy(u => u.UserName)
            .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<AttendanceSheetMark>> ListMarksAsync(
        Guid? departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var sheets = db.AttendanceSheets.AsNoTracking();
        if (departmentId is { } id)
        {
            sheets = sheets.Where(s => s.DepartmentId == id);
        }

        return await db.AttendanceMarks.AsNoTracking()
            .Where(m => m.Date >= from && m.Date <= to
                && db.AttendanceSheetMembers.Any(x => x.SheetId == m.SheetId && x.UserId == m.UserId && !x.Excluded))
            .Join(sheets, m => m.SheetId, s => s.Id, (m, s) => new AttendanceSheetMark(s.DepartmentId, m))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AttendanceStaff>> ListStaffAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await db.Users.AsNoTracking()
                .Where(u => u.DeletedAtUtc == null && userIds.Contains(u.Id))
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AttendanceLeave>> ListApprovedLeavesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await db.LeaveRequests.AsNoTracking()
                .Where(r => r.Status == LeaveStatus.Approved && userIds.Contains(r.UserId) && r.FromDate <= to && r.ToDate >= from)
                .OrderBy(r => r.FromDate)
                .Select(r => new AttendanceLeave(r.UserId, r.FromDate, r.ToDate, r.Days))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AttendanceDutyDay>> ListApprovedDutiesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await db.DutyRosterEntries.AsNoTracking()
                .Where(e => userIds.Contains(e.UserId) && e.Date >= from && e.Date <= to)
                .Join(
                    db.DutyRosters.Where(r => r.Status == DutyRosterStatus.Approved),
                    e => e.RosterId,
                    r => r.Id,
                    (e, r) => new { e.UserId, e.Date, e.Code, r.ApprovedAtUtc, r.Id })
                .OrderBy(x => x.ApprovedAtUtc)
                .ThenBy(x => x.Id)
                .Select(x => new AttendanceDutyDay(x.UserId, x.Date, x.Code))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AttendanceConfirmation>> ListConfirmationsAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await db.AttendanceConfirmations.AsNoTracking()
                .Where(c => userIds.Contains(c.UserId) && c.Date >= from && c.Date <= to)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
    }

    public void AddConfirmation(AttendanceConfirmation confirmation) => db.AttendanceConfirmations.Add(confirmation);

    public Task<AttendanceCorrection?> GetCorrectionAsync(Guid id, CancellationToken cancellationToken) =>
        db.AttendanceCorrections.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AttendanceCorrection>> ListCorrectionsAsync(AttendanceCorrectionSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.AttendanceCorrections.AsNoTracking();
        if (search.UserId is { } userId)
        {
            query = query.Where(c => c.UserId == userId);
        }

        if (search.DepartmentIds is { } departmentIds)
        {
            query = query.Where(c => departmentIds.Contains(c.DepartmentId));
        }

        if (search.Status is { } status)
        {
            query = query.Where(c => c.Status == status);
        }

        if (search.From is { } from)
        {
            query = query.Where(c => c.Date >= from);
        }

        if (search.To is { } to)
        {
            query = query.Where(c => c.Date <= to);
        }

        return await query.OrderByDescending(c => c.CreatedAtUtc).Take(1000).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void AddCorrection(AttendanceCorrection correction) => db.AttendanceCorrections.Add(correction);

    /// <summary>
    /// Nhân viên: tài khoản đang sử dụng, chưa xóa, không phải tài khoản màn hình. Tài khoản màn hình (kiosk, màn hình theo dõi KQNC,
    /// màn hình điểm danh, màn hình phòng họp) là tài khoản có vai trò mang quyền màn hình (<see cref="PermissionCatalog.ScreenCodes"/>)
    /// mà không có vai trò nào mang quyền khác. Tài khoản có thêm quyền khác là nhân viên, kể cả tài khoản có vai trò Quản trị hệ thống
    /// (vai trò này có mọi quyền, gồm cả quyền màn hình, nên trước đây bị coi nhầm là màn hình và mất tên trên bảng chấm công).
    /// </summary>
    private IQueryable<User> Staff()
    {
        // Quyết định 118: tài khoản đơn vị gửi mẫu (người ngoài bệnh viện) cũng không phải nhân viên.
        string[] screen = [.. PermissionCatalog.NonStaffCodes];
        var screenRoleIds = db.Roles.Where(r => r.Permissions.Any(p => screen.Contains(p.PermissionCode))).Select(r => r.Id);
        var otherRoleIds = db.Roles.Where(r => r.Permissions.Any(p => !screen.Contains(p.PermissionCode))).Select(r => r.Id);
        return db.Users.AsNoTracking().Where(u => u.DeletedAtUtc == null && u.IsActive
            && (!u.Roles.Any(ur => screenRoleIds.Contains(ur.RoleId)) || u.Roles.Any(ur => otherRoleIds.Contains(ur.RoleId))));
    }

    private IQueryable<AttendanceSheet> Sheets() => db.AttendanceSheets.Include(s => s.Members).Include(s => s.Marks).AsSplitQuery();
}
