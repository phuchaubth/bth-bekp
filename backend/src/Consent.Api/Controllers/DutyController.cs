using Consent.Api.Infrastructure;
using Consent.Application.Attendance;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Lịch trực (quyết định 81, phần 81c): lịch tháng của khoa/phòng (người lập lịch lập, gửi Phòng KHTH duyệt hoặc trả lại), lịch trực toàn
/// viện có tên, lịch trực toàn viện theo ngày (in để Giám đốc ký, xuất Excel), lịch trực của tôi, đổi trực. Quyền chi tiết (nhân viên,
/// người lập lịch khoa/phòng, Phòng KHTH) do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/duty")]
[Produces("application/json")]
public sealed class DutyController(DutyRosterService duty) : ControllerBase
{
    /// <summary>Lịch trực của tháng: các khoa/phòng được xem (khoa chưa lập lịch vẫn có dòng) và các lịch toàn viện.</summary>
    [HttpGet("rosters")]
    public async Task<IActionResult> Rosters([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.ListAsync(year, month, cancellationToken).ConfigureAwait(false));

    [HttpGet("rosters/{id:guid}")]
    public async Task<IActionResult> Roster(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Lập lịch tháng: lịch khoa/phòng (có <c>departmentId</c>) hoặc lịch toàn viện có tên (<c>title</c>).</summary>
    [HttpPost("rosters")]
    public async Task<IActionResult> Create([FromBody] DutyCreateRosterRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghi hoặc xóa nhiều ô một lần (tất cả hoặc không ô nào).</summary>
    [HttpPut("rosters/{id:guid}/entries")]
    public async Task<IActionResult> Entries(Guid id, [FromBody] DutyEntriesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.SetEntriesAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("rosters/{id:guid}/members")]
    public async Task<IActionResult> AddMember(Guid id, [FromBody] DutyMemberRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.AddMemberAsync(id, request?.UserId ?? Guid.Empty, cancellationToken).ConfigureAwait(false));

    [HttpDelete("rosters/{id:guid}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid id, Guid userId, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.RemoveMemberAsync(id, userId, cancellationToken).ConfigureAwait(false));

    [HttpPut("rosters/{id:guid}/members/order")]
    public async Task<IActionResult> Reorder(Guid id, [FromBody] DutyReorderRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.ReorderAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Thêm vào cuối lịch khoa các nhân viên mới của khoa/phòng.</summary>
    [HttpPost("rosters/{id:guid}/members/refresh")]
    public async Task<IActionResult> RefreshMembers(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.RefreshMembersAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Đổi tên lịch trực toàn viện (còn nháp).</summary>
    [HttpPut("rosters/{id:guid}/title")]
    public async Task<IActionResult> Rename(Guid id, [FromBody] DutyTitleRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.RenameAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xóa lịch còn nháp chưa từng có đề nghị đổi trực.</summary>
    [HttpDelete("rosters/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.DeleteAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("rosters/{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.SubmitAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("rosters/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.ApproveAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng KHTH trả lại lịch để sửa (ghi lý do); đề nghị đổi trực còn chờ của lịch tự hủy.</summary>
    [HttpPost("rosters/{id:guid}/return")]
    public async Task<IActionResult> Return(Guid id, [FromBody] DutyReturnRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.ReturnAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>In một lịch trực (PDF).</summary>
    [HttpGet("rosters/{id:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> RosterPdf(Guid id, CancellationToken cancellationToken)
    {
        var result = await duty.RosterPdfAsync(id, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Tìm nhân viên ở mọi khoa/phòng để thêm vào lịch (tối đa 30 người).</summary>
    [HttpGet("staff")]
    public async Task<IActionResult> Staff([FromQuery] string? search, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.SearchStaffAsync(search, cancellationToken).ConfigureAwait(false));

    /// <summary>Lịch trực toàn viện của tháng (Phòng KHTH): các lịch đã duyệt theo ngày.</summary>
    [HttpGet("hospital")]
    public async Task<IActionResult> Hospital([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.GetHospitalAsync(year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>In lịch trực toàn viện của tháng (PDF) để Giám đốc ký.</summary>
    [HttpGet("hospital/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> HospitalPdf([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken)
    {
        var result = await duty.HospitalPdfAsync(year, month, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Xuất lịch trực toàn viện của tháng ra Excel (mỗi người mỗi ngày một dòng).</summary>
    [HttpGet("hospital/export")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> HospitalExport([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken)
    {
        var result = await duty.HospitalExcelAsync(year, month, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Lịch trực của tôi trong tháng (các lịch đã duyệt).</summary>
    [HttpGet("me")]
    public async Task<IActionResult> Me([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.MyMonthAsync(year, month, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề nghị đổi trực của tháng: của tôi; Phòng KHTH: mọi đề nghị.</summary>
    [HttpGet("swaps")]
    public async Task<IActionResult> Swaps([FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.ListSwapsAsync(year, month, cancellationToken).ConfigureAwait(false));

    [HttpPost("swaps")]
    public async Task<IActionResult> CreateSwap([FromBody] DutySwapCreateRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.CreateSwapAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người được đề nghị đồng ý đổi trực.</summary>
    [HttpPost("swaps/{id:guid}/accept")]
    public async Task<IActionResult> AcceptSwap(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.AcceptSwapAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Người được đề nghị không đồng ý (ý kiến không bắt buộc).</summary>
    [HttpPost("swaps/{id:guid}/decline")]
    public async Task<IActionResult> DeclineSwap(Guid id, [FromBody] DutySwapNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.DeclineSwapAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người đề nghị rút đề nghị còn chờ.</summary>
    [HttpPost("swaps/{id:guid}/cancel")]
    public async Task<IActionResult> CancelSwap(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.CancelSwapAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng KHTH duyệt đổi trực: lịch đổi theo.</summary>
    [HttpPost("swaps/{id:guid}/approve")]
    public async Task<IActionResult> ApproveSwap(Guid id, [FromBody] DutySwapNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.ApproveSwapAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phòng KHTH không duyệt đổi trực (ghi lý do).</summary>
    [HttpPost("swaps/{id:guid}/reject")]
    public async Task<IActionResult> RejectSwap(Guid id, [FromBody] DutySwapNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.RejectSwapAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Số việc cần chú ý về lịch trực trên menu.</summary>
    [HttpGet("counts")]
    public async Task<IActionResult> Counts(CancellationToken cancellationToken) =>
        this.ToActionResult(await duty.CountsAsync(cancellationToken).ConfigureAwait(false));
}
