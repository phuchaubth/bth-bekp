using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Domain.Equipment;
using Consent.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Migration <c>EquipmentTypeInspectionKinds</c> (quyết định 82) trên SQL Server thật: máy đã cài có lịch kiểm định, bảo hiểm thì loại
/// thiết bị được ghi sẵn các loại lịch đang có (cả lịch tạm ngưng, theo thứ tự loại lịch) để lịch cũ và việc lập lịch như trước không
/// bị chặn; loại chưa có lịch nào để trống. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentTypeInspectionKindsMigrationTests(SqlServerFixture sql)
{
    /// <summary>Migration ngay trước quyết định 82.</summary>
    private const string PreviousMigration = "20261201221852_AddLeaveRequests";

    private static readonly Guid XrayType = Guid.Parse("01930000-0000-7000-8000-000000000001");
    private static readonly Guid CarType = Guid.Parse("01930000-0000-7000-8000-000000000002");
    private static readonly Guid PcType = Guid.Parse("01930000-0000-7000-8000-000000000003");

    [Fact]
    public async Task Backfill_TypesGetKindsOfExistingSchedules_InKindOrder_TypesWithoutSchedulesEmpty()
    {
        var connectionString = sql.CreateConnectionString($"Migration82_{Guid.NewGuid():N}");
        var options = new DbContextOptionsBuilder<ConsentDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new ConsentDbContext(options, new NoEncryption());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousMigration);

        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                DECLARE @now datetimeoffset = SYSDATETIMEOFFSET();
                INSERT INTO dbo.EquipmentTypes (Id, Code, Name, [Group], HasStorage, LifespanYears, IsActive, CreatedAtUtc) VALUES
                    (@xray, 'XQ', N'Máy X-quang (giả lập)', 'Medical', 1, 10, 1, @now),
                    (@car, 'OTO', N'Xe ô tô (giả lập)', 'Facility', 0, 15, 1, @now),
                    (@pc, 'PC', N'Máy tính để bàn (giả lập)', 'It', 1, 5, 1, @now);
                DECLARE @x1 uniqueidentifier = NEWID(), @x2 uniqueidentifier = NEWID(), @c1 uniqueidentifier = NEWID(), @p1 uniqueidentifier = NEWID();
                INSERT INTO dbo.EquipmentAssets (Id, Code, Name, TypeId, Status, Cost, CreatedAtUtc, UpdatedAtUtc) VALUES
                    (@x1, 'XQ-01', N'Máy X-quang 01 (giả lập)', @xray, 'InUse', 0, @now, @now),
                    (@x2, 'XQ-02', N'Máy X-quang 02 (giả lập)', @xray, 'InUse', 0, @now, @now),
                    (@c1, 'OTO-01', N'Xe ô tô 01 (giả lập)', @car, 'InUse', 0, @now, @now),
                    (@p1, 'PC-01', N'Máy tính 01 (giả lập)', @pc, 'InUse', 0, @now, @now);
                INSERT INTO dbo.EquipmentInspectionSchedules (Id, AssetId, Kind, IntervalMonths, DueDate, IsActive, CreatedAtUtc, UpdatedAtUtc) VALUES
                    (NEWID(), @x1, 'RadiationSafety', 12, '2027-01-15', 0, @now, @now),
                    (NEWID(), @x1, 'Verification', 12, '2027-02-01', 1, @now, @now),
                    (NEWID(), @x2, 'Calibration', 12, '2027-03-01', 1, @now, @now),
                    (NEWID(), @x2, 'Verification', 12, '2027-02-01', 1, @now, @now),
                    (NEWID(), @c1, 'VoluntaryInsurance', 12, '2027-04-01', 1, @now, @now),
                    (NEWID(), @c1, 'CompulsoryInsurance', 12, '2027-04-01', 1, @now, @now);
                """;
            command.Parameters.AddWithValue("@xray", XrayType);
            command.Parameters.AddWithValue("@car", CarType);
            command.Parameters.AddWithValue("@pc", PcType);
            await command.ExecuteNonQueryAsync();
        }

        await migrator.MigrateAsync();

        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT Code, InspectionKinds FROM dbo.EquipmentTypes ORDER BY Code";
            await using var reader = await command.ExecuteReaderAsync();
            var stored = new List<string>();
            while (await reader.ReadAsync())
            {
                stored.Add($"{reader.GetString(0)}:{reader.GetString(1)}");
            }

            Assert.Equal(["OTO:CompulsoryInsurance,VoluntaryInsurance", "PC:", "XQ:Verification,Calibration,RadiationSafety"], stored);
        }

        // Đọc qua mô hình mới: chuỗi thành danh sách loại lịch.
        var types = await db.EquipmentTypes.AsNoTracking().ToDictionaryAsync(t => t.Code);
        Assert.Equal([InspectionKind.Verification, InspectionKind.Calibration, InspectionKind.RadiationSafety], types["XQ"].InspectionKinds);
        Assert.True(types["OTO"].Requires(InspectionKind.CompulsoryInsurance));
        Assert.False(types["OTO"].Requires(InspectionKind.Verification));
        Assert.Empty(types["PC"].InspectionKinds);
    }

    /// <summary>Migration không đọc, ghi cột mã hóa.</summary>
    private sealed class NoEncryption : IFieldEncryptor
    {
        public string Encrypt(string plaintext) => throw new NotSupportedException();

        public string Decrypt(string ciphertext) => throw new NotSupportedException();
    }
}
