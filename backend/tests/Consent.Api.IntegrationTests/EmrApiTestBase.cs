using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Consent.Api.Background;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Infrastructure.Emr;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Phần dùng chung của các test đẩy PDF phiếu đã ký lên HIS: CSDL HIS giả lập trên SQL Server thật (tên bảng, cột tự đặt), tài khoản SQL chỉ có
/// quyền SELECT bảng tra cứu và SELECT, INSERT bảng đính kèm như tài liệu triển khai; dịch vụ xác thực và lưu tệp của HIS giả lập. Dữ liệu
/// giả lập.
/// </summary>
public abstract class EmrApiTestBase(SqlServerFixture sql) : IAsyncLifetime
{
    private protected const string HisUser = "nv_demo";
    private protected const string OtherHisUser = "nv_demo_2";
    private protected const string HisPassword = "mat-khau-his-gia-lap";
    private protected const string EncounterNo = "TN-EMR-1";
    private protected const string ConsentTemplate = "QT-KNGT-BM02";
    private protected const string AssessmentTemplate = "QT-KNGT-BM10";

    private readonly string _id = Guid.NewGuid().ToString("N")[..10];
    private protected readonly string _password = "Kt!" + Guid.NewGuid().ToString("N") + "aA1";
    private protected readonly FakeHisServices _his = new();
    private protected readonly MovableClock _clock = new();
    private readonly List<IAsyncDisposable> _started = [];

    private protected SqlServerFixture Sql => sql;

    private protected string His => "HisGia_" + _id;

    private protected string Writer => "emr_ghi_" + _id;

    private protected string PatientCode => "BN-EMR-" + _id;

    public async Task InitializeAsync()
    {
        await ExecAsync("master", $"CREATE DATABASE [{His}]");
        await ExecAsync("master", $"CREATE LOGIN [{Writer}] WITH PASSWORD = '{_password}', CHECK_POLICY = OFF");
        await ExecAsync(His, $"""
            CREATE TABLE dbo.HisDocumentTypes (ID int PRIMARY KEY, Code nvarchar(50), Name nvarchar(200));
            CREATE TABLE dbo.HisFolders (ID int PRIMARY KEY, Name nvarchar(200), GroupName nvarchar(50), IsOutpatient bit, Ord int, ParentRef int);
            CREATE TABLE dbo.HisPatients (ID int PRIMARY KEY, Code nvarchar(50));
            CREATE TABLE dbo.HisEncounters (ID int PRIMARY KEY, No nvarchar(30), PatientRef int);
            CREATE TABLE dbo.HisAdmissions (ID int PRIMARY KEY, No nvarchar(30), EncounterRef int);
            CREATE TABLE dbo.HisAttachments (RowId int IDENTITY PRIMARY KEY, SyncRef varchar(36), TypeCode nvarchar(50), TypeName nvarchar(200),
                PatientRef int, EncounterRef int, RecordRef int, PatientCode nvarchar(50), OriginalName nvarchar(200), FileTitle nvarchar(200),
                FileType nvarchar(10), FilePath nvarchar(1000), UploadName nvarchar(200), Description nvarchar(200), CreatedBy nvarchar(50),
                UpdatedBy nvarchar(50), ParentKey nvarchar(200), Kind varchar(20), TypeId int, FolderId int, CreatedAt datetime2);
            CREATE TABLE dbo.HisOther (SyncRef varchar(36));
            INSERT dbo.HisDocumentTypes VALUES (14, N'PGL', N'Phiếu mẫu (giả lập)'), (15, N'PND', N'Phiếu nhận định (giả lập)'), (16, NULL, N'Thiếu mã');
            INSERT dbo.HisFolders VALUES (43, N'Hồ sơ ngoại trú (giả lập)', N'G1', 1, 2, 45), (44, N'Phiếu khám (giả lập)', NULL, 1, 1, 43),
                (45, N'Bệnh án (giả lập)', N'NT', 0, 0, NULL);
            INSERT dbo.HisPatients VALUES (101, N'{PatientCode}');
            INSERT dbo.HisEncounters VALUES (201, N'{EncounterNo}', 101), (202, N'TN-EMR-CU', 101);
            INSERT dbo.HisAdmissions VALUES (302, N'25.000777', 202);
            CREATE USER [{Writer}] FOR LOGIN [{Writer}];
            GRANT SELECT ON dbo.HisDocumentTypes TO [{Writer}]; GRANT SELECT ON dbo.HisFolders TO [{Writer}];
            GRANT SELECT ON dbo.HisPatients TO [{Writer}]; GRANT SELECT ON dbo.HisEncounters TO [{Writer}];
            GRANT SELECT ON dbo.HisAdmissions (ID, No, EncounterRef) TO [{Writer}];
            GRANT SELECT, INSERT ON dbo.HisAttachments TO [{Writer}]; GRANT SELECT ON dbo.HisOther TO [{Writer}];
            """);
    }

