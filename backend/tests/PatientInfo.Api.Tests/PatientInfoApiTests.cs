using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Testcontainers.MsSql;
using TestSupport;

namespace PatientInfo.Api.Tests;

/// <summary>
/// API thông tin người bệnh chạy thật trên SQL Server (Testcontainers). CSDL "bệnh viện" giả lập: bảng và cột đặt tên
/// tiếng Việt, dữ liệu giả lập; câu truy vấn đổi tên cột bằng AS như khi cấu hình thật.
/// </summary>
public sealed class PatientInfoApiFixture : IAsyncLifetime
{
    public const string ApiKey = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001";

    private const string Query =
        "SELECT MaBN AS PatientCode, HoTen AS FullName, NgaySinh AS DateOfBirth, GioiTinh AS Gender, SoCCCD AS CitizenId, " +
        "NgayCapCCCD AS CitizenIdIssueDate, SoCMND AS OldIdNumber, " +
        "DienThoai AS PhoneNumber, DiaChi AS PermanentAddress, DiaChiHienTai AS CurrentAddress, DanToc AS Ethnicity, " +
        "SoTheBHYT AS HealthInsuranceNumber " +
        "FROM dbo.BenhNhan WHERE MaBN = @PatientCode OR SoCCCD = @CitizenId";

    /// <summary>
    /// Lượt tiếp nhận (quyết định 25): bảng tiếp nhận nối bảng người bệnh để tra được theo mã y tế, CCCD, hoặc họ tên kèm năm sinh
    /// (quyết định 126: so họ tên không phân biệt hoa thường, dấu bằng COLLATE; API lọc lại chặt hơn).
    /// </summary>
    public const string EncounterQuery =
        "SELECT t.SoTiepNhan AS EncounterNo, t.ThoiGian AS ReceivedAt, t.NoiTiepNhan AS Place, t.NguoiTiepNhan AS ReceivedBy, " +
        "b.MaBN AS PatientCode, b.HoTen AS FullName, YEAR(b.NgaySinh) AS BirthYear " +
        "FROM dbo.TiepNhan t JOIN dbo.BenhNhan b ON b.MaBN = t.MaBN " +
        "WHERE (b.MaBN = @PatientCode OR b.SoCCCD = @CitizenId " +
        "OR (b.HoTen COLLATE Latin1_General_CI_AI = @FullName AND YEAR(b.NgaySinh) = @BirthYear)) " +
        "AND t.ThoiGian >= @From AND t.ThoiGian < @To";

    /// <summary>Câu truy vấn lượt tiếp nhận trước quyết định 126 (chưa tra theo họ tên).</summary>
    public const string EncounterQueryWithoutName =
        "SELECT t.SoTiepNhan AS EncounterNo, t.ThoiGian AS ReceivedAt, t.NoiTiepNhan AS Place, t.NguoiTiepNhan AS ReceivedBy " +
        "FROM dbo.TiepNhan t JOIN dbo.BenhNhan b ON b.MaBN = t.MaBN " +
        "WHERE (b.MaBN = @PatientCode OR b.SoCCCD = @CitizenId) AND t.ThoiGian >= @From AND t.ThoiGian < @To";

    /// <summary>
    /// Số liệu trong ngày cho bảng tổng hợp điều dưỡng (quyết định 31): nhiều câu SELECT nối bằng UNION ALL, mỗi dòng một chỉ
    /// số; người bệnh chờ nhập viện tính theo khoa.
    /// </summary>
    private const string DailyStatisticsQuery =
        "SELECT 'outpatientVisits' AS Indicator, NULL AS DepartmentCode, COUNT(*) AS Value FROM dbo.TiepNhan " +
        "WHERE ThoiGian >= @From AND ThoiGian < @To " +
        "UNION ALL SELECT 'waitingAdmission', MaKhoa, COUNT(*) FROM dbo.ChoNhapVien WHERE ThoiGian >= @From AND ThoiGian < @To GROUP BY MaKhoa " +
        "UNION ALL SELECT LoaiChiDinh, NULL, COUNT(*) FROM dbo.ChiDinhCLS WHERE ThoiGian >= @From AND ThoiGian < @To GROUP BY LoaiChiDinh";

    /// <summary>Danh mục khoa/phòng (quyết định 42): chỉ khoa/phòng đang hoạt động.</summary>
    private const string DepartmentQuery =
        "SELECT MaKhoa AS Code, TenKhoa AS Name FROM dbo.KhoaPhong WHERE HoatDong = 1";

    /// <summary>Y lệnh điều trị của một người bệnh (quyết định 135), để bác sĩ chọn làm hướng xử trí kết quả nguy cấp.</summary>
    public const string TreatmentOrderQuery =
        "SELECT MaYLenh AS OrderId, ThoiGian AS OrderedAt, NoiDung AS Content, BacSi AS OrderedBy FROM dbo.YLenh " +
        "WHERE MaBN = @PatientCode AND ThoiGian >= @From AND ThoiGian < @To";

    /// <summary>Giờ khám của một lượt tiếp nhận (quyết định 181).</summary>
    private const string ExaminationQuery =
        "SELECT BatDau AS StartedAt, MaBS AS DoctorCode, TenBS AS DoctorName FROM dbo.LuotKham WHERE SoTiepNhan = CAST(@EncounterNo AS varchar(30))";

    private static readonly string SqlServerImage =
        Environment.GetEnvironmentVariable("CONSENT_TEST_SQL_IMAGE") is { Length: > 0 } image ? image : "mcr.microsoft.com/mssql/server:2025-latest";

    private MsSqlContainer? _sql;
    private WebApplication? _app;
    private HttpClient? _client;

