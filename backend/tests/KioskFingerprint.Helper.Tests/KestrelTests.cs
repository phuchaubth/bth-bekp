using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using KioskFingerprint.Helper.Tests.Support;
using Microsoft.Extensions.Hosting;

namespace KioskFingerprint.Helper.Tests;

/// <summary>Các test mở cổng thật 127.0.0.1:18130 hoặc đổi biến môi trường: chạy lần lượt, không song song.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealPortCollection
{
    public const string Name = "Cổng thật 127.0.0.1:18130";
}

/// <summary>
/// Chạy chương trình thật (Kestrel) như trên kiosk: chỉ nghe 127.0.0.1:18130, chỉ HTTP/1.1, tự kiểm địa chỉ sau khi chạy (sai
/// thì thoát mã 3), cổng đã bị chiếm thì thoát mã 3, bản phát hành luôn là Production (ISS-13). Thân yêu cầu quá 1 KB (kể cả
/// gửi từng khúc) bị Kestrel chặn nhưng trang vẫn nhận 413 too_large có header CORS. Máy đọc SecuGen trên máy không có SDK báo
/// sdk_missing.
/// </summary>
[Collection(RealPortCollection.Name)]
public sealed class KestrelTests
{
    [Fact]
    public async Task MainAsync_ValidSettings_ServesOnlyLoopback18130WithRequestChecks()
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", ProductionSettings());
        using var stop = new CancellationTokenSource();
        var run = KioskFingerprintHelperProgram.MainAsync(folder.FullPath, stop.Token);
        try
        {
            using var client = CreateClient();
            using (var response = await WaitForStatusAsync(client, run))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.False(response.Headers.Contains("Server"));
                HttpAssert.NoStore(response);
                HttpAssert.CorsForKioskOrigin(response);
                var body = await HttpAssert.JsonAsync(response);
                Assert.False(body.GetProperty("ready").GetBoolean());
                Assert.Equal("sdk_missing", body.GetProperty("problem").GetString());
            }

            // Tên miền lạ trỏ về 127.0.0.1 (DNS rebinding): Host sai, bị từ chối.
            using (var request = new HttpRequestMessage(HttpMethod.Get, "/v1/status"))
            {
                request.Headers.Host = "lan-dau.evil.example:18130";
                using var response = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                HttpAssert.NoCors(response);
            }