    public async Task DisposeAsync()
    {
        foreach (var started in _started)
        {
            await started.DisposeAsync();
        }

        await ExecAsync("master", $"ALTER DATABASE [{His}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{His}]; DROP LOGIN [{Writer}]");
    }

    private protected Dictionary<string, string?> Settings(string? attachedQuery = null) => new()
    {
        ["App:EnvironmentLabel"] = "KIỂM THỬ (giả lập)",
        ["EmrSend:Target"] = "Test",
        ["EmrSend:ConnectionString"] = new SqlConnectionStringBuilder(sql.CreateConnectionString(His)) { UserID = Writer, Password = _password }.ConnectionString,
        ["EmrSend:DocumentTypeQuery"] = "SELECT ID AS Id, Code, Name FROM dbo.HisDocumentTypes ORDER BY ID",
        ["EmrSend:FolderQuery"] = "SELECT ID AS Id, Name, GroupName FROM dbo.HisFolders WHERE IsOutpatient = 1 ORDER BY Ord",
        ["EmrSend:RecordQuery"] =
            "SELECT p.ID AS PatientId, e.ID AS EncounterId, (SELECT COUNT(*) FROM dbo.HisAttachments a WHERE a.EncounterRef = e.ID "
            + "AND a.TypeId = @DocumentTypeId AND a.FolderId = @FolderId) AS ExistingDocuments FROM dbo.HisEncounters e "
            + "JOIN dbo.HisPatients p ON p.ID = e.PatientRef WHERE e.No = @EncounterNo AND p.Code = @PatientCode",
        ["EmrSend:AttachedQuery"] = attachedQuery
            ?? "SELECT TOP 1 a.RowId FROM dbo.HisEncounters e JOIN dbo.HisAttachments a ON a.EncounterRef = e.ID WHERE e.No = @EncounterNo AND a.SyncRef = @AttachmentId",
        ["EmrSend:InsertCommand"] =
            "INSERT INTO dbo.HisAttachments (SyncRef, TypeCode, TypeName, PatientRef, EncounterRef, RecordRef, PatientCode, OriginalName, FileTitle, "
            + "FileType, FilePath, UploadName, Description, CreatedBy, UpdatedBy, ParentKey, Kind, TypeId, FolderId, CreatedAt) VALUES (@AttachmentId, "
            + "@DocumentTypeCode, @DocumentTypeName, @PatientId, @EncounterId, '0', @PatientCode, @FileName, @FileTitle, @FileType, @FilePath, "
            + "@FileName, N'Tệp đính kèm bên ngoài (giả lập)', @EmployeeId, @EmployeeId, @ParentKey, 'TEP_NGOAI', @DocumentTypeId, @FolderId, SYSDATETIME())",
        ["EmrSend:LoginUrl"] = FakeHisServices.LoginUrl,
        ["EmrSend:UploadUrl"] = FakeHisServices.UploadUrl,
    };

    /// <summary>Ba câu của bệnh án nội trú (quyết định 205); câu ghi là câu ngoại trú, ID bệnh án nội trú thay cho số 0 viết sẵn.</summary>
    private protected Dictionary<string, string?> InpatientSettings() => new()
    {
        ["EmrSend:InpatientFolderQuery"] = "SELECT ID AS Id, Name, GroupName FROM dbo.HisFolders WHERE IsOutpatient = 0 ORDER BY Ord",
        ["EmrSend:InpatientRecordQuery"] =
            "SELECT p.ID AS PatientId, e.ID AS EncounterId, ISNULL(a.ID, 0) AS InpatientId, ISNULL(a.No, '0') AS InpatientNo FROM dbo.HisEncounters e "
            + "JOIN dbo.HisPatients p ON p.ID = e.PatientRef LEFT JOIN dbo.HisAdmissions a ON a.EncounterRef = e.ID "
            + "WHERE e.No = @EncounterNo AND p.Code = @PatientCode",
        ["EmrSend:InpatientInsertCommand"] =
            Settings()["EmrSend:InsertCommand"]!.Replace("@EncounterId, '0'", "@EncounterId, @InpatientId", StringComparison.Ordinal),
    };

