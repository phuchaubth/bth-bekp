using Consent.Api.Infrastructure;
using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Điểm danh vào/ra (quyết định 81b): cơ sở và giờ làm việc, cơ sở và thứ Bảy của khoa/phòng, người được miễn, ngày bắt đầu tính công
/// theo điểm danh (Phòng TCCB); đăng ký và duyệt điện thoại; màn hình mã QR tại khoa; điểm danh; theo dõi điểm danh trong ngày; giải
/// trình đi trễ, về sớm. Điện thoại gửi khóa đã cấp lúc đăng ký trong header <c>X-Attendance-Device</c>. Quyền chi tiết do nghiệp vụ
/// kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/attendance")]
[Produces("application/json")]
public sealed class AttendancePunchController(AttendancePunchService punches, AttendanceDashboardService dashboard) : ControllerBase
{
    /// <summary>Header điện thoại gửi khóa đã cấp lúc đăng ký.</summary>
    public const string DeviceHeader = "X-Attendance-Device";

    [HttpGet("campuses")]
    public async Task<IActionResult> Campuses(CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("campuses")]
    public async Task<IActionResult> CreateCampus([FromBody] AttendanceCampusRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.CreateCampusAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("campuses/{id:guid}")]
    public async Task<IActionResult> UpdateCampus(Guid id, [FromBody] AttendanceCampusRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.UpdateCampusAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xóa cơ sở không còn khoa/phòng nào gán (phải còn ít nhất một cơ sở).</summary>
    [HttpDelete("campuses/{id:guid}")]
    public async Task<IActionResult> DeleteCampus(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.DeleteCampusAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Khoa/phòng với cơ sở và cách làm thứ Bảy.</summary>
    [HttpGet("departments")]
    public async Task<IActionResult> Departments(CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("departments/{departmentId:guid}")]
    public async Task<IActionResult> UpdateDepartment(
        Guid departmentId, [FromBody] AttendanceDepartmentRuleRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.UpdateDepartmentRuleAsync(departmentId, request, cancellationToken).ConfigureAwait(false));

    [HttpGet("exemptions")]
    public async Task<IActionResult> Exemptions(CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ListExemptionsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("exemptions")]
    public async Task<IActionResult> AddExemption([FromBody] AttendanceExemptionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.AddExemptionAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("exemptions/{userId:guid}")]
    public async Task<IActionResult> RemoveExemption(Guid userId, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.RemoveExemptionAsync(userId, cancellationToken).ConfigureAwait(false));

    /// <summary>Ngày bắt đầu tính công theo điểm danh; đã khai báo dải mạng của bệnh viện chưa.</summary>
    [HttpGet("punch-settings")]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.GetSettingsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("punch-settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] AttendancePunchSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.UpdateSettingsAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng TCCB: điện thoại đăng ký theo trạng thái.</summary>
    [HttpGet("devices")]
    public async Task<IActionResult> Devices([FromQuery] AttendanceDeviceStatus? status, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ListDevicesAsync(status, cancellationToken).ConfigureAwait(false));

    [HttpPost("devices/{id:guid}/approve")]
    public async Task<IActionResult> ApproveDevice(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ApproveDeviceAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("devices/{id:guid}/reject")]
    public async Task<IActionResult> RejectDevice(Guid id, [FromBody] AttendanceDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.RejectDeviceAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("devices/{id:guid}/revoke")]
    public async Task<IActionResult> RevokeDevice(Guid id, [FromBody] AttendanceDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.RevokeDeviceAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đăng ký điện thoại đang dùng (mạng của bệnh viện): trả về khóa cấp cho điện thoại một lần duy nhất.</summary>
    [HttpPost("me/device")]
    public async Task<IActionResult> RegisterDevice([FromBody] AttendanceDeviceRegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await punches.RegisterDeviceAsync(request, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result);
    }

    [HttpDelete("me/device/{id:guid}")]
    public async Task<IActionResult> RevokeMyDevice(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.RevokeMyDeviceAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Trang điểm danh của tôi hôm nay.</summary>
    [HttpGet("me/punch")]
    public async Task<IActionResult> MyPunch([FromHeader(Name = DeviceHeader)] string? deviceToken, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.MeAsync(deviceToken, cancellationToken).ConfigureAwait(false));

    /// <summary>Điểm danh (bấm trên điện thoại, hoặc kèm mã QR đã quét tại khoa).</summary>
    [HttpPost("me/punch")]
    public async Task<IActionResult> Punch(
        [FromBody] AttendancePunchRequest request, [FromHeader(Name = DeviceHeader)] string? deviceToken, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.PunchAsync(request, deviceToken, cancellationToken).ConfigureAwait(false));

    /// <summary>Màn hình điểm danh tại khoa: mã QR hiện tại.</summary>
    [HttpGet("station/code")]
    public async Task<IActionResult> StationCode(CancellationToken cancellationToken)
    {
        var result = await punches.StationCodeAsync(cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result);
    }

    /// <summary>Điểm danh trong ngày của nhân viên khoa/phòng (mặc định hôm nay).</summary>
    [HttpGet("board")]
    public async Task<IActionResult> Board([FromQuery] Guid departmentId, [FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.BoardAsync(departmentId, date, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Dashboard chấm công một ngày (mặc định hôm nay; quyết định 89): toàn viện khi không có <paramref name="departmentId"/> (Phòng
    /// TCCB, Ban Giám đốc) hoặc một khoa/phòng (thêm người chấm công, Trưởng khoa của khoa/phòng đó).
    /// </summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard([FromQuery] Guid? departmentId, [FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
        this.ToActionResult(await dashboard.GetAsync(departmentId, date, cancellationToken).ConfigureAwait(false));

    /// <summary>Xu hướng 7 ngày đến ngày đang xem của dashboard chấm công.</summary>
    [HttpGet("dashboard/trend")]
    public async Task<IActionResult> DashboardTrend([FromQuery] Guid? departmentId, [FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
        this.ToActionResult(await dashboard.TrendAsync(departmentId, date, cancellationToken).ConfigureAwait(false));

    [HttpPost("me/explanations")]
    public async Task<IActionResult> Explain([FromBody] AttendanceExplanationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ExplainAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpGet("explanations")]
    public async Task<IActionResult> Explanations([FromQuery] AttendanceExplanationStatus? status, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.ListExplanationsAsync(status, cancellationToken).ConfigureAwait(false));

    [HttpPost("explanations/{id:guid}/accept")]
    public async Task<IActionResult> AcceptExplanation(Guid id, [FromBody] AttendanceDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.AcceptExplanationAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("explanations/{id:guid}/reject")]
    public async Task<IActionResult> RejectExplanation(Guid id, [FromBody] AttendanceDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await punches.RejectExplanationAsync(id, request, cancellationToken).ConfigureAwait(false));
}