    public HttpClient Client => _client ?? throw new InvalidOperationException("API thử nghiệm chưa khởi động.");

    /// <summary>Chuỗi kết nối tới CSDL "bệnh viện" giả lập, cho các kịch bản cần cấu hình API khác.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        var sql = _sql = await SqlServerContainers.StartAsync(() => new MsSqlBuilder(SqlServerImage).Build());
        var connectionString = ConnectionString =
            new SqlConnectionStringBuilder(sql.GetConnectionString()) { InitialCatalog = "BenhVienGiaLap" }.ConnectionString;
        await using (var master = new SqlConnection(sql.GetConnectionString()))
        {
            await master.OpenAsync();
            await using var create = new SqlCommand("CREATE DATABASE BenhVienGiaLap", master);
            await create.ExecuteNonQueryAsync();
        }

        await using (var source = new SqlConnection(connectionString))
        {
            await source.OpenAsync();
            await using var setup = new SqlCommand(
                """
                CREATE TABLE dbo.BenhNhan (MaBN nvarchar(20) PRIMARY KEY, HoTen nvarchar(200), NgaySinh date, GioiTinh nvarchar(5),
                    SoCCCD nvarchar(12), DienThoai nvarchar(15), DiaChi nvarchar(300), DanToc nvarchar(50), SoTheBHYT nvarchar(20),
                    NgayCapCCCD nvarchar(10), SoCMND nvarchar(12), DiaChiHienTai nvarchar(300));
                INSERT INTO dbo.BenhNhan VALUES
                    (N'BN-GL-001', N'Lê Văn Thử (giả lập)', '1970-02-03', N'Nam', N'079070000123', N'0900000123', N'Số 1 Đường Giả Lập', N'Kinh', N'gd479079070000123', N'01/06/2021', N'070123456', N'Số 2 Đường Hiện Tại'),
                    (N'BN-GL-002', N'Trần Thị Mẫu (giả lập)', '1985-03-12', N'Nữ', N'001085000009', NULL, NULL, NULL, NULL, NULL, NULL, NULL),
                    (N'BN-GL-003', N'PHẠM THỊ GỢI Ý (GIẢ LẬP)', '1988-04-05', N'Nữ', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
                    (N'BN-GL-004', N'PHAM THI GOI Y (GIA LAP)', '1988-09-09', N'Nữ', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
                    (N'BN-GL-005', N'Phạm Thị Gợi Ý (giả lập)', '1990-04-05', N'Nữ', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
                    (N'BN-GL-006', N'Phạm Thị Gợi Y (giả lập)', '1988-04-05', N'Nữ', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);
                CREATE TABLE dbo.TiepNhan (SoTiepNhan nvarchar(30) PRIMARY KEY, MaBN nvarchar(20), ThoiGian datetime,
                    NoiTiepNhan nvarchar(200), NguoiTiepNhan nvarchar(200));
                INSERT INTO dbo.TiepNhan VALUES
                    (N'TN-GL-0001', N'BN-GL-001', '2026-11-10T09:00:00', N'Khoa Cấp cứu', N'Người tiếp đón A (giả lập)'),
                    (N'TN-GL-0002', N'BN-GL-001', '2026-11-11T07:30:00', N'Phòng khám 1', N'Người tiếp đón B (giả lập)'),
                    (N'TN-GL-0003', N'BN-GL-001', '2026-11-11T23:59:00', N'Phòng khám 3', NULL),
                    (N'TN-GL-0004', N'BN-GL-001', '2026-11-12T00:00:00', N'Phòng khám 2', NULL),
                    (N'TN-GL-0005', N'BN-GL-002', '2026-11-11T08:00:00', N'Phòng khám 1', N'Người tiếp đón B (giả lập)'),
                    (N'TN-GL-0006', N'BN-GL-003', '2026-11-20T10:00:00', N'Phòng khám 6', NULL),
                    (N'TN-GL-0007', N'BN-GL-004', '2026-11-20T11:00:00', N'Phòng khám 7', NULL),
                    (N'TN-GL-0008', N'BN-GL-005', '2026-11-20T12:00:00', N'Phòng khám 8', NULL),
                    (N'TN-GL-0009', N'BN-GL-006', '2026-11-20T13:00:00', N'Phòng khám 9', NULL),
                    (N'TN-GL-0010', N'BN-GL-003', '2026-11-21T08:00:00', N'Phòng khám 6', NULL);
                CREATE TABLE dbo.ChoNhapVien (Id int IDENTITY PRIMARY KEY, MaKhoa nvarchar(20), ThoiGian datetime);
                INSERT INTO dbo.ChoNhapVien (MaKhoa, ThoiGian) VALUES
                    (N'NOIA', '2026-11-11T08:00:00'), (N'NOIA', '2026-11-11T23:59:00'), (N'NGOAIB', '2026-11-11T09:00:00'),
                    (N'NOIA', '2026-11-12T00:00:00');
                CREATE TABLE dbo.ChiDinhCLS (Id int IDENTITY PRIMARY KEY, LoaiChiDinh nvarchar(30), ThoiGian datetime);
                INSERT INTO dbo.ChiDinhCLS (LoaiChiDinh, ThoiGian) VALUES
                    (N'xray', '2026-11-11T10:00:00'), (N'xray', '2026-11-11T11:00:00'), (N'mri', '2026-11-11T12:00:00'),
                    (N'xray', '2026-11-10T10:00:00');
                CREATE TABLE dbo.YLenh (MaYLenh nvarchar(30), MaBN nvarchar(20), ThoiGian datetime, NoiDung nvarchar(600), BacSi nvarchar(200));
                INSERT INTO dbo.YLenh VALUES
                    (N'YL-GL-0002', N'BN-GL-001', '2026-11-11T10:20:00', N' Theo dõi điện tim (giả lập) ', NULL),
                    (N'YL-GL-0001', N'BN-GL-001', '2026-11-11T10:12:00', N'Calci gluconat 10% (giả lập)', N'BS Ra Y Lệnh (giả lập)'),
                    (N'YL-GL-0003', N'BN-GL-001', '2026-11-11T23:59:00', N'Y lệnh cuối ngày (giả lập)', NULL),
                    (N'YL-GL-0004', N'BN-GL-001', '2026-11-12T00:00:00', N'Y lệnh hôm sau (giả lập)', NULL),
                    (N'YL-GL-0005', N'BN-GL-001', '2026-11-11T11:00:00', NULL, NULL),
                    (N'YL-GL-0006', N'BN-GL-002', '2026-11-11T10:15:00', N'Y lệnh của người bệnh khác (giả lập)', NULL);
                CREATE TABLE dbo.LuotKham (SoTiepNhan varchar(30), BatDau datetime, MaBS nvarchar(20), TenBS nvarchar(200));
                CREATE INDEX IX_LuotKham ON dbo.LuotKham (SoTiepNhan);
                INSERT INTO dbo.LuotKham VALUES
                    ('TN-GL-0001', '2026-11-10T09:40:00', N'BS02', N'BS Khám Sau (giả lập)'),
                    ('TN-GL-0001', '2026-11-10T09:20:00', N' BS01 ', N'BS Khám Trước (giả lập)'),
                    ('TN-GL-0002', NULL, N'BS01', NULL),
                    ('TN-GL-0003', '2026-11-11T08:00:00', NULL, NULL),
                    ('TN-GL-0005', '2026-11-11T08:20:00', N'BS03', NULL);
                CREATE TABLE dbo.KhoaPhong (MaKhoa nvarchar(20) PRIMARY KEY, TenKhoa nvarchar(200), HoatDong bit);
                INSERT INTO dbo.KhoaPhong VALUES
                    (N'K01', N'Khoa Khám bệnh (giả lập)', 1), (N'K02', N' Khoa Nội tổng hợp (giả lập) ', 1),
                    (N'K99', N'Khoa đã giải thể (giả lập)', 0), (N' k03 ', NULL, 1);
                CREATE TABLE dbo.TaiKhoan (TenDangNhap nvarchar(50) PRIMARY KEY, HoTen nvarchar(200), MaNV nvarchar(20), Khoa nvarchar(100),
                    HoatDong bit, MatKhau nvarchar(100));
                INSERT INTO dbo.TaiKhoan VALUES
                    (N'tk.mot', N' Người Dùng Một (giả lập) ', N'NV01', N'Khoa A (giả lập)', 1, N'bi-mat-gia-lap'),
                    (N'tk.hai', N'Người Dùng Hai (giả lập)', NULL, NULL, 0, N'bi-mat-gia-lap');
                """,
                source);
            await setup.ExecuteNonQueryAsync();
            await using var procedure = new SqlCommand(
                """
                CREATE PROCEDURE dbo.XemQuyenGiaLap @Ten nvarchar(100) AS
                BEGIN
                    SET NOCOUNT ON;
                    SELECT N'Tài khoản' AS Nhom, TenDangNhap, HoTen, MatKhau, CAST('2026-01-05' AS datetime) AS NgayTao, CAST(NULL AS datetime) AS NgayHet
                        FROM dbo.TaiKhoan WHERE TenDangNhap = @Ten;
                    SELECT N'Màn hình' AS Nhom, N'  Màn hình con (giả lập)' AS TenQuyen, N'X' AS QUYEN WHERE @Ten = N'tk.mot';
                END
                """,
                source);
            await procedure.ExecuteNonQueryAsync();
            await using var grant = new SqlCommand(
                """
                CREATE LOGIN doc_tai_khoan WITH PASSWORD = 'Gia-lap-chi-de-kiem-thu-01';
                CREATE USER doc_tai_khoan FOR LOGIN doc_tai_khoan;
                GRANT SELECT ON dbo.TaiKhoan (TenDangNhap, HoTen, MaNV, Khoa, HoatDong) TO doc_tai_khoan;
                GRANT EXECUTE ON dbo.XemQuyenGiaLap TO doc_tai_khoan;
                DENY INSERT, UPDATE, DELETE, ALTER TO doc_tai_khoan;
                """,
                source);
            await grant.ExecuteNonQueryAsync();
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = connectionString,
            ["PatientInfo:Query"] = Query,
            ["PatientInfo:EncounterQuery"] = EncounterQuery,
            ["PatientInfo:DailyStatisticsQuery"] = DailyStatisticsQuery,
            ["PatientInfo:DepartmentQuery"] = DepartmentQuery,
            ["PatientInfo:TreatmentOrderQuery"] = TreatmentOrderQuery,
            ["PatientInfo:ExaminationQuery"] = ExaminationQuery,
            ["PatientInfo:HisAccountConnectionString"] =
                new SqlConnectionStringBuilder(connectionString) { UserID = "doc_tai_khoan", Password = "Gia-lap-chi-de-kiem-thu-01" }.ConnectionString,
            ["PatientInfo:HisAccountQuery"] =
                "SELECT TenDangNhap AS AccountName, HoTen AS FullName, MaNV AS EmployeeCode, Khoa AS Department, HoatDong AS IsActive FROM dbo.TaiKhoan",
            ["PatientInfo:HisAccountPermissionProcedure"] = "dbo.XemQuyenGiaLap",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        var app = _app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        _client = app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        // Khởi tạo có thể dừng giữa chừng (ví dụ SQL Server không khởi động được): chỉ dọn những gì đã tạo.
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        if (_sql is not null)
        {
            await _sql.DisposeAsync();
        }
    }
}