    /// <summary>
    /// Khởi động phần mềm phiếu đã nối HIS giả lập trên SQL Server, cấp quyền đẩy lên HIS cho tiếp đón và điều dưỡng, bật công tắc, quản trị
    /// xác thực với HIS rồi chọn nơi lưu cho hai mẫu, đăng nhập tiếp đón demo.
    /// </summary>
    private protected async Task<App> StartAsync(
        string? attachedQuery = null, string? folderQuery = null, string? documentTypeQuery = null, Dictionary<string, string?>? more = null)
    {
        var settings = Settings(attachedQuery);
        foreach (var (key, value) in more ?? [])
        {
            settings[key] = value;
        }

        settings["EmrSend:FolderQuery"] = folderQuery ?? settings["EmrSend:FolderQuery"];
        settings["EmrSend:DocumentTypeQuery"] = documentTypeQuery ?? settings["EmrSend:DocumentTypeQuery"];
        var factory = new DatabaseApiFactory(sql, settings, services =>
        {
            services.Replace(ServiceDescriptor.Singleton(new EmrSendHttp(_his)));
            services.Replace(ServiceDescriptor.Singleton<IClock>(_clock));
            // Test tự gọi hàng tự gửi, không để tiến trình nền thật chạy xen vào.
            services.Remove(services.Single(d => d.ImplementationType == typeof(EmrWorker)));
        });
        _started.Add(factory);
        var client = factory.CreateHttpsClient();
        await ExecuteInAppAsync(factory, "INSERT INTO RolePermissions (RoleId, PermissionCode) SELECT Id, 'emr.send' FROM Roles WHERE Code IN ('RECEPTIONIST', 'NURSE')");
        var admin = await client.LoginAsAdministratorAsync();
        await OkAsync(client, HttpMethod.Put, "/api/v1/settings/emr", admin, new { enabled = true });
        await OkAsync(client, HttpMethod.Post, "/api/v1/emr/account-link", admin, new { username = HisUser, password = HisPassword });
        await OkAsync(client, HttpMethod.Put, "/api/v1/emr/places", admin,
            new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "14", folderId = "43" });
        await OkAsync(client, HttpMethod.Put, "/api/v1/emr/places", admin,
            new { kind = "Assessment", templateCode = AssessmentTemplate, documentTypeId = "15", folderId = "44" });
        var receptionist = (await client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;
        return new App(factory, client, admin, receptionist);
    }

    private protected sealed record App(DatabaseApiFactory Factory, HttpClient Client, string Admin, string Receptionist);

