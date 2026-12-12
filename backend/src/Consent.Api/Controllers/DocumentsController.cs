using Consent.Api.Infrastructure;
using Consent.Application.Documents;
using Consent.Domain.Documents;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Trình ký văn bản (quyết định 93): giao soạn, lập hồ sơ, trình ký theo thứ tự người ký do người soạn chọn, đồng ý, trả lại, rút, ban hành,
/// hủy; file bản thảo, bản đã ký, bản ban hành (tải lên từng phần dưới 1 MB); nhật ký các mốc thời gian. Quyền chi tiết (người giao, người
/// soạn, người ký đang giữ lượt, văn thư, người theo dõi) do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/documents")]
[Produces("application/json")]
public sealed class DocumentsController(DocService documents) : ControllerBase
{
    /// <summary>Số hồ sơ chờ tôi xử lý và việc tôi được làm trong phân hệ.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.SummaryAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Danh sách hồ sơ theo hộp (<c>Todo</c>, <c>Mine</c>, <c>Assigned</c>, <c>Signing</c>, <c>All</c>), lọc trạng thái, chữ tìm.</summary>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] DocBox box, [FromQuery] DocStatus? status, [FromQuery] string? text, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.ListAsync(box, status, text, cancellationToken).ConfigureAwait(false));

    /// <summary>Tìm người soạn, người ký.</summary>
    [HttpGet("people")]
    public async Task<IActionResult> People([FromQuery] string? text, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.SearchPeopleAsync(text, cancellationToken).ConfigureAwait(false));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.GetAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Lập hồ sơ trình ký (tự soạn) hoặc giao một nhân viên soạn.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(SaveDocRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, SaveDocRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.EditAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người soạn nhận việc được giao.</summary>
    [HttpPost("{id:guid}/accept")]
    public async Task<IActionResult> Accept(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.AcceptAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Trình ký: chọn người ký theo thứ tự.</summary>
    [HttpPost("{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, SubmitDocRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.SubmitAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người đang giữ lượt đồng ý.</summary>
    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, DocNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.ApproveAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người đang giữ lượt trả lại (bắt buộc ghi ý kiến).</summary>
    [HttpPost("{id:guid}/return")]
    public async Task<IActionResult> Return(Guid id, DocNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.ReturnAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người soạn rút hồ sơ đang trình.</summary>
    [HttpPost("{id:guid}/withdraw")]
    public async Task<IActionResult> Withdraw(Guid id, DocNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.WithdrawAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Văn thư ban hành: số, ngày văn bản.</summary>
    [HttpPost("{id:guid}/issue")]
    public async Task<IActionResult> Issue(Guid id, IssueDocRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.IssueAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người giao (hoặc người soạn tự lập) hủy hồ sơ chưa ban hành.</summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, DocNoteRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Bắt đầu tải một file (bản thảo, bản đã ký của một bước, bản ban hành).</summary>
    [HttpPost("{id:guid}/uploads")]
    public async Task<IActionResult> StartUpload(Guid id, StartDocUploadRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.StartUploadAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Gửi một phần của file (Base64, dưới 1 MB).</summary>
    [HttpPut("uploads/{uploadId:guid}/chunks/{index:int}")]
    public async Task<IActionResult> UploadChunk(Guid uploadId, int index, DocUploadChunkRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.UploadChunkAsync(uploadId, index, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Ghép các phần, kiểm tra và lưu file; trả về hồ sơ sau khi thêm file.</summary>
    [HttpPost("uploads/{uploadId:guid}/complete")]
    public async Task<IActionResult> CompleteUpload(Guid uploadId, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.CompleteUploadAsync(uploadId, cancellationToken).ConfigureAwait(false));

    [HttpGet("files/{fileId:guid}")]
    public async Task<IActionResult> DownloadFile(Guid fileId, CancellationToken cancellationToken)
    {
        var result = await documents.DownloadFileAsync(fileId, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    [HttpDelete("files/{fileId:guid}")]
    public async Task<IActionResult> DeleteFile(Guid fileId, CancellationToken cancellationToken) =>
        this.ToActionResult(await documents.DeleteFileAsync(fileId, cancellationToken).ConfigureAwait(false));
}
