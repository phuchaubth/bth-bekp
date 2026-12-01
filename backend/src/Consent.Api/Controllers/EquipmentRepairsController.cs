using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Consent.Domain.Authorization;
using Consent.Domain.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT (quyết định 70, phần 70b): báo hỏng, tiếp nhận, giao, xử lý, tạm dừng, hoàn thành, nghiệm thu, trả
/// lại, hủy; dashboard; lịch tính hạn (ngày nghỉ, khoa trọng yếu). Quyền chi tiết (khoa của thiết bị, người báo, kỹ thuật viên, QĐ-01)
/// do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public sealed class EquipmentRepairsController(RepairService repairs) : ControllerBase
{
    /// <summary>
    /// Phiếu theo nhóm (còn việc, quá hạn, chờ nghiệm thu, đã đóng, tất cả), khoa, thiết bị, mức ưu tiên, nhóm thiết bị CNTT hoặc y
    /// tế; <c>mine</c>: phiếu của tôi.
    /// </summary>
    [HttpGet("repairs")]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] RepairView view = RepairView.Open,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] bool mine = false,
        [FromQuery] Guid? assetId = null,
        [FromQuery] RepairPriority? priority = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] EquipmentGroup? group = null,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await repairs.ListAsync(
            new RepairListQuery(search, view, departmentId, mine, assetId, priority, page, pageSize, group), cancellationToken).ConfigureAwait(false));

    [HttpGet("repairs/summary")]
    public async Task<IActionResult> Summary([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.SummaryAsync(from, to, cancellationToken).ConfigureAwait(false));

    [HttpGet("repairs/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Báo hỏng một thiết bị của khoa mình (thiết bị chuyển Đang sửa chữa, hạn xử lý theo mức ưu tiên).</summary>
    [HttpPost("repairs")]
    public async Task<IActionResult> Report(ReportRepairRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.ReportAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/receive")]
    public async Task<IActionResult> Receive(Guid id, ReceiveRepairRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.ReceiveAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/start")]
    public async Task<IActionResult> Start(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.StartAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/pause")]
    public async Task<IActionResult> Pause(Guid id, PauseRepairRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.PauseAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CompleteRepairRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.CompleteAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/accept")]
    public async Task<IActionResult> Accept(Guid id, AcceptRepairRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.AcceptAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/return")]
    public async Task<IActionResult> Return(Guid id, RepairReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.ReturnAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("repairs/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, RepairReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Kỹ thuật viên giao phiếu được.</summary>
    [HttpGet("technicians")]
    public async Task<IActionResult> Technicians(CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.TechniciansAsync(cancellationToken).ConfigureAwait(false));

    [HttpGet("holidays")]
    public async Task<IActionResult> Holidays(CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.HolidaysAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("holidays")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> AddHolidays(AddHolidaysRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.AddHolidaysAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("holidays/{date}")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> RemoveHoliday(DateOnly date, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.RemoveHolidayAsync(date, cancellationToken).ConfigureAwait(false));

    [HttpGet("critical-departments")]
    public async Task<IActionResult> CriticalDepartments(CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.CriticalDepartmentsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("critical-departments")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> SetCriticalDepartments(CriticalDepartmentsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await repairs.SetCriticalDepartmentsAsync(request, cancellationToken).ConfigureAwait(false));
}
