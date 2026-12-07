using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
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

    public Task<IReadOnlyList<AttendanceStaff>> ListDepartmentStaffAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceStaff>>(
        [
            .. Staff()
                .Where(u => u.DepartmentId == departmentId)
                .OrderBy(u => u.FullName, StringComparer.Ordinal)
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId)),
        ]);

    public Task<IReadOnlyList<AttendanceStaff>> SearchStaffAsync(string? text, int take, CancellationToken cancellationToken)
    {
        var term = text?.Trim() ?? string.Empty;
        return Task.FromResult<IReadOnlyList<AttendanceStaff>>(
        [
            .. Staff()
                .Where(u => term.Length == 0
                    || u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || u.UserName.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(u => u.FullName, StringComparer.Ordinal)
                .Take(take)
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId)),
        ]);
    }

    public Task<IReadOnlyList<AttendanceStaff>> ListAllStaffAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceStaff>>(
        [
            .. Staff()
                .Where(u => u.DepartmentId is not null)
                .OrderBy(u => u.FullName, StringComparer.Ordinal)
                .Select(u => new AttendanceStaff(u.Id, u.FullName, u.Title, u.DepartmentId)),
        ]);

    public Task<IReadOnlyList<AttendanceSheetMark>> ListMarksAsync(
        Guid? departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceSheetMark>>(
        [
            .. store.AttendanceSheets
                .Where(s => departmentId is not { } d || s.DepartmentId == d)
                .SelectMany(s => s.Marks
                    .Where(m => m.Date >= from && m.Date <= to && s.HasMember(m.UserId))
                    .Select(m => new AttendanceSheetMark(s.DepartmentId, m))),
        ]);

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

    public Task<IReadOnlyList<AttendanceDutyDay>> ListApprovedDutiesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceDutyDay>>(
        [
            .. store.DutyRosters.Where(r => r.Status == DutyRosterStatus.Approved)
                .OrderBy(r => r.ApprovedAtUtc)
                .ThenBy(r => r.Id)
                .SelectMany(r => r.Entries)
                .Where(e => userIds.Contains(e.UserId) && e.Date >= from && e.Date <= to)
                .Select(e => new AttendanceDutyDay(e.UserId, e.Date, e.Code)),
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

    /// <summary>
    /// Nhân viên, cùng quy tắc với kho thật: tài khoản đang sử dụng, chưa xóa, không phải tài khoản màn hình (chỉ có quyền màn hình
    /// <see cref="PermissionCatalog.ScreenCodes"/>). Tài khoản có thêm quyền khác, kể cả vai trò Quản trị hệ thống, là nhân viên.
    /// </summary>
    private IEnumerable<User> Staff()
    {
        var permissions = store.Roles.ToDictionary(r => r.Id, r => r.PermissionCodes.ToList());
        return store.Users.Where(u => !u.IsDeleted && u.IsActive && !ScreenOnly(u));

        bool ScreenOnly(User user)
        {
            var codes = user.RoleIds.SelectMany(id => permissions.GetValueOrDefault(id) ?? []).ToList();
            return codes.Count > 0 && codes.TrueForAll(PermissionCatalog.ScreenCodes.Contains);
        }
    }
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

/// <summary>Kho điểm danh vào/ra trong bộ nhớ (quyết định 81b), cùng thứ tự và điều kiện lọc với kho thật.</summary>
internal sealed class InMemoryAttendancePunchRepository(InMemoryStore store) : IAttendancePunchRepository
{
    public Task<IReadOnlyList<AttendanceCampus>> ListCampusesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceCampus>>([.. store.AttendanceCampuses.OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.Ordinal)]);

    public void AddCampus(AttendanceCampus campus) => store.AttendanceCampuses.Add(campus);

    public void RemoveCampus(AttendanceCampus campus) => store.AttendanceCampuses.Remove(campus);

    public Task<IReadOnlyList<AttendanceDepartmentRule>> ListDepartmentRulesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceDepartmentRule>>([.. store.AttendanceDepartmentRules]);

    public void AddDepartmentRule(AttendanceDepartmentRule rule) => store.AttendanceDepartmentRules.Add(rule);

    public Task<IReadOnlyList<AttendanceExemption>> ListExemptionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceExemption>>([.. store.AttendanceExemptions]);

    public void AddExemption(AttendanceExemption exemption) => store.AttendanceExemptions.Add(exemption);

    public void RemoveExemption(AttendanceExemption exemption) => store.AttendanceExemptions.Remove(exemption);

    public Task<IReadOnlyList<AttendanceDevice>> ListDevicesAsync(AttendanceDeviceSearch search, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceDevice>>(
        [
            .. store.AttendanceDevices
                .Where(d => (search.UserId is not { } userId || d.UserId == userId) && (search.Statuses is not { } statuses || statuses.Contains(d.Status)))
                .OrderByDescending(d => d.RegisteredAtUtc),
        ]);

    public Task<AttendanceDevice?> GetDeviceAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceDevices.FirstOrDefault(d => d.Id == id));

    public Task<AttendanceDevice?> FindDeviceAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceDevices.FirstOrDefault(d => d.TokenHash == tokenHash));

    public void AddDevice(AttendanceDevice device) => store.AttendanceDevices.Add(device);

    public Task<IReadOnlyList<AttendancePunch>> ListPunchesAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendancePunch>>(
            [.. store.AttendancePunches.Where(p => userIds.Contains(p.UserId) && p.Date >= from && p.Date <= to).OrderBy(p => p.OccurredAtUtc)]);

    public void AddPunch(AttendancePunch punch) => store.AttendancePunches.Add(punch);

    public Task<int?> MaxUsedQrSeqAsync(AttendanceQrKind kind, Guid scopeId, long step, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceQrUses.Where(u => u.Kind == kind && u.ScopeId == scopeId && u.Step == step).Max(u => (int?)u.Seq));

    public Task<bool> IsQrUsedAsync(AttendanceQrKind kind, Guid scopeId, long step, int seq, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceQrUses.Any(u => u.Kind == kind && u.ScopeId == scopeId && u.Step == step && u.Seq == seq));

    public void AddQrUse(AttendanceQrUse use) => store.PendingQrUses.Add(use);

    public Task<IReadOnlyList<AttendanceExplanation>> ListExplanationsAsync(AttendanceExplanationSearch search, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceExplanation>>(
        [
            .. store.AttendanceExplanations
                .Where(e => (search.UserIds is not { } userIds || userIds.Contains(e.UserId))
                    && (search.DepartmentIds is not { } departmentIds || departmentIds.Contains(e.DepartmentId))
                    && (search.Status is not { } status || e.Status == status)
                    && (search.From is not { } from || e.Date >= from)
                    && (search.To is not { } to || e.Date <= to))
                .OrderByDescending(e => e.CreatedAtUtc),
        ]);

    public Task<AttendanceExplanation?> GetExplanationAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AttendanceExplanations.FirstOrDefault(e => e.Id == id));

    public void AddExplanation(AttendanceExplanation explanation) => store.AttendanceExplanations.Add(explanation);
}

/// <summary>HMAC-SHA256 với khóa thử nghiệm cố định (như chỉ mục mù thật: chữ thường hex).</summary>
internal sealed class FakeBlindIndexer : Consent.Application.Abstractions.IBlindIndexer
{
    private static readonly byte[] Key = System.Text.Encoding.ASCII.GetBytes("khoa-thu-nghiem-khong-dung-that-0001");

    public string Compute(string value) =>
        Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(Key, System.Text.Encoding.UTF8.GetBytes(value.Trim())));
}
