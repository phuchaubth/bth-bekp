using System.Globalization;
using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Exports;
using Consent.Domain.Authorization;
using Consent.Shared;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Consent.Api.Controllers;

/// <summary>
/// Xuất dữ liệu (màn hình 13): file Excel/CSV theo bộ lọc, lịch sử xuất; xuất PDF phiếu đã ký ra thư mục theo quy tắc đặt tên
/// (quyết định 113).
/// </summary>
[ApiController]
[Route("api/v1/exports")]
[Produces("application/json")]
public sealed class ExportsController(
    ConsentFormExportService exports, PdfExportService pdfExports, AssessmentPdfExportService assessmentPdfExports) : ControllerBase
{
    /// <summary>Danh mục cột có thể chọn khi xuất phiếu (cột nhạy cảm bị che, trừ khi xuất đầy đủ).</summary>
    [HttpGet("consent-forms/columns")]
    [HasPermission(Permissions.ExportsRun)]
    public IReadOnlyList<ExportColumnDto> Columns() => ConsentFormExportService.Columns();

    /// <summary>
    /// Xuất phiếu ra file. Trả file ngay (không lưu trên máy chủ); mỗi lần xuất được ghi lịch sử và nhật ký.
    /// Không có phiếu nào khớp bộ lọc hoặc quá giới hạn số phiếu: <c>422</c>.
    /// </summary>
    [HttpPost("consent-forms")]
    [HasPermission(Permissions.ExportsRun)]
    [EnableRateLimiting(RateLimitPolicies.Export)]
    public async Task<IActionResult> ExportConsentForms(ConsentFormExportRequest request, CancellationToken cancellationToken)
    {
        var result = await exports.ExportAsync(request, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file =>
        {
            // File có dữ liệu cá nhân: không để trình duyệt hay proxy lưu đệm.
            Response.Headers.CacheControl = "no-store";
            Response.Headers["X-Export-Job-Id"] = file.JobId.ToString();
            Response.Headers["X-Export-Row-Count"] = file.RowCount.ToString(CultureInfo.InvariantCulture);
            return File(file.Content, file.ContentType, file.FileName);
        });
    }

    /// <summary>
    /// Phiếu hoàn tất trong khoảng ngày (tối đa 31 ngày, 500 phiếu) kèm tên file PDF theo quy tắc đặt tên, hoặc lý do không xuất được
    /// (ví dụ chưa gắn lượt tiếp nhận). Chỉ phiếu trong phạm vi khoa của người dùng.
    /// </summary>
    [HttpGet("pdf")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> ListPdf([FromQuery] PdfExportQuery query, CancellationToken cancellationToken)
    {
        var result = await pdfExports.ListAsync(query, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, list =>
        {
            Response.Headers.CacheControl = "no-store";
            return Ok(list);
        });
    }

    /// <summary>Quy tắc đặt tên file PDF đang dùng, các trường dùng được và tên file mẫu.</summary>
    [HttpGet("pdf/rule")]
    [HasPermission(Permissions.ExportsRun)]
    public Task<PdfFileNameRuleDto> GetPdfRule(CancellationToken cancellationToken) => pdfExports.GetRuleAsync(cancellationToken);

    /// <summary>Sửa quy tắc đặt tên file PDF (quyền cấu hình hệ thống). Quy tắc không hợp lệ: <c>400</c> kèm lỗi của trường <c>rule</c>.</summary>
    [HttpPut("pdf/rule")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdatePdfRule(UpdatePdfFileNameRuleRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await pdfExports.UpdateRuleAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// PDF đã ký của một phiếu để ghi vào thư mục, tên file theo quy tắc (tiêu đề <c>Content-Disposition</c>). Mỗi lần tải được ghi
    /// nhật ký. Phiếu chưa hoàn tất hoặc thiếu giá trị để đặt tên: <c>422</c>; file không khớp mã băm: <c>409</c>.
    /// </summary>
    [HttpGet("pdf/{formId:guid}")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> GetPdf(Guid formId, CancellationToken cancellationToken)
    {
        var result = await pdfExports.GetFileAsync(formId, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file =>
        {
            Response.Headers.CacheControl = "no-store";
            return File(file.Content, "application/pdf", file.FileName);
        });
    }

    /// <summary>
    /// Ghi nhận phiếu đã xuất ra thư mục (quyết định 114): giao diện gọi sau khi đã ghi file vào thư mục người dùng chọn (hoặc thấy
    /// đúng file đó đã có), kèm nơi ghi tính từ thư mục đã chọn. Xuất lại thì cập nhật lần gần nhất. Thành công: <c>204</c>; phiếu
    /// ngoài phạm vi: <c>404</c>; phiếu chưa hoàn tất: <c>422</c>; thiếu nơi ghi: <c>400</c> kèm lỗi của trường <c>path</c>.
    /// </summary>
    [HttpPost("pdf/{formId:guid}/exported")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> MarkPdfExported(Guid formId, MarkPdfExportedRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await pdfExports.MarkExportedAsync(formId, request, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Lấy mã y tế từ HIS cho hồ sơ người bệnh chưa có mã của các phiếu đã gắn lượt tiếp nhận (quyết định 127): giao diện gửi tối
    /// đa 50 phiếu mỗi lần (các phiếu có <c>canFillPatientCode</c> trong danh sách). Trả số hồ sơ vừa điền mã và lý do của phiếu chưa
    /// lấy được. Thiếu hoặc quá 50 phiếu: <c>400</c>; chưa kết nối API thông tin người bệnh: <c>422</c>.
    /// </summary>
    [HttpPost("pdf/patient-codes")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> FillPdfPatientCodes(FillPdfPatientCodesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await pdfExports.FillPatientCodesAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Phiếu nhận định ban đầu ngoại trú đã hoàn tất để xuất PDF ra thư mục (quyết định 142), như <c>GET pdf</c> của phiếu đồng thuận
    /// (không lọc theo mẫu). Các API <c>assessment-pdf</c> cần thêm quyền xem phiếu nhận định: thiếu thì <c>403</c>.
    /// </summary>
    [HttpGet("assessment-pdf")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> ListAssessmentPdf([FromQuery] PdfExportQuery query, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await assessmentPdfExports.ListAsync(query, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>PDF của một phiếu nhận định đã hoàn tất, có watermark người xuất, tên file theo quy tắc; ghi nhật ký mỗi lần tải.</summary>
    [HttpGet("assessment-pdf/{id:guid}")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> GetAssessmentPdf(Guid id, CancellationToken cancellationToken)
    {
        var result = await assessmentPdfExports.GetFileAsync(id, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, "application/pdf", file.FileName));
    }

    /// <summary>Ghi nhận phiếu nhận định đã xuất ra thư mục.</summary>
    [HttpPost("assessment-pdf/{id:guid}/exported")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> MarkAssessmentPdfExported(Guid id, MarkPdfExportedRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessmentPdfExports.MarkExportedAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Lấy mã y tế từ HIS cho hồ sơ chưa có mã của các phiếu nhận định đã gắn lượt tiếp nhận (tối đa 50 phiếu).</summary>
    [HttpPost("assessment-pdf/patient-codes")]
    [HasPermission(Permissions.ExportsRun)]
    public async Task<IActionResult> FillAssessmentPatientCodes(FillPdfPatientCodesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessmentPdfExports.FillPatientCodesAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Lịch sử xuất của người dùng (người có quyền xem nhật ký thấy mọi lần xuất).</summary>
    [HttpGet]
    [HasPermission(Permissions.ExportsRun)]
    public Task<PagedResult<ExportJobDto>> History([FromQuery] ExportJobQuery query, CancellationToken cancellationToken) =>
        exports.HistoryAsync(query, cancellationToken);
}
