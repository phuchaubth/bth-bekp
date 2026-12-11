using Microsoft.Data.SqlClient;

namespace Consent.Infrastructure.Emr;

/// <summary>
/// Gửi PDF phiếu đã ký lên hồ sơ bệnh án điện tử (EMR) của HIS (mục <c>EmrSend</c>, quyết định 111). Mọi giá trị riêng của HIS (địa chỉ
/// dịch vụ, tên bảng, tên cột, giá trị cố định) do phòng CNTT bệnh viện đặt bằng biến môi trường của Application Pool, không nằm trong mã
/// nguồn. Để trống cả sáu mục thì chức năng tắt; đặt một phần thì máy chủ không khởi động và ghi rõ còn thiếu gì.
/// </summary>
public sealed class EmrSendOptions
{
    public const string SectionName = "EmrSend";

    /// <summary>Các tham số đặt tên câu ghi bản đính kèm nhận được (mọi giá trị đều là chuỗi).</summary>
    public static readonly IReadOnlyList<string> InsertParameters =
    [
        "@AttachmentId", "@DocumentTypeId", "@DocumentTypeCode", "@DocumentTypeName", "@FolderId", "@FolderGroupName", "@PatientId",
        "@EncounterId", "@EncounterNo", "@PatientCode", "@FileName", "@FileTitle", "@FileType", "@FilePath", "@EmployeeId", "@ParentKey",
        "@FormNo", "@TemplateName",
    ];

    /// <summary>
    /// Chuỗi kết nối CSDL HIS, chỉ đặt bằng biến môi trường <c>EmrSend__ConnectionString</c>. Dùng tài khoản SQL riêng: <c>SELECT</c> trên
    /// các bảng tra lượt tiếp nhận và bảng đính kèm EMR, <c>INSERT</c> trên bảng đính kèm EMR; không <c>UPDATE</c>, <c>DELETE</c>.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Câu SELECT tra lượt tiếp nhận ngoại trú theo <c>@EncounterNo</c> (số tiếp nhận) và <c>@PatientCode</c> (mã y tế). Tên cột kết quả:
    /// <c>PatientId</c> (ID người bệnh trên HIS), <c>EncounterId</c> (ID tiếp nhận).
    /// </summary>
    public string? RecordQuery { get; set; }

    /// <summary>Câu SELECT tìm bản đính kèm theo <c>@AttachmentId</c> (mã phần mềm sinh cho mỗi lần gửi): có dòng là HIS đã có bản đính kèm.</summary>
    public string? AttachedQuery { get; set; }

    /// <summary>
    /// Câu INSERT ghi một bản đính kèm, dùng các tham số trong <see cref="InsertParameters"/> (bắt buộc <c>@AttachmentId</c>,
    /// <c>@EncounterId</c>, <c>@FilePath</c>). Giá trị cố định của HIS (mã bệnh viện, mô tả, thao tác, các cờ…) viết thẳng trong câu.
    /// </summary>
    public string? InsertCommand { get; set; }

    /// <summary>Địa chỉ API xác thực tài khoản HIS của nhân viên (POST JSON <c>username</c>, <c>password</c>).</summary>
    public string? LoginUrl { get; set; }

    /// <summary>Địa chỉ dịch vụ lưu tệp của HIS (POST multipart/form-data, trường <c>file</c>; trả về đường dẫn tệp dạng văn bản).</summary>
    public string? UploadUrl { get; set; }

    /// <summary>
    /// Cho phép địa chỉ HTTP (không mã hóa) cho <see cref="LoginUrl"/>, <see cref="UploadUrl"/> khi dịch vụ HIS trong mạng nội bộ chưa có
    /// HTTPS. Mật khẩu HIS của nhân viên và PDF đi trên đường truyền không mã hóa: chỉ bật khi đường mạng giữa hai máy chủ là mạng nội bộ
    /// tin cậy. Mặc định chỉ nhận HTTPS (HTTP chỉ khi cùng máy).
    /// </summary>
    public bool AllowInsecureHttp { get; set; }

    /// <summary>Thời gian chờ mỗi lần gọi dịch vụ HIS hoặc chạy câu SQL (giây).</summary>
    public int TimeoutSeconds { get; set; } = 30;

    private string?[] Required => [ConnectionString, RecordQuery, AttachedQuery, InsertCommand, LoginUrl, UploadUrl];

    /// <summary>Đã đặt ít nhất một mục: phải đặt đủ và đúng quy tắc.</summary>
    public bool IsConfigured => Required.Any(v => !string.IsNullOrWhiteSpace(v));

    public bool IsComplete => Required.All(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>Một câu SELECT (hoặc WITH … SELECT) dùng @EncounterNo và @PatientCode.</summary>
    public bool HasValidRecordQuery =>
        IsSingle(RecordQuery, out var query, "SELECT", "WITH") && Uses(query, "@EncounterNo", "@PatientCode");

    /// <summary>Một câu SELECT (hoặc WITH … SELECT) dùng @AttachmentId.</summary>
    public bool HasValidAttachedQuery => IsSingle(AttachedQuery, out var query, "SELECT", "WITH") && Uses(query, "@AttachmentId");

    /// <summary>Một câu INSERT dùng @AttachmentId, @EncounterId, @FilePath.</summary>
    public bool HasValidInsertCommand =>
        IsSingle(InsertCommand, out var query, "INSERT") && Uses(query, "@AttachmentId", "@EncounterId", "@FilePath");

    public bool HasValidUrls => IsValidUrl(LoginUrl) && IsValidUrl(UploadUrl);

    /// <summary>Chuỗi kết nối đúng cú pháp (sai thì báo lúc khởi động thay vì lúc gửi).</summary>
    public bool HasValidConnectionString
    {
        get
        {
            try
            {
                return !string.IsNullOrWhiteSpace(new SqlConnectionStringBuilder(ConnectionString).DataSource);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or KeyNotFoundException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    public bool HasValidTimeout => TimeoutSeconds is >= 5 and <= 120;

    /// <summary>HTTPS; HTTP chỉ khi cùng máy hoặc bật <see cref="AllowInsecureHttp"/>. Không chứa tài khoản trong địa chỉ.</summary>
    public bool IsValidUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && (AllowInsecureHttp || uri.IsLoopback)))
        && string.IsNullOrEmpty(uri.UserInfo);

    /// <summary>
    /// Chỉ một câu, mở đầu bằng từ khóa cho phép, không có dấu chấm phẩy giữa câu. Đây là lớp kiểm tra cấu hình (chống dán nhầm); quyền
    /// hẹp của tài khoản SQL mới là lớp bảo vệ chính.
    /// </summary>
    private static bool IsSingle(string? value, out string query, params string[] keywords)
    {
        query = value?.Trim().TrimEnd(';').Trim() ?? string.Empty;
        var text = query;
        return text.Length > 0 && !text.Contains(';', StringComparison.Ordinal)
            && keywords.Any(k => text.StartsWith(k, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Uses(string query, params string[] parameters) =>
        parameters.All(p => query.Contains(p, StringComparison.OrdinalIgnoreCase));
}
