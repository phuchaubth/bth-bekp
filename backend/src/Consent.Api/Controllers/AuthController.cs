using Consent.Api.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Application.Settings;
using Consent.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Consent.Api.Controllers;

/// <summary>Phản hồi đăng nhập/làm mới. Refresh token không nằm trong body mà trong cookie HttpOnly.</summary>
public sealed record AuthResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAtUtc, CurrentUserDto User)
{
    public static AuthResponse From(AuthSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new AuthResponse(session.AccessToken, session.AccessTokenExpiresAtUtc, session.User);
    }
}

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(
    AuthService auth, RemoteAccessRequestService remoteAccess, ICurrentUser currentUser, IHostEnvironment environment) : ControllerBase
{
    /// <summary>Đăng nhập bằng tên đăng nhập và mật khẩu.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [AllowDuringMaintenance]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.LoginAsync(request, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, StartSession);
    }

    /// <summary>
    /// Gửi yêu cầu dùng phần mềm từ ngoài mạng bệnh viện (quyết định 92). Trả lời như nhau dù tên đăng nhập, mật khẩu đúng hay sai;
    /// chỉ ghi yêu cầu khi đúng. Quản trị duyệt ở Cấu hình hệ thống.
    /// </summary>
    [HttpPost("remote-access-requests")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> RequestRemoteAccess(SubmitRemoteAccessRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await remoteAccess.SubmitAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Làm mới access token bằng refresh token trong cookie (xoay vòng refresh token).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [AllowDuringMaintenance]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [RequireRequestedWithHeader]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var result = await auth.RefreshAsync(RefreshTokenCookie.Read(HttpContext), cancellationToken).ConfigureAwait(false);
        // Giữ cookie khi phiên vừa được làm mới ở nơi khác hoặc khi đang bảo trì (quyết định 53: tắt bảo trì là làm tiếp được).
        if (result.IsFailure && result.Error != AuthErrors.RefreshSuperseded && result.Error!.Type != ErrorType.Unavailable)
        {
            RefreshTokenCookie.Clear(HttpContext, environment);
        }

        return this.ToActionResult(result, StartSession);
    }

    /// <summary>Đăng xuất: thu hồi refresh token của thiết bị hiện tại và xóa cookie.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [AllowDuringMaintenance]
    [RequireRequestedWithHeader]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await auth.LogoutAsync(RefreshTokenCookie.Read(HttpContext), cancellationToken).ConfigureAwait(false);
        RefreshTokenCookie.Clear(HttpContext, environment);
        return NoContent();
    }

    /// <summary>Thông tin người dùng đang đăng nhập, gồm vai trò và quyền.</summary>
    [HttpGet("me")]
    [Authorize]
    [AllowSampleUnit]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var result = await auth.GetCurrentUserAsync(currentUser.UserId!.Value, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result);
    }

    /// <summary>Đổi mật khẩu của chính mình. Các phiên đăng nhập khác bị thu hồi.</summary>
    [HttpPost("change-password")]
    [Authorize]
    [AllowSampleUnit]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.ChangePasswordAsync(currentUser.UserId!.Value, request, cancellationToken).ConfigureAwait(false);
        return this.ToActionResult(result, StartSession);
    }

    private OkObjectResult StartSession(AuthSession session)
    {
        RefreshTokenCookie.Write(HttpContext, session.RefreshToken, session.RefreshTokenExpiresAtUtc, environment);
        return Ok(AuthResponse.From(session));
    }
}
