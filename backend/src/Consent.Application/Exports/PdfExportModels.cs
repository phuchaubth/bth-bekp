namespace Consent.Application.Exports;

/// <summary>
/// Bộ lọc danh sách xuất PDF (quyết định 113): phiếu hoàn tất từ ngày đến ngày (giờ Việt Nam, tính cả hai ngày; chưa chọn là hôm
/// nay), theo mẫu phiếu, theo khoa.
/// </summary>
public sealed record PdfExportQuery(DateOnly? From = null, DateOnly? To = null, Guid? TemplateId = null, Guid? DepartmentId = null);

/// <summary>Truy vấn đã chuẩn hóa: phiếu hoàn tất trong [<see cref="FromUtc"/>, <see cref="ToUtc"/>), trong phạm vi khoa của người dùng.</summary>
public sealed record PdfExportSearch(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    Guid? TemplateId,
    Guid? DepartmentId,
    bool ScopeAll,
    IReadOnlyList<Guid> ScopeDepartmentIds,
    Guid? ScopeUserId,
    int Limit);

/// <summary>Một phiếu đã hoàn tất như đọc từ CSDL. <see cref="SignedPdfSha256"/> null: phiếu chưa có PDF đã ký.</summary>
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
    string? SignedPdfSha256);

/// <param name="FileName">Tên file theo quy tắc (có đuôi <c>.pdf</c>); null khi không xuất được (xem <paramref name="Problem"/>).</param>
/// <param name="Sha256">Mã băm SHA-256 của PDF đã ký: giao diện so với file đã có trong thư mục để không xuất trùng một phiếu.</param>
/// <param name="Problem">Lý do không xuất được, ví dụ phiếu chưa gắn lượt tiếp nhận.</param>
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
    string? Problem);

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
