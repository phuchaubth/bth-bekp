using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Personnel;
using Consent.Domain.Authorization;
using Consent.Domain.Personnel;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Nghỉ phép năm (quyết định 78): nhân viên làm đơn bằng tài khoản của mình; Ban phụ trách khoa/phòng, Phòng Điều dưỡng, Phòng TCCB, Giám
/// đốc quyết định theo cấp; Phòng TCCB ghi hồ sơ nhân viên, chốt số phép năm; xuất Đơn xin nghỉ phép năm theo mẫu. Quyền chi tiết do
/// nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/leave")]
[Produces("application/json")]
public sealed class LeaveController(LeaveService leave, PersonnelService personnel) : ControllerBase
{
    /// <summary>Hồ sơ, số phép năm và các đơn của người đang đăng nhập trong năm (bỏ trống là năm nay).</summary>
    [HttpGet("me")]
    public async Task<IActionResult> Me([FromQuery] int? year, CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.MeAsync(year, cancellationToken).ConfigureAwait(false));

    /// <summary>Đơn chờ người xem quyết định (<c>view=AwaitingMe</c>) hoặc mọi đơn trong phạm vi được xem (<c>view=All</c>).</summary>
    [HttpGet("requests")]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] LeaveView view = LeaveView.AwaitingMe,
        [FromQuery] int? year = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] LeaveStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await leave
            .ListAsync(new LeaveListQuery(view, year, departmentId, status, search, page, pageSize), cancellationToken)
            .ConfigureAwait(false));

    /// <summary>Số đơn đang chờ người xem quyết định (huy hiệu trên menu).</summary>
    [HttpGet("requests/counts")]
    public async Task<IActionResult> Counts(CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.CountsAsync(cancellationToken).ConfigureAwait(false));

    [HttpGet("requests/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Làm đơn nghỉ phép của mình.</summary>
    [HttpPost("requests")]
    [HasPermission(Permissions.LeaveRequest)]
    public async Task<IActionResult> Create(CreateLeaveRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Quyết định ở cấp đang chờ: đồng ý, hoặc không đồng ý kèm lý do.</summary>
    [HttpPost("requests/{id:guid}/decision")]
    public async Task<IActionResult> Decide(Guid id, LeaveDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.DecideAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý (người làm đơn).</summary>
    [HttpPost("requests/{id:guid}/escalate")]
    public async Task<IActionResult> Escalate(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.EscalateAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Rút đơn (người làm đơn) hoặc hủy đơn (Phòng TCCB, ghi lý do).</summary>
    [HttpPost("requests/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, LeaveReasonRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await leave.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Danh sách nhân viên với số phép năm (Phòng TCCB, Giám đốc).</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff(
        [FromQuery] string? search,
        [FromQuery] int? year = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        this.ToActionResult(await personnel
            .ListStaffAsync(new StaffLeaveQuery(year, departmentId, search, page, pageSize), cancellationToken)
            .ConfigureAwait(false));

    /// <summary>Phòng TCCB sửa hồ sơ nhân viên; trả lại dòng của năm <paramref name="year"/> (bỏ trống là năm nay).</summary>
    [HttpPut("staff/{userId:guid}/profile")]
    [HasPermission(Permissions.LeaveManage)]
    public async Task<IActionResult> UpdateProfile(
        Guid userId, UpdateEmployeeProfileRequest request, [FromQuery] int? year, CancellationToken cancellationToken) =>
        this.ToActionResult(await personnel.UpdateProfileAsync(userId, year, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng TCCB chốt số phép năm (không ghi số thì dùng lại số tạm tính).</summary>
    [HttpPut("staff/{userId:guid}/entitlements/{year:int}")]
    [HasPermission(Permissions.LeaveManage)]
    public async Task<IActionResult> SetEntitlement(
        Guid userId, int year, SetLeaveEntitlementRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await personnel.SetEntitlementAsync(userId, year, request, cancellationToken).ConfigureAwait(false));

    /// <summary>File Excel Đơn xin nghỉ phép năm của các nhân viên đã chọn (mỗi người một trang tính).</summary>
    [HttpPost("forms/export")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportForms(LeaveFormExportRequest request, CancellationToken cancellationToken)
    {
        var result = await personnel.ExportFormsAsync(request, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }
}
