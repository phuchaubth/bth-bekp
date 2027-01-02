using System.Runtime.Versioning;
using System.Security;
using System.Text.Json;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Tests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.EventLog;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Cấu hình chỉ đọc từ appsettings.json cạnh file chương trình; thiếu, không đọc được hay sai thì ghi nhật ký và thoát với mã
/// 2 trước khi mở cổng (D4). Máy đọc giả lập và địa chỉ http://localhost chỉ ở môi trường Development. SecuGen:LibraryPath theo
/// quy tắc D5. Không có mã ghép nối (O1).
/// </summary>
public sealed class ConfigurationTests
{
    private const string LibraryToken = "{dll}";

    /// <summary>Môi trường; các khóa ghi đè "khóa=giá trị;..." ({dll} là đường dẫn sgfplib.dll giả lập đúng quy tắc); câu báo lỗi.</summary>
    public static TheoryData<string, string, string> InvalidSettings() => new()
    {
        { "Development", "Helper:AllowedOrigin=", "Thiếu Helper:AllowedOrigin" },
        { "Development", "Helper:AllowedOrigin=https://phieudongthuan.benhvien.example/kiosk", "Helper:AllowedOrigin không hợp lệ" },
        { "Development", "Helper:AllowedOrigin=http://phieudongthuan.benhvien.example", "Helper:AllowedOrigin phải dùng https" },
        { "Production", $"Helper:AllowedOrigin=http://localhost:5173;Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken}", "Helper:AllowedOrigin phải dùng https" },
        { "Development", "Reader:Kind=Camera", "Reader:Kind phải là SecuGen" },
        { "Development", "Simulated:Behavior=Explode", "Simulated:Behavior phải là một trong" },
        { "Production", "Reader:Kind=Simulated", "chỉ chạy ở môi trường Development" },
        { "Staging", "Reader:Kind=simulated", "chỉ chạy ở môi trường Development" },
        { "Production", "Reader:Kind=SecuGen", "SecuGen:LibraryPath phải là đường dẫn đầy đủ" },
        { "Production", "Reader:Kind=SecuGen;SecuGen:LibraryPath=sgfplib.dll", "SecuGen:LibraryPath phải là đường dẫn đầy đủ" },
        { "Production", "Reader:Kind=SecuGen;SecuGen:LibraryPath=sdk/sgfplib.dll", "SecuGen:LibraryPath phải là đường dẫn đầy đủ" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken}.txt", "SecuGen:LibraryPath phải là đường dẫn đầy đủ" },
        { "Production", @"Reader:Kind=SecuGen;SecuGen:LibraryPath=\\may-chu\chia-se\sgfplib.dll", "SecuGen:LibraryPath phải là đường dẫn đầy đủ" },
        { "Production", @"Reader:Kind=SecuGen;SecuGen:LibraryPath=C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\khac.dll", "không dùng đường dẫn mạng" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:QualityMinimum=0", "SecuGen:QualityMinimum phải là số nguyên 1–100" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:QualityMinimum=101", "SecuGen:QualityMinimum phải là số nguyên 1–100" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:QualityMinimum=50.5", "SecuGen:QualityMinimum phải là số nguyên 1–100" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:QualityMinimum=cao", "SecuGen:QualityMinimum phải là số nguyên 1–100" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:FakeDetectionLevel=-1", "SecuGen:FakeDetectionLevel phải là số nguyên 0–9" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:FakeDetectionLevel=10", "SecuGen:FakeDetectionLevel phải là số nguyên 0–9" },
        { "Production", $"Reader:Kind=SecuGen;SecuGen:LibraryPath={LibraryToken};SecuGen:FakeDetectionLevel=x", "SecuGen:FakeDetectionLevel phải là số nguyên 0–9" },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public async Task RunAsync_InvalidSettings_ExitsWithCode2AndLogsReason(string environment, string overrides, string expected)
    {
        var logs = new LogCapture();
        var builder = HelperHost.CreateBuilder(Parse(overrides), environment, logs: logs);

        var code = await KioskFingerprintHelperProgram.RunAsync(builder, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
        var critical = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Critical);
        Assert.Contains(expected, critical.Message, StringComparison.Ordinal);
        Assert.StartsWith("BTH-DOP DiemChi:", critical.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Mã thoát là giao ước với script cài kiosk (Get-MoTaMaThoat diễn giải LastTaskResult của tác vụ \BTH-DOP\DiemChi) và hướng dẫn
    /// triển khai mục 11: 2 cấu hình sai, 3 không mở được cổng, 4 máy đọc treo. Các test khác so với chính hằng số nên ghim số ở đây.
    /// </summary>
    [Fact]
    public void ExitCodes_AreTheNumbersTheInstallScriptAndTheGuideExplain()
    {
        Assert.Equal(2, KioskFingerprintHelperProgram.ExitConfiguration);
        Assert.Equal(3, KioskFingerprintHelperProgram.ExitListen);
        Assert.Equal(4, KioskFingerprintHelperProgram.ExitWatchdog);
    }

    [Fact]
    public async Task RunAsync_ServerNotOnExpectedAddress_StopsWithCode3()
    {
        // Máy chủ thử (TestServer) không nghe 127.0.0.1:18130: bước tự kiểm sau khi chạy phải dừng chương trình.
        var logs = new LogCapture();
        var builder = HelperHost.CreateBuilder(logs: logs);

        var code = await KioskFingerprintHelperProgram.RunAsync(builder, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitListen, code);
        Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Critical && entry.Message.Contains("nghe sai địa chỉ", StringComparison.Ordinal));
    }

    [Fact]
    public void Load_ValidSecuGenSettings_HasNoErrorsAndDefaults()
    {
        var settings = Load(
            new()
            {
                ["Helper:AllowedOrigin"] = "https://PhieuDongThuan.benhvien.example:443/",
                ["SecuGen:LibraryPath"] = FakeSdk.LibraryPath,
            },
            development: false);

        Assert.Empty(settings.Errors);
        Assert.Equal("https://phieudongthuan.benhvien.example", settings.AllowedOrigin);
        Assert.Equal(ReaderKind.SecuGen, settings.ReaderKind);
        Assert.Equal(FakeSdk.LibraryPath, settings.LibraryPath);
        Assert.Equal(50, settings.QualityMinimum);
        Assert.Equal(0, settings.FakeDetectionLevel);
    }

    [Fact]
    public void Load_SecuGenTuning_IsRead()
    {
        var settings = Load(
            new()
            {
                ["Helper:AllowedOrigin"] = HelperHost.Origin,
                ["Reader:Kind"] = "SECUGEN",
                ["SecuGen:LibraryPath"] = $"  {FakeSdk.LibraryPath}  ",
                ["SecuGen:QualityMinimum"] = "70",
                ["SecuGen:FakeDetectionLevel"] = "5",
            },
            development: false);

        Assert.Empty(settings.Errors);
        Assert.Equal(FakeSdk.LibraryPath, settings.LibraryPath);
        Assert.Equal(70, settings.QualityMinimum);
        Assert.Equal(5, settings.FakeDetectionLevel);
    }

    [Theory]
    [InlineData(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\sgfplib.dll")]
    [InlineData(@"c:\program files\secugen\fdx sdk pro\bin\x64\SGFPLIB.DLL")]
    [InlineData(@"D:/SecuGen/bin/x64/SgFpLib.dll")]
    [InlineData(@"C:\sgfplib.dll")]
    public void LibraryPath_LocalDrivePathToSgfplib_IsAcceptedWithoutTheFileExisting(string path)
    {
        Assert.False(File.Exists(path));
        Assert.True(SecuGenLibraryPath.IsValid(path));

        var settings = Load(new() { ["Helper:AllowedOrigin"] = HelperHost.Origin, ["SecuGen:LibraryPath"] = path }, development: false);

        Assert.Empty(settings.Errors);
        Assert.Equal(path, settings.LibraryPath);
    }

    [Theory]
    [InlineData(@"\\may-chu\chia-se\sgfplib.dll")]
    [InlineData(@"//may-chu/chia-se/sgfplib.dll")]
    [InlineData(@"\\?\C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\sgfplib.dll")]
    [InlineData(@"\\.\C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\sgfplib.dll")]
    [InlineData(@"\\?\UNC\may-chu\chia-se\sgfplib.dll")]
    [InlineData(@"\Program Files\SecuGen\sgfplib.dll")]
    [InlineData(@"/opt/secugen/sgfplib.dll")]
    [InlineData("sgfplib.dll")]
    [InlineData(@"bin\x64\sgfplib.dll")]
    [InlineData(@"ab\sgfplib.dll")]
    [InlineData("C:sgfplib.dll")]
    [InlineData(@"C:SecuGen\bin\x64\sgfplib.dll")]
    [InlineData("C:")]
    [InlineData("")]
    [InlineData(@"1:\sgfplib.dll")]
    [InlineData(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\sgfplib2.dll")]
    [InlineData(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\khac.dll")]
    [InlineData(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\sgfplib.dll.txt")]
    [InlineData(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\")]
    [InlineData(@"C:\SDK:luong\sgfplib.dll")]
    [InlineData(@"C:\SDK\C:\sgfplib.dll")]
    [InlineData(@"C:\SDK\*\sgfplib.dll")]
    [InlineData(@"C:\SDK\?\sgfplib.dll")]
    [InlineData(@"C:\SDK\<\sgfplib.dll")]
    [InlineData(@"C:\SDK\>\sgfplib.dll")]
    [InlineData(@"C:\SDK\""\sgfplib.dll")]
    [InlineData(@"C:\SDK\a|b\sgfplib.dll")]
    [InlineData("C:\\SDK\u0007\\sgfplib.dll")]
    [InlineData(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64\xsgfplib.dll")]
    [InlineData(@"C:\SDK\khong-phai-sgfplib.dll")]
    public void LibraryPath_NetworkDeviceRelativeOrOtherFile_IsRejected(string path)
    {
        Assert.False(SecuGenLibraryPath.IsValid(path));

        var settings = Load(new() { ["Helper:AllowedOrigin"] = HelperHost.Origin, ["SecuGen:LibraryPath"] = path }, development: false);

        Assert.Equal([SecuGenLibraryPath.InvalidMessage], settings.Errors);
        Assert.Equal(string.Empty, settings.LibraryPath);
    }

    [Fact]
    public void Load_SimulatedInDevelopment_IsAccepted()
    {
        var settings = Load(
            new()
            {
                ["Helper:AllowedOrigin"] = "http://localhost:5173",
                ["Reader:Kind"] = "simulated",
                ["Simulated:Behavior"] = "fakefinger",
            },
            development: true);

        Assert.Empty(settings.Errors);
        Assert.Equal(ReaderKind.Simulated, settings.ReaderKind);
        Assert.Equal(SimulatedBehavior.FakeFinger, settings.SimulatedBehavior);
    }

    [Fact]
    public void ShippedSettings_ArePlaceholdersThatRefuseToStart()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepoPaths.HelperProject, "appsettings.json"), optional: false, reloadOnChange: false)
            .Build();
        var settings = new HelperSettings();

        settings.Load(configuration, development: false);

        Assert.Contains(OriginNormalizer.MissingMessage, settings.Errors);
        Assert.Contains(settings.Errors, error => error.StartsWith("SecuGen:LibraryPath", StringComparison.Ordinal));
        // Không có mã ghép nối (O1).
        Assert.DoesNotContain(configuration.AsEnumerable(), pair => pair.Key.Contains("Token", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DevelopmentSettings_RunTheSimulatorOnlyInDevelopment()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepoPaths.HelperProject, "appsettings.json"), optional: false, reloadOnChange: false)
            .AddJsonFile(Path.Combine(RepoPaths.HelperProject, "appsettings.Development.json"), optional: false, reloadOnChange: false)
            .Build();
        var development = new HelperSettings();
        var production = new HelperSettings();

        development.Load(configuration, development: true);
        production.Load(configuration, development: false);

        Assert.Empty(development.Errors);
        Assert.Equal(ReaderKind.Simulated, development.ReaderKind);
        Assert.Equal("http://localhost:5173", development.AllowedOrigin);
        Assert.Contains(OriginNormalizer.HttpsMessage, production.Errors);
        Assert.Contains(production.Errors, error => error.Contains("chỉ chạy ở môi trường Development", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MainAsync_ShippedSettings_ExitsWithCode2()
    {
        using var folder = new TempFolder();
        File.Copy(Path.Combine(RepoPaths.HelperProject, "appsettings.json"), Path.Combine(folder.FullPath, "appsettings.json"));

        var code = await KioskFingerprintHelperProgram.MainAsync(folder.FullPath, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
    }

    [Fact]
    public async Task MainAsync_MissingSettingsFile_ExitsWithCode2()
    {
        using var folder = new TempFolder();

        var code = await KioskFingerprintHelperProgram.MainAsync(folder.FullPath, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{ \"Helper\": { \"AllowedOrigin\": \"https://phieudongthuan.benhvien.example\" } } }")]
    [InlineData("[]")]
    [InlineData("{ /* ghi chú */ \"Helper\": 1, \"Helper\": 2 }")]
    public async Task MainAsync_MalformedSettingsFile_ExitsWithCode2(string json)
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", json);

        var code = await KioskFingerprintHelperProgram.MainAsync(folder.FullPath, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
    }

    /// <summary>
    /// D16: địa chỉ trước đây làm Uri.IdnHost ném lỗi (ký tự nối vô hình, dấu thanh đứng đầu nhãn) làm chương trình dừng vì lỗi
    /// không bắt; nay bị từ chối như mọi cấu hình sai: ghi lý do bằng tiếng Việt vào nhật ký rồi thoát với mã 2.
    /// </summary>
    [Theory]
    [InlineData("https://a\u200db.example")]
    [InlineData("https://a\u200cb.example")]
    [InlineData("https://\u0301a.example")]
    public async Task LoadSettingsAndRunAsync_OriginThatCrashedUriIdnHost_ExitsWithCode2AndLogsReason(string origin)
    {
        using var folder = new TempFolder();
        folder.Write(
            "appsettings.json",
            JsonSerializer.Serialize(new
            {
                Helper = new { AllowedOrigin = origin },
                Reader = new { Kind = "SecuGen" },
                SecuGen = new { LibraryPath = FakeSdk.LibraryPath },
            }));
        var logs = new LogCapture();
        var builder = KioskFingerprintHelperProgram.CreateBuilder(folder.FullPath, Environments.Production);
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);

        var code = await KioskFingerprintHelperProgram.LoadSettingsAndRunAsync(builder, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
        var critical = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Critical);
        Assert.Equal(KioskFingerprintHelperProgram.LogCategory, critical.Category);
        Assert.Equal($"BTH-DOP DiemChi: cấu hình sai, chương trình không chạy. {OriginNormalizer.InvalidMessage}", critical.Message);

        // Đường chạy thật trên kiosk (Main đọc appsettings.json cạnh file chương trình): cùng mã thoát.
        code = await KioskFingerprintHelperProgram.MainAsync(folder.FullPath, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
    }

    [Theory]
    [InlineData("không có quyền")]
    [InlineData("bảo mật")]
    [InlineData("đang bị khóa")]
    public async Task LoadSettingsAndRunAsync_SettingsFileCannotBeOpened_ExitsWithCode2AndLogsReason(string failure)
    {
        using var folder = new TempFolder();
        var logs = new LogCapture();
        var builder = KioskFingerprintHelperProgram.CreateBuilder(folder.FullPath, Environments.Production);
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        Exception error = failure switch
        {
            "không có quyền" => new UnauthorizedAccessException("Access to the path 'appsettings.json' is denied (giả lập)."),
            "bảo mật" => new SecurityException("Không được đọc appsettings.json (giả lập)."),
            _ => new IOException("The process cannot access the file because it is being used by another process (giả lập)."),
        };
        builder.Environment.ContentRootFileProvider = new UnreadableFileProvider(error);

        var code = await KioskFingerprintHelperProgram.LoadSettingsAndRunAsync(builder, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
        AssertSettingsFileLogged(logs, error.GetType().Name);
    }

    [UnreadableFileFact]
    [UnsupportedOSPlatform("windows")]
    public async Task LoadSettingsAndRunAsync_SettingsFileWithoutReadPermission_ExitsWithCode2AndLogsReason()
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", $$"""{ "Helper": { "AllowedOrigin": "{{HelperHost.Origin}}" } }""");
        File.SetUnixFileMode(Path.Combine(folder.FullPath, "appsettings.json"), UnixFileMode.None);
        var logs = new LogCapture();
        var builder = KioskFingerprintHelperProgram.CreateBuilder(folder.FullPath, Environments.Production);
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);

        var code = await KioskFingerprintHelperProgram.LoadSettingsAndRunAsync(builder, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(KioskFingerprintHelperProgram.ExitConfiguration, code);
        AssertSettingsFileLogged(logs, nameof(UnauthorizedAccessException));
    }

    [Fact]
    public void AddSettingsFiles_ReadsOnlyTheFilesBesideTheProgram()
    {
        using var folder = new TempFolder();
        folder.Write("appsettings.json", "{ \"Helper\": { \"AllowedOrigin\": \"https://phieudongthuan.benhvien.example\" } }");
        folder.Write("appsettings.Development.json", "{ \"Reader\": { \"Kind\": \"Simulated\" } }");
        var builder = KioskFingerprintHelperProgram.CreateBuilder(folder.FullPath);

        // Mọi nguồn cấu hình mặc định (biến môi trường, dòng lệnh) đã bị bỏ.
        Assert.Empty(builder.Configuration.Sources);
        KioskFingerprintHelperProgram.AddSettingsFiles(builder.Configuration, builder.Environment);

        Assert.Equal("https://phieudongthuan.benhvien.example", builder.Configuration["Helper:AllowedOrigin"]);
        Assert.Equal(builder.Environment.EnvironmentName == "Development" ? "Simulated" : null, builder.Configuration["Reader:Kind"]);
    }

    [Theory]
    [InlineData(new[] { "http://127.0.0.1:18130" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "http://127.0.0.1:18130", "http://127.0.0.1:5000" }, false)]
    [InlineData(new[] { "http://localhost:18130" }, false)]
    [InlineData(new[] { "http://[::1]:18130" }, false)]
    [InlineData(new[] { "http://0.0.0.0:18130" }, false)]
    [InlineData(new[] { "https://127.0.0.1:18130" }, false)]
    public void IsExpectedListenAddress_OnlyExactlyLoopback18130(string[] addresses, bool expected)
    {
        Assert.Equal(expected, KioskFingerprintHelperProgram.IsExpectedListenAddress(addresses));
        Assert.False(KioskFingerprintHelperProgram.IsExpectedListenAddress(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfigureLogging_EventLogOnWindowsConsoleOnlyInDevelopment(bool development)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => KioskFingerprintHelperProgram.ConfigureLogging(logging, development));
        using var provider = services.BuildServiceProvider();

        var types = provider.GetServices<ILoggerProvider>().Select(logger => logger.GetType()).ToArray();

        Assert.Equal(OperatingSystem.IsWindows(), types.Contains(typeof(EventLogLoggerProvider)));
        Assert.Equal(development, types.Contains(typeof(ConsoleLoggerProvider)));
        Assert.Equal((OperatingSystem.IsWindows() ? 1 : 0) + (development ? 1 : 0), types.Length);
    }

    private static HelperSettings Load(Dictionary<string, string?> values, bool development)
    {
        var settings = new HelperSettings();
        settings.Load(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), development);
        return settings;
    }

    private static Dictionary<string, string?> Parse(string overrides) =>
        overrides.Split(';').Select(pair => pair.Split('=', 2)).ToDictionary(
            pair => pair[0],
            pair => (string?)pair[1].Replace(LibraryToken, FakeSdk.LibraryPath, StringComparison.Ordinal));

    private static void AssertSettingsFileLogged(LogCapture logs, string error)
    {
        var critical = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Critical);
        Assert.Equal(KioskFingerprintHelperProgram.LogCategory, critical.Category);
        Assert.StartsWith("BTH-DOP DiemChi: không đọc được appsettings.json", critical.Message, StringComparison.Ordinal);
        Assert.Contains(error, critical.Message, StringComparison.Ordinal);
        Assert.Contains("(LOCAL SERVICE) không được đọc file", critical.Message, StringComparison.Ordinal);
    }
}
