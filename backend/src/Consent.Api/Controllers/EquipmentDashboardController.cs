using Consent.Api.Infrastructure;
using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>Dashboard trang thiết bị (quyết định 75): số liệu theo phạm vi khoa của người xem, lọc nhóm CNTT hoặc y tế.</summary>
[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public sealed class EquipmentDashboardController(EquipmentDashboardService dashboard) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Get([FromQuery] EquipmentGroup? group, CancellationToken cancellationToken) =>
        this.ToActionResult(await dashboard.GetAsync(group, cancellationToken).ConfigureAwait(false));
}
