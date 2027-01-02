using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Readers.SecuGen;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KioskFingerprint.Helper;

/// <summary>
/// Chương trình điểm chỉ trên kiosk Windows (quyết định 130). Task Scheduler chạy <c>dotnet KioskFingerprint.Helper.dll</c>
/// dưới tài khoản LOCAL SERVICE lúc khởi động máy và mỗi phút (bỏ qua nếu đang chạy). Mã thoát: 0 dừng bình thường, 2 cấu hình
/// sai, 3 không mở được đúng cổng 127.0.0.1:18130, 4 máy đọc treo (canh giờ).
/// </summary>
internal static class KioskFingerprintHelperProgram
{
    public const int Port = 18130;

    /// <summary>Header Host duy nhất được nhận (chặn DNS rebinding).</summary>
    public const string ListenHost = "127.0.0.1:18130";

    /// <summary>Địa chỉ duy nhất được nghe; kiểm lại sau khi chạy.</summary>
    public const string ListenAddress = "http://127.0.0.1:18130";

    public const int ExitConfiguration = 2;

    public const int ExitListen = 3;

    public const int ExitWatchdog = 4;

    /// <summary>Tên nhóm nhật ký của chương trình (lời nhắn bắt đầu bằng "BTH-DOP DiemChi:").</summary>
    public const string LogCategory = "KioskFingerprint.Helper";

    public const string SettingsFile = "appsettings.json";

    public const string DevelopmentSettingsFile = "appsettings.Development.json";

    /// <summary>Không nhận tham số dòng lệnh: cấu hình chỉ ở appsettings.json cạnh file chương trình.</summary>
    public static Task<int> Main() => MainAsync(AppContext.BaseDirectory, CancellationToken.None);

    internal static Task<int> MainAsync(string baseDirectory, CancellationToken cancellationToken) =>
        LoadSettingsAndRunAsync(CreateBuilder(baseDirectory), cancellationToken);

    /// <summary>
    /// Đọc appsettings.json (qua <see cref="IHostEnvironment.ContentRootFileProvider"/>) rồi chạy. Đọc không được (thiếu file,
    /// tài khoản chạy chương trình không được đọc, file không phải JSON) thì ghi nhật ký và trả mã 2, không ném lỗi ra ngoài.
    /// </summary>
    internal static async Task<int> LoadSettingsAndRunAsync(WebApplicationBuilder builder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(builder);
        try
        {
            AddSettingsFiles(builder.Configuration, builder.Environment);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or InvalidDataException or FormatException)
        {
            // Chưa dựng được chương trình: ghi nhật ký bằng các bộ ghi đã cấu hình cho bộ dựng (Event Viewer trên kiosk).
            using var services = builder.Services.BuildServiceProvider();
            services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory).LogCritical(
                "BTH-DOP DiemChi: không đọc được {File} trong {Folder} ({Error}): thiếu file, tài khoản chạy chương trình (LOCAL SERVICE) không được đọc file, hoặc file không phải JSON hợp lệ. Chương trình không chạy; chạy lại script cài trên kiosk.",
                SettingsFile,
                builder.Environment.ContentRootPath,
                ex.InnerException is { } inner ? $"{ex.GetType().Name}: {ex.Message} {inner.Message}" : $"{ex.GetType().Name}: {ex.Message}");
            return ExitConfiguration;
        }

