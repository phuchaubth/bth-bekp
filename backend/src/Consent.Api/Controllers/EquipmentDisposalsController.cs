using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Thanh lý thiết bị CNTT (quyết định 70, phần 70d): lập hồ sơ, ghi nhận tháo ổ lưu trữ (QĐ-03), lãnh đạo duyệt hoặc không duyệt, hủy,
/// ghi kết quả và ghi giảm; danh sách ổ lưu trữ thu hồi. Quyền chi tiết do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/equipment/disposals")]
[Produces("application/json")]
public sealed class EquipmentDisposalsController(DisposalService disposals) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] DisposalView view = DisposalView.Active,
        [FromQuery] Guid? assetId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await disposals.ListAsync(new DisposalListQuery(view, search, assetId, page, pageSize), cancellationToken).ConfigureAwait(false));

    /// <summary>Ổ lưu trữ đã tháo khi thanh lý; <paramref name="stored"/> chỉ lấy ổ còn lưu kho chưa hủy.</summary>
    [HttpGet("disks")]
    public async Task<IActionResult> Disks([FromQuery] bool stored = false, CancellationToken cancellationToken = default) =>
        this.ToActionResult(await disposals.ListDisksAsync(stored, cancellationToken).ConfigureAwait(false));

    [HttpPost]
    public async Task<IActionResult> Create(CreateDisposalRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghi nhận (hoặc sửa) việc tháo ổ lưu trữ của một tài sản trong hồ sơ.</summary>
    [HttpPost("{id:guid}/disks/{assetId:guid}")]
    public async Task<IActionResult> RecordDisk(Guid id, Guid assetId, RecordDiskRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.RecordDiskAsync(id, assetId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, ApproveDisposalRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.ApproveAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, DisposalReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.RejectAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, DisposalReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghi kết quả thực hiện và ghi giảm: tài sản Đã thanh lý.</summary>
    [HttpPost("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CompleteDisposalRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await disposals.CompleteAsync(id, request, cancellationToken).ConfigureAwait(false));
}
