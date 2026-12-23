using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Consent.Api.Infrastructure;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Infrastructure.PatientSource;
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
            services => services.Replace(ServiceDescriptor.Singleton(new PatientSourceHttp(_api))));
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

    private static object Complete(string weight = "55") => new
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

        // Phiếu của lượt sau được điền sẵn mục ít thay đổi; mục phải nhận định lại thì để trống.
        var next = await OkAsync(HttpMethod.Post, Base, nurse, new { patientId, encounterNo = numbers[0] });
        var nextId = next.GetProperty("id").GetString()!;
        Assert.Equal("yes", next.GetProperty("data").GetProperty("allergies").GetString());
        Assert.Equal("160", next.GetProperty("data").GetProperty("height").GetString());
        Assert.False(next.GetProperty("data").TryGetProperty("weight", out _));
        Assert.False(next.GetProperty("data").TryGetProperty("fallUnsteady", out _));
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
}
