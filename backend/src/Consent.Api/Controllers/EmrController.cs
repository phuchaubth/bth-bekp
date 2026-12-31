using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Emr;
using Consent.Domain.Authorization;
using Consent.Domain.Emr;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Consent.Api.Controllers;

/// <summary>
/// Đẩy PDF phiếu đã ký vào bệnh án trên HIS (quyết định 196): danh sách phiếu và trạng thái, gửi, liên kết tài khoản HIS của chính mình,
/// nơi lưu theo mẫu phiếu. Phiếu nào xem được theo quyền và khoa của người dùng thì mới thấy và gửi được.
/// </summary>
[ApiController]
[Route("api/v1/emr")]
[Produces("application/json")]
public sealed class EmrController(EmrFilingService filing, EmrPlaceService places, HisAccountLinkService accounts) : ControllerBase
{
    /// <summary>Phiếu ký hoàn tất trong khoảng ngày (mặc định hôm nay, tối đa 31 ngày) kèm trạng thái trên HIS.</summary>
    [HttpGet("forms")]
    [HasPermission(Permissions.EmrSend)]
    public async Task<IActionResult> Forms([FromQuery] EmrFormQuery query, CancellationToken cancellationToken) =>
        this.ToActionResult(await filing.ListAsync(query, cancellationToken).ConfigureAwait(false));

    /// <summary>Gửi một lô phiếu (tối đa 10) lên HIS, đứng tên nhân viên HIS đã liên kết với người gửi.</summary>
    [HttpPost("forms/send")]
    [HasPermission(Permissions.EmrSend)]
    public async Task<IActionResult> Send(SendEmrFormsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await filing.SendAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đúng bản PDF của một lần gửi, để đối chiếu với file trên HIS (có ghi nhật ký).</summary>
    [HttpGet("submissions/{id:guid}/pdf")]
    [HasPermission(Permissions.EmrSend)]
    public async Task<IActionResult> Pdf(Guid id, CancellationToken cancellationToken)
    {
        var result = await filing.GetPdfAsync(id, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file =>
        {
            Response.Headers.CacheControl = "no-store";
            return File(file.Content, "application/pdf", file.FileName);
        });
    }

    /// <summary>
    /// Tài khoản HIS đã liên kết của chính người dùng. Người gửi phiếu cần để đứng tên file, người quản lý mẫu phiếu cần để lấy danh mục.
    /// </summary>
    [HttpGet("account-link")]
    [HasPermission(Permissions.EmrSend, Permissions.TemplatesManage)]
    public Task<HisAccountLinkDto> AccountLink(CancellationToken cancellationToken) => accounts.GetAsync(cancellationToken);

    /// <summary>Liên kết tài khoản HIS của chính mình: HIS xác nhận tài khoản, mật khẩu; mật khẩu không lưu.</summary>
    [HttpPost("account-link")]
    [HasPermission(Permissions.EmrSend, Permissions.TemplatesManage)]
    [EnableRateLimiting(RateLimitPolicies.HisLink)]
    public async Task<IActionResult> LinkAccount(LinkHisAccountRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await accounts.LinkAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("account-link")]
    [HasPermission(Permissions.EmrSend, Permissions.TemplatesManage)]
    public Task<HisAccountLinkDto> UnlinkAccount(CancellationToken cancellationToken) => accounts.UnlinkAsync(cancellationToken);

    /// <summary>Loại tài liệu và cây thư mục bệnh án, lấy trực tiếp từ HIS khi người dùng đã xác thực với HIS.</summary>
    [HttpGet("catalog")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> Catalog(CancellationToken cancellationToken) =>
        this.ToActionResult(await places.GetCatalogAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Các mẫu phiếu kèm nơi lưu trên HIS đã chọn.</summary>
    [HttpGet("places")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> Places(CancellationToken cancellationToken) =>
        this.ToActionResult(await places.ListAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("places")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> SetPlace(SetEmrPlaceRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await places.SetAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("places/{kind}/{templateCode}")]
    [HasPermission(Permissions.TemplatesManage)]
    public async Task<IActionResult> ClearPlace(EmrFormKind kind, string templateCode, CancellationToken cancellationToken) =>
        this.ToActionResult(await places.ClearAsync(kind, templateCode, cancellationToken).ConfigureAwait(false));
}
