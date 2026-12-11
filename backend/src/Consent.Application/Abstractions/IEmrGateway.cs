namespace Consent.Application.Abstractions;

/// <summary>
/// Gửi PDF phiếu lên hồ sơ bệnh án điện tử (EMR) của HIS theo cách công cụ ghi file của HIS làm (quyết định 111): xác thực tài khoản
/// HIS của nhân viên, tra lượt tiếp nhận, tải tệp lên dịch vụ lưu tệp, ghi bản đính kèm vào CSDL HIS. Địa chỉ dịch vụ, chuỗi kết nối và
/// các câu SQL (tên bảng, cột, giá trị cố định của HIS) nằm trong cấu hình máy chủ do phòng CNTT bệnh viện viết, không nằm trong mã
/// nguồn. Mật khẩu HIS chỉ dùng cho lần xác thực, không lưu, không ghi nhật ký.
/// </summary>
public interface IEmrGateway
{
    /// <summary>Đã cấu hình đủ để gửi.</summary>
    bool IsEnabled { get; }

    Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary>Tra lượt tiếp nhận ngoại trú theo số tiếp nhận và mã y tế (lấy ID người bệnh, ID tiếp nhận trên HIS).</summary>
    Task<EmrRecordResult> FindRecordAsync(string encounterNo, string patientCode, CancellationToken cancellationToken);

    /// <summary>HIS đã có bản đính kèm mang mã <paramref name="attachmentId"/> chưa.</summary>
    Task<EmrCheckStatus> IsAttachedAsync(string attachmentId, CancellationToken cancellationToken);

    /// <summary>Tải tệp lên dịch vụ lưu tệp của HIS, nhận về đường dẫn tệp.</summary>
    Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken);

    /// <summary>Ghi bản đính kèm vào CSDL HIS và kiểm tra lại bằng mã đính kèm trong cùng một giao dịch.</summary>
    Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken);
}

public enum HisLoginStatus
{
    Success,

    /// <summary>HIS từ chối: sai tài khoản hoặc mật khẩu, tài khoản bị khóa.</summary>
    Rejected,

    /// <summary>Không gọi được HIS (mạng, quá thời gian, phản hồi lạ).</summary>
    Unavailable,
}

/// <summary>Kết quả xác thực: mã nhân viên trên HIS (ghi vào người tạo bản đính kèm) và họ tên.</summary>
public sealed record HisLoginResult(HisLoginStatus Status, string? EmployeeId, string? EmployeeName)
{
    public static HisLoginResult Of(HisLoginStatus status) => new(status, null, null);
}

public enum EmrRecordStatus
{
    Found,
    NotFound,

    /// <summary>Nhiều lượt tiếp nhận khác nhau cùng khớp: không tự chọn.</summary>
    Ambiguous,
    Unavailable,
}

/// <summary>ID người bệnh và ID tiếp nhận trên HIS (giữ dạng chữ như HIS trả về).</summary>
public sealed record EmrRecordResult(EmrRecordStatus Status, string? PatientId, string? EncounterId)
{
    public static EmrRecordResult Of(EmrRecordStatus status) => new(status, null, null);
}

public enum EmrCheckStatus
{
    Attached,
    NotAttached,
    Unavailable,
}

public enum EmrUploadStatus
{
    Uploaded,

    /// <summary>Dịch vụ lưu tệp từ chối tệp này hoặc trả về nội dung không dùng được.</summary>
    Failed,

    /// <summary>Không gọi được dịch vụ lưu tệp (mạng, quá thời gian, lỗi máy chủ).</summary>
    Unavailable,
}

public sealed record EmrUploadResult(EmrUploadStatus Status, string? FilePath)
{
    public static EmrUploadResult Of(EmrUploadStatus status) => new(status, null);
}

public enum EmrWriteStatus
{
    Written,

    /// <summary>Câu ghi chạy lỗi, không ghi dòng nào, hoặc câu kiểm tra không thấy bản vừa ghi (đã hoàn tác).</summary>
    Failed,

    /// <summary>Không kết nối được CSDL HIS.</summary>
    Unavailable,
}

/// <param name="Detail">Lý do ngắn khi ghi lỗi (mã lỗi SQL, không có nội dung lỗi vì có thể chứa giá trị tham số).</param>
public sealed record EmrWriteResult(EmrWriteStatus Status, string? Detail = null);

/// <summary>
/// Giá trị ghi vào bản đính kèm, truyền vào câu ghi cấu hình được dưới dạng tham số đặt tên (mọi giá trị đều là chuỗi, như công cụ
/// ghi file của HIS).
/// </summary>
/// <param name="AttachmentId">Mã bản đính kèm (UUID v4).</param>
/// <param name="FileName">Tên tệp có đuôi (tên gốc, tên gửi lên dịch vụ lưu tệp).</param>
/// <param name="FileTitle">Tên tệp bỏ đuôi.</param>
/// <param name="FileType">Đuôi tệp có dấu chấm (<c>.pdf</c>).</param>
/// <param name="FilePath">Đường dẫn dịch vụ lưu tệp trả về.</param>
/// <param name="ParentKey">Khóa cha của bản đính kèm: số tiếp nhận + ID nút cây + nhóm của nút + mã loại tài liệu.</param>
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
    string TemplateName);
