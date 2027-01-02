using Consent.Domain.Emr;

namespace Consent.Application.Exports;

/// <summary>
/// Bộ lọc danh sách xuất PDF (quyết định 113): phiếu hoàn tất từ ngày đến ngày (giờ Việt Nam, tính cả hai ngày; chưa chọn là hôm
/// nay), theo mẫu phiếu, theo khoa; theo đã xuất ra thư mục hay chưa (quyết định 114: <c>false</c> chỉ phiếu chưa xuất,
/// <c>true</c> chỉ phiếu đã xuất, không chọn là cả hai).
/// </summary>
public sealed record PdfExportQuery(
    DateOnly? From = null, DateOnly? To = null, Guid? TemplateId = null, Guid? DepartmentId = null, bool? Exported = null);

/// <summary>Truy vấn đã chuẩn hóa: phiếu hoàn tất trong [<see cref="FromUtc"/>, <see cref="ToUtc"/>), trong phạm vi khoa của người dùng.</summary>
/// <param name="NotOnHis">Chỉ phiếu mà bản đang ký chưa có trên HIS này (quyết định 206); <c>null</c> là không lọc.</param>
public sealed record PdfExportSearch(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    Guid? TemplateId,
    Guid? DepartmentId,
    bool? Exported,
    bool ScopeAll,
    IReadOnlyList<Guid> ScopeDepartmentIds,
    Guid? ScopeUserId,
    int Limit,
    EmrTarget? NotOnHis = null);

/// <summary>
/// Một phiếu đã hoàn tất như đọc từ CSDL. <see cref="SignedPdfSha256"/> null: phiếu chưa có PDF đã ký.
/// <see cref="LastExportedAtUtc"/> null: phiếu chưa xuất ra thư mục lần nào (quyết định 114).
/// </summary>
public sealed record PdfExportRecord(
    Guid FormId,
    string FormNo,
    string PatientName,
    string? PatientCode,
    string TemplateCode,
    string TemplateName,
    string DepartmentCode,
    string DepartmentName,
    DateTimeOffset CompletedAtUtc,
    string? EncounterNo,
    string? SignedPdfSha256,
    DateTimeOffset? LastExportedAtUtc = null,
    int ExportCount = 0,
    string? LastExportedPath = null,
    string? LastExportedByName = null);

/// <param name="FileName">Tên file theo quy tắc (có đuôi <c>.pdf</c>); null khi không xuất được (xem <paramref name="Problem"/>).</param>
/// <param name="Sha256">Mã băm SHA-256 của PDF đã ký: giao diện so với file đã có trong thư mục để không xuất trùng một phiếu.</param>
/// <param name="Problem">Lý do không xuất được, ví dụ phiếu chưa gắn lượt tiếp nhận.</param>
/// <param name="Folder">
/// Thư mục con (trong thư mục người dùng chọn) chứa file khi xuất (quyết định 114): mã mẫu phiếu, các phiếu cùng mẫu chung một thư
/// mục.
/// </param>
/// <param name="LastExportedAtUtc">Lần xuất ra thư mục gần nhất; null: phiếu chưa xuất lần nào.</param>
/// <param name="ExportCount">Số lần đã xuất ra thư mục.</param>
/// <param name="LastExportedPath">Nơi ghi file lần gần nhất, tính từ thư mục đã chọn (tên thư mục\mã mẫu\tên file).</param>
/// <param name="LastExportedByName">Người xuất lần gần nhất.</param>
/// <param name="CanFillPatientCode">
/// Phiếu đã gắn lượt tiếp nhận nhưng hồ sơ người bệnh chưa có mã y tế mà quy tắc đặt tên cần, và đã kết nối API thông tin người
/// bệnh: giao diện tự gọi lấy mã từ HIS (quyết định 127) rồi tải lại danh sách.
/// </param>
/// <param name="ExportOutdated">
/// Phiếu được mở lại và ký lại sau lần xuất gần nhất (phiếu nhận định ngoại trú, quyết định 142): file đã xuất là bản cũ, cần xuất lại.
/// </param>
/// <param name="SentToHisAtUtc">Bản đang ký đã được phần mềm đẩy lên HIS lúc này (quyết định 206); null: chưa đẩy.</param>
public sealed record PdfExportItemDto(
    Guid FormId,
    string FormNo,
    string PatientName,
    string? PatientCode,
    string TemplateCode,
    string TemplateName,
    string DepartmentName,
    DateTimeOffset CompletedAtUtc,
    string? EncounterNo,
    string? FileName,
    string? Sha256,
    string? Problem,
    string Folder,
    DateTimeOffset? LastExportedAtUtc,
    int ExportCount,
    string? LastExportedPath,
    string? LastExportedByName,
    bool CanFillPatientCode = false,
    bool ExportOutdated = false,
    DateTimeOffset? SentToHisAtUtc = null);

