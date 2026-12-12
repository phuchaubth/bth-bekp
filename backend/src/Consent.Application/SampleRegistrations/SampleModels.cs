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

    /// <summary>Một trang kết quả, mới lập trước.</summary>
    Task<PagedResult<SampleRegistration>> SearchAsync(SampleRegistrationSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<int> CountAsync(SampleRegistrationSearch search, CancellationToken cancellationToken);

    /// <summary>Mọi phiếu khớp bộ lọc, xếp theo đơn vị (mã) rồi giờ lập, tối đa <paramref name="take"/> phiếu.</summary>
    Task<IReadOnlyList<SampleRegistration>> ListForOutputAsync(SampleRegistrationSearch search, int take, CancellationToken cancellationToken);

    /// <summary>Họ tên và đơn vị gửi mẫu của tài khoản đang sử dụng, chưa xóa; <c>null</c> nếu không có tài khoản như vậy.</summary>
    Task<SampleAccount?> GetAccountAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Tài khoản đang thao tác: họ tên (ghi người lập, người hủy) và đơn vị gửi mẫu (tài khoản đơn vị).</summary>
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

/// <summary>Trạng thái phiếu khi lọc danh sách: đang dùng (chưa hủy) hoặc đã hủy; không chọn là cả hai.</summary>
public enum SampleRegistrationState
{
    Active,
    Cancelled,
}

/// <summary>Bộ lọc đã xác định phạm vi: <see cref="UnitId"/> là đơn vị được xem (tài khoản đơn vị luôn là đơn vị của mình).</summary>
public sealed record SampleRegistrationSearch(
    Guid? UnitId,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    string? Keyword,
    SampleRegistrationState? State);

/// <summary>
/// Lọc danh sách: đơn vị (bệnh viện chọn; tài khoản đơn vị luôn là đơn vị của mình), ngày lập (giờ Việt Nam), từ khóa (họ tên, số
/// phiếu, số căn cước hoặc số hộ chiếu), trạng thái (không chọn là cả phiếu đã hủy; màn hình mặc định chọn chưa hủy).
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
    bool IsCancelled);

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
    bool CanCancel);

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

public sealed record CancelSampleRegistrationRequest(string? Reason);

/// <param name="AccountCount">Số tài khoản (chưa xóa) gắn với đơn vị.</param>
public sealed record SampleUnitDto(Guid Id, string Code, string Name, string? Note, bool IsActive, int AccountCount, DateTimeOffset UpdatedAtUtc);

public sealed record SaveSampleUnitRequest(string? Code, string? Name, string? Note, bool IsActive = true);

public sealed record SampleUnitRefDto(Guid Id, string Code, string Name, bool IsActive);

/// <summary>
/// Việc tài khoản đang đăng nhập làm được ở phân hệ gửi mẫu: lập phiếu (tài khoản đơn vị, đơn vị đang dùng), xem mọi đơn vị (bệnh
/// viện), quản lý danh mục đơn vị; <see cref="Unit"/> là đơn vị của tài khoản đơn vị.
/// </summary>
public sealed record SampleContextDto(bool CanRegister, bool CanReadAll, bool CanManage, SampleUnitRefDto? Unit);

public sealed record SampleFile(byte[] Content, string ContentType, string FileName);

/// <summary>Nội dung in: tên đơn vị chủ quản và bệnh viện, logo (Cấu hình hệ thống), mỗi phiếu một trang.</summary>
public sealed record SampleRegistrationPdfDocument(
    string ParentAgency,
    string HospitalName,
    LogoImage? Logo,
    IReadOnlyList<SampleRegistrationPdfPage> Pages,
    string PrintedText);

/// <summary>Một phiếu: 12 mục của mẫu, đơn vị gửi mẫu, người lập; phiếu đã hủy có dòng ghi đã hủy và lý do.</summary>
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
    string? CancelledText);
