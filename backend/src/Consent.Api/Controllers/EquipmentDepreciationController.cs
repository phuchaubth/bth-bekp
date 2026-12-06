using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Consent.Domain.Authorization;
using Consent.Domain.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91): bộ quy định theo năm áp dụng, danh mục loại tài sản, gắn loại
/// thiết bị; bảng tính hao mòn năm (tính, chốt, mở chốt); thông tin ghi sổ và thay đổi nguyên giá của từng tài sản; tài sản đã tính đủ
/// hao mòn, sắp hết thời gian sử dụng. Phòng TCKT thao tác; phòng quản lý thiết bị và lãnh đạo chỉ xem (nghiệp vụ kiểm tra).
/// </summary>
[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public sealed class EquipmentDepreciationController(DepreciationService depreciation) : ControllerBase
{
    [HttpGet("depreciation/regulations")]
    public async Task<IActionResult> Regulations(CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Một bộ quy định kèm danh mục loại tài sản và loại thiết bị đã gắn.</summary>
    [HttpGet("depreciation/regulations/{id:guid}")]
    public async Task<IActionResult> Regulation(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.GetRegulationAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Lập bộ quy định mới; <c>copyFromId</c> để chép danh mục và cách gắn loại thiết bị từ bộ cũ.</summary>
    [HttpPost("depreciation/regulations")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> CreateRegulation(SaveDepreciationRegulationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.CreateRegulationAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("depreciation/regulations/{id:guid}")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> UpdateRegulation(Guid id, SaveDepreciationRegulationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.UpdateRegulationAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("depreciation/regulations/{id:guid}")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> DeleteRegulation(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.DeleteRegulationAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("depreciation/regulations/{id:guid}/categories")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> AddCategory(Guid id, SaveDepreciationCategoryRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.SaveCategoryAsync(id, null, request, cancellationToken).ConfigureAwait(false));

    [HttpPut("depreciation/regulations/{id:guid}/categories/{categoryId:guid}")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> UpdateCategory(Guid id, Guid categoryId, SaveDepreciationCategoryRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.SaveCategoryAsync(id, categoryId, request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("depreciation/regulations/{id:guid}/categories/{categoryId:guid}")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> DeleteCategory(Guid id, Guid categoryId, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.DeleteCategoryAsync(id, categoryId, cancellationToken).ConfigureAwait(false));

    /// <summary>Gắn loại thiết bị vào loại tài sản của bộ quy định.</summary>
    [HttpPut("depreciation/regulations/{id:guid}/mappings")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> SaveMappings(Guid id, SaveDepreciationMappingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.SaveMappingsAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Các năm đã tính hao mòn.</summary>
    [HttpGet("depreciation/periods")]
    public async Task<IActionResult> Periods(CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Bảng tính hao mòn một năm (tổng cộng, theo nhóm tài sản, theo khoa); chưa tính thì là ước tính.</summary>
    [HttpGet("depreciation/years/{year:int}")]
    public async Task<IActionResult> Year(int year, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.GetYearAsync(year, cancellationToken).ConfigureAwait(false));

    [HttpGet("depreciation/years/{year:int}/lines")]
    public async Task<IActionResult> Lines(
        int year,
        [FromQuery] string? search,
        [FromQuery] EquipmentGroup? group = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] string? categoryGroup = null,
        [FromQuery] DepreciationBasis? basis = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await depreciation.ListLinesAsync(
            year, new DepreciationLineQuery(search, group, departmentId, categoryGroup, basis, page, pageSize), cancellationToken).ConfigureAwait(false));

    /// <summary>Tính (tính lại) hao mòn năm theo bộ quy định áp dụng cho năm đó.</summary>
    [HttpPost("depreciation/years/{year:int}/compute")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> Compute(int year, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.ComputeAsync(year, cancellationToken).ConfigureAwait(false));

    [HttpPost("depreciation/years/{year:int}/close")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> Close(int year, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.CloseAsync(year, cancellationToken).ConfigureAwait(false));

    /// <summary>Mở chốt, bắt buộc ghi lý do.</summary>
    [HttpPost("depreciation/years/{year:int}/reopen")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> Reopen(int year, ReopenDepreciationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.ReopenAsync(year, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xóa kỳ chưa chốt.</summary>
    [HttpDelete("depreciation/years/{year:int}")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> DeletePeriod(int year, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.DeletePeriodAsync(year, cancellationToken).ConfigureAwait(false));

    /// <summary>Tài sản đã tính đủ hao mòn còn sử dụng, tài sản hết thời gian sử dụng trong năm nay và năm sau.</summary>
    [HttpGet("depreciation/alerts")]
    public async Task<IActionResult> Alerts([FromQuery] EquipmentGroup? group, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.AlertsAsync(group, cancellationToken).ConfigureAwait(false));

    /// <summary>Thông tin ghi sổ, thay đổi nguyên giá và hao mòn qua các năm của một tài sản.</summary>
    [HttpGet("assets/{assetId:guid}/depreciation")]
    public async Task<IActionResult> Asset(Guid assetId, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false));

    [HttpPut("assets/{assetId:guid}/depreciation")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> SaveFinance(Guid assetId, SaveAssetFinanceRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.SaveFinanceAsync(assetId, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("assets/{assetId:guid}/cost-changes")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> AddCostChange(Guid assetId, AddCostChangeRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.AddCostChangeAsync(assetId, request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("assets/{assetId:guid}/cost-changes/{changeId:guid}")]
    [HasPermission(Permissions.EquipmentFinance)]
    public async Task<IActionResult> DeleteCostChange(Guid assetId, Guid changeId, CancellationToken cancellationToken) =>
        this.ToActionResult(await depreciation.DeleteCostChangeAsync(assetId, changeId, cancellationToken).ConfigureAwait(false));
}
