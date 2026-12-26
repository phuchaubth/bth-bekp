using System.Net;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Quyết định 103: phần mềm phiếu đọc thẳng các view trên CSDL chung (<c>PatientSource:Provider</c> = <c>Database</c>), không
/// qua PatientInfo.Api. SQL Server thật; CSDL chung giả lập có bảng gốc và view, tài khoản chỉ có quyền SELECT trên view.
/// Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PatientSourceDatabaseTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _id = Guid.NewGuid().ToString("N")[..10];
    private readonly string _password = "Kt!" + Guid.NewGuid().ToString("N") + "aA1";
    private string Shared => "ChungGia_" + _id;
    private string Login => "doc_view_" + _id;

    public async Task InitializeAsync()
    {
        await ExecAsync("master", $"CREATE DATABASE [{Shared}]");
        await ExecAsync("master", $"CREATE LOGIN [{Login}] WITH PASSWORD = '{_password}', CHECK_POLICY = OFF");
        await ExecAsync(Shared, """
            CREATE TABLE dbo.G_BN (MA nvarchar(20), HOTEN nvarchar(100), NGAYSINH date, GT nvarchar(5), SOCCCD nvarchar(12), DIACHI nvarchar(200));
            CREATE TABLE dbo.G_TN (SOTN nvarchar(20), MA nvarchar(20), TG datetime2, NOI nvarchar(50));
            CREATE TABLE dbo.G_KHOA (MAKHOA nvarchar(20), TENKHOA nvarchar(100), HD bit);
            CREATE TABLE dbo.G_YL (MAYL nvarchar(30), MA nvarchar(20), TG datetime2, ND nvarchar(600), BS nvarchar(100));
            INSERT dbo.G_YL VALUES (N'YL-V-2', N'BN-V-001', '2026-12-05T10:20:00', N'Theo dõi điện tim (giả lập)', NULL),
                                   (N'YL-V-1', N'BN-V-001', '2026-12-05T10:12:00', N'Calci gluconat 10% (giả lập)', N'BS Ra Y Lệnh (giả lập)'),
                                   (N'YL-V-3', N'BN-V-001', '2026-12-06T00:00:00', N'Y lệnh hôm sau (giả lập)', NULL),
                                   (N'YL-V-4', N'BN-V-002', '2026-12-05T10:15:00', N'Y lệnh của người bệnh khác (giả lập)', NULL);
            INSERT dbo.G_BN VALUES (N'BN-V-001', N'Trần Thị Thử (giả lập)', '1980-05-06', N'2', N'079180000777', N'Số 7 Đường Giả Lập'),
                                   (N'BN-V-002', N'Lê Văn Mẫu (giả lập)', '1975-01-02', N'1', N'001075000888', NULL),
                                   (N'BN-V-003', N'PHẠM THỊ GỢI Ý (GIẢ LẬP)', '1988-04-05', N'2', NULL, NULL);
            INSERT dbo.G_TN VALUES (N'TN-1', N'BN-V-001', '2026-12-01T08:00:00', N'Phòng khám 1'),
                                   (N'TN-2', N'BN-V-001', '2026-12-05T09:30:00', N'Phòng khám 2'),
                                   (N'TN-0', N'BN-V-001', '2026-10-01T09:30:00', N'Ngoài khoảng ngày'),
                                   (N'TN-3', N'BN-V-003', '2026-12-03T10:15:00', N'Phòng khám 3');
            INSERT dbo.G_KHOA VALUES (N'K01', N'Khoa Khám bệnh', 1), (N'K09', N'Khoa Ngoại (giả lập)', 1), (N'K99', N'Khoa đã đóng', 0);
            """);
        await ExecAsync(Shared, $"""
            EXEC('CREATE VIEW dbo.V_BN AS SELECT MA, HOTEN, NGAYSINH, GT, SOCCCD, DIACHI FROM dbo.G_BN');
            EXEC('CREATE VIEW dbo.V_TN AS SELECT SOTN, MA, TG, NOI FROM dbo.G_TN');
            EXEC('CREATE VIEW dbo.V_KHOA AS SELECT MAKHOA, TENKHOA FROM dbo.G_KHOA WHERE HD = 1');
            EXEC('CREATE VIEW dbo.V_YL AS SELECT MAYL, MA, TG, ND, BS FROM dbo.G_YL');
            CREATE USER [{Login}] FOR LOGIN [{Login}];
            GRANT SELECT ON dbo.V_BN TO [{Login}]; GRANT SELECT ON dbo.V_TN TO [{Login}]; GRANT SELECT ON dbo.V_KHOA TO [{Login}];
            GRANT SELECT ON dbo.V_YL TO [{Login}];
            """);
    }

    public async Task DisposeAsync()
    {
        await ExecAsync("master", $"ALTER DATABASE [{Shared}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Shared}]; DROP LOGIN [{Login}]");
    }

    private async Task ExecAsync(string database, string text)
    {
        await using var connection = new SqlConnection(sql.CreateConnectionString(database));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Chuỗi kết nối bằng tài khoản chỉ đọc view (không có quyền trên bảng gốc).</summary>
    private string ReaderConnectionString(string? database = null) =>
        new SqlConnectionStringBuilder(sql.CreateConnectionString(database ?? Shared))
        {
            UserID = Login,
            Password = _password,
            ApplicationIntent = ApplicationIntent.ReadOnly,
        }.ConnectionString;

    /// <summary>Câu truy vấn lượt tiếp nhận: theo mã, CCCD, hoặc họ tên kèm năm sinh (quyết định 126).</summary>
    private const string EncounterQuery =
        "SELECT t.SOTN AS EncounterNo, t.TG AS ReceivedAt, t.NOI AS Place, b.MA AS PatientCode, b.HOTEN AS FullName, b.NGAYSINH AS DateOfBirth "
        + "FROM dbo.V_TN t JOIN dbo.V_BN b ON b.MA = t.MA "
        + "WHERE (b.MA = @PatientCode OR b.SOCCCD = @CitizenId OR (b.HOTEN COLLATE Latin1_General_CI_AI = @FullName AND YEAR(b.NGAYSINH) = @BirthYear)) "
        + "AND t.TG >= @From AND t.TG < @To";

    private DatabaseApiFactory CreateFactory(string connectionString, string encounterQuery = EncounterQuery) => new(sql, new Dictionary<string, string?>
    {
        ["PatientSource:Provider"] = "Database",
        ["PatientSource:ConnectionString"] = connectionString,
        ["PatientSource:Query"] =
            "SELECT MA AS PatientCode, HOTEN AS FullName, NGAYSINH AS DateOfBirth, GT AS Gender, SOCCCD AS CitizenId, DIACHI AS PermanentAddress "
            + "FROM dbo.V_BN WHERE MA = @PatientCode OR SOCCCD = @CitizenId",
        ["PatientSource:EncounterQuery"] = encounterQuery,
        ["PatientSource:DailyStatisticsQuery"] =
            "SELECT 'outpatientVisits' AS Indicator, NULL AS DepartmentCode, COUNT(*) AS Value FROM dbo.V_TN WHERE TG >= @From AND TG < @To",
        ["PatientSource:DepartmentQuery"] = "SELECT MAKHOA AS Code, TENKHOA AS Name FROM dbo.V_KHOA",
        ["PatientSource:TreatmentOrderQuery"] =
            "SELECT MAYL AS OrderId, TG AS OrderedAt, ND AS Content, BS AS OrderedBy FROM dbo.V_YL WHERE MA = @PatientCode AND TG >= @From AND TG < @To",
    });

    [Fact]
    public async Task ReadsTheViewsDirectly_WithAReadOnlyAccount()
    {
        await using var factory = CreateFactory(ReaderConnectionString());
        using var client = factory.CreateHttpsClient();
        var nurse = (await client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (_, features) = await client.SendJsonAsync(HttpMethod.Get, "/api/v1/features", nurse);
        var (status, byCode) = await client.SendJsonAsync(HttpMethod.Post, "/api/v1/patients/lookup-source", nurse, new { patientCode = "BN-V-001" });
        var (_, byCitizenId) = await client.SendJsonAsync(HttpMethod.Post, "/api/v1/patients/lookup-source", nurse, new { citizenId = "001075000888" });
        var (_, missing) = await client.SendJsonAsync(HttpMethod.Post, "/api/v1/patients/lookup-source", nurse, new { patientCode = "KHONG-CO" });

        Assert.True(features.GetProperty("patientSource").GetBoolean());
        Assert.True(features.GetProperty("departmentsFromHis").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Found", byCode.GetProperty("status").GetString());
        var patient = byCode.GetProperty("patient");
        Assert.Equal(
            ("Trần Thị Thử (giả lập)", "1980-05-06", "Female", "079180000777", "Số 7 Đường Giả Lập"),
            (patient.GetProperty("fullName").GetString(), patient.GetProperty("dateOfBirth").GetString(), patient.GetProperty("gender").GetString(),
                patient.GetProperty("citizenId").GetString(), patient.GetProperty("permanentAddress").GetString()));
        Assert.Equal("BN-V-002", byCitizenId.GetProperty("patient").GetProperty("patientCode").GetString());
        Assert.Equal("Male", byCitizenId.GetProperty("patient").GetProperty("gender").GetString());
        Assert.Equal("NotFound", missing.GetProperty("status").GetString());

        var services = factory.Services;
        var encounters = await services.GetRequiredService<IEncounterSource>()
            .FindAsync("BN-V-001", null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5), CancellationToken.None);
        Assert.Equal(EncounterSourceStatus.Found, encounters.Status);
        Assert.Equal(
            [("TN-2", new DateTime(2026, 12, 5, 9, 30, 0), "Phòng khám 2"), ("TN-1", new DateTime(2026, 12, 1, 8, 0, 0), "Phòng khám 1")],
            encounters.Encounters.Select(e => (e.EncounterNo, e.ReceivedAt, e.Place)));
        Assert.All(encounters.Encounters, e => Assert.Null(e.Patient));
        // Quyết định 127: lượt kèm mã người bệnh trên HIS cả khi tra theo mã/CCCD (để điền cho hồ sơ chưa có mã).
        Assert.All(encounters.Encounters, e => Assert.Equal("BN-V-001", e.PatientCode));

        // Y lệnh điều trị (quyết định 135): của đúng người bệnh, đến hết ngày cuối, không có y lệnh của ngày hôm sau.
        var orders = await services.GetRequiredService<ITreatmentOrderSource>()
            .FindAsync("BN-V-001", new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 5), CancellationToken.None);
        Assert.Equal(TreatmentOrderSourceStatus.Found, orders.Status);
        Assert.Equal(
            [
                new ExternalTreatmentOrder("YL-V-1", new DateTime(2026, 12, 5, 10, 12, 0), "Calci gluconat 10% (giả lập)", "BS Ra Y Lệnh (giả lập)"),
                new ExternalTreatmentOrder("YL-V-2", new DateTime(2026, 12, 5, 10, 20, 0), "Theo dõi điện tim (giả lập)", null),
            ],
            orders.Orders.OrderBy(o => o.OrderedAt));

        // Gợi ý theo họ tên kèm năm sinh (quyết định 126): HIS lưu chữ in hoa; lượt kèm mã, họ tên, năm sinh trên HIS.
        var byName = await services.GetRequiredService<IEncounterSource>()
            .FindByNameAsync("Phạm Thị Gợi Ý (giả lập)", 1988, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5), CancellationToken.None);
        Assert.Equal(EncounterSourceStatus.Found, byName.Status);
        Assert.Equal(
            new ExternalEncounter(
                "TN-3",
                new DateTime(2026, 12, 3, 10, 15, 0),
                "Phòng khám 3",
                null,
                new ExternalEncounterPatient("BN-V-003", "PHẠM THỊ GỢI Ý (GIẢ LẬP)", 1988),
                PatientCode: "BN-V-003"),
            Assert.Single(byName.Encounters));

        var statistics = await services.GetRequiredService<IDailyStatisticsSource>().GetAsync(new DateOnly(2026, 12, 5), CancellationToken.None);
        Assert.Equal(DailyStatisticsSourceStatus.Found, statistics.Status);
        Assert.Equal([new ExternalDailyStatistic("outpatientVisits", null, 1)], statistics.Items);

        var departments = await services.GetRequiredService<IDepartmentSource>().GetAsync(CancellationToken.None);
        Assert.Equal(DepartmentSourceStatus.Found, departments.Status);
        Assert.Equal([new ExternalDepartment("K01", "Khoa Khám bệnh"), new ExternalDepartment("K09", "Khoa Ngoại (giả lập)")], departments.Items);

        // Đồng bộ danh mục khoa/phòng từ view (quyết định 42) qua đúng API của phần mềm.
        var admin = await client.LoginAsAdministratorAsync();
        var (syncStatus, sync) = await client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments/sync-his", admin);
        Assert.True(syncStatus == HttpStatusCode.OK, sync.ToString());
        Assert.Equal(2, sync.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task EncounterQueryWithoutTheName_CannotSuggestByName_ButStillSearchesByCode()
    {
        await using var factory = CreateFactory(
            ReaderConnectionString(),
            "SELECT t.SOTN AS EncounterNo, t.TG AS ReceivedAt FROM dbo.V_TN t JOIN dbo.V_BN b ON b.MA = t.MA "
            + "WHERE (b.MA = @PatientCode OR b.SOCCCD = @CitizenId) AND t.TG >= @From AND t.TG < @To");
        var source = factory.Services.GetRequiredService<IEncounterSource>();
        var days = (From: new DateOnly(2026, 12, 1), To: new DateOnly(2026, 12, 5));

        var byName = await source.FindByNameAsync("Phạm Thị Gợi Ý (giả lập)", 1988, days.From, days.To, CancellationToken.None);
        var byCode = await source.FindAsync("BN-V-003", null, days.From, days.To, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.NotSupported, byName.Status);
        Assert.Equal(["TN-3"], byCode.Encounters.Select(e => e.EncounterNo));
        // Câu truy vấn không có cột PatientCode: vẫn gắn được lượt, chỉ không tự điền mã y tế (quyết định 127).
        Assert.Null(Assert.Single(byCode.Encounters).PatientCode);
    }

    [Fact]
    public async Task DatabaseUnreachableOrNoPermission_ReportsUnavailable_SoStaffCanTypeManually()
    {
        // Tài khoản không có quyền trên view nữa: lỗi quyền SQL, phần mềm vẫn chạy và cho nhập tay.
        await ExecAsync(Shared, $"REVOKE SELECT ON dbo.V_BN FROM [{Login}]; REVOKE SELECT ON dbo.V_KHOA FROM [{Login}]");
        await using var factory = CreateFactory(ReaderConnectionString());
        using var client = factory.CreateHttpsClient();
        var nurse = (await client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (status, body) = await client.SendJsonAsync(HttpMethod.Post, "/api/v1/patients/lookup-source", nurse, new { patientCode = "BN-V-001" });
        var departments = await factory.Services.GetRequiredService<IDepartmentSource>().GetAsync(CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Unavailable", body.GetProperty("status").GetString());
        Assert.Equal(DepartmentSourceStatus.Unavailable, departments.Status);

        // CSDL không tồn tại (sai tên CSDL chung): không đăng nhập được vào CSDL.
        await using var wrong = CreateFactory(ReaderConnectionString("KhongCo_" + _id));
        using var wrongClient = wrong.CreateHttpsClient();
        var token = (await wrongClient.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var (_, wrongBody) = await wrongClient.SendJsonAsync(HttpMethod.Post, "/api/v1/patients/lookup-source", token, new { patientCode = "BN-V-001" });
        Assert.Equal("Unavailable", wrongBody.GetProperty("status").GetString());
    }

    [Fact]
    public async Task MissingConnectionString_StopsStartup()
    {
        await using var factory = new DatabaseApiFactory(sql, new Dictionary<string, string?>
        {
            ["PatientSource:Provider"] = "Database",
            ["PatientSource:Query"] = "SELECT 1 AS PatientCode WHERE @PatientCode IS NOT NULL",
        });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateHttpsClient());
        Assert.Contains("PatientSource__ConnectionString", error.ToString(), StringComparison.Ordinal);
    }
}
