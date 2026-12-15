using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Settings;

/// <summary>Gửi yêu cầu dùng từ ngoài ở trang đăng nhập: tên đăng nhập, mật khẩu và lý do. Địa chỉ máy do máy chủ tự ghi.</summary>
public sealed record SubmitRemoteAccessRequest(string? UserName, string? Password, string? Reason);

/// <summary>Trả về như nhau dù tên đăng nhập, mật khẩu đúng hay sai: địa chỉ máy mà máy chủ thấy.</summary>
public sealed record RemoteAccessSubmitResult(string ClientAddress);

public sealed record RemoteAccessRequestDto(
    Guid Id,
    string RequesterName,
    string IpAddress,
    string Reason,
    DateTimeOffset RequestedAtUtc,
    string Status,
    string? DecidedByName,
    DateTimeOffset? DecidedAtUtc,
    string? DecisionNote,
    DateTimeOffset? ValidUntilUtc);

/// <param name="Pending">Chờ duyệt, cũ nhất trước.</param>
/// <param name="Active">Đang được dùng từ ngoài, hết hạn sớm nhất trước.</param>
/// <param name="History">Đã xử lý gần đây (không duyệt, thu hồi, hết hạn), mới nhất trước.</param>
public sealed record RemoteAccessRequestListDto(
    IReadOnlyList<RemoteAccessRequestDto> Pending,
    IReadOnlyList<RemoteAccessRequestDto> Active,
    IReadOnlyList<RemoteAccessRequestDto> History);

public sealed record ApproveRemoteAccessRequest(int Hours);

public sealed record DecideRemoteAccessRequest(string? Note);