/// <summary>Các kịch bản dùng chung một máy chủ SQL thử nghiệm và một phiên bản API.</summary>
public sealed class PatientInfoApiTests(PatientInfoApiFixture fixture) : IClassFixture<PatientInfoApiFixture>
{
    private const string ApiKey = PatientInfoApiFixture.ApiKey;
    private readonly HttpClient _client = fixture.Client;
    private readonly string _connectionString = fixture.ConnectionString;

    [Fact]
    public async Task Lookup_ByPatientCodeOrCitizenId_ReturnsAdministrativeInfo()
    {
        var (byCodeStatus, byCode) = await LookupAsync(new { patientCode = "BN-GL-001" });
        var (byIdStatus, byId) = await LookupAsync(new { citizenId = "001085000009" });

        Assert.Equal(HttpStatusCode.OK, byCodeStatus);
        Assert.Equal("Lê Văn Thử (giả lập)", byCode.GetProperty("fullName").GetString());
        Assert.Equal("1970-02-03", byCode.GetProperty("dateOfBirth").GetString());
        Assert.Equal("Male", byCode.GetProperty("gender").GetString());
        Assert.Equal("GD479079070000123", byCode.GetProperty("healthInsuranceNumber").GetString());
        Assert.Equal("Số 1 Đường Giả Lập", byCode.GetProperty("permanentAddress").GetString());
        Assert.Equal("Số 2 Đường Hiện Tại", byCode.GetProperty("currentAddress").GetString());
        Assert.Equal(JsonValueKind.Null, byId.GetProperty("currentAddress").ValueKind);
        // Ngày cấp CCCD lưu dạng chữ dd/MM/yyyy trong CSDL giả lập: trả về theo chuẩn yyyy-MM-dd.
        Assert.Equal("2021-06-01", byCode.GetProperty("citizenIdIssueDate").GetString());
        Assert.Equal("070123456", byCode.GetProperty("oldIdNumber").GetString());
        Assert.Equal(JsonValueKind.Null, byId.GetProperty("citizenIdIssueDate").ValueKind);
        Assert.Equal(HttpStatusCode.OK, byIdStatus);
        Assert.Equal("Female", byId.GetProperty("gender").GetString());
        Assert.Equal("BN-GL-002", byId.GetProperty("patientCode").GetString());
    }

