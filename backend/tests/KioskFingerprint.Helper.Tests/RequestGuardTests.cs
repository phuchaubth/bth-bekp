using System.Net;
using KioskFingerprint.Helper.Tests.Support;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// O2: mọi yêu cầu (kể cả GET /v1/status và OPTIONS) bị kiểm Host và Origin TRƯỚC khi chạm vào máy đọc; sai thì 403 không có
/// header CORS nào. Preflight chỉ cho GET, POST và header Content-Type. Không bao giờ có Allow-Credentials hay Origin "*". Không
/// có mã ghép nối (O1).
/// </summary>
public sealed class RequestGuardTests
{
    private const string Missing = "(không có)";

    private static readonly string[] RequestLines = ["GET /v1/status", "POST /v1/capture", "OPTIONS /v1/capture"];

    public static TheoryData<string, string> WrongHosts() => Cross(
    [
        "localhost:18130",
        "localhost",
        "127.0.0.1",
        "127.0.0.1:18131",
        "127.0.0.1:80",
        "0.0.0.0:18130",
        "[::1]:18130",
        "127.0.0.1.:18130",
        "127.000.000.001:18130",
        "2130706433:18130",
        "phieudongthuan.benhvien.example",
        "lan-dau.evil.example:18130",
    ]);

    public static TheoryData<string, string> WrongOrigins() => Cross(
    [
        Missing,
        "",
        "null",
        "*",
        "https://phieudongthuan.benhvien.example/",
        "http://phieudongthuan.benhvien.example",
        "https://phieudongthuan.benhvien.example:443",
        "https://phieudongthuan.benhvien.example:8443",
        "https://PHIEUDONGTHUAN.benhvien.example",
        "https://phieudongthuan.benhvien.example.evil.example",
        "https://evil.example/https://phieudongthuan.benhvien.example",
        "https://xphieudongthuan.benhvien.example",
        "https://phieudongthuan.benhvien.exampl",
        " https://phieudongthuan.benhvien.example",
        "https://phieudongthuan.benhvien.example, https://phieudongthuan.benhvien.example",
        "http://127.0.0.1:18130",
    ]);

    [Theory]
    [MemberData(nameof(WrongHosts))]
    public async Task WrongHost_IsRejected403WithoutCorsBeforeTouchingReader(string host, string requestLine)
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var request = Requests.Parse(requestLine);
        request.Headers.TryAddWithoutValidation("Host", host);

        using var response = await client.SendAsync(request);

        await AssertRejectedAsync(response, "host");
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [MemberData(nameof(WrongOrigins))]
    public async Task WrongOrMissingOrigin_IsRejected403WithoutCorsBeforeTouchingReader(string origin, string requestLine)
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient(origin == Missing ? null : origin);
        using var request = Requests.Parse(requestLine);

        using var response = await client.SendAsync(request);

        await AssertRejectedAsync(response, "origin");
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task TwoOriginHeaders_AreRejected()
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient(origin: null);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/status");
        request.Headers.TryAddWithoutValidation("Origin", [HelperHost.Origin, HelperHost.Origin]);

        using var response = await client.SendAsync(request);

        await AssertRejectedAsync(response, "origin");
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task HostIsCheckedBeforeOrigin()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient(origin: "https://evil.example");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/status");
        request.Headers.TryAddWithoutValidation("Host", "evil.example");

        using var response = await client.SendAsync(request);

