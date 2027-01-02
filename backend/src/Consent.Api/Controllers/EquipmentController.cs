using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Consent.Domain.Authorization;
using Consent.Domain.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Phân hệ trang thiết bị (quyết định 70; CNTT và y tế, quyết định 74): loại thiết bị, tham số, tài sản (hồ sơ, cấu hình, dòng thời
/// gian, tem QR). Phạm vi xem theo khoa do nghiệp vụ kiểm tra: phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo thấy mọi khoa; nhân
/// viên khoa thấy thiết bị của khoa mình.
/// </summary>
[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public sealed class EquipmentController(
    EquipmentCatalogService catalog, EquipmentSettingsService settings, AssetService assets, AssetSpreadsheetService spreadsheets) : ControllerBase
{
    /// <summary>Loại thiết bị (kể cả ngưng sử dụng), kèm số tài sản chưa thanh lý của từng loại.</summary>
    [HttpGet("types")]
    public async Task<IActionResult> ListTypes(CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.ListTypesAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("types")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> CreateType(SaveEquipmentTypeRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.CreateTypeAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("types/{id:guid}")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> UpdateType(Guid id, SaveEquipmentTypeRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await catalog.UpdateTypeAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Tham số phân hệ (mọi tài khoản dùng phân hệ đọc được), kèm lần sửa cuối.</summary>
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.GetAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Sửa tham số (Phòng CNTT); nhật ký ghi giá trị cũ và mới.</summary>
    [HttpPut("settings")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> UpdateSettings(EquipmentSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Tài sản theo phạm vi khoa: tìm theo mã, tên, serial, vị trí, người sử dụng, tên máy, địa chỉ IP; lọc theo khoa, loại, trạng
    /// thái, nhóm CNTT hoặc y tế (quyết định 74).
    /// </summary>
    [HttpGet("assets")]
    public async Task<IActionResult> ListAssets(
        [FromQuery] string? search,
        [FromQuery] Guid? departmentId,
        [FromQuery] bool warehouse,
        [FromQuery] Guid? typeId,
        [FromQuery] AssetStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] EquipmentGroup? group = null,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await assets.ListAsync(
            new AssetListQuery(search, departmentId, warehouse, typeId, status, page, pageSize, group), cancellationToken).ConfigureAwait(false));

    /// <summary>Excel các tài sản theo bộ lọc của danh sách (phạm vi khoa như khi xem), cột như file mẫu nhập (quyết định 72).</summary>
    [HttpGet("assets/export")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportAssets(
        [FromQuery] string? search,
        [FromQuery] Guid? departmentId,
        [FromQuery] bool warehouse,
        [FromQuery] Guid? typeId,
        [FromQuery] AssetStatus? status,
        [FromQuery] EquipmentGroup? group,
        CancellationToken cancellationToken)
    {
        var result = await spreadsheets.ExportAsync(
            new AssetListQuery(search, departmentId, warehouse, typeId, status, Group: group), cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>File mẫu nhập tài sản (Phòng CNTT): trang Thiết bị (tiêu đề cột) và trang Hướng dẫn (cách ghi, các loại, các khoa).</summary>
    [HttpGet("assets/import-template")]
    [HasPermission(Permissions.EquipmentManage)]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ImportTemplate(CancellationToken cancellationToken)
    {
        var result = await spreadsheets.TemplateAsync(cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>
    /// Nhập tài sản từ file Excel (Phòng CNTT): <c>commit</c> sai là chỉ kiểm tra; đúng là kiểm tra rồi nhập tất cả, có lỗi thì không
    /// nhập dòng nào. Lỗi theo dòng nằm trong kết quả.
    /// </summary>
    [HttpPost("assets/import")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> ImportAssets(ImportAssetsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await spreadsheets.ImportAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpGet("assets/{id:guid}")]
    public async Task<IActionResult> GetAsset(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await assets.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Hồ sơ theo mã tài sản (quét tem QR, gõ mã); mã có thể chứa dấu "/" nên truyền bằng tham số.</summary>
    [HttpGet("assets/lookup")]
    public async Task<IActionResult> LookupAsset([FromQuery] string? code, CancellationToken cancellationToken) =>
        this.ToActionResult(await assets.GetByCodeAsync(code ?? string.Empty, cancellationToken).ConfigureAwait(false));

    [HttpPost("assets")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> CreateAsset(SaveAssetRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assets.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("assets/{id:guid}")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> UpdateAsset(Guid id, SaveAssetRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assets.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Cập nhật cấu hình máy (Phòng CNTT, kỹ thuật viên).</summary>
    [HttpPut("assets/{id:guid}/configuration")]
    public async Task<IActionResult> UpdateConfiguration(Guid id, SaveAssetConfigurationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assets.UpdateConfigurationAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Dữ liệu in tem QR của các tài sản đã chọn (Phòng CNTT, tối đa 200 tem một lần).</summary>
    [HttpPost("assets/labels")]
    [HasPermission(Permissions.EquipmentManage)]
    public async Task<IActionResult> Labels(AssetLabelsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assets.LabelsAsync(request?.Ids ?? [], cancellationToken).ConfigureAwait(false));
}

/// <summary>Các tài sản cần in tem.</summary>
public sealed record AssetLabelsRequest(IReadOnlyList<Guid>? Ids);
