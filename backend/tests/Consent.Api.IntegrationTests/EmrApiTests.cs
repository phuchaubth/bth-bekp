using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Đẩy PDF phiếu đã ký lên HIS (quyết định 196) với SQL Server thật: người dùng bấm gửi, nơi lưu, liên kết tài khoản HIS. Phần mềm tự gửi ở
/// <see cref="EmrAutomaticSendingApiTests"/>. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EmrApiTests(SqlServerFixture sql) : EmrApiTestBase(sql)
{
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
        var id = await CompletedAssessmentAsync(app, nurse, consentId);
        await LinkAsync(app, nurse);
        // Phiếu kia cùng loại tài liệu mà ở vị trí khác (quyết định 207): không lẫn với file có sẵn ở vị trí của phiếu này.
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "15", folderId = "43" });
        await LinkAsync(app, app.Receptionist);
        await SendAsync(app, app.Receptionist, "ConsentForm", consentId);
        await ExecAsync(His, "INSERT dbo.HisAttachments (SyncRef, EncounterRef, TypeId, FolderId) VALUES ('cu', 201, 15, 44)");

        var asked = await SendAsync(app, nurse, "Assessment", id);
        var confirmed = await SendAsync(app, nurse, "Assessment", id, allowExisting: true);

        Assert.Equal("NeedsConfirmation", asked.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.StartsWith(
            "HIS đã có 1 file cùng loại ở vị trí Phiếu khám (giả lập) của lượt tiếp nhận này.",
            asked.GetProperty("items")[0].GetProperty("message").GetString(),
            StringComparison.Ordinal);
        Assert.Equal("Sent", confirmed.GetProperty("items")[0].GetProperty("outcome").GetString());
        var row = Assert.Single(await HisAttachmentsAsync(), r => (int)r["FolderId"]! == 44 && (string)r["SyncRef"]! != "cu");
        Assert.Equal((15, $"{EncounterNo}44PND"), (row["TypeId"], row["ParentKey"]));
        var submission = (await RowsAsync(app.Factory.ConnectionString, "SELECT * FROM EmrSubmissions WHERE FormKind = 'Assessment'")).Single();
        Assert.Equal(("15", "44"), (submission["DocumentTypeId"], submission["FolderId"]));
        Assert.Equal(2, _his.Uploads.Count);
        var content = _his.Uploads[^1].Content;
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

    /// <summary>Câu kiểm tra lọc theo cả số tiếp nhận, hay chỉ theo mã đính kèm như cấu hình đã đặt từ trước, đều tìm ra bản cũ.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("SELECT TOP 1 RowId FROM dbo.HisAttachments WHERE SyncRef = @AttachmentId")]
    public async Task Resend_WhenHisAlreadyHasTheAttachment_MarksItSent_WithoutAttachingTwice(string? attachedQuery)
    {
        var app = await StartAsync(attachedQuery);
        var formId = await CompletedConsentAsync(app);
        await LinkAsync(app, app.Receptionist);
        _his.UploadsDown = true;
        var down = await SendAsync(app, app.Receptionist, "ConsentForm", formId);
        Assert.Equal("Failed", down.GetProperty("items")[0].GetProperty("outcome").GetString());
        Assert.False(string.IsNullOrEmpty(down.GetProperty("stoppedReason").GetString()));
        // Lần gửi trước (bị gián đoạn) đã ghi vào HIS mà phần mềm chưa kịp ghi nhận.
        var attachmentId = (string)(await RowsAsync(app.Factory.ConnectionString, "SELECT AttachmentId FROM EmrSubmissions")).Single()["AttachmentId"]!;
        await ExecAsync(His, $"INSERT dbo.HisAttachments (SyncRef, EncounterRef, FilePath) VALUES ('{attachmentId}', 201, N'https://files.invalid/d/cu')");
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
        // Câu lấy cả nhánh từ thư mục gốc trở xuống (quyết định 207): trang chọn nơi lưu có nhóm hồ sơ.
        const string folderQuery =
            "WITH cay AS (SELECT f.ID, f.Name, f.GroupName, f.ParentRef, f.Ord FROM dbo.HisFolders AS f WHERE f.ID = 43 UNION ALL "
            + "SELECT c.ID, c.Name, c.GroupName, c.ParentRef, c.Ord FROM cay JOIN dbo.HisFolders AS c ON c.ParentRef = cay.ID) "
            + "SELECT ID AS Id, Name, GroupName, ParentRef AS ParentId FROM cay ORDER BY Ord";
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
        // Từ quyết định 206 người ký phiếu cũng liên kết được; người chỉ xem thì không.
        var reporter = (await app.Client.LoginAsync("baocao.demo", TestSettings.DemoPassword)).AccessToken!;
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Delete })
        {
            var body = method == HttpMethod.Post ? new { username = HisUser, password = HisPassword } : null;
            Assert.Equal(HttpStatusCode.Forbidden, (await app.Client.SendJsonAsync(method, "/api/v1/emr/account-link", reporter, body)).Status);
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
        using var factory = new DatabaseApiFactory(Sql, settings);

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.IsType<OptionsValidationException>(exception.GetBaseException());
        Assert.Contains(message, exception.GetBaseException().Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, exception.GetBaseException().Message, StringComparison.Ordinal);
    }
}
