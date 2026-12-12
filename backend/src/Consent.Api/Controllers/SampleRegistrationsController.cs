using Consent.Api.Infrastructure;
using Consent.Application.SampleRegistrations;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118): tài khoản đơn vị lập, sửa phiếu của đơn vị
/// mình trước khi gửi mẫu; bệnh viện xem theo đơn vị, xuất Excel, in PDF theo mẫu. Quyền và phạm vi đơn vị do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/sample-registrations")]
[Produces("application/json")]
[AllowSampleUnit]
public sealed class SampleRegistrationsController(SampleRegistrationService registrations) : ControllerBase
{
    /// <summary>Việc tài khoản đang đăng nhập làm được (lập phiếu, xem mọi đơn vị, quản lý) và đơn vị của tài khoản đơn vị.</summary>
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

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelSampleRegistrationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await registrations.CancelAsync(id, request, cancellationToken).ConfigureAwait(false));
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
