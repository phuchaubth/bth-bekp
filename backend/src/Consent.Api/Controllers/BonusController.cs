using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Attendance;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Thu nhập tăng thêm, trang TH1, TH2 của mẫu bảng chấm công (quyết định 81, phần 81e): bảng tháng (lập từ bảng chấm công đã duyệt, sửa,
/// chốt, mở chốt), nhóm, phần thu nhập tăng thêm của hồ sơ nhân viên, nhập Mã TCKT từ Excel. Phòng TCCB quản lý, Ban Giám đốc xem; quyền
/// chi tiết do nghiệp vụ kiểm tra, các thao tác sửa còn đòi quyền quản lý chấm công ngay ở đây.
/// </summary>
[ApiController]
[Route("api/v1/attendance/bonus")]
[Produces("application/json")]
public sealed class BonusController(BonusService bonus) : ControllerBase
{
    /// <summary>Dữ liệu mở trang: kỳ chấm công hiện tại, quyền lập, sửa.</summary>
    [HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.OptionsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Bảng của tháng (chưa lập là null), khoa/phòng chưa có bảng chấm công được duyệt, khoa/phòng có bảng chấm công đổi sau khi lập.</summary>
    [HttpGet("months/{year:int}/{month:int}")]
    public async Task<IActionResult> Month(int year, int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.MonthAsync(year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Lập hoặc lập lại bảng của tháng (giữ các chỗ đã sửa tay).</summary>
    [HttpPost("build")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> Build([FromBody] BonusBuildRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.BuildAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Sửa mức hưởng, số ngày không tính thu nhập tăng thêm, ghi chú của một dòng.</summary>
    [HttpPut("months/{year:int}/{month:int}/rows/{rowId:guid}")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> UpdateRow(
        int year, int month, Guid rowId, [FromBody] BonusRowUpdateRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.UpdateRowAsync(year, month, rowId, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chốt bảng của tháng.</summary>
    [HttpPost("months/{year:int}/{month:int}/lock")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> Lock(int year, int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.LockAsync(year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Mở chốt (bắt buộc ghi lý do).</summary>
    [HttpPost("months/{year:int}/{month:int}/unlock")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> Unlock(int year, int month, [FromBody] BonusUnlockRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.UnlockAsync(year, month, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xuất bảng của tháng: Excel theo mẫu (trang tính TH1, TH2) hoặc PDF có chỗ ký; Phòng TCCB và Ban Giám đốc.</summary>
    [HttpGet("months/{year:int}/{month:int}/export")]
    public async Task<IActionResult> Export(int year, int month, [FromQuery] string? format, CancellationToken cancellationToken)
    {
        var result = await bonus.ExportAsync(year, month, format, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Các nhóm (tên, trang TH1/TH2, thứ tự, khoa/phòng mặc định, số người chọn làm nhóm riêng).</summary>
    [HttpGet("groups")]
    public async Task<IActionResult> Groups(CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("groups")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> CreateGroup([FromBody] BonusGroupRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.CreateGroupAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("groups/{id:guid}")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> UpdateGroup(Guid id, [FromBody] BonusGroupRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.UpdateGroupAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xóa nhóm không còn ai chọn làm nhóm riêng.</summary>
    [HttpDelete("groups/{id:guid}")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> DeleteGroup(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.DeleteGroupAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Nhân viên kèm phần thu nhập tăng thêm của hồ sơ (Mã TCKT, mức hưởng, ngày nghỉ việc, nhóm riêng).</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff(CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.ListStaffAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("staff/{userId:guid}")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> UpdateStaff(Guid userId, [FromBody] BonusStaffUpdateRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.UpdateStaffAsync(userId, request, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Nhập Mã TCKT từ file Excel (cột Mã nhân viên, Mã TCKT): <c>commit</c> sai là chỉ kiểm tra; đúng là kiểm tra rồi nhập tất cả, có lỗi
    /// thì không nhập dòng nào. Lỗi theo dòng nằm trong kết quả.
    /// </summary>
    [HttpPost("staff/finance-codes/import")]
    [HasPermission(Permissions.AttendanceManage)]
    public async Task<IActionResult> ImportFinanceCodes([FromBody] BonusFinanceImportRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await bonus.ImportFinanceCodesAsync(request, cancellationToken).ConfigureAwait(false));
}
