using Consent.Api.Infrastructure;
using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Chấm công (quyết định 81, phần 81a): danh mục ký hiệu, ngày lễ, tham số kỳ; bảng chấm công của khoa theo tháng (ghi ô nửa ngày, nhân
/// viên trên bảng, gửi Phòng TCCB, duyệt, trả lại). Quyền chi tiết (nhân viên, người chấm công khoa/phòng, Phòng TCCB) do nghiệp vụ kiểm
/// tra.
/// </summary>
[ApiController]
[Route("api/v1/attendance")]
[Produces("application/json")]
public sealed class AttendanceController(AttendanceService attendance, AttendanceExportService exports) : ControllerBase
{
    [HttpGet("symbols")]
    public async Task<IActionResult> Symbols(CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("symbols")]
    public async Task<IActionResult> CreateSymbol([FromBody] AttendanceSymbolRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.CreateSymbolAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Sửa tên, nhóm cột tổng, biến thể, thứ tự, ngưng dùng (mã không đổi).</summary>
    [HttpPut("symbols/{id:guid}")]
    public async Task<IActionResult> UpdateSymbol(Guid id, [FromBody] AttendanceSymbolRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.UpdateSymbolAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpGet("holidays")]
    public async Task<IActionResult> Holidays([FromQuery] int year, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ListHolidaysAsync(year, cancellationToken).ConfigureAwait(false));

    [HttpPost("holidays")]
    public async Task<IActionResult> AddHoliday([FromBody] AttendanceHolidayRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.AddHolidayAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("holidays/{id:guid}")]
    public async Task<IActionResult> DeleteHoliday(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.DeleteHolidayAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpGet("settings")]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.GetSettingsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] AttendanceSettingsDto request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.UpdateSettingsAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Các khoa/phòng được xem và bảng chấm công của tháng (khoa chưa tạo bảng: mã bảng trống).</summary>
    [HttpGet("sheets")]
    public async Task<IActionResult> Sheets([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ListSheetsAsync(year, month, cancellationToken).ConfigureAwait(false));

    [HttpGet("sheets/{departmentId:guid}/{year:int}/{month:int}")]
    public async Task<IActionResult> Sheet(Guid departmentId, int year, int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.GetSheetAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Tải bảng chấm công của khoa/phòng ra Excel theo mẫu của Phòng TCCB (trang Bảng chấm công, trang Ký hiệu).</summary>
    [HttpGet("sheets/{departmentId:guid}/{year:int}/{month:int}/export")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportSheet(Guid departmentId, int year, int month, CancellationToken cancellationToken)
    {
        var result = await exports.ExportSheetAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Tải mọi bảng chấm công của tháng được xem (Phòng TCCB: toàn viện), mỗi khoa/phòng một khối.</summary>
    [HttpGet("sheets/export")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportMonth([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken)
    {
        var result = await exports.ExportMonthAsync(year, month, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Tạo bảng chấm công của tháng cho khoa/phòng, với nhân viên có khoa/phòng chính là khoa này.</summary>
    [HttpPost("sheets")]
    public async Task<IActionResult> CreateSheet([FromBody] AttendanceCreateSheetRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.CreateSheetAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghi hoặc bỏ nhiều ô một lần (tất cả hoặc không ô nào).</summary>
    [HttpPut("sheets/{id:guid}/marks")]
    public async Task<IActionResult> Marks(Guid id, [FromBody] AttendanceMarksRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.SetMarksAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Tìm nhân viên theo họ tên, tên đăng nhập để thêm vào bảng (tối đa 20 người).</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff([FromQuery] string? search, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.SearchStaffAsync(search, cancellationToken).ConfigureAwait(false));

    [HttpPost("sheets/{id:guid}/members")]
    public async Task<IActionResult> AddMember(Guid id, [FromBody] AttendanceMemberRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.AddMemberAsync(id, request?.UserId ?? Guid.Empty, cancellationToken).ConfigureAwait(false));

    [HttpDelete("sheets/{id:guid}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid id, Guid userId, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.RemoveMemberAsync(id, userId, cancellationToken).ConfigureAwait(false));

    [HttpPut("sheets/{id:guid}/members/order")]
    public async Task<IActionResult> Reorder(Guid id, [FromBody] AttendanceReorderRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ReorderMembersAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Thêm vào cuối bảng nhân viên mới của khoa/phòng.</summary>
    [HttpPost("sheets/{id:guid}/members/refresh")]
    public async Task<IActionResult> RefreshMembers(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.RefreshMembersAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("sheets/{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.SubmitAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("sheets/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ApproveAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("sheets/{id:guid}/return")]
    public async Task<IActionResult> Return(Guid id, [FromBody] AttendanceReturnRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ReturnAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Công của tôi trong kỳ (mặc định kỳ đang chạy): ô hai buổi từng ngày, xác nhận, đề nghị sửa công, tổng ngày công.</summary>
    [HttpGet("me")]
    public async Task<IActionResult> Me([FromQuery] int? year, [FromQuery] int? month, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.MeAsync(year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Xác nhận công một ngày (hạn: hết ngày làm việc tiếp theo; quá hạn ghi xác nhận muộn).</summary>
    [HttpPost("me/confirmations")]
    public async Task<IActionResult> Confirm([FromBody] AttendanceConfirmRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ConfirmAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề nghị sửa công của mình (ngày nghỉ phép đã duyệt không đề nghị được).</summary>
    [HttpPost("me/corrections")]
    public async Task<IActionResult> CreateCorrection([FromBody] AttendanceCorrectionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.CreateCorrectionAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề nghị sửa công của các khoa/phòng được xem (người chấm công: khoa mình; Phòng TCCB: mọi khoa).</summary>
    [HttpGet("corrections")]
    public async Task<IActionResult> Corrections([FromQuery] AttendanceCorrectionStatus? status, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ListCorrectionsAsync(status, cancellationToken).ConfigureAwait(false));

    /// <summary>Duyệt: ghi ký hiệu đề nghị vào bảng chấm công của khoa (bảng phải còn ở khoa).</summary>
    [HttpPost("corrections/{id:guid}/approve")]
    public async Task<IActionResult> ApproveCorrection(Guid id, [FromBody] AttendanceDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.ApproveCorrectionAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Không duyệt, kèm lý do.</summary>
    [HttpPost("corrections/{id:guid}/reject")]
    public async Task<IActionResult> RejectCorrection(Guid id, [FromBody] AttendanceDecisionRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.RejectCorrectionAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người đề nghị hủy đề nghị còn chờ.</summary>
    [HttpPost("corrections/{id:guid}/cancel")]
    public async Task<IActionResult> CancelCorrection(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await attendance.CancelCorrectionAsync(id, cancellationToken).ConfigureAwait(false));
}