    [Fact]
    public async Task Lookup_ValidatesInput_AndReturns404WhenMissing()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await LookupAsync(new { patientCode = "KHONG-CO" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await LookupAsync(new { patientCode = "BN-GL-001", citizenId = "079070000123" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await LookupAsync(new { })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await LookupAsync(new { citizenId = "123" })).Status);

        // Giá trị như câu lệnh SQL chỉ là tham số: không tìm thấy, bảng vẫn còn.
        Assert.Equal(HttpStatusCode.NotFound, (await LookupAsync(new { patientCode = "x' OR 1=1; DROP TABLE dbo.BenhNhan --" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await LookupAsync(new { patientCode = "BN-GL-001" })).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("khoa-sai-khoa-sai-khoa-sai-khoa-sai-0001")]
    public async Task Lookup_RequiresAValidApiKey(string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/patients/lookup") { Content = JsonContent.Create(new { patientCode = "BN-GL-001" }) };
        if (key is not null)
        {
            request.Headers.Add("X-Api-Key", key);
        }

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("Lê Văn Thử", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Health_IsOpenWithoutKey()
    {
        using var response = await _client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Encounters_ByPatientCode_ReturnTheDayNewestFirst_EndOfDayIncluded_NextMidnightExcluded()
    {
        var (status, body) = await SearchEncountersAsync(new { patientCode = "BN-GL-001", from = "2026-11-11", to = "2026-11-11" });

        Assert.Equal(HttpStatusCode.OK, status);
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["TN-GL-0003", "TN-GL-0002"], items.Select(i => i.GetProperty("encounterNo").GetString()).ToList());
        Assert.Equal("2026-11-11T07:30:00", items[1].GetProperty("receivedAt").GetString());
        Assert.Equal("Phòng khám 1", items[1].GetProperty("place").GetString());
        Assert.Equal("Người tiếp đón B (giả lập)", items[1].GetProperty("receivedBy").GetString());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("receivedBy").ValueKind);
        // Tra theo mã hoặc CCCD: trả kèm mã người bệnh trên HIS của lượt (quyết định 127), không trả họ tên, năm sinh dù câu truy vấn
        // có các cột này (chỉ dùng khi tra theo họ tên).
        Assert.All(items, i => Assert.Equal(
            ("BN-GL-001", JsonValueKind.Null, JsonValueKind.Null),
            (i.GetProperty("patientCode").GetString(), i.GetProperty("fullName").ValueKind, i.GetProperty("birthYear").ValueKind)));
    }

    [Fact]
    public async Task Encounters_ByNameAndBirthYear_KeepOnlyTheSameNameAndYear_WithTheHisPatient()
    {
        // Họ tên gửi lên viết thường, khoảng trắng thừa, Unicode tổ hợp. Câu truy vấn trả cả bốn người cùng họ tên (bỏ dấu); API chỉ
        // giữ người cùng năm sinh 1988 và cùng họ tên: chữ in hoa có dấu, hoặc HIS lưu không dấu; "Gợi Y" khác "Gợi Ý" thì bỏ.
        var (status, body) = await SearchEncountersAsync(new
        {
            fullName = "  phạm   thị gợi ý (giả lập) ".Normalize(System.Text.NormalizationForm.FormD),
            birthYear = 1988,
            from = "2026-11-20",
            to = "2026-11-20",
        });

        Assert.Equal(HttpStatusCode.OK, status);
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            [("TN-GL-0007", "BN-GL-004", "PHAM THI GOI Y (GIA LAP)", 1988), ("TN-GL-0006", "BN-GL-003", "PHẠM THỊ GỢI Ý (GIẢ LẬP)", 1988)],
            items.Select(i => (i.GetProperty("encounterNo").GetString(), i.GetProperty("patientCode").GetString(),
                i.GetProperty("fullName").GetString(), i.GetProperty("birthYear").GetInt32())).ToList());
        Assert.Equal(("2026-11-20T11:00:00", "Phòng khám 7"), (items[0].GetProperty("receivedAt").GetString(), items[0].GetProperty("place").GetString()));
    }

    [Fact]
    public async Task Encounters_ByName_ValidateTheNameAndBirthYear()
    {
        var day = "2026-11-20";
        // Đúng một trong ba: mã, CCCD, hoặc họ tên; họ tên đi kèm năm sinh 1900–2100; năm sinh chỉ dùng khi tra theo họ tên.
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { patientCode = "BN-GL-003", fullName = "Người Giả Lập", birthYear = 1988, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "Người Giả Lập", from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { patientCode = "BN-GL-003", birthYear = 1988, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "  ", birthYear = 1988, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "Người Giả Lập", birthYear = 1899, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "Người Giả Lập", birthYear = 2101, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "123 456", birthYear = 1988, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "Người " + new string('X', 95), birthYear = 1988, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { fullName = "Người Giả Lập", birthYear = 1988, from = day })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SearchEncountersAsync(new { fullName = "Người " + new string('X', 94), birthYear = 1900, from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SearchEncountersAsync(new { fullName = "Người Giả Lập", birthYear = 2100, from = day, to = day })).Status);

        // Họ tên như câu lệnh SQL chỉ là tham số: không có lượt nào, bảng vẫn còn.
        var (status, body) = await SearchEncountersAsync(new { fullName = "x' OR 1=1; DROP TABLE dbo.TiepNhan --", birthYear = 1988, from = day, to = day });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(2, (await SearchEncountersAsync(new { fullName = "Phạm Thị Gợi Ý (giả lập)", birthYear = 1988, from = day, to = day })).Body.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Encounters_ByCitizenId_OrOverSeveralDays()
    {
        var (byIdStatus, byId) = await SearchEncountersAsync(new { citizenId = "001085000009", from = "2026-11-11", to = "2026-11-11" });
        var (rangeStatus, range) = await SearchEncountersAsync(new { patientCode = "BN-GL-001", from = "2026-11-10", to = "2026-11-12" });

        Assert.Equal(HttpStatusCode.OK, byIdStatus);
        Assert.Equal(["TN-GL-0005"], byId.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("encounterNo").GetString()).ToList());
        // Tra theo CCCD: kèm mã người bệnh trên HIS của lượt (quyết định 127: BTH-DOP điền cho hồ sơ chưa có mã), không kèm họ tên.
        var byIdItem = byId.GetProperty("items")[0];
        Assert.Equal(
            ("BN-GL-002", JsonValueKind.Null, JsonValueKind.Null),
            (byIdItem.GetProperty("patientCode").GetString(), byIdItem.GetProperty("fullName").ValueKind, byIdItem.GetProperty("birthYear").ValueKind));
        Assert.Equal(HttpStatusCode.OK, rangeStatus);
        Assert.Equal(
            ["TN-GL-0004", "TN-GL-0003", "TN-GL-0002", "TN-GL-0001"],
            range.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("encounterNo").GetString()).ToList());
    }

    [Fact]
    public async Task Encounters_ValidateInput_AndTreatValuesAsParametersOnly()
    {
        var day = "2026-11-11";
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { patientCode = "BN-GL-001", citizenId = "079070000123", from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { citizenId = "123", from = day, to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { patientCode = "BN-GL-001", to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { patientCode = "BN-GL-001", from = "2026-11-12", to = day })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SearchEncountersAsync(new { patientCode = "BN-GL-001", from = "2025-11-10", to = day })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SearchEncountersAsync(new { patientCode = "BN-GL-001", from = "2025-11-11", to = day })).Status);

        // Giá trị như câu lệnh SQL chỉ là tham số: không có lượt nào, bảng vẫn còn.
        var (status, body) = await SearchEncountersAsync(new { patientCode = "x' OR 1=1; DROP TABLE dbo.TiepNhan --", from = day, to = day });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(2, (await SearchEncountersAsync(new { patientCode = "BN-GL-001", from = day, to = day })).Body.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Encounters_RequireAValidApiKey()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/encounters/search")
        {
            Content = JsonContent.Create(new { patientCode = "BN-GL-001", from = "2026-11-11", to = "2026-11-11" }),
        };

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("TN-GL", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DailyStatistics_CountTheHospitalDay_EndOfDayIncluded_NextMidnightExcluded()
    {
        var (status, body) = await DailyStatisticsAsync(new { date = "2026-11-11" });

        Assert.Equal(HttpStatusCode.OK, status);
        var items = body.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("indicator").GetString(), i.GetProperty("departmentCode").GetString(), i.GetProperty("value").GetInt32()))
            .OrderBy(i => i.Item1, StringComparer.Ordinal)
            .ThenBy(i => i.Item2, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            [("mri", null, 1), ("outpatientVisits", null, 3), ("waitingAdmission", "NGOAIB", 1), ("waitingAdmission", "NOIA", 2), ("xray", null, 2)],
            items);
    }

    [Fact]
    public async Task DailyStatistics_RequireADate_AndAValidApiKey()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await DailyStatisticsAsync(new { })).Status);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/daily-statistics")
        {
            Content = JsonContent.Create(new { date = "2026-11-11" }),
        };
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DailyStatistics_WithoutAConfiguredQuery_AreNotImplemented()
    {
        // Phòng CNTT chưa đặt PatientInfo__DailyStatisticsQuery: bảng tổng hợp điều dưỡng nhập tay số liệu HIS.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = "Server=khong-dung.gia-lap.local;Database=BenhVienGiaLap",
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/daily-statistics")
        {
            Content = JsonContent.Create(new { date = "2026-11-11" }),
        };
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
        await app.StopAsync();
    }

    [Fact]
    public async Task Departments_ReturnTheActiveHospitalDepartments_TrimmedWithTheCodeAsAMissingName()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/departments");
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var items = body.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("code").GetString(), i.GetProperty("name").GetString()))
            .OrderBy(i => i.Item1, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            [("K01", "Khoa Khám bệnh (giả lập)"), ("K02", "Khoa Nội tổng hợp (giả lập)"), ("k03", "k03")],
            items);
    }

    [Fact]
    public async Task Departments_RequireAValidApiKey()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/departments");
        request.Headers.Add("X-Api-Key", "khoa-sai-gia-lap-chi-dung-trong-kiem-thu-0002");

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("Khoa", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PatientInfoProgram.MaxDepartments, HttpStatusCode.OK)]
    [InlineData(PatientInfoProgram.MaxDepartments + 1, HttpStatusCode.UnprocessableEntity)]
    public async Task Departments_OverTheLimit_AreRefused_NotTruncated(int rows, HttpStatusCode expected)
    {
        // Cắt bớt thì phần mềm phiếu sẽ coi các khoa bị cắt là ngừng sử dụng: quá giới hạn thì báo lỗi.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = _connectionString,
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:DepartmentQuery"] =
                $"SELECT TOP ({rows}) CONCAT(N'K', n) AS Code, CONCAT(N'Khoa giả lập ', n) AS Name " +
                "FROM (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects a CROSS JOIN sys.all_objects b) t",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/departments");
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(rows, body.GetProperty("items").GetArrayLength());
        }

