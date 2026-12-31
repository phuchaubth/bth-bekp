using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Domain.Emr;
using Consent.Infrastructure.Emr;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Đẩy PDF lên HIS (quyết định 196): cấu hình, đọc phản hồi xác thực và lưu tệp của HIS theo quy tắc của công cụ ghi file của HIS. Dịch vụ
/// HIS giả lập, địa chỉ .invalid, tài khoản giả.
/// </summary>
public sealed class EmrGatewayTests
{
    private const string LoginUrl = "https://his.invalid/xac-thuc/";
    private const string UploadUrl = "https://files.invalid/luu-tep";

    private static EmrSendOptions Complete(Action<EmrSendOptions>? change = null)
    {
        var options = new EmrSendOptions
        {
            Target = EmrTarget.Test,
            DocumentTypeQuery = "SELECT ID AS Id, Code, Name FROM dbo.HisDocumentTypes",
            FolderQuery = "SELECT ID AS Id, Name, GroupName FROM dbo.HisFolders",
            ConnectionString = "Server=MAY_SQL_HIS;Database=CSDL_BENH_VIEN;User Id=emr_writer;Password=not-a-real-password;Encrypt=True",
            RecordQuery = "SELECT b.ID AS PatientId, t.ID AS EncounterId FROM dbo.HisEncounters t JOIN dbo.HisPatients b ON b.ID = t.PatientRef WHERE t.No = @EncounterNo AND b.Code = @PatientCode",
            AttachedQuery = "SELECT 1 FROM dbo.HisAttachments WHERE SyncRef = @AttachmentId",
            InsertCommand = "INSERT INTO dbo.HisAttachments (SyncRef, EncounterRef, FilePath) VALUES (@AttachmentId, @EncounterId, @FilePath)",
            LoginUrl = LoginUrl,
            UploadUrl = UploadUrl,
        };
        change?.Invoke(options);
        return options;
    }

    private static EmrGateway Create(StubHandler handler, EmrSendOptions? settings = null) =>
        new(new EmrSendHttp(handler), Options.Create(settings ?? Complete()), NullLogger<EmrGateway>.Instance);

    [Fact]
    public void Validator_AcceptsNothing_SimulatedAlone_AndACompleteTestSetup()
    {
        Assert.Empty(Errors("UAT", new EmrSendOptions()));
        Assert.Empty(Errors(null, new EmrSendOptions()));
        // Biến còn sót của bản cũ mà không có Target: chức năng tắt, máy chủ vẫn khởi động.
        Assert.Empty(Errors(null, new EmrSendOptions { LoginUrl = "http://his.invalid/", TimeoutSeconds = 1 }));
        Assert.Empty(Errors("UAT", new EmrSendOptions { Target = EmrTarget.Simulated }));
        Assert.Empty(Errors("UAT", Complete()));
        Assert.Empty(Errors(" ", Complete(o => o.Target = EmrTarget.Production)));
    }

    [Theory]
    [InlineData(EmrTarget.Simulated, null)]
    [InlineData(EmrTarget.Test, " ")]
    [InlineData(EmrTarget.Production, "UAT")]
    public void Validator_KeepsTheTestServerAwayFromTheRealHis(EmrTarget target, string? environmentLabel) =>
        Assert.Contains("không khớp môi trường", Assert.Single(Errors(environmentLabel, Complete(o => o.Target = target))), StringComparison.Ordinal);

    [Fact]
    public void Validator_NamesWhatIsMissing_WithoutPrintingValues()
    {
        var partial = Assert.Single(Errors("UAT", Complete(o => o.FolderQuery = o.UploadUrl = " ")));
        var wrong = Errors("UAT", Complete(o =>
        {
            o.ConnectionString = "Password=not-a-real-password";
            o.DocumentTypeQuery = "DELETE FROM dbo.HisDocumentTypes";
            o.RecordQuery = o.AttachedQuery = o.InsertCommand = "SELECT 1";
            o.LoginUrl = "http://his.invalid/";
            o.TimeoutSeconds = 1;
        }));

        Assert.Contains("EmrSend__FolderQuery, EmrSend__UploadUrl.", partial, StringComparison.Ordinal);
        Assert.Equal(7, wrong.Count);
        Assert.DoesNotContain(wrong, e => e.Contains("not-a-real-password", StringComparison.Ordinal));
    }

