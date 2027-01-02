using Consent.Domain.Emr;

namespace Consent.Application.Abstractions;

/// <summary>
/// Đẩy PDF phiếu đã ký vào bệnh án trên HIS theo cách công cụ ghi file của HIS làm (quyết định 196): xác thực tài khoản HIS của nhân
/// viên, tra lượt tiếp nhận, tải tệp lên dịch vụ lưu tệp, ghi bản đính kèm vào CSDL HIS. Địa chỉ dịch vụ, chuỗi kết nối và các câu SQL
/// (tên bảng, cột, giá trị cố định của HIS) nằm trong cấu hình máy chủ do phòng CNTT bệnh viện viết, không nằm trong mã nguồn. Mật khẩu
/// HIS chỉ dùng cho lần xác thực, không lưu, không ghi nhật ký.
/// </summary>
public interface IEmrGateway
{
    /// <summary>HIS máy chủ đang nối tới; <c>null</c> khi chưa cấu hình.</summary>
    EmrTarget? Target { get; }

    /// <summary>Vì sao máy chủ chưa ghi được vào bệnh án nội trú (cấu hình còn thiếu gì, quyết định 205); <c>null</c> khi ghi được.</summary>
    string? InpatientProblem { get; }

    /// <summary>Danh mục loại tài liệu và cây thư mục bệnh án (nhánh ngoại trú, nhánh nội trú) của HIS.</summary>
    Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken);

    Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Tra lượt tiếp nhận theo số tiếp nhận và mã y tế (lấy ID người bệnh, ID tiếp nhận trên HIS), kèm số bản đính kèm cùng loại tài liệu, cùng
    /// vị trí HIS đã có ở lượt đó.
    /// </summary>
    /// <param name="inpatient">Tra cả bệnh án nội trú của lượt đó; <c>false</c> thì kết quả không có bệnh án nội trú, kể cả khi HIS đã có.</param>
    Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, string folderId, bool inpatient, CancellationToken cancellationToken);

    /// <summary>HIS đã có bản đính kèm mang mã <paramref name="attachmentId"/> chưa.</summary>
    /// <param name="encounterNo">
    /// Số tiếp nhận lúc ghi bản đó: bảng đính kèm của HIS rất lớn và thường không có chỉ mục theo mã đính kèm, nên câu tra chỉ xem file của lượt này.
    /// </param>
    Task<EmrCheckResult> IsAttachedAsync(string attachmentId, string encounterNo, CancellationToken cancellationToken);

    /// <summary>Tải tệp lên dịch vụ lưu tệp của HIS, nhận về đường dẫn tệp.</summary>
    Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken);

    /// <summary>Ghi bản đính kèm vào CSDL HIS và kiểm tra lại bằng mã đính kèm trong cùng một giao dịch.</summary>
    Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken);
}

/// <summary>Một loại tài liệu bệnh án của HIS.</summary>
public sealed record EmrDocumentType(string Id, string Code, string Name);

/// <summary>Một thư mục trên cây bệnh án của HIS.</summary>
/// <param name="ParentId">ID thư mục cha; trống khi là gốc hoặc câu truy vấn không trả cột này. Cha có thể không nằm trong danh mục.</param>
/// <param name="Inpatient">Nằm ở cây bệnh án nội trú; <c>false</c> là cây ngoại trú.</param>
public sealed record EmrFolder(string Id, string Name, string? GroupName, string? ParentId = null, bool Inpatient = false);

/// <param name="Available">Lấy được danh mục; <c>false</c>: HIS không trả lời hoặc câu truy vấn lỗi.</param>
/// <param name="Reason">Lý do ngắn khi không lấy được (nghĩa của lỗi kèm mã lỗi SQL).</param>
/// <param name="InpatientProblem">
/// Vì sao danh mục chưa có cây nội trú (máy chủ chưa cấu hình, câu truy vấn lỗi); <c>null</c> khi đã đọc được. Loại tài liệu và cây ngoại trú
/// không phụ thuộc vào phần này.
/// </param>
public sealed record EmrCatalog(
    bool Available,
    IReadOnlyList<EmrDocumentType> DocumentTypes,
    IReadOnlyList<EmrFolder> Folders,
    string? Reason = null,
    string? InpatientProblem = null)
{
    public static EmrCatalog Unavailable { get; } = new(false, [], []);
}

