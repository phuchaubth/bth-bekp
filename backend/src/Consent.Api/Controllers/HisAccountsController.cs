using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.HisAccounts;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>Kiểm soát tài khoản HIS (quyết định 149): chỉ đọc.</summary>
[ApiController]
[Route("api/v1/his-accounts")]
[HasPermission(Permissions.HisAccountsRead)]
[Produces("application/json")]
public sealed class HisAccountsController(HisAccountService accounts) : ControllerBase
{
    /// <summary>Danh sách tài khoản HIS, theo tên đăng nhập.</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        this.ToActionResult(await accounts.ListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Các bảng quyền của một tài khoản, như HIS trả về. Có ghi nhật ký.</summary>
    [HttpPost("permissions")]
    public async Task<IActionResult> GetPermissions(HisAccountPermissionsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await accounts.GetPermissionsAsync(request, cancellationToken).ConfigureAwait(false));
}
