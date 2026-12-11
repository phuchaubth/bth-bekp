using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.ConsentTemplates;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>Nơi lưu PDF phiếu đồng thuận trong hồ sơ bệnh án điện tử (EMR) của HIS (quyết định 101).</summary>
[ApiController]
[Route("api/v1/emr")]
[Produces("application/json")]
public sealed class EmrController(EmrMappingService emr) : ControllerBase
{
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
