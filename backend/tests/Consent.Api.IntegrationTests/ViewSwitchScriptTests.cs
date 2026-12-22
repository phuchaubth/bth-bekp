using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Script đổi PatientInfoApi sang đọc view trên CSDL chung (deploy/iis/doi-sang-view.ps1, quyết định 102) chạy bằng PowerShell 7
/// trên SQL Server thật: một CSDL giả làm HIS (bảng, dữ liệu giả lập) và một CSDL chung có view đọc sang HIS bằng ownership
/// chaining, tài khoản đọc chỉ được cấp quyền trên view. Test nạp hàm của script (dot-source) và thay phần đọc cấu hình IIS bằng
/// bảng băm; phần ghi IIS chỉ chạy được trên Windows Server.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ViewSwitchScriptTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string suffix = Guid.NewGuid().ToString("N")[..8];
    private readonly string readerPassword = "Rd1!" + Guid.NewGuid().ToString("N");
    private string HisDb => "HisGia_" + suffix;
    private string SharedDb => "ChungGia_" + suffix;
    private string Reader => "doc_chung_" + suffix;

    public async Task InitializeAsync()
    {
        await ExecAsync("master", $"CREATE DATABASE [{HisDb}]; CREATE DATABASE [{SharedDb}];");
        await ExecAsync("master", $"ALTER DATABASE [{HisDb}] SET DB_CHAINING ON; ALTER DATABASE [{SharedDb}] SET DB_CHAINING ON;");
        await ExecAsync("master", $"CREATE LOGIN [{Reader}] WITH PASSWORD = N'{readerPassword}', CHECK_POLICY = OFF;");
        await ExecAsync(HisDb, """
            CREATE TABLE dbo.BN (MA nvarchar(50), TEN nvarchar(100), CCCD nvarchar(20), NS date);
            CREATE TABLE dbo.TN (ID int, MA nvarchar(50), NGAY datetime2);
            CREATE TABLE dbo.KHOA (ID int, TEN nvarchar(100));
            CREATE TABLE dbo.KHOA_CT (ID int);
            INSERT dbo.BN VALUES (N'BN-GIA-1', N'Người bệnh (giả lập)', NULL, '1980-01-01');
            INSERT dbo.KHOA VALUES (1, N'Khoa A (giả lập)'), (2, N'Khoa B (giả lập)'), (3, N'Khoa C (giả lập)');
            """);
        // Tài khoản có mặt trong CSDL HIS nhưng không có quyền bảng nào: chỉ đọc được qua view nhờ ownership chaining.
        await ExecAsync(HisDb, $"CREATE USER [{Reader}] FOR LOGIN [{Reader}];");
        await ExecAsync(SharedDb, $"CREATE VIEW dbo.BN AS SELECT MA, TEN, CCCD, NS FROM [{HisDb}].dbo.BN;");
        await ExecAsync(SharedDb, $"CREATE VIEW dbo.V_TN AS SELECT ID, MA, NGAY FROM [{HisDb}].dbo.TN;");
        await ExecAsync(SharedDb, $"CREATE VIEW dbo.VW_KHOA AS SELECT ID, TEN FROM [{HisDb}].dbo.KHOA;");
        await ExecAsync(SharedDb, $"CREATE VIEW dbo.DS_KHOA_CHITIET AS SELECT ID FROM [{HisDb}].dbo.KHOA_CT;");
        await ExecAsync(SharedDb, $"""
            CREATE USER [{Reader}] FOR LOGIN [{Reader}];
            GRANT SELECT ON dbo.BN TO [{Reader}];
            GRANT SELECT ON dbo.V_TN TO [{Reader}];
            GRANT SELECT ON dbo.VW_KHOA TO [{Reader}];
            GRANT SELECT ON dbo.DS_KHOA_CHITIET TO [{Reader}];
            """);
    }

    public async Task DisposeAsync()
    {
        foreach (var db in new[] { SharedDb, HisDb })
        {
            await ExecAsync("master", $"ALTER DATABASE [{db}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{db}];");
        }

        await ExecAsync("master", $"DROP LOGIN [{Reader}];");
    }

    /// <summary>
    /// Câu truy vấn đang dùng: đọc thẳng bảng HIS (có dạng [dbo].[BANG], CSDL.dbo.BANG, CTE, tham số @From). Câu lượt tiếp nhận
    /// có tra theo họ tên kèm năm sinh (quyết định 126): script phải khai báo @FullName, @BirthYear khi chạy thử.
    /// </summary>
    private Dictionary<string, string> CurrentQueries() => new()
    {
        ["PatientInfo__Query"] = "SELECT b.MA AS PatientCode, b.TEN AS FullName FROM dbo.BN b WHERE b.MA = @PatientCode OR b.CCCD = @CitizenId",
        ["PatientInfo__EncounterQuery"] =
            "SELECT t.ID FROM [dbo].[TN] t JOIN dbo.BN b ON b.MA = t.MA JOIN dbo.KHOA_CT c ON c.ID = t.ID "
            + "WHERE t.NGAY >= @From AND t.NGAY < @To AND (b.MA = @PatientCode OR (b.TEN = @FullName AND YEAR(b.NS) = @BirthYear))",
        ["PatientInfo__DepartmentQuery"] = $"WITH k AS (SELECT ID, TEN FROM {HisDb}.dbo.KHOA) SELECT k.ID, k.TEN FROM k",
        // Y lệnh điều trị cho kết quả nguy cấp (quyết định 135): bảng giả lập dùng lại bảng TN.
        ["PatientInfo__TreatmentOrderQuery"] =
            "SELECT t.ID AS OrderId FROM dbo.TN t WHERE t.MA = @PatientCode AND t.NGAY >= @From AND t.NGAY < @To",
    };

    [Fact]
    public async Task FindsViewsBySameNameOrPrefix_RewritesQueries_AndEveryQueryRunsOnTheSharedDatabase()
    {
        var run = await RunAsync(CurrentQueries(), "@{ 'KHOA_CT' = 'dbo.DS_KHOA_CHITIET' }");
        if (run is null)
        {
            return;
        }

        Assert.Contains("Ket noi CSDL chung: DAT", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("LOI", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("KHONG TIM THAY", run.Output, StringComparison.Ordinal);
        Assert.Contains("Chay thu: DAT (3 dong)", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(readerPassword, run.Output, StringComparison.Ordinal);

        var result = run.Result!;
        Assert.Equal(
            "SELECT b.MA AS PatientCode, b.TEN AS FullName FROM [dbo].[BN] b WHERE b.MA = @PatientCode OR b.CCCD = @CitizenId",
            result["Query"]);
        // @From không bị coi là mệnh đề FROM; [dbo].[TN] đổi sang view V_TN; KHOA_CT đổi sang view gán tay DS_KHOA_CHITIET.
        Assert.Equal(
            "SELECT t.ID FROM [dbo].[V_TN] t JOIN [dbo].[BN] b ON b.MA = t.MA JOIN [dbo].[DS_KHOA_CHITIET] c ON c.ID = t.ID "
            + "WHERE t.NGAY >= @From AND t.NGAY < @To AND (b.MA = @PatientCode OR (b.TEN = @FullName AND YEAR(b.NS) = @BirthYear))",
            result["EncounterQuery"]);
        // Tên CSDL HIS bị bỏ: view nằm trong CSDL chung. CTE "k" giữ nguyên.
        Assert.Equal("WITH k AS (SELECT ID, TEN FROM [dbo].[VW_KHOA]) SELECT k.ID, k.TEN FROM k", result["DepartmentQuery"]);
        Assert.Equal(
            "SELECT t.ID AS OrderId FROM [dbo].[V_TN] t WHERE t.MA = @PatientCode AND t.NGAY >= @From AND t.NGAY < @To",
            result["TreatmentOrderQuery"]);
        Assert.False(result.ContainsKey("DailyStatisticsQuery"));
    }

    [Fact]
    public async Task TableWithoutView_StopsWithoutResult_AndNamesTheTable()
    {
        var run = await RunAsync(CurrentQueries(), "@{}");
        if (run is null)
        {
            return;
        }

        Assert.Contains("dbo.KHOA_CT  ->  KHONG TIM THAY VIEW", run.Output, StringComparison.Ordinal);
        Assert.Contains("CHUA DAT HET: chua ghi gi vao cau hinh.", run.Output, StringComparison.Ordinal);
        Assert.Null(run.Result);
    }

    [Fact]
    public async Task ReaderWithoutAccessToTheHisDatabase_IsReported()
    {
        await ExecAsync(HisDb, $"DROP USER [{Reader}];");

        var run = await RunAsync(CurrentQueries(), "@{ 'KHOA_CT' = 'dbo.DS_KHOA_CHITIET' }");
        if (run is null)
        {
            return;
        }

        Assert.Contains($"is not able to access the database \"{HisDb}\"", run.Output, StringComparison.Ordinal);
        Assert.Null(run.Result);
    }

    [Fact]
    public async Task WrongPassword_IsReported_AndNothingIsReturned()
    {
        var run = await RunAsync(CurrentQueries(), "@{}", password: "sai-mat-khau");
        if (run is null)
        {
            return;
        }

        Assert.Contains("Ket noi CSDL chung: LOI", run.Output, StringComparison.Ordinal);
        Assert.Null(run.Result);
    }

    private sealed record ScriptRun(string Output, Dictionary<string, string>? Result);

    private async Task<ScriptRun?> RunAsync(Dictionary<string, string> queries, string mapping, string? password = null)
    {
        var pwsh = FindPwsh();
        if (pwsh is null)
        {
            // Máy build CI (ubuntu) luôn có pwsh; máy dev không có thì bỏ qua.
            Assert.NotEqual("true", Environment.GetEnvironmentVariable("CI"));
            return null;
        }

        var dir = Directory.CreateTempSubdirectory("doi-sang-view-");
        try
        {
            var script = Path.Combine(dir.FullName, "doi-sang-view.ps1");
            await File.WriteAllBytesAsync(script, ScriptBytes());
            var config = Path.Combine(dir.FullName, "cau-hinh.json");
            await File.WriteAllTextAsync(config, JsonSerializer.Serialize(queries));
            var resultFile = Path.Combine(dir.FullName, "ket-qua.json");
            var driver = Path.Combine(dir.FullName, "chay.ps1");
            await File.WriteAllTextAsync(driver, $$"""
                . '{{script}}'
                $cfg = Get-Content '{{config}}' -Raw | ConvertFrom-Json -AsHashtable
                $doc = { param($n) $cfg[$n] }.GetNewClosure()
                $kq = Invoke-DoiSangView $doc $env:CHUOI_KET_NOI_THU {{mapping}}
                if ($kq) { $kq | ConvertTo-Json | Set-Content '{{resultFile}}' -Encoding UTF8 }
                """, new UTF8Encoding(true));

            // Viết tay theo dạng chuỗi kết nối trên IIS: System.Data.SqlClient (Windows PowerShell) không nhận tên khóa có dấu cách
            // mà SqlConnectionStringBuilder của Microsoft.Data.SqlClient sinh ra.
            var server = new SqlConnectionStringBuilder(sql.CreateConnectionString(SharedDb)).DataSource;
            var connection =
                $"Server={server};Database={SharedDb};User Id={Reader};Password={password ?? readerPassword};Encrypt=True;" +
                "TrustServerCertificate=True;ApplicationIntent=ReadOnly";
            var start = new ProcessStartInfo(pwsh, ["-NoProfile", "-NonInteractive", "-File", driver])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            start.Environment["CHUOI_KET_NOI_THU"] = connection;
            using var process = Process.Start(start)!;
            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, $"pwsh lỗi ({process.ExitCode}): {error}\n{output}");
            Assert.True(string.IsNullOrWhiteSpace(error), error);

            var result = File.Exists(resultFile)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(resultFile))
                : null;
            return new ScriptRun(output, result);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private static string? FindPwsh()
    {
        var name = OperatingSystem.IsWindows() ? "pwsh.exe" : "pwsh";
        return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => Path.Combine(d, name))
            .FirstOrDefault(File.Exists);
    }

    private static byte[] ScriptBytes()
    {
        using var stream = typeof(ViewSwitchScriptTests).Assembly.GetManifestResourceStream("Deploy.Iis.doi-sang-view.ps1")
            ?? throw new InvalidOperationException("Thiếu doi-sang-view.ps1 trong tài nguyên test.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private async Task ExecAsync(string database, string commandText)
    {
        await using var connection = new SqlConnection(sql.CreateConnectionString(database));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync();
    }
}
