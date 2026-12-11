using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.ConsentTemplates;
using Consent.Application.Emr;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Consent.Api.Controllers;

/// <summary>
/// Nơi lưu PDF phiếu đồng thuận trong hồ sơ bệnh án điện tử (EMR) của HIS (quyết định 101) và gửi PDF phiếu đã ký lên EMR
/// (quyết định 111).
/// </summary>
[ApiController]
[Route("api/v1/emr")]
[Produces("application/json")]
public sealed class EmrController(EmrMappingService emr, EmrSubmissionService submissions) : ControllerBase
{
    /// <summary>Phiếu hoàn tất trong khung giờ (mặc định từ đầu ngày hôm nay đến hiện tại) kèm trạng thái gửi EMR.</summary>
    [HttpGet("submissions")]
    [HasPermission(Permissions.ConsentsSign)]
    public async Task<IActionResult> Submissions([FromQuery] EmrQueueQuery query, CancellationToken cancellationToken) =>
        this.ToActionResult(await submissions.ListAsync(query, cancellationToken).ConfigureAwait(false));

    /// <summary>Gửi một lô phiếu (tối đa 10) lên EMR bằng tài khoản HIS của người gửi; mật khẩu HIS không lưu.</summary>
    [HttpPost("submissions")]
    [HasPermission(Permissions.ConsentsSign)]
    [EnableRateLimiting(RateLimitPolicies.EmrSend)]
    public async Task<IActionResult> Send(SendToEmrRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await submissions.SendAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Danh mục loại tài liệu và cây thư mục EMR, lấy trực tiếp từ HIS.</summary>
    [HttpGet("catalog")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> Catalog(CancellationToken cancellationToken) =>
        this.ToActionResult(await emr.GetCatalogAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Mọi mẫu phiếu kèm loại tài liệu và nút cây EMR đã chọn.</summary>
    [HttpGet("template-mappings")]
    [HasPermission(Permissions.TemplatesRead)]
    public Task<IReadOnlyList<TemplateEmrMappingDto>> Mappings(CancellationToken cancellationToken) =>
        emr.ListAsync(cancellationToken);

    [HttpPut("template-mappings/{templateId:guid}")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> Set(Guid templateId, SetTemplateEmrMappingRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await emr.SetAsync(templateId, request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("template-mappings/{templateId:guid}")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> Clear(Guid templateId, CancellationToken cancellationToken) =>
        this.ToActionResult(await emr.ClearAsync(templateId, cancellationToken).ConfigureAwait(false));
}
