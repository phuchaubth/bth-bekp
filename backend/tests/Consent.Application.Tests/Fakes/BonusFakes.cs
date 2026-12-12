using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;

namespace Consent.Application.Tests.Fakes;

/// <summary>
/// Kho thu nhập tăng thêm trong bộ nhớ (quyết định 81e), cùng quy tắc với kho thật: nhân viên là tài khoản chưa xóa (kể cả đang ngưng sử
/// dụng) không phải tài khoản màn hình; lưới bảng chấm công là ảnh chụp lúc duyệt của các bảng đã duyệt; chủ Mã TCKT tính cả tài khoản
/// đã xóa.
/// </summary>
internal sealed class InMemoryBonusRepository(InMemoryStore store) : IBonusRepository
{
    public Task<IReadOnlyList<BonusGroup>> ListGroupsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BonusGroup>>([.. store.BonusGroups]);

    public void AddGroup(BonusGroup group) => store.BonusGroups.Add(group);

    public void RemoveGroup(BonusGroup group) => store.BonusGroups.Remove(group);

    public Task<IReadOnlyDictionary<Guid, int>> CountProfilesByGroupAsync(CancellationToken cancellationToken)
    {
        var people = People().Select(u => u.Id).ToHashSet();
        return Task.FromResult<IReadOnlyDictionary<Guid, int>>(store.EmployeeProfiles
            .Where(p => p.BonusGroupId is not null && people.Contains(p.UserId))
            .GroupBy(p => p.BonusGroupId!.Value)
            .ToDictionary(g => g.Key, g => g.Count()));
    }

    public Task<BonusSheet?> GetSheetAsync(int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult(store.BonusSheets.FirstOrDefault(s => s.Year == year && s.Month == month));

    public void AddSheet(BonusSheet sheet) => store.BonusSheets.Add(sheet);

    public Task<IReadOnlyList<BonusLockedGrid>> ListLockedGridsAsync(int year, int month, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BonusLockedGrid>>(
        [
            .. store.AttendanceSheets
                .Where(s => s.Year == year && s.Month == month && s.Status == AttendanceSheetStatus.Approved && s.LockedGrid is not null)
                .Select(s => new BonusLockedGrid(s.DepartmentId, s.FromDate, s.LockedGrid!)),
        ]);

    public Task<IReadOnlyList<BonusStaff>> ListStaffAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BonusStaff>>(
            [.. People().OrderBy(u => u.FullName, StringComparer.Ordinal).ThenBy(u => u.UserName, StringComparer.Ordinal).Select(Staff)]);

    public Task<BonusStaff?> GetStaffAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(People().Where(u => u.Id == userId).Select(Staff).FirstOrDefault());

    public Task<IReadOnlyList<EmployeeProfile>> ListProfilesForUpdateAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmployeeProfile>>([.. store.EmployeeProfiles.Where(p => userIds.Contains(p.UserId))]);

    public Task<IReadOnlyList<BonusCodeOwner>> ListFinanceCodeOwnersAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BonusCodeOwner>>(
        [
            .. from p in store.EmployeeProfiles
               join u in store.Users on p.UserId equals u.Id
               where p.FinanceCode is not null && codes.Contains(p.FinanceCode)
               select new BonusCodeOwner(u.Id, p.FinanceCode!, u.FullName),
        ]);

    private BonusStaff Staff(User user)
    {
        var profile = store.EmployeeProfiles.Find(p => p.UserId == user.Id);
        return new BonusStaff(
            user.Id,
            user.FullName,
            user.Title,
            user.DepartmentId,
            user.IsActive,
            profile?.EmployeeCode,
            profile?.HireDate,
            profile?.FinanceCode,
            profile?.BonusRate,
            profile?.TerminationDate,
            profile?.BonusGroupId);
    }

    /// <summary>Tài khoản chưa xóa (kể cả ngưng sử dụng) không phải tài khoản màn hình (chỉ có quyền màn hình).</summary>
    private IEnumerable<User> People()
    {
        var permissions = store.Roles.ToDictionary(r => r.Id, r => r.PermissionCodes.ToList());
        return store.Users.Where(u => !u.IsDeleted && !ScreenOnly(u));

        bool ScreenOnly(User user)
        {
            var codes = user.RoleIds.SelectMany(id => permissions.GetValueOrDefault(id) ?? []).ToList();
            return codes.Count > 0 && codes.TrueForAll(PermissionCatalog.ScreenCodes.Contains);
        }
    }
}

/// <summary>Giữ lại bảng thu nhập tăng thêm được in PDF; trả về nội dung giả.</summary>
internal sealed class CapturingBonusPdf : IBonusPdfRenderer
{
    public List<BonusDocument> Documents { get; } = [];

    public byte[] Render(BonusDocument document)
    {
        Documents.Add(document);
        return "%PDF-giả lập"u8.ToArray();
    }
}

/// <summary>Giữ lại bảng thu nhập tăng thêm được xuất Excel; trả về nội dung giả.</summary>
internal sealed class CapturingBonusWorkbook : IBonusWorkbookWriter
{
    public List<BonusDocument> Documents { get; } = [];

    public byte[] Write(BonusDocument document)
    {
        Documents.Add(document);
        return "xlsx-giả lập"u8.ToArray();
    }
}
