using System.Net;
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
/// Gửi PDF phiếu đã ký lên EMR của HIS (quyết định 111) với SQL Server thật: CSDL HIS giả lập (tên bảng, cột tự đặt), tài khoản SQL chỉ có
/// quyền SELECT bảng tra cứu và SELECT, INSERT bảng đính kèm như tài liệu triển khai; dịch vụ xác thực và lưu tệp của HIS giả lập. Dữ liệu
/// giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EmrSubmissionApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string HisUser = "nv_demo";
    private const string HisPassword = "mat-khau-his-gia-lap";
    private const string EncounterNo = "TN-EMR-1";

    private readonly string _id = Guid.NewGuid().ToString("N")[..10];
    private readonly string _password = "Kt!" + Guid.NewGuid().ToString("N") + "aA1";
    private readonly FakeHisServices _his = new();
    private readonly List<IAsyncDisposable> _started = [];

    private string His => "HisGia_" + _id;

    private string Writer => "emr_ghi_" + _id;

    private string PatientCode => "BN-EMR-" + _id;

    private string InsertCommand =>
        "INSERT INTO dbo.HisAttachments (SyncRef, TypeCode, TypeName, PatientRef, EncounterRef, RecordRef, PatientCode, OriginalName, FileTitle, "
        + "FileType, FilePath, UploadName, Description, CreatedBy, UpdatedBy, ParentKey, Kind, TypeId, FolderId, CreatedAt) VALUES (@AttachmentId, "
        + "@DocumentTypeCode, @DocumentTypeName, @PatientId, @EncounterId, '0', @PatientCode, @FileName, @FileTitle, @FileType, @FilePath, "
        + "@FileName, N'Tệp đính kèm bên ngoài (giả lập)', @EmployeeId, @EmployeeId, @ParentKey, 'TEP_NGOAI', @DocumentTypeId, @FolderId, SYSDATETIME())";

    public async Task InitializeAsync()
    {
        await ExecAsync("master", $"CREATE DATABASE [{His}]");
        await ExecAsync("master", $"CREATE LOGIN [{Writer}] WITH PASSWORD = '{_password}', CHECK_POLICY = OFF");
        await ExecAsync(His, $"""
            CREATE TABLE dbo.HisPatients (ID int PRIMARY KEY, Code nvarchar(50));
            CREATE TABLE dbo.HisEncounters (ID int PRIMARY KEY, No nvarchar(30), PatientRef int);
            CREATE TABLE dbo.HisAttachments (RowId int IDENTITY PRIMARY KEY, SyncRef varchar(36), TypeCode nvarchar(50), TypeName nvarchar(200),
                PatientRef int, EncounterRef int, RecordRef int, PatientCode nvarchar(50), OriginalName nvarchar(200), FileTitle nvarchar(200),
                FileType nvarchar(10), FilePath nvarchar(1000), UploadName nvarchar(200), Description nvarchar(200), CreatedBy nvarchar(50),
                UpdatedBy nvarchar(50), ParentKey nvarchar(200), Kind varchar(20), TypeId int, FolderId int, CreatedAt datetime2);
            CREATE TABLE dbo.HisOther (SyncRef varchar(36));
            INSERT dbo.HisPatients VALUES (101, N'{PatientCode}');
            INSERT dbo.HisEncounters VALUES (201, N'{EncounterNo}', 101);
            CREATE USER [{Writer}] FOR LOGIN [{Writer}];
            GRANT SELECT ON dbo.HisPatients TO [{Writer}]; GRANT SELECT ON dbo.HisEncounters TO [{Writer}];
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

    /// <summary>Khởi động phần mềm phiếu đã cấu hình gửi EMR, đăng nhập tiếp đón demo.</summary>
    private async Task<(DatabaseApiFactory Factory, HttpClient Client, string Receptionist)> StartAsync(string? attachedQuery = null)
    {
        var factory = CreateFactory(attachedQuery);
        _started.Add(factory);
        var client = factory.CreateHttpsClient();
        var receptionist = (await client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;
        return (factory, client, receptionist);
    }

    private DatabaseApiFactory CreateFactory(string? attachedQuery) => new(
        sql,
        new Dictionary<string, string?>
        {
            ["EmrSend:ConnectionString"] = new SqlConnectionStringBuilder(sql.CreateConnectionString(His)) { UserID = Writer, Password = _password }.ConnectionString,
            ["EmrSend:RecordQuery"] =
                "SELECT p.ID AS PatientId, e.ID AS EncounterId FROM dbo.HisEncounters e JOIN dbo.HisPatients p ON p.ID = e.PatientRef "
                + "WHERE e.No = @EncounterNo AND p.Code = @PatientCode",
            ["EmrSend:AttachedQuery"] = attachedQuery ?? "SELECT TOP 1 RowId FROM dbo.HisAttachments WHERE SyncRef = @AttachmentId",
            ["EmrSend:InsertCommand"] = InsertCommand,
            ["EmrSend:LoginUrl"] = FakeHisServices.LoginUrl,
            ["EmrSend:UploadUrl"] = FakeHisServices.UploadUrl,
            ["RateLimiting:EmrSendPermitLimit"] = "1000",
        },
        services => services.Replace(ServiceDescriptor.Singleton(new EmrSendHttp(_his))));

    private async Task ExecAsync(string database, string text)
    {
        await using var connection = new SqlConnection(sql.CreateConnectionString(database));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<Dictionary<string, object?>>> RowsAsync(string connectionString, string query)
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
    /// Tiếp đón lập, cho ký và xác nhận phiếu BM02 cho người bệnh demo; gắn lượt tiếp nhận, mã y tế của người bệnh và nơi lưu EMR của mẫu
    /// (các bước đã có test riêng) thẳng trong CSDL. Trả về mã phiếu.
    /// </summary>
    private async Task<string> CompletedFormAsync(DatabaseApiFactory factory, HttpClient client, string receptionist)
    {
        var (_, patients) = await client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", receptionist);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString()!;
        var (_, available) = await client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var templateId = available.EnumerateArray()
            .Single(t => t.GetProperty("templateCode").GetString() == "QT-KNGT-BM02").GetProperty("templateId").GetString()!;
        var (createdStatus, created) = await client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId });
        Assert.True(createdStatus == HttpStatusCode.Created, created.ToString());
        var formId = created.GetProperty("id").GetString()!;
        var form = $"/api/v1/consent-forms/{formId}";
        await client.SendJsonAsync(HttpMethod.Put, form, receptionist, new { data = new { careScheme = "nonInsurance" }, signerKind = "Patient" });
        Assert.Equal(HttpStatusCode.OK, (await client.SendJsonAsync(HttpMethod.Post, $"{form}/submit", receptionist)).Status);
        var (_, session) = await client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", receptionist);
        var image = Convert.ToBase64String(TestPng.Signature());
        var (signedStatus, signed) = await client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!, new { image, statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.True(signedStatus == HttpStatusCode.OK, signed.ToString());
        var (completedStatus, completed) = await client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", receptionist, new { image });
        Assert.True(completedStatus == HttpStatusCode.OK, completed.ToString());

        await using var connection = new SqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            """
            UPDATE ConsentForms SET EncounterNo = @encounterNo WHERE Id = @formId;
            UPDATE Patients SET PatientCode = @patientCode WHERE Id = @patientId;
            IF NOT EXISTS (SELECT 1 FROM TemplateEmrMappings WHERE TemplateId = @templateId)
                INSERT TemplateEmrMappings (Id, TemplateId, DocumentTypeId, DocumentTypeCode, DocumentTypeName, FolderId, FolderName, FolderGroupName, UpdatedAtUtc)
                VALUES (NEWID(), @templateId, N'14', N'PGL', N'Phiếu mẫu (giả lập)', N'43', N'Hồ sơ ngoại trú (giả lập)', N'G1', SYSDATETIMEOFFSET());
            """,
            connection);
        command.Parameters.AddWithValue("@encounterNo", EncounterNo);
        command.Parameters.AddWithValue("@formId", Guid.Parse(formId));
        command.Parameters.AddWithValue("@patientCode", PatientCode);
        command.Parameters.AddWithValue("@patientId", Guid.Parse(patientId));
        command.Parameters.AddWithValue("@templateId", Guid.Parse(templateId));
        await command.ExecuteNonQueryAsync();
        return formId;
    }

    private static string Window()
    {
        var now = DateTime.UtcNow;
        return $"from={now.AddHours(-1):yyyy-MM-ddTHH:mm:ssZ}&to={now.AddHours(1):yyyy-MM-ddTHH:mm:ssZ}";
    }

    [Fact]
    public async Task Send_WritesTheAttachmentIntoHis_WithAnInsertOnlyAccount_Once()
    {
        var (factory, client, receptionist) = await StartAsync();
        var formId = await CompletedFormAsync(factory, client, receptionist);

        var (listStatus, list) = await client.SendJsonAsync(HttpMethod.Get, $"/api/v1/emr/submissions?{Window()}", receptionist);
        Assert.True(listStatus == HttpStatusCode.OK, list.ToString());
        Assert.True(list.GetProperty("enabled").GetBoolean());
        var (_, features) = await client.SendJsonAsync(HttpMethod.Get, "/api/v1/features", receptionist);
        Assert.True(features.GetProperty("emrSend").GetBoolean());
        var listed = list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("formId").GetString() == formId);
        Assert.Equal(("Ready", EncounterNo, "Hồ sơ ngoại trú (giả lập)"), (listed.GetProperty("readiness").GetString(),
            listed.GetProperty("encounterNo").GetString(), listed.GetProperty("folderName").GetString()));

        var (wrongStatus, wrong) = await client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/submissions", receptionist, new { formIds = new[] { formId }, hisUsername = HisUser, hisPassword = "sai" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongStatus);
        Assert.True(wrong.GetProperty("errors").TryGetProperty("hisPassword", out _), wrong.ToString());

        var (sentStatus, sent) = await client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/submissions", receptionist, new { formIds = new[] { formId }, hisUsername = HisUser, hisPassword = HisPassword });
        Assert.True(sentStatus == HttpStatusCode.OK, sent.ToString());
        Assert.Equal("Nhân viên mẫu (giả lập)", sent.GetProperty("hisEmployeeName").GetString());
        Assert.Equal("Sent", sent.GetProperty("items")[0].GetProperty("outcome").GetString());

        var submission = (await RowsAsync(factory.ConnectionString, "SELECT * FROM EmrSubmissions")).Single();
        var form = (await RowsAsync(factory.ConnectionString, $"SELECT FormNo, SignedPdfSha256 FROM ConsentForms WHERE Id = '{formId}'")).Single();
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
        Assert.Equal((1, "701", false), (submission["Status"], submission["HisEmployeeId"], submission["DigitallySigned"]));
        Assert.Single(await RowsAsync(factory.ConnectionString, $"SELECT 1 FROM AuditLogs WHERE Action = 'ConsentForms.SentToEmr' AND EntityId = '{formId}'"));

        var (_, again) = await client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/submissions", receptionist, new { formIds = new[] { formId }, hisUsername = HisUser, hisPassword = HisPassword });
        var (_, after) = await client.SendJsonAsync(HttpMethod.Get, $"/api/v1/emr/submissions?{Window()}", receptionist);

        Assert.Equal("AlreadySent", again.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.Single(await HisAttachmentsAsync());
        var item = after.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("formId").GetString() == formId);
        Assert.Equal("Sent", item.GetProperty("status").GetString());
        Assert.False(string.IsNullOrEmpty(item.GetProperty("sentByName").GetString()));
    }

    [Fact]
    public async Task Resend_WhenHisAlreadyHasTheAttachment_MarksItSent_WithoutAttachingTwice()
    {
        var (factory, client, receptionist) = await StartAsync();
        var formId = await CompletedFormAsync(factory, client, receptionist);
        _his.UploadsDown = true;
        var (_, down) = await client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/submissions", receptionist, new { formIds = new[] { formId }, hisUsername = HisUser, hisPassword = HisPassword });
        Assert.Equal("Failed", down.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.False(string.IsNullOrEmpty(down.GetProperty("stoppedReason").GetString()));
        // Lần gửi trước (bị gián đoạn) đã ghi vào HIS mà phần mềm chưa kịp ghi nhận.
        var attachmentId = (string)(await RowsAsync(factory.ConnectionString, "SELECT AttachmentId FROM EmrSubmissions")).Single()["AttachmentId"]!;
        await ExecAsync(His, $"INSERT dbo.HisAttachments (SyncRef, FilePath) VALUES ('{attachmentId}', N'https://files.invalid/d/cu')");
        _his.UploadsDown = false;

        var (_, resent) = await client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/submissions", receptionist, new { formIds = new[] { formId }, hisUsername = HisUser, hisPassword = HisPassword });

        var item = resent.GetProperty("items")[0];
        Assert.Equal(("Sent", "Đã có trên EMR từ lần gửi trước."), (item.GetProperty("outcome").GetString(), item.GetProperty("message").GetString()));
        Assert.Single(await HisAttachmentsAsync());
        Assert.Empty(_his.Uploads);
    }

    [Fact]
    public async Task Send_WhenTheCheckQueryCannotSeeTheNewRow_RollsTheInsertBack()
    {
        var (factory, client, receptionist) = await StartAsync(attachedQuery: "SELECT SyncRef FROM dbo.HisOther WHERE SyncRef = @AttachmentId");
        var formId = await CompletedFormAsync(factory, client, receptionist);

        var (_, result) = await client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/emr/submissions", receptionist, new { formIds = new[] { formId }, hisUsername = HisUser, hisPassword = HisPassword });

        Assert.Equal("Failed", result.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.Contains("câu kiểm tra không thấy bản vừa ghi", result.GetProperty("stoppedReason").GetString(), StringComparison.Ordinal);
        Assert.Empty(await HisAttachmentsAsync());
        Assert.Equal(2, (await RowsAsync(factory.ConnectionString, "SELECT Status FROM EmrSubmissions")).Single()["Status"]);
    }

    [Fact]
    public void Startup_WithAPartialEmrConfiguration_Fails()
    {
        using var factory = new DatabaseApiFactory(sql, new Dictionary<string, string?> { ["EmrSend:LoginUrl"] = FakeHisServices.LoginUrl });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.IsType<OptionsValidationException>(exception.GetBaseException());
        Assert.Contains("EmrSend__ConnectionString", exception.GetBaseException().Message, StringComparison.Ordinal);
    }

    /// <summary>Dịch vụ xác thực và lưu tệp của HIS giả lập theo tài liệu kết nối (địa chỉ .invalid, tài khoản giả).</summary>
    private sealed class FakeHisServices : HttpMessageHandler
    {
        public const string LoginUrl = "https://his.invalid/api/auth/verify/";
        public const string UploadUrl = "https://files.invalid/api/File/AddFile";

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
