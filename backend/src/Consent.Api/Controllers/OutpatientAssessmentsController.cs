using Consent.Api.Infrastructure;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.OutpatientAssessments;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Phiếu sàng lọc và nhận định ban đầu ngoại trú (QT-KNGT/BM10): phiếu dành cho điều dưỡng (quyết định 137) và dành cho bác sĩ
/// (quyết định 165, cùng API, <c>kind</c> = <c>Doctor</c>). Phiếu điều dưỡng: điều dưỡng lập sau khi người
/// bệnh đã được tiếp nhận (mỗi lượt tiếp nhận một phiếu), lưu nháp, ký hoàn tất, mở lại kèm lý do; xem và in PDF. Quyền
/// (<c>assessments.record</c>, <c>assessments.record_doctor</c>, <c>assessments.read</c>) và phạm vi khoa do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/outpatient-assessments")]
[Produces("application/json")]
public sealed class OutpatientAssessmentsController(OutpatientAssessmentService assessments) : ControllerBase
{
    /// <summary>Việc tài khoản đang đăng nhập làm được, và bệnh viện có đang bắt buộc gắn lượt tiếp nhận hay không.</summary>
    [HttpGet("context")]
    public async Task<IActionResult> Context(CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.GetContextAsync(cancellationToken).ConfigureAwait(false));

    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] OutpatientAssessmentQuery query, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.SearchAsync(query, cancellationToken).ConfigureAwait(false));

    /// <summary>Lượt tiếp nhận của người bệnh trong ngày (mặc định hôm nay) để chọn khi lập phiếu.</summary>
    [HttpGet("encounters")]
    public async Task<IActionResult> Encounters(
        [FromQuery] Guid patientId, [FromQuery] DateOnly? date, [FromQuery] OutpatientAssessmentKind? kind, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await assessments.ListEncountersAsync(patientId, date, kind ?? OutpatientAssessmentKind.Nurse, cancellationToken).ConfigureAwait(false));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await assessments.GetAsync(id, cancellationToken).ConfigureAwait(false));
    }

    [HttpGet("{id:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Print(Guid id, CancellationToken cancellationToken)
    {
        var result = await assessments.PrintAsync(id, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, "application/pdf", file.FileName));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateOutpatientAssessmentRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Lưu nháp nội dung phiếu.</summary>
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Save(Guid id, SaveOutpatientAssessmentRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.SaveAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Điều dưỡng ký hoàn tất (chữ ký mẫu đã lưu hoặc ký tay trên màn hình).</summary>
    [HttpPost("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CompleteOutpatientAssessmentRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.CompleteAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Mở lại phiếu đã hoàn tất để sửa, kèm lý do.</summary>
    [HttpPost("{id:guid}/reopen")]
    public async Task<IActionResult> Reopen(Guid id, ReopenOutpatientAssessmentRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.ReopenAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Xóa phiếu nháp lập nhầm.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessments.DeleteAsync(id, cancellationToken).ConfigureAwait(false));
}
