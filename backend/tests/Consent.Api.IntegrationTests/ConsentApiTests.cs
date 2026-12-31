using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>Mẫu phiếu và phiếu đồng thuận với SQL Server thật: phiên bản mẫu, vòng đời phiếu, phạm vi khoa, mã hóa, audit.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ConsentApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly DatabaseApiFactory _factory = new(sql);
    private HttpClient _client = null!;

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

    private async Task<string> LoginDemoAsync(string userName)
    {
        var login = await _client.LoginAsync(userName, TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, login.Status);
        return login.AccessToken!;
    }

    private async Task<string> DemoPatientIdAsync(string token)
    {
        var (_, patients) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", token);
        return patients.GetProperty("items")[0].GetProperty("id").GetString()!;
    }

    /// <summary>Mọi giá trị lồng bên trong một phần tử JSON.</summary>
    private static IEnumerable<JsonElement> Descendants(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Descendants(p.Value).Prepend(p.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(i => Descendants(i).Prepend(i)),
        _ => [],
    };

    private static string TemplateId(JsonElement list, string code) =>
        list.EnumerateArray().Single(t => t.GetProperty("templateCode").GetString() == code).GetProperty("templateId").GetString()!;

    private static object MorseData(bool complete) => new
    {
        assessmentReason = "initial",
        morseFallHistory = "no",
        morseSecondaryDiagnosis = "yes",
        morseAmbulatoryAid = "crutches",
        morseIntravenous = "no",
        morseGait = "weak",
        morseMentalStatus = "oriented",
        measuresStandard = new[] { "callBell", "lowBed" },
        measuresMedium = complete ? new[] { "marker", "assist" } : null,
        reassessAt = complete ? "2026-11-12T08:00" : null,
    };

    [Fact]
    public async Task DemoTemplates_ArePublished_AndManagerCanVersionThem()
    {
        var manager = await LoginDemoAsync("mauphieu.demo");
        var nurse = await LoginDemoAsync("dieuduong.demo");

        var (_, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates", manager);
        var ck01 = list.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "CK-01");
        var id = ck01.GetProperty("id").GetString();
        var patientId = await DemoPatientIdAsync(nurse);
        var (_, formV1) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId = id });

        var (draftStatus, draft) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-templates/{id}/versions", manager);
        var (invalidStatus, invalid) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/consent-templates/{id}/versions/2", manager, new { definition = new { title = "", sections = Array.Empty<object>() } });
        var definitionV2 = JsonNode.Parse(draft.GetProperty("definition").GetRawText())!.AsObject();
        definitionV2["title"] = "Giấy cam kết (phiên bản 2)";
        var (validStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/consent-templates/{id}/versions/2", manager, new { definition = definitionV2 });
        var (_, published) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-templates/{id}/versions/2/publish", manager);
        var (forbidden, _) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-templates", nurse, new { code = "X-01", name = "X", hospitalSignerRoleCode = "NURSE" });

        // Phiếu lập trước khi phát hành phiên bản 2 vẫn theo phiên bản 1; phiếu lập sau dùng phiên bản 2.
        var (_, formV1Reopened) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formV1.GetProperty("id").GetString()}", nurse);
        var (_, formV2) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId = id });
        Assert.Equal(1, formV1Reopened.GetProperty("templateVersionNo").GetInt32());
        Assert.NotEqual("Giấy cam kết (phiên bản 2)", formV1Reopened.GetProperty("definition").GetProperty("title").GetString());
        Assert.Equal(2, formV2.GetProperty("templateVersionNo").GetInt32());
        Assert.Equal("Giấy cam kết (phiên bản 2)", formV2.GetProperty("definition").GetProperty("title").GetString());

        // Mẫu thật do ứng dụng khởi tạo (QT-KNGT-BM03, quyết định 104; 40-BV2, quyết định 202), cộng bảy mẫu minh họa do bộ kiểm thử thêm.
        Assert.Equal(
            ["40-BV2", "CK-01", "QT-KNGT-BM02", "QT-KNGT-BM03", "QT-KNGT-BM10", "TN-01", "TT-01", "TTNB-NGOAITRU", "TUVAN-CONGTT"],
            list.EnumerateArray().Select(t => t.GetProperty("code").GetString()).Order(StringComparer.Ordinal));
        Assert.All(list.EnumerateArray(), t => Assert.Equal(1, t.GetProperty("publishedVersionNo").GetInt32()));
        Assert.Equal(HttpStatusCode.Created, draftStatus);
        // Màn hình soạn JSON chỉ thấy định nghĩa, không có bản sao "inputBlocks" (sửa ở bản sao không có tác dụng).
        Assert.False(draft.GetProperty("definition").TryGetProperty("inputBlocks", out _));
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatus);
        Assert.Equal("consent_templates.invalid_definition", invalid.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, validStatus);
        var versions = published.GetProperty("versions").EnumerateArray().ToDictionary(v => v.GetProperty("versionNo").GetInt32(), v => v.GetProperty("status").GetString());
        Assert.Equal("Published", versions[2]);
        Assert.Equal("Retired", versions[1]);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden);
    }

    [Fact]
    public async Task ConsentForm_DraftToPendingSignature_IsValidatedEncryptedAndAudited()
    {
        var nurse = await LoginDemoAsync("dieuduong.demo");
        var patientId = await DemoPatientIdAsync(nurse);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", nurse);

        var (createdStatus, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId = TemplateId(available, "TN-01") });
        Assert.True(createdStatus == HttpStatusCode.Created, created.ToString());
        var formId = created.GetProperty("id").GetString();
        var (_, draft) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/consent-forms/{formId}", nurse, new { data = MorseData(complete: false), signerKind = "Patient" });
        var (incompleteStatus, incomplete) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{formId}/submit", nurse);
        await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/consent-forms/{formId}", nurse, new { data = MorseData(complete: true), signerKind = "Patient" });
        var (submittedStatus, submitted) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{formId}/submit", nurse);
        var (_, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-forms?status=PendingSignature", nurse);

        Assert.Equal(HttpStatusCode.Created, createdStatus);
        Assert.Matches("^PDT-\\d{4}-\\d{6}$", created.GetProperty("formNo").GetString()!);
        // Định nghĩa mẫu trả về không có thuộc tính trống (null/false), nhưng vẫn giữ điểm 0 của lựa chọn.
        var definition = created.GetProperty("definition");
        Assert.DoesNotContain(Descendants(definition), v => v.ValueKind is JsonValueKind.Null or JsonValueKind.False);
        Assert.Contains(Descendants(definition), v => v.ValueKind == JsonValueKind.Object
            && v.TryGetProperty("score", out var score) && score.GetInt32() == 0);
        Assert.Equal(40, draft.GetProperty("scores").GetProperty("morseTotal").GetProperty("total").GetInt32());
        Assert.Equal("medium", draft.GetProperty("scores").GetProperty("morseTotal").GetProperty("levelCode").GetString());
        Assert.True(draft.GetProperty("issues").TryGetProperty("measuresMedium", out _));
        Assert.Equal(HttpStatusCode.BadRequest, incompleteStatus);
        Assert.Equal("consent_forms.incomplete", incomplete.GetProperty("code").GetString());
        Assert.True(incomplete.GetProperty("errors").TryGetProperty("reassessAt", out _));
        Assert.Equal(HttpStatusCode.OK, submittedStatus);
        Assert.Equal("PendingSignature", submitted.GetProperty("status").GetString());
        Assert.False(submitted.GetProperty("actions").GetProperty("canEdit").GetBoolean());
        Assert.Equal(formId, list.GetProperty("items")[0].GetProperty("id").GetString());

        // Nội dung phiếu và thông tin đóng băng (có dữ liệu cá nhân) được mã hóa trong CSDL.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT DataEncrypted, SnapshotEncrypted FROM ConsentForms WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", Guid.Parse(formId!));
        await using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.StartsWith("v1:", reader.GetString(0), StringComparison.Ordinal);
            Assert.DoesNotContain("morse", reader.GetString(0), StringComparison.Ordinal);
            Assert.StartsWith("v1:", reader.GetString(1), StringComparison.Ordinal);
        }

        await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", nurse);
        using (var pdfRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/consent-forms/{formId}/pdf"))
        {
            pdfRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", nurse);
            using var pdf = await _client.SendAsync(pdfRequest);
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            var bytes = await pdf.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }

        await using var audit = new SqlCommand(
            "SELECT COUNT(*) FROM AuditLogs WHERE Action = 'ConsentForms.Viewed' AND EntityId = @id", connection);
        audit.Parameters.AddWithValue("@id", formId);
        Assert.Equal(1, (int)(await audit.ExecuteScalarAsync())!);

        // Quyết định 197: mở phiếu để chép thông tin ghi nhật ký riêng, không tính là một lần xem.
        var (copyStatus, copied) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}/copy-info", nurse);
        Assert.Equal(HttpStatusCode.OK, copyStatus);
        Assert.Equal(formId, copied.GetProperty("id").GetString());
        Assert.Equal("001085000001", copied.GetProperty("patient").GetProperty("citizenId").GetString());
        await using var actions = new SqlCommand(
            "SELECT Action, COUNT(*) FROM AuditLogs WHERE Action IN ('ConsentForms.Viewed', 'ConsentForms.CopyOpened') AND EntityId = @id GROUP BY Action ORDER BY Action",
            connection);
        actions.Parameters.AddWithValue("@id", formId);
        await using var counts = await actions.ExecuteReaderAsync();
        var byAction = new List<(string Action, int Count)>();
        while (await counts.ReadAsync())
        {
            byAction.Add((counts.GetString(0), counts.GetInt32(1)));
        }

        Assert.Equal([("ConsentForms.CopyOpened", 1), ("ConsentForms.Viewed", 1)], byAction);
    }

    [Fact]
    public async Task FormsOfAnotherDepartment_AreHidden_ExceptForHospitalWideRoles()
    {
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var nurse = await LoginDemoAsync("dieuduong.demo");
        var reporter = await LoginDemoAsync("baocao.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (createdStatus, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "CK-01") });
        Assert.True(createdStatus == HttpStatusCode.Created, created.ToString());
        var formId = created.GetProperty("id").GetString();

        var (nurseStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", nurse);
        var (nurseCopyStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}/copy-info", nurse);
        var (_, nurseList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-forms", nurse);
        var (reporterStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", reporter);
        var (reporterCreate, _) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", reporter, new { patientId, templateId = TemplateId(available, "CK-01") });

        Assert.Equal(HttpStatusCode.NotFound, nurseStatus);
        Assert.Equal(HttpStatusCode.NotFound, nurseCopyStatus);
        Assert.Equal(0, nurseList.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, reporterStatus);
        Assert.Equal(HttpStatusCode.Forbidden, reporterCreate);
    }

    /// <summary>
    /// Quyết định 41: quản trị gán thêm khoa cho tài khoản; đăng nhập lại thì tài khoản thấy phiếu của khoa thêm, khoa chính
    /// vẫn là khoa mặc định; khoa đang là khoa khác của ai đó thì không xóa được.
    /// </summary>
    [Fact]
    public async Task FormList_KeywordIsCitizenId_FindsThePatientsForms()
    {
        // Quét mã QR trên CCCD ở danh sách phiếu (quyết định 110): từ khóa là số CCCD (giả lập) ra phiếu của người bệnh đó.
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (_, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "CK-01") });
        var formId = created.GetProperty("id").GetString();

        var (status, found) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-forms?keyword=001085000001", receptionist);
        var (_, other) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-forms?keyword=001085009999", receptionist);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(found.GetProperty("items").EnumerateArray(), f => f.GetProperty("id").GetString() == formId);
        Assert.All(found.GetProperty("items").EnumerateArray(), f => Assert.Equal(patientId, f.GetProperty("patientId").GetString()));
        Assert.Equal(0, other.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task FormList_KeywordIsAName_MatchesEveryWord_InAnyOrder_WithOrWithoutAccents()
    {
        // Quyết định 116: tìm phiếu theo họ tên người bệnh (giả lập "Nguyễn Văn An (giả lập)"): mỗi chữ phải có trong họ tên,
        // không cần liền nhau, thứ tự nào cũng được, gõ có dấu hay không dấu, thừa khoảng trắng vẫn ra.
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (_, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "CK-01") });
        var formId = created.GetProperty("id").GetString();

        async Task<JsonElement> SearchAsync(string keyword)
        {
            var (status, page) = await _client.SendJsonAsync(
                HttpMethod.Get, $"/api/v1/consent-forms?pageSize=100&keyword={Uri.EscapeDataString(keyword)}", receptionist);
            Assert.True(status == HttpStatusCode.OK, page.ToString());
            return page;
        }

        foreach (var keyword in new[] { "Văn An", "an nguyen", "NGUYỄN   AN", "an Nguyễn văn" })
        {
            var found = await SearchAsync(keyword);
            Assert.Contains(found.GetProperty("items").EnumerateArray(), f => f.GetProperty("id").GetString() == formId);
            Assert.All(found.GetProperty("items").EnumerateArray(), f => Assert.Equal(patientId, f.GetProperty("patientId").GetString()));
        }

        // Chữ "nguyen" có trong họ tên này nhưng "binh" thì không: không ra phiếu của người bệnh này.
        var mixed = await SearchAsync("nguyen binh");
        Assert.DoesNotContain(mixed.GetProperty("items").EnumerateArray(), f => f.GetProperty("id").GetString() == formId);
    }

    [Fact]
    public async Task FormList_KeywordIsAFormNumberCopiedFromThePdf_FindsTheForm()
    {
        // Quyết định 130: dòng "Ký chung một lần cho N phiếu: …" của PDF in số phiếu bằng gạch nối không ngắt dòng U+2011. Số phiếu
        // chép từ đó (hay gõ bằng gạch ngang) vẫn ra đúng phiếu, như khi gõ bằng dấu "-".
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (_, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "CK-01") });
        var formId = created.GetProperty("id").GetString();
        var formNo = created.GetProperty("formNo").GetString()!;

        foreach (var keyword in new[] { formNo, formNo.Replace('-', '\u2011'), formNo.Replace('-', '\u2013') })
        {
            var (status, found) = await _client.SendJsonAsync(
                HttpMethod.Get, $"/api/v1/consent-forms?keyword={Uri.EscapeDataString(keyword)}", receptionist);
            Assert.True(status == HttpStatusCode.OK, found.ToString());
            Assert.Equal([formId], found.GetProperty("items").EnumerateArray().Select(f => f.GetProperty("id").GetString()));
        }
    }

    [Fact]
    public async Task FormList_Stage_SeparatesFormsAwaitingThePatient_FromFormsAwaitingTheHospital()
    {
        // Quyết định 117: lọc phiếu người bệnh đã ký xong mà bệnh viện chưa ký xác nhận (xác nhận, chọn lượt tiếp nhận ngay trên
        // danh sách) và phiếu người bệnh chưa ký; dòng phiếu cho biết phiếu đang chờ ai.
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var templateId = TemplateId(available, "QT-KNGT-BM02");

        async Task<string> SubmittedAsync()
        {
            var (_, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId });
            var id = created.GetProperty("id").GetString()!;
            await _client.SendJsonAsync(
                HttpMethod.Put, $"/api/v1/consent-forms/{id}", receptionist, new { data = new { careScheme = "nonInsurance" }, signerKind = "Patient" });
            var (submitted, body) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{id}/submit", receptionist);
            Assert.True(submitted == HttpStatusCode.OK, body.ToString());
            return id;
        }

        var awaitingPatient = await SubmittedAsync();
        var awaitingHospital = await SubmittedAsync();
        var form = $"/api/v1/consent-forms/{awaitingHospital}";
        var (_, session) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", receptionist);
        var (signedStatus, signed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!,
            new { image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.True(signedStatus == HttpStatusCode.OK, signed.ToString());

        async Task<List<JsonElement>> ListAsync(string filter)
        {
            var (status, page) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms?pageSize=100&{filter}", receptionist);
            Assert.True(status == HttpStatusCode.OK, page.ToString());
            return [.. page.GetProperty("items").EnumerateArray()];
        }

        static bool Is(JsonElement item, string id) => item.GetProperty("id").GetString() == id;

        var hospital = await ListAsync("stage=AwaitingHospital");
        var patient = await ListAsync("stage=AwaitingPatient");
        var pending = await ListAsync("status=PendingSignature");

        Assert.Contains(hospital, f => Is(f, awaitingHospital));
        Assert.DoesNotContain(hospital, f => Is(f, awaitingPatient));
        Assert.All(hospital, f => Assert.True(f.GetProperty("awaitingHospital").GetBoolean()));
        Assert.Contains(patient, f => Is(f, awaitingPatient));
        Assert.DoesNotContain(patient, f => Is(f, awaitingHospital));
        Assert.All(patient, f => Assert.False(f.GetProperty("awaitingHospital").GetBoolean()));
        // "Chờ ký" vẫn gồm cả hai.
        Assert.True(pending.Single(f => Is(f, awaitingHospital)).GetProperty("awaitingHospital").GetBoolean());
        Assert.False(pending.Single(f => Is(f, awaitingPatient)).GetProperty("awaitingHospital").GetBoolean());

        // Bệnh viện ký xác nhận hoàn tất thì phiếu ra khỏi lọc chờ bệnh viện.
        var (completedStatus, completed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/complete", receptionist, new { image = Convert.ToBase64String(TestPng.Signature()) });
        Assert.True(completedStatus == HttpStatusCode.OK, completed.ToString());
        Assert.DoesNotContain(await ListAsync("stage=AwaitingHospital"), f => Is(f, awaitingHospital));
        Assert.False((await ListAsync("status=Completed")).Single(f => Is(f, awaitingHospital)).GetProperty("awaitingHospital").GetBoolean());
    }

    [Fact]
    public async Task AccountWithSeveralDepartments_SeesFormsOfEachOfThem()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (_, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "CK-01") });
        var formId = created.GetProperty("id").GetString();
        var (_, departments) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/departments", admin);
        string DepartmentId(string code) =>
            departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
        var (_, extra) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/departments", admin, new { code = "THU", name = "Khoa Thử nghiệm (giả lập)" });
        var extraId = extra.GetProperty("id").GetString()!;

        var before = await LoginDemoAsync("dieuduong.demo");
        var (hiddenStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", before);
        Assert.Equal(HttpStatusCode.NotFound, hiddenStatus);

        var (_, users) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/users?keyword=dieuduong.demo", admin);
        var nurseId = users.GetProperty("items")[0].GetProperty("id").GetString();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var nurseRoleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "NURSE").GetProperty("id").GetString();
        var (updatedStatus, updated) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/users/{nurseId}", admin, new
        {
            fullName = "Điều dưỡng Demo",
            title = "Điều dưỡng",
            departmentId = DepartmentId("NOI"),
            roleIds = new[] { nurseRoleId },
            additionalDepartmentIds = new[] { DepartmentId("KKB"), extraId, DepartmentId("NOI") },
        });
        Assert.True(updatedStatus == HttpStatusCode.OK, updated.ToString());
        Assert.Equal(
            ["Khoa Khám bệnh", "Khoa Thử nghiệm (giả lập)"],
            updated.GetProperty("additionalDepartments").EnumerateArray().Select(d => d.GetProperty("name").GetString()));

        // Đăng nhập lại: token mang các khoa mới.
        var login = await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword);
        var after = login.AccessToken!;
        Assert.Equal(DepartmentId("NOI"), login.Body.GetProperty("user").GetProperty("departmentId").GetString());
        Assert.Equal(
            ["Khoa Nội tổng hợp", "Khoa Khám bệnh", "Khoa Thử nghiệm (giả lập)"],
            login.Body.GetProperty("user").GetProperty("departments").EnumerateArray().Select(d => d.GetProperty("name").GetString()));
        var (visibleStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", after);
        var (_, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-forms", after);
        Assert.Equal(HttpStatusCode.OK, visibleStatus);
        Assert.Contains(list.GetProperty("items").EnumerateArray(), f => f.GetProperty("id").GetString() == formId);

        // Danh sách người dùng lọc theo khoa khớp cả khoa khác, và hiện tên các khoa khác.
        var (_, byExtra) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/users?departmentId={extraId}", admin);
        var row = Assert.Single(byExtra.GetProperty("items").EnumerateArray());
        Assert.Equal("dieuduong.demo", row.GetProperty("userName").GetString());
        Assert.Equal(
            ["Khoa Khám bệnh", "Khoa Thử nghiệm (giả lập)"],
            row.GetProperty("additionalDepartmentNames").EnumerateArray().Select(n => n.GetString()));

        // Khoa đang là khoa khác của một tài khoản thì không xóa được (chỉ ngừng sử dụng).
        var (inUse, inUseProblem) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/departments/{extraId}", admin);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, inUse);
        Assert.Equal("departments.in_use", inUseProblem.GetProperty("code").GetString());

        // Bỏ khoa khác: đăng nhập lại thì không còn thấy phiếu.
        var (removedStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/users/{nurseId}", admin, new
        {
            fullName = "Điều dưỡng Demo",
            title = "Điều dưỡng",
            departmentId = DepartmentId("NOI"),
            roleIds = new[] { nurseRoleId },
        });
        Assert.Equal(HttpStatusCode.OK, removedStatus);
        var again = await LoginDemoAsync("dieuduong.demo");
        var (hiddenAgain, _) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", again);
        Assert.Equal(HttpStatusCode.NotFound, hiddenAgain);
        var (deleted, _) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/departments/{extraId}", admin);
        Assert.Equal(HttpStatusCode.NoContent, deleted);
    }

    [Fact]
    public async Task HospitalInsuranceConsent_IsSignedWithoutAgreeOrRefuse_AndCompletedByReception()
    {
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (createdStatus, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "QT-KNGT-BM02") });
        Assert.True(createdStatus == HttpStatusCode.Created, created.ToString());
        Assert.Equal("none", created.GetProperty("definition").GetProperty("signatures").GetProperty("decision").GetString());
        var form = $"/api/v1/consent-forms/{created.GetProperty("id").GetString()}";
        await _client.SendJsonAsync(HttpMethod.Put, form, receptionist, new { data = new { careScheme = "nonInsurance" }, signerKind = "Patient" });
        var (submittedStatus, submitted) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/submit", receptionist);
        Assert.True(submittedStatus == HttpStatusCode.OK, submitted.ToString());

        var (_, session) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", receptionist);
        // Mẫu thật bắt buộc lời xác nhận của người ký.
        var (noStatementStatus, noStatement) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!,
            new { image = Convert.ToBase64String(TestPng.Signature()) });
        Assert.Equal(HttpStatusCode.BadRequest, noStatementStatus);
        Assert.True(noStatement.GetProperty("errors").TryGetProperty("statement", out _));
        var (signedStatus, signed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!,
            new { image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        var (completedStatus, completed) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", receptionist, new { image = Convert.ToBase64String(TestPng.Signature()) });

        Assert.True(signedStatus == HttpStatusCode.OK, signed.ToString());
        Assert.True(completedStatus == HttpStatusCode.OK, completed.ToString());
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.True(
            !completed.TryGetProperty("decision", out var decision) || decision.ValueKind == JsonValueKind.Null,
            completed.ToString());
    }

    [Fact]
    public async Task PortalConsultation_ConsultantConfirmsStep_ThenOnlyAWardNurseMayComplete()
    {
        // Phiên bản phiếu tư vấn có bước trung gian "người tư vấn" (bản mặc định theo bản giấy chỉ một người ký).
        await _client.PublishPortalConsultationWithConsultantStepAsync(await LoginDemoAsync("mauphieu.demo"));
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var patientId = await DemoPatientIdAsync(receptionist);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var (_, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId = TemplateId(available, "TUVAN-CONGTT") });
        var formId = created.GetProperty("id").GetString()!;
        var form = $"/api/v1/consent-forms/{formId}";
        await _client.SendJsonAsync(HttpMethod.Post, $"{form}/submit", receptionist);
        var (_, session) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", receptionist);
        var (signedStatus, signed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!,
            new { decision = "Agreed", image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.True(signedStatus == HttpStatusCode.OK, signed.ToString());

        var (completeTooEarly, early) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", receptionist, new { image = Convert.ToBase64String(TestPng.Signature()) });
        var (stepStatus, afterStep) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/confirm-step", receptionist, new { stepKey = "consultant", image = Convert.ToBase64String(TestPng.Signature()) });
        var (againStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/confirm-step", receptionist, new { stepKey = "consultant", image = Convert.ToBase64String(TestPng.Signature()) });
        var (completeWrongRole, wrongRole) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", receptionist, new { image = Convert.ToBase64String(TestPng.Signature()) });

        Assert.Equal(HttpStatusCode.Conflict, completeTooEarly);
        Assert.Contains("Người tư vấn", early.GetProperty("title").GetString()!, StringComparison.Ordinal);
        Assert.True(stepStatus == HttpStatusCode.OK, afterStep.ToString());
        var step = afterStep.GetProperty("steps")[0];
        Assert.Equal("consultant", step.GetProperty("key").GetString());
        Assert.Equal("Tiếp đón Demo", step.GetProperty("confirmation").GetProperty("signerName").GetString());
        Assert.False(afterStep.GetProperty("actions").GetProperty("canConfirm").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, againStatus);
        Assert.Equal(HttpStatusCode.Forbidden, completeWrongRole);
        Assert.Equal("consent_forms.signer_role_required", wrongRole.GetProperty("code").GetString());

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT Role, StepKey FROM ConsentSignatures WHERE FormId = @id AND StepKey IS NOT NULL", connection);
        command.Parameters.AddWithValue("@id", Guid.Parse(formId));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("Staff", reader.GetString(0));
        Assert.Equal("consultant", reader.GetString(1));
    }

    [Fact]
    public async Task HandwrittenSigning_OnATablet_CompletesWithAStoredHashedPdf_ThenRevokeAndReplace()
    {
        var nurse = await LoginDemoAsync("dieuduong.demo");
        var head = await LoginDemoAsync("truongkhoa.demo");
        var patientId = await DemoPatientIdAsync(nurse);
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", nurse);
        var (_, created) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId = TemplateId(available, "TN-01") });
        var formId = created.GetProperty("id").GetString()!;
        var form = $"/api/v1/consent-forms/{formId}";
        await _client.SendJsonAsync(HttpMethod.Put, form, nurse, new { data = MorseData(complete: true), signerKind = "Patient" });
        var (submittedStatus, _) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/submit", nurse);
        Assert.Equal(HttpStatusCode.OK, submittedStatus);

        // Mở phiên ký: token phiên ký chỉ dùng để người bệnh ký đúng phiếu này.
        var (sessionStatus, session) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", nurse);
        Assert.Equal(HttpStatusCode.OK, sessionStatus);
        var signingToken = session.GetProperty("token").GetString()!;
        var (listWithSigningToken, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-forms", signingToken);
        var (pdfWithSigningToken, _) = await _client.SendJsonAsync(HttpMethod.Get, $"{form}/pdf", signingToken);
        var (signWithLoginToken, _) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", nurse, new { decision = "Agreed", image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.Equal(HttpStatusCode.Unauthorized, listWithSigningToken);
        Assert.Equal(HttpStatusCode.Unauthorized, pdfWithSigningToken);
        Assert.Equal(HttpStatusCode.Unauthorized, signWithLoginToken);

        // Khung ký trống bị từ chối (422); ký thật thì được nhận đúng một lần.
        var (blankStatus, blank) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken, new { decision = "Agreed", image = Convert.ToBase64String(TestPng.Blank()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        var (signedStatus, signed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken, new { decision = "Agreed", image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        var (againStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken, new { decision = "Refused", image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blankStatus);
        Assert.Equal("consent_forms.signature_blank", blank.GetProperty("code").GetString());
        Assert.True(signedStatus == HttpStatusCode.OK, signed.ToString());
        Assert.Equal(HttpStatusCode.Conflict, againStatus);

        // Phía bệnh viện (điều dưỡng: vai trò xác nhận của TN-01) xác nhận bằng tài khoản → hoàn tất.
        var (completedStatus, completed) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", nurse, new { image = Convert.ToBase64String(TestPng.Signature()) });
        Assert.True(completedStatus == HttpStatusCode.OK, completed.ToString());
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.Equal("Agreed", completed.GetProperty("decision").GetString());
        Assert.Equal(2, completed.GetProperty("signatures").GetArrayLength());
        var sha256 = completed.GetProperty("signedPdfSha256").GetString()!;

        // PDF tải về đúng là file đã lưu (khớp SHA-256); file trên đĩa được mã hóa.
        using (var pdfRequest = new HttpRequestMessage(HttpMethod.Get, $"{form}/pdf"))
        {
            pdfRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", nurse);
            using var pdf = await _client.SendAsync(pdfRequest);
            var bytes = await pdf.Content.ReadAsByteArrayAsync();
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal(sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        }

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using (var command = new SqlCommand(
            "SELECT f.SignedPdfKey, f.SignedPdfSha256, s.ImagePngEncrypted FROM ConsentForms f " +
            "JOIN ConsentSignatures s ON s.FormId = f.Id AND s.Method = 'Handwritten' WHERE f.Id = @id", connection))
        {
            command.Parameters.AddWithValue("@id", Guid.Parse(formId));
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            var file = Path.Combine(_factory.DocumentsPath, reader.GetString(0).Replace('/', Path.DirectorySeparatorChar));
            Assert.Equal(sha256, reader.GetString(1));
            Assert.StartsWith("v1:", reader.GetString(2), StringComparison.Ordinal);
            var onDisk = System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(file));
            Assert.StartsWith("CDOC", onDisk, StringComparison.Ordinal);
            Assert.DoesNotContain("%PDF", onDisk, StringComparison.Ordinal);
        }

        // Phiếu hoàn tất không sửa được; điều dưỡng không có quyền thu hồi; trưởng khoa thu hồi phải có lý do.
        var (editStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, form, nurse, new { data = MorseData(complete: true), signerKind = "Patient" });
        var (nurseRevoke, _) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/revoke", nurse, new { reason = "Ghi sai thông tin" });
        var (noReason, _) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/revoke", head, new { reason = "" });
        var (revokedStatus, revoked) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/revoke", head, new { reason = "Ghi sai thông tin" });
        Assert.Equal(HttpStatusCode.Conflict, editStatus);
        Assert.Equal(HttpStatusCode.Forbidden, nurseRevoke);
        Assert.Equal(HttpStatusCode.BadRequest, noReason);
        Assert.Equal("Revoked", revoked.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, revokedStatus);

        // Lập phiếu thay thế tham chiếu phiếu cũ.
        var (replacementStatus, replacement) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId = TemplateId(available, "TN-01"), replacesFormId = formId });
        Assert.True(replacementStatus == HttpStatusCode.Created, replacement.ToString());
        Assert.Equal(formId, replacement.GetProperty("replacesForm").GetProperty("id").GetString());

        await using var audit = new SqlCommand(
            "SELECT COUNT(DISTINCT Action) FROM AuditLogs WHERE EntityId = @id AND Action IN " +
            "('ConsentForms.SigningStarted', 'ConsentForms.PatientSigned', 'ConsentForms.Completed', 'ConsentForms.Revoked')", connection);
        audit.Parameters.AddWithValue("@id", formId);
        Assert.Equal(4, (int)(await audit.ExecuteScalarAsync())!);
    }
}
