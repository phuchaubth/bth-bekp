using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Personnel;

namespace Consent.Application.Tests.Fakes;

/// <summary>Kho chấm công trong bộ nhớ, cùng quy tắc với kho thật (nhân viên mặc định của khoa, đơn nghỉ phép đã duyệt trùng kỳ).</summary>
internal sealed class InMemoryAttendanceRepository(InMemoryStore store) : IAttendanceRepository
{
    public Task<IReadOnlyList<AttendanceSymbol>> ListSymbolsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceSymbol>>([.. store.AttendanceSymbols.OrderBy(s => s.SortOrder).ThenBy(s => s.Code, StringComparer.Ordinal)]);

    public void AddSymbol(AttendanceSymbol symbol) => store.AttendanceSymbols.Add(symbol);

    public Task<IReadOnlyList<AttendanceHoliday>> ListHolidaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceHoliday>>([.. store.AttendanceHolidays.Where(h => h.Date >= from && h.Date <= to).OrderBy(h => h.Date)]);

    public Task<AttendanceHoliday?> GetHolidayAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceHolidays.FirstOrDefault(h => h.Id == id));

    public void AddHoliday(AttendanceHoliday holiday) => store.AttendanceHolidays.Add(holiday);

    public void RemoveHoliday(AttendanceHoliday holiday) => store.AttendanceHolidays.Remove(holiday);

    public Task<AttendanceSheet?> GetSheetAsync(Guid departmentId, int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceSheets.FirstOrDefault(s => s.DepartmentId == departmentId && s.Year == year && s.Month == month));

    public Task<AttendanceSheet?> GetSheetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceSheets.FirstOrDefault(s => s.Id == id));

    public Task<IReadOnlyList<AttendanceSheetSummary>> ListSheetsAsync(int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceSheetSummary>>(
        [
            .. store.AttendanceSheets.Where(s => s.Year == year && s.Month == month)
                .Select(s => new AttendanceSheetSummary(s.Id, s.DepartmentId, s.Status, s.MemberIds.Count, s.SubmittedAtUtc, s.ApprovedAtUtc, s.ReturnReason)),
        ]);

    public void AddSheet(AttendanceSheet sheet) => store.AttendanceSheets.Add(sheet);

    public Task<IReadOnlyList<AttendanceStaff>> ListDepartmentStaffAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var deviceRoles = store.Roles
            .Where(r => r.PermissionCodes.Any(p => p is Permissions.KioskUse or Permissions.CriticalDisplay))
            .Select(r => r.Id)
            .ToHashSet();
        return Task.FromResult<IReadOnlyList<AttendanceStaff>>(
        [
            .. store.Users
                .Where(u => !u.IsDeleted && u.IsActive && u.DepartmentId == departmentId && !u.RoleIds.Any(deviceRoles.Contains))
                .OrderBy(u => u.FullName, StringComparer.Ordinal)
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId)),
        ]);
    }

    public Task<IReadOnlyList<AttendanceStaff>> SearchStaffAsync(string? text, int take, CancellationToken cancellationToken)
    {
        var deviceRoles = store.Roles
            .Where(r => r.PermissionCodes.Any(p => p is Permissions.KioskUse or Permissions.CriticalDisplay))
            .Select(r => r.Id)
            .ToHashSet();
        var term = text?.Trim() ?? string.Empty;
        return Task.FromResult<IReadOnlyList<AttendanceStaff>>(
        [
            .. store.Users
                .Where(u => !u.IsDeleted && u.IsActive && !u.RoleIds.Any(deviceRoles.Contains))
                .Where(u => term.Length == 0
                    || u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || u.UserName.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(u => u.FullName, StringComparer.Ordinal)
                .Take(take)
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId)),
        ]);
    }

    public Task<IReadOnlyList<AttendanceStaff>> ListStaffAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceStaff>>(
        [
            .. store.Users.Where(u => !u.IsDeleted && userIds.Contains(u.Id))
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId)),
        ]);

    public Task<IReadOnlyList<AttendanceLeave>> ListApprovedLeavesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceLeave>>(
        [
            .. store.LeaveRequests
                .Where(r => r.Status == LeaveStatus.Approved && userIds.Contains(r.UserId) && r.FromDate <= to && r.ToDate >= from)
                .OrderBy(r => r.FromDate)
                .Select(r => new AttendanceLeave(r.UserId, r.FromDate, r.ToDate, r.Days)),
        ]);

    public Task<IReadOnlyList<AttendanceConfirmation>> ListConfirmationsAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceConfirmation>>(
            [.. store.AttendanceConfirmations.Where(c => userIds.Contains(c.UserId) && c.Date >= from && c.Date <= to)]);

    public void AddConfirmation(AttendanceConfirmation confirmation) => store.AttendanceConfirmations.Add(confirmation);

    public Task<AttendanceCorrection?> GetCorrectionAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceCorrections.FirstOrDefault(c => c.Id == id));

    public Task<IReadOnlyList<AttendanceCorrection>> ListCorrectionsAsync(AttendanceCorrectionSearch search, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceCorrection>>(
        [
            .. store.AttendanceCorrections
                .Where(c => (search.UserId is not { } u || c.UserId == u)
                    && (search.DepartmentIds is not { } d || d.Contains(c.DepartmentId))
                    && (search.Status is not { } s || c.Status == s)
                    && (search.From is not { } f || c.Date >= f)
                    && (search.To is not { } t || c.Date <= t))
                .OrderByDescending(c => c.CreatedAtUtc),
        ]);

    public void AddCorrection(AttendanceCorrection correction) => store.AttendanceCorrections.Add(correction);
}

/// <summary>Giữ lại dữ liệu file Excel bảng chấm công để test xem nội dung.</summary>
internal sealed class CapturingAttendanceWorkbookWriter : IAttendanceWorkbookWriter
{
    public AttendanceWorkbook? Last { get; private set; }

    public byte[] Write(AttendanceWorkbook workbook)
    {
        Last = workbook;
        return [0x50, 0x4B];
    }
}