        return await RunAsync(builder, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Dựng chương trình, chưa đọc file cấu hình. Dùng bộ dựng rỗng (CreateEmptyBuilder): không đọc tham số dòng lệnh, biến môi
    /// trường, user secrets hay appsettings mặc định, không nạp hosting startup, không đọc mục Kestrel/urls trong cấu hình.
    /// Bản phát hành (Release) luôn là môi trường Production (ISS-13), nên máy đọc giả lập và địa chỉ http://localhost không
    /// bao giờ chạy được trên kiosk; bản Debug trên máy phát triển theo ASPNETCORE_ENVIRONMENT hoặc DOTNET_ENVIRONMENT.
    /// <paramref name="environmentName"/> chỉ dùng cho kiểm thử.
    /// </summary>
    internal static WebApplicationBuilder CreateBuilder(string baseDirectory, string? environmentName = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            Args = [],
            ContentRootPath = baseDirectory,
            EnvironmentName = environmentName ?? DefaultEnvironmentName(),
        });
        builder.Configuration.Sources.Clear();
        ConfigureLogging(builder.Logging, builder.Environment.IsDevelopment());
        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = HelperEndpoints.MaxRequestBodyBytes;
            options.Limits.MaxConcurrentConnections = 16;
            options.Limits.MaxConcurrentUpgradedConnections = 0;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);

            // Chỉ 127.0.0.1 (không IPv6, không mạng ngoài), chỉ HTTP/1.1.
            options.Listen(IPAddress.Loopback, Port, listen => listen.Protocols = HttpProtocols.Http1);
        });
        return builder;
    }

    /// <summary>
    /// appsettings.json (bắt buộc) cạnh file chương trình (thư mục gốc của bộ dựng); thêm appsettings.Development.json ở môi
    /// trường Development.
    /// </summary>
    internal static void AddSettingsFiles(IConfigurationBuilder configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        configuration.AddJsonFile(environment.ContentRootFileProvider, SettingsFile, optional: false, reloadOnChange: false);
        if (environment.IsDevelopment())
        {
            configuration.AddJsonFile(environment.ContentRootFileProvider, DevelopmentSettingsFile, optional: true, reloadOnChange: false);
        }
    }

    /// <summary>
    /// Nhật ký: trên Windows ghi vào Event Viewer (<see cref="AddEventLog"/>); in ra màn hình chỉ ở môi trường Development. Nhóm
    /// Microsoft và System chỉ từ mức Warning; chương trình ghi từ mức Information. Không bao giờ ghi ảnh vân tay.
    /// </summary>
    internal static void ConfigureLogging(ILoggingBuilder logging, bool development)
    {
        ArgumentNullException.ThrowIfNull(logging);
        logging.ClearProviders();
        logging.SetMinimumLevel(LogLevel.Information);
        logging.AddFilter("Microsoft", LogLevel.Warning);
        logging.AddFilter("System", LogLevel.Warning);
        if (OperatingSystem.IsWindows())
        {
            AddEventLog(logging);
        }

        if (development)
        {
            logging.AddSimpleConsole(options => options.SingleLine = true);
        }
    }

    /// <summary>
    /// Event Viewer với cài đặt mặc định (D3): nhật ký Application, nguồn ".NET Runtime" (có sẵn nên không cần quyền quản trị để
    /// tạo nguồn), mã sự kiện 1000. Không đặt SourceName hay LogName: đặt tên nguồn, kể cả ".NET Runtime", thì thư viện ghi mã
    /// sự kiện 0.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static void AddEventLog(ILoggingBuilder logging) => logging.AddEventLog();

    /// <summary>Chạy tới khi dừng; trả mã thoát.</summary>
    internal static async Task<int> RunAsync(WebApplicationBuilder builder, CancellationToken cancellationToken)
    {
        var app = Build(builder);
        await using (app.ConfigureAwait(false))
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
            try
            {
                await app.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ConfigurationFailures(ex) is { } failures)
            {
                logger.LogCritical("BTH-DOP DiemChi: cấu hình sai, chương trình không chạy. {Errors}", string.Join(" ", failures));
                return ExitConfiguration;
            }
            catch (Exception ex) when (ex is IOException or SocketException)
            {
                logger.LogCritical(
                    "BTH-DOP DiemChi: không mở được cổng {Address} ({Error}). Có thể chương trình điểm chỉ đang chạy, hoặc một chương trình khác dùng cổng này.",
                    ListenAddress,
                    ex.Message);
                return ExitListen;
            }

            var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
            if (!IsExpectedListenAddress(addresses))
            {
                logger.LogCritical(
                    "BTH-DOP DiemChi: chương trình nghe sai địa chỉ ({Addresses}), chỉ được nghe {Address}; dừng. Xóa mục Kestrel hoặc urls khỏi cấu hình.",
                    addresses is null ? "(không rõ)" : string.Join(", ", addresses),
                    ListenAddress);
                await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
                return ExitListen;
            }

            var settings = app.Services.GetRequiredService<IOptions<HelperSettings>>().Value;
            logger.LogInformation(
                "BTH-DOP DiemChi: chương trình điểm chỉ {Version} đã chạy tại {Address} cho trang {Origin}, máy đọc {Reader}.",
                HelperEndpoints.HelperVersion,
                ListenAddress,
                settings.AllowedOrigin,
                app.Services.GetRequiredService<IFingerprintReader>().Description);
            await app.WaitForShutdownAsync(cancellationToken).ConfigureAwait(false);
            var code = app.Services.GetRequiredService<HelperExit>().Code;
            logger.LogInformation("BTH-DOP DiemChi: chương trình điểm chỉ đã dừng (mã thoát {Code}).", code);
            return code;
        }
    }

    /// <summary>
    /// Đăng ký dịch vụ và đường dẫn. Kiểm thử gọi hàm này với máy chủ thử (TestServer) và có thể đăng ký sẵn máy đọc, đồng hồ
    /// riêng trước khi gọi.
    /// </summary>
    public static WebApplication Build(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        services.AddOptions<HelperSettings>()
            .Configure<IConfiguration, IHostEnvironment>((settings, configuration, environment) =>
                settings.Load(configuration, environment.IsDevelopment()))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<HelperSettings>, HelperSettingsValidator>();
        services.AddOptions<ReaderWatchdogOptions>();
        services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        });
        services.AddRoutingCore();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(ImageBuffers.Pinned);
        services.TryAddSingleton<IFingerprintReader>(CreateReader);
        services.AddSingleton<HelperExit>();
        services.AddSingleton<ReaderWatchdog>();
        services.AddSingleton<CaptureCoordinator>();
        services.AddSingleton<RejectedRequestLog>();

        var app = builder.Build();
        app.UseMiddleware<RequestGuard>();
        app.UseRouting();
        app.MapGet("/v1/status", HelperEndpoints.StatusAsync);
        app.MapPost("/v1/capture", HelperEndpoints.CaptureAsync);
        return app;
    }

    /// <summary>Chỉ đúng một địa chỉ http://127.0.0.1:18130 (bắt được cấu hình Kestrel, urls thêm cổng khác).</summary>
    internal static bool IsExpectedListenAddress(ICollection<string>? addresses) =>
        addresses is { Count: 1 } && string.Equals(addresses.First(), ListenAddress, StringComparison.Ordinal);

    /// <summary>Bản phát hành: luôn Production. Bản Debug: theo biến môi trường như ASP.NET Core, mặc định Production.</summary>
    private static string DefaultEnvironmentName()
    {
#if DEBUG
        foreach (var name in (string[])["ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT"])
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
            {
                return value;
            }
        }
