namespace Consent.Infrastructure.DigitalSigning;

/// <summary>
/// Ký số biên bản họp (mục <c>DigitalSigning</c>, quyết định 96). Chuyển từ hệ thống demo sang chính thức chỉ đổi <see cref="BaseUrl"/> và
/// tài khoản kết nối (biến môi trường <c>DigitalSigning__Username</c>, <c>DigitalSigning__Password</c>) rồi khởi động lại dịch vụ.
/// </summary>
public sealed class DigitalSigningOptions
{
    public const string SectionName = "DigitalSigning";

    public const string NoneProvider = "None";

    public const string EasySignProvider = "EasySign";

    /// <summary><c>None</c> (mặc định, không ký số) hoặc <c>EasySign</c>.</summary>
    public string Provider { get; set; } = NoneProvider;

    /// <summary>Địa chỉ gốc của dịch vụ ký số (bản demo hoặc chính thức). Bắt buộc HTTPS, trừ khi bật <see cref="AllowInsecureHttp"/>.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Tài khoản kết nối dịch vụ ký số: chỉ đặt bằng biến môi trường, không ghi vào file cấu hình.</summary>
    public string? Username { get; set; }

    public string? Password { get; set; }

    /// <summary>
    /// Cho phép địa chỉ HTTP (không mã hóa) — chỉ để thử với hệ thống demo của nhà cung cấp chưa có HTTPS. Mật khẩu kết nối và mã PIN đi
    /// trên đường truyền không mã hóa: không bật khi chạy chính thức.
    /// </summary>
    public bool AllowInsecureHttp { get; set; }

    /// <summary>Thời gian chờ mỗi lần gọi dịch vụ ký số (giây).</summary>
    public int TimeoutSeconds { get; set; } = 60;

    public bool IsEasySign => string.Equals(Provider, EasySignProvider, StringComparison.OrdinalIgnoreCase);

    public bool IsKnownProvider => IsEasySign || string.Equals(Provider, NoneProvider, StringComparison.OrdinalIgnoreCase);

    public bool HasValidBaseUrl =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && (AllowInsecureHttp || uri.IsLoopback)))
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query);

    public bool HasCredentials => !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrEmpty(Password);

    public bool HasValidTimeout => TimeoutSeconds is >= 5 and <= 300;

    /// <summary>Địa chỉ gốc luôn kết thúc bằng "/" để ghép đường dẫn API.</summary>
    public Uri BaseUri => new(BaseUrl!.EndsWith('/') ? BaseUrl : BaseUrl + "/");
}
