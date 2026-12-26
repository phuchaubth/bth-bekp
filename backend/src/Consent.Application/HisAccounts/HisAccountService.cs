using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Shared;

namespace Consent.Application.HisAccounts;

public sealed record HisAccountPermissionsRequest(string? AccountName);

/// <summary>
/// Kiểm soát tài khoản HIS (quyết định 149): xem danh sách tài khoản và quyền của từng tài khoản. Chỉ đọc, không lưu gì từ HIS vào phần
/// mềm; mỗi lần xem quyền được ghi nhật ký (ai xem tài khoản nào).
/// </summary>
public sealed class HisAccountService(
    IHisAccountSource source,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock)
{
    public const int MaxAccountNameLength = 100;

    public async Task<Result<IReadOnlyList<ExternalHisAccount>>> ListAsync(CancellationToken cancellationToken)
    {
        var result = await source.ListAsync(cancellationToken).ConfigureAwait(false);
        return result.Status == HisAccountSourceStatus.Found
            ? Result<IReadOnlyList<ExternalHisAccount>>.Success([.. result.Items.OrderBy(a => a.AccountName, StringComparer.OrdinalIgnoreCase)])
            : Result<IReadOnlyList<ExternalHisAccount>>.Failure(ErrorOf(result.Status));
    }

    public async Task<Result<IReadOnlyList<ExternalHisPermissionTable>>> GetPermissionsAsync(
        HisAccountPermissionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var accountName = request.AccountName?.Trim();
        if (string.IsNullOrEmpty(accountName) || accountName.Length > MaxAccountNameLength)
        {
            return Error.ValidationField("accountName", $"Nhập tên tài khoản HIS (tối đa {MaxAccountNameLength} ký tự).");
        }

        var result = await source.GetPermissionsAsync(accountName, cancellationToken).ConfigureAwait(false);
        if (result.Status != HisAccountSourceStatus.Found)
        {
            return Result<IReadOnlyList<ExternalHisPermissionTable>>.Failure(ErrorOf(result.Status));
        }

        auditLogs.Add(AuditLog.Create(
            clock.UtcNow,
            "HisAccounts.PermissionsViewed",
            new AuditActor(currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId),
            "HisAccount",
            accountName,
            JsonSerializer.Serialize(new { tables = result.Items.Count })));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<ExternalHisPermissionTable>>.Success(result.Items);
    }

    private static Error ErrorOf(HisAccountSourceStatus status) => status switch
    {
        HisAccountSourceStatus.Disabled => Error.BusinessRule(
            "his_accounts.disabled", "Chưa kết nối HIS qua API thông tin người bệnh: liên hệ phòng CNTT."),
        HisAccountSourceStatus.NotConfigured => Error.BusinessRule(
            "his_accounts.not_configured",
            "API thông tin người bệnh chưa cấu hình phần tài khoản HIS (PatientInfo__HisAccount…) hoặc còn bản cũ: liên hệ phòng CNTT."),
        _ => Error.BusinessRule("his_accounts.unavailable", "Không đọc được tài khoản HIS (API hoặc CSDL bệnh viện không trả lời). Thử lại sau."),
    };
}