    /// <summary>
    /// Bệnh án nội trú dùng ba câu riêng (quyết định 205): chưa đủ hoặc sai câu nào thì nói tên biến đó, máy chủ vẫn khởi động và phiếu ngoại trú
    /// vẫn gửi như cũ.
    /// </summary>
    [Fact]
    public void Inpatient_NeedsAllThreeStatements_ButNeverBlocksTheServer()
    {
        const string all = "chưa đặt hoặc đặt chưa đúng EmrSend__InpatientFolderQuery, EmrSend__InpatientRecordQuery, EmrSend__InpatientInsertCommand";
        const string insertOnly = "chưa đặt hoặc đặt chưa đúng EmrSend__InpatientInsertCommand";
        (Action<EmrSendOptions> Change, string? Problem)[] cases =
        [
            (_ => { }, null),
            (o => o.InpatientFolderQuery = o.InpatientRecordQuery = o.InpatientInsertCommand = null, all),
            (o => o.InpatientFolderQuery = "DELETE FROM dbo.HisFolders", "chưa đặt hoặc đặt chưa đúng EmrSend__InpatientFolderQuery"),
            (o => o.InpatientRecordQuery = "SELECT 1 AS PatientId WHERE @EncounterNo = '1'", "chưa đặt hoặc đặt chưa đúng EmrSend__InpatientRecordQuery"),
            // Chép nguyên câu ghi của ngoại trú: ghi được nhưng không gắn với bệnh án nội trú nào.
            (o => o.InpatientInsertCommand = o.InsertCommand, insertOnly),
            (o => o.InpatientInsertCommand = "UPDATE A SET R = @InpatientId, E = @EncounterId, F = @FilePath WHERE S = @AttachmentId", insertOnly),
        ];

        Assert.All(cases, c =>
        {
            var options = WithInpatient(c.Change);
            Assert.Equal(c.Problem, Create(new StubHandler(HttpStatusCode.OK, string.Empty), options).InpatientProblem);
            Assert.Empty(Errors("UAT", options));
        });
    }

    private static EmrSendOptions WithInpatient(Action<EmrSendOptions> change) => Complete(o =>
    {
        o.InpatientFolderQuery = "SELECT ID AS Id, Name, GroupName FROM dbo.HisFolders WHERE IsOutpatient = 0";
        o.InpatientRecordQuery = "SELECT 1 AS PatientId, 2 AS EncounterId, 3 AS InpatientId, 'BA1' AS InpatientNo WHERE @EncounterNo <> @PatientCode";
        o.InpatientInsertCommand =
            "INSERT INTO dbo.HisAttachments (SyncRef, EncounterRef, RecordRef, FilePath) VALUES (@AttachmentId, @EncounterId, @InpatientId, @FilePath)";
        change(o);
    });

