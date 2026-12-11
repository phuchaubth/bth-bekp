using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Infrastructure.Emr;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// Gửi PDF lên EMR (quyết định 111): cấu hình, đọc phản hồi xác thực và lưu tệp của HIS theo quy tắc của công cụ ghi file của HIS. Dịch vụ
/// HIS giả lập, địa chỉ .invalid, tài khoản giả.
/// </summary>
public sealed class EmrGatewayTests
{
    private const string LoginUrl = "https://his.invalid/api/auth/verify/";
    private const string UploadUrl = "https://files.invalid/api/File/AddFile";

    private static EmrSendOptions Complete(Action<EmrSendOptions>? change = null)
    {
        var options = new EmrSendOptions
        {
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
    public void Options_EmptyIsOff_PartialIsRejected_CompleteFollowsTheRules()
    {
        var empty = new EmrSendOptions();
        var partial = new EmrSendOptions { LoginUrl = LoginUrl };
        var complete = Complete();

        Assert.Equal((false, false), (empty.IsConfigured, empty.IsComplete));
        Assert.Equal((true, false), (partial.IsConfigured, partial.IsComplete));
        Assert.Equal(
            (true, true, true, true, true, true, true),
            (complete.IsComplete, complete.HasValidConnectionString, complete.HasValidRecordQuery, complete.HasValidAttachedQuery,
                complete.HasValidInsertCommand, complete.HasValidUrls, complete.HasValidTimeout));
    }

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
    [InlineData("https://his.invalid/api/auth/verify/", false, true)]
    [InlineData("http://his.invalid/api/auth/verify/", false, false)]
    [InlineData("http://his.invalid/api/auth/verify/", true, true)]
    [InlineData("http://localhost:8080/verify", false, true)]
    [InlineData("https://user:pass@his.invalid/verify", false, false)]
    [InlineData("ftp://his.invalid/verify", true, false)]
    [InlineData("/api/auth/verify/", false, false)]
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
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"01","data":{"employeeid":"701"}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":0,"data":{"employeeid":"701"}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":"no","code":"00","data":{"employeeid":"701"}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":null}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":"0"}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":" "}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":true}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{"employeeid":7.5}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"code":"00","data":{}}""")]
    [InlineData(HttpStatusCode.Unauthorized, "")]
    [InlineData(HttpStatusCode.BadRequest, """{"detail":"username"}""")]
    public async Task Login_IsRejected_WhenAnyRuleFails(HttpStatusCode status, string body)
    {
        var result = await Create(new StubHandler(status, body)).LoginAsync("nv_demo", "sai", CancellationToken.None);

        Assert.Equal(HisLoginResult.Of(HisLoginStatus.Rejected), result);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.Found, "")]
    [InlineData(HttpStatusCode.OK, "<html>Đăng nhập</html>")]
    [InlineData(HttpStatusCode.OK, "[1,2]")]
    [InlineData(null, "")]
    public async Task Login_HisDownOrAStrangeResponse_IsUnavailable(HttpStatusCode? status, string body)
    {
        var result = await Create(new StubHandler(status, body)).LoginAsync("nv_demo", "mat-khau-gia-lap", CancellationToken.None);

        Assert.Equal(HisLoginStatus.Unavailable, result.Status);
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
    [InlineData(HttpStatusCode.BadRequest, "Tệp không hợp lệ", EmrUploadStatus.Failed)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "", EmrUploadStatus.Failed)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", EmrUploadStatus.Unavailable)]
    [InlineData(HttpStatusCode.NotFound, "", EmrUploadStatus.Unavailable)]
    [InlineData(HttpStatusCode.OK, "  \"\"  ", EmrUploadStatus.Unavailable)]
    [InlineData(HttpStatusCode.OK, "<!DOCTYPE html><html></html>", EmrUploadStatus.Unavailable)]
    [InlineData(HttpStatusCode.OK, "dong 1\ndong 2", EmrUploadStatus.Unavailable)]
    [InlineData(null, "", EmrUploadStatus.Unavailable)]
    public async Task Upload_Problems_AreFailedOrUnavailable(HttpStatusCode? status, string body, EmrUploadStatus expected)
    {
        var result = await Create(new StubHandler(status, body)).UploadAsync("a.pdf", [1], CancellationToken.None);

        Assert.Equal(EmrUploadResult.Of(expected), result);
    }

    [Fact]
    public void FilePath_LongerThanTheColumn_IsNotUsed() =>
        Assert.Null(EmrGateway.FilePathOf(new string('a', 1001)));

    [Fact]
    public async Task Disabled_DoesNothing()
    {
        var gateway = new DisabledEmrGateway();

        Assert.False(gateway.IsEnabled);
        Assert.Equal(HisLoginStatus.Unavailable, (await gateway.LoginAsync("a", "b", CancellationToken.None)).Status);
        Assert.Equal(EmrWriteStatus.Unavailable, (await gateway.AttachAsync(null!, CancellationToken.None)).Status);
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