        await app.StopAsync();
    }

    [Fact]
    public async Task Departments_WithoutAConfiguredQuery_AreNotImplemented()
    {
        // Phòng CNTT chưa đặt PatientInfo__DepartmentQuery: phần mềm phiếu báo chưa cấu hình, danh mục khoa giữ nguyên.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = "Server=khong-dung.gia-lap.local;Database=BenhVienGiaLap",
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/departments");
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
        await app.StopAsync();
    }

    [Fact]
    public async Task Encounters_ByName_WithAQueryThatDoesNotUseTheName_AreNotImplemented_ByCodeStillWorks()
    {
        // Bệnh viện chưa sửa PatientInfo__EncounterQuery theo quyết định 126: tra theo họ tên báo 501, tra theo mã vẫn chạy.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = _connectionString,
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:EncounterQuery"] = PatientInfoApiFixture.EncounterQueryWithoutName,
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();

        async Task<HttpStatusCode> SearchAsync(object body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/encounters/search") { Content = JsonContent.Create(body) };
            request.Headers.Add("X-Api-Key", ApiKey);
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.NotImplemented, await SearchAsync(new { fullName = "Phạm Thị Gợi Ý (giả lập)", birthYear = 1988, from = "2026-11-20", to = "2026-11-20" }));
        Assert.Equal(HttpStatusCode.OK, await SearchAsync(new { patientCode = "BN-GL-003", from = "2026-11-20", to = "2026-11-20" }));
        await app.StopAsync();
    }

    [Fact]
    public async Task Encounters_ByName_WithABroadQuery_StillKeepOnlyTheSameNameAndBirthYear()
    {
        // Câu truy vấn viết rộng (LIKE, không lọc năm sinh): API vẫn lọc lại, không trả lượt của người khác họ tên hay năm sinh.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = _connectionString,
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:EncounterQuery"] =
                "SELECT t.SoTiepNhan AS EncounterNo, t.ThoiGian AS ReceivedAt, b.MaBN AS PatientCode, b.HoTen AS FullName, b.NgaySinh AS DateOfBirth " +
                "FROM dbo.TiepNhan t JOIN dbo.BenhNhan b ON b.MaBN = t.MaBN " +
                "WHERE (b.MaBN = @PatientCode OR b.SoCCCD = @CitizenId OR (@BirthYear IS NOT NULL " +
                "AND b.HoTen COLLATE Latin1_General_CI_AI LIKE N'%' + LEFT(@FullName, 3) + N'%')) AND t.ThoiGian >= @From AND t.ThoiGian < @To",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/encounters/search")
        {
            Content = JsonContent.Create(new { fullName = "Phạm Thị Gợi Ý (giả lập)", birthYear = 1988, from = "2026-11-20", to = "2026-11-21" }),
        };
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [("TN-GL-0010", 1988), ("TN-GL-0007", 1988), ("TN-GL-0006", 1988)],
            body.RootElement.GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("encounterNo").GetString(), i.GetProperty("birthYear").GetInt32())).ToList());
        await app.StopAsync();
    }

    [Fact]
    public async Task Encounters_WithoutAConfiguredQuery_AreNotImplemented()
    {
        // Bệnh viện chưa đặt PatientInfo__EncounterQuery: tra người bệnh vẫn chạy, tra lượt tiếp nhận báo 501.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = "Server=khong-dung.gia-lap.local;Database=BenhVienGiaLap",
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/encounters/search")
        {
            Content = JsonContent.Create(new { patientCode = "BN-GL-001", from = "2026-11-11", to = "2026-11-11" }),
        };
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
        await app.StopAsync();
    }

    [Fact]
    public async Task TreatmentOrders_OfThePatient_OldestFirst_EndOfDayIncluded_NextMidnightExcluded()
    {
        var (status, body) = await TreatmentOrdersAsync(new { patientCode = " BN-GL-001 ", from = "2026-11-11", to = "2026-11-11" });

        Assert.Equal(HttpStatusCode.OK, status);
        var items = body.GetProperty("items").EnumerateArray()
            .Select(i => (
                i.GetProperty("orderId").GetString(), i.GetProperty("orderedAt").GetString(), i.GetProperty("content").GetString(),
                i.GetProperty("orderedBy").GetString()))
            .ToList();

        // Dòng thiếu nội dung bị bỏ; không có y lệnh của người bệnh khác hay của ngày hôm sau.
        Assert.Equal(
            [
                ("YL-GL-0001", "2026-11-11T10:12:00", "Calci gluconat 10% (giả lập)", "BS Ra Y Lệnh (giả lập)"),
                ("YL-GL-0002", "2026-11-11T10:20:00", "Theo dõi điện tim (giả lập)", null),
                ("YL-GL-0003", "2026-11-11T23:59:00", "Y lệnh cuối ngày (giả lập)", null),
            ],
            items);

        var (_, twoDays) = await TreatmentOrdersAsync(new { patientCode = "BN-GL-001", from = "2026-11-11", to = "2026-11-12" });
        Assert.Equal(4, twoDays.GetProperty("items").GetArrayLength());
        var (_, nobody) = await TreatmentOrdersAsync(new { patientCode = "KHONG-CO", from = "2026-11-11", to = "2026-11-11" });
        Assert.Equal(0, nobody.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task TreatmentOrders_ValidateInput_TreatValuesAsParametersOnly_AndRequireAValidApiKey()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await TreatmentOrdersAsync(new { from = "2026-11-11", to = "2026-11-11" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await TreatmentOrdersAsync(new { patientCode = new string('1', 51), from = "2026-11-11", to = "2026-11-11" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await TreatmentOrdersAsync(new { patientCode = "BN-GL-001", from = "2026-11-11" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await TreatmentOrdersAsync(new { patientCode = "BN-GL-001", from = "2026-11-12", to = "2026-11-11" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await TreatmentOrdersAsync(new { patientCode = "BN-GL-001", from = "2026-10-01", to = "2026-11-11" })).Status);

        var (status, injected) = await TreatmentOrdersAsync(new { patientCode = "x' OR 1=1 --", from = "2026-11-11", to = "2026-11-11" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0, injected.GetProperty("items").GetArrayLength());

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/treatment-orders/search")
        {
            Content = JsonContent.Create(new { patientCode = "BN-GL-001", from = "2026-11-11", to = "2026-11-11" }),
        };
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("YL-GL", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HisAccounts_AreListed_WithoutTheirPasswords()
    {
        var (status, body) = await HisAccountsAsync(HttpMethod.Get, "/api/v1/his-accounts", null);

        Assert.Equal(HttpStatusCode.OK, status);
        var items = body.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("accountName").GetString()!);
        Assert.Equal(["tk.hai", "tk.mot"], items.Keys.Order());
        Assert.Equal("Người Dùng Một (giả lập)", items["tk.mot"].GetProperty("fullName").GetString());
        Assert.Equal("NV01", items["tk.mot"].GetProperty("employeeCode").GetString());
        Assert.True(items["tk.mot"].GetProperty("isActive").GetBoolean());
        Assert.False(items["tk.hai"].GetProperty("isActive").GetBoolean());
        Assert.DoesNotContain("bi-mat", body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HisAccountPermissions_ReturnEveryTableOfTheProcedure_AsIs_WithoutSecretColumns()
    {
        var (status, body) = await HisAccountsAsync(HttpMethod.Post, "/api/v1/his-accounts/permissions", new { accountName = " tk.mot " });

        Assert.Equal(HttpStatusCode.OK, status);
        var tables = body.GetProperty("tables").EnumerateArray().ToList();
        Assert.Equal(2, tables.Count);
        Assert.Equal(["Nhom", "TenDangNhap", "HoTen", "NgayTao", "NgayHet"], tables[0].GetProperty("columns").EnumerateArray().Select(c => c.GetString()!));
        Assert.Equal(
            ["Tài khoản", "tk.mot", " Người Dùng Một (giả lập)", "05/01/2026", null],
            tables[0].GetProperty("rows")[0].EnumerateArray().Select(c => c.GetString()));
        Assert.Equal("  Màn hình con (giả lập)", tables[1].GetProperty("rows")[0][1].GetString());
        Assert.False(tables[1].GetProperty("truncated").GetBoolean());
        Assert.DoesNotContain("bi-mat", body.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HisAccountPermissions_ValidateInput_TreatTheNameAsAParameterOnly_AndRequireAValidApiKey()
    {
        const string path = "/api/v1/his-accounts/permissions";
        Assert.Equal(HttpStatusCode.BadRequest, (await HisAccountsAsync(HttpMethod.Post, path, new { accountName = " " })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await HisAccountsAsync(HttpMethod.Post, path, new { accountName = new string('a', 101) })).Status);

        var (status, injected) = await HisAccountsAsync(HttpMethod.Post, path, new { accountName = "x'; DROP TABLE dbo.TaiKhoan --" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.All(injected.GetProperty("tables").EnumerateArray(), t => Assert.Equal(0, t.GetProperty("rows").GetArrayLength()));

        Assert.Equal(HttpStatusCode.Unauthorized, (await HisAccountsAsync(HttpMethod.Get, "/api/v1/his-accounts", null, "sai-khoa")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await HisAccountsAsync(HttpMethod.Post, path, new { accountName = "tk.mot" }, "sai-khoa")).Status);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> HisAccountsAsync(HttpMethod method, string path, object? body, string key = ApiKey)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-Api-Key", key);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    [Theory]
    [InlineData("PASSWORD")]
    [InlineData("MatKhau")]
    [InlineData("MAT_KHAU")]
    [InlineData("PwdHash")]
    public void HisAccountSecretColumns_AreRecognised(string column) => Assert.True(HisAccountRepository.IsSecretColumn(column));

    [Theory]
    [InlineData(null, null, null, true)]
    [InlineData("Server=x", "SELECT a AS AccountName FROM b", "dbo.XemQuyen", true)]
    [InlineData("Server=x", "SELECT a AS AccountName FROM b", "[dbo].[XemQuyen]", true)]
    [InlineData("Server=x", "SELECT a AS AccountName FROM b", null, false)]
    [InlineData(null, "SELECT a AS AccountName FROM b", "dbo.XemQuyen", false)]
    [InlineData("Server=x", "DELETE FROM b", "dbo.XemQuyen", false)]
    [InlineData("Server=x", "SELECT 1; DELETE FROM b", "dbo.XemQuyen", false)]
    [InlineData("Server=x", "SELECT a AS AccountName FROM b", "dbo.XemQuyen; DROP TABLE b", false)]
    [InlineData("Server=x", "SELECT a AS AccountName FROM b", "EXEC dbo.XemQuyen", false)]
    public void HisAccountSettings_AreAllOrNothing_AndTheProcedureIsOnlyAName(string? connection, string? query, string? procedure, bool valid) =>
        Assert.Equal(valid, new PatientInfoOptions
        {
            HisAccountConnectionString = connection, HisAccountQuery = query, HisAccountPermissionProcedure = procedure,
        }.HasValidHisAccounts);

    [Fact]
    public async Task Examinations_OnlyForTheAskedEncounters_EarliestFirst_SkipsNotStarted()
    {
        var (status, body) = await ExaminationsAsync(new { encounterNos = new[] { " TN-GL-0001 ", "TN-GL-0002", "TN-GL-0003", "x' OR 1=1 --", "TN-GL-0001" } });

        Assert.Equal(HttpStatusCode.OK, status);
        var item = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal("TN-GL-0001", item.GetProperty("encounterNo").GetString());
        Assert.Equal("2026-11-10T09:20:00", item.GetProperty("startedAt").GetString());
        Assert.Equal(("BS01", "BS Khám Trước (giả lập)"), (item.GetProperty("doctorCode").GetString(), item.GetProperty("doctorName").GetString()));

        Assert.Equal(HttpStatusCode.BadRequest, (await ExaminationsAsync(new { })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await ExaminationsAsync(new { encounterNos = new[] { new string('1', 51) } })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await ExaminationsAsync(new { encounterNos = Enumerable.Range(0, 101).Select(i => $"TN-{i}") })).Status);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("SELECT a AS StartedAt FROM b WHERE c = @EncounterNo", true)]
    [InlineData("SELECT a AS StartedAt FROM b", false)] // Không lọc theo số tiếp nhận: đọc cả bảng.
    [InlineData("SELECT 1; DELETE FROM b WHERE c = @EncounterNo", false)]
    public void ExaminationQuery_MustAskForOneEncounter(string? query, bool valid) =>
        Assert.Equal(valid, new PatientInfoOptions { ExaminationQuery = query }.HasValidExaminationQuery);

    private async Task<(HttpStatusCode Status, JsonElement Body)> ExaminationsAsync(object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/examinations/search") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Api-Key", ApiKey);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    [Theory]
    [InlineData("/api/v1/treatment-orders/search")]
    [InlineData("/api/v1/examinations/search")]
    [InlineData("/api/v1/his-accounts/permissions")]
    public async Task OptionalFeatures_WithoutTheirSettings_AreNotImplemented(string path)
    {
        // Phòng CNTT chưa đặt PatientInfo__TreatmentOrderQuery: bác sĩ kết thúc kèm lý do không chọn được y lệnh.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PatientInfo:ConnectionString"] = "Server=khong-dung.gia-lap.local;Database=BenhVienGiaLap",
            ["PatientInfo:Query"] = "SELECT MaBN AS PatientCode FROM dbo.BenhNhan WHERE MaBN = @PatientCode",
            ["PatientInfo:ApiKeys:0"] = ApiKey,
        });
        await using var app = PatientInfoProgram.Build(builder);
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { patientCode = "BN-GL-001", from = "2026-11-11", to = "2026-11-11", accountName = "tk.mot" }),
        };
        request.Headers.Add("X-Api-Key", ApiKey);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
        await app.StopAsync();
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> TreatmentOrdersAsync(object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/treatment-orders/search") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Api-Key", ApiKey);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SearchEncountersAsync(object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/encounters/search") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Api-Key", ApiKey);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> DailyStatisticsAsync(object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/daily-statistics") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Api-Key", ApiKey);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> LookupAsync(object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/patients/lookup") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Api-Key", ApiKey);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }
}