    private protected static async Task<JsonElement> OkAsync(HttpClient client, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await client.SendJsonAsync(method, path, token, body);
        Assert.True((int)status is >= 200 and < 300, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private protected static Task<JsonElement> LinkAsync(App app, string token, string username = HisUser) =>
        OkAsync(app.Client, HttpMethod.Post, "/api/v1/emr/account-link", token, new { username, password = HisPassword });

    private protected static Task<JsonElement> SendAsync(App app, string token, string kind, string formId, bool allowExisting = false) =>
        OkAsync(app.Client, HttpMethod.Post, "/api/v1/emr/forms/send", token, new { forms = new[] { new { kind, formId } }, allowExisting });

    private protected static async Task<JsonElement> ItemAsync(App app, string token, string formId) =>
        (await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/forms", token)).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("formId").GetString() == formId);

    private protected static Task ExecuteInAppAsync(DatabaseApiFactory factory, string text) => ExecuteOnAsync(factory.ConnectionString, text);

    private protected Task ExecAsync(string database, string text) => ExecuteOnAsync(sql.CreateConnectionString(database), text);

    private static async Task ExecuteOnAsync(string connectionString, string text)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }

    private protected static async Task<List<Dictionary<string, object?>>> RowsAsync(string connectionString, string query)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync())
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i)));
        }

        return rows;
    }

    private protected Task<List<Dictionary<string, object?>>> HisAttachmentsAsync() =>
        RowsAsync(sql.CreateConnectionString(His), "SELECT * FROM dbo.HisAttachments ORDER BY RowId");

    /// <summary>
    /// Tiếp đón lập, cho ký và xác nhận phiếu BM02 cho người bệnh demo; gắn lượt tiếp nhận, mã y tế của người bệnh (các bước đã có test
    /// riêng) thẳng trong CSDL. Trả về mã phiếu.
    /// </summary>
    private protected async Task<string> CompletedConsentAsync(App app)
    {
        var (factory, client, _, receptionist) = app;
        var patients = await OkAsync(client, HttpMethod.Get, "/api/v1/patients?keyword=001085000001", receptionist);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString()!;
        var available = await OkAsync(client, HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var templateId = available.EnumerateArray()
            .Single(t => t.GetProperty("templateCode").GetString() == ConsentTemplate).GetProperty("templateId").GetString()!;
        var created = await OkAsync(client, HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId });
        var formId = created.GetProperty("id").GetString()!;
        var form = $"/api/v1/consent-forms/{formId}";
        await OkAsync(client, HttpMethod.Put, form, receptionist, new { data = new { careScheme = "nonInsurance" }, signerKind = "Patient" });
        await OkAsync(client, HttpMethod.Post, $"{form}/submit", receptionist);
        var session = await OkAsync(client, HttpMethod.Post, $"{form}/signing-session", receptionist);
        var image = Convert.ToBase64String(TestPng.Signature());
        await OkAsync(
            client, HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!, new { image, statement = "Tôi đã nghe, hiểu và đồng ý" });
        await OkAsync(client, HttpMethod.Post, $"{form}/complete", receptionist, new { image });
        await ExecuteInAppAsync(factory, $"""
            UPDATE ConsentForms SET EncounterNo = N'{EncounterNo}' WHERE Id = '{formId}';
            UPDATE Patients SET PatientCode = N'{PatientCode}' WHERE Id = '{patientId}';
            """);
        return formId;
    }

    /// <summary>
    /// Điều dưỡng lập và ký phiếu nhận định cho người bệnh của phiếu <paramref name="consentId"/>, gắn lượt tiếp nhận thẳng trong CSDL. Trả về
    /// mã phiếu.
    /// </summary>
    private protected static async Task<string> CompletedAssessmentAsync(App app, string nurse, string consentId, string encounterNo = EncounterNo)
    {
        var patientId = (await RowsAsync(app.Factory.ConnectionString, $"SELECT PatientId FROM ConsentForms WHERE Id = '{consentId}'")).Single()["PatientId"];
        var created = await OkAsync(app.Client, HttpMethod.Post, "/api/v1/outpatient-assessments", nurse, new { patientId });
        var id = created.GetProperty("id").GetString()!;
        await SignAssessmentAsync(app, nurse, id);
        await ExecuteInAppAsync(app.Factory, $"UPDATE OutpatientAssessments SET EncounterNo = N'{encounterNo}' WHERE Id = '{id}'");
        return id;
    }

    private protected static Task SignAssessmentAsync(App app, string nurse, string id) =>
        OkAsync(app.Client, HttpMethod.Post, $"/api/v1/outpatient-assessments/{id}/complete", nurse,
            new { data = OutpatientAssessmentsApiTests.Complete(), image = Convert.ToBase64String(TestPng.Signature()), saveSignature = false });

    /// <summary>Giờ thật, cộng thêm khi cần đợi lâu. Đăng nhập và ký trên phiên ký trước rồi mới tua: token chỉ dùng được theo giờ thật.</summary>
    private protected sealed class MovableClock : IClock
    {
        private TimeSpan _ahead;

        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow + _ahead;

        public void Forward(TimeSpan by) => _ahead += by;
    }

    /// <summary>Dịch vụ xác thực và lưu tệp của HIS giả lập theo tài liệu kết nối (địa chỉ .invalid, tài khoản giả).</summary>
    private protected sealed class FakeHisServices : HttpMessageHandler
    {
        public const string LoginUrl = "https://his.invalid/xac-thuc/";
        public const string UploadUrl = "https://files.invalid/luu-tep";

        public bool UploadsDown { get; set; }

        public List<(string FileName, byte[] Content)> Uploads { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            switch (request.RequestUri!.ToString())
            {
                case LoginUrl:
                    var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
                    return Text((body["username"]!.GetValue<string>(), body["password"]!.GetValue<string>()) switch
                    {
                        (HisUser, HisPassword) => """{"success":true,"code":"00","data":{"employeeid":"701","employeename":"Nhân viên mẫu (giả lập)"}}""",
                        (OtherHisUser, HisPassword) => """{"success":true,"code":"00","data":{"employeeid":"702","employeename":"Điều dưỡng mẫu (giả lập)"}}""",
                        _ => """{"success":false,"code":"01","message":"Sai tài khoản hoặc mật khẩu"}""",
                    });
                case UploadUrl when UploadsDown:
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                case UploadUrl:
                    var part = Assert.Single((MultipartFormDataContent)request.Content!);
                    Assert.Equal("file", part.Headers.ContentDisposition!.Name);
                    var content = await part.ReadAsByteArrayAsync(cancellationToken);
                    lock (Uploads)
                    {
                        Uploads.Add((part.Headers.ContentDisposition.FileName!, content));
                        return Text($"\"https://files.invalid/d/{Uploads.Count}\"");
                    }

                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Text(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
