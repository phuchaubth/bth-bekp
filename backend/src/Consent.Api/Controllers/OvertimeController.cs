using Consent.Api.Infrastructure;
using Consent.Application.Attendance;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Làm thêm giờ (quyết định 81, phần 81d): khoa/phòng lập đề nghị cho một hay nhiều nhân viên, Trưởng khoa duyệt (làm thêm giờ của Trưởng
/// khoa do Ban Giám đốc duyệt), giờ được tính lấy từ điểm danh, bảng tổng hợp theo kỳ chấm công (Excel, PDF có chỗ ký), mức cảnh báo
/// (Phòng TCCB đặt), làm thêm giờ của tôi. Quyền chi tiết do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/overtime")]
[Produces("application/json")]
public sealed class OvertimeController(OvertimeService overtime) : ControllerBase
{
    /// <summary>Dữ liệu mở trang: khoa/phòng xem được, mức cảnh báo, kỳ chấm công hiện tại, quyền.</summary>
    [HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.OptionsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Người chọn được khi lập đề nghị của khoa/phòng cho ngày làm thêm.</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff([FromQuery] Guid departmentId, [FromQuery] DateOnly date, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.StaffAsync(departmentId, date, cancellationToken).ConfigureAwait(false));

    /// <summary>Kiểm tra trước khi lập: lập sau, trùng giờ hành chính, mức cảnh báo, lịch trực, đề nghị trùng giờ của từng người.</summary>
    [HttpPost("check")]
    public async Task<IActionResult> Check([FromBody] OvertimeCreateRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.CheckAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Lập đề nghị cho các người được chọn (tất cả hoặc không ai).</summary>
    [HttpPost("requests")]
    public async Task<IActionResult> Create([FromBody] OvertimeCreateRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề nghị của khoa/phòng trong kỳ chấm công.</summary>
    [HttpGet("requests")]
    public async Task<IActionResult> List(
        [FromQuery] Guid departmentId, [FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.ListAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề nghị chờ người đang đăng nhập duyệt.</summary>
    [HttpGet("requests/pending")]
    public async Task<IActionResult> Pending(CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.PendingAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Duyệt hoặc không duyệt một hay nhiều đề nghị.</summary>
    [HttpPost("requests/decide")]
    public async Task<IActionResult> Decide([FromBody] OvertimeDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.DecideAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Hủy đề nghị chờ duyệt hoặc đã duyệt.</summary>
    [HttpPost("requests/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.CancelAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Làm thêm giờ của tôi trong kỳ chấm công.</summary>
    [HttpGet("mine")]
    public async Task<IActionResult> Mine([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.MineAsync(year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Bảng tổng hợp của khoa/phòng (hoặc toàn viện khi không chọn khoa/phòng) trong kỳ chấm công.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> Summary(
        [FromQuery] Guid? departmentId, [FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.SummaryAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Xuất bảng tổng hợp: <c>format=xlsx</c> (có thể <c>detail=true</c>) hoặc <c>format=pdf</c> (một khoa/phòng, có chỗ ký).</summary>
    [HttpGet("summary/export")]
    [Produces("application/pdf", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> Export(
        [FromQuery] Guid? departmentId,
        [FromQuery] int year,
        [FromQuery] int month,
        [FromQuery] string? format,
        [FromQuery] bool detail,
        CancellationToken cancellationToken)
    {
        var result = await overtime.ExportAsync(departmentId, year, month, format, detail, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Mức cảnh báo làm thêm giờ.</summary>
    [HttpGet("limits")]
    public async Task<IActionResult> Limits(CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.GetLimitsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng TCCB đặt mức cảnh báo làm thêm giờ.</summary>
    [HttpPut("limits")]
    public async Task<IActionResult> UpdateLimits([FromBody] OvertimeLimitsDto request, CancellationToken cancellationToken) =>
        this.ToActionResult(await overtime.UpdateLimitsAsync(request, cancellationToken).ConfigureAwait(false));
}
