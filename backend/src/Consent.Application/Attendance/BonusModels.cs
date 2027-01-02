using Consent.Domain.Attendance;
using Consent.Domain.Personnel;

namespace Consent.Application.Attendance;

/// <summary>Kho dữ liệu thu nhập tăng thêm (quyết định 81e): nhóm, bảng tháng, bảng chấm công đã duyệt, nhân viên kèm hồ sơ.</summary>
public interface IBonusRepository
{
    /// <summary>Mọi nhóm kèm khoa/phòng (theo dõi thay đổi để lưu).</summary>
    Task<IReadOnlyList<BonusGroup>> ListGroupsAsync(CancellationToken cancellationToken);

    void AddGroup(BonusGroup group);

    void RemoveGroup(BonusGroup group);

    /// <summary>Số hồ sơ nhân viên chọn từng nhóm làm nhóm riêng (nhóm không ai chọn thì không có trong danh sách).</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountProfilesByGroupAsync(CancellationToken cancellationToken);

    /// <summary>Bảng của tháng kèm các dòng (theo dõi thay đổi để lưu); chưa lập thì null.</summary>
    Task<BonusSheet?> GetSheetAsync(int year, int month, CancellationToken cancellationToken);

    void AddSheet(BonusSheet sheet);

    /// <summary>Lưới đã khóa lúc duyệt của các bảng chấm công đã được Phòng TCCB duyệt trong tháng.</summary>
    Task<IReadOnlyList<BonusLockedGrid>> ListLockedGridsAsync(int year, int month, CancellationToken cancellationToken);

    /// <summary>
    /// Nhân viên (kể cả tài khoản ngưng sử dụng, trừ tài khoản đã xóa và tài khoản chỉ dùng màn hình) kèm phần thu nhập tăng thêm của hồ
    /// sơ.
    /// </summary>
    Task<IReadOnlyList<BonusStaff>> ListStaffAsync(CancellationToken cancellationToken);

    /// <summary>Một nhân viên như <see cref="ListStaffAsync"/>; không có (đã xóa, tài khoản màn hình) thì null.</summary>
    Task<BonusStaff?> GetStaffAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Hồ sơ của các tài khoản (theo dõi thay đổi để lưu).</summary>
    Task<IReadOnlyList<EmployeeProfile>> ListProfilesForUpdateAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Người đang giữ các Mã TCKT (mọi hồ sơ, kể cả của tài khoản đã xóa: mỗi mã chỉ một hồ sơ).</summary>
    Task<IReadOnlyList<BonusCodeOwner>> ListFinanceCodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);
}

/// <summary>Lưới đã khóa (JSON các dòng nhân viên) của bảng chấm công khoa/phòng đã duyệt; ô đầu tiên là buổi sáng ngày đầu kỳ của bảng.</summary>
public sealed record BonusLockedGrid(Guid DepartmentId, DateOnly FromDate, string LockedGrid);

/// <summary>Một nhân viên trên thẻ Nhân viên của trang Thu nhập tăng thêm: tài khoản, khoa/phòng chính, hồ sơ (null là chưa có hồ sơ).</summary>
public sealed record BonusStaff(
    Guid UserId,
    string FullName,
    string? Title,
    Guid? DepartmentId,
    bool IsActive,
    string? EmployeeCode,
    DateOnly? HireDate,
    string? FinanceCode,
    decimal? BonusRate,
    DateOnly? TerminationDate,
    Guid? BonusGroupId);

/// <summary>Tài khoản đang giữ một Mã TCKT.</summary>
public sealed record BonusCodeOwner(Guid UserId, string FinanceCode, string FullName);
