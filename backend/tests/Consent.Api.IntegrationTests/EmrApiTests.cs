using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Infrastructure.Emr;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Đẩy PDF phiếu đã ký lên HIS (quyết định 196) với SQL Server thật: CSDL HIS giả lập (tên bảng, cột tự đặt), tài khoản SQL chỉ có quyền
/// SELECT bảng tra cứu và SELECT, INSERT bảng đính kèm như tài liệu triển khai; dịch vụ xác thực và lưu tệp của HIS giả lập. Dữ liệu giả
/// lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EmrApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string HisUser = "nv_demo";
    private const string HisPassword = "mat-khau-his-gia-lap";
    private const string EncounterNo = "TN-EMR-1";
    private const string ConsentTemplate = "QT-KNGT-BM02";
    private const string AssessmentTemplate = "QT-KNGT-BM10";

    private readonly string _id = Guid.NewGuid().ToString("N")[..10];
    private readonly string _password = "Kt!" + Guid.NewGuid().ToString("N") + "aA1";
    private readonly FakeHisServices _his = new();
    private readonly List<IAsyncDisposable> _started = [];

    private string His => "HisGia_" + _id;

    private string Writer => "emr_ghi_" + _id;

    private string PatientCode => "BN-EMR-" + _id;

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

    private Dictionary<string, string?> Settings(string? attachedQuery = null) => new()
    {
        ["App:EnvironmentLabel"] = "KIỂM THỬ (giả lập)",
        ["EmrSend:Target"] = "Test",
        ["EmrSend:ConnectionString"] = new SqlConnectionStringBuilder(sql.CreateConnectionString(His)) { UserID = Writer, Password = _password }.ConnectionString,
        ["EmrSend:DocumentTypeQuery"] = "SELECT ID AS Id, Code, Name FROM dbo.HisDocumentTypes ORDER BY ID",
        ["EmrSend:FolderQuery"] = "SELECT ID AS Id, Name, GroupName FROM dbo.HisFolders WHERE IsOutpatient = 1 ORDER BY Ord",
        ["EmrSend:RecordQuery"] =
            "SELECT p.ID AS PatientId, e.ID AS EncounterId, (SELECT COUNT(*) FROM dbo.HisAttachments a WHERE a.EncounterRef = e.ID AND a.TypeId = @DocumentTypeId) "
            + "AS ExistingDocuments FROM dbo.HisEncounters e JOIN dbo.HisPatients p ON p.ID = e.PatientRef WHERE e.No = @EncounterNo AND p.Code = @PatientCode",
        ["EmrSend:AttachedQuery"] = attachedQuery ?? "SELECT TOP 1 RowId FROM dbo.HisAttachments WHERE SyncRef = @AttachmentId",
        ["EmrSend:InsertCommand"] =
            "INSERT INTO dbo.HisAttachments (SyncRef, TypeCode, TypeName, PatientRef, EncounterRef, RecordRef, PatientCode, OriginalName, FileTitle, "
            + "FileType, FilePath, UploadName, Description, CreatedBy, UpdatedBy, ParentKey, Kind, TypeId, FolderId, CreatedAt) VALUES (@AttachmentId, "
            + "@DocumentTypeCode, @DocumentTypeName, @PatientId, @EncounterId, '0', @PatientCode, @FileName, @FileTitle, @FileType, @FilePath, "
            + "@FileName, N'Tệp đính kèm bên ngoài (giả lập)', @EmployeeId, @EmployeeId, @ParentKey, 'TEP_NGOAI', @DocumentTypeId, @FolderId, SYSDATETIME())",
        ["EmrSend:LoginUrl"] = FakeHisServices.LoginUrl,
        ["EmrSend:UploadUrl"] = FakeHisServices.UploadUrl,
    };

    /// <summary>Ba câu của bệnh án nội trú (quyết định 205); câu ghi là câu ngoại trú, ID bệnh án nội trú thay cho số 0 viết sẵn.</summary>
    private Dictionary<string, string?> InpatientSettings() => new()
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
    private async Task<App> StartAsync(
        string? attachedQuery = null, string? folderQuery = null, string? documentTypeQuery = null, Dictionary<string, string?>? more = null)
    {
        var settings = Settings(attachedQuery);
        foreach (var (key, value) in more ?? [])
        {
            settings[key] = value;
        }

        settings["EmrSend:FolderQuery"] = folderQuery ?? settings["EmrSend:FolderQuery"];
        settings["EmrSend:DocumentTypeQuery"] = documentTypeQuery ?? settings["EmrSend:DocumentTypeQuery"];
        var factory = new DatabaseApiFactory(sql, settings, services => services.Replace(ServiceDescriptor.Singleton(new EmrSendHttp(_his))));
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

    private sealed record App(DatabaseApiFactory Factory, HttpClient Client, string Admin, string Receptionist);

    private static async Task<JsonElement> OkAsync(HttpClient client, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await client.SendJsonAsync(method, path, token, body);
        Assert.True((int)status is >= 200 and < 300, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private static Task<JsonElement> LinkAsync(App app, string token) =>
        OkAsync(app.Client, HttpMethod.Post, "/api/v1/emr/account-link", token, new { username = HisUser, password = HisPassword });

    private static Task<JsonElement> SendAsync(App app, string token, string kind, string formId, bool allowExisting = false) =>
        OkAsync(app.Client, HttpMethod.Post, "/api/v1/emr/forms/send", token, new { forms = new[] { new { kind, formId } }, allowExisting });

    private static async Task<JsonElement> ItemAsync(App app, string token, string formId) =>
        (await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/forms", token)).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("formId").GetString() == formId);

    private static Task ExecuteInAppAsync(DatabaseApiFactory factory, string text) => ExecuteOnAsync(factory.ConnectionString, text);

    private Task ExecAsync(string database, string text) => ExecuteOnAsync(sql.CreateConnectionString(database), text);

    private static async Task ExecuteOnAsync(string connectionString, string text)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<Dictionary<string, object?>>> RowsAsync(string connectionString, string query)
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

    private Task<List<Dictionary<string, object?>>> HisAttachmentsAsync() =>
        RowsAsync(sql.CreateConnectionString(His), "SELECT * FROM dbo.HisAttachments");

    /// <summary>
    /// Tiếp đón lập, cho ký và xác nhận phiếu BM02 cho người bệnh demo; gắn lượt tiếp nhận, mã y tế của người bệnh (các bước đã có test
    /// riêng) thẳng trong CSDL. Trả về mã phiếu.
    /// </summary>
    private async Task<string> CompletedConsentAsync(App app)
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

    [Fact]
    public async Task Send_WritesTheAttachmentIntoHis_WithAnInsertOnlyAccount_Once()
    {
        var app = await StartAsync();
        var formId = await CompletedConsentAsync(app);
        Assert.True((await OkAsync(app.Client, HttpMethod.Get, "/api/v1/features", app.Receptionist)).GetProperty("emrFiling").GetBoolean());
        var list = await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/forms", app.Receptionist);
        Assert.Equal(("Test", true, false), (list.GetProperty("target").GetString(), list.GetProperty("enabled").GetBoolean(),
            list.GetProperty("account").GetProperty("linked").GetBoolean()));
        var listed = await ItemAsync(app, app.Receptionist, formId);
        Assert.Equal(("Ready", EncounterNo, "Hồ sơ ngoại trú (giả lập)"), (listed.GetProperty("state").GetString(),
            listed.GetProperty("encounterNo").GetString(), listed.GetProperty("folderName").GetString()));

        // Chưa liên kết thì chưa gửi được; HIS báo sai mật khẩu thì không liên kết.
        var (notLinked, problem) = await app.Client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/forms/send", app.Receptionist, new { forms = new[] { new { kind = "ConsentForm", formId } } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.account_not_linked"), (notLinked, problem.GetProperty("code").GetString()));
        var (wrongStatus, wrong) = await app.Client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/account-link", app.Receptionist, new { username = HisUser, password = "sai" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongStatus);
        Assert.True(wrong.GetProperty("errors").TryGetProperty("password", out _), wrong.ToString());
        Assert.Equal("Nhân viên mẫu (giả lập)", (await LinkAsync(app, app.Receptionist)).GetProperty("employeeName").GetString());

        var sent = await SendAsync(app, app.Receptionist, "ConsentForm", formId);
        Assert.Equal("Sent", sent.GetProperty("items")[0].GetProperty("outcome").GetString());

        var submission = (await RowsAsync(app.Factory.ConnectionString, "SELECT * FROM EmrSubmissions")).Single();
        var form = (await RowsAsync(app.Factory.ConnectionString, $"SELECT FormNo, SignedPdfSha256 FROM ConsentForms WHERE Id = '{formId}'")).Single();
        var fileName = $"{EncounterNo}-{PatientCode}-{form["FormNo"]}.pdf";
        var row = Assert.Single(await HisAttachmentsAsync());
        Assert.Equal(
            (submission["AttachmentId"], "PGL", 101, 201, 0, PatientCode, fileName, fileName[..^4], ".pdf", "https://files.invalid/d/1", fileName, "701", "701"),
            (row["SyncRef"], row["TypeCode"], row["PatientRef"], row["EncounterRef"], row["RecordRef"], row["PatientCode"], row["OriginalName"],
                row["FileTitle"], row["FileType"], row["FilePath"], row["UploadName"], row["CreatedBy"], row["UpdatedBy"]));
        Assert.Equal(($"{EncounterNo}43G1PGL", 14, 43, "TEP_NGOAI"), (row["ParentKey"], row["TypeId"], row["FolderId"], row["Kind"]));
        var upload = Assert.Single(_his.Uploads);
        Assert.Equal(fileName, upload.FileName);
        Assert.Equal(form["SignedPdfSha256"], Convert.ToHexStringLower(SHA256.HashData(upload.Content)));
        Assert.Equal(("Test", "Sent", "701", false), (submission["Target"], submission["Status"], submission["HisEmployeeId"], submission["FolderInpatient"]));
        Assert.Single(await RowsAsync(app.Factory.ConnectionString, $"SELECT 1 FROM AuditLogs WHERE Action = 'Emr.FormSent' AND EntityId = '{formId}'"));

        // Bấm lại không đính kèm lần hai; mở lại đúng bản đã gửi.
        var again = await SendAsync(app, app.Receptionist, "ConsentForm", formId);
        Assert.Equal("AlreadySent", again.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.Single(await HisAttachmentsAsync());
        var item = await ItemAsync(app, app.Receptionist, formId);
        Assert.Equal(("Sent", (string)submission["AttachmentId"]!), (item.GetProperty("state").GetString(), item.GetProperty("attachmentId").GetString()));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/emr/submissions/{item.GetProperty("submissionId").GetString()}/pdf");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", app.Receptionist);
        using var pdf = await app.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal(upload.Content, await pdf.Content.ReadAsByteArrayAsync());

        // Tên đăng nhập, mật khẩu HIS không nằm trong CSDL, kể cả nhật ký.
        Assert.Empty(await RowsAsync(app.Factory.ConnectionString,
            $"SELECT 1 FROM AuditLogs WHERE Details LIKE '%{HisUser}%' OR Details LIKE '%{HisPassword}%'"));
        var link = (await RowsAsync(app.Factory.ConnectionString,
            "SELECT l.* FROM HisAccountLinks l JOIN Users u ON u.Id = l.UserId WHERE u.UserName = 'tiepdon.demo'")).Single();
        Assert.Equal(("Test", "701", "Nhân viên mẫu (giả lập)"), (link["Target"], link["EmployeeId"], link["EmployeeName"]));
        Assert.DoesNotContain(link.Values, v => v is string text && (text.Contains(HisUser, StringComparison.Ordinal) || text.Contains(HisPassword, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Assessment_IsSentWithTheVeryPdfKept_AndASecondFileOfThatKindNeedsConfirmation()
    {
        var app = await StartAsync();
        var consentId = await CompletedConsentAsync(app);
        var nurse = (await app.Client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var patientId = (await RowsAsync(app.Factory.ConnectionString, $"SELECT PatientId FROM ConsentForms WHERE Id = '{consentId}'")).Single()["PatientId"];
        var created = await OkAsync(app.Client, HttpMethod.Post, "/api/v1/outpatient-assessments", nurse, new { patientId });
        var id = created.GetProperty("id").GetString()!;
        await OkAsync(app.Client, HttpMethod.Post, $"/api/v1/outpatient-assessments/{id}/complete", nurse,
            new { data = OutpatientAssessmentsApiTests.Complete(), image = Convert.ToBase64String(TestPng.Signature()), saveSignature = false });
        await ExecuteInAppAsync(app.Factory, $"UPDATE OutpatientAssessments SET EncounterNo = N'{EncounterNo}' WHERE Id = '{id}'");
        await LinkAsync(app, nurse);
        await ExecAsync(His, "INSERT dbo.HisAttachments (SyncRef, EncounterRef, TypeId) VALUES ('cu', 201, 15)");

        var asked = await SendAsync(app, nurse, "Assessment", id);
        var confirmed = await SendAsync(app, nurse, "Assessment", id, allowExisting: true);

        Assert.Equal("NeedsConfirmation", asked.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.Equal("Sent", confirmed.GetProperty("items")[0].GetProperty("outcome").GetString());
        var row = Assert.Single(await HisAttachmentsAsync(), r => (string)r["SyncRef"]! != "cu");
        Assert.Equal((15, 44, $"{EncounterNo}44PND"), (row["TypeId"], row["FolderId"], row["ParentKey"]));
        var submission = (await RowsAsync(app.Factory.ConnectionString, "SELECT * FROM EmrSubmissions")).Single();
        var content = Assert.Single(_his.Uploads).Content;
        Assert.Equal("%PDF", Encoding.ASCII.GetString(content, 0, 4));
        Assert.Equal(submission["PdfSha256"], Convert.ToHexStringLower(SHA256.HashData(content)));
        Assert.True(File.Exists(Path.Combine(app.Factory.DocumentsPath, ((string)submission["PdfKey"]!).Replace('/', Path.DirectorySeparatorChar))));
        // Tiếp đón không có quyền xem phiếu nhận định thì không thấy phiếu này.
        var forms = await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/forms", app.Receptionist);
        Assert.DoesNotContain(forms.GetProperty("items").EnumerateArray(), i => i.GetProperty("formId").GetString() == id);
    }

    /// <summary>
    /// Nơi lưu ở cây nội trú (quyết định 205): chưa có bệnh án của lượt đó thì chưa gửi gì, kể cả khi người bệnh có bệnh án của lượt khác; có
    /// rồi thì ghi đúng ID bệnh án, tên tệp và khóa cha theo số bệnh án. Phiếu ngoại trú cùng lượt vẫn ghi như cũ.
    /// </summary>
    [Fact]
    public async Task InpatientPlace_WritesTheInpatientRecordOfThatVisit_OnceItExists()
    {
        var app = await StartAsync(more: InpatientSettings());
        var catalog = await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/catalog", app.Admin);
        Assert.Equal(JsonValueKind.Null, catalog.GetProperty("inpatientProblem").ValueKind);
        Assert.Equal([("44", false), ("43", false), ("45", true)],
            catalog.GetProperty("folders").EnumerateArray().Select(f => (f.GetProperty("id").GetString(), f.GetProperty("inpatient").GetBoolean())));
        // Giấy cam kết nhập viện không nhận vị trí ngoại trú.
        var (refused, problem) = await app.Client.SendJsonAsync(HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = "40-BV2", documentTypeId = "14", folderId = "43" });
        Assert.Equal(HttpStatusCode.BadRequest, refused);
        Assert.Equal("Mẫu phiếu này phải nằm ở cây nội trú. Chọn một vị trí nội trú.", problem.GetProperty("errors").GetProperty("folderId")[0].GetString());
        var admission = await OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = "40-BV2", documentTypeId = "14", folderId = "45" });
        Assert.True(admission.GetProperty("inpatient").GetBoolean() && admission.GetProperty("place").GetProperty("folderInpatient").GetBoolean());

        var formId = await CompletedConsentAsync(app);
        var outpatientId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);
        await SendAsync(app, app.Receptionist, "ConsentForm", outpatientId);
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "14", folderId = "45" });

        var early = (await SendAsync(app, app.Receptionist, "ConsentForm", formId)).GetProperty("items")[0];
        Assert.Equal("NotReady", early.GetProperty("outcome").GetString());
        Assert.StartsWith($"HIS chưa có bệnh án nội trú của lượt tiếp nhận {EncounterNo}.", early.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Single(_his.Uploads);
        Assert.Single(await RowsAsync(app.Factory.ConnectionString, "SELECT 1 AS X FROM EmrSubmissions"));
        var waiting = await ItemAsync(app, app.Receptionist, formId);
        Assert.Equal(("Ready", true), (waiting.GetProperty("state").GetString(), waiting.GetProperty("folderInpatient").GetBoolean()));

        await ExecAsync(His, "INSERT dbo.HisAdmissions VALUES (301, N'26.000901', 201)");
        var sent = (await SendAsync(app, app.Receptionist, "ConsentForm", formId)).GetProperty("items")[0];
        Assert.Equal(("Sent", "Đã đẩy lên HIS, bệnh án nội trú số 26.000901."), (sent.GetProperty("outcome").GetString(), sent.GetProperty("message").GetString()));

        var formNo = (await RowsAsync(app.Factory.ConnectionString, $"SELECT FormNo FROM ConsentForms WHERE Id = '{formId}'")).Single()["FormNo"];
        var rows = await HisAttachmentsAsync();
        Assert.Equal(
            [(0, 201, 43, $"{EncounterNo}43G1PGL"), (301, 201, 45, "26.00090145NTPGL")],
            rows.Select(r => ((int)r["RecordRef"]!, (int)r["EncounterRef"]!, (int)r["FolderId"]!, (string)r["ParentKey"]!)));
        Assert.Equal($"26.000901-{PatientCode}-{formNo}.pdf", rows[1]["OriginalName"]);
        Assert.Equal((string)rows[1]["OriginalName"]!, _his.Uploads[1].FileName);
    }

    /// <summary>Câu nội trú đặt sai hoặc thiếu quyền chỉ giữ lại phần nội trú: danh mục, nơi lưu và phiếu ngoại trú vẫn chạy.</summary>
    [Fact]
    public async Task InpatientStatementsThatFail_LeaveTheOutpatientFormsAlone()
    {
        var settings = InpatientSettings();
        settings["EmrSend:InpatientFolderQuery"] = "SELECT ID AS Id, No AS Name FROM dbo.HisAdmissions";
        await ExecAsync(His, $"REVOKE SELECT ON dbo.HisAdmissions (ID, No, EncounterRef) FROM [{Writer}]");
        var app = await StartAsync(more: settings);

        var catalog = await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/catalog", app.Admin);
        var formId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);
        var sent = await SendAsync(app, app.Receptionist, "ConsentForm", formId);

        Assert.Equal("tài khoản SQL chưa có quyền trên bảng, mã lỗi 229", catalog.GetProperty("inpatientProblem").GetString());
        Assert.Equal([("44", null), ("43", null)], Folders(catalog));
        Assert.Equal("Sent", sent.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.Equal(0, Assert.Single(await HisAttachmentsAsync())["RecordRef"]);
    }

    /// <summary>Dán nhầm câu tra lượt tiếp nhận ngoại trú: báo thiếu cột, không báo "chưa có bệnh án" để khoa chờ mãi.</summary>
    [Fact]
    public async Task InpatientRecordQuery_WithoutTheRecordColumns_SaysWhichAreMissing()
    {
        var settings = InpatientSettings();
        settings["EmrSend:InpatientRecordQuery"] = Settings()["EmrSend:RecordQuery"];
        var app = await StartAsync(more: settings);
        var formId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "14", folderId = "45" });

        var sent = (await SendAsync(app, app.Receptionist, "ConsentForm", formId)).GetProperty("items")[0];

        Assert.Equal(
            ("Failed", "Không tra được bệnh án nội trú trên HIS (kết quả câu truy vấn thiếu cột InpatientId, InpatientNo)."),
            (sent.GetProperty("outcome").GetString(), sent.GetProperty("message").GetString()));
        Assert.Empty(await HisAttachmentsAsync());
    }

    [Fact]
    public async Task Resend_WhenHisAlreadyHasTheAttachment_MarksItSent_WithoutAttachingTwice()
    {
        var app = await StartAsync();
        var formId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);
        _his.UploadsDown = true;
        var down = await SendAsync(app, app.Receptionist, "ConsentForm", formId);
        Assert.Equal("Failed", down.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.False(string.IsNullOrEmpty(down.GetProperty("stoppedReason").GetString()));
        // Lần gửi trước (bị gián đoạn) đã ghi vào HIS mà phần mềm chưa kịp ghi nhận.
        var attachmentId = (string)(await RowsAsync(app.Factory.ConnectionString, "SELECT AttachmentId FROM EmrSubmissions")).Single()["AttachmentId"]!;
        await ExecAsync(His, $"INSERT dbo.HisAttachments (SyncRef, FilePath) VALUES ('{attachmentId}', N'https://files.invalid/d/cu')");
        _his.UploadsDown = false;
        // Gửi lại mà chưa hỏi được HIS thì dừng, câu báo có lý do SQL Server trả về; không gửi tiếp vì có thể thành hai bản.
        await ExecAsync(His, $"REVOKE SELECT ON dbo.HisAttachments FROM [{Writer}]");
        var notChecked = (await SendAsync(app, app.Receptionist, "ConsentForm", formId)).GetProperty("items")[0];
        Assert.Equal(
            ("Failed", "Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa (tài khoản SQL chưa có quyền trên bảng, mã lỗi 229)."),
            (notChecked.GetProperty("outcome").GetString(), notChecked.GetProperty("message").GetString()));
        await ExecAsync(His, $"GRANT SELECT ON dbo.HisAttachments TO [{Writer}]");

        var resent = await SendAsync(app, app.Receptionist, "ConsentForm", formId);

        var item = resent.GetProperty("items")[0];
        Assert.Equal(("Sent", "Đã có trên HIS từ lần gửi trước."), (item.GetProperty("outcome").GetString(), item.GetProperty("message").GetString()));
        Assert.Single(await HisAttachmentsAsync());
        Assert.Empty(_his.Uploads);
    }

    [Fact]
    public async Task Send_WhenTheCheckQueryCannotSeeTheNewRow_RollsTheInsertBack()
    {
        var app = await StartAsync(attachedQuery: "SELECT SyncRef FROM dbo.HisOther WHERE SyncRef = @AttachmentId");
        var formId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);

        var result = await SendAsync(app, app.Receptionist, "ConsentForm", formId);

        Assert.Equal("Failed", result.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.Contains("câu kiểm tra không thấy bản vừa ghi", result.GetProperty("stoppedReason").GetString(), StringComparison.Ordinal);
        Assert.Empty(await HisAttachmentsAsync());
        Assert.Equal("Failed", (await RowsAsync(app.Factory.ConnectionString, "SELECT Status FROM EmrSubmissions")).Single()["Status"]);
    }

    [Fact]
    public async Task Send_ByTwoRequestsAtOnce_AttachesOnce()
    {
        var app = await StartAsync();
        var formId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync(app, app.Receptionist, "ConsentForm", formId)));

        var outcomes = results.Select(r => r.GetProperty("items")[0].GetProperty("outcome").GetString()).ToList();
        Assert.Single(outcomes, o => o == "Sent");
        Assert.All(outcomes, o => Assert.Contains(o, new[] { "Sent", "AlreadySent", "InProgress" }));
        Assert.Single(await HisAttachmentsAsync());
        Assert.Single(_his.Uploads);
    }

    [Fact]
    public async Task Catalog_Places_Switch_AndPermissions()
    {
        const string folderQuery = "SELECT ID AS Id, Name, GroupName, ParentRef AS ParentId FROM dbo.HisFolders WHERE IsOutpatient = 1 ORDER BY Ord";
        // Câu lấy cây nội trú dán nhầm câu của cây ngoại trú: không có vị trí nội trú giả nào để chọn.
        var app = await StartAsync(
            folderQuery: folderQuery, more: new(InpatientSettings()) { ["EmrSend:InpatientFolderQuery"] = folderQuery });

        var catalog = await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/catalog", app.Admin);
        Assert.Equal(["14", "15"], catalog.GetProperty("documentTypes").EnumerateArray().Select(d => d.GetProperty("id").GetString()));
        Assert.Equal([("44", "43"), ("43", "45")], Folders(catalog));
        Assert.All(catalog.GetProperty("folders").EnumerateArray(), f => Assert.False(f.GetProperty("inpatient").GetBoolean()));
        var places = await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/places", app.Admin);
        Assert.Equal([ConsentTemplate, AssessmentTemplate], places.EnumerateArray()
            .Where(p => p.GetProperty("place").ValueKind == JsonValueKind.Object).Select(p => p.GetProperty("templateCode").GetString()));
        await OkAsync(app.Client, HttpMethod.Delete, $"/api/v1/emr/places/Assessment/{AssessmentTemplate}", app.Admin);
        Assert.Single(await RowsAsync(app.Factory.ConnectionString, "SELECT 1 AS X FROM EmrFilingPlaces"));

        Assert.Equal(HttpStatusCode.Forbidden, (await app.Client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/places", app.Receptionist)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/emr", app.Receptionist)).Status);
        var doctor = (await app.Client.LoginAsync("bacsi.demo", TestSettings.DemoPassword)).AccessToken!;
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/forms", doctor)).Status);
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Delete })
        {
            var body = method == HttpMethod.Post ? new { username = HisUser, password = HisPassword } : null;
            Assert.Equal(HttpStatusCode.Forbidden, (await app.Client.SendJsonAsync(method, "/api/v1/emr/account-link", doctor, body)).Status);
        }

        await LinkAsync(app, app.Receptionist);
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/settings/emr", app.Admin, new { enabled = false });
        var (off, problem) = await app.Client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/forms/send", app.Receptionist, new { forms = new[] { new { kind = "ConsentForm", formId = Guid.NewGuid() } } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.disabled"), (off, problem.GetProperty("code").GetString()));

        // Không dùng phần mềm để dò mật khẩu HIS: quá 5 lần một phút thì chặn.
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await app.Client.SendJsonAsync(
                HttpMethod.Post, "/api/v1/emr/account-link", app.Receptionist, new { username = HisUser, password = "sai" + i })).Status);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
        Assert.False((await OkAsync(app.Client, HttpMethod.Delete, "/api/v1/emr/account-link", app.Receptionist)).GetProperty("linked").GetBoolean());
    }

    /// <summary>
    /// Người quản lý mẫu phiếu không có quyền đẩy lên HIS vẫn xác thực được với HIS để lấy danh mục (quyết định 201); chưa xác thực thì
    /// không đọc được danh mục, không chọn được nơi lưu.
    /// </summary>
    [Fact]
    public async Task TemplateManager_LogsInToHis_ThenReadsTheCatalog()
    {
        var app = await StartAsync();
        await ExecuteInAppAsync(app.Factory, "INSERT INTO RolePermissions (RoleId, PermissionCode) SELECT Id, 'templates.manage' FROM Roles WHERE Code = 'DOCTOR'");
        var manager = (await app.Client.LoginAsync("bacsi.demo", TestSettings.DemoPassword)).AccessToken!;
        var place = new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "15", folderId = "44" };

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Get, "/api/v1/emr/catalog", null), (HttpMethod.Put, "/api/v1/emr/places", place),
                 })
        {
            var (status, problem) = await app.Client.SendJsonAsync(method, path, manager, body);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.account_not_linked"), (status, problem.GetProperty("code").GetString()));
        }

        Assert.False((await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/account-link", manager)).GetProperty("linked").GetBoolean());
        Assert.True((await LinkAsync(app, manager)).GetProperty("linked").GetBoolean());
        Assert.Equal(2, Folders(await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/catalog", manager)).Count);
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", manager, place);
        Assert.Single(await RowsAsync(
            app.Factory.ConnectionString, "SELECT 1 AS X FROM EmrFilingPlaces WHERE DocumentTypeId = '15' AND FolderId = '44' AND FormKind = 'ConsentForm'"));

        // Xác thực để cấu hình không kèm quyền đẩy phiếu lên HIS.
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/forms", manager)).Status);
    }

    private static List<(string? Id, string? ParentId)> Folders(JsonElement catalog) =>
        [.. catalog.GetProperty("folders").EnumerateArray().Select(f => (f.GetProperty("id").GetString(), f.GetProperty("parentId").GetString()))];

    /// <summary>
    /// Chưa đọc được danh mục thì trang Nơi lưu trên HIS nói đúng lý do (quyết định 200): SQL Server báo gì, câu truy vấn thiếu cột nào; không lộ
    /// tên bảng, tên CSDL, tài khoản.
    /// </summary>
    [Fact]
    public async Task Catalog_WhenHisCannotBeRead_SaysWhy()
    {
        var app = await StartAsync(documentTypeQuery: "SELECT * FROM dbo.HisDocumentTypes ORDER BY ID");
        // Câu truy vấn đặt từ trước quyết định 201 không trả thư mục cha: vẫn đọc được.
        Assert.Equal([("44", null), ("43", null)], Folders(await OkAsync(app.Client, HttpMethod.Get, "/api/v1/emr/catalog", app.Admin)));

        await ExecAsync(His, $"REVOKE SELECT ON dbo.HisFolders FROM [{Writer}]");
        await AssertReasonAsync("cây bệnh án: tài khoản SQL chưa có quyền trên bảng, mã lỗi 229");
        await ExecAsync(His, "EXEC sp_rename 'dbo.HisDocumentTypes.Code', 'Ma', 'COLUMN'");
        await AssertReasonAsync("loại tài liệu: kết quả câu truy vấn thiếu cột Code");
        await ExecAsync(His, "EXEC sp_rename 'dbo.HisDocumentTypes', 'HisDocumentTypesOld'");
        await AssertReasonAsync("loại tài liệu: không có bảng này, có thể chọn nhầm CSDL, mã lỗi 208");
        // Kết nối đang giữ sẵn và lỗi đăng nhập được nhớ lại một lúc: bỏ hết để lần sau đăng nhập lại từ đầu.
        await ExecAsync(His, $"DROP USER [{Writer}]");
        SqlConnection.ClearAllPools();
        await AssertReasonAsync("loại tài liệu: không mở được CSDL này, sai tên hoặc tài khoản SQL chưa được vào, mã lỗi 4060");
        await ExecAsync("master", $"ALTER LOGIN [{Writer}] WITH PASSWORD = '{_password}khac'");
        SqlConnection.ClearAllPools();
        await AssertReasonAsync("loại tài liệu: SQL Server không nhận tài khoản hoặc mật khẩu, mã lỗi 18456");

        async Task AssertReasonAsync(string reason)
        {
            var (status, problem) = await app.Client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/catalog", app.Admin);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.unavailable"), (status, problem.GetProperty("code").GetString()));
            Assert.Equal(
                $"Không lấy được danh mục từ HIS ({reason}). Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.",
                problem.GetProperty("title").GetString());
        }
    }

    [Theory]
    [InlineData("EmrSend:FolderQuery", "", "EmrSend__FolderQuery")]
    [InlineData("App:EnvironmentLabel", "", "không khớp môi trường")]
    public void Startup_WithABadConfiguration_Fails(string key, string value, string message)
    {
        var settings = Settings();
        settings[key] = value;
        using var factory = new DatabaseApiFactory(sql, settings);

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.IsType<OptionsValidationException>(exception.GetBaseException());
        Assert.Contains(message, exception.GetBaseException().Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, exception.GetBaseException().Message, StringComparison.Ordinal);
    }

    /// <summary>Dịch vụ xác thực và lưu tệp của HIS giả lập theo tài liệu kết nối (địa chỉ .invalid, tài khoản giả).</summary>
    private sealed class FakeHisServices : HttpMessageHandler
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
                    var ok = body["username"]!.GetValue<string>() == HisUser && body["password"]!.GetValue<string>() == HisPassword;
                    return Text(ok
                        ? """{"success":true,"code":"00","data":{"employeeid":"701","employeename":"Nhân viên mẫu (giả lập)"}}"""
                        : """{"success":false,"code":"01","message":"Sai tài khoản hoặc mật khẩu"}""");
                case UploadUrl when UploadsDown:
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                case UploadUrl:
                    var part = Assert.Single((MultipartFormDataContent)request.Content!);
                    Assert.Equal("file", part.Headers.ContentDisposition!.Name);
                    Uploads.Add((part.Headers.ContentDisposition.FileName!, await part.ReadAsByteArrayAsync(cancellationToken)));
                    return Text($"\"https://files.invalid/d/{Uploads.Count}\"");
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Text(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
