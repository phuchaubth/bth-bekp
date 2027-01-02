using Consent.Application.Settings;
using Consent.Domain.Patients;
using Consent.Domain.SampleRegistrations;
using Consent.Shared;

namespace Consent.Application.SampleRegistrations;

/// <summary>Danh mục đơn vị gửi mẫu (quyết định 118).</summary>
public interface ISampleUnitRepository
{
    void Add(SampleUnit unit);

    Task<SampleUnit?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Mọi đơn vị, kể cả đơn vị ngưng dùng.</summary>
    Task<IReadOnlyList<SampleUnit>> ListAsync(CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Số tài khoản chưa xóa gắn với từng đơn vị (đơn vị chưa có tài khoản thì không có trong kết quả).</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountAccountsAsync(CancellationToken cancellationToken);
}

/// <summary>Phiếu đăng ký người bệnh của đơn vị gửi mẫu (quyết định 118).</summary>
public interface ISampleRegistrationRepository
{
    void Add(SampleRegistration registration);

    Task<SampleRegistration?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Phiếu có đúng số phiếu này (số đã chuẩn hóa: chữ in hoa); chỉ để đọc.</summary>
    Task<SampleRegistration?> GetByNumberAsync(string number, CancellationToken cancellationToken);

    /// <summary>
    /// Các phiếu có số phiếu kết thúc bằng <paramref name="suffix"/> (người nhận mẫu chỉ gõ số thứ tự), trong đơn vị
    /// <paramref name="unitId"/> nếu có; tối đa hai phiếu, đủ để biết có trùng hay không. Chỉ để đọc.
    /// </summary>
    Task<IReadOnlyList<SampleRegistration>> ListByNumberSuffixAsync(string suffix, Guid? unitId, CancellationToken cancellationToken);

