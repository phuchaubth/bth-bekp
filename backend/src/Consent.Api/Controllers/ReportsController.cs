using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Reports;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>Báo cáo thống kê (màn hình 14) và trang tổng quan (màn hình 2).</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public sealed class ReportsController(ReportService reports, DashboardService dashboard, OutpatientTimelineService timeline) : ControllerBase
{
    /// <summary>Thống kê các phiếu lập trong khoảng thời gian (mặc định: từ đầu tháng đến hôm nay), trong phạm vi khoa.</summary>
    [HttpGet("reports/summary")]
    [HasPermission(Permissions.ReportsRead)]
    public async Task<IActionResult> Summary([FromQuery] ReportQuery query, CancellationToken cancellationToken) =>
        this.ToActionResult(await reports.SummaryAsync(query, cancellationToken).ConfigureAwait(false));

    /// <summary>Số liệu trang tổng quan của người dùng hiện tại.</summary>
    [HttpGet("dashboard")]
    [HasPermission(Permissions.ConsentsRead)]
    public Task<DashboardDto> Dashboard(CancellationToken cancellationToken) => dashboard.GetAsync(cancellationToken);

    /// <summary>Số giấy cam kết nhập viện nội trú trên trang tổng quan (quyết định 202), cùng phạm vi khoa.</summary>
    [HttpGet("dashboard/inpatient")]
    [HasPermission(Permissions.ConsentsRead)]
    public Task<DashboardFormCounts> InpatientDashboard(CancellationToken cancellationToken) => dashboard.GetInpatientAsync(cancellationToken);

    /// <summary>
    /// Thống kê theo mốc thời gian của phiếu ngoại trú (quyết định 180). Quyền theo loại phiếu (<c>consents.read</c> hoặc quyền phiếu nhận
    /// định) và phạm vi khoa do nghiệp vụ kiểm tra.
    /// </summary>
    [HttpGet("dashboard/outpatient-timeline")]
    public async Task<IActionResult> OutpatientTimeline(
        [FromQuery] OutpatientFormKind kind, [FromQuery] int days = 1, CancellationToken cancellationToken = default) =>
        this.ToActionResult(await timeline.GetAsync(kind, days, cancellationToken).ConfigureAwait(false));
}
