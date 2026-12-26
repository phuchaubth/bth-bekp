using System.Net;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Domain.Meetings;
using Consent.Infrastructure.DigitalSigning;
using Consent.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Kết nối EasySign (quyết định 96) với dịch vụ giả lập theo tài liệu của nhà cung cấp: đăng nhập lấy token, ký PDF hiện chữ ký đúng ô,
/// đổi mã trạng thái thành kết quả cho người dùng; lỗi mạng, sai tài khoản kết nối, phản hồi lạ không làm hỏng biên bản. Giá trị giả lập.
/// </summary>
public sealed class EasySignDigitalSignerTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n% bien ban gia lap\n%%EOF");
    private static readonly SignatureBox Box = new(2, 330, 120, 170, 50);

    private static DigitalSigningOptions Settings(string baseUrl = "https://kyso.gia-lap.local/goc/", string password = FakeEasySign.Password) => new()
    {
        Provider = "EasySign",
        BaseUrl = baseUrl,
        Username = FakeEasySign.Username,
        Password = password,
    };

    private static EasySignDigitalSigner Create(HttpMessageHandler handler, DigitalSigningOptions? settings = null) =>
        new(new DigitalSigningHttp(handler), Options.Create(settings ?? Settings()), NullLogger<EasySignDigitalSigner>.Instance);

    private static DigitalSignRequest Request(string serial = FakeEasySign.SecretarySerial, string pin = FakeEasySign.Pin) =>
        new(Pdf, "bien-ban-hop-20261207-0730.pdf", serial, pin, Box);

    [Fact]
    public async Task Signs_AfterAuthenticating_WithVisibleSignatureInTheGivenBox_AndSha256()
    {
        var easySign = new FakeEasySign();

        var result = await Create(easySign).SignPdfAsync(Request(), CancellationToken.None);

        Assert.Equal(DigitalSignStatus.Signed, result.Status);
        Assert.Equal(Pdf, result.SignedPdf![..Pdf.Length]);
        Assert.Contains(FakeEasySign.Marker(FakeEasySign.SecretarySerial, 2, 330, 120), Encoding.ASCII.GetString(result.SignedPdf), StringComparison.Ordinal);
        Assert.Equal(1, easySign.AuthenticateCount);
        Assert.Equal("https://kyso.gia-lap.local/goc/api/sign/pdf", easySign.LastUrl);
        var sent = Assert.Single(easySign.SignRequests);
        var content = sent["signingRequestContents"]![0]!;
        Assert.Equal("bien-ban-hop-20261207-0730.pdf", content["documentName"]!.GetValue<string>());
        Assert.Equal(170, content["location"]!["visibleWidth"]!.GetValue<int>());
        Assert.Equal(50, content["location"]!["visibleHeight"]!.GetValue<int>());
        Assert.Equal("SHA256", sent["optional"]!["hashAlgorithm"]!.GetValue<string>());
        Assert.Null(content["imageSignature"]);
    }

    [Theory]
    [InlineData(FakeEasySign.SecretarySerial, "000000", DigitalSignStatus.WrongPin)]
    [InlineData("5401000099990000000000000000000F", FakeEasySign.Pin, DigitalSignStatus.CertificateInvalid)]
    [InlineData(FakeEasySign.ExpiredSerial, FakeEasySign.Pin, DigitalSignStatus.CertificateInvalid)]
    public async Task VendorStatuses_AreMapped(string serial, string pin, DigitalSignStatus expected)
    {
        var result = await Create(new FakeEasySign()).SignPdfAsync(Request(serial, pin), CancellationToken.None);

        Assert.Equal(expected, result.Status);
        Assert.Null(result.SignedPdf);
    }

    [Fact]
    public async Task OtherVendorStatus_IsFailed()
    {
        var result = await Create(new FakeEasySign { ForcedStatus = 10 }).SignPdfAsync(Request(), CancellationToken.None);

        Assert.Equal(DigitalSignStatus.Failed, result.Status);
    }

    [Fact]
    public async Task WrongConnectionAccount_IsUnavailable_WithoutSigning()
    {
        var easySign = new FakeEasySign();

        var result = await Create(easySign, Settings(password: "sai-mat-khau")).SignPdfAsync(Request(), CancellationToken.None);

        Assert.Equal(DigitalSignStatus.Unavailable, result.Status);
        Assert.Empty(easySign.SignRequests);
    }

    [Fact]
    public async Task NetworkError_IsUnavailable()
    {
        var result = await Create(new FakeEasySign { Unreachable = true }).SignPdfAsync(Request(), CancellationToken.None);

        Assert.Equal(DigitalSignStatus.Unavailable, result.Status);
    }

    [Theory]
    [InlineData("""{"status":0,"msg":"ok","data":"PGh0bWw+"}""")]
    [InlineData("""{"status":0,"msg":"ok","data":"khong-phai-base64!"}""")]
    [InlineData("""{"status":0,"msg":"ok"}""")]
    [InlineData("""{"msg":"thiếu trạng thái"}""")]
    [InlineData("<html>")]
    public async Task OddSignResponse_IsNotTakenAsSigned(string body)
    {
        var result = await Create(new Scripted(HttpStatusCode.OK, body)).SignPdfAsync(Request(), CancellationToken.None);

        Assert.NotEqual(DigitalSignStatus.Signed, result.Status);
        Assert.Null(result.SignedPdf);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, DigitalSignStatus.Unavailable)]
    [InlineData(HttpStatusCode.InternalServerError, DigitalSignStatus.Failed)]
    public async Task SignHttpErrors_AreMapped(HttpStatusCode status, DigitalSignStatus expected)
    {
        var result = await Create(new Scripted(status, "")).SignPdfAsync(Request(), CancellationToken.None);

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task SlowService_TimesOut_AsUnavailable()
    {
        var settings = Settings();
        settings.TimeoutSeconds = 5;
        var signer = Create(new Hanging(), settings);

        var result = await signer.SignPdfAsync(Request(), CancellationToken.None);

        Assert.Equal(DigitalSignStatus.Unavailable, result.Status);
    }

    [Fact]
    public void Request_ToString_HidesThePin()
    {
        Assert.DoesNotContain(FakeEasySign.Pin, Request().ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://sign.nha-cung-cap.local/", false, true)]
    [InlineData("http://demo.nha-cung-cap.local:8080", false, false)]
    [InlineData("http://demo.nha-cung-cap.local:8080", true, true)]
    [InlineData("http://localhost:9000/", false, true)]
    [InlineData("https://user:pass@sign.nha-cung-cap.local/", false, false)]
    [InlineData("https://sign.nha-cung-cap.local/?key=1", false, false)]
    [InlineData("sign.nha-cung-cap.local", false, false)]
    public void BaseUrl_RequiresHttps_UnlessInsecureHttpIsAllowedForTheDemo(string url, bool allowHttp, bool valid)
    {
        Assert.Equal(valid, new DigitalSigningOptions { BaseUrl = url, AllowInsecureHttp = allowHttp }.HasValidBaseUrl);
    }

    [Fact]
    public void BaseUri_AlwaysEndsWithSlash_SoOnlyTheAddressChangesBetweenDemoAndProduction()
    {
        Assert.Equal("http://demo.nha-cung-cap.local:8080/api/sign/pdf",
            new Uri(new DigitalSigningOptions { BaseUrl = "http://demo.nha-cung-cap.local:8080" }.BaseUri, "api/sign/pdf").ToString());
        Assert.Equal("https://sign.nha-cung-cap.local/api/sign/pdf",
            new Uri(new DigitalSigningOptions { BaseUrl = "https://sign.nha-cung-cap.local/" }.BaseUri, "api/sign/pdf").ToString());
    }

    [Fact]
    public void Defaults_AreDisabled()
    {
        var options = new DigitalSigningOptions();

        Assert.True(options.IsKnownProvider);
        Assert.False(options.IsEasySign);
        Assert.False(options.AllowInsecureHttp);
        Assert.True(options.HasValidTimeout);
        Assert.False(new DisabledDigitalSigner().IsEnabled);
    }

    /// <summary>Đăng nhập đúng; trả lời yêu cầu ký bằng nội dung cho trước.</summary>
    private sealed class Scripted(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/api/authenticate", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id_token":"t"}""", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    /// <summary>Không bao giờ trả lời (chờ tới khi bị hủy).</summary>
    private sealed class Hanging : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
