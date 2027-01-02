using KioskFingerprint.Helper.Readers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KioskFingerprint.Helper.Tests.Support;

/// <summary>
/// Chương trình điểm chỉ chạy trên máy chủ thử (TestServer, không mở cổng thật) với cấu hình trong bộ nhớ: trang kiosk giả lập
/// https://phieudongthuan.benhvien.example, máy đọc giả lập. Nhật ký giữ trong bộ nhớ để kiểm tra.
/// </summary>
internal sealed class HelperHost : IAsyncDisposable
{
    public const string Origin = "https://phieudongthuan.benhvien.example";

    public const string Address = "http://127.0.0.1:18130";

    private HelperHost(WebApplication app, LogCapture logs)
    {
        App = app;
        Logs = logs;
    }

    public WebApplication App { get; }

    public LogCapture Logs { get; }

    /// <summary>
    /// Dựng chương trình chưa chạy. <paramref name="settings"/> ghi đè cấu hình mặc định (giá trị null là bỏ khóa đó);
    /// <paramref name="reader"/> thay máy đọc theo cấu hình.
    /// </summary>
    public static WebApplicationBuilder CreateBuilder(
        IReadOnlyDictionary<string, string?>? settings = null,
        string environment = "Development",
        IFingerprintReader? reader = null,
        Action<IServiceCollection>? services = null,
        LogCapture? logs = null)
    {
        // Bộ dựng của chương trình thật (cùng dịch vụ, cùng Kestrel), chỉ thay máy chủ bằng TestServer và môi trường do test chọn.
        var builder = KioskFingerprintHelperProgram.CreateBuilder(AppContext.BaseDirectory, environment);
        builder.WebHost.UseTestServer();
        var values = new Dictionary<string, string?>
        {
            ["Helper:AllowedOrigin"] = Origin,
            ["Reader:Kind"] = "Simulated",
            ["Simulated:Behavior"] = "Ok",
        };
        if (settings is not null)
        {
            foreach (var (key, value) in settings)
            {
                values[key] = value;
            }
        }

        builder.Configuration.AddInMemoryCollection(values);
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        if (reader is not null)
        {
            builder.Services.AddSingleton(reader);
        }

        services?.Invoke(builder.Services);
        return builder;
    }

    public static async Task<HelperHost> StartAsync(
        IReadOnlyDictionary<string, string?>? settings = null,
        string environment = "Development",
        IFingerprintReader? reader = null,
        Action<IServiceCollection>? services = null)
    {
        var logs = new LogCapture();
        var app = KioskFingerprintHelperProgram.Build(CreateBuilder(settings, environment, reader, services, logs));
        await app.StartAsync();
        return new HelperHost(app, logs);
    }

    /// <summary>Trình duyệt của trang kiosk: gửi tới http://127.0.0.1:18130 (Host đúng) kèm Origin của trang.</summary>
    public HttpClient CreateClient(string? origin = Origin)
    {
        var client = App.GetTestClient();
        client.BaseAddress = new Uri(Address);
        if (origin is not null)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", origin);
        }

        return client;
    }

    public T Service<T>()
        where T : notnull => App.Services.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        await App.StopAsync();
        await App.DisposeAsync();
    }
}
