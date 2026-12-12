using Consent.Api.Infrastructure;
using Consent.Application.SampleRegistrations;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118): tài khoản đơn vị lập, sửa, thu hồi phiếu của
/// đơn vị mình trước khi gửi mẫu; bệnh viện xem theo đơn vị, xuất Excel, danh sách PDF, in PDF theo mẫu. Quyền và phạm vi đơn vị do
/// nghiệp vụ kiểm tra. Việc chỉ của bệnh viện (tra phiếu theo số, nhận mẫu, hủy nhận mẫu) ở <see cref="SampleReceiptsController"/>.
/// </summary>
[ApiController]
[Route("api/v1/sample-registrations")]
[Produces("application/json")]
[AllowSampleUnit]
public sealed class SampleRegistrationsController(SampleRegistrationService registrations) : ControllerBase
{
    /// <summary>
    /// Việc tài khoản đang đăng nhập làm được (lập phiếu, xem mọi đơn vị, nhận mẫu, quản lý), đơn vị của tài khoản đơn vị, hạn nhận
    /// mẫu đang đặt.
    /// </summary>
    [HttpGet("context")]
    public async Task<IActionResult> Context(CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.GetContextAsync(cancellationToken).ConfigureAwait(false));

    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] SampleRegistrationQuery query, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.SearchAsync(query, cancellationToken).ConfigureAwait(false));

    /// <summary>Excel danh sách theo bộ lọc (đủ 12 mục, xếp theo đơn vị rồi giờ lập).</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        var result = await registrations.ExportAsync(query, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>Danh sách PDF theo bộ lọc (A4 ngang, mỗi đơn vị gửi mẫu một bảng; quyết định 119).</summary>
    [HttpGet("export-pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        var result = await registrations.ExportPdfAsync(query, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    /// <summary>PDF các phiếu khớp bộ lọc, mỗi phiếu một trang theo mẫu.</summary>
    [HttpGet("pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> PrintMany([FromQuery] SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        var result = await registrations.PrintManyAsync(query, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.GetAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpGet("{id:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Print(Guid id, CancellationToken cancellationToken)
    {
        var result = await registrations.PrintAsync(id, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, file => File(file.Content, file.ContentType, file.FileName));
    }

    [HttpPost]
    public async Task<IActionResult> Create(SaveSampleRegistrationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, SaveSampleRegistrationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Thu hồi phiếu, có lý do (đường dẫn giữ tên như quyết định 118).</summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelSampleRegistrationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));
}

/// <summary>
/// Bệnh viện nhận mẫu theo phiếu đăng ký (quyết định 119): tra phiếu theo số ghi kèm mẫu, ghi nhận mẫu (quyền
/// <c>samples.receive</c>), hủy nhận mẫu ghi nhầm (quyền <c>samples.manage</c>); nghiệp vụ kiểm tra quyền. Không gắn
/// <see cref="AllowSampleUnitAttribute"/>: tài khoản đơn vị gửi mẫu bị từ chối ở mọi endpoint này.
/// </summary>
[ApiController]
[Route("api/v1/sample-registrations")]
[Produces("application/json")]
public sealed class SampleReceiptsController(SampleRegistrationService registrations) : ControllerBase
{
    /// <summary>Chi tiết phiếu theo số phiếu (đủ số, hoặc chỉ số thứ tự ở cuối), để đối chiếu trước khi nhận mẫu.</summary>
    [HttpGet("by-number")]
    public async Task<IActionResult> ByNumber([FromQuery] string? number, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.GetByNumberAsync(number, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/receive")]
    public async Task<IActionResult> Receive(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.ReceiveAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/undo-receive")]
    public async Task<IActionResult> UndoReceive(Guid id, UndoSampleReceiptRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.UndoReceiveAsync(id, request, cancellationToken).ConfigureAwait(false));
}

/// <summary>
/// Tham số gửi mẫu cận lâm sàng (quyết định 119): hạn nhận mẫu. Bệnh viện xem; sửa cần quyền <c>samples.manage</c>, nghiệp vụ kiểm
/// tra.
/// </summary>
[ApiController]
[Route("api/v1/sample-settings")]
[Produces("application/json")]
public sealed class SampleSettingsController(SampleSettingsService settings) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.GetAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut]
    public async Task<IActionResult> Update(SaveSampleSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));
}

/// <summary>Danh mục đơn vị gửi mẫu (quyết định 118); quản lý cần quyền <c>samples.manage</c>, nghiệp vụ kiểm tra.</summary>
[ApiController]
[Route("api/v1/sample-units")]
[Produces("application/json")]
public sealed class SampleUnitsController(SampleUnitService units) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        this.ToActionResult(await units.ListAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost]
    public async Task<IActionResult> Create(SaveSampleUnitRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await units.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, SaveSampleUnitRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await units.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false));
}
