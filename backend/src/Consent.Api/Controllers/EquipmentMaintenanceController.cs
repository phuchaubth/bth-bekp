using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c): kế hoạch (Phòng CNTT lập, sửa), phiếu bảo trì sinh theo kỳ (kỹ thuật viên
/// ghi kết quả từng mục, hoàn thành hoặc bỏ qua kỳ), số liệu tuân thủ. Phạm vi khoa và quyền chi tiết do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public sealed class EquipmentMaintenanceController(EquipmentMaintenanceService maintenance) : ControllerBase
{
    [HttpGet("maintenance-plans")]
    public async Task<IActionResult> Plans(CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.ListPlansAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("maintenance-plans")]
    public async Task<IActionResult> CreatePlan(SaveMaintenancePlanRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.CreatePlanAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("maintenance-plans/{id:guid}")]
    public async Task<IActionResult> UpdatePlan(Guid id, SaveMaintenancePlanRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.UpdatePlanAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phiếu theo nhóm (chưa làm, quá hạn, đã đóng, tất cả), khoa, kế hoạch, thiết bị; sinh phiếu đến kỳ trước khi tìm.</summary>
    [HttpGet("maintenance")]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] MaintenanceView view = MaintenanceView.Open,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] Guid? planId = null,
        [FromQuery] Guid? assetId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await maintenance.ListAsync(
            new MaintenanceListQuery(search, view, departmentId, planId, assetId, page, pageSize), cancellationToken).ConfigureAwait(false));

    [HttpGet("maintenance/summary")]
    public async Task<IActionResult> Summary([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.SummaryAsync(from, to, cancellationToken).ConfigureAwait(false));

    [HttpGet("maintenance/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.GetAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("maintenance/{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CompleteMaintenanceRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.CompleteAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("maintenance/{id:guid}/skip")]
    public async Task<IActionResult> Skip(Guid id, SkipMaintenanceRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await maintenance.SkipAsync(id, request, cancellationToken).ConfigureAwait(false));
}
