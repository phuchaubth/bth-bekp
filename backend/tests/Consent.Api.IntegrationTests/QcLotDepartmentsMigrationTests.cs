using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Migration <c>ScopeQcLotsToDepartments</c> (quyết định 138) trên SQL Server thật: lô dùng chung cũ về các khoa đã dùng (khoa ghi
/// gần nhất nhận lô cũ, khoa khác nhận bản sao), kết quả trỏ đúng lô của khoa mình, lô chưa khoa nào dùng để trống; hoàn tác gộp lại
/// một lô. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class QcLotDepartmentsMigrationTests(SqlServerFixture sql)
{
    private const string PreviousMigration = "20261223092432_AddOutpatientAssessments";

    [Fact]
    public async Task SharedLots_GoToTheDepartmentsUsingThem_RunsFollow_UnusedLotsStayUnassigned()
    {
        var connectionString = sql.CreateConnectionString($"Migration138_{Guid.NewGuid():N}");
        var options = new DbContextOptionsBuilder<ConsentDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new ConsentDbContext(options, new NoEncryption());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousMigration);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, """
            DECLARE @now datetimeoffset = SYSDATETIMEOFFSET(), @user uniqueidentifier = NEWID();
            DECLARE @a uniqueidentifier = NEWID(), @b uniqueidentifier = NEWID(), @ma uniqueidentifier = NEWID(), @mb uniqueidentifier = NEWID();
            DECLARE @ba uniqueidentifier = NEWID(), @bb uniqueidentifier = NEWID();
            DECLARE @s uniqueidentifier = NEWID(), @c1 uniqueidentifier = NEWID(), @c2 uniqueidentifier = NEWID(), @c2b uniqueidentifier = NEWID();
            INSERT INTO dbo.Departments (Id, Code, Name, IsActive) VALUES
                (@a, 'KA', N'Khoa A (giả lập)', 1), (@b, 'KB', N'Khoa B (giả lập)', 1);
            INSERT INTO dbo.QcMeters (Id, DepartmentId, Model, SerialNumber, IsActive, CreatedAtUtc) VALUES
                (@ma, @a, N'Máy (giả lập)', 'GL-A', 1, @now), (@mb, @b, N'Máy (giả lập)', 'GL-B', 1, @now);
            INSERT INTO dbo.QcLots (Id, Kind, ProductName, LotNumber, ExpiryDate, Level, RangeLow, RangeHigh, Unit, IsActive, CreatedAtUtc) VALUES
                (@s, 'TestStrip', N'Que thử (giả lập)', 'QT-1', '2027-06-30', NULL, NULL, NULL, NULL, 1, @now),
                (@c1, 'ControlSolution', N'Dung dịch chứng (giả lập)', 'DC-1', '2027-06-30', 1, 40, 70, 'MgPerDl', 1, @now),
                (@c2, 'ControlSolution', N'Dung dịch chứng (giả lập)', 'DC-2', '2027-06-30', 2, 100, 140, 'MgPerDl', 1, @now),
                (@c2b, 'ControlSolution', N'Dung dịch chứng (giả lập)', 'DC-2B', '2027-06-30', 2, 100, 140, 'MgPerDl', 1, @now),
                (NEWID(), 'TestStrip', N'Que thử (giả lập)', 'QT-CHUA-DUNG', '2027-06-30', NULL, NULL, NULL, NULL, 1, @now);
            INSERT INTO dbo.QcBooks (Id, MeterId, DepartmentId, [Year], [Month], Status, Revision, CreatedByUserId, CreatedAtUtc) VALUES
                (@ba, @ma, @a, 2026, 12, 'Open', 0, @user, @now), (@bb, @mb, @b, 2026, 12, 'Open', 0, @user, @now);
            INSERT INTO dbo.QcRuns (Id, BookId, RunDate, StripLotId, StripLotNumber, StripExpiryDate, StripOpenedOn,
                Control1LotId, Control1Level, Control1LotNumber, Control1ExpiryDate, Control1OpenedOn, Control1Low, Control1High, Control1Unit, Control1Value,
                Control2LotId, Control2Level, Control2LotNumber, Control2ExpiryDate, Control2OpenedOn, Control2Low, Control2High, Control2Unit, Control2Value,
                PerformedByUserId, RecordedAtUtc, RecordedOn)
            SELECT NEWID(), v.BookId, v.RunDate, @s, 'QT-1', '2027-06-30', '2026-12-01',
                @c1, 1, 'DC-1', '2027-06-30', '2026-12-01', 40, 70, 'MgPerDl', 55,
                v.Control2, 2, v.Control2Number, '2027-06-30', '2026-12-01', 100, 140, 'MgPerDl', 120, @user, @now, v.RunDate
            FROM (VALUES (@ba, '2026-12-02', @c2, 'DC-2'), (@ba, '2026-12-05', @c2, 'DC-2'), (@bb, '2026-12-03', @c2b, 'DC-2B')) v (BookId, RunDate, Control2, Control2Number);
            """);

        await migrator.MigrateAsync();

        Assert.Equal(
            ["DC-1:KA:70.0:1", "DC-1:KB:70.0:1", "DC-2:KA:140.0:1", "DC-2B:KB:140.0:1", "QT-1:KA::1", "QT-1:KB::1", "QT-CHUA-DUNG:::1"],
            await RowsAsync(connection, """
                SELECT CONCAT(l.LotNumber, ':', d.Code, ':', l.RangeHigh, ':', l.IsActive) FROM dbo.QcLots l LEFT JOIN dbo.Departments d ON d.Id = l.DepartmentId
                ORDER BY l.LotNumber COLLATE Latin1_General_BIN, d.Code
                """));

        // Mọi kết quả trỏ đúng lô của khoa mình, đúng số lô đã chép lúc ghi.
        Assert.Equal(["3"], await RowsAsync(connection, """
            SELECT CAST(COUNT(*) AS varchar(10)) FROM dbo.QcRuns r JOIN dbo.QcBooks b ON b.Id = r.BookId
            JOIN dbo.QcLots s ON s.Id = r.StripLotId AND s.DepartmentId = b.DepartmentId AND s.LotNumber = r.StripLotNumber
            JOIN dbo.QcLots c1 ON c1.Id = r.Control1LotId AND c1.DepartmentId = b.DepartmentId AND c1.LotNumber = r.Control1LotNumber
            JOIN dbo.QcLots c2 ON c2.Id = r.Control2LotId AND c2.DepartmentId = b.DepartmentId AND c2.LotNumber = r.Control2LotNumber
            """));

        await migrator.MigrateAsync(PreviousMigration);
        Assert.Equal(["DC-1", "DC-2", "DC-2B", "QT-1", "QT-CHUA-DUNG"], await RowsAsync(connection, "SELECT LotNumber FROM dbo.QcLots ORDER BY LotNumber COLLATE Latin1_General_BIN"));
    }

    private static async Task ExecuteAsync(SqlConnection connection, string text)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> RowsAsync(SqlConnection connection, string text)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>Migration không đọc, ghi cột mã hóa.</summary>
    private sealed class NoEncryption : IFieldEncryptor
    {
        public string Encrypt(string plaintext) => throw new NotSupportedException();

        public string Decrypt(string ciphertext) => throw new NotSupportedException();
    }
}
