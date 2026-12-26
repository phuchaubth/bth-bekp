using Consent.Application.Abstractions;
using Consent.Domain.Common;
using Consent.Domain.Notifications;
using Consent.Shared;

namespace Consent.Application.Notifications;

/// <summary>Bật thông báo trên trình duyệt này: địa chỉ nhận và hai khóa do trình duyệt cấp (PushSubscription.toJSON()).</summary>
public sealed record PushSubscribeRequest(string? Endpoint, string? P256dh, string? Auth, string? DeviceName, IReadOnlyList<string>? Topics);

public sealed record PushTopicsRequest(string? Endpoint, IReadOnlyList<string>? Topics);

public sealed record PushEndpointRequest(string? Endpoint);

/// <summary>Một trình duyệt đã bật thông báo của tài khoản đang đăng nhập.</summary>
public sealed record PushDeviceDto(string Endpoint, string DeviceName, IReadOnlyList<string> Topics, DateTimeOffset UpdatedAtUtc);

/// <param name="Enabled">Máy chủ đã cấu hình thông báo đẩy.</param>
/// <param name="PublicKey">Khóa công khai VAPID để trình duyệt bật thông báo; <c>null</c> khi tắt.</param>
public sealed record PushStatusDto(bool Enabled, string? PublicKey, IReadOnlyList<PushDeviceDto> Devices);

public sealed record PushTestResultDto(string Status);

