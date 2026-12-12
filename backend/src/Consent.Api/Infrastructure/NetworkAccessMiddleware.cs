using Consent.Application.Abstractions;
using Consent.Application.Settings;
using Consent.Domain.Authorization;
using Consent.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;

namespace Consent.Api.Infrastructure;

/// <summary>
/// Giới hạn truy cập theo mạng (quyết định 80): khi quản trị bật, yêu cầu đã đăng nhập (access token hợp lệ) của tài khoản không có quyền
/// <see cref="Permissions.AccessRemote"/>, không có yêu cầu dùng từ ngoài đã duyệt còn hạn cho địa chỉ đó (quyết định 92), mà đến
/// từ ngoài các dải mạng của bệnh viện bị trả 403 (mã
/// <see cref="NetworkAccessService.ErrorCode"/>); giao diện về trang đăng nhập và báo lý do. Không đụng tới endpoint không cần đăng
/// nhập (đăng nhập, làm mới phiên, đăng xuất, nhãn môi trường, logo, trang người bệnh ký qua mã QR) và token phiên ký của người bệnh:
/// đăng nhập, làm mới phiên tự chặn tài khoản không được dùng từ ngoài. Chạy sau xác thực (đã biết quyền trong token), trước phân
/// quyền. Tài khoản đơn vị gửi mẫu (quyết định 118) là người ngoài bệnh viện: qua được cả khi còn phải đổi mật khẩu tạm (token lúc đó
/// chưa có quyền nào, nhận ra bằng vai trò), để đổi mật khẩu từ ngoài; <see cref="SampleUnitAccessMiddleware"/> chạy ngay sau giới
/// hạn tài khoản này ở các endpoint được phép.
/// </summary>
internal sealed class NetworkAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, NetworkAccessService network, ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(currentUser);
        if (context.User.Identity?.IsAuthenticated != true
            || context.GetEndpoint() is not { } endpoint
            || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
            || context.User.HasClaim(AppClaimTypes.Permission, Permissions.AccessRemote)
            || SampleUnitAccessMiddleware.IsSampleUnitAccount(context.User)
            || !await network.IsOutsideAsync(context.RequestAborted).ConfigureAwait(false)
            || (currentUser.UserId is { } userId && await network.HasGrantAsync(userId, context.RequestAborted).ConfigureAwait(false)))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var details = ProblemDetailsMapping.ToProblemDetails(NetworkAccessService.Blocked(NetworkAccessService.BlockedMessage), context);
        await TypedResults.Problem(details).ExecuteAsync(context).ConfigureAwait(false);
    }
}
