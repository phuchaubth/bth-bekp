using Consent.Domain.Common;

namespace Consent.Domain.Notifications;

/// <summary>
/// Các loại thông báo đẩy người dùng chọn nhận trên từng điện thoại (quyết định 98). Kết quả nguy cấp luôn nhận khi đã bật thông báo.
/// </summary>
[Flags]
public enum PushTopics
{
    None = 0,

    /// <summary>Kết quả nguy cấp: khoa nhận có kết quả mới, người báo biết khoa đã trả lại. Luôn bật.</summary>
    Critical = 1,

    /// <summary>Phòng họp: đặt phòng chờ duyệt, kết quả duyệt phòng, lời mời, đổi giờ, hủy họp, biên bản chờ duyệt.</summary>
    Meetings = 2,

    /// <summary>Nghỉ phép, làm thêm giờ, đổi trực: đơn chờ duyệt và kết quả duyệt.</summary>
    Personnel = 4,

    /// <summary>Trình ký văn bản và việc sau họp: hồ sơ chờ xử lý, việc mới giao.</summary>
    Work = 8,

    /// <summary>Chat nội bộ: có tin nhắn mới (không ghi người gửi, nội dung).</summary>
    Chat = 16,

    All = Critical | Meetings | Personnel | Work | Chat,
}

/// <summary>
/// Một trình duyệt (điện thoại, máy tính) đã bật nhận thông báo đẩy của một tài khoản (quyết định 98, chuẩn Web Push RFC 8030). Địa chỉ
/// nhận do dịch vụ thông báo của Google, Apple, Mozilla, Microsoft cấp; hai khóa do trình duyệt sinh để mã hóa nội dung (RFC 8291): dịch vụ
/// thông báo không đọc được nội dung. Mỗi địa chỉ nhận chỉ thuộc một tài khoản: người khác đăng nhập trên cùng máy rồi bật thông báo thì
/// địa chỉ chuyển sang tài khoản mới.
/// </summary>
public sealed class PushSubscription : Entity
{
    public const int EndpointMaxLength = 1000;
    public const int KeyMaxLength = 100;
    public const int DeviceNameMaxLength = 100;

    /// <summary>Số lần gửi lỗi liên tiếp (không phải lỗi "đã hủy") thì bỏ địa chỉ nhận.</summary>
    public const int MaxFailures = 20;

    private PushSubscription(
        Guid id, Guid userId, string endpoint, string p256dh, string auth, string deviceName, PushTopics topics, DateTimeOffset createdAtUtc)
        : base(id)
    {
        UserId = userId;
        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        DeviceName = deviceName;
        Topics = topics;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid UserId { get; private set; }

    /// <summary>Địa chỉ HTTPS của dịch vụ thông báo dành cho trình duyệt này.</summary>
    public string Endpoint { get; private set; }

    /// <summary>Khóa công khai P-256 của trình duyệt (Base64url, 65 byte dạng không nén).</summary>
    public string P256dh { get; private set; }

    /// <summary>Bí mật xác thực của trình duyệt (Base64url, 16 byte).</summary>
    public string Auth { get; private set; }

    /// <summary>Tên máy do phần mềm gợi ý theo trình duyệt, ví dụ "iPhone · Safari".</summary>
    public string DeviceName { get; private set; }

    public PushTopics Topics { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public int FailureCount { get; private set; }

    public static PushSubscription Create(
        Guid userId, string endpoint, string p256dh, string auth, string deviceName, PushTopics topics, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thông báo phải thuộc về một tài khoản.");
        }

        return new PushSubscription(
            Guid.CreateVersion7(),
            userId,
            NormalizeEndpoint(endpoint),
            NormalizeKey(p256dh, 65, "p256dh"),
            NormalizeKey(auth, 16, "auth"),
            NormalizeDeviceName(deviceName),
            NormalizeTopics(topics),
            nowUtc);
    }

    /// <summary>Trình duyệt bật lại thông báo (có thể bằng tài khoản khác, khóa mới): ghi đè, đặt lại số lần lỗi.</summary>
    public void Renew(Guid userId, string p256dh, string auth, string deviceName, PushTopics topics, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thông báo phải thuộc về một tài khoản.");
        }

        UserId = userId;
        P256dh = NormalizeKey(p256dh, 65, "p256dh");
        Auth = NormalizeKey(auth, 16, "auth");
        DeviceName = NormalizeDeviceName(deviceName);
        Topics = NormalizeTopics(topics);
        FailureCount = 0;
        UpdatedAtUtc = nowUtc;
    }

    public void SetTopics(PushTopics topics, DateTimeOffset nowUtc)
    {
        Topics = NormalizeTopics(topics);
        UpdatedAtUtc = nowUtc;
    }

    public bool Wants(PushTopics topic) => (Topics & topic) == topic;

    /// <summary>Gửi lỗi (mạng, dịch vụ thông báo bận): trả về true khi đã lỗi quá nhiều lần, nên bỏ địa chỉ nhận.</summary>
    public bool RecordFailure()
    {
        FailureCount++;
        return FailureCount >= MaxFailures;
    }

    public void RecordSuccess() => FailureCount = 0;

    /// <summary>Kết quả nguy cấp luôn bật; bỏ các bit không xác định.</summary>
    public static PushTopics NormalizeTopics(PushTopics topics) => (topics & PushTopics.All) | PushTopics.Critical;

    public static string NormalizeEndpoint(string endpoint)
    {
        var value = (endpoint ?? string.Empty).Trim();
        if (value.Length == 0 || value.Length > EndpointMaxLength
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.IsDefaultPort
            || value.Any(c => c > 0x7E || c < 0x21))
        {
            throw new DomainException("Địa chỉ nhận thông báo không hợp lệ.");
        }

        return value;
    }

    private static string NormalizeKey(string key, int bytes, string name)
    {
        var value = (key ?? string.Empty).Trim().TrimEnd('=');
        if (value.Length == 0 || value.Length > KeyMaxLength || !Base64Url.TryDecode(value, out var decoded) || decoded.Length != bytes
            || (bytes == 65 && decoded[0] != 0x04))
        {
            throw new DomainException($"Khóa mã hóa thông báo ({name}) không hợp lệ.");
        }

        return value;
    }

    private static string NormalizeDeviceName(string deviceName)
    {
        var value = (deviceName ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return "Trình duyệt";
        }

        return value.Length > DeviceNameMaxLength ? value[..DeviceNameMaxLength] : value;
    }
}

/// <summary>Base64url không đệm (RFC 4648 mục 5), dùng cho khóa Web Push.</summary>
public static class Base64Url
{
    public static string Encode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryDecode(string value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value) || value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            return false;
        }

        var text = value.Replace('-', '+').Replace('_', '/');
        text = (text.Length % 4) switch
        {
            2 => text + "==",
            3 => text + "=",
            0 => text,
            _ => string.Empty,
        };
        if (text.Length == 0)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static byte[] Decode(string value) =>
        TryDecode(value, out var bytes) ? bytes : throw new FormatException("Chuỗi Base64url không hợp lệ.");
}
