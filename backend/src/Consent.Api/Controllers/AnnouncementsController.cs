using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Announcements;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Thông báo toàn hệ thống dạng hộp thoại (quyết định 144): người quản lý soạn, đăng, dừng; mọi nhân viên đọc thông báo đang hiện.
/// Tài khoản đơn vị gửi mẫu (người ngoài bệnh viện) không gọi được các endpoint này.
/// </summary>
[ApiController]
[Route("api/v1/announcements")]
[Produces("application/json")]
public sealed class AnnouncementsController(AnnouncementService announcements) : ControllerBase
{
    /// <summary>Thông báo đang hiện mà người đang đăng nhập chưa bấm "Đã hiểu".</summary>
    [HttpGet("active")]
    public async Task<IActionResult> Active(CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.ActiveAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Đã đọc: không hiện lại cho người này.</summary>
    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Acknowledge(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.AcknowledgeAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Hình trong thông báo.</summary>
    [HttpGet("images/{id:guid}")]
    [Produces("image/png", "image/jpeg")]
    public async Task<IActionResult> Image(Guid id, CancellationToken cancellationToken)
    {
        var result = await announcements.ImageAsync(id, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, image => File(image.Content, image.ContentType));
    }

    [HttpGet]
    [HasPermission(Permissions.AnnouncementsManage)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.ListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Tải lên một hình PNG/JPG (Base64, tối đa 1 MB) để chèn vào thông báo.</summary>
    [HttpPost("images")]
    [HasPermission(Permissions.AnnouncementsManage)]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(UploadAnnouncementImageRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.UploadImageAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPost]
    [HasPermission(Permissions.AnnouncementsManage)]
    public async Task<IActionResult> Create(SaveAnnouncementRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.AnnouncementsManage)]
    public async Task<IActionResult> Update(Guid id, SaveAnnouncementRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/publish")]
    [HasPermission(Permissions.AnnouncementsManage)]
    public async Task<IActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.PublishAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpPost("{id:guid}/stop")]
    [HasPermission(Permissions.AnnouncementsManage)]
    public async Task<IActionResult> Stop(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.StopAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.AnnouncementsManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await announcements.DeleteAsync(id, cancellationToken).ConfigureAwait(false));
}
