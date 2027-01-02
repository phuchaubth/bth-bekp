using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <param name="Target">HIS đang nối tới; <c>null</c> khi máy chủ chưa cấu hình.</param>
/// <param name="Enabled">Việc đẩy PDF lên HIS đang bật.</param>
/// <param name="EmployeeName">Họ tên nhân viên HIS trả về; <c>null</c> khi chưa liên kết hoặc HIS không trả họ tên.</param>
/// <param name="WaitingForms">Số phiếu mình đã ký mà phần mềm chưa tự gửi được vì mình chưa liên kết (quyết định 206).</param>
public sealed record HisAccountLinkDto(
    EmrTarget? Target,
    bool Enabled,
    bool Linked,
    string? EmployeeId,
    string? EmployeeName,
    DateTimeOffset? LinkedAtUtc,
    int WaitingForms);

/// <summary>Tài khoản HIS của chính người dùng; mật khẩu chỉ dùng để HIS xác nhận lần này, không lưu.</summary>
public sealed record LinkHisAccountRequest(string? Username, string? Password)
{
    public const int UsernameMaxLength = 100;
    public const int PasswordMaxLength = 200;

    /// <summary>Không in tên đăng nhập, mật khẩu khi ghi nhật ký hay báo lỗi.</summary>
    public override string ToString() => nameof(LinkHisAccountRequest);
}

/// <summary>
/// Nhân viên liên kết tài khoản HIS của mình một lần (quyết định 196) để PDF mình gửi, hoặc phần mềm tự gửi sau khi mình ký, đứng đúng tên mình. HIS xác nhận tài khoản,
/// mật khẩu; phần mềm chỉ giữ mã nhân viên và họ tên HIS trả về. Mỗi người chỉ xem, đổi, bỏ được liên kết của chính mình.
/// </summary>
public sealed class HisAccountLinkService(
    IEmrGateway gateway,
    IEmrRepository emr,
    EmrSettingsService settings,
    EmrAutoForms autoForms,
    IAuditLogRepository auditLogs,
    IRequestContext requestContext,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    private static readonly Error Rejected = Error.ValidationField("password", "HIS báo sai tài khoản hoặc mật khẩu.");

    private static Error Unavailable(string? reason) => Error.BusinessRule(
        "emr.his_unavailable",
        $"Không xác thực được với HIS{EmrReason.InBrackets(reason)}. Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.");

    private Guid UserId => currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");

    public async Task<HisAccountLinkDto> GetAsync(CancellationToken cancellationToken) =>
        await DescribeAsync(
            gateway.Target is { } target ? await emr.GetLinkAsync(target, UserId, cancellationToken).ConfigureAwait(false) : null,
            cancellationToken).ConfigureAwait(false);

    public async Task<Result<HisAccountLinkDto>> LinkAsync(LinkHisAccountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gateway.Target is not { } target)
        {
            return EmrSettingsService.NotConfigured;
        }

        var username = request.Username?.Trim();
        if (string.IsNullOrEmpty(username) || username.Length > LinkHisAccountRequest.UsernameMaxLength)
        {
            return Error.ValidationField("username", "Nhập tài khoản HIS.");
        }

        if (string.IsNullOrEmpty(request.Password) || request.Password.Length > LinkHisAccountRequest.PasswordMaxLength)
        {
            return Error.ValidationField("password", "Nhập mật khẩu HIS.");
        }

        var login = await gateway.LoginAsync(username, request.Password, cancellationToken).ConfigureAwait(false);
        if (login.Status == HisLoginStatus.Rejected)
        {
            // Không ghi tên đăng nhập: người dùng có thể gõ nhầm mật khẩu vào ô này.
            Audit(AuditActions.HisAccountLinkRejected);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Rejected;
        }

        if (login.Status != HisLoginStatus.Success || login.EmployeeId is null)
        {
            return Unavailable(login.Reason);
        }

        var link = await emr.GetLinkAsync(target, UserId, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            link = HisAccountLink.Create(target, UserId, login.EmployeeId, login.EmployeeName, clock.UtcNow);
            emr.Add(link);
        }
        else
        {
            link.Change(login.EmployeeId, login.EmployeeName, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DescribeAsync(link, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HisAccountLinkDto> UnlinkAsync(CancellationToken cancellationToken)
    {
        if (gateway.Target is { } target
            && await emr.GetLinkAsync(target, UserId, cancellationToken).ConfigureAwait(false) is { } link)
        {
            emr.Remove(link);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return await DescribeAsync(null, cancellationToken).ConfigureAwait(false);
    }

    private void Audit(string action) => auditLogs.Add(AuditLog.Create(
        clock.UtcNow,
        action,
        new AuditActor(currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId),
        nameof(User),
        UserId.ToString()));

    private async Task<HisAccountLinkDto> DescribeAsync(HisAccountLink? link, CancellationToken cancellationToken)
    {
        var waiting = link is null && await autoForms.CurrentAsync(cancellationToken).ConfigureAwait(false) is { } current
            ? await emr.CountAwaitingLinkAsync(current.Search, UserId, cancellationToken).ConfigureAwait(false)
            : 0;
        return new HisAccountLinkDto(
            gateway.Target,
            await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false),
            link is not null,
            link?.EmployeeId,
            link?.EmployeeName,
            link?.LinkedAtUtc,
            waiting);
    }
}