    /// <summary>
    /// Mỗi dòng: ID người bệnh, ID tiếp nhận, ID và số bệnh án nội trú, số file cùng loại. HIS để 0 khi chưa có bệnh án; bệnh án có thể thuộc
    /// lượt khác lượt đã tra (HIS mở lượt mới khi nhập viện), khi đó mọi giá trị lấy từ dòng có bệnh án.
    /// </summary>
    [Theory]
    [InlineData(true, "", EmrRecordStatus.NotFound, null)]
    [InlineData(true, "101 201 301 BA1 0", EmrRecordStatus.Found, "101 201 301 BA1 0")]
    [InlineData(true, "101 201 301 BA1 0|101 201 301 BA1 2", EmrRecordStatus.Found, "101 201 301 BA1 2")]
    [InlineData(true, "101 201 0 0 1", EmrRecordStatus.Found, "101 201 - - 1")]
    [InlineData(true, "101 201 - - 0", EmrRecordStatus.Found, "101 201 - - 0")]
    [InlineData(true, "101 201 301 - 0", EmrRecordStatus.Found, "101 201 - - 0")]
    [InlineData(true, "101 201 0 BA1 0", EmrRecordStatus.Found, "101 201 - - 0")]
    [InlineData(true, "101 201 301 0 0", EmrRecordStatus.Found, "101 201 - - 0")]
    [InlineData(true, "101 201 0 0 0|101 202 301 BA1 0", EmrRecordStatus.Found, "101 202 301 BA1 0")]
    [InlineData(true, "101 201 301 BA1 0|101 201 302 BA2 0", EmrRecordStatus.Ambiguous, null)]
    [InlineData(true, "101 201 301 BA1 0|101 202 301 BA1 0", EmrRecordStatus.Ambiguous, null)]
    // Câu tra viết sai nên trả cả người bệnh khác: không ghi vào bệnh án của người đó, dù chỉ người đó có bệnh án.
    [InlineData(true, "101 201 0 0 0|102 202 301 BA1 0", EmrRecordStatus.Ambiguous, null)]
    // Hồ sơ ngoại trú không xét bệnh án nội trú: có hai bệnh án vẫn là một lượt.
    [InlineData(false, "101 201 301 BA1 0|101 201 302 BA2 3", EmrRecordStatus.Found, "101 201 - - 3")]
    [InlineData(false, "101 201 - - 0|101 202 - - 0", EmrRecordStatus.Ambiguous, null)]
    [InlineData(false, "- 201 - - 0|101 - - - 0", EmrRecordStatus.NotFound, null)]
    public void Record_ReadsOneEncounter_AndItsInpatientRecord(bool inpatient, string rows, EmrRecordStatus status, string? expected)
    {
        static string? Value(string cell) => cell == "-" ? null : cell;
        var result = EmrGateway.ToRecord(
            [.. rows.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(' ')).Select(c => new Dictionary<string, object?>
            {
                ["PatientId"] = Value(c[0]),
                ["EncounterId"] = Value(c[1]),
                ["InpatientId"] = Value(c[2]),
                ["InpatientNo"] = Value(c[3]),
                ["ExistingDocuments"] = int.Parse(c[4], CultureInfo.InvariantCulture),
            })],
            inpatient);

