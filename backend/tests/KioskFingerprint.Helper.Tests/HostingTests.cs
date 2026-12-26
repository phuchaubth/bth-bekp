using KioskFingerprint.Helper.Tests.Support;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Extensions.Options;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Cài đặt máy chủ và nhật ký của chương trình thật (bộ dựng của bản chạy trên kiosk, chưa mở cổng): giới hạn của Kestrel, thời
/// gian chờ khi dừng, bộ lọc nhật ký, Event Viewer với cài đặt mặc định (nguồn ".NET Runtime", mã sự kiện 1000, D3). Kiểm
/// được trên Linux: chỉ xem dịch vụ đã đăng ký, không tạo bộ ghi Event Viewer.
/// </summary>
public sealed class HostingTests
{
    [Fact]
    public async Task ProductionBuilder_PinsKestrelLimitsAndShutdownTimeout()
    {
        using var folder = new TempFolder();
        var builder = KioskFingerprintHelperProgram.CreateBuilder(folder.FullPath, Environments.Production);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Helper:AllowedOrigin"] = HelperHost.Origin,
            ["SecuGen:LibraryPath"] = FakeSdk.LibraryPath,
        });
        await using var app = KioskFingerprintHelperProgram.Build(builder);

        var kestrel = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;

        Assert.False(kestrel.AddServerHeader);
        Assert.Equal(1024, kestrel.Limits.MaxRequestBodySize);
        Assert.Equal(16, kestrel.Limits.MaxConcurrentConnections);
        Assert.Equal(0, kestrel.Limits.MaxConcurrentUpgradedConnections);
        Assert.Equal(TimeSpan.FromSeconds(5), kestrel.Limits.RequestHeadersTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), app.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfigureLogging_MicrosoftAndSystemFromWarningHelperFromInformation(bool development)
    {
        var logs = new LogCapture();
        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            KioskFingerprintHelperProgram.ConfigureLogging(logging, development);

            // Giữ nguyên bộ lọc của chương trình, chỉ thay nơi ghi bằng bộ ghi của test.
            logging.ClearProviders();
            logging.AddProvider(logs);
        });
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<ILoggerFactory>();

        foreach (var category in (string[])["Microsoft.AspNetCore.Hosting.Diagnostics", "Microsoft.AspNetCore.Routing.EndpointMiddleware", "System.Net.Http.HttpClient.Default", KioskFingerprintHelperProgram.LogCategory, "KioskFingerprint.Helper.CaptureCoordinator"])
        {
            var logger = factory.CreateLogger(category);
            logger.LogDebug("gỡ lỗi");
            logger.LogInformation("thông tin");
            logger.LogWarning("cảnh báo");
        }

        Assert.Equal(
            [
                ("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning),
                ("Microsoft.AspNetCore.Routing.EndpointMiddleware", LogLevel.Warning),
                ("System.Net.Http.HttpClient.Default", LogLevel.Warning),
                (KioskFingerprintHelperProgram.LogCategory, LogLevel.Information),
                (KioskFingerprintHelperProgram.LogCategory, LogLevel.Warning),
                ("KioskFingerprint.Helper.CaptureCoordinator", LogLevel.Information),
                ("KioskFingerprint.Helper.CaptureCoordinator", LogLevel.Warning),
            ],
            logs.Entries.Select(entry => (entry.Category, entry.Level)));
    }

#pragma warning disable CA1416 // Chỉ xem dịch vụ đã đăng ký và đọc cài đặt; không tạo bộ ghi Event Viewer (chỉ có trên Windows).
    [Fact]
    public void AddEventLog_UsesDefaultSettingsSoEntriesAreDotNetRuntimeEventId1000()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => KioskFingerprintHelperProgram.AddEventLog(logging));

        var registration = Assert.Single(services, service => service.ServiceType == typeof(ILoggerProvider));
        Assert.Equal(typeof(EventLogLoggerProvider), registration.ImplementationType);
        Assert.Null(registration.ImplementationInstance);
        Assert.Null(registration.ImplementationFactory);
        Assert.DoesNotContain(
            services,
            service => service.ServiceType == typeof(IConfigureOptions<EventLogSettings>) || service.ServiceType == typeof(IPostConfigureOptions<EventLogSettings>));

        // Bộ ghi Event Viewer lấy cài đặt từ IOptions<EventLogSettings>: để trống tên nguồn và tên nhật ký thì thư viện dùng
        // nguồn ".NET Runtime", nhật ký Application và mã sự kiện 1000; đặt tên nguồn (kể cả ".NET Runtime") thì mã sự kiện 0.
        using var provider = services.BuildServiceProvider();
        var settings = provider.GetRequiredService<IOptions<EventLogSettings>>().Value;
        Assert.True(string.IsNullOrEmpty(settings.SourceName), $"SourceName = {settings.SourceName}");
        Assert.True(string.IsNullOrEmpty(settings.LogName), $"LogName = {settings.LogName}");
        Assert.Null(settings.Filter);
    }
#pragma warning restore CA1416
}
