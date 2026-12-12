using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Trình ký văn bản (quyết định 93) qua API với SQL Server thật: trưởng khoa giao soạn có hạn, nhân viên nhận việc, đính kèm bản thảo (tải
/// từng phần), chọn người ký theo thứ tự và trình; người ký đồng ý, trả lại; trình lại lần 2; đính kèm bản đã ký; văn thư ghi số, đính kèm
/// bản đóng dấu và ban hành; nhật ký các mốc; ai xem được hồ sơ nào. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DocumentApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "VanThu@DaDoi2026";
    private const int ChunkBytes = 768 * 1024;

    private readonly DatabaseApiFactory _factory = new(sql);
    private HttpClient _client = null!;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    public Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string[] PermissionsOf(JsonElement roles, string code) =>
    [
        .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
    ];

    private static string RoleId(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;

    private static bool Can(JsonElement doc, string name) => doc.GetProperty("can").GetProperty(name).GetBoolean();

    private static string Status(JsonElement doc) => doc.GetProperty("info").GetProperty("status").GetString()!;

    private static string[] EventKinds(JsonElement doc) =>
        [.. doc.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("kind").GetString()!)];

    private static JsonElement[] Steps(JsonElement doc, int round) =>
        [.. doc.GetProperty("steps").EnumerateArray().Where(s => s.GetProperty("round").GetInt32() == round)];

    /// <summary>File PDF giả lập đúng chữ ký đầu file, kích thước tùy ý.</summary>
    private static byte[] FakePdf(int size)
    {
        var content = new byte[size];
        for (var i = 0; i < size; i++)
        {
            content[i] = (byte)('a' + (i % 26));
        }

        "%PDF-1.7\n"u8.CopyTo(content);
        return content;
    }

    private async Task<string> Demo(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<string> CreateUserAndLoginAsync(string admin, JsonElement roles, string userName, string roleCode)
    {
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"Nhân viên {userName} (giả lập)",
            title = "Văn thư",
            roleIds = new[] { RoleId(roles, roleCode) },
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());
        var login = await _client.LoginAsync(userName, TemporaryPassword);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = TemporaryPassword, newPassword = NewPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await _client.LoginAsync(userName, NewPassword)).AccessToken!;
    }

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task AssertFailsAsync(HttpStatusCode expected, string contains, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        var text = json.ValueKind == JsonValueKind.Undefined ? string.Empty : json.ToString();
        Assert.True(status == expected, $"{method} {path}: {(int)status} {text}");
        Assert.Contains(contains, text, StringComparison.Ordinal);
    }

    private async Task<string> PersonIdAsync(string token, string userName)
    {
        var people = await OkAsync(HttpMethod.Get, $"/api/v1/documents/people?text={userName}", token);
        return people.EnumerateArray().Single(p => p.GetProperty("userName").GetString() == userName).GetProperty("userId").GetString()!;
    }

    private async Task<JsonElement> UploadAsync(string token, string docId, string kind, string fileName, byte[] content, string? stepId = null)
    {
        var started = await OkAsync(
            HttpMethod.Post, $"/api/v1/documents/{docId}/uploads", token, new { fileName, size = content.Length, kind, stepId });
        var uploadId = started.GetProperty("uploadId").GetString()!;
        var chunk = started.GetProperty("chunkBytes").GetInt32();
        for (var i = 0; i < started.GetProperty("chunkCount").GetInt32(); i++)
        {
            var part = content.AsSpan(i * chunk, Math.Min(chunk, content.Length - (i * chunk))).ToArray();
            await OkAsync(HttpMethod.Put, $"/api/v1/documents/uploads/{uploadId}/chunks/{i}", token, new { content = Convert.ToBase64String(part) });
        }

        return await OkAsync(HttpMethod.Post, $"/api/v1/documents/uploads/{uploadId}/complete", token);
    }

    private async Task<(HttpStatusCode Status, string? ContentType, byte[] Content)> DownloadAsync(string fileId, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/documents/files/{fileId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsByteArrayAsync());
    }

    private async Task<int> CountAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static string FileId(JsonElement doc, string kind, string fileName) =>
        doc.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("kind").GetString() == kind && f.GetProperty("fileName").GetString() == fileName)
            .GetProperty("id").GetString()!;

    [Fact]
    public async Task Assign_Draft_Submit_Return_Resubmit_Sign_Issue_WithTimeline()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Equal(
            ["attendance.self", "documents.issue", "documents.use", "leave.request", "meetings.use"], PermissionsOf(roles, "DOC_CLERK"));
        Assert.Equal(
            ["attendance.self", "documents.assign", "documents.monitor", "documents.use", "leave.request", "meetings.use"],
            PermissionsOf(roles, "DOC_LEADER"));
        Assert.Contains("documents.use", PermissionsOf(roles, "NURSE"));
        Assert.Contains("documents.assign", PermissionsOf(roles, "DEPARTMENT_HEAD"));
        Assert.DoesNotContain("documents.use", PermissionsOf(roles, "CRITICAL_DISPLAY"));
        var clerk = await CreateUserAndLoginAsync(admin, roles, "vanthu.gialap", "DOC_CLERK");
        var head = await Demo("truongkhoa.demo");
        var nurse = await Demo("dieuduong.demo");
        var doctor = await Demo("bacsi.demo");
        var leader = await Demo("lanhdao.demo");
        var outsider = await Demo("qlcl.demo");
        var screen = await Demo("manhinh.demo");
        var nurseId = await PersonIdAsync(head, "dieuduong.demo");
        var doctorId = await PersonIdAsync(nurse, "bacsi.demo");
        var leaderId = await PersonIdAsync(nurse, "lanhdao.demo");
        var headId = await PersonIdAsync(nurse, "truongkhoa.demo");

        // Màn hình không dùng được; nhân viên không có quyền giao thì không giao được; người tìm được không gồm mình, màn hình.
        await AssertFailsAsync(HttpStatusCode.Forbidden, "documents.forbidden", HttpMethod.Get, "/api/v1/documents/summary", screen);
        var people = await OkAsync(HttpMethod.Get, "/api/v1/documents/people?text=demo", nurse);
        Assert.DoesNotContain(people.EnumerateArray(), p => p.GetProperty("userName").GetString() is "dieuduong.demo" or "manhinh.demo");
        var content = new { title = "Kế hoạch tập huấn kiểm soát nhiễm khuẩn (giả lập)", docType = "Plan", summary = "Theo kết luận giao ban (giả lập)" };
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "documents.assign_forbidden", HttpMethod.Post, "/api/v1/documents", nurse,
            new { content.title, content.docType, dueDate = Day(Today.AddDays(3)), drafterUserId = doctorId });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "dueDate", HttpMethod.Post, "/api/v1/documents", head,
            new { content.title, content.docType, drafterUserId = nurseId });

        // Trưởng khoa giao điều dưỡng soạn, hạn 3 ngày.
        var created = await OkAsync(HttpMethod.Post, "/api/v1/documents", head, new
        {
            content.title, content.docType, content.summary, dueDate = Day(Today.AddDays(3)), drafterUserId = nurseId,
        });
        var id = created.GetProperty("info").GetProperty("id").GetString()!;
        var path = $"/api/v1/documents/{id}";
        Assert.Equal($"TK-{Today.Year}-0001", created.GetProperty("info").GetProperty("code").GetString());
        Assert.Equal("Requested", Status(created));
        Assert.True(Can(created, "cancel"));
        Assert.True(Can(created, "editDueDate"));
        Assert.False(Can(created, "accept"));
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", nurse)).GetProperty("todo").GetInt32());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", head)).GetProperty("todo").GetInt32());
        Assert.True((await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", head)).GetProperty("canAssign").GetBoolean());
        Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=Assigned", head)).EnumerateArray());
        var todo = Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=Todo", nurse)).EnumerateArray());
        Assert.True(todo.GetProperty("needsMe").GetBoolean());
        Assert.Equal("Khoa Nội tổng hợp", todo.GetProperty("departmentName").GetString());

        // Người ngoài không thấy; không xem được hộp Tất cả.
        await AssertFailsAsync(HttpStatusCode.NotFound, "documents.not_found", HttpMethod.Get, path, outsider);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "documents.all_forbidden", HttpMethod.Get, "/api/v1/documents?box=All", outsider);
        Assert.Empty((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=Mine", outsider)).EnumerateArray());

        // Chưa nhận việc thì chưa thêm bản thảo, chưa trình; nhận việc rồi mới làm được.
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "documents.file_forbidden", HttpMethod.Post, $"{path}/uploads", nurse,
            new { fileName = "ke-hoach.pdf", size = 100, kind = "Draft" });
        var accepted = await OkAsync(HttpMethod.Post, $"{path}/accept", nurse);
        Assert.Equal("Drafting", Status(accepted));
        Assert.True(Can(accepted, "addDraft"));
        Assert.True(Can(accepted, "edit"));
        Assert.False(Can(accepted, "editDueDate"));
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "bản thảo", HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { headId } });

        // Bản thảo hai phần (lớn hơn 768 KB); file giả đuôi bị từ chối; người khác không thêm được bản thảo.
        var draft = FakePdf(ChunkBytes + 2000);
        var withDraft = await UploadAsync(nurse, id, "Draft", "ke-hoach-v1.pdf", draft);
        var draftId = FileId(withDraft, "Draft", "ke-hoach-v1.pdf");
        Assert.True(withDraft.GetProperty("files")[0].GetProperty("canRemove").GetBoolean());
        Assert.Equal(1, withDraft.GetProperty("files")[0].GetProperty("round").GetInt32());
        var (downloadStatus, contentType, downloaded) = await DownloadAsync(draftId, head);
        Assert.Equal(HttpStatusCode.OK, downloadStatus);
        Assert.Equal("application/pdf", contentType);
        Assert.Equal(draft, downloaded);
        Assert.Equal(HttpStatusCode.NotFound, (await DownloadAsync(draftId, outsider)).Status);
        var fake = await OkAsync(HttpMethod.Post, $"{path}/uploads", nurse, new { fileName = "gia.pdf", size = 20, kind = "Draft" });
        var fakeId = fake.GetProperty("uploadId").GetString()!;
        await OkAsync(HttpMethod.Put, $"/api/v1/documents/uploads/{fakeId}/chunks/0", nurse, new { content = Convert.ToBase64String(new byte[20]) });
        await AssertFailsAsync(HttpStatusCode.BadRequest, "không đúng loại file", HttpMethod.Post, $"/api/v1/documents/uploads/{fakeId}/complete", nurse);
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "documents.file_forbidden", HttpMethod.Post, $"{path}/uploads", head,
            new { fileName = "khac.pdf", size = 100, kind = "Draft" });
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.DocUploads"));

        // Trình: người ký phải có quyền, khác người soạn, không trùng.
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "signerUserIds", HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { Guid.NewGuid() } });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "signerUserIds", HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { headId, headId } });
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "người soạn", HttpMethod.Post, $"{path}/submit", head, new { signerUserIds = new[] { doctorId } });
        var submitted = await OkAsync(
            HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { headId, doctorId, leaderId }, note = "Kính trình (giả lập)" });
        Assert.Equal("InReview", Status(submitted));
        Assert.Equal(1, submitted.GetProperty("info").GetProperty("round").GetInt32());
        Assert.Equal("Trưởng khoa Demo", submitted.GetProperty("info").GetProperty("currentSignerName").GetString());
        Assert.Equal(3, submitted.GetProperty("info").GetProperty("stepsTotal").GetInt32());
        Assert.False(Can(submitted, "addDraft"));
        Assert.True(Can(submitted, "withdraw"));
        Assert.False(submitted.GetProperty("files")[0].GetProperty("canRemove").GetBoolean());
        var round1 = Steps(submitted, 1);
        Assert.Equal(["Current", "Waiting", "Waiting"], round1.Select(s => s.GetProperty("status").GetString()));
        Assert.Equal("Trưởng khoa", round1[0].GetProperty("signerTitle").GetString());
        await AssertFailsAsync(HttpStatusCode.Forbidden, "documents.file_locked", HttpMethod.Delete, $"/api/v1/documents/files/{draftId}", nurse);

        // Người ký thấy hồ sơ ở hộp chờ xử lý; người chưa tới lượt không ký được.
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", head)).GetProperty("todo").GetInt32());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", doctor)).GetProperty("todo").GetInt32());
        Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=Signing", doctor)).EnumerateArray());
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "Chưa tới lượt", HttpMethod.Post, $"{path}/approve", doctor, new { });
        var headView = await OkAsync(HttpMethod.Get, path, head);
        Assert.True(Can(headView, "decide"));
        Assert.True(Steps(headView, 1)[0].GetProperty("canAttach").GetBoolean());
        Assert.False(Steps(headView, 1)[1].GetProperty("canAttach").GetBoolean());

        // Trưởng khoa đồng ý và đính kèm bản đã ký; bác sĩ trả lại (bắt buộc ý kiến); bước cuối bị bỏ qua.
        var step1 = round1[0].GetProperty("id").GetString()!;
        await UploadAsync(head, id, "Signed", "ke-hoach-v1-da-ky.pdf", FakePdf(3000), step1);
        var afterHead = await OkAsync(HttpMethod.Post, $"{path}/approve", head, new { note = "Đồng ý trình (giả lập)" });
        Assert.Equal("Bác sĩ Demo", afterHead.GetProperty("info").GetProperty("currentSignerName").GetString());
        Assert.Equal(1, afterHead.GetProperty("info").GetProperty("stepsDone").GetInt32());
        Assert.False(Can(afterHead, "decide"));
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"{path}/return", doctor, new { note = " " });
        var returned = await OkAsync(HttpMethod.Post, $"{path}/return", doctor, new { note = "Bổ sung kinh phí (giả lập)" });
        Assert.Equal("Returned", Status(returned));
        Assert.Equal(["Approved", "Returned", "Skipped"], Steps(returned, 1).Select(s => s.GetProperty("status").GetString()));
        Assert.Equal("Bổ sung kinh phí (giả lập)", Steps(returned, 1)[1].GetProperty("comment").GetString());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", nurse)).GetProperty("todo").GetInt32());

        // Người soạn sửa, thêm bản thảo lần 2 (bỏ được file vừa thêm nhầm), trình lại hai người.
        var extra = await UploadAsync(nurse, id, "Draft", "nham.pdf", FakePdf(500));
        var afterDelete = await OkAsync(HttpMethod.Delete, $"/api/v1/documents/files/{FileId(extra, "Draft", "nham.pdf")}", nurse);
        Assert.DoesNotContain(afterDelete.GetProperty("files").EnumerateArray(), f => f.GetProperty("fileName").GetString() == "nham.pdf");
        await UploadAsync(nurse, id, "Draft", "ke-hoach-v2.pdf", FakePdf(4000));
        var resubmitted = await OkAsync(HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { doctorId, leaderId } });
        Assert.Equal(2, resubmitted.GetProperty("info").GetProperty("round").GetInt32());
        Assert.Equal(2, Steps(resubmitted, 2).Length);
        Assert.Equal(3, Steps(resubmitted, 1).Length);

        // Ký đủ: bác sĩ, rồi lãnh đạo. Người soạn đính kèm bản đã ký của bước đã đồng ý.
        await OkAsync(HttpMethod.Post, $"{path}/approve", doctor, new { });
        var doctorStep = Steps(resubmitted, 2)[0].GetProperty("id").GetString()!;
        await UploadAsync(nurse, id, "Signed", "ke-hoach-v2-bs-ky.pdf", FakePdf(2500), doctorStep);
        await AssertFailsAsync(HttpStatusCode.Forbidden, "documents.issue_forbidden", HttpMethod.Post, $"{path}/issue", leader, new { number = "1", issuedDate = Day(Today) });
        var approved = await OkAsync(HttpMethod.Post, $"{path}/approve", leader, new { note = "Duyệt (giả lập)" });
        Assert.Equal("Approved", Status(approved));
        Assert.NotEqual(JsonValueKind.Null, approved.GetProperty("info").GetProperty("approvedAtUtc").ValueKind);
        Assert.False(approved.GetProperty("info").GetProperty("isOverdue").GetBoolean());

        // Văn thư: thấy ở hộp chờ xử lý và hộp Tất cả; phải có bản ban hành, số, ngày.
        var clerkSummary = await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", clerk);
        Assert.Equal(1, clerkSummary.GetProperty("todo").GetInt32());
        Assert.True(clerkSummary.GetProperty("canIssue").GetBoolean());
        Assert.True(clerkSummary.GetProperty("canSeeAll").GetBoolean());
        Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=All&status=Approved", clerk)).EnumerateArray());
        var clerkView = await OkAsync(HttpMethod.Get, path, clerk);
        Assert.True(Can(clerkView, "issue"));
        Assert.True(Can(clerkView, "addIssued"));
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "bản ban hành", HttpMethod.Post, $"{path}/issue", clerk,
            new { number = "15/KH-BV", issuedDate = Day(Today) });
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "documents.file_forbidden", HttpMethod.Post, $"{path}/uploads", nurse,
            new { fileName = "dong-dau.pdf", size = 100, kind = "Issued" });
        await UploadAsync(clerk, id, "Issued", "15-KH-BV.pdf", FakePdf(5000));
        await AssertFailsAsync(HttpStatusCode.BadRequest, "number", HttpMethod.Post, $"{path}/issue", clerk, new { number = "", issuedDate = Day(Today) });
        await AssertFailsAsync(
            HttpStatusCode.BadRequest, "issuedDate", HttpMethod.Post, $"{path}/issue", clerk,
            new { number = "15/KH-BV", issuedDate = Day(Today.AddDays(1)) });
        var issued = await OkAsync(HttpMethod.Post, $"{path}/issue", clerk, new { number = "15/KH-BV", issuedDate = Day(Today) });
        Assert.Equal("Issued", Status(issued));
        Assert.Equal("15/KH-BV", issued.GetProperty("info").GetProperty("issuedNumber").GetString());
        Assert.Equal("Nhân viên vanthu.gialap (giả lập)", issued.GetProperty("issuedByName").GetString());
        Assert.Equal(5, issued.GetProperty("files").GetArrayLength());
        Assert.All(issued.GetProperty("files").EnumerateArray(), f => Assert.False(f.GetProperty("canRemove").GetBoolean()));

        // Nhật ký đủ các mốc theo thứ tự; mọi mốc có người và giờ.
        Assert.Equal(
            [
                "Assigned", "Accepted", "FileAdded", "Submitted", "FileAdded", "StepApproved", "StepReturned", "FileAdded", "FileRemoved",
                "FileAdded", "Submitted", "StepApproved", "FileAdded", "StepApproved", "Completed", "FileAdded", "Issued",
            ],
            EventKinds(issued));
        Assert.All(issued.GetProperty("events").EnumerateArray(), e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.GetProperty("byName").GetString()));
            Assert.True(e.GetProperty("atUtc").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddMinutes(-10));
        });

        // Đã ban hành: không hủy, không ký, không thêm file; tìm theo số văn bản và mã hồ sơ; hết việc chờ.
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "đã ban hành", HttpMethod.Post, $"{path}/cancel", head, new { note = "Hủy (giả lập)" });
        await AssertFailsAsync(
            HttpStatusCode.Forbidden, "documents.file_forbidden", HttpMethod.Post, $"{path}/uploads", clerk,
            new { fileName = "them.pdf", size = 100, kind = "Issued" });
        Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=All&text=15/KH", clerk)).EnumerateArray());
        Assert.Single((await OkAsync(HttpMethod.Get, $"/api/v1/documents?box=All&text=TK-{Today.Year}-0001", clerk)).EnumerateArray());
        Assert.Empty((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=All&text=khong-co", clerk)).EnumerateArray());
        Assert.Empty((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=All&status=Approved", clerk)).EnumerateArray());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", clerk)).GetProperty("todo").GetInt32());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", nurse)).GetProperty("todo").GetInt32());
    }

    [Fact]
    public async Task SelfDraft_Withdraw_Cancel_AndMonitorSeesAll()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var monitor = await CreateUserAndLoginAsync(admin, roles, "lanhdao.gialap", "DOC_LEADER");
        var nurse = await Demo("dieuduong.demo");
        var doctor = await Demo("bacsi.demo");
        var outsider = await Demo("qlcl.demo");
        var doctorId = await PersonIdAsync(nurse, "bacsi.demo");

        // Tự lập: đang soạn ngay, không cần hạn; số hồ sơ tăng dần.
        var first = await OkAsync(HttpMethod.Post, "/api/v1/documents", nurse, new { title = "Tờ trình mua vật tư (giả lập)", docType = "Proposal" });
        var second = await OkAsync(HttpMethod.Post, "/api/v1/documents", nurse, new { title = "Báo cáo tháng (giả lập)", docType = "Report" });
        Assert.Equal("Drafting", Status(first));
        Assert.EndsWith("-0001", first.GetProperty("info").GetProperty("code").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("-0002", second.GetProperty("info").GetProperty("code").GetString(), StringComparison.Ordinal);
        Assert.True(Can(first, "editDueDate"));
        var id = first.GetProperty("info").GetProperty("id").GetString()!;
        var path = $"/api/v1/documents/{id}";
        await AssertFailsAsync(HttpStatusCode.BadRequest, "title", HttpMethod.Put, path, nurse, new { title = "", docType = "Proposal" });
        var edited = await OkAsync(HttpMethod.Put, path, nurse, new { title = "Tờ trình mua vật tư quý I (giả lập)", docType = "Proposal", dueDate = Day(Today.AddDays(10)) });
        Assert.Equal("Tờ trình mua vật tư quý I (giả lập)", edited.GetProperty("info").GetProperty("title").GetString());

        // Trình rồi rút (ghi lý do): về đang soạn, bước ký bỏ qua, người ký hết việc chờ.
        await UploadAsync(nurse, id, "Draft", "to-trinh.pdf", FakePdf(1500));
        await OkAsync(HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { doctorId } });
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", doctor)).GetProperty("todo").GetInt32());
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "người soạn", HttpMethod.Post, $"{path}/withdraw", doctor, new { note = "Rút (giả lập)" });
        var withdrawn = await OkAsync(HttpMethod.Post, $"{path}/withdraw", nurse, new { note = "Chọn nhầm người ký (giả lập)" });
        Assert.Equal("Drafting", Status(withdrawn));
        Assert.Equal("Skipped", Steps(withdrawn, 1)[0].GetProperty("status").GetString());
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/documents/summary", doctor)).GetProperty("todo").GetInt32());
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "đang trình ký", HttpMethod.Post, $"{path}/approve", doctor, new { });

        // Người theo dõi thấy mọi hồ sơ nhưng không thao tác; người ngoài không thấy; bác sĩ (người ký cũ) vẫn xem được.
        Assert.Equal(2, (await OkAsync(HttpMethod.Get, "/api/v1/documents?box=All", monitor)).GetArrayLength());
        var monitorView = await OkAsync(HttpMethod.Get, path, monitor);
        Assert.DoesNotContain(monitorView.GetProperty("can").EnumerateObject(), c => c.Value.GetBoolean());
        await AssertFailsAsync(HttpStatusCode.UnprocessableEntity, "người lập", HttpMethod.Post, $"{path}/cancel", monitor, new { note = "Hủy (giả lập)" });
        await AssertFailsAsync(HttpStatusCode.NotFound, "documents.not_found", HttpMethod.Post, $"{path}/cancel", outsider, new { note = "Hủy (giả lập)" });
        await OkAsync(HttpMethod.Get, path, doctor);

        // Hủy: bắt buộc lý do; hủy rồi không trình được nữa.
        await AssertFailsAsync(HttpStatusCode.BadRequest, "note", HttpMethod.Post, $"{path}/cancel", nurse, new { });
        var cancelled = await OkAsync(HttpMethod.Post, $"{path}/cancel", nurse, new { note = "Không trình nữa (giả lập)" });
        Assert.Equal("Cancelled", Status(cancelled));
        Assert.Equal("Không trình nữa (giả lập)", cancelled.GetProperty("cancelReason").GetString());
        Assert.DoesNotContain(cancelled.GetProperty("can").EnumerateObject(), c => c.Value.GetBoolean());
        await AssertFailsAsync(
            HttpStatusCode.UnprocessableEntity, "soạn thảo", HttpMethod.Post, $"{path}/submit", nurse, new { signerUserIds = new[] { doctorId } });
        Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=Todo", nurse)).EnumerateArray());
        Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/documents?box=Mine&status=Cancelled", nurse)).EnumerateArray());
    }
}
