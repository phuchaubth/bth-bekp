using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Consent.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.DigitalSigning;

/// <summary>Kết nối HTTP tới dịch vụ ký số; tách riêng để kiểm thử thay được bộ xử lý HTTP.</summary>
public sealed class DigitalSigningHttp(HttpMessageHandler handler) : IDisposable
{
    public HttpClient Client { get; } = new(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };

    public void Dispose() => Client.Dispose();
}

/// <summary>Chưa cấu hình ký số (<c>DigitalSigning:Provider</c> = <c>None</c>): gửi duyệt, duyệt biên bản như trước.</summary>
internal sealed class DisabledDigitalSigner : IDigitalSigner
{
    public bool IsEnabled => false;

    public Task<DigitalSignResult> SignPdfAsync(DigitalSignRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(DigitalSignResult.Of(DigitalSignStatus.Unavailable));
}

/// <summary>
/// Ký số PDF qua EasySign (EasyCA): đăng nhập <c>POST api/authenticate</c> bằng tài khoản kết nối lấy <c>id_token</c>, rồi ký hiện chữ ký
/// <c>POST api/sign/pdf</c> (serial chứng thư số, mã PIN của người ký, vị trí ô ký, SHA-256). Mã trạng thái của EasySign: 0 thành công, 13 sai
/// PIN, 9 và -1 lỗi chứng thư số. Không ghi mã PIN, mật khẩu, nội dung file vào nhật ký.
/// </summary>
internal sealed partial class EasySignDigitalSigner(
    DigitalSigningHttp http, IOptions<DigitalSigningOptions> options, ILogger<EasySignDigitalSigner> logger) : IDigitalSigner
{
    private const int WrongPin = 13;
    private const int CertificateError = 9;
    private const int CertificateNotFound = -1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public bool IsEnabled => true;

    public async Task<DigitalSignResult> SignPdfAsync(DigitalSignRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            var token = await AuthenticateAsync(settings, timeout.Token).ConfigureAwait(false);
            if (token is null)
            {
                return DigitalSignResult.Of(DigitalSignStatus.Unavailable);
            }

            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, "api/sign/pdf"))
            {
                Content = JsonContent.Create(SignBody.Of(request), options: Json),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.Client.SendAsync(message, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                LogRejected(logger, "ký", (int)response.StatusCode);
                return DigitalSignResult.Of(DigitalSignStatus.Unavailable);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogRejected(logger, "ký", (int)response.StatusCode);
                return DigitalSignResult.Of(DigitalSignStatus.Failed);
            }

            var body = await response.Content.ReadFromJsonAsync<SignResponse>(Json, timeout.Token).ConfigureAwait(false);
            return ToResult(body);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, ex.GetType().Name);
            return DigitalSignResult.Of(DigitalSignStatus.Unavailable);
        }
    }

    private DigitalSignResult ToResult(SignResponse? body)
    {
        switch (body?.Status)
        {
            case 0:
                var signed = Decode(body.Data);
                if (signed is null)
                {
                    LogBadDocument(logger);
                    return DigitalSignResult.Of(DigitalSignStatus.Failed);
                }

                return new DigitalSignResult(DigitalSignStatus.Signed, signed);
            case WrongPin:
                return DigitalSignResult.Of(DigitalSignStatus.WrongPin);
            case CertificateError or CertificateNotFound:
                LogSignStatus(logger, body.Status.Value);
                return DigitalSignResult.Of(DigitalSignStatus.CertificateInvalid);
            case { } status:
                LogSignStatus(logger, status);
                return DigitalSignResult.Of(DigitalSignStatus.Failed);
            default:
                LogBadDocument(logger);
                return DigitalSignResult.Of(DigitalSignStatus.Failed);
        }
    }

    /// <summary>Bản đã ký (Base64) phải là PDF.</summary>
    private static byte[]? Decode(string? data)
    {
        if (string.IsNullOrEmpty(data))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(data);
            return bytes.AsSpan().StartsWith("%PDF"u8) ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task<string?> AuthenticateAsync(DigitalSigningOptions settings, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUri, "api/authenticate"))
        {
            Content = JsonContent.Create(new AuthenticateBody(settings.Username!, settings.Password!, false), options: Json),
        };
        using var response = await http.Client.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            LogRejected(logger, "đăng nhập", (int)response.StatusCode);
            return null;
        }

        var body = await response.Content.ReadFromJsonAsync<AuthenticateResponse>(Json, cancellationToken).ConfigureAwait(false);
        if (body?.IdToken is not { Length: > 0 } token)
        {
            LogRejected(logger, "đăng nhập", (int)response.StatusCode);
            return null;
        }

        return token;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dịch vụ ký số từ chối yêu cầu {Step} (mã HTTP {StatusCode}).")]
    private static partial void LogRejected(ILogger logger, string step, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dịch vụ ký số trả trạng thái {Status}.")]
    private static partial void LogSignStatus(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dịch vụ ký số trả về bản ký không phải PDF.")]
    private static partial void LogBadDocument(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được dịch vụ ký số ({Error}).")]
    private static partial void LogUnreachable(ILogger logger, string error);

    private sealed record AuthenticateBody(string Username, string Password, bool RememberMe);

    private sealed record AuthenticateResponse([property: JsonPropertyName("id_token")] string? IdToken);

    private sealed record SignResponse(int? Status, string? Msg, string? Data);

    private sealed record SignBody(IReadOnlyList<SignContent> SigningRequestContents, TokenInfo TokenInfo, SignOptional Optional)
    {
        public static SignBody Of(DigitalSignRequest request) => new(
            [
                new SignContent(
                    Convert.ToBase64String(request.Pdf),
                    request.DocumentName,
                    new SignLocation(request.Box.X, request.Box.Y, request.Box.Width, request.Box.Height),
                    new SignExtraInfo(request.Box.Page)),
            ],
            new TokenInfo(request.Serial, request.Pin),
            new SignOptional("SHA256"));
    }

    private sealed record SignContent(string Data, string DocumentName, SignLocation Location, SignExtraInfo ExtraInfo);

    private sealed record SignLocation(int VisibleX, int VisibleY, int VisibleWidth, int VisibleHeight);

    private sealed record SignExtraInfo(int PageNum);

    private sealed record TokenInfo(string Serial, string Pin);

    private sealed record SignOptional(string HashAlgorithm);
}
