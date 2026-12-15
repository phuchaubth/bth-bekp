using System.Text;
using System.Text.RegularExpressions;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Script cập nhật CSDL của gói cài (<c>cap-nhat-csdl.sql</c>, quyết định 83, thay efbundle.exe) trên SQL Server thật. Script idempotent
/// sinh từ các migration như quy trình "Gói triển khai IIS" (<c>dotnet ef migrations script --idempotent</c>) và chạy như
/// <c>deploy/iis/cap-nhat-csdl.ps1</c>: một kết nối, <c>SET XACT_ABORT ON</c>, tách lô lệnh theo dòng <c>GO</c>. Mọi migration phải chạy
/// được trong script: lệnh phải đứng đầu lô (CREATE TRIGGER) hoặc dùng cột vừa thêm trong cùng lô thì bọc <c>MigrationSql.Exec</c>.
/// Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class MigrationScriptTests(SqlServerFixture sql)
{
    /// <summary>Migration cuối của gói 116 (máy chủ bệnh viện đã cài).</summary>
    private const string Package116Migration = "20261201151948_AddEquipmentInspections";

    /// <summary>Lệnh cap-nhat-csdl.ps1 chạy ngay sau khi mở kết nối.</summary>
    private const string RunnerSessionOptions = "SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;";

    /// <summary>Lược đồ CSDL: cột, chỉ mục, khóa ngoại, trigger, sequence, ràng buộc kiểm tra (câu lệnh cố định).</summary>
    private const string SchemaQuery = """
        SELECT CONCAT('COL ', t.name COLLATE DATABASE_DEFAULT, '.', c.name COLLATE DATABASE_DEFAULT, ' ', ty.name COLLATE DATABASE_DEFAULT,
            '(', c.max_length, ',', c.precision, ',', c.scale, ') null=', c.is_nullable, ' id=', c.is_identity,
            ' def=', ISNULL(dc.definition COLLATE DATABASE_DEFAULT, ''), ' coll=', ISNULL(c.collation_name COLLATE DATABASE_DEFAULT, ''))
        FROM sys.columns c
        JOIN sys.tables t ON t.object_id = c.object_id
        JOIN sys.types ty ON ty.user_type_id = c.user_type_id
        LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
        UNION ALL
        SELECT CONCAT('IDX ', t.name COLLATE DATABASE_DEFAULT, '.', i.name COLLATE DATABASE_DEFAULT, ' u=', i.is_unique, ' pk=', i.is_primary_key,
            ' f=', ISNULL(i.filter_definition COLLATE DATABASE_DEFAULT, ''), ' cols=',
            STUFF((SELECT ',' + c.name COLLATE DATABASE_DEFAULT + CASE WHEN ic.is_included_column = 1 THEN '+' ELSE '' END
                   FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                   WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                   ORDER BY ic.is_included_column, ic.key_ordinal, c.name FOR XML PATH('')), 1, 1, ''))
        FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id
        WHERE i.name IS NOT NULL
        UNION ALL
        SELECT CONCAT('FK ', OBJECT_NAME(fk.parent_object_id) COLLATE DATABASE_DEFAULT, '.', fk.name COLLATE DATABASE_DEFAULT, ' -> ',
            OBJECT_NAME(fk.referenced_object_id) COLLATE DATABASE_DEFAULT, ' del=', fk.delete_referential_action_desc COLLATE DATABASE_DEFAULT)
        FROM sys.foreign_keys fk
        UNION ALL
        SELECT CONCAT('TRG ', tr.name COLLATE DATABASE_DEFAULT, ' on ', OBJECT_NAME(tr.parent_id) COLLATE DATABASE_DEFAULT, ' ',
            OBJECT_DEFINITION(tr.object_id) COLLATE DATABASE_DEFAULT)
        FROM sys.triggers tr
        UNION ALL
        SELECT CONCAT('SEQ ', s.name COLLATE DATABASE_DEFAULT, ' start=', CAST(s.start_value AS varchar(40))) FROM sys.sequences s
        UNION ALL
        SELECT CONCAT('CHK ', OBJECT_NAME(cc.parent_object_id) COLLATE DATABASE_DEFAULT, '.', cc.name COLLATE DATABASE_DEFAULT, ' ',
            cc.definition COLLATE DATABASE_DEFAULT)
        FROM sys.check_constraints cc
        """;

    [Fact]
    public async Task Script_OnEmptyDatabase_SameSchemaAsMigrate_RerunChangesNothing()
    {
        var script = GenerateScript();
        var byMigrate = sql.CreateConnectionString($"ScriptRef_{Guid.NewGuid():N}");
        await using (var db = NewContext(byMigrate))
        {
            await db.Database.MigrateAsync();
        }

        var byScript = sql.CreateConnectionString($"Script_{Guid.NewGuid():N}");
        await CreateDatabaseAsync(byScript);
        await RunScriptAsync(byScript, script);

        var expectedHistory = await HistoryAsync(byMigrate);
        Assert.Equal(AllMigrations(), expectedHistory);
        Assert.Equal(expectedHistory, await HistoryAsync(byScript));
        var expectedSchema = await SchemaAsync(byMigrate);
        Assert.Contains(expectedSchema, line => line.StartsWith("TRG TR_AuditLogs_AppendOnly on AuditLogs", StringComparison.Ordinal));
        Assert.Equal(expectedSchema, await SchemaAsync(byScript));

        // Cài lại cùng gói (hoặc chạy lại sau khi lỗi mạng): mọi lô lệnh vẫn biên dịch được trên CSDL đã đủ migration, không đổi gì.
        await RunScriptAsync(byScript, script);
        Assert.Equal(expectedHistory, await HistoryAsync(byScript));
        Assert.Equal(expectedSchema, await SchemaAsync(byScript));

        // Trigger chỉ ghi thêm vẫn chặn sửa nhật ký (thông báo tiếng Việt giữ nguyên dấu qua EXEC).
        var error = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(byScript, "UPDATE dbo.AuditLogs SET Action = Action"));
        Assert.Equal(51000, error.Number);
        Assert.Contains("chỉ được ghi thêm", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Script_OnPackage116Database_RunsOnlyNewMigrations_KeepsData_BackfillsInspectionKinds()
    {
        var connectionString = sql.CreateConnectionString($"Script116_{Guid.NewGuid():N}");
        await using (var db = NewContext(connectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(Package116Migration);
        }

        await ExecuteAsync(connectionString, """
            DECLARE @now datetimeoffset = SYSDATETIMEOFFSET();
            DECLARE @xray uniqueidentifier = NEWID(), @pc uniqueidentifier = NEWID(), @x1 uniqueidentifier = NEWID();
            INSERT INTO dbo.EquipmentTypes (Id, Code, Name, [Group], HasStorage, LifespanYears, IsActive, CreatedAtUtc) VALUES
                (@xray, 'XQ', N'Máy X-quang (giả lập)', 'Medical', 1, 10, 1, @now),
                (@pc, 'PC', N'Máy tính để bàn (giả lập)', 'It', 1, 5, 1, @now);
            INSERT INTO dbo.EquipmentAssets (Id, Code, Name, TypeId, Status, Cost, CreatedAtUtc, UpdatedAtUtc) VALUES
                (@x1, 'XQ-01', N'Máy X-quang 01 (giả lập)', @xray, 'InUse', 0, @now, @now),
                (NEWID(), 'PC-01', N'Máy tính 01 (giả lập)', @pc, 'InUse', 0, @now, @now);
            INSERT INTO dbo.EquipmentInspectionSchedules (Id, AssetId, Kind, IntervalMonths, DueDate, IsActive, CreatedAtUtc, UpdatedAtUtc) VALUES
                (NEWID(), @x1, 'RadiationSafety', 12, '2027-01-15', 1, @now, @now),
                (NEWID(), @x1, 'Verification', 12, '2027-02-01', 1, @now, @now);
            """);
        var before = await HistoryAsync(connectionString);

        await RunScriptAsync(connectionString, GenerateScript());

        var after = await HistoryAsync(connectionString);
        Assert.Equal(AllMigrations(), after);
        Assert.Equal(before, after.Take(before.Count));
        Assert.Contains("20261202020125_EquipmentTypeInspectionKinds", after.Skip(before.Count));
        Assert.Equal(
            ["PC:", "XQ:Verification,RadiationSafety"],
            await ReadLinesAsync(connectionString, "SELECT CONCAT(Code, ':', InspectionKinds) FROM dbo.EquipmentTypes ORDER BY Code"));
        Assert.Equal(["2"], await ReadLinesAsync(connectionString, "SELECT CAST(COUNT(*) AS varchar(10)) FROM dbo.EquipmentAssets"));
    }

    [Fact]
    public async Task Script_ErrorInsideMigration_RollsBackThatMigration_KeepsEarlierOnes()
    {
        var all = AllMigrations();
        var last = all[^1];
        var previous = all[^2];

        // Lỗi giữa migration cuối, sau mọi lệnh đổi lược đồ của nó, trước dòng ghi lịch sử.
        var insertLast = new Regex(
            @"INSERT INTO \[__EFMigrationsHistory\] \(\[MigrationId\], \[ProductVersion\]\)\s+VALUES \(N'" + Regex.Escape(last) + "'",
            RegexOptions.None,
            TimeSpan.FromSeconds(5));
        var script = GenerateScript();
        Assert.Single(insertLast.Matches(script));
        var broken = insertLast.Replace(script, "SELECT 1/0;\n    $0");

        var connectionString = sql.CreateConnectionString($"ScriptError_{Guid.NewGuid():N}");
        await CreateDatabaseAsync(connectionString);
        var error = await Assert.ThrowsAsync<SqlException>(() => RunScriptAsync(connectionString, broken));
        Assert.Equal(8134, error.Number); // Divide by zero.

        // Các migration trước giữ; migration lỗi hoàn tác hết (lược đồ như CSDL chỉ chạy tới migration trước nó). Chạy lại script đúng
        // thì xong.
        Assert.Equal(all.Take(all.Count - 1), await HistoryAsync(connectionString));
        var reference = sql.CreateConnectionString($"ScriptErrorRef_{Guid.NewGuid():N}");
        await using (var db = NewContext(reference))
        {
            await db.GetService<IMigrator>().MigrateAsync(previous);
        }

        Assert.Equal(await SchemaAsync(reference), await SchemaAsync(connectionString));
        await RunScriptAsync(connectionString, script);
        Assert.Equal(all, await HistoryAsync(connectionString));
    }

    /// <summary>Script như quy trình đóng gói sinh (không có dòng đầu SET, cap-nhat-csdl.ps1 tự đặt cho kết nối).</summary>
    private string GenerateScript()
    {
        using var db = NewContext(sql.CreateConnectionString("master"));
        return db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
    }

    private List<string> AllMigrations()
    {
        using var db = NewContext(sql.CreateConnectionString("master"));
        return [.. db.Database.GetMigrations().Order(StringComparer.Ordinal)];
    }

    private static ConsentDbContext NewContext(string connectionString) =>
        new(new DbContextOptionsBuilder<ConsentDbContext>().UseSqlServer(connectionString).Options, new NoEncryption());

    private async Task CreateDatabaseAsync(string connectionString)
    {
        var name = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        await ExecuteAsync(sql.CreateConnectionString("master"), $"CREATE DATABASE [{name}]");
    }

    /// <summary>Chạy như cap-nhat-csdl.ps1: một kết nối, đặt tùy chọn phiên, từng lô lệnh theo thứ tự, dừng ở lô lỗi đầu tiên.</summary>
    private static async Task RunScriptAsync(string connectionString, string script)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var options = connection.CreateCommand())
        {
            options.CommandText = RunnerSessionOptions;
            await options.ExecuteNonQueryAsync();
        }

        foreach (var batch in Batches(script))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 300;
            await command.ExecuteNonQueryAsync();
        }
    }

    /// <summary>Tách lô lệnh theo dòng chỉ có GO (như sqlcmd và cap-nhat-csdl.ps1), bỏ lô rỗng.</summary>
    private static List<string> Batches(string script)
    {
        var batches = new List<string>();
        var current = new StringBuilder();
        foreach (var line in script.Split('\n'))
        {
            if (GoLine().IsMatch(line))
            {
                if (current.ToString().Trim().Length > 0)
                {
                    batches.Add(current.ToString());
                }

                current.Clear();
            }
            else
            {
                current.Append(line.TrimEnd('\r')).Append('\n');
            }
        }

        if (current.ToString().Trim().Length > 0)
        {
            batches.Add(current.ToString());
        }

        return batches;
    }

    private static async Task ExecuteAsync(string connectionString, string commandText)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> ReadLinesAsync(string connectionString, string query)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = query;
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<string>();
        while (await reader.ReadAsync())
        {
            lines.Add(reader.GetString(0));
        }

        return lines;
    }

    private static async Task<List<string>> HistoryAsync(string connectionString) =>
        await ReadLinesAsync(connectionString, "SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId");

    /// <summary>
    /// Lược đồ đã sắp xếp. Gộp khoảng trắng: script đặt lệnh của migration trong khối BEGIN … END nên thụt lề cả dòng trong chuỗi
    /// EXEC, nội dung trigger chỉ khác khoảng trắng đầu dòng.
    /// </summary>
    private static async Task<List<string>> SchemaAsync(string connectionString) =>
        [.. (await ReadLinesAsync(connectionString, SchemaQuery)).Select(line => Whitespace().Replace(line, " ").Trim()).Order(StringComparer.Ordinal)];

    [GeneratedRegex(@"^\s*GO\s*$")]
    private static partial Regex GoLine();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>Migration không đọc, ghi cột mã hóa.</summary>
    private sealed class NoEncryption : IFieldEncryptor
    {
        public string Encrypt(string plaintext) => throw new NotSupportedException();

        public string Decrypt(string ciphertext) => throw new NotSupportedException();
    }
}
