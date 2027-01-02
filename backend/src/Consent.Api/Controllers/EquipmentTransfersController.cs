using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Điều chuyển thiết bị CNTT (quyết định 70, phần 70d): lập phiếu, duyệt hoặc từ chối theo cấp (trưởng khoa đi → Phòng CNTT → lãnh
/// đạo khi tổng nguyên giá từ ngưỡng), hủy, bàn giao. Quyền chi tiết do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/equipment/transfers")]
[Produces("application/json")]
public sealed class EquipmentTransfersController(TransferService transfers) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] TransferView view = TransferView.Active,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] Guid? assetId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await transfers
            .ListAsync(new TransferListQuery(view, search, departmentId, assetId, page, pageSize), cancellationToken)
            .ConfigureAwait(false));

    /// <summary>Số phiếu chờ người xem duyệt, chờ bàn giao, còn hiệu lực.</summary>
    [HttpGet("counts")]
    public async Task<IActionResult> Counts(CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.CountsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost]
    public async Task<IActionResult> Create(CreateTransferRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.GetAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, ApproveTransferRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.ApproveAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, TransferReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.RejectAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, TransferReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Bàn giao phiếu đã duyệt đủ: tài sản chuyển sang nơi đến.</summary>
    [HttpPost("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CompleteTransferRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await transfers.CompleteAsync(id, request, cancellationToken).ConfigureAwait(false));
}