#endif
        return Environments.Production;
    }

    /// <summary>Lỗi cấu hình phát hiện khi khởi động (ValidateOnStart), hoặc null nếu là lỗi khác.</summary>
    private static IReadOnlyList<string>? ConfigurationFailures(Exception exception) => exception switch
    {
        OptionsValidationException validation => [.. validation.Failures],
        AggregateException aggregate when aggregate.InnerExceptions.Count > 0
            && aggregate.InnerExceptions.All(inner => inner is OptionsValidationException) =>
            [.. aggregate.InnerExceptions.Cast<OptionsValidationException>().SelectMany(inner => inner.Failures)],
        _ => null,
    };

    private static IFingerprintReader CreateReader(IServiceProvider services)
    {
        var settings = services.GetRequiredService<IOptions<HelperSettings>>().Value;
        if (settings.ReaderKind == ReaderKind.Simulated)
        {
            return new SimulatedFingerprintReader(settings.SimulatedBehavior);
        }

        if (OperatingSystem.IsWindows())
        {
            return new SecuGenFingerprintReader(
                new SecuGenNativeApi(settings.LibraryPath),
                settings.LibraryPath,
                settings.QualityMinimum,
                settings.FakeDetectionLevel,
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<ImageBufferAllocator>(),
                services.GetRequiredService<ILogger<SecuGenFingerprintReader>>());
        }

        return new UnavailableFingerprintReader("SecuGen (chỉ chạy trên Windows)", ReaderProblem.SdkMissing);
    }
}
