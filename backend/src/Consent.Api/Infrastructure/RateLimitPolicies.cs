using System.Threading.RateLimiting;
using Consent.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Consent.Api.Infrastructure;

/// <summary>Cấu hình giới hạn tần suất (mục <c>RateLimiting</c>).</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Số lần đăng nhập/đổi mật khẩu tối đa mỗi địa chỉ IP trong một cửa sổ thời gian.</summary>
    public int AuthPermitLimit { get; set; } = 10;

    /// <summary>Số lần làm mới phiên tối đa mỗi địa chỉ IP trong một cửa sổ thời gian.</summary>
    public int RefreshPermitLimit { get; set; } = 30;

    /// <summary>Số lần xuất dữ liệu tối đa của mỗi người dùng trong một cửa sổ thời gian (xuất file là thao tác nặng).</summary>
    public int ExportPermitLimit { get; set; } = 10;

    /// <summary>
    /// Số lần điện thoại mở mã ký (quyết định 32) tối đa mỗi địa chỉ IP trong một cửa sổ thời gian. Cao hơn đăng nhập vì nhiều
    /// điện thoại dùng chung Wi-Fi của bệnh viện có thể ra cùng một địa chỉ IP; mỗi mã còn tự hủy khi sai ngày sinh 5 lần.
    /// </summary>
    public int RemoteSigningPermitLimit { get; set; } = 30;

    /// <summary>
    /// Số lần gửi lô phiếu lên EMR (quyết định 111) tối đa của mỗi người dùng trong một cửa sổ thời gian: mỗi lần gửi xác thực tài khoản
    /// HIS, giới hạn để không dò được mật khẩu HIS qua phần mềm. Giao diện gửi lần lượt từng lô nên dùng thật không chạm giới hạn.
    /// </summary>
    public int EmrSendPermitLimit { get; set; } = 12;

    public int WindowSeconds { get; set; } = 60;
}

internal static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Refresh = "refresh";
    public const string Export = "export";
    public const string RemoteSigning = "remote-signing";
    public const string EmrSend = "emr-send";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new RateLimitingOptions();
        var window = TimeSpan.FromSeconds(Math.Max(1, options.WindowSeconds));

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(Auth, context => FixedWindowByIp(context, options.AuthPermitLimit, window));
            limiter.AddPolicy(Refresh, context => FixedWindowByIp(context, options.RefreshPermitLimit, window));
            limiter.AddPolicy(Export, context => FixedWindowByUser(context, options.ExportPermitLimit, window));
            limiter.AddPolicy(RemoteSigning, context => FixedWindowByIp(context, options.RemoteSigningPermitLimit, window));
            limiter.AddPolicy(EmrSend, context => FixedWindowByUser(context, options.EmrSendPermitLimit, window));
            limiter.OnRejected = async (rejected, cancellationToken) =>
            {
                var http = rejected.HttpContext;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                var problemDetailsService = http.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problemDetailsService.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = ProblemDetailsMapping.VietnameseTitle(StatusCodes.Status429TooManyRequests),
                        Extensions = { ["code"] = "rate_limited" },
                    },
                }).ConfigureAwait(false);
            };
        });

        return services;
    }

    private static RateLimitPartition<string> FixedWindowByIp(HttpContext context, int permitLimit, TimeSpan window) =>
        FixedWindow("ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"), permitLimit, window);

    /// <summary>Theo người dùng đã đăng nhập (nhiều máy trong bệnh viện có thể dùng chung một địa chỉ IP); chưa đăng nhập thì theo IP.</summary>
    private static RateLimitPartition<string> FixedWindowByUser(HttpContext context, int permitLimit, TimeSpan window) =>
        context.User.FindFirst(AppClaimTypes.Subject)?.Value is { Length: > 0 } userId
            ? FixedWindow("user:" + userId, permitLimit, window)
            : FixedWindowByIp(context, permitLimit, window);

    private static RateLimitPartition<string> FixedWindow(string key, int permitLimit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, permitLimit),
                Window = window,
                QueueLimit = 0,
            });
}