        await AssertRejectedAsync(response, "host");
    }

    [Fact]
    public async Task RightHostAndOrigin_GetCorsForThatOriginOnly()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();

        using var response = await client.GetAsync("/v1/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        HttpAssert.CorsForKioskOrigin(response);
        HttpAssert.NoStore(response);
        // Trả lời thường không có header của preflight.
        Assert.Null(HttpAssert.Header(response, "Access-Control-Allow-Methods"));
        Assert.Null(HttpAssert.Header(response, "Access-Control-Allow-Headers"));
    }

    [Theory]
    [InlineData("/v1/capture", "POST", "content-type")]
    [InlineData("/v1/capture", "POST", "Content-Type")]
    [InlineData("/v1/capture", "POST", "content-type, CONTENT-TYPE")]
    [InlineData("/v1/capture", "POST", "")]
    [InlineData("/v1/capture", "POST", Missing)]
    [InlineData("/v1/status", "GET", Missing)]
    public async Task Preflight_GetOrPostWithOnlyContentType_IsAllowed(string path, string method, string headers)
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var request = Requests.Preflight(path, method, headers == Missing ? null : headers);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HelperHost.Origin, HttpAssert.Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("GET, POST", HttpAssert.Header(response, "Access-Control-Allow-Methods"));
        Assert.Equal("Content-Type", HttpAssert.Header(response, "Access-Control-Allow-Headers"));
        Assert.Equal("600", HttpAssert.Header(response, "Access-Control-Max-Age"));
        Assert.Equal("Origin", HttpAssert.Header(response, "Vary"));
        Assert.Null(HttpAssert.Header(response, "Access-Control-Allow-Credentials"));
        Assert.Null(HttpAssert.Header(response, "Access-Control-Allow-Private-Network"));
        HttpAssert.NoStore(response);
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData("PUT", "content-type")]
    [InlineData("DELETE", Missing)]
    [InlineData("PATCH", Missing)]
    [InlineData("OPTIONS", Missing)]
    [InlineData("HEAD", Missing)]
    [InlineData("get", Missing)]
    [InlineData("post", "content-type")]
    [InlineData("", Missing)]
    [InlineData(Missing, Missing)]
    [InlineData(Missing, "content-type")]
    [InlineData("POST", "x-kiosk-id")]
    [InlineData("POST", "content-type, x-kiosk-id")]
    [InlineData("POST", "authorization")]
    [InlineData("POST", "cookie")]
    [InlineData("POST", "content-type, x-requested-with")]
    [InlineData("GET", "content-length")]
    [InlineData("GET", "content-typex")]
    public async Task Preflight_OtherMethodOrHeader_IsRejected403WithoutCors(string method, string headers)
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var request = Requests.Preflight("/v1/capture", method == Missing ? null : method, headers == Missing ? null : headers);

        using var response = await client.SendAsync(request);

        await AssertRejectedAsync(response, "preflight");
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Preflight_TwoRequestMethods_IsRejected()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/v1/capture");
        request.Headers.TryAddWithoutValidation("Access-Control-Request-Method", ["GET", "POST"]);

        using var response = await client.SendAsync(request);

        await AssertRejectedAsync(response, "preflight");
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("false", false)]
    [InlineData(Missing, false)]
    public async Task Preflight_PrivateNetworkAccess_IsAnsweredOnlyWhenAsked(string asked, bool allowed)
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();
        using var request = Requests.Preflight("/v1/capture", "POST", "content-type");
        if (asked != Missing)
        {
            request.Headers.TryAddWithoutValidation("Access-Control-Request-Private-Network", asked);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(allowed ? "true" : null, HttpAssert.Header(response, "Access-Control-Allow-Private-Network"));
    }

    [Theory]
    [InlineData("GET", "/v1/capture", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PUT", "/v1/capture", HttpStatusCode.MethodNotAllowed)]
    [InlineData("DELETE", "/v1/capture", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PATCH", "/v1/capture", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/v1/status", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PUT", "/v1/status", HttpStatusCode.MethodNotAllowed)]
    [InlineData("HEAD", "/v1/status", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/", HttpStatusCode.NotFound)]
    [InlineData("GET", "/v1", HttpStatusCode.NotFound)]
    [InlineData("GET", "/v2/status", HttpStatusCode.NotFound)]
    [InlineData("GET", "/v1/token", HttpStatusCode.NotFound)]
    [InlineData("POST", "/v1/capture/extra", HttpStatusCode.NotFound)]
    [InlineData("GET", "/api/v1/kiosk/config", HttpStatusCode.NotFound)]
    public async Task OtherPathsAndMethods_Return404Or405WithoutTouchingReader(string method, string path, HttpStatusCode status)
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PUT" or "PATCH")
        {
            request.Content = HttpAssert.JsonBody();
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(status, response.StatusCode);
        HttpAssert.NoStore(response);
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData(Missing)]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("multipart/form-data; boundary=gia-lap")]
    [InlineData("application/jsonx")]
    [InlineData("application/problem+json")]
    [InlineData("json")]
    [InlineData("")]
    public async Task Capture_NotJson_Returns415WithoutTouchingReader(string contentType)
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var content = Requests.Body(2, contentType: null);
        if (contentType != Missing)
        {
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        using var response = await client.PostAsync("/v1/capture", content);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.UnsupportedMediaType, "content_type");
        HttpAssert.CorsForKioskOrigin(response);
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("Application/JSON")]
    public async Task Capture_JsonContentType_IsAccepted(string contentType)
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();
        using var content = Requests.Body(2, contentType);

        using var response = await client.PostAsync("/v1/capture", content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Capture_BodyOf1024Bytes_IsAccepted()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();
        using var content = Requests.Body(1024);

        using var response = await client.PostAsync("/v1/capture", content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Capture_BodyOver1024Bytes_Returns413WithoutTouchingReader()
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var content = Requests.Body(1025);

        using var response = await client.PostAsync("/v1/capture", content);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "too_large");
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Capture_ChunkedBodyOver1024Bytes_Returns413WithoutTouchingReader()
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        // Không có Content-Length (gửi từng khúc): chương trình tự đếm.
        using var content = new StreamContent(new UnseekableStream(new byte[4096]));
        content.Headers.ContentType = new("application/json");

        using var response = await client.PostAsync("/v1/capture", content);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "too_large");
        Assert.Equal(0, reader.Calls);
    }

    private static async Task AssertRejectedAsync(HttpResponseMessage response, string reason)
    {
        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, reason);
        HttpAssert.NoCors(response);
        HttpAssert.NoStore(response);
    }

    private static TheoryData<string, string> Cross(string[] values)
    {
        var data = new TheoryData<string, string>();
        foreach (var value in values)
        {
            foreach (var line in RequestLines)
            {
                data.Add(value, line);
            }
        }

        return data;
    }

    /// <summary>Luồng không biết độ dài, để HttpClient gửi thân không có Content-Length.</summary>
    private sealed class UnseekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
