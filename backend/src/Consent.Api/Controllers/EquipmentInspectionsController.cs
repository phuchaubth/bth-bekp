using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Consent.Domain.Authorization;
using Consent.Domain.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Kiểm định, hiệu chuẩn, kiểm xạ thiết bị (quyết định 74): danh sách nhắc (hết hạn, đến hạn, gần hạn, không đạt), thiết bị chưa lập
/// lịch cần theo dõi (quyết định 82), số liệu nhắc, lịch của một thiết bị, lập và sửa lịch (phòng quản lý thiết bị), ghi kết quả
/// (phòng quản lý, kỹ thuật viên). Phạm vi khoa do nghiệp vụ kiểm tra như hồ sơ tài sản.
/// </summary>
[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public sealed class EquipmentInspectionsController(InspectionService inspections) : ControllerBase
{
    /// <summary>Lịch kiểm định theo nhóm (cần xử lý, đang theo dõi, tạm ngưng, tất cả), khoa, nhóm thiết bị, loại kiểm định.</summary>
    [HttpGet("inspections")]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] InspectionView view = InspectionView.Attention,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] bool warehouse = false,
        [FromQuery] EquipmentGroup? group = null,
        [FromQuery] InspectionKind? kind = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await inspections.ListAsync(
            new InspectionListQuery(search, view, departmentId, warehouse, group, kind, page, pageSize), cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Thiết bị chưa lập lịch mà loại thiết bị đã ghi cần theo dõi (quyết định 82): mỗi dòng một thiết bị và một loại lịch còn thiếu.
    /// </summary>
    [HttpGet("inspections/missing")]
    public async Task<IActionResult> Missing(
        [FromQuery] string? search,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] bool warehouse = false,
        [FromQuery] EquipmentGroup? group = null,
        [FromQuery] InspectionKind? kind = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await inspections.MissingAsync(
            new MissingInspectionQuery(search, departmentId, warehouse, group, kind, page, pageSize), cancellationToken).ConfigureAwait(false));

    /// <summary>Số lịch hết hạn, đến hạn, gần hạn, không đạt, còn thiếu trong phạm vi người xem (nhắc ở trang Tổng quan).</summary>
    [HttpGet("inspections/summary")]
    public async Task<IActionResult> Summary([FromQuery] EquipmentGroup? group, CancellationToken cancellationToken) =>
        this.ToActionResult(await inspections.SummaryAsync(group, cancellationToken).ConfigureAwait(false));

    /// <summary>Lịch và các lần kiểm định của một thiết bị.</summary>
    [HttpGet("assets/{assetId:guid}/inspections")]
    public async Task<IActionResult> ForAsset(Guid assetId, CancellationToken cancellationToken) =>
        this.ToActionResult(await inspections.ForAssetAsync(assetId, cancellationToken).ConfigureAwait(false));

    /// <summary>Thêm lịch cùng loại, chu kỳ, hạn cho một hoặc nhiều thiết bị.</summary>
    [HttpPost("inspections")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> Create(CreateInspectionSchedulesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await inspections.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("inspections/{id:guid}")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> Update(Guid id, UpdateInspectionScheduleRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await inspections.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xóa lịch lập nhầm (chưa có kết quả).</summary>
    [HttpDelete("inspections/{id:guid}")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await inspections.DeleteAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghi kết quả một lần kiểm định (phòng quản lý thiết bị, kỹ thuật viên).</summary>
    [HttpPost("inspections/{id:guid}/results")]
    public async Task<IActionResult> Record(Guid id, RecordInspectionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await inspections.RecordAsync(id, request, cancellationToken).ConfigureAwait(false));
}