/// <summary>
/// Yêu cầu dùng phần mềm từ ngoài mạng bệnh viện (quyết định 92). Người bị chặn ở trang đăng nhập gửi yêu cầu; quản trị (quyền Cấu
/// hình hệ thống) duyệt có thời hạn, không duyệt, hoặc thu hồi. Khi còn hạn, đúng tài khoản đó đăng nhập và dùng được từ đúng địa chỉ
/// đã gửi (<see cref="NetworkAccessService.HasGrantAsync"/>).
/// <para>
/// Gửi yêu cầu không cần đăng nhập nên: chỉ ghi yêu cầu khi tên đăng nhập và mật khẩu đúng, tài khoản còn dùng và không bị khóa; câu
/// trả lời luôn như nhau (người dò từ Internet không biết tài khoản nào có thật, mật khẩu nào đúng); sai mật khẩu ở đây không tính
/// vào số lần sai (người ngoài không khóa được tài khoản của nhân viên); mỗi tài khoản một yêu cầu chờ duyệt, cả hệ thống tối đa
/// <see cref="MaxPending"/> yêu cầu chờ duyệt.
/// </para>
/// </summary>
public sealed class RemoteAccessRequestService(
    IRemoteAccessRequestRepository requests,
    IUserRepository users,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    NetworkAccessService network,
    RemoteAccessGrantCache grantCache,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock)
{
    public const int MaxPending = 100;
    public const int HistorySize = 50;
    private const int MaxUserNameLength = 100;
    private const int MaxPasswordLength = 200;

    private static readonly JsonSerializerOptions AuditJson = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    private static string? s_dummyPasswordHash;

    public async Task<Result<RemoteAccessSubmitResult>> SubmitAsync(SubmitRemoteAccessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var userName = (request.UserName ?? string.Empty).Trim();
        var password = request.Password ?? string.Empty;
        var reason = (request.Reason ?? string.Empty).Trim();
        if (userName.Length is 0 or > MaxUserNameLength)
        {
            errors["userName"] = ["Nhập tên đăng nhập."];
        }

        if (password.Length is 0 or > MaxPasswordLength)
        {
            errors["password"] = ["Nhập mật khẩu."];
        }

        if (reason.Length is 0 or > RemoteAccessRequest.ReasonMaxLength)
        {
            errors["reason"] = [$"Nhập lý do (tối đa {RemoteAccessRequest.ReasonMaxLength} ký tự)."];
        }

        if (errors.Count > 0)
        {
            return Error.Validation("validation", "Dữ liệu không hợp lệ.", errors);
        }

        if (!await network.IsOutsideAsync(cancellationToken).ConfigureAwait(false))
        {
            return Error.BusinessRule(
                "remote_access.not_outside",
                "Máy bạn đang dùng không bị giới hạn theo mạng: đăng nhập như bình thường, không cần gửi yêu cầu.");
        }

        if (RemoteAccessGrant.Key(network.ClientAddress()) is not { } client)
        {
            return Error.BusinessRule(
                "remote_access.unknown_address", "Máy chủ không biết địa chỉ máy bạn đang dùng nên chưa nhận được yêu cầu. Báo quản trị hệ thống.");
        }

        var now = clock.UtcNow;
        var user = await users.GetByUserNameAsync(User.NormalizeUserName(userName), cancellationToken).ConfigureAwait(false);
        var usable = user is { IsDeleted: false, IsActive: true } && !user.IsLockedOut(now);

        // Luôn băm một lần để thời gian phản hồi không cho biết tài khoản có thật hay không.
        var verified = passwordHasher.Verify(usable ? user!.PasswordHash : GetDummyPasswordHash(), password) != PasswordVerification.Failed;
        if (!usable || !verified)
        {
            AddAudit(AuditActions.RemoteAccessRequestFailed, user?.Id, user?.UserName ?? userName, null, new { ipAddress = client });
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new RemoteAccessSubmitResult(client);
        }

        // Đã được dùng từ địa chỉ này rồi (vừa được duyệt): không cần yêu cầu mới.
        if (!await network.HasGrantAsync(user!.Id, cancellationToken).ConfigureAwait(false))
        {
            var pending = await requests.GetPendingByUserAsync(user.Id, cancellationToken).ConfigureAwait(false);
            RemoteAccessRequest? saved = null;
            if (pending is not null)
            {
                pending.Resubmit(client, reason, now);
                saved = pending;
            }
            else if (await requests.CountPendingAsync(cancellationToken).ConfigureAwait(false) < MaxPending)
            {
                saved = RemoteAccessRequest.Create(user.Id, Describe(user), client, reason, now);
                requests.Add(saved);
            }

            if (saved is not null)
            {
                AddAudit(AuditActions.RemoteAccessRequested, user.Id, user.UserName, saved.Id, new { ipAddress = client, reason });
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return new RemoteAccessSubmitResult(client);
    }

    public async Task<RemoteAccessRequestListDto> ListAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var pending = await requests.ListPendingAsync(cancellationToken).ConfigureAwait(false);
        var active = await requests.ListActiveAsync(now, cancellationToken).ConfigureAwait(false);
        var activeIds = active.Select(r => r.Id).ToHashSet();
        var decided = await requests.ListDecidedAsync(HistorySize + active.Count, cancellationToken).ConfigureAwait(false);
        return new RemoteAccessRequestListDto(
            [.. pending.Select(r => ToDto(r, now))],
            [.. active.Select(r => ToDto(r, now))],
            [.. decided.Where(r => !activeIds.Contains(r.Id)).Take(HistorySize).Select(r => ToDto(r, now))]);
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken) => requests.CountPendingAsync(cancellationToken);

    public async Task<Result<RemoteAccessRequestDto>> ApproveAsync(Guid id, ApproveRemoteAccessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Hours is < RemoteAccessRequest.MinHours or > RemoteAccessRequest.MaxHours)
        {
            return Error.ValidationField(
                "hours", $"Thời hạn từ {RemoteAccessRequest.MinHours} đến {RemoteAccessRequest.MaxHours} giờ (30 ngày).");
        }

        return await DecideAsync(
            id,
            r => r.Status == RemoteAccessRequestStatus.Pending,
            (r, decider, name, now) => r.Approve(request.Hours, decider, name, now),
            AuditActions.RemoteAccessApproved,
            r => new { requester = r.RequesterName, ipAddress = r.IpAddress, hours = request.Hours, validUntilUtc = r.ValidUntilUtc },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<RemoteAccessRequestDto>> RejectAsync(Guid id, DecideRemoteAccessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecideAsync(
            id,
            r => r.Status == RemoteAccessRequestStatus.Pending,
            (r, decider, name, now) => r.Reject(request.Note, decider, name, now),
            AuditActions.RemoteAccessRejected,
            r => new { requester = r.RequesterName, ipAddress = r.IpAddress, note = r.DecisionNote },
            cancellationToken,
            request.Note);
    }

    public Task<Result<RemoteAccessRequestDto>> RevokeAsync(Guid id, DecideRemoteAccessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var nowUtc = clock.UtcNow;
        return DecideAsync(
            id,
            r => r.IsActive(nowUtc),
            (r, decider, name, now) => r.Revoke(request.Note, decider, name, now),
            AuditActions.RemoteAccessRevoked,
            r => new { requester = r.RequesterName, ipAddress = r.IpAddress, note = r.DecisionNote },
            cancellationToken,
            request.Note);
    }

    private async Task<Result<RemoteAccessRequestDto>> DecideAsync(
        Guid id,
        Func<RemoteAccessRequest, bool> allowed,
        Action<RemoteAccessRequest, Guid, string, DateTimeOffset> apply,
        string auditAction,
        Func<RemoteAccessRequest, object> auditDetails,
        CancellationToken cancellationToken,
        string? note = null)
    {
        if (note?.Trim() is { Length: > RemoteAccessRequest.NoteMaxLength })
        {
            return Error.ValidationField("note", $"Ghi chú tối đa {RemoteAccessRequest.NoteMaxLength} ký tự.");
        }

        var decider = currentUser.UserId is { } userId ? await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false) : null;
        if (decider is null)
        {
            return Error.Forbidden("remote_access.no_decider", "Không xác định được người xử lý.");
        }

        var stored = await requests.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (stored is null)
        {
            return Error.NotFound("remote_access.not_found", "Không tìm thấy yêu cầu.");
        }

        if (!allowed(stored))
        {
            return Error.Conflict("remote_access.already_decided", "Yêu cầu này đã được xử lý hoặc đã hết hạn. Tải lại danh sách.");
        }

        // Không tự duyệt yêu cầu của chính mình.
        if (stored.UserId == decider.Id && auditAction == AuditActions.RemoteAccessApproved)
        {
            return Error.BusinessRule("remote_access.self", "Không tự duyệt yêu cầu của chính mình. Nhờ quản trị khác duyệt.");
        }

        var now = clock.UtcNow;
        apply(stored, decider.Id, Describe(decider), now);
        AddAudit(auditAction, decider.Id, decider.UserName, stored.Id, auditDetails(stored));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        grantCache.Clear();
        return ToDto(stored, now);
    }

    private static string Describe(User user) => $"{user.FullName} ({user.UserName})";

    /// <summary>Trạng thái hiển thị: yêu cầu đã duyệt mà quá hạn là <c>Expired</c>.</summary>
    private static RemoteAccessRequestDto ToDto(RemoteAccessRequest r, DateTimeOffset now) => new(
        r.Id,
        r.RequesterName,
        r.IpAddress,
        r.Reason,
        r.RequestedAtUtc,
        r.Status == RemoteAccessRequestStatus.Approved && !r.IsActive(now) ? "Expired" : r.Status.ToString(),
        r.DecidedByName,
        r.DecidedAtUtc,
        r.DecisionNote,
        r.ValidUntilUtc);

    private void AddAudit(string action, Guid? userId, string? userName, Guid? requestId, object details)
    {
        var actor = new AuditActor(userId, userName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId);
        auditLogs.Add(AuditLog.Create(
            clock.UtcNow,
            action,
            actor,
            entityType: requestId is null ? null : nameof(RemoteAccessRequest),
            entityId: requestId?.ToString(),
            details: JsonSerializer.Serialize(details, AuditJson)));
    }

    private string GetDummyPasswordHash()
    {
        var hash = Volatile.Read(ref s_dummyPasswordHash);
        if (hash is not null)
        {
            return hash;
        }

        hash = passwordHasher.Hash(Guid.NewGuid().ToString("N"));
        return Interlocked.CompareExchange(ref s_dummyPasswordHash, hash, null) ?? hash;
    }
}
