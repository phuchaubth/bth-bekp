using Consent.Api.Infrastructure;
using Consent.Application.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Thông báo đẩy về điện thoại (quyết định 98): mỗi người tự bật trên điện thoại của mình và chọn loại thông báo. Chỉ tài khoản nhân viên
/// (không phải kiosk, màn hình) mới đăng ký được; mỗi người chỉ thấy, sửa, gỡ điện thoại của chính mình.
/// </summary>
[ApiController]
[Route("api/v1/push")]
[Produces("application/json")]
public sealed class PushController(PushSubscriptionService push) : ControllerBase
{
    /// <summary>Máy chủ đã bật thông báo đẩy chưa, khóa công khai VAPID để trình duyệt đăng ký, các điện thoại đã bật của tôi.</summary>
    [HttpGet]
    public async Task<IActionResult> GetStatus(CancellationToken cancellationToken) =>
        this.ToActionResult(await push.GetStatusAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Bật thông báo trên điện thoại này (gửi địa chỉ nhận và khóa của trình duyệt), kèm các loại muốn nhận.</summary>
    [HttpPost("subscriptions")]
    public async Task<IActionResult> Subscribe(PushSubscribeRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await push.SubscribeAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đổi loại thông báo nhận trên một điện thoại (kết quả nguy cấp luôn nhận).</summary>
    [HttpPut("subscriptions/topics")]
    public async Task<IActionResult> UpdateTopics(PushTopicsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await push.UpdateTopicsAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Tắt thông báo trên một điện thoại (cũng gọi khi đăng xuất). Gọi lại nhiều lần không lỗi.</summary>
    [HttpPost("subscriptions/remove")]
    public async Task<IActionResult> Unsubscribe(PushEndpointRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await push.UnsubscribeAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Gửi thử một thông báo tới điện thoại này và cho biết kết quả (đã gửi, điện thoại đã gỡ, lỗi).</summary>
    [HttpPost("subscriptions/test")]
    public async Task<IActionResult> Test(PushEndpointRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await push.TestAsync(request, cancellationToken).ConfigureAwait(false));
}
