using System.Collections.Concurrent;
using Consent.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Consent.Api.Authorization;

/// <summary>Token phiên ký: scheme xác thực và policy riêng cho chế độ ký trên điện thoại.</summary>
public static class SigningSession
{
    public const string AuthenticationScheme = "SigningSession";

    public const string PolicyName = "signing-session";
}

/// <summary>
/// Yêu cầu người dùng có quyền (permission) cụ thể. Ví dụ: <c>[HasPermission(Permissions.UsersManage)]</c>. Ghi nhiều quyền trong một
/// attribute thì có <b>một trong các quyền</b> là đủ; ghi nhiều attribute thì phải có đủ các quyền.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(params string[] anyOf)
    : AuthorizeAttribute(PermissionPolicyProvider.PolicyPrefix + string.Join(PermissionPolicyProvider.Separator, anyOf))
{
    public IReadOnlyList<string> AnyOf { get; } = anyOf;
}

/// <summary>
/// Tạo policy động "perm:&lt;mã quyền&gt;[,&lt;mã quyền&gt;…]" = đã đăng nhập + có claim của một trong các quyền đó trong access token.
/// </summary>
internal sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : IAuthorizationPolicyProvider
{
    public const string PolicyPrefix = "perm:";

    public const char Separator = ',';

    private readonly DefaultAuthorizationPolicyProvider _defaultProvider = new(options);
    private readonly ConcurrentDictionary<string, AuthorizationPolicy> _cache = new(StringComparer.Ordinal);

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _defaultProvider.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _defaultProvider.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        ArgumentNullException.ThrowIfNull(policyName);
        if (!policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
        {
            return _defaultProvider.GetPolicyAsync(policyName);
        }

        var policy = _cache.GetOrAdd(policyName, static name => new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(AppClaimTypes.Permission, name[PolicyPrefix.Length..].Split(Separator))
            .Build());
        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}
