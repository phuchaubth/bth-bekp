using System.Threading.Channels;
using Consent.Domain.Notifications;

namespace Consent.Application.Notifications;

/// <summary>
/// Gửi thông báo đẩy qua dịch vụ thông báo của trình duyệt (chuẩn Web Push, quyết định 98). Tầng Infrastructure mã hóa nội dung (RFC 8291)
/// và ký bằng khóa VAPID của máy chủ (RFC 8292). Mặc định tắt: chưa cấu hình khóa VAPID thì không gửi gì.
/// </summary>
public interface IPushSender
{
    bool IsEnabled { get; }

    /// <summary>Khóa công khai VAPID (Base64url) trình duyệt cần khi bật thông báo; <c>null</c> khi tắt.</summary>
    string? PublicKey { get; }

    /// <summary>
    /// Địa chỉ nhận thuộc dịch vụ thông báo được phép (Google, Apple, Mozilla, Microsoft): máy chủ không gửi yêu cầu tới địa chỉ do người
    /// dùng tự điền.
    /// </summary>
    bool IsAllowedEndpoint(string endpoint);

    Task<PushSendStatus> SendAsync(PushTarget target, PushPayload payload, CancellationToken cancellationToken);
}

public enum PushSendStatus
{
    Sent,

    /// <summary>Dịch vụ thông báo báo địa chỉ nhận không còn (người dùng tắt thông báo, gỡ ứng dụng): bỏ địa chỉ.</summary>
    Gone,

    /// <summary>Lỗi tạm thời (mạng, tường lửa, dịch vụ thông báo bận).</summary>
    Failed,
}

public sealed record PushTarget(string Endpoint, string P256dh, string Auth)
{
    public static PushTarget Of(PushSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return new PushTarget(subscription.Endpoint, subscription.P256dh, subscription.Auth);
    }
}

/// <summary>
/// Nội dung một thông báo. Không bao giờ có tên, mã người bệnh hay nội dung kết quả: màn hình khóa điện thoại ai cũng đọc được. Bấm vào
/// thông báo mở <paramref name="Url"/> (đường dẫn trong phần mềm, bắt đầu bằng "/"), phải đăng nhập mới thấy chi tiết.
/// </summary>
/// <param name="Tag">Thông báo cùng tag thay thế nhau trên điện thoại (ví dụ cùng một cuộc họp).</param>
/// <param name="Badge">Số hiện trên biểu tượng phần mềm (quyết định 150): số tin Trao đổi nội bộ chưa đọc của người nhận; <c>null</c> thì giữ nguyên.</param>
/// <param name="Urgent">Kết quả nguy cấp: dịch vụ thông báo đánh thức điện thoại ngay.</param>
public sealed record PushPayload(PushTopics Topic, string Title, string Body, string Url, string Tag, bool Urgent = false, int? Badge = null);

/// <summary>Số tin chưa đọc của một tài khoản, để hiện trên biểu tượng phần mềm ở màn hình chính điện thoại (quyết định 150).</summary>
public interface IPushBadgeSource
{
    Task<int> CountAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Gửi một thông báo cho các tài khoản (mọi trình duyệt đã bật của từng tài khoản có chọn loại này).</summary>
public sealed record PushDispatch(IReadOnlyCollection<Guid> UserIds, PushPayload Payload);

/// <summary>
/// Hàng đợi trong bộ nhớ giữa nghiệp vụ và tiến trình gửi nền: nghiệp vụ không phải chờ dịch vụ thông báo, gửi lỗi không làm hỏng thao
/// tác của người dùng. Hàng đợi đầy (dịch vụ thông báo không trả lời lâu) thì bỏ thông báo mới: thông báo đẩy chỉ để nhắc, phần mềm vẫn
/// hiện đủ trên màn hình (số trên menu, dải cảnh báo nguy cấp).
/// </summary>
public sealed class PushQueue
{
    public const int Capacity = 2000;

    private readonly Channel<PushDispatch> _channel = Channel.CreateBounded<PushDispatch>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });

    public ChannelReader<PushDispatch> Reader => _channel.Reader;

    public bool TryEnqueue(PushDispatch dispatch)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        // FullMode.Wait: TryWrite trả về false khi hàng đợi đầy (không chờ), thông báo mới bị bỏ.
        return _channel.Writer.TryWrite(dispatch);
    }
}

/// <summary>Không gửi thông báo đẩy (chưa cấu hình khóa VAPID).</summary>
public sealed class DisabledPushSender : IPushSender
{
    public bool IsEnabled => false;

    public string? PublicKey => null;

    public bool IsAllowedEndpoint(string endpoint) => false;

    public Task<PushSendStatus> SendAsync(PushTarget target, PushPayload payload, CancellationToken cancellationToken) =>
        Task.FromResult(PushSendStatus.Failed);
}
