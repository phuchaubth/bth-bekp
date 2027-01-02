using Consent.Domain.Emr;
using Microsoft.Data.SqlClient;

namespace Consent.Infrastructure.Emr;

/// <summary>
/// Đẩy PDF phiếu đã ký vào bệnh án điện tử của HIS (mục <c>EmrSend</c>, quyết định 196). Mọi giá trị riêng của HIS (địa chỉ
/// dịch vụ, tên bảng, tên cột, giá trị cố định) do phòng CNTT bệnh viện đặt bằng biến môi trường của Application Pool, không nằm trong mã
/// nguồn. Chưa đặt <see cref="Target"/> thì chức năng tắt (biến khác còn sót của bản cũ không ảnh hưởng gì); đặt
/// <see cref="EmrTarget.Simulated"/> thì chỉ cần <see cref="Target"/>; HIS thử nghiệm hay HIS thật phải đặt đủ, thiếu thì máy chủ không khởi
/// động và ghi rõ còn thiếu gì.
/// </summary>
public sealed class EmrSendOptions
{
    public const string SectionName = "EmrSend";

    /// <summary>
    /// Các tham số đặt tên hai câu ghi bản đính kèm nhận được (mọi giá trị đều là chuỗi). <c>@InpatientId</c> là ID bệnh án nội trú, là "0" khi
    /// ghi vào hồ sơ ngoại trú.
    /// </summary>
    public static readonly IReadOnlyList<string> InsertParameters =
    [
        "@AttachmentId", "@DocumentTypeId", "@DocumentTypeCode", "@DocumentTypeName", "@FolderId", "@FolderGroupName", "@PatientId",
        "@EncounterId", "@EncounterNo", "@PatientCode", "@FileName", "@FileTitle", "@FileType", "@FilePath", "@EmployeeId", "@ParentKey",
        "@FormNo", "@TemplateName", "@InpatientId",
    ];

    /// <summary>HIS nối tới: <c>Simulated</c>, <c>Test</c> (chỉ ở môi trường kiểm thử) hoặc <c>Production</c> (chỉ ở môi trường chạy thật).</summary>
    public EmrTarget? Target { get; set; }

    /// <summary>
    /// Chuỗi kết nối CSDL HIS, chỉ đặt bằng biến môi trường <c>EmrSend__ConnectionString</c>. Dùng tài khoản SQL riêng: <c>SELECT</c> trên
    /// các bảng tra lượt tiếp nhận và bảng đính kèm EMR, <c>INSERT</c> trên bảng đính kèm EMR; không <c>UPDATE</c>, <c>DELETE</c>.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Câu SELECT danh mục loại tài liệu bệnh án. Tên cột kết quả: <c>Id</c>, <c>Code</c>, <c>Name</c>. Trả các thư mục gốc của cây bệnh án thì
    /// nhóm hồ sơ lọc theo loại đã chọn (quyết định 208); khi đó <see cref="RecordQuery"/>, <see cref="InsertCommand"/> tự lấy loại thật của HIS.
    /// </summary>
    public string? DocumentTypeQuery { get; set; }

    /// <summary>
    /// Câu SELECT cây bệnh án ngoại trú. Tên cột kết quả: <c>Id</c>, <c>Name</c>, <c>GroupName</c>, nên có thêm <c>ParentId</c> (ID thư mục cha)
    /// để hiện thành cây; các thư mục cùng cha hiện theo thứ tự câu SELECT trả về. Câu trả cả thư mục cha thì thư mục đó thành nhóm hồ sơ:
    /// người dùng chọn nhóm rồi mới chọn vị trí trong nhóm (quyết định 207).
    /// </summary>
    public string? FolderQuery { get; set; }

    /// <summary>
    /// Câu SELECT tra lượt tiếp nhận ngoại trú theo <c>@EncounterNo</c> (số tiếp nhận) và <c>@PatientCode</c> (mã y tế). Tên cột kết quả:
    /// <c>PatientId</c> (ID người bệnh trên HIS), <c>EncounterId</c> (ID tiếp nhận). Nên có thêm cột <c>ExistingDocuments</c>: số bản đính kèm
    /// đang có ở lượt đó theo <c>@DocumentTypeId</c> (loại tài liệu) và <c>@FolderId</c> (vị trí), để phần mềm hỏi lại trước khi đính kèm thêm.
    /// </summary>
    public string? RecordQuery { get; set; }

    /// <summary>
    /// Câu SELECT tìm bản đính kèm theo <c>@AttachmentId</c> (mã phần mềm sinh cho mỗi lần gửi): có dòng là HIS đã có bản đính kèm. Nên lọc thêm
    /// theo <c>@EncounterNo</c> (số tiếp nhận lúc ghi) khi bảng đính kèm không có chỉ mục theo cột ghi <c>@AttachmentId</c>.
    /// </summary>
    public string? AttachedQuery { get; set; }

    /// <summary>
    /// Câu INSERT ghi một bản đính kèm, dùng các tham số trong <see cref="InsertParameters"/> (bắt buộc <c>@AttachmentId</c>,
    /// <c>@EncounterId</c>, <c>@FilePath</c>). Giá trị cố định của HIS (mã bệnh viện, mô tả, thao tác, các cờ…) viết thẳng trong câu.
    /// </summary>
    public string? InsertCommand { get; set; }