public enum HisLoginStatus
{
    Success,

    /// <summary>HIS trả lời là không được: sai tài khoản hoặc mật khẩu, tài khoản bị khóa.</summary>
    Rejected,

    /// <summary>Không gọi được HIS (mạng, quá thời gian) hoặc HIS không trả lời đúng dạng, không trả mã nhân viên.</summary>
    Unavailable,
}

/// <summary>Kết quả xác thực: mã nhân viên trên HIS (ghi vào người tạo bản đính kèm) và họ tên.</summary>
/// <param name="Reason">Lý do ngắn khi <see cref="HisLoginStatus.Unavailable"/> (mã HTTP, không có nội dung phản hồi).</param>
public sealed record HisLoginResult(HisLoginStatus Status, string? EmployeeId, string? EmployeeName, string? Reason = null)
{
    public static HisLoginResult Of(HisLoginStatus status, string? reason = null) => new(status, null, null, reason);
}

/// <summary>Lỗi của HIS thuộc loại nào, để việc tự gửi biết nên thử lại, dừng hẳn hay chỉ bỏ qua một phiếu (quyết định 206).</summary>
public enum EmrFault
{
    /// <summary>HIS đang tắt, quá tải hoặc mạng chập chờn: lát nữa thử lại là được.</summary>
    Temporary,

    /// <summary>Sai địa chỉ, câu truy vấn, tài khoản hay quyền: phiếu nào cũng lỗi cho tới khi có người sửa.</summary>
    Configuration,

    /// <summary>Chưa rõ do cấu hình hay do dữ liệu của riêng phiếu này.</summary>
    Unclear,
}

public enum EmrRecordStatus
{
    Found,
    NotFound,

    /// <summary>Nhiều lượt tiếp nhận (hoặc nhiều bệnh án nội trú) khác nhau cùng khớp: không tự chọn.</summary>
    Ambiguous,
    Unavailable,
}

/// <summary>ID người bệnh và ID tiếp nhận trên HIS (giữ dạng chữ như HIS trả về).</summary>
/// <param name="ExistingDocuments">
/// Số bản đính kèm cùng loại tài liệu, cùng vị trí HIS đã có ở lượt này; <c>null</c> khi câu tra cứu không trả cột này hoặc trả giá trị
/// không phải số.
/// </param>
/// <param name="Reason">Lý do ngắn khi <see cref="EmrRecordStatus.Unavailable"/> (nghĩa của lỗi kèm mã lỗi SQL).</param>
/// <param name="InpatientId">ID bệnh án nội trú trên HIS; <c>null</c> khi HIS chưa có bệnh án của lượt này hoặc không tra bệnh án nội trú.</param>
/// <param name="InpatientNo">Số bệnh án nội trú; có hay trống cùng lúc với <paramref name="InpatientId"/>.</param>
/// <param name="Fault">Loại lỗi khi không tra được.</param>
public sealed record EmrRecordResult(
    EmrRecordStatus Status,
    string? PatientId,
    string? EncounterId,
    int? ExistingDocuments = null,
    string? Reason = null,
    string? InpatientId = null,
    string? InpatientNo = null,
    EmrFault Fault = EmrFault.Temporary)
{
    public static EmrRecordResult Of(EmrRecordStatus status, string? reason = null, EmrFault fault = EmrFault.Temporary) =>
        new(status, null, null, null, reason, Fault: fault);
}

public enum EmrCheckStatus
{
    Attached,
    NotAttached,
    Unavailable,
}

/// <param name="Reason">Lý do ngắn khi <see cref="EmrCheckStatus.Unavailable"/> (nghĩa của lỗi kèm mã lỗi SQL).</param>
public sealed record EmrCheckResult(EmrCheckStatus Status, string? Reason = null, EmrFault Fault = EmrFault.Temporary);

