using System.Diagnostics;
using System.Net;
using System.Text.Json;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Mỗi lúc chỉ một việc chạm vào máy đọc (ISS-20): kiểm tra trạng thái và lấy dấu dùng chung một khóa; đang bận thì trạng
/// thái báo <c>busy:true</c> mà không mở máy đọc, lấy dấu báo 409. Hủy từ trang kiosk dừng máy đọc và trả khóa. Máy đọc treo
/// quá giới hạn thì chương trình tự dừng với mã 4.
/// </summary>
public sealed class ConcurrencyTests
{
    [Fact]
    public async Task StatusDuringCapture_IsBusyWithoutOpeningReader()
    {
        var reader = new ScriptedReader();
        reader.HoldCaptures();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        var capture = client.PostAsync("/v1/capture", HttpAssert.JsonBody());
        await reader.CaptureStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var status = await StatusAsync(client);
        Assert.True(status.GetProperty("busy").GetBoolean());
        Assert.False(status.GetProperty("ready").GetBoolean());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("reader").ValueKind);
        using (var second = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            await HttpAssert.ErrorAsync(second, HttpStatusCode.Conflict, "busy");
        }

        Assert.Equal(0, reader.Probes);
        Assert.Equal(1, reader.Captures);

        reader.ReleaseCaptures();
        using (var first = await capture.WaitAsync(TimeSpan.FromSeconds(10)))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        Assert.True((await StatusAsync(client)).GetProperty("ready").GetBoolean());
        Assert.Equal(1, reader.Probes);
        Assert.Equal(1, reader.MaxActive);
    }

    [Fact]
    public async Task CaptureDuringStatusProbe_Is409AndSecondProbeIsBusy()
    {
        var reader = new ScriptedReader();
        reader.HoldProbes();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        // Kiểm tra trạng thái và lấy dấu cùng lúc: chỉ một bên mở máy đọc.
        var probe = client.GetAsync("/v1/status");
        await reader.ProbeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using (var capture = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            await HttpAssert.ErrorAsync(capture, HttpStatusCode.Conflict, "busy");
        }

        Assert.True((await StatusAsync(client)).GetProperty("busy").GetBoolean());
        Assert.Equal(1, reader.Probes);
        Assert.Equal(0, reader.Captures);

        reader.ReleaseProbes();
        using (var first = await probe.WaitAsync(TimeSpan.FromSeconds(10)))
        {
            var body = await HttpAssert.JsonAsync(first);
            Assert.True(body.GetProperty("ready").GetBoolean());
        }

        using (var capture = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            Assert.Equal(HttpStatusCode.OK, capture.StatusCode);
        }

        Assert.Equal(1, reader.MaxActive);
    }

    [Fact]
    public async Task ManyStatusAndCaptureRequestsAtOnce_ReaderNeverRunsTwoAtATime()
    {
        var reader = new ScriptedReader(workDuration: TimeSpan.FromMilliseconds(30));
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        var statusTasks = Enumerable.Range(0, 12).Select(_ => client.GetAsync("/v1/status")).ToArray();
        var captureTasks = Enumerable.Range(0, 12).Select(_ => client.PostAsync("/v1/capture", HttpAssert.JsonBody())).ToArray();
        var statuses = await Task.WhenAll(statusTasks);
        var captures = await Task.WhenAll(captureTasks);
        try
        {
            Assert.Equal(1, reader.MaxActive);
            var ready = 0;
            foreach (var response in statuses)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var body = await HttpAssert.JsonAsync(response);
                var isReady = body.GetProperty("ready").GetBoolean();
                Assert.NotEqual(isReady, body.GetProperty("busy").GetBoolean());
                ready += isReady ? 1 : 0;
            }

            Assert.All(captures, response => Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));
            // Mỗi trả lời "sẵn sàng" là một lần mở máy đọc; mỗi ảnh là một lần lấy dấu; trả lời bận không mở máy đọc.
            Assert.Equal(reader.Captures, captures.Count(response => response.StatusCode == HttpStatusCode.OK));
            Assert.Equal(reader.Probes, ready);
        }
        finally
        {
            foreach (var response in statuses.Concat(captures))
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task AbortedCapture_StopsReaderWithinASecondAndReleasesLock()
    {
        var reader = new ScriptedReader();
        reader.HoldCaptures();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();
        using var abort = new CancellationTokenSource();

        var capture = client.PostAsync("/v1/capture", HttpAssert.JsonBody(), abort.Token);
        await reader.CaptureStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var watch = Stopwatch.StartNew();
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => capture);
        while (reader.Cancelled == 0 && watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10);
        }

        Assert.Equal(1, reader.Cancelled);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Máy đọc dừng sau {watch.Elapsed}.");

        // Khóa đã được trả: lần lấy dấu sau chạy bình thường.
        reader.ReleaseCaptures();
        var status = await WaitForAsync(client, body => !body.GetProperty("busy").GetBoolean());
        Assert.True(status.GetProperty("ready").GetBoolean());
        using var next = await client.PostAsync("/v1/capture", HttpAssert.JsonBody());
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
    }

    [Fact]
    public async Task ReaderWork_RunsOnItsOwnBackgroundThreadNotOnTheThreadPool()
    {
        // Thư viện của hãng chặn tới 15 giây mỗi lần lấy dấu: không được giữ luồng của thread pool (luồng xử lý yêu cầu).
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        Assert.True((await StatusAsync(client)).GetProperty("ready").GetBoolean());
        using (var capture = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            Assert.Equal(HttpStatusCode.OK, capture.StatusCode);
        }

        Assert.Equal(["probe", "capture"], reader.Threads.Select(thread => thread.Call));
        Assert.All(reader.Threads, thread =>
        {
            Assert.False(thread.IsThreadPoolThread, $"{thread.Call} chạy trên luồng của thread pool.");
            Assert.True(thread.IsBackground, $"{thread.Call} chạy trên luồng không phải luồng nền (chặn chương trình dừng).");
        });
    }

    [Fact]
    public async Task ReaderHangingPastLimit_StopsProgramWithExitCode4()
    {
        var reader = new ScriptedReader();
        reader.HoldCaptures();
        await using var helper = await HelperHost.StartAsync(
            reader: reader,
            services: services => services.Configure<ReaderWatchdogOptions>(options => options.Limit = TimeSpan.FromMilliseconds(200)));
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = helper.Service<IHostApplicationLifetime>().ApplicationStopping.Register(() => stopping.TrySetResult());
        using var client = helper.CreateClient();

        var capture = client.PostAsync("/v1/capture", HttpAssert.JsonBody());
        await stopping.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(KioskFingerprintHelperProgram.ExitWatchdog, helper.Service<HelperExit>().Code);
        Assert.Contains(helper.Logs.Entries, entry => entry.Level == LogLevel.Critical && entry.Message.Contains("không trả lời", StringComparison.Ordinal));

        reader.ReleaseCaptures();
        using var response = await capture.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task NormalCapture_DoesNotTripWatchdog()
    {
        await using var helper = await HelperHost.StartAsync(
            services: services => services.Configure<ReaderWatchdogOptions>(options => options.Limit = TimeSpan.FromSeconds(1)));
        using var client = helper.CreateClient();

        using (var response = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Đồng hồ canh giờ của lần lấy dấu đã xong phải được hủy: chờ quá giới hạn mà chương trình vẫn chạy.
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.False(helper.Service<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
        Assert.Equal(0, helper.Service<HelperExit>().Code);
    }

    private static async Task<JsonElement> StatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/v1/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await HttpAssert.JsonAsync(response);
    }

    private static async Task<JsonElement> WaitForAsync(HttpClient client, Func<JsonElement, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var status = await StatusAsync(client);
            if (condition(status) || DateTime.UtcNow > deadline)
            {
                return status;
            }

            await Task.Delay(20);
        }
    }
}