    /// <summary>Một trang kết quả, mới lập trước.</summary>
    Task<PagedResult<SampleRegistration>> SearchAsync(SampleRegistrationSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<int> CountAsync(SampleRegistrationSearch search, CancellationToken cancellationToken);

    /// <summary>Mọi phiếu khớp bộ lọc, xếp theo đơn vị (mã) rồi giờ lập, tối đa <paramref name="take"/> phiếu.</summary>
    Task<IReadOnlyList<SampleRegistration>> ListForOutputAsync(SampleRegistrationSearch search, int take, CancellationToken cancellationToken);

    /// <summary>Họ tên và đơn vị gửi mẫu của tài khoản đang sử dụng, chưa xóa; <c>null</c> nếu không có tài khoản như vậy.</summary>
    Task<SampleAccount?> GetAccountAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Tài khoản đang thao tác: họ tên (ghi người lập, người thu hồi, người nhận mẫu) và đơn vị gửi mẫu (tài khoản đơn vị).</summary>
public sealed record SampleAccount(string FullName, Guid? SampleUnitId);

/// <summary>Số phiếu <c>CLS-{năm}-{số thứ tự}</c>, không trùng kể cả khi lập đồng thời.</summary>
public interface ISampleRegistrationNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>In PDF phiếu đăng ký thông tin người bệnh theo mẫu (mỗi phiếu một trang A4).</summary>
public interface ISampleRegistrationPdfRenderer
{
    byte[] Render(SampleRegistrationPdfDocument document);
}

/// <summary>In PDF danh sách phiếu đăng ký (A4 ngang, gom theo đơn vị gửi mẫu; quyết định 119).</summary>
public interface ISampleRegistrationListPdfRenderer
{
    byte[] Render(SampleRegistrationListPdfDocument document);
}

/// <summary>
/// Trạng thái phiếu khi lọc danh sách; không chọn là mọi phiếu. <see cref="Active"/> là phiếu chưa thu hồi (chờ nhận mẫu, quá hạn, đã
/// nhận mẫu), mặc định của màn hình; các giá trị còn lại là từng trạng thái của <see cref="SampleRegistrationStatus"/>.
/// </summary>
public enum SampleRegistrationState
{
    Active,
    Cancelled,
    Pending,
    Expired,
    Received,
}

/// <summary>
/// Bộ lọc đã xác định phạm vi: <see cref="UnitId"/> là đơn vị được xem (tài khoản đơn vị luôn là đơn vị của mình).
/// <see cref="ExpiredBeforeUtc"/> là mốc hạn nhận mẫu lúc tìm: phiếu chưa nhận mẫu lập trước mốc này là đã quá hạn.
/// </summary>
public sealed record SampleRegistrationSearch(
    Guid? UnitId,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    string? Keyword,
    SampleRegistrationState? State,
    DateTimeOffset ExpiredBeforeUtc);

/// <summary>
/// Lọc danh sách: đơn vị (bệnh viện chọn; tài khoản đơn vị luôn là đơn vị của mình), ngày lập (giờ Việt Nam), từ khóa (họ tên, số
/// phiếu, số căn cước hoặc số hộ chiếu), trạng thái (không chọn là cả phiếu đã thu hồi; màn hình mặc định chọn chưa thu hồi).
/// </summary>
public sealed record SampleRegistrationQuery(
    Guid? UnitId = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Keyword = null,
    SampleRegistrationState? State = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>Dòng danh sách: số căn cước, số điện thoại che bớt (xem đầy đủ ở chi tiết phiếu, có ghi nhật ký).</summary>
public sealed record SampleRegistrationListItemDto(
    Guid Id,
    string Number,
    Guid SampleUnitId,
    string SampleUnitCode,
    string SampleUnitName,
    string FullName,
    Gender Gender,
    DateOnly DateOfBirth,
    string? CitizenIdMasked,
    string PhoneNumberMasked,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc,
    bool IsCancelled,
    SampleRegistrationStatus Status,
    DateTimeOffset ReceiveDeadlineUtc,
    DateTimeOffset? ReceivedAtUtc,
    string? ReceivedByName);

/// <summary>
/// Chi tiết phiếu. <see cref="Status"/> và <see cref="ReceiveDeadlineUtc"/> tính lúc trả lời theo hạn nhận mẫu đang đặt;
/// <see cref="CanEdit"/>, <see cref="CanCancel"/> (thu hồi), <see cref="CanReceive"/>, <see cref="CanUndoReceive"/> là việc tài khoản
/// đang đăng nhập làm được với phiếu lúc này.
/// </summary>
public sealed record SampleRegistrationDto(
    Guid Id,
    string Number,
    Guid SampleUnitId,
    string SampleUnitCode,
    string SampleUnitName,
    string FullName,
    Gender Gender,
    DateOnly DateOfBirth,
    string Ethnicity,
    string Religion,
    string? EducationLevel,
    string? CitizenId,
    string? HealthInsuranceNumber,
    string? Occupation,
    string PermanentAddress,
    string? CurrentAddress,
    string PhoneNumber,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    bool IsCancelled,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByName,
    string? CancelReason,
    bool CanEdit,
    bool CanCancel,
    bool SampleUnitIsActive,
    SampleRegistrationStatus Status,
    DateTimeOffset ReceiveDeadlineUtc,
    DateTimeOffset? ReceivedAtUtc,
    string? ReceivedByName,
    bool CanReceive,
    bool CanUndoReceive);

/// <summary>Thông tin người bệnh khi lập hoặc sửa phiếu (12 mục của mẫu).</summary>
public sealed record SaveSampleRegistrationRequest(
    string? FullName,
    Gender? Gender,
    DateOnly? DateOfBirth,
    string? Ethnicity,
    string? Religion,
    string? EducationLevel,
    string? CitizenId,
    string? HealthInsuranceNumber,
    string? Occupation,
    string? PermanentAddress,
    string? CurrentAddress,
    string? PhoneNumber);

/// <summary>Thu hồi phiếu (đường dẫn và tên trường giữ như quyết định 118).</summary>
public sealed record CancelSampleRegistrationRequest(string? Reason);

/// <summary>Hủy nhận mẫu ghi nhầm (quyết định 119), có lý do.</summary>
public sealed record UndoSampleReceiptRequest(string? Reason);

/// <param name="AccountCount">Số tài khoản (chưa xóa) gắn với đơn vị.</param>
public sealed record SampleUnitDto(Guid Id, string Code, string Name, string? Note, bool IsActive, int AccountCount, DateTimeOffset UpdatedAtUtc);

public sealed record SaveSampleUnitRequest(string? Code, string? Name, string? Note, bool IsActive = true);

public sealed record SampleUnitRefDto(Guid Id, string Code, string Name, bool IsActive);

/// <summary>
/// Việc tài khoản đang đăng nhập làm được ở phân hệ gửi mẫu: lập phiếu (tài khoản đơn vị, đơn vị đang dùng), xem mọi đơn vị (bệnh
/// viện), quản lý danh mục đơn vị, nhận mẫu (quyết định 119); <see cref="Unit"/> là đơn vị của tài khoản đơn vị;
/// <see cref="ValidHours"/> là hạn nhận mẫu đang đặt (số giờ kể từ lúc lập phiếu).
/// </summary>
public sealed record SampleContextDto(
    bool CanRegister, bool CanReadAll, bool CanManage, SampleUnitRefDto? Unit, bool CanReceive, int ValidHours);

public sealed record SampleFile(byte[] Content, string ContentType, string FileName);

/// <summary>Nội dung in: tên đơn vị chủ quản và bệnh viện, logo (Cấu hình hệ thống), mỗi phiếu một trang.</summary>
public sealed record SampleRegistrationPdfDocument(
    string ParentAgency,
    string HospitalName,
    LogoImage? Logo,
    IReadOnlyList<SampleRegistrationPdfPage> Pages,
    string PrintedText);

/// <summary>
/// Một phiếu: 12 mục của mẫu, đơn vị gửi mẫu, người lập. <see cref="StatusText"/> là dòng hạn nhận mẫu (phiếu chờ nhận mẫu) hoặc đã
/// nhận mẫu (giờ, người nhận); <see cref="AlertText"/> là dòng đỏ của phiếu không còn giá trị nhận mẫu: đã thu hồi (kèm lý do) hoặc
/// đã quá hạn.
/// </summary>
public sealed record SampleRegistrationPdfPage(
    string Number,
    string UnitText,
    string FullName,
    Gender Gender,
    DateOnly DateOfBirth,
    string Ethnicity,
    string Religion,
    string? EducationLevel,
    string? CitizenId,
    string? HealthInsuranceNumber,
    string? Occupation,
    string PermanentAddress,
    string? CurrentAddress,
    string PhoneNumber,
    string CreatedText,
    string? AlertText,
    string? StatusText);

/// <summary>
/// Danh sách phiếu để in (quyết định 119): tên đơn vị chủ quản và bệnh viện, tiêu đề, các dòng bộ lọc, mỗi đơn vị gửi mẫu một nhóm,
/// dòng tổng cộng, người và giờ xuất.
/// </summary>
public sealed record SampleRegistrationListPdfDocument(
    string ParentAgency,
    string HospitalName,
    string Title,
    IReadOnlyList<string> FilterLines,
    IReadOnlyList<SampleRegistrationListPdfGroup> Groups,
    string SummaryText,
    string PrintedText);

/// <summary>Các phiếu của một đơn vị gửi mẫu, xếp theo giờ lập.</summary>
public sealed record SampleRegistrationListPdfGroup(string UnitText, string CountText, IReadOnlyList<SampleRegistrationListPdfRow> Rows);

/// <summary>Một dòng danh sách: số thứ tự trong đơn vị, các cột đã ở dạng chữ để in.</summary>
public sealed record SampleRegistrationListPdfRow(
    int Index,
    string Number,
    string FullName,
    string GenderText,
    string DateOfBirthText,
    string? CitizenId,
    string? HealthInsuranceNumber,
    string PhoneNumber,
    string PermanentAddress,
    string CreatedText,
    string StatusText);
