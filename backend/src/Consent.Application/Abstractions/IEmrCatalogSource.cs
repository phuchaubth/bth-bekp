namespace Consent.Application.Abstractions;

/// <summary>Một loại tài liệu EMR của HIS (quyết định 101).</summary>
public sealed record ExternalEmrDocumentType(string Id, string Code, string Name);

/// <summary>Một nút cây thư mục EMR của HIS (quyết định 101).</summary>
public sealed record ExternalEmrFolder(string Id, string Name, string? GroupName, string? ParentId, int? Level, int? SortOrder);

public enum EmrCatalogStatus
{
    Found,

    /// <summary>API thông tin người bệnh chưa cấu hình câu truy vấn danh mục EMR.</summary>
    NotConfigured,

    /// <summary>Không lấy được (lỗi mạng, quá thời gian, CSDL bệnh viện lỗi, phản hồi lạ).</summary>
    Unavailable,

    /// <summary>Chưa cấu hình API thông tin người bệnh (<c>PatientSource:Provider</c> khác <c>Api</c>).</summary>
    Disabled,
}

public sealed record EmrCatalog(
    EmrCatalogStatus Status, IReadOnlyList<ExternalEmrDocumentType> DocumentTypes, IReadOnlyList<ExternalEmrFolder> Folders)
{
    public static EmrCatalog WithStatus(EmrCatalogStatus status) => new(status, [], []);
}

/// <summary>
/// Danh mục loại tài liệu và cây thư mục EMR của HIS, lấy qua API thông tin người bệnh (quyết định 101); câu truy vấn do
/// phòng CNTT bệnh viện viết. Dùng để chọn nơi lưu PDF của từng mẫu phiếu.
/// </summary>
public interface IEmrCatalogSource
{
    bool IsEnabled { get; }

    /// <summary>Lấy cả hai danh mục; một trong hai lỗi thì trả lỗi đó.</summary>
    Task<EmrCatalog> GetAsync(CancellationToken cancellationToken);
}
