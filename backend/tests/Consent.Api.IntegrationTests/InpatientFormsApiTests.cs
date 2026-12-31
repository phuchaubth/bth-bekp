using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Domain.Authorization;
using Consent.Infrastructure.PatientSource;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Giấy cam kết nhập viện nội trú (mẫu 40-BV2, quyết định 202) với SQL Server thật: mẫu của một khoa, người bệnh ký trước, điều dưỡng ký
/// sau và gắn lượt tiếp nhận; danh sách, số liệu tổng quan và cờ hiện menu tách khỏi phiếu ngoại trú. Dữ liệu giả lập; Khoa Nội của dữ
/// liệu demo đóng vai Khoa Cấp cứu.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class InpatientFormsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Code = "40-BV2";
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
            services => services.Replace(ServiceDescriptor.Singleton(new PatientSourceHttp(new EncounterApiTests.FakeEncounterApi()))));
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<string> LoginDemoAsync(string userName) =>
        (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True((int)status is >= 200 and < 300, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<bool> MenuShownAsync(string token) =>
        (await OkAsync(HttpMethod.Get, "/api/v1/features", token)).GetProperty("inpatientForms").GetBoolean();

    private async Task<string[]> ListAsync(string query, string token) =>
        [.. (await OkAsync(HttpMethod.Get, $"/api/v1/consent-forms?{query}", token)).GetProperty("items").EnumerateArray()
            .Select(f => f.GetProperty("id").GetString()!).Order(StringComparer.Ordinal)];

    private static (int Drafts, int Pending, int CompletedToday, int Revoked) Counts(JsonElement dashboard) => (
        dashboard.GetProperty("drafts").GetInt32(),
        dashboard.GetProperty("pendingSignature").GetInt32(),
        dashboard.GetProperty("completedToday").GetInt32(),
        dashboard.GetProperty("revokedLast30Days").GetInt32());

    [Fact]
    public async Task TheTemplateOfOneDepartment_IsSignedByThePatientThenTheNurse_AndHasItsOwnListAndFigures()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = await LoginDemoAsync("dieuduong.demo");
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        await OkAsync(HttpMethod.Put, "/api/v1/settings/encounters", admin, new { enabled = true });

        // Mẫu khởi tạo sẵn là mẫu toàn viện (dữ liệu demo phát hành luôn): khoa nào cũng thấy menu. Quản trị chọn khoa thì chỉ khoa đó.
        var template = (await OkAsync(HttpMethod.Get, "/api/v1/consent-templates", admin)).EnumerateArray()
            .Single(t => t.GetProperty("code").GetString() == Code);
        var templateId = template.GetProperty("id").GetString()!;
        Assert.Equal("NURSE", template.GetProperty("hospitalSignerRoleCode").GetString());
        Assert.True(await MenuShownAsync(receptionist));
        Assert.False(await MenuShownAsync(await LoginDemoAsync("donvi.demo")));
        var departments = await OkAsync(HttpMethod.Get, "/api/v1/departments", admin);
        var departmentId = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "NOI").GetProperty("id").GetString();
        await OkAsync(
            HttpMethod.Put, $"/api/v1/consent-templates/{templateId}", admin,
            new { name = template.GetProperty("name").GetString(), hospitalSignerRoleCode = "NURSE", departmentId, isActive = true });
        Assert.True(await MenuShownAsync(nurse));
        Assert.True(await MenuShownAsync(admin));
        Assert.False(await MenuShownAsync(receptionist));

        var patientId = (await OkAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", nurse))
            .GetProperty("items")[0].GetProperty("id").GetString()!;
        var otherTemplateId = (await OkAsync(HttpMethod.Get, "/api/v1/consent-templates/available", nurse)).EnumerateArray()
            .Single(t => t.GetProperty("templateCode").GetString() == "TN-01").GetProperty("templateId").GetString()!;
        var other = (await OkAsync(HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId = otherTemplateId }))
            .GetProperty("id").GetString()!;
        var id = (await OkAsync(HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId })).GetProperty("id").GetString()!;
        var form = $"/api/v1/consent-forms/{id}";
        var image = Convert.ToBase64String(TestPng.Signature());
        await OkAsync(HttpMethod.Put, form, nurse, new
        {
            data = new
            {
                ethnicity = "Kinh",
                nationality = "vietnam",
                religion = "none",
                educationLevel = "12/12",
                occupation = "Nhân viên văn phòng",
                permanentAddress = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
                contactPhone = "0900000125",
                submittedId = "yes",
            },
            signerKind = "Patient",
        });
        Assert.Equal((1, 0, 0, 0), Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard/inpatient", nurse)));
        Assert.Equal((1, 0, 0, 0), Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard", nurse)));
        await OkAsync(HttpMethod.Post, $"{form}/submit", nurse);

        // Điều dưỡng chưa ký được khi người bệnh chưa ký.
        var tooEarly = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", nurse, new { image });
        Assert.False((int)tooEarly.Status is >= 200 and < 300);
        var session = await OkAsync(HttpMethod.Post, $"{form}/signing-session", nurse);
        await OkAsync(HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString()!, new
        {
            image,
            statement = "Tôi đã nghe, hiểu và đồng ý",
            choices = new { examType = "insurance" },
        });
        Assert.Equal([id], await ListAsync("inpatient=true&stage=AwaitingHospital", nurse));
        Assert.Empty(await ListAsync("inpatient=false&stage=AwaitingHospital", nurse));

        var encounters = await OkAsync(HttpMethod.Get, $"{form}/encounters", nurse);
        var encounterDate = encounters.GetProperty("from").GetString()!;
        var encounterNo = encounters.GetProperty("items")[0].GetProperty("encounterNo").GetString()!;
        var withoutEncounter = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", nurse, new { image });
        Assert.Equal(HttpStatusCode.BadRequest, withoutEncounter.Status);
        var completed = await OkAsync(HttpMethod.Post, $"{form}/complete", nurse, new { image, encounterNo, encounterDate });
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.Equal(encounterNo, completed.GetProperty("encounter").GetProperty("encounterNo").GetString());

        // Danh sách và số liệu tách nhau; không lọc thì đủ cả hai. Khoa khác không thấy.
        Assert.Equal([id], await ListAsync("inpatient=true", nurse));
        Assert.Equal([other], await ListAsync("inpatient=false", nurse));
        Assert.Equal(new[] { id, other }.Order(StringComparer.Ordinal), await ListAsync("page=1", nurse));
        Assert.Empty(await ListAsync("inpatient=true", receptionist));
        Assert.Equal((0, 0, 1, 0), Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard/inpatient", nurse)));
        Assert.Equal((1, 0, 0, 0), Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard", nurse)));
        Assert.Equal((0, 0, 0, 0), Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard/inpatient", receptionist)));

        // Người khoa khác lập giấy này cho khoa dùng mẫu: có menu để tìm lại, và chỉ thấy giấy mình lập.
        Assert.False(await MenuShownAsync(receptionist));
        var own = (await OkAsync(HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId, departmentId }))
            .GetProperty("id").GetString()!;
        Assert.True(await MenuShownAsync(receptionist));
        Assert.Equal([own], await ListAsync("inpatient=true", receptionist));

        await OkAsync(HttpMethod.Post, $"{form}/revoke", admin, new { reason = "Gắn nhầm lượt tiếp nhận (giả lập)" });
        Assert.Equal(1, Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard/inpatient", nurse)).Revoked);
        Assert.Equal(0, Counts(await OkAsync(HttpMethod.Get, "/api/v1/dashboard", nurse)).Revoked);
    }

    [Fact]
    public async Task TheFigures_NeedThePermissionToReadForms()
    {
        var (status, _) = await _client.SendJsonAsync(
            HttpMethod.Get, "/api/v1/dashboard/inpatient", _factory.CreateAccessToken(Permissions.PatientsRead));

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }
}