/// <param name="Rule">Quy tắc đặt tên đang dùng.</param>
/// <param name="Truncated">Có nhiều hơn <paramref name="MaxItems"/> phiếu: chỉ trả các phiếu hoàn tất sớm nhất, thu hẹp khoảng ngày.</param>
public sealed record PdfExportListDto(
    string Rule,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<PdfExportItemDto> Items,
    bool Truncated,
    int MaxItems);

/// <param name="Rule">Quy tắc đang dùng.</param>
/// <param name="IsDefault">Đang dùng quy tắc mặc định.</param>
/// <param name="Example">Tên file mẫu của quy tắc đang dùng.</param>
/// <param name="UpdatedAtUtc">Lần sửa quy tắc gần nhất (null: chưa sửa lần nào).</param>
public sealed record PdfFileNameRuleDto(
    string Rule,
    bool IsDefault,
    string DefaultRule,
    string Example,
    IReadOnlyList<PdfFileNamePlaceholderDto> Placeholders,
    int MaxLength,
    DateTimeOffset? UpdatedAtUtc);

public sealed record UpdatePdfFileNameRuleRequest(string? Rule);

/// <param name="Path">
/// Nơi trình duyệt đã ghi file (hoặc thấy đúng file đó đã có), tính từ thư mục người dùng chọn: tên thư mục\mã mẫu\tên file.
/// </param>
public sealed record MarkPdfExportedRequest(string? Path);

/// <summary>
/// Lấy mã y tế từ HIS cho hồ sơ người bệnh chưa có mã của các phiếu đã gắn lượt tiếp nhận (quyết định 127): giao diện gửi các phiếu
/// có <see cref="PdfExportItemDto.CanFillPatientCode"/> theo lô.
/// </summary>
public sealed record FillPdfPatientCodesRequest(IReadOnlyList<Guid>? FormIds);

/// <param name="Updated">Số hồ sơ người bệnh vừa được điền mã y tế.</param>
/// <param name="Problems">Phiếu chưa lấy được mã, kèm lý do (hiện thay lý do không xuất được trong danh sách).</param>
/// <param name="HisUnavailable">HIS không phản hồi: dừng tra, các phiếu còn lại báo không lấy được; giao diện không gửi lô sau.</param>
public sealed record PdfPatientCodeFillDto(int Updated, IReadOnlyList<PdfPatientCodeProblemDto> Problems, bool HisUnavailable);

public sealed record PdfPatientCodeProblemDto(Guid FormId, string Problem);

/// <summary>
/// Phiếu hoàn tất đã gắn lượt tiếp nhận, hồ sơ người bệnh chưa có mã y tế (đọc từ CSDL, trong phạm vi người dùng), để lấy mã y tế
/// từ HIS cho người bệnh của phiếu (quyết định 127).
/// </summary>
public sealed record PdfPatientCodeCandidate(Guid FormId, Guid PatientId);