        Assert.Equal(status, result.Status);
        Assert.Equal(expected, status == EmrRecordStatus.Found
            ? $"{result.PatientId} {result.EncounterId} {result.InpatientId ?? "-"} {result.InpatientNo ?? "-"} {result.ExistingDocuments}"
            : null);
    }

    /// <summary>
    /// Người bệnh có nhiều lượt cũ vẫn ra đúng bệnh án; đọc đủ số dòng tối đa thì có thể còn bệnh án khác chưa đọc tới, không ghi vào bệnh án duy
    /// nhất đã thấy.
    /// </summary>
    [Theory]
    [InlineData(EmrGateway.MaxRecordRows - 2, EmrRecordStatus.Found)]
    [InlineData(EmrGateway.MaxRecordRows - 1, EmrRecordStatus.Ambiguous)]
    public void InpatientRecord_WhenRowsMayBeCutOff_IsNotChosen(int visitsWithoutRecord, EmrRecordStatus status)
    {
        static Dictionary<string, object?> Row(int encounterId, int inpatientId) => new()
        {
            ["PatientId"] = 101,
            ["EncounterId"] = encounterId,
            ["InpatientId"] = inpatientId,
            ["InpatientNo"] = inpatientId == 0 ? "0" : "BA1",
        };

        var rows = Enumerable.Range(202, visitsWithoutRecord).Select(id => Row(id, 0)).Prepend(Row(201, 301)).ToList();

        Assert.Equal(status, EmrGateway.ToRecord(rows, inpatient: true).Status);
    }

    /// <summary>Hai câu ghi nhận đúng các tham số ghi trong tài liệu triển khai; hồ sơ ngoại trú có mã bệnh án nội trú là "0".</summary>
    [Fact]
    public void InsertParameters_AreTheDocumentedOnes_WithZeroForAnOutpatientFile()
    {
        var outpatient = EmrGateway.InsertParameters(Attachment("ma-1"));
        var inpatient = EmrGateway.InsertParameters(Attachment("ma-1") with { InpatientId = "301" });

        Assert.Equal(EmrSendOptions.InsertParameters.Order(), outpatient.Select(p => p.ParameterName).Order());
        Assert.Equal("0", outpatient.Single(p => p.ParameterName == "@InpatientId").Value);
        Assert.Equal("301", inpatient.Single(p => p.ParameterName == "@InpatientId").Value);
    }

    private static EmrAttachment Attachment(string id) => new(
        id, "1", "GL-DK", "Phiếu (giả lập)", "10", null, "1", "1", "TN-0001", "BN000125", "a.pdf", "a", ".pdf", "gia-lap/a.pdf", "GIALAP", "x", "P1", "Mẫu",
        InpatientId: null);

    private static List<string> Errors(string? environmentLabel, EmrSendOptions options) =>
        [.. new EmrSendOptionsValidator(environmentLabel).Validate(null, options).Failures ?? []];

    [Theory]
    [InlineData("SELECT 1 AS PatientId, 2 AS EncounterId WHERE @EncounterNo = '1'", false)]
    [InlineData("SELECT 1 FROM T WHERE A = @EncounterNo AND B = @PatientCode; DELETE FROM T", false)]
    [InlineData("WITH x AS (SELECT 1 AS A) SELECT A AS PatientId, A AS EncounterId FROM x WHERE @EncounterNo = @PatientCode;", true)]
    [InlineData("UPDATE T SET A = @EncounterNo WHERE B = @PatientCode", false)]
    public void Options_RecordQuery_IsOneSelectUsingBothValues(string query, bool valid) =>
        Assert.Equal(valid, Complete(o => o.RecordQuery = query).HasValidRecordQuery);

    [Theory]
    [InlineData("INSERT INTO dbo.HisAttachments (SyncRef, EncounterRef, FilePath) VALUES (@AttachmentId, @EncounterId, @FilePath);", true)]
    [InlineData("INSERT INTO dbo.HisAttachments (SyncRef, FilePath) VALUES (@AttachmentId, @FilePath)", false)]
    [InlineData("INSERT INTO dbo.A VALUES (@AttachmentId, @EncounterId, @FilePath); DELETE FROM dbo.A", false)]
    [InlineData("DELETE FROM dbo.HisAttachments WHERE SyncRef = @AttachmentId AND E = @EncounterId AND P = @FilePath", false)]
    [InlineData("SELECT @AttachmentId, @EncounterId, @FilePath", false)]
    public void Options_InsertCommand_IsOneInsertWithTheKeyValues(string command, bool valid) =>
        Assert.Equal(valid, Complete(o => o.InsertCommand = command).HasValidInsertCommand);

    [Theory]
    [InlineData("https://his.invalid/xac-thuc/", false, true)]
    [InlineData("http://his.invalid/xac-thuc/", false, false)]
    [InlineData("http://his.invalid/xac-thuc/", true, true)]
    [InlineData("http://localhost:8080/verify", false, true)]
    [InlineData("https://user:pass@his.invalid/verify", false, false)]
    [InlineData("ftp://his.invalid/verify", true, false)]
    [InlineData("/xac-thuc/", false, false)]
    public void Options_Urls_AreHttps_UnlessAllowedOnTheInternalNetwork(string url, bool allowHttp, bool valid) =>
        Assert.Equal(valid, new EmrSendOptions { AllowInsecureHttp = allowHttp }.IsValidUrl(url));

    [Fact]
    public void Options_ConnectionString_MustParse()
    {
        Assert.False(Complete(o => o.ConnectionString = "khong phai chuoi ket noi").HasValidConnectionString);
        Assert.False(Complete(o => o.ConnectionString = "Database=CSDL_BENH_VIEN").HasValidConnectionString);
    }

    [Theory]
    [InlineData("""{"success":true,"code":"00","data":{"employeeid":"701","employeename":"Nhân viên mẫu"}}""", "701", "Nhân viên mẫu")]
    [InlineData("""{"success":1,"code":"00","data":{"employeeid":701}}""", "701", null)]
    [InlineData("""{"success":"Yes","code":" 00 ","data":{"employeeId":" 702 "}}""", "702", null)]
    [InlineData("""{"success":"success","code":"00","data":{"employeeid":"703","employeename":"  "}}""", "703", null)]
    public async Task Login_Succeeds_ByTheHisToolsRules(string body, string employeeId, string? employeeName)
    {
        var handler = new StubHandler(HttpStatusCode.OK, body);

        var result = await Create(handler).LoginAsync("nv_demo", "mat-khau-gia-lap", CancellationToken.None);

        Assert.Equal(new HisLoginResult(HisLoginStatus.Success, employeeId, employeeName), result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, LoginUrl, "application/json"), (request.Method, request.Url, request.ContentType));
        var sent = JsonNode.Parse(request.Body)!;
        Assert.Equal(("nv_demo", "mat-khau-gia-lap"), (sent["username"]!.GetValue<string>(), sent["password"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"success":false,"code":"01","message":"Sai mật khẩu"}""")]
    [InlineData(HttpStatusCode.OK, """{"success":false,"message":"Sai mật khẩu"}""")]
    [InlineData(HttpStatusCode.OK, """{"code":"01","message":"Sai mật khẩu"}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"01","data":{"employeeid":"701"}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":"no","code":"00","data":{"employeeid":"701"}}""")]
    [InlineData(HttpStatusCode.Unauthorized, "")]
    [InlineData(HttpStatusCode.Forbidden, """{"message":"Tài khoản bị khóa"}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"detail":"username"}""")]
    public async Task Login_IsRejected_WhenHisSaysNo(HttpStatusCode status, string body)
    {
        var result = await Create(new StubHandler(status, body)).LoginAsync("nv_demo", "sai", CancellationToken.None);

        Assert.Equal(HisLoginResult.Of(HisLoginStatus.Rejected), result);
    }

    /// <summary>HIS không nói là sai tài khoản thì không báo sai mật khẩu, mà nói đúng chuyện gì đã xảy ra (quyết định 200).</summary>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "", "mã HTTP 500")]
    [InlineData(HttpStatusCode.Found, "", "mã HTTP 302")]
    [InlineData(HttpStatusCode.NotFound, "", "mã HTTP 404")]
    [InlineData(HttpStatusCode.BadRequest, "<html>Bad Request</html>", "mã HTTP 400")]
    [InlineData(HttpStatusCode.Forbidden, "", "mã HTTP 403")]
    [InlineData(null, "", "không kết nối được")]
    [InlineData(HttpStatusCode.OK, "", "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "<html>Đăng nhập</html>", "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "[1,2]", "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, """{"data":{"employeeid":"701"}}""", "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"data":{"employeeid":"701"}}""", "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":0,"data":{"employeeid":"701"}}""", "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":null}""", "HIS không trả mã nhân viên của tài khoản này")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{}}""", "HIS không trả mã nhân viên của tài khoản này")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":"0"}}""", "HIS không trả mã nhân viên của tài khoản này")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":" "}}""", "HIS không trả mã nhân viên của tài khoản này")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":true}}""", "HIS không trả mã nhân viên của tài khoản này")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":7.5}}""", "HIS không trả mã nhân viên của tài khoản này")]
    public async Task Login_HisDownOrAStrangeResponse_SaysWhy(HttpStatusCode? status, string body, string reason)
    {
        var result = await Create(new StubHandler(status, body)).LoginAsync("nv_demo", "mat-khau-gia-lap", CancellationToken.None);

        Assert.Equal(HisLoginResult.Of(HisLoginStatus.Unavailable, reason), result);
    }

    [Fact]
    public async Task Upload_SendsTheFileAsMultipart_AndReadsThePathFromTheText()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "  \"https://files.invalid/d/901\"\r\n");
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 gia lap");

        var result = await Create(handler).UploadAsync("TN260901.00001-99000002-PDT-2026-000001.pdf", pdf, CancellationToken.None);

        Assert.Equal(new EmrUploadResult(EmrUploadStatus.Uploaded, "https://files.invalid/d/901"), result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, UploadUrl), (request.Method, request.Url));
        Assert.StartsWith("multipart/form-data", request.ContentType, StringComparison.Ordinal);
        Assert.Contains("Content-Disposition: form-data; name=\"file\"; filename=\"TN260901.00001-99000002-PDT-2026-000001.pdf\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("Content-Type: application/pdf", request.Body, StringComparison.Ordinal);
        Assert.Contains("%PDF-1.4 gia lap", request.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Tệp không hợp lệ", EmrUploadStatus.Failed, "mã HTTP 400")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "", EmrUploadStatus.Failed, "mã HTTP 413")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", EmrUploadStatus.Unavailable, "mã HTTP 503")]
    [InlineData(HttpStatusCode.NotFound, "", EmrUploadStatus.Unavailable, "mã HTTP 404")]
    [InlineData(HttpStatusCode.OK, "  \"\"  ", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "<!DOCTYPE html><html></html>", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "thu-muc/dong 1\ndong 2", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "null", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "-1", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "Upload failed", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, @"Access to the path 'D:\tep\a.pdf' is denied.", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, "Không lưu được tệp lúc 31/12/2026", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, """{"path":"https://files.invalid/d/901"}""", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(HttpStatusCode.OK, """["https://files.invalid/d/901"]""", EmrUploadStatus.Unavailable, "HIS trả lời không đúng dạng")]
    [InlineData(null, "", EmrUploadStatus.Unavailable, "không kết nối được")]
    public async Task Upload_Problems_AreFailedOrUnavailable_AndSayWhy(HttpStatusCode? status, string body, EmrUploadStatus expected, string reason)
    {
        var result = await Create(new StubHandler(status, body)).UploadAsync("a.pdf", [1], CancellationToken.None);

        Assert.Equal(EmrUploadResult.Of(expected, reason), result);
    }

    /// <summary>
    /// Gói tin thật trên đường truyền (quyết định 200): có độ dài khai báo, không chia khúc. Dịch vụ đọc theo Content-Length mà nhận gói
    /// chia khúc thì thấy thân rỗng, đúng mật khẩu vẫn báo sai.
    /// </summary>
    [Fact]
    public async Task Login_OnTheWire_DeclaresItsLength()
    {
        const string expected = """{"username":"nv_demo","password":"mat-khau-gia-lap"}""";

        var (result, head, body) = await OnTheWireAsync(
            """{"success":true,"code":"00","data":{"employeeid":"701"}}""",
            (gateway, _) => gateway.LoginAsync("nv_demo", "mat-khau-gia-lap", CancellationToken.None));

        Assert.Equal(new HisLoginResult(HisLoginStatus.Success, "701", null), result);
        Assert.Equal("POST /xac-thuc/ HTTP/1.1", head[0]);
        Assert.Contains("Content-Type: application/json", head);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"Content-Length: {expected.Length}"), head);
        Assert.DoesNotContain(head, h => h.StartsWith("Transfer-Encoding", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(expected, body);
    }

    [Fact]
    public async Task Upload_OnTheWire_LooksLikeCurl()
    {
        var (result, head, body) = await OnTheWireAsync(
            "\"https://files.invalid/d/901\"",
            (gateway, _) => gateway.UploadAsync("TN-0001.pdf", Encoding.ASCII.GetBytes("%PDF-1.4 gia lap"), CancellationToken.None));

        Assert.Equal(new EmrUploadResult(EmrUploadStatus.Uploaded, "https://files.invalid/d/901"), result);
        Assert.Equal("POST /luu-tep HTTP/1.1", head[0]);
        const string type = "Content-Type: multipart/form-data; boundary=";
        var boundary = Assert.Single(head, h => h.StartsWith(type, StringComparison.Ordinal))[type.Length..];
        Assert.Matches("^[0-9a-f]{32}$", boundary);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"Content-Length: {body.Length}"), head);
        Assert.Equal(
            $"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"TN-0001.pdf\"\r\nContent-Type: application/pdf\r\n\r\n%PDF-1.4 gia lap\r\n--{boundary}--\r\n",
            body);
    }

    [Fact]
    public async Task Login_DoesNotCarryTheHisSessionOfTheLastPerson()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        using var http = EmrSendHttp.CreateDefault();
        var gateway = AtLoopback(listener, http);

        foreach (var name in (string[])["nv_mot", "nv_hai"])
        {
            var received = ReceiveAsync(listener, "{}", timeout.Token);
            await gateway.LoginAsync(name, "mat-khau-gia-lap", timeout.Token);
            var request = await received;

            Assert.Contains(name, request, StringComparison.Ordinal);
            Assert.DoesNotContain("Cookie:", request, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Gọi qua kết nối TCP thật tới một dịch vụ giả lập trên máy này, trả về kết quả, các dòng đầu và thân yêu cầu đúng như gửi đi.
    /// </summary>
    private static async Task<(T Result, string[] Head, string Body)> OnTheWireAsync<T>(
        string response, Func<EmrGateway, CancellationToken, Task<T>> call)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        using var http = EmrSendHttp.CreateDefault();
        var gateway = AtLoopback(listener, http);

        var received = ReceiveAsync(listener, response, timeout.Token);
        var result = await call(gateway, timeout.Token);
        var request = await received;

        var split = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        return (result, request[..split].Split("\r\n"), request[(split + 4)..]);
    }

    /// <summary>Dịch vụ HIS giả lập bắt đầu nghe trên máy này; cổng kết nối HIS gọi tới đúng địa chỉ đó.</summary>
    private static EmrGateway AtLoopback(TcpListener listener, EmrSendHttp http)
    {
        listener.Start();
        var server = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        return new EmrGateway(
            http,
            Options.Create(Complete(o =>
            {
                o.LoginUrl = server + "/xac-thuc/";
                o.UploadUrl = server + "/luu-tep";
            })),
            NullLogger<EmrGateway>.Instance);
    }

    /// <summary>Đọc hết một yêu cầu rồi mới trả lời: đủ Content-Length, hoặc tới khúc cuối khi bên gửi chia khúc.</summary>
    private static async Task<string> ReceiveAsync(TcpListener listener, string response, CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        await using var stream = client.GetStream();
        var request = new StringBuilder();
        var buffer = new byte[8192];
        while (!IsWhole(request.ToString()) && await stream.ReadAsync(buffer, cancellationToken) is var read and > 0)
        {
            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        await stream.WriteAsync(
            Encoding.ASCII.GetBytes(string.Create(
                CultureInfo.InvariantCulture, $"HTTP/1.1 200 OK\r\nSet-Cookie: sessionid=gia-lap; Path=/\r\nContent-Length: {response.Length}\r\nConnection: close\r\n\r\n{response}")),
            cancellationToken);
        return request.ToString();
    }

    private static bool IsWhole(string request)
    {
        const string length = "Content-Length: ";
        var split = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (split < 0)
        {
            return false;
        }

        var declared = request[..split].Split("\r\n").FirstOrDefault(h => h.StartsWith(length, StringComparison.OrdinalIgnoreCase));
        return declared is null
            ? request.EndsWith("0\r\n\r\n", StringComparison.Ordinal)
            : request.Length - split - 4 >= int.Parse(declared[length.Length..], CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData(229, 14, "tài khoản SQL chưa có quyền trên bảng, mã lỗi 229")]
    [InlineData(208, 16, "không có bảng này, có thể chọn nhầm CSDL, mã lỗi 208")]
    [InlineData(207, 16, "bảng không có cột ghi trong câu lệnh, mã lỗi 207")]
    [InlineData(916, 14, "tài khoản SQL chưa được vào CSDL chứa bảng, mã lỗi 916")]
    [InlineData(4060, 11, "không mở được CSDL này, sai tên hoặc tài khoản SQL chưa được vào, mã lỗi 4060")]
    [InlineData(18456, 14, "SQL Server không nhận tài khoản hoặc mật khẩu, mã lỗi 18456")]
    [InlineData(18486, 14, "tài khoản SQL đang bị khóa, bị tắt hoặc hết hạn mật khẩu, mã lỗi 18486")]
    [InlineData(-2, 11, "quá thời gian chờ, mã lỗi -2")]
    [InlineData(10061, 20, "không kết nối được máy chủ SQL, mã lỗi 10061")]
    [InlineData(515, 16, "câu lệnh SQL lỗi, mã lỗi 515")]
    public void SqlReason_SaysWhatToFix(int number, byte severity, string expected) =>
        Assert.Equal(expected, EmrGateway.SqlReason(number, severity));

    /// <summary>
    /// Câu truy vấn đặt sai tên cột thì nói thiếu cột nào, kể cả khi không có dòng nào, thay vì báo HIS chưa có dữ liệu. Tên cột không phân biệt
    /// hoa thường; tên lặp lại thì lấy cột đầu.
    /// </summary>
    [Fact]
    public async Task Rows_NeedTheirColumnNames_AndKeepTheFirstOfARepeatedName()
    {
        using var table = new DataTable();
        table.Columns.Add("ID");
        table.Columns.Add("Name");
        table.Columns.Add("name");
        string[] wanted = ["Id", "Code", "Name"];

        var error = await Assert.ThrowsAsync<EmrGateway.MissingColumnsException>(
            () => EmrGateway.RowsAsync(table.CreateDataReader(), wanted, 10, CancellationToken.None));
        table.Columns.Add("code");
        table.Rows.Add("15", "Tên đầu", "Tên sau", null);
        table.Rows.Add("16", "Dòng sau", null, "B");
        var row = Assert.Single(await EmrGateway.RowsAsync(table.CreateDataReader(), wanted, 1, CancellationToken.None));

        Assert.Equal("kết quả câu truy vấn thiếu cột Code", error.Message);
        Assert.Equal(("15", null, "Tên đầu"), (row["Id"], row["Code"], row["NAME"]));
    }

    [Fact]
    public void FilePath_IsAUrlOrAFolderPath_NoLongerThanTheColumn()
    {
        string[] paths = [@"\\may-chu\ho so\a b.pdf", @"D:\Ho so\a.pdf", "/Ho so/a.pdf", "2026/Ho so/a.pdf"];

        Assert.All(paths, path => Assert.Equal(path, EmrGateway.FilePathOf($"\"{path}\"")));
        Assert.Equal(1000, EmrGateway.FilePathOf("/" + new string('a', 999))?.Length);
        Assert.Null(EmrGateway.FilePathOf("/" + new string('a', 1000)));
    }

    [Fact]
    public async Task Disabled_DoesNothing()
    {
        var gateway = new DisabledEmrGateway();

        Assert.Null(gateway.Target);
        Assert.False((await gateway.GetCatalogAsync(CancellationToken.None)).Available);
        Assert.Equal(HisLoginStatus.Unavailable, (await gateway.LoginAsync("a", "b", CancellationToken.None)).Status);
        Assert.Equal(EmrWriteStatus.Unavailable, (await gateway.AttachAsync(null!, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Simulated_RemembersWhatWasAttached_AndCanShowAWrongPassword()
    {
        var gateway = new SimulatedEmrGateway();
        var id = Guid.NewGuid().ToString("D");

        Assert.Equal(EmrTarget.Simulated, gateway.Target);
        var catalog = await gateway.GetCatalogAsync(CancellationToken.None);
        Assert.True(catalog.DocumentTypes.Count > 0);
        Assert.Equal(
            [("10", null, false), ("11", "10", false), ("12", "10", false), ("20", null, true), ("21", "20", true)],
            catalog.Folders.Select(f => (f.Id, f.ParentId, f.Inpatient)));
        Assert.Equal(HisLoginStatus.Rejected, (await gateway.LoginAsync("ai-do", SimulatedEmrGateway.WrongPassword, CancellationToken.None)).Status);
        Assert.Equal("GIALAP", (await gateway.LoginAsync("ai-do", "gi-cung-duoc", CancellationToken.None)).EmployeeId);
        Assert.Equal(EmrCheckStatus.NotAttached, (await gateway.IsAttachedAsync(id, CancellationToken.None)).Status);
        Assert.Equal(EmrWriteStatus.Written, (await gateway.AttachAsync(Attachment(id), CancellationToken.None)).Status);
        Assert.Equal(EmrCheckStatus.Attached, (await gateway.IsAttachedAsync(id, CancellationToken.None)).Status);
    }

    /// <summary>Xem thử được cả lúc khoa chưa làm bệnh án nội trú: lần tra đầu của mỗi lượt báo chưa có, từ lần sau là có.</summary>
    [Fact]
    public async Task Simulated_HasNoInpatientRecordTheFirstTime()
    {
        var gateway = new SimulatedEmrGateway();
        Task<EmrRecordResult> Find(string encounterNo, bool inpatient) =>
            gateway.FindRecordAsync(encounterNo, "BN000125", "1", inpatient, CancellationToken.None);

        Assert.Null(gateway.InpatientProblem);
        Assert.Null((await Find("TN-0001", inpatient: false)).InpatientId);
        Assert.Equal((EmrRecordStatus.Found, null, null), Inpatient(await Find("TN-0001", inpatient: true)));
        Assert.Equal((EmrRecordStatus.Found, "1", "BA-TN-0001"), Inpatient(await Find("TN-0001", inpatient: true)));
        Assert.Null((await Find("TN-0002", inpatient: true)).InpatientId);
        Assert.Null((await Find("TN-0001", inpatient: false)).InpatientId);

        static (EmrRecordStatus Status, string? Id, string? No) Inpatient(EmrRecordResult r) => (r.Status, r.InpatientId, r.InpatientNo);
    }

    private sealed record SentRequest(HttpMethod Method, string Url, string? ContentType, string Body);

    /// <summary>Trả về mã và nội dung cho trước; <c>null</c> giả lập không kết nối được.</summary>
    private sealed class StubHandler(HttpStatusCode? status, string body) : HttpMessageHandler
    {
        public List<SentRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(request.Method, request.RequestUri!.ToString(), request.Content?.Headers.ContentType?.MediaType, content));
            if (status is not { } code)
            {
                throw new HttpRequestException("Không kết nối được (giả lập).");
            }

            return new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "text/plain") };
        }
    }
}
