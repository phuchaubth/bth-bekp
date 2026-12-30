using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Consent.Api.Background;
using Consent.Api.Infrastructure;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Application.OutpatientAssessments;
using Consent.Infrastructure.PatientSource;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Phiếu sàng lọc và nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137) qua API thật với SQL Server thật: lập theo lượt
/// tiếp nhận (API thông tin người bệnh giả lập), mỗi lượt một phiếu, kế thừa phiếu lần trước, ký hoàn tất, mở lại, in PDF, phân
/// quyền. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OutpatientAssessmentsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/outpatient-assessments";
    private readonly EncounterApiTests.FakeEncounterApi _api = new();
    private readonly StubExaminations _examinations = new();
    private DatabaseApiFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new DatabaseApiFactory(
            sql,
            new Dictionary<string, string?>
            {
                ["PatientSource:Provider"] = "Api",
                ["PatientSource:BaseUrl"] = "https://thongtinbn.gia-lap.local/",
                ["PatientSource:ApiKey"] = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001",
            },
            services =>
            {
                services.Replace(ServiceDescriptor.Singleton(new PatientSourceHttp(_api)));
                services.Replace(ServiceDescriptor.Singleton<IExaminationSource>(_examinations));
                // Test tự gọi việc báo bác sĩ, không để tiến trình nền thật chạy xen vào.
                services.Remove(services.Single(d => d.ImplementationType == typeof(ExaminationAlertWorker)));
            });
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static string Image() => Convert.ToBase64String(TestPng.Signature());

    private async Task<string> LoginAsync(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<JsonElement> RefusedAsync(HttpStatusCode expected, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, problem) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == expected, $"{method} {path}: {(int)status} {problem}");
        return problem;
    }

    private async Task SwitchEncountersAsync(bool enabled)
    {
        var admin = await _client.LoginAsAdministratorAsync();
        await OkAsync(HttpMethod.Put, "/api/v1/settings/encounters", admin, new { enabled });
    }

    /// <summary>Người bệnh demo (CCCD giả lập 001085000001): điều dưỡng tìm bằng đủ số CCCD.</summary>
    private async Task<string> PatientIdAsync(string token) =>
        (await OkAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", token)).GetProperty("items")[0].GetProperty("id").GetString()!;

    internal static object Complete(string weight = "55") => new
    {
        fallUnsteady = "no",
        fallHistory = "no",
        fallWorried = "no",
        infectionSymptoms = "no",
        visitReason = "followUp",
        allergies = "yes",
        allergiesDetail = "Dị ứng thuốc X (giả lập)",
        mentalStatusAppropriate = "no",
        barrierLanguage = "no",
        barrierCognitive = "no",
        barrierSensory = "no",
        barrierReligious = "no",
        barrierCultural = "no",
        barrierMobility = "no",
        livingStatus = "withFamily",
        currentPain = "no",
        height = "160",
        weight,
        nutritionGroup = "adult",
        adultWeightLossScore = "below5",
        adultAcuteIllnessScore = "no",
        nurseEduFall = "provided",
        nurseEduWound = "notNeeded",
    };

    /// <summary>HIS giả lập cho giờ khám: nhớ các số tiếp nhận đã được hỏi.</summary>
    private sealed class StubExaminations : IExaminationSource
    {
        public Dictionary<string, (DateTime StartedAt, string DoctorCode)> Started { get; } = [];

        public List<string> Asked { get; } = [];

        public bool Fails { get; set; }

        public bool IsAvailable => true;

        public Task<IReadOnlyList<ExternalExamination>?> FindAsync(IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken)
        {
            Asked.AddRange(encounterNos);
            return Task.FromResult<IReadOnlyList<ExternalExamination>?>(Fails
                ? null
                : [.. encounterNos.Where(Started.ContainsKey).Select(n => new ExternalExamination(n, Started[n].StartedAt, Started[n].DoctorCode, "BS trên HIS (giả lập)"))]);
        }
    }

    [Fact]
    public async Task DoctorWithoutAForm_IsToldOnce_ThroughTheChat_ByHisCode()
    {
        await SwitchEncountersAsync(true);
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = await LoginAsync("dieuduong.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var patientId = await PatientIdAsync(nurse);
        var numbers = (await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse)).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("encounterNo").GetString()!).ToList();
        foreach (var number in numbers)
        {
            await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo = number });
        }

        const string settings = "/api/v1/settings/examination-alerts";
        // Mặc định tắt: không hỏi HIS.
        Assert.False((await OkAsync(HttpMethod.Get, settings, admin)).GetProperty("settings").GetProperty("enabled").GetBoolean());
        await RunAsync();
        Assert.Empty(_examinations.Asked);
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, settings, doctor);
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", admin, new { enabled = true, retentionDays = 90 });
        await OkAsync(HttpMethod.Put, settings, admin, new { enabled = true, waitMinutes = 5, pollMinutes = 2, start = "00:00", end = "23:59" });

        // Lượt đầu mới khám 2 phút: chưa báo. Lượt sau khám 10 phút, mã bác sĩ chưa khai: ghi vào danh sách cần khai.
        var local = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime;
        _examinations.Started[numbers[0]] = (local.AddMinutes(-2), "BS-GL-01");
        _examinations.Started[numbers[1]] = (local.AddMinutes(-10), "BS-GL-02");
        await RunAsync();
        Assert.Equal(numbers.Order(StringComparer.Ordinal), _examinations.Asked.Order(StringComparer.Ordinal));
        var unmatched = Assert.Single((await OkAsync(HttpMethod.Get, settings, admin)).GetProperty("unmatchedDoctors").EnumerateArray());
        Assert.Equal(("BS-GL-02", 1), (unmatched.GetProperty("code").GetString(), unmatched.GetProperty("count").GetInt32()));

        // Khai mã HIS (không phân biệt hoa thường), mỗi mã một tài khoản.
        await SetHisCodeAsync(admin, "bacsi.demo", " bs-gl-01 ");
        var refused = await SetHisCodeAsync(admin, "dieuduong.demo", "BS-GL-01", HttpStatusCode.BadRequest);
        Assert.True(refused.GetProperty("errors").TryGetProperty("hisCode", out _), refused.ToString());

        // Tới hạn: nhắn đúng bác sĩ một lần, chỉ hỏi lượt còn chờ, tin không có tên người bệnh và không tự chuyển.
        _examinations.Started[numbers[0]] = (local.AddMinutes(-6), "BS-GL-01");
        _examinations.Asked.Clear();
        await RunAsync();
        await RunAsync();
        Assert.Equal([numbers[0]], _examinations.Asked);
        var row = Assert.Single((await OkAsync(HttpMethod.Get, "/api/v1/chat/conversations", doctor)).EnumerateArray(), c => c.GetProperty("unread").GetInt32() > 0);
        var thread = await OkAsync(HttpMethod.Get, $"/api/v1/chat/conversations/{row.GetProperty("id").GetString()}/messages", doctor);
        var message = Assert.Single(thread.GetProperty("messages").EnumerateArray());
        Assert.Contains($"lượt tiếp nhận {numbers[0]}", message.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.False(message.GetProperty("priority").GetBoolean());
        Assert.Equal((patientId, false), (message.GetProperty("examination").GetProperty("patientId").GetString(), message.GetProperty("examination").GetProperty("done").GetBoolean()));
        using (var scope = _factory.Services.CreateScope())
        {
            var chat = scope.ServiceProvider.GetRequiredService<Application.Chat.IChatRepository>();
            var (from, to) = (DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(1));
            Assert.Empty(await chat.ListUnreadPriorityAsync(from, to, CancellationToken.None));
            Assert.Empty(await chat.ListWaitingPriorityAsync(from, to, CancellationToken.None));
        }

        // Bác sĩ lập phiếu: tin ghi đã có phiếu.
        await OkAsync(HttpMethod.Post, Base, doctor, new { patientId, encounterNo = numbers[0], kind = "Doctor" });
        thread = await OkAsync(HttpMethod.Get, $"/api/v1/chat/conversations/{row.GetProperty("id").GetString()}/messages", doctor);
        Assert.True(thread.GetProperty("messages")[0].GetProperty("examination").GetProperty("done").GetBoolean());
    }

    /// <summary>Nhắc điều dưỡng (quyết định 184): lượt đã đăng ký khám mà chưa có phiếu, rồi phiếu đã lập mà chưa ký.</summary>
    [Fact]
    public async Task Nurse_IsRemindedOnce_AboutAMissingForm_ThenAnUnsignedOne()
    {
        await SwitchEncountersAsync(true);
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = await LoginAsync("dieuduong.demo");
        var reception = await LoginAsync("tiepdon.demo");
        var patientId = await PatientIdAsync(nurse);
        const string settings = "/api/v1/settings/nurse-assessment-alerts";
        static object Config(bool unsigned, bool missing, string to = "Nurses") => new
        {
            unsignedEnabled = unsigned, unsignedMinutes = 10, missingEnabled = missing, missingMinutes = 10, missingTo = to, start = "00:00", end = "23:59",
        };
        var initial = (await OkAsync(HttpMethod.Get, settings, admin)).GetProperty("settings");
        Assert.False(initial.GetProperty("unsignedEnabled").GetBoolean() || initial.GetProperty("missingEnabled").GetBoolean());
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, settings, nurse);
        await OkAsync(HttpMethod.Put, "/api/v1/settings/chat", admin, new { enabled = true, retentionDays = 90 });

        // Phiếu đăng ký khám bệnh ký hoàn tất, gắn lượt tiếp nhận đầu tiên, ở khoa của điều dưỡng.
        var available = await OkAsync(HttpMethod.Get, "/api/v1/consent-templates/available", reception);
        var templateId = available.EnumerateArray().Single(t => t.GetProperty("templateCode").GetString() == "QT-KNGT-BM03").GetProperty("templateId").GetString();
        var formId = (await OkAsync(HttpMethod.Post, "/api/v1/consent-forms", reception, new { patientId, templateId })).GetProperty("id").GetString();
        var form = $"/api/v1/consent-forms/{formId}";
        await OkAsync(HttpMethod.Put, form, reception, new
        {
            data = new
            {
                ethnicity = "Kinh", educationLevel = "12/12", occupation = "Nhân viên văn phòng", nationality = "vietnam", religion = "none",
                permanentAddress = "Số 9 Đường Thử Nghiệm, Phường Mẫu", contactPhone = "0900000125", examType = "onDemandInsurance",
            },
            signerKind = "Patient",
        });
        await OkAsync(HttpMethod.Post, $"{form}/submit", reception);
        var session = await OkAsync(HttpMethod.Post, $"{form}/signing-session", reception);
        await OkAsync(HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!, new { image = Image(), statement = "Tôi đã nghe, hiểu và đồng ý", choices = new { examType = "onDemandInsurance" } });
        var encounters = (await OkAsync(HttpMethod.Get, $"{form}/encounters", reception));
        var number = encounters.GetProperty("items")[0].GetProperty("encounterNo").GetString()!;
        await OkAsync(HttpMethod.Post, $"{form}/complete", reception, new { image = Image(), encounterNo = number, encounterDate = encounters.GetProperty("from").GetString() });
        await ExecuteAsync($"UPDATE ConsentForms SET DepartmentId = (SELECT DepartmentId FROM Users WHERE UserName = 'dieuduong.demo') WHERE Id = '{formId}'");

        // Mặc định tắt, rồi chưa tới 10 phút: chưa nhắc.
        await RunNurseAsync();
        await OkAsync(HttpMethod.Put, settings, admin, Config(unsigned: true, missing: true));
        await RunNurseAsync();
        Assert.Empty(await RemindersAsync(nurse));

        await ExecuteAsync($"UPDATE ConsentForms SET CompletedAtUtc = DATEADD(MINUTE, -15, CompletedAtUtc) WHERE Id = '{formId}'");
        await RunNurseAsync();
        await RunNurseAsync();
        var missing = Assert.Single(await RemindersAsync(nurse));
        Assert.Contains($"lượt tiếp nhận {number}", missing.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal(("NurseMissing", false), Task(missing));

        // Lập phiếu: tin cũ ghi đã xong. Quá 10 phút chưa ký thì nhắc người lập, tin đứng tên Trưởng khoa.
        var created = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo = number });
        Assert.Equal(("NurseMissing", true), Task(Assert.Single(await RemindersAsync(nurse))));
        await RunNurseAsync();
        Assert.Single(await RemindersAsync(nurse));
        await ExecuteAsync("UPDATE OutpatientAssessments SET CreatedAtUtc = DATEADD(MINUTE, -15, CreatedAtUtc)");
        await RunNurseAsync();
        await RunNurseAsync();
        var unsigned = Assert.Single(await RemindersAsync(nurse), m => Task(m).Name == "NurseUnsigned");
        Assert.Contains(created.GetProperty("number").GetString()!, unsigned.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal(created.GetProperty("id").GetString(), unsigned.GetProperty("examination").GetProperty("assessmentId").GetString());
        Assert.Equal(2, (await RemindersAsync(nurse)).Count);

        static (string? Name, bool Done) Task(JsonElement message) =>
            (message.GetProperty("examination").GetProperty("task").GetString(), message.GetProperty("examination").GetProperty("done").GetBoolean());
    }

    private async Task<List<JsonElement>> RemindersAsync(string token)
    {
        List<JsonElement> found = [];
        foreach (var row in (await OkAsync(HttpMethod.Get, "/api/v1/chat/conversations", token)).EnumerateArray())
        {
            var thread = await OkAsync(HttpMethod.Get, $"/api/v1/chat/conversations/{row.GetProperty("id").GetString()}/messages", token);
            found.AddRange(thread.GetProperty("messages").EnumerateArray().Where(m => m.GetProperty("examination").ValueKind == JsonValueKind.Object));
        }

        return found;
    }

    private async Task RunNurseAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<NurseAssessmentAlerts>().RunAsync(CancellationToken.None);
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Chạy một lần với bộ đếm mới, như đã tới lần hỏi kế tiếp.</summary>
    private async Task RunAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await ActivatorUtilities.CreateInstance<ExaminationAlerts>(scope.ServiceProvider, new ExaminationAlertState()).RunAsync(CancellationToken.None);
    }

    private async Task<JsonElement> SetHisCodeAsync(string admin, string userName, string code, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var found = (await OkAsync(HttpMethod.Get, $"/api/v1/users?keyword={userName}", admin)).GetProperty("items").EnumerateArray()
            .Single(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetString();
        var user = await OkAsync(HttpMethod.Get, $"/api/v1/users/{found}", admin);
        var body = new
        {
            fullName = user.GetProperty("fullName").GetString(),
            title = user.GetProperty("title").GetString(),
            departmentId = user.GetProperty("departmentId").GetString(),
            roleIds = user.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToList(),
            hisCode = code,
        };
        return expected == HttpStatusCode.OK
            ? await OkAsync(HttpMethod.Put, $"/api/v1/users/{found}", admin, body)
            : await RefusedAsync(expected, HttpMethod.Put, $"/api/v1/users/{found}", admin, body);
    }

    [Fact]
    public async Task Nurse_CreatesPerEncounter_Completes_NextFormInherits_AndRolesAreEnforced()
    {
        await SwitchEncountersAsync(true);
        var nurse = await LoginAsync("dieuduong.demo");
        var patientId = await PatientIdAsync(nurse);
        var context = await OkAsync(HttpMethod.Get, $"{Base}/context", nurse);
        Assert.True(context.GetProperty("canRecord").GetBoolean());
        Assert.True(context.GetProperty("encountersRequired").GetBoolean());

        // Lượt tiếp nhận trong ngày của người bệnh, đọc qua API thông tin người bệnh.
        var encounters = await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse);
        Assert.Equal("found", encounters.GetProperty("status").GetString());
        var numbers = encounters.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("encounterNo").GetString()!).ToList();
        Assert.Equal(2, numbers.Count);

        // Nhắc bước trước (quyết định 179): chưa có phiếu đăng ký khám bệnh, rồi có phiếu nhưng người bệnh chưa ký.
        async Task<JsonElement> StepAsync() => Assert.Single(
            (await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse)).GetProperty("items")[0]
                .GetProperty("priorSteps").EnumerateArray());
        Assert.Equal("RegistrationMissing", (await StepAsync()).GetProperty("issue").GetString());
        var reception = await LoginAsync("tiepdon.demo");
        var available = await OkAsync(HttpMethod.Get, "/api/v1/consent-templates/available", reception);
        var templateId = available.EnumerateArray().Single(t => t.GetProperty("templateCode").GetString() == "QT-KNGT-BM03").GetProperty("templateId").GetString();
        var registration = await OkAsync(HttpMethod.Post, "/api/v1/consent-forms", reception, new { patientId, templateId });
        var step = await StepAsync();
        Assert.Equal("RegistrationUnsigned", step.GetProperty("issue").GetString());
        Assert.Equal(registration.GetProperty("formNo").GetString(), step.GetProperty("number").GetString());

        // Tổng quan theo mốc thời gian (quyết định 180).
        const string timeline = "/api/v1/dashboard/outpatient-timeline";
        var waiting = await OkAsync(HttpMethod.Get, $"{timeline}?kind=Registration&days=7", reception);
        Assert.Contains(waiting.GetProperty("items").EnumerateArray(), i => i.GetProperty("number").GetString() == registration.GetProperty("formNo").GetString());
        Assert.True(waiting.GetProperty("steps")[1].GetProperty("waiting").GetInt32() >= 1);
        Assert.Equal(2, (await OkAsync(HttpMethod.Get, $"{timeline}?kind=Nurse", nurse)).GetProperty("steps").GetArrayLength());
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{timeline}?kind=Doctor", reception);

        // Không chọn lượt: không lập được, dù có ghi lý do (HIS đang tra được).
        var missing = await RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, Base, nurse, new { patientId, noEncounterReason = "Cần nhận định gấp" });
        Assert.True(missing.GetProperty("errors").TryGetProperty("encounterNo", out _), missing.ToString());

        var created = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo = numbers[1] });
        var id = created.GetProperty("id").GetString()!;
        Assert.StartsWith("NDNT-", created.GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.Equal("Draft", created.GetProperty("status").GetString());
        Assert.Equal(numbers[1], created.GetProperty("encounterNo").GetString());
        Assert.Equal("adult", created.GetProperty("data").GetProperty("nutritionGroup").GetString());
        Assert.True(created.GetProperty("definition").GetProperty("sections").GetArrayLength() >= 4);

        // Mỗi lượt một phiếu (kiểm tra trước và chỉ mục duy nhất trên SQL Server).
        var taken = await RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Post, Base, nurse, new { patientId, encounterNo = numbers[1] });
        Assert.Equal("assessments.encounter_taken", taken.GetProperty("code").GetString());

        // Lưu nháp thiếu thì được; hoàn tất thiếu thì bị từ chối kèm trường còn thiếu.
        var saved = await OkAsync(HttpMethod.Put, $"{Base}/{id}", nurse, new { data = new { height = "160", weight = "55" } });
        Assert.Equal("21,5", saved.GetProperty("data").GetProperty("bmi").GetString());
        var incomplete = await RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Base}/{id}/complete", nurse, new { image = Image() });
        Assert.Equal("assessments.incomplete", incomplete.GetProperty("code").GetString());
        Assert.True(incomplete.GetProperty("errors").TryGetProperty("fallUnsteady", out _));

        var done = await OkAsync(HttpMethod.Post, $"{Base}/{id}/complete", nurse, new { data = Complete(), image = Image() });
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.Equal("Điều dưỡng Demo", done.GetProperty("completedByName").GetString());
        Assert.False(done.GetProperty("actions").GetProperty("canEdit").GetBoolean());
        await RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Put, $"{Base}/{id}", nurse, new { data = Complete("60") });
        await RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Delete, $"{Base}/{id}", nurse);

        // Đọc lại từ SQL Server (nội dung và chữ ký mã hóa khi lưu) rồi in PDF.
        var reread = await OkAsync(HttpMethod.Get, $"{Base}/{id}", nurse);
        Assert.Equal("Dị ứng thuốc X (giả lập)", reread.GetProperty("data").GetProperty("allergiesDetail").GetString());
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/{id}/pdf"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nurse);
            using var pdf = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            Assert.True(pdf.Headers.CacheControl!.NoStore);
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]), StringComparison.Ordinal);
        }

        // Phiếu của lượt sau được điền sẵn mục ít thay đổi; câu Có/Không chọn sẵn "Không"; mục khác để trống.
        var next = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo = numbers[0] });
        var nextId = next.GetProperty("id").GetString()!;
        Assert.Equal("yes", next.GetProperty("data").GetProperty("allergies").GetString());
        Assert.Equal("160", next.GetProperty("data").GetProperty("height").GetString());
        Assert.False(next.GetProperty("data").TryGetProperty("weight", out _));
        Assert.Equal("no", next.GetProperty("data").GetProperty("fallUnsteady").GetString());
        Assert.False(next.GetProperty("data").TryGetProperty("mentalStatusAppropriate", out _));
        Assert.Equal("notNeeded", next.GetProperty("data").GetProperty("nurseEduWound").GetString());
        Assert.Equal(done.GetProperty("number").GetString(), next.GetProperty("inherited").GetProperty("number").GetString());

        // Danh sách lượt cho biết lượt nào đã có phiếu; danh sách phiếu tìm theo số phiếu.
        var again = await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse);
        Assert.All(again.GetProperty("items").EnumerateArray(), i => Assert.NotNull(i.GetProperty("assessmentNumber").GetString()));
        var list = await OkAsync(HttpMethod.Get, $"{Base}?status=Completed", nurse);
        Assert.Contains(list.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetString() == id);

        // Mở lại kèm lý do rồi ký lại; phiếu nháp lập nhầm thì xóa được.
        await RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Base}/{id}/reopen", nurse, new { reason = "ab" });
        var reopened = await OkAsync(HttpMethod.Post, $"{Base}/{id}/reopen", nurse, new { reason = "Ghi nhầm cân nặng" });
        Assert.Equal("Draft", reopened.GetProperty("status").GetString());
        var resigned = await OkAsync(HttpMethod.Post, $"{Base}/{id}/complete", nurse, new { data = Complete("56"), image = Image() });
        Assert.Equal("56", resigned.GetProperty("data").GetProperty("weight").GetString());
        await OkAsync(HttpMethod.Delete, $"{Base}/{nextId}", nurse);
        await RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Base}/{nextId}", nurse);

        // Bác sĩ cùng khoa: chỉ xem, in. Tiếp đón (không có quyền): bị từ chối. Tài khoản đơn vị gửi mẫu: bị chặn từ ngoài.
        var doctor = await LoginAsync("bacsi.demo");
        Assert.Equal("Completed", (await OkAsync(HttpMethod.Get, $"{Base}/{id}", doctor)).GetProperty("status").GetString());
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Base, doctor, new { patientId, encounterNo = numbers[0] });
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Base}/{id}/reopen", doctor, new { reason = "Bác sĩ muốn sửa" });
        var receptionist = await LoginAsync("tiepdon.demo");
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Base, receptionist);
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{Base}/{id}", receptionist);
        var unit = await LoginAsync("donvi.demo");
        var blocked = await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{Base}/context", unit);
        Assert.Equal(SampleUnitAccessMiddleware.ErrorCode, blocked.GetProperty("code").GetString());
        await RefusedAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, Base, "token-khong-hop-le");

        await SwitchEncountersAsync(false);
    }

    /// <summary>Quyết định 165: phiếu dành cho bác sĩ, vai trò Bác sĩ được migration cấp quyền, mỗi lượt một phiếu mỗi loại.</summary>
    [Fact]
    public async Task Doctor_FormIsPrefilledFromTheNurseForm_OnePerEncounter_AndRolesAreSeparated()
    {
        await SwitchEncountersAsync(false);
        var nurse = await LoginAsync("dieuduong.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var patientId = await PatientIdAsync(nurse);
        Assert.True((await OkAsync(HttpMethod.Get, $"{Base}/context", doctor)).GetProperty("canRecordDoctor").GetBoolean());
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Base, nurse, new { patientId, kind = "Doctor" });

        // Điều dưỡng ký trong ngày, BMI 15,6: phiếu bác sĩ điền sẵn mức rất cao.
        var nurseId = (await OkAsync(HttpMethod.Post, Base, nurse, new { patientId })).GetProperty("id").GetString()!;
        await OkAsync(HttpMethod.Post, $"{Base}/{nurseId}/complete", nurse, new { data = Complete("40"), image = Image() });
        var created = await OkAsync(HttpMethod.Post, Base, doctor, new { patientId, kind = "Doctor" });
        var id = created.GetProperty("id").GetString()!;
        Assert.StartsWith("NDBS-", created.GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.Equal("Doctor", created.GetProperty("kind").GetString());
        Assert.Equal("veryHigh", created.GetProperty("data").GetProperty("adultNutritionLevel").GetString());
        Assert.Equal(nurseId, created.GetProperty("nurseForm").GetProperty("id").GetString());

        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Base}/{id}/complete", nurse, new { image = Image() });
        var done = await OkAsync(HttpMethod.Post, $"{Base}/{id}/complete", doctor, new { image = Image() });
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/{id}/pdf"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", doctor);
            using var pdf = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        }

        var doctorForms = (await OkAsync(HttpMethod.Get, $"{Base}?kind=Doctor", doctor)).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(doctorForms, i => i.GetProperty("id").GetString() == id);
        Assert.All(doctorForms, i => Assert.Equal("Doctor", i.GetProperty("kind").GetString()));

        // Cùng một lượt: điều dưỡng và bác sĩ mỗi bên một phiếu (chỉ mục duy nhất trên SQL Server gồm loại phiếu), phiếu thứ hai bị từ chối.
        await SwitchEncountersAsync(true);
        var free = (await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}&kind=Doctor", doctor)).GetProperty("items")
            .EnumerateArray().First(i => i.GetProperty("assessmentNumber").ValueKind == JsonValueKind.Null).GetProperty("encounterNo").GetString();
        var forEncounter = await OkAsync(HttpMethod.Post, Base, doctor, new { patientId, encounterNo = free, kind = "Doctor" });
        var taken = await RefusedAsync(
            HttpStatusCode.Conflict, HttpMethod.Post, Base, doctor, new { patientId, encounterNo = free, kind = "Doctor" });
        Assert.Equal("assessments.encounter_taken", taken.GetProperty("code").GetString());
        var forNurse = (await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse)).GetProperty("items")
            .EnumerateArray().Single(i => i.GetProperty("encounterNo").GetString() == free);
        if (forNurse.GetProperty("assessmentNumber").ValueKind == JsonValueKind.Null)
        {
            var nurseForm = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo = free });
            await OkAsync(HttpMethod.Delete, $"{Base}/{nurseForm.GetProperty("id").GetString()}", nurse);
        }

        await OkAsync(HttpMethod.Delete, $"{Base}/{forEncounter.GetProperty("id").GetString()}", doctor);
        await SwitchEncountersAsync(false);
    }

    [Fact]
    public async Task WhenHisIsDown_AWrittenReasonIsRequired_AndWhenEncountersAreOff_NoneIsNeeded()
    {
        await SwitchEncountersAsync(true);
        var nurse = await LoginAsync("dieuduong.demo");
        var patientId = await PatientIdAsync(nurse);
        _api.Down = true;

        Assert.Equal(
            "unavailable", (await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse)).GetProperty("status").GetString());
        var noReason = await RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Base, nurse, new { patientId });
        Assert.True(noReason.GetProperty("errors").TryGetProperty("noEncounterReason", out _), noReason.ToString());
        var created = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, noEncounterReason = "HIS đang bảo trì (giả lập)" });
        Assert.Equal("HIS đang bảo trì (giả lập)", created.GetProperty("noEncounterReason").GetString());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("encounterNo").ValueKind);
        await OkAsync(HttpMethod.Delete, $"{Base}/{created.GetProperty("id").GetString()}", nurse);

        _api.Down = false;
        await SwitchEncountersAsync(false);
        Assert.Equal(
            "disabled", (await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse)).GetProperty("status").GetString());
        var free = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId });
        Assert.Equal(JsonValueKind.Null, free.GetProperty("encounterNo").ValueKind);
        await OkAsync(HttpMethod.Delete, $"{Base}/{free.GetProperty("id").GetString()}", nurse);
    }

    /// <summary>Quyết định 142: xuất PDF ra thư mục như phiếu đồng thuận, với SQL Server và bộ dựng PDF thật.</summary>
    [Fact]
    public async Task PdfExport_ListsCompletedForms_MarksThemExported_AndReSignedFormsMustBeExportedAgain()
    {
        const string Export = "/api/v1/exports/assessment-pdf";
        await SwitchEncountersAsync(true);
        var nurse = await LoginAsync("dieuduong.demo");
        var patientId = await PatientIdAsync(nurse);
        var encounters = await OkAsync(HttpMethod.Get, $"{Base}/encounters?patientId={patientId}", nurse);
        var encounterNo = encounters.GetProperty("items")[0].GetProperty("encounterNo").GetString();
        var id = (await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo })).GetProperty("id").GetString()!;
        await OkAsync(HttpMethod.Post, $"{Base}/{id}/complete", nurse, new { data = Complete(), image = Image() });

        // Trưởng khoa (xuất dữ liệu, xem phiếu nhận định) xuất được; điều dưỡng, báo cáo thiếu một trong hai quyền.
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Export, nurse);
        await RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Export, await LoginAsync("baocao.demo"));
        var head = await LoginAsync("truongkhoa.demo");

        var item = await FindAsync("?exported=false");
        // Hồ sơ chưa có mã y tế: xin HIS (API giả lập không trả mã nên có lý do), rồi nhập mã thẳng trong CSDL.
        Assert.True(item.GetProperty("canFillPatientCode").GetBoolean());
        var filled = await OkAsync(HttpMethod.Post, $"{Export}/patient-codes", head, new { formIds = new[] { id } });
        Assert.Equal(id, Assert.Single(filled.GetProperty("problems").EnumerateArray()).GetProperty("formId").GetString());
        await SqlAsync<int?>("UPDATE Patients SET PatientCode = 'BN-ND-0001' WHERE Id = (SELECT PatientId FROM OutpatientAssessments WHERE Id = @id)");
        item = await FindAsync("?exported=false");
        var fileName = item.GetProperty("fileName").GetString();
        Assert.Equal($"{encounterNo}-BN-ND-0001.pdf", fileName);
        Assert.Equal("QT-KNGT-BM10", item.GetProperty("folder").GetString());
        var identity = item.GetProperty("sha256").GetString()!;
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"{Export}/{id}"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", head);
            using var pdf = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.True(pdf.Headers.CacheControl!.NoStore);
            var text = System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync());
            Assert.StartsWith("%PDF", text, StringComparison.Ordinal);
            Assert.Matches($@"/ConsentSignedPdfSha256\s*\({identity}\)", text);
        }

        var updates = await AuditCountAsync("Update");
        await RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Export}/{id}/exported", head, new { path = "" });
        await OkAsync(HttpMethod.Post, $"{Export}/{id}/exported", head, new { path = $@"PDF\QT-KNGT-BM10\{fileName}" });
        Assert.DoesNotContain((await OkAsync(HttpMethod.Get, $"{Export}?exported=false", head)).GetProperty("items").EnumerateArray(), Same);
        // Mỗi lần tải một dòng nhật ký; việc ghi nhận đã xuất không sinh thêm dòng "Update".
        Assert.Equal((1, updates), (await AuditCountAsync("OutpatientAssessments.PdfExported"), await AuditCountAsync("Update")));
        var exported = await FindAsync("?exported=true");
        Assert.Equal(1, exported.GetProperty("exportCount").GetInt32());
        Assert.Equal("Trưởng khoa Demo", exported.GetProperty("lastExportedByName").GetString());

        // Mở lại, ký lại: file đã xuất là bản cũ nên phiếu trở lại danh sách chưa xuất, mã nhận dạng khác.
        await OkAsync(HttpMethod.Post, $"{Base}/{id}/reopen", nurse, new { reason = "Ghi nhầm cân nặng" });
        await RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Get, $"{Export}/{id}", head);
        await OkAsync(HttpMethod.Post, $"{Base}/{id}/complete", nurse, new { data = Complete("56"), image = Image() });
        var again = await FindAsync("?exported=false");
        Assert.True(again.GetProperty("exportOutdated").GetBoolean());
        Assert.NotEqual(identity, again.GetProperty("sha256").GetString());
        Assert.DoesNotContain((await OkAsync(HttpMethod.Get, $"{Export}?exported=true", head)).GetProperty("items").EnumerateArray(), Same);

        await SwitchEncountersAsync(false);

        bool Same(JsonElement i) => i.GetProperty("formId").GetString() == id;

        Task<int> AuditCountAsync(string action) =>
            SqlAsync<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = @action AND EntityId = @id", action);

        async Task<T?> SqlAsync<T>(string sql, string? action = null)
        {
            await using var connection = new SqlConnection(_factory.ConnectionString);
            await connection.OpenAsync();
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@action", (object?)action ?? DBNull.Value);
            return (T?)await command.ExecuteScalarAsync();
        }

        async Task<JsonElement> FindAsync(string query) =>
            (await OkAsync(HttpMethod.Get, Export + query, head)).GetProperty("items").EnumerateArray().Single(Same);
    }
}
