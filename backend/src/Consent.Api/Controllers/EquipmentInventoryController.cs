using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Kiểm kê thiết bị CNTT bằng tem QR (quyết định 70, phần 70c): lập đợt (chốt danh sách sổ sách), quét tem ghi nhận, ghi tài sản thừa
/// chưa có hồ sơ, khóa sổ. Quyền chi tiết do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/equipment/inventories")]
[Produces("application/json")]
public sealed class EquipmentInventoryController(InventoryService inventories) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        this.ToActionResult(await inventories.ListAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost]
    public async Task<IActionResult> Open(OpenInventoryRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await inventories.OpenAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await inventories.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Quét tem hoặc gõ mã: ghi nơi thấy, tình trạng, cần in lại tem (quét lại thì cập nhật).</summary>
    [HttpPost("{id:guid}/scan")]
    public async Task<IActionResult> Scan(Guid id, ScanInventoryRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await inventories.ScanAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/unknown")]
    public async Task<IActionResult> Unknown(Guid id, UnknownInventoryRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await inventories.RecordUnknownAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/close")]
    public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await inventories.CloseAsync(id, cancellationToken).ConfigureAwait(false));
}
