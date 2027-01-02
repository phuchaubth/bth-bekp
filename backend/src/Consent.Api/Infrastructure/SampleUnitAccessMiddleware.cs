using System.Security.Claims;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Infrastructure.Security;
using Consent.Shared;
using Microsoft.AspNetCore.Authorization;

namespace Consent.Api.Infrastructure;

/// <summary>
/// Endpoint mà tài khoản đơn vị gửi mẫu (quyết định 118) được gọi: phân hệ gửi mẫu và những gì phiên làm việc cần (thông tin tài
/// khoản, đổi mật khẩu, các tính năng đang bật). Endpoint không cần đăng nhập (đăng nhập, làm mới phiên, đăng xuất, logo, nhãn môi
/// trường, trạng thái bảo trì) không cần gắn.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowSampleUnitAttribute : Attribute;

/// <summary>
/// Tài khoản đơn vị gửi mẫu (quyền <see cref="Permissions.SamplesRegister"/>, quyết định 118) là người ngoài bệnh viện, đăng nhập từ
/// internet: mặc định bị từ chối (403, mã <see cref="ErrorCode"/>) ở mọi endpoint cần đăng nhập, trừ endpoint gắn
/// <see cref="AllowSampleUnitAttribute"/>. Nhờ vậy endpoint của các phân hệ khác, kể cả endpoint thêm sau này và endpoint để dịch
/// vụ tự kiểm tra quyền, không mở cho người ngoài. Chạy sau xác thực (đã biết vai trò, quyền trong token), trước phân quyền.
/// </summary>
internal sealed class SampleUnitAccessMiddleware(RequestDelegate next)
{
    public const string ErrorCode = "samples.unit_scope";

    public const string Message = "Tài khoản đơn vị gửi mẫu chỉ dùng được phần Gửi mẫu cận lâm sàng.";

    /// <summary>
    /// Token của tài khoản đơn vị gửi mẫu: có quyền lập phiếu gửi mẫu, hoặc mang vai trò Đơn vị gửi mẫu CLS. Tài khoản còn phải đổi
    /// mật khẩu tạm chưa có quyền nào trong token, nhận ra bằng vai trò (tài khoản đơn vị chỉ có một vai trò này): lúc đó cũng chỉ gọi
    /// được các endpoint được phép.
    /// </summary>
    public static bool IsSampleUnitAccount(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.HasClaim(AppClaimTypes.Permission, Permissions.SamplesRegister)
            || user.HasClaim(AppClaimTypes.Role, SystemRoles.SampleUnit);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!IsSampleUnitAccount(context.User)
            || context.GetEndpoint() is not { } endpoint
            || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
            || endpoint.Metadata.GetMetadata<AllowSampleUnitAttribute>() is not null)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var details = ProblemDetailsMapping.ToProblemDetails(Error.Forbidden(ErrorCode, Message), context);
        await TypedResults.Problem(details).ExecuteAsync(context).ConfigureAwait(false);
    }
}