/// <summary>
/// Mỗi người tự bật thông báo đẩy trên điện thoại, máy tính của mình và chọn loại muốn nhận (quyết định 98). Kết quả nguy cấp luôn nhận.
/// Chỉ tài khoản nhân viên (không phải tài khoản màn hình, kiosk) bật được. Địa chỉ nhận phải thuộc dịch vụ thông báo được phép.
/// </summary>
public sealed class PushSubscriptionService(
    IPushSubscriptionRepository subscriptions,
    IPushSender sender,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số trình duyệt bật thông báo tối đa của một tài khoản: bật thêm thì bỏ trình duyệt bật lâu nhất.</summary>
    public const int MaxDevicesPerUser = 10;

    /// <summary>Tên loại thông báo trong API, theo thứ tự hiện trên giao diện.</summary>
    public static readonly IReadOnlyList<(string Name, PushTopics Topic)> TopicNames =
    [
        ("critical", PushTopics.Critical),
        ("meetings", PushTopics.Meetings),
        ("personnel", PushTopics.Personnel),
        ("work", PushTopics.Work),
        ("chat", PushTopics.Chat),
    ];

    public async Task<Result<PushStatusDto>> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (Me() is { } error)
        {
            return error;
        }

        var devices = await subscriptions.ListByUserAsync(currentUser.UserId!.Value, cancellationToken).ConfigureAwait(false);
        return new PushStatusDto(sender.IsEnabled, sender.PublicKey, [.. devices.Select(ToDto)]);
    }

    public async Task<Result<PushDeviceDto>> SubscribeAsync(PushSubscribeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Me() is { } error)
        {
            return error;
        }

        if (!sender.IsEnabled)
        {
            return Disabled();
        }

        var me = currentUser.UserId!.Value;
        string endpoint;
        try
        {
            endpoint = PushSubscription.NormalizeEndpoint(request.Endpoint ?? string.Empty);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("endpoint", exception.Message);
        }

        if (!sender.IsAllowedEndpoint(endpoint))
        {
            return Error.ValidationField(
                "endpoint", "Trình duyệt này dùng dịch vụ thông báo không được phép. Dùng Safari (iPhone), Chrome (Android) hoặc Edge, Firefox.");
        }

        if (ParseTopics(request.Topics) is not { } topics)
        {
            return Error.ValidationField("topics", "Loại thông báo không hợp lệ.");
        }

        var now = clock.UtcNow;
        PushSubscription subscription;
        try
        {
            var existing = await subscriptions.GetByEndpointAsync(endpoint, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                existing.Renew(me, request.P256dh ?? string.Empty, request.Auth ?? string.Empty, request.DeviceName ?? string.Empty, topics, now);
                subscription = existing;
            }
            else
            {
                subscription = PushSubscription.Create(
                    me, endpoint, request.P256dh ?? string.Empty, request.Auth ?? string.Empty, request.DeviceName ?? string.Empty, topics, now);
                subscriptions.Add(subscription);
            }
        }
        catch (DomainException exception)
        {
            return Error.Validation("push.invalid", exception.Message);
        }

        var mine = await subscriptions.ListByUserAsync(me, cancellationToken).ConfigureAwait(false);
        foreach (var old in mine.Where(s => s.Id != subscription.Id).Skip(MaxDevicesPerUser - 1))
        {
            subscriptions.Remove(old);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(subscription);
    }

    public async Task<Result<PushDeviceDto>> UpdateTopicsAsync(PushTopicsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindMineAsync(request.Endpoint, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (ParseTopics(request.Topics) is not { } topics)
        {
            return Error.ValidationField("topics", "Loại thông báo không hợp lệ.");
        }

        found.Value.SetTopics(topics, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(found.Value);
    }

    /// <summary>Tắt thông báo trên trình duyệt này (cả khi đăng xuất). Không có địa chỉ đó thì coi như đã tắt.</summary>
    public async Task<Result> UnsubscribeAsync(PushEndpointRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Me() is { } error)
        {
            return Result.Failure(error);
        }

        var existing = string.IsNullOrWhiteSpace(request.Endpoint)
            ? null
            : await subscriptions.GetByEndpointAsync(request.Endpoint.Trim(), cancellationToken).ConfigureAwait(false);
        if (existing is not null && existing.UserId == currentUser.UserId)
        {
            subscriptions.Remove(existing);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// Gửi thử ngay một thông báo tới trình duyệt này và trả kết quả: <c>sent</c>, <c>gone</c> (trình duyệt đã tắt thông báo),
    /// <c>failed</c> (máy chủ không gửi được: kiểm tra tường lửa).
    /// </summary>
    public async Task<Result<PushTestResultDto>> TestAsync(PushEndpointRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindMineAsync(request.Endpoint, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var payload = new PushPayload(
            PushTopics.Critical, "Thông báo thử", "Điện thoại này đã nhận được thông báo của phần mềm.", "/tai-khoan", "push-test");
        PushSendStatus status;
        try
        {
            status = await sender.SendAsync(PushTarget.Of(found.Value), payload, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            status = PushSendStatus.Failed;
        }

        if (status == PushSendStatus.Gone)
        {
            subscriptions.Remove(found.Value);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new PushTestResultDto(status.ToString().ToLowerInvariant());
    }

    public static PushTopics? ParseTopics(IReadOnlyList<string>? names)
    {
        var topics = PushTopics.Critical;
        foreach (var name in names ?? [])
        {
            var match = TopicNames.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal));
            if (match.Name is null)
            {
                return null;
            }

            topics |= match.Topic;
        }

        return topics;
    }

    public static IReadOnlyList<string> TopicList(PushTopics topics) =>
        [.. TopicNames.Where(t => (topics & t.Topic) == t.Topic).Select(t => t.Name)];

    private static PushDeviceDto ToDto(PushSubscription s) => new(s.Endpoint, s.DeviceName, TopicList(s.Topics), s.UpdatedAtUtc);

    private async Task<Result<PushSubscription>> FindMineAsync(string? endpoint, CancellationToken cancellationToken)
    {
        if (Me() is { } error)
        {
            return error;
        }

        if (!sender.IsEnabled)
        {
            return Disabled();
        }

        var existing = string.IsNullOrWhiteSpace(endpoint)
            ? null
            : await subscriptions.GetByEndpointAsync(endpoint.Trim(), cancellationToken).ConfigureAwait(false);
        return existing is not null && existing.UserId == currentUser.UserId
            ? existing
            : Error.NotFound("push.not_found", "Trình duyệt này chưa bật thông báo.");
    }

    private Error? Me()
    {
        if (currentUser.UserId is null)
        {
            return Error.Unauthorized("auth.unauthorized", "Bạn cần đăng nhập.");
        }

        return currentUser.IsStaff
            ? null
            : Error.Forbidden("push.forbidden", "Tài khoản màn hình, kiosk không bật thông báo được.");
    }

    private static Error Disabled() =>
        Error.BusinessRule("push.disabled", "Máy chủ chưa bật thông báo đẩy. Liên hệ quản trị hệ thống.");
}