public enum EmrUploadStatus
{
    Uploaded,

    /// <summary>Dịch vụ lưu tệp từ chối tệp này.</summary>
    Failed,

    /// <summary>Không gọi được dịch vụ lưu tệp (mạng, quá thời gian, lỗi máy chủ, phản hồi không dùng được).</summary>
    Unavailable,
}

/// <param name="Reason">Lý do ngắn khi không tải lên được (mã HTTP, không có nội dung phản hồi).</param>
public sealed record EmrUploadResult(EmrUploadStatus Status, string? FilePath, string? Reason = null, EmrFault Fault = EmrFault.Temporary)
{
    public static EmrUploadResult Of(EmrUploadStatus status, string? reason = null, EmrFault fault = EmrFault.Temporary) =>
        new(status, null, reason, fault);
}

public enum EmrWriteStatus
{
    Written,

    /// <summary>Câu ghi chạy lỗi, không ghi dòng nào, hoặc câu kiểm tra không thấy bản vừa ghi (đã hoàn tác).</summary>
    Failed,

    /// <summary>Không kết nối được CSDL HIS.</summary>
    Unavailable,
}

/// <param name="Detail">
/// Lý do ngắn khi không ghi được (nghĩa của lỗi kèm mã lỗi SQL, không có nội dung lỗi vì có thể chứa giá trị tham số).
/// </param>
public sealed record EmrWriteResult(EmrWriteStatus Status, string? Detail = null, EmrFault Fault = EmrFault.Temporary);

/// <summary>
/// Giá trị ghi vào bản đính kèm, truyền vào câu ghi cấu hình được dưới dạng tham số đặt tên (mọi giá trị đều là chuỗi, như công cụ
/// ghi file của HIS).
/// </summary>
/// <param name="AttachmentId">Mã bản đính kèm (UUID v4).</param>
/// <param name="FileName">Tên tệp có đuôi (tên gốc, tên gửi lên dịch vụ lưu tệp).</param>
/// <param name="FileTitle">Tên tệp bỏ đuôi.</param>
/// <param name="FileType">Đuôi tệp có dấu chấm (<c>.pdf</c>).</param>
/// <param name="FilePath">Đường dẫn dịch vụ lưu tệp trả về.</param>
/// <param name="ParentKey">
/// Khóa cha của bản đính kèm: số tiếp nhận (bệnh án nội trú thì số bệnh án) + ID thư mục + nhóm của thư mục + mã loại tài liệu.
/// </param>
/// <param name="InpatientId">ID bệnh án nội trú trên HIS; <c>null</c> khi ghi vào hồ sơ ngoại trú, kể cả khi lượt đó đã có bệnh án nội trú.</param>
public sealed record EmrAttachment(
    string AttachmentId,
    string DocumentTypeId,
    string DocumentTypeCode,
    string DocumentTypeName,
    string FolderId,
    string? FolderGroupName,
    string PatientId,
    string EncounterId,
    string EncounterNo,
    string PatientCode,
    string FileName,
    string FileTitle,
    string FileType,
    string FilePath,
    string EmployeeId,
    string ParentKey,
    string FormNo,
    string TemplateName,
    string? InpatientId);

/// <summary>Tình huống HIS giả lập diễn lại, để xem thử việc tự gửi khi HIS trục trặc (quyết định 206).</summary>
public enum EmrSimulation
{
    Normal,

    /// <summary>Không trả lời yêu cầu nào.</summary>
    NotResponding,

    /// <summary>Tài khoản SQL thiếu quyền ghi bản đính kèm.</summary>
    NoPermission,

    /// <summary>Đã ghi bản đính kèm nhưng mất kết nối trước khi trả lời: lần sau phải hỏi lại HIS, không được ghi thêm bản nữa.</summary>
    LostReply,
}

/// <summary>HIS giả lập: đổi được tình huống để diễn thử. HIS thật không cài giao diện này.</summary>
public interface IEmrSimulator
{
    EmrSimulation Simulation { get; set; }
}