            // HTTP/1.0 không có Host: bị từ chối.
            var raw = await SendRawAsync($"GET /v1/status HTTP/1.0\r\nOrigin: {HelperHost.Origin}\r\n\r\n");
            Assert.StartsWith("HTTP/1.1 403", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("Access-Control-", raw, StringComparison.OrdinalIgnoreCase);

            // Không nghe IPv6.
            if (Socket.OSSupportsIPv6)
            {
                using var ipv6 = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);
                await Assert.ThrowsAnyAsync<SocketException>(async () => await ipv6.ConnectAsync(IPAddress.IPv6Loopback, KioskFingerprintHelperProgram.Port));
            }
        }
        finally
        {
            await stop.CancelAsync();
        }

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task MainAsync_ValidSettings_ChunkedBodyOver1KbIs413WithCorsAndHttp2IsRefused()
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", ProductionSettings());
        using var stop = new CancellationTokenSource();
        var run = KioskFingerprintHelperProgram.MainAsync(folder.FullPath, stop.Token);
        try
        {
            using (var client = CreateClient())
            using (var ready = await WaitForStatusAsync(client, run))
            {
                Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            }

            // Gửi từng khúc, không có Content-Length: Kestrel dừng ở 1024 byte (MaxRequestBodySize), chương trình vẫn trả
            // {"error":"too_large"} kèm header CORS để trang kiosk đọc được.
            var body = new string(' ', 4096);
            var chunked = await SendRawAsync(
                "POST /v1/capture HTTP/1.1\r\n" +
                $"Host: {KioskFingerprintHelperProgram.ListenHost}\r\n" +
                $"Origin: {HelperHost.Origin}\r\n" +
                "Content-Type: application/json\r\n" +
                "Transfer-Encoding: chunked\r\n" +
                "Connection: close\r\n\r\n" +
                $"{body.Length:x}\r\n{body}\r\n0\r\n\r\n",
                untilClosed: true);
            Assert.StartsWith("HTTP/1.1 413", chunked, StringComparison.Ordinal);
            Assert.Contains($"\r\nAccess-Control-Allow-Origin: {HelperHost.Origin}\r\n", chunked, StringComparison.Ordinal);
            Assert.Contains("{\"error\":\"too_large\"}", chunked, StringComparison.Ordinal);

            // Chỉ HTTP/1.1: lời mở đầu HTTP/2 không mã hóa (h2c prior knowledge) bị từ chối ngay bằng đúng một khung GOAWAY mã
            // HTTP_1_1_REQUIRED (0xd), không mở phiên HTTP/2 nào (phiên HTTP/2 bắt đầu bằng khung SETTINGS).
            var preface = await SendRawAsync("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n", untilClosed: true);
            Assert.Equal("\0\0\u0008\u0007\0\0\0\0\0\0\0\0\0\0\0\0\u000d", preface);
        }
        finally
        {
            await stop.CancelAsync();
        }

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task MainAsync_PortAlreadyInUse_ExitsWithCode3()
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", ProductionSettings());
        var listener = new TcpListener(IPAddress.Loopback, KioskFingerprintHelperProgram.Port);
        listener.Start();
        try
        {
            var code = await KioskFingerprintHelperProgram.MainAsync(folder.FullPath, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Equal(KioskFingerprintHelperProgram.ExitListen, code);
        }
        finally
        {
            listener.Stop();
            listener.Dispose();
        }
    }

    [Fact]
    public async Task MainAsync_KestrelOrUrlsInSettings_AreIgnored()
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", ProductionSettings(extraEndpoint: "http://127.0.0.1:18131"));
        using var stop = new CancellationTokenSource();
        var run = KioskFingerprintHelperProgram.MainAsync(folder.FullPath, stop.Token);
        try
        {
            using var client = CreateClient();
            using (var response = await WaitForStatusAsync(client, run))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            // Mục Kestrel và urls trong cấu hình không mở thêm cổng nào.
            foreach (var port in new[] { 18131, 18132 })
            {
                using var other = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await Assert.ThrowsAnyAsync<SocketException>(async () => await other.ConnectAsync(IPAddress.Loopback, port));
            }
        }
        finally
        {
            await stop.CancelAsync();
        }

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void CreateBuilder_EnvironmentVariables_DoNotChangeReleaseEnvironmentOrSettings()
    {
        string[] names = ["ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT", "Helper__AllowedOrigin", "ASPNETCORE_URLS"];
        var saved = names.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
            Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Development");
            Environment.SetEnvironmentVariable("Helper__AllowedOrigin", "https://evil.example");
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", "http://0.0.0.0:18130");
            using var folder = new TempFolder();

            var builder = KioskFingerprintHelperProgram.CreateBuilder(folder.FullPath);

#if DEBUG
            Assert.Equal(Environments.Development, builder.Environment.EnvironmentName);
#else
            // Bản phát hành: luôn Production, máy đọc giả lập và http://localhost không chạy được.
            Assert.Equal(Environments.Production, builder.Environment.EnvironmentName);
#endif
            Assert.Null(builder.Configuration["Helper:AllowedOrigin"]);
            Assert.Null(builder.Configuration["urls"]);
        }
        finally
        {
            foreach (var (name, value) in saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    private static string ProductionSettings(string? extraEndpoint = null)
    {
        var settings = new Dictionary<string, object>
        {
            ["Helper"] = new { AllowedOrigin = HelperHost.Origin },
            ["Reader"] = new { Kind = "SecuGen" },
            ["SecuGen"] = new { LibraryPath = FakeSdk.LibraryPath, QualityMinimum = 50, FakeDetectionLevel = 0 },
        };
        if (extraEndpoint is not null)
        {
            settings["Kestrel"] = new { Endpoints = new { Them = new { Url = extraEndpoint } } };
            settings["urls"] = "http://127.0.0.1:18132";
        }

        return JsonSerializer.Serialize(settings);
    }

    private static HttpClient CreateClient()
    {
        // Không đi qua proxy của máy chạy test.
        var client = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        {
            BaseAddress = new Uri(HelperHost.Address),
            Timeout = TimeSpan.FromSeconds(10),
        };
        client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", HelperHost.Origin);
        return client;
    }

    private static async Task<HttpResponseMessage> WaitForStatusAsync(HttpClient client, Task<int> run)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            if (run.IsCompleted)
            {
                Assert.Fail($"Chương trình đã dừng với mã {await run}.");
            }

            try
            {
                return await client.GetAsync("/v1/status");
            }
            catch (HttpRequestException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }
        }
    }

    /// <summary>Gửi nguyên văn một yêu cầu; đọc một lần, hoặc đọc tới khi chương trình đóng kết nối (<paramref name="untilClosed"/>).</summary>
    private static async Task<string> SendRawAsync(string request, bool untilClosed = false)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(IPAddress.Loopback, KioskFingerprintHelperProgram.Port);
        await socket.SendAsync(Encoding.ASCII.GetBytes(request));
        var answer = new StringBuilder();
        var buffer = new byte[4096];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            int received;
            try
            {
                received = await socket.ReceiveAsync(buffer, SocketFlags.None, timeout.Token);
            }
            catch (SocketException ex) when (untilClosed && answer.Length > 0 && ex.SocketErrorCode == SocketError.ConnectionReset)
            {
                // Kestrel đóng kết nối khi thân yêu cầu còn phần chưa đọc: hệ điều hành có thể báo reset sau khi đã gửi câu trả lời.
                return answer.ToString();
            }

            answer.Append(Encoding.ASCII.GetString(buffer, 0, received));
            if (received == 0 || !untilClosed)
            {
                return answer.ToString();
            }
        }
    }
}
