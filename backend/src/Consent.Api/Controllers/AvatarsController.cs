using Consent.Api.Infrastructure;
using Consent.Application.Users;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Hình đại diện vẽ sẵn của nhân viên (quyết định 157). Tài khoản đơn vị gửi mẫu bị <see cref="SampleUnitAccessMiddleware"/> chặn; kiosk, màn
/// hình bị dịch vụ chặn (không phải nhân viên).
/// </summary>
[ApiController]
[Route("api/v1/avatars")]
[Produces("application/json")]
public sealed class AvatarsController(AvatarService avatars) : ControllerBase
{
    /// <summary>Mã tài khoản → mã hình.</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        this.ToActionResult(await avatars.ListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Chọn hoặc bỏ hình của mình.</summary>
    [HttpPut("mine")]
    public async Task<IActionResult> SaveMine(SaveAvatarRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await avatars.SaveMineAsync(request, cancellationToken).ConfigureAwait(false));
}
