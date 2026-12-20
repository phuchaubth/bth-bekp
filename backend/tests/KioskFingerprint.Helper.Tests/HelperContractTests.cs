using System.Net;
using System.Text.Json;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Tests.Support;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Giao kèo 1 (GET /v1/status, POST /v1/capture) với máy đọc giả lập: mọi cách trả lời của máy đọc giả lập ra đúng mã HTTP và
/// mã lỗi mà trang kiosk hiểu (fingerprintHelper.ts). Ảnh là ảnh tổng hợp, không lấy từ ngón tay người thật.
/// </summary>
public sealed class HelperContractTests
{
    /// <summary>Độ dài Base64 lớn nhất trang kiosk nhận (ảnh 512 KB).</summary>
    private const int MaxBase64Length = (((512 * 1024) + 2) / 3) * 4;

    [Fact]
    public async Task Status_ReaderReady_ReturnsContract1Fields()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();

        using var response = await client.GetAsync("/v1/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        HttpAssert.CorsForKioskOrigin(response);
        var body = await HttpAssert.JsonAsync(response);
        Assert.Equal(["contract", "helperVersion", "ready", "busy", "reader", "problem"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, body.GetProperty("contract").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("helperVersion").GetString()));
        Assert.True(body.GetProperty("ready").GetBoolean());
        Assert.False(body.GetProperty("busy").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("problem").ValueKind);
        var reader = body.GetProperty("reader");
        Assert.Equal(["model", "width", "height", "dpi"], reader.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Máy đọc (giả lập)", reader.GetProperty("model").GetString());
        Assert.Equal(300, reader.GetProperty("width").GetInt32());
        Assert.Equal(400, reader.GetProperty("height").GetInt32());
        Assert.Equal(500, reader.GetProperty("dpi").GetInt32());
    }

    [Theory]
    [InlineData("Ok")]
    [InlineData("ok")]
    [InlineData("NoFinger")]
    [InlineData("PoorQuality")]
    [InlineData("FakeFinger")]
    [InlineData("Slow")]
    public async Task Status_ReaderPluggedIn_IsReady(string behavior)
    {
        await using var helper = await HelperHost.StartAsync(new Dictionary<string, string?> { ["Simulated:Behavior"] = behavior });
        using var client = helper.CreateClient();

        var body = await StatusAsync(client);

        Assert.True(body.GetProperty("ready").GetBoolean());
        Assert.Equal(JsonValueKind.Object, body.GetProperty("reader").ValueKind);
    }

    [Theory]
    [InlineData("ReaderMissing", "reader_missing")]
    [InlineData("SdkMissing", "sdk_missing")]
    [InlineData("ReaderError", "reader_error")]
    public async Task Status_ReaderProblem_IsNotReadyWithProblemCode(string behavior, string problem)
    {
        await using var helper = await HelperHost.StartAsync(new Dictionary<string, string?> { ["Simulated:Behavior"] = behavior });
        using var client = helper.CreateClient();

        var body = await StatusAsync(client);

        Assert.False(body.GetProperty("ready").GetBoolean());
        Assert.False(body.GetProperty("busy").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("reader").ValueKind);
        Assert.Equal(problem, body.GetProperty("problem").GetString());
    }

    [Fact]
    public async Task Capture_Ok_ReturnsGray8BitPngOfTheSyntheticImage()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();

        using var response = await client.PostAsync("/v1/capture", HttpAssert.JsonBody());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        HttpAssert.CorsForKioskOrigin(response);
        HttpAssert.NoStore(response);
        var body = await HttpAssert.JsonAsync(response);
        Assert.Equal(["contract", "image", "width", "height", "dpi", "quality"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, body.GetProperty("contract").GetInt32());
        Assert.Equal(300, body.GetProperty("width").GetInt32());
        Assert.Equal(400, body.GetProperty("height").GetInt32());
        Assert.Equal(500, body.GetProperty("dpi").GetInt32());
        Assert.Equal(80, body.GetProperty("quality").GetInt32());

        // Base64 thuần (không có tiền tố data:), đúng điều kiện trang kiosk kiểm tra.
        var image = body.GetProperty("image").GetString()!;
        Assert.StartsWith("iVBORw0KGgo", image, StringComparison.Ordinal);
        Assert.Equal(0, image.Length % 4);
        Assert.InRange(image.Length, 1, MaxBase64Length);

        var png = PngFile.ReadGray(Convert.FromBase64String(image));
        Assert.Equal((300, 400), (png.Width, png.Height));
        Assert.Equal(8, png.BitDepth);
        Assert.Equal(0, png.ColorType);
        Assert.Equal(0, png.Interlace);
        Assert.Equal(SimulatedFingerprintReader.CreateImage(), png.Pixels);
        Assert.InRange(PngFile.DarkRatio(png.Pixels), 0.01, 0.95);
    }

    [Theory]
    [InlineData("NoFinger", HttpStatusCode.UnprocessableEntity, "no_finger")]
    [InlineData("PoorQuality", HttpStatusCode.UnprocessableEntity, "poor_quality")]
    [InlineData("FakeFinger", HttpStatusCode.UnprocessableEntity, "fake_finger")]
    [InlineData("ReaderMissing", HttpStatusCode.ServiceUnavailable, "reader_missing")]
    [InlineData("SdkMissing", HttpStatusCode.ServiceUnavailable, "sdk_missing")]
    [InlineData("ReaderError", HttpStatusCode.InternalServerError, "reader_error")]
    public async Task Capture_SimulatedFailure_ReturnsStatusAndCodeTheKioskPageCanRead(string behavior, HttpStatusCode status, string code)
    {
        await using var helper = await HelperHost.StartAsync(new Dictionary<string, string?> { ["Simulated:Behavior"] = behavior });
        using var client = helper.CreateClient();

        using var response = await client.PostAsync("/v1/capture", HttpAssert.JsonBody());

        await HttpAssert.ErrorAsync(response, status, code);
        // Có header CORS: trang kiosk đọc được mã lỗi để báo cho người bệnh.
        HttpAssert.CorsForKioskOrigin(response);
        HttpAssert.NoStore(response);
    }

    [Fact]
    public async Task Capture_SlowFinger_IsBusyMeanwhileThenAbortReleasesReader()
    {
        var reader = new SignallingReader(new SimulatedFingerprintReader(SimulatedBehavior.Slow, TimeSpan.FromSeconds(30)));
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var abort = new CancellationTokenSource();

        var first = client.PostAsync("/v1/capture", HttpAssert.JsonBody(), abort.Token);
        await reader.CaptureStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var busy = await StatusAsync(client);
        Assert.True(busy.GetProperty("busy").GetBoolean());

        // Đang lấy dấu: trạng thái báo bận, không có thông tin máy đọc; lấy dấu lần hai bị từ chối ngay.
        Assert.False(busy.GetProperty("ready").GetBoolean());
        Assert.Equal(JsonValueKind.Null, busy.GetProperty("reader").ValueKind);
        Assert.Equal(JsonValueKind.Null, busy.GetProperty("problem").ValueKind);
        using (var second = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            await HttpAssert.ErrorAsync(second, HttpStatusCode.Conflict, "busy");
            HttpAssert.CorsForKioskOrigin(second);
        }

        // Trang kiosk thôi chờ: máy đọc dừng, khóa được trả.
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        var ready = await WaitForStatusAsync(client, status => !status.GetProperty("busy").GetBoolean());
        Assert.True(ready.GetProperty("ready").GetBoolean());
    }

    [Fact]
    public async Task Capture_SlowFingerShorterThanTimeout_Succeeds()
    {
        var reader = new SimulatedFingerprintReader(SimulatedBehavior.Slow, TimeSpan.FromMilliseconds(300));
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        using var response = await client.PostAsync("/v1/capture", HttpAssert.JsonBody());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Máy đọc chờ ngón tay đúng 15 giây (màn hình kiosk ghi "tối đa 15 giây"), ít hơn 20 giây trang kiosk chờ cả lượt lấy dấu
    /// (CAPTURE_TIMEOUT_MS trong fingerprintHelper.ts): trang thôi chờ thì máy đọc cũng đã thôi chờ, không còn giữ máy đọc và báo bận
    /// với người bệnh kế tiếp.
    /// </summary>
    [Fact]
    public async Task Capture_GivesTheReader15Seconds_LessThanThe20SecondsThePageWaits()
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        using (var response = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal([TimeSpan.FromSeconds(15)], reader.Timeouts);
    }

    [Fact]
    public void ErrorCodes_AreExactlyTheCodesOfContract1()
    {
        var codes = Enum.GetValues<CaptureError>().Where(error => error != CaptureError.Cancelled).Select(HelperEndpoints.ErrorCode);

        Assert.Equal(["busy", "no_finger", "poor_quality", "fake_finger", "reader_missing", "sdk_missing", "reader_error"], codes);
        Assert.Equal(["reader_missing", "sdk_missing", "reader_error"], Enum.GetValues<ReaderProblem>().Select(HelperEndpoints.ProblemCode));
        Assert.Equal("cancelled", HelperEndpoints.ErrorCode(CaptureError.Cancelled));
        Assert.Equal(499, HelperEndpoints.ErrorStatus(CaptureError.Cancelled));
    }

    private static async Task<JsonElement> StatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/v1/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await HttpAssert.JsonAsync(response);
    }

    private static async Task<JsonElement> WaitForStatusAsync(HttpClient client, Func<JsonElement, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var status = await StatusAsync(client);
            if (condition(status))
            {
                return status;
            }

            Assert.True(DateTime.UtcNow < deadline, $"Trạng thái không đổi như chờ: {status}");
            await Task.Delay(20);
        }
    }
}