    /// <summary>
    /// Bệnh án nội trú (quyết định 205) dùng ba câu riêng, đủ cả ba mới gửi được giấy vào đó: thiếu hay sai thì phiếu ngoại trú vẫn gửi như cũ.
    /// Câu này SELECT cây bệnh án nội trú, tên cột kết quả như <see cref="FolderQuery"/>.
    /// </summary>
    public string? InpatientFolderQuery { get; set; }

    /// <summary>
    /// Câu SELECT tra bệnh án nội trú của lượt tiếp nhận: tham số và tên cột như <see cref="RecordQuery"/>, thêm hai cột <c>InpatientId</c> (ID
    /// bệnh án), <c>InpatientNo</c> (số bệnh án), để trống hoặc 0 khi lượt chưa có bệnh án. <c>EncounterId</c> là lượt mà bệnh án thuộc về.
    /// </summary>
    public string? InpatientRecordQuery { get; set; }

    /// <summary>Câu INSERT ghi bản đính kèm vào bệnh án nội trú: như <see cref="InsertCommand"/>, bắt buộc thêm <c>@InpatientId</c>.</summary>
    public string? InpatientInsertCommand { get; set; }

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

    /// <summary>
    /// Thời gian chờ mỗi lần gọi dịch vụ HIS hoặc chạy câu SQL (giây; các câu đọc danh mục dùng chung). Mặc định thấp hơn 30 giây ARR chờ, để
    /// người dùng thấy lý do thay vì lỗi 502.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 25;

    /// <summary>Các mục phải có khi nối HIS thử nghiệm hoặc HIS thật, kèm tên biến môi trường để báo mục còn thiếu.</summary>
    private (string Name, string? Value)[] Required =>
    [
        (nameof(ConnectionString), ConnectionString), (nameof(DocumentTypeQuery), DocumentTypeQuery), (nameof(FolderQuery), FolderQuery),
        (nameof(RecordQuery), RecordQuery), (nameof(AttachedQuery), AttachedQuery), (nameof(InsertCommand), InsertCommand),
        (nameof(LoginUrl), LoginUrl), (nameof(UploadUrl), UploadUrl),
    ];

    /// <summary>Tên các biến môi trường còn thiếu.</summary>
    public IReadOnlyList<string> Missing => [.. Required.Where(r => string.IsNullOrWhiteSpace(r.Value)).Select(r => $"{SectionName}__{r.Name}")];

    /// <summary>
    /// Tên các biến môi trường của bệnh án nội trú chưa đặt hoặc đặt chưa đúng quy tắc; trống khi ghi được vào bệnh án nội trú. Không chặn máy
    /// chủ khởi động.
    /// </summary>
    public IReadOnlyList<string> InpatientMissing =>
    [
        .. new[]
        {
            (Name: nameof(InpatientFolderQuery), Valid: IsSingle(InpatientFolderQuery, out _, "SELECT", "WITH")),
            (Name: nameof(InpatientRecordQuery), Valid: IsRecordQuery(InpatientRecordQuery)),
            (Name: nameof(InpatientInsertCommand), Valid: IsInsertCommand(InpatientInsertCommand, "@InpatientId")),
        }.Where(r => !r.Valid).Select(r => $"{SectionName}__{r.Name}"),
    ];

    /// <summary>Nối tới HIS có thật (thử nghiệm hoặc đang chạy): phải đủ mục và đúng quy tắc.</summary>
    public bool IsReal => Target is EmrTarget.Test or EmrTarget.Production;

    /// <summary>
    /// HIS thử nghiệm và HIS giả lập chỉ dùng ở môi trường kiểm thử, HIS thật chỉ dùng ở môi trường chạy thật: máy chủ kiểm thử không bao giờ
    /// ghi vào bệnh án thật. Môi trường kiểm thử là máy chủ có đặt nhãn môi trường.
    /// </summary>
    public bool FitsEnvironment(string? environmentLabel) =>
        Target is null || (Target == EmrTarget.Production) == string.IsNullOrWhiteSpace(environmentLabel);

    /// <summary>Hai câu SELECT danh mục.</summary>
    public bool HasValidCatalogQueries => IsSingle(DocumentTypeQuery, out _, "SELECT", "WITH") && IsSingle(FolderQuery, out _, "SELECT", "WITH");

    /// <summary>Một câu SELECT (hoặc WITH … SELECT) dùng @EncounterNo và @PatientCode.</summary>
    public bool HasValidRecordQuery => IsRecordQuery(RecordQuery);

    /// <summary>Một câu SELECT (hoặc WITH … SELECT) dùng @AttachmentId.</summary>
    public bool HasValidAttachedQuery => IsSingle(AttachedQuery, out var query, "SELECT", "WITH") && Uses(query, "@AttachmentId");

    /// <summary>Một câu INSERT dùng @AttachmentId, @EncounterId, @FilePath.</summary>
    public bool HasValidInsertCommand => IsInsertCommand(InsertCommand);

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

    private static bool IsRecordQuery(string? value) =>
        IsSingle(value, out var query, "SELECT", "WITH") && Uses(query, "@EncounterNo", "@PatientCode");

    private static bool IsInsertCommand(string? value, params string[] more) =>
        IsSingle(value, out var query, "INSERT") && Uses(query, ["@AttachmentId", "@EncounterId", "@FilePath", .. more]);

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
