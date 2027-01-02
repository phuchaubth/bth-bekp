using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Kho lịch trực và đề nghị đổi trực (quyết định 81c).</summary>
public interface IDutyRosterRepository
{
    /// <summary>Lịch trực theo mã, kèm người và ô (theo dõi thay đổi).</summary>
    Task<DutyRoster?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lịch trực của một phạm vi (khoa/phòng hoặc tên lịch toàn viện) trong tháng, kèm người và ô (theo dõi thay đổi).</summary>
    Task<DutyRoster?> FindAsync(string scopeKey, int year, int month, CancellationToken cancellationToken);

    /// <summary>Các lịch trực của tháng (không kèm ô).</summary>
    Task<IReadOnlyList<DutyRosterSummary>> ListAsync(int year, int month, CancellationToken cancellationToken);

    /// <summary>Tóm tắt các lịch trực theo mã (lịch đã xóa không có).</summary>
    Task<IReadOnlyList<DutyRosterSummary>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Các lịch trực đã duyệt của tháng, kèm người và ô (không theo dõi thay đổi), để xem, in lịch trực toàn viện.</summary>
    Task<IReadOnlyList<DutyRoster>> ListApprovedAsync(int year, int month, CancellationToken cancellationToken);

    /// <summary>Các lịch trực đã duyệt của tháng có <paramref name="userId"/> trên lịch (không kèm ô).</summary>
    Task<IReadOnlyList<DutyRosterSummary>> ListApprovedOfMemberAsync(Guid userId, int year, int month, CancellationToken cancellationToken);

    /// <summary>Ô của các lịch trực đã duyệt của những người <paramref name="userIds"/> trong khoảng ngày (cả hai đầu).</summary>
    Task<IReadOnlyList<DutyRosterDay>> ListApprovedDaysAsync(
        IReadOnlyCollection<Guid> userIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Mọi ô của các lịch trực đã duyệt trong khoảng ngày (cả hai đầu), để biết ai đang trực.</summary>
    Task<IReadOnlyList<DutyRosterDay>> ListApprovedDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void Add(DutyRoster roster);

    void Remove(DutyRoster roster);

    /// <summary>Đề nghị đổi trực theo mã, kèm các ngày (theo dõi thay đổi).</summary>
    Task<DutySwapRequest?> GetSwapAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Đề nghị đổi trực theo điều kiện, kèm các ngày, mới nhất trước, tối đa 500 đề nghị.</summary>
    Task<IReadOnlyList<DutySwapRequest>> ListSwapsAsync(DutySwapSearch search, CancellationToken cancellationToken);

    /// <summary>Đề nghị đổi trực còn chờ của một lịch (theo dõi thay đổi), để hủy khi lịch bị trả lại.</summary>
    Task<IReadOnlyList<DutySwapRequest>> ListPendingSwapsAsync(Guid rosterId, CancellationToken cancellationToken);

    /// <summary>Lịch đã có đề nghị đổi trực (kể cả đã xử lý): không xóa lịch được (giữ lịch sử).</summary>
    Task<bool> HasSwapsAsync(Guid rosterId, CancellationToken cancellationToken);

    void AddSwap(DutySwapRequest swap);

    /// <summary>Số đề nghị đổi trực ở trạng thái <paramref name="status"/> (của người được đề nghị <paramref name="counterpartUserId"/> nếu có).</summary>
    Task<int> CountSwapsAsync(DutySwapStatus status, Guid? counterpartUserId, CancellationToken cancellationToken);

    /// <summary>Số lịch trực ở trạng thái <paramref name="status"/> (mọi tháng).</summary>
    Task<int> CountRostersAsync(DutyRosterStatus status, CancellationToken cancellationToken);
}

/// <summary>Tóm tắt một lịch trực trong danh sách của tháng.</summary>
public sealed record DutyRosterSummary(
    Guid Id,
    DutyRosterKind Kind,
    Guid? DepartmentId,
    string? Title,
    int Year,
    int Month,
    DutyRosterStatus Status,
    int MemberCount,
    int EntryCount,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    string? ReturnReason);

/// <summary>Một ô của lịch trực đã duyệt: lịch nào (khoa/phòng hoặc tên lịch toàn viện), người, ngày, ký hiệu.</summary>
public sealed record DutyRosterDay(
    Guid RosterId,
    DutyRosterKind Kind,
    Guid? DepartmentId,
    string? Title,
    Guid UserId,
    DateOnly Date,
    string Code,
    DateTimeOffset? ApprovedAtUtc);

/// <summary>
/// Điều kiện tìm đề nghị đổi trực; điều kiện để trống là không lọc. <paramref name="ParticipantUserId"/>: người đề nghị hoặc người được
/// đề nghị; <paramref name="Year"/>, <paramref name="Month"/>: tháng của lịch trực.
/// </summary>
public sealed record DutySwapSearch(
    Guid? ParticipantUserId = null,
    Guid? RosterId = null,
    int? Year = null,
    int? Month = null,
    DutySwapStatus? Status = null);

/// <summary>Dựng PDF lịch trực (tầng Infrastructure).</summary>
public interface IDutyRosterPdfRenderer
{
    byte[] Render(DutyRosterDocument document);
}

/// <summary>
/// Lịch trực để in (A4 dọc), theo ngày: ai trực, ai nghỉ bù. <paramref name="ShowGroup"/>: có cột lịch trực (lịch toàn viện: mỗi khoa,
/// mỗi lịch toàn viện một dòng trong ngày); <paramref name="ShowRest"/>: có cột nghỉ bù. <paramref name="StatusText"/>: lịch chưa duyệt
/// (in chữ đỏ), trống khi đã duyệt; <paramref name="Signers"/>: chức danh ký cuối trang.
/// </summary>
public sealed record DutyRosterDocument(
    string ParentAgency,
    string HospitalName,
    Settings.LogoImage? Logo,
    string Title,
    string Subtitle,
    string? StatusText,
    bool ShowGroup,
    bool ShowRest,
    IReadOnlyList<DutyRosterDocumentRow> Rows,
    string? ApprovalText,
    IReadOnlyList<string> Signers,
    string PrintedText);

/// <summary>Một dòng của lịch trực in: ngày, thứ (cuối tuần, ngày lễ tô nền), lịch, người trực (kèm ký hiệu), người nghỉ bù.</summary>
public sealed record DutyRosterDocumentRow(
    string DateText,
    string WeekdayText,
    bool OffDay,
    string? Group,
    string Duty,
    string? Rest);
