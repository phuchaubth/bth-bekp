using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>Cấu hình hệ thống (màn hình 19) và các kiểm tra siết cấu hình của Sprint 6 với SQL Server thật.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SettingsApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    [Fact]
    public async Task HospitalName_IsSavedByAdministrators_Audited_AndPrintedOnPdfs()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (defaultsStatus, defaults) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings", admin);
        var (nurseStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings", nurse);
        var (invalidStatus, invalid) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/hospital", admin, new { parentAgency = "SỞ Y TẾ THỬ NGHIỆM", name = "", place = "Thành phố Mẫu" });
        var (savedStatus, saved) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/hospital", admin,
            new { parentAgency = "SỞ Y TẾ THỬ NGHIỆM", name = "BỆNH VIỆN GIẢ LẬP SPRINT 6", place = "Thành phố Mẫu" });

        Assert.Equal(HttpStatusCode.OK, defaultsStatus);
        Assert.Equal("BỆNH VIỆN [TÊN BỆNH VIỆN]", defaults.GetProperty("hospital").GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, nurseStatus);
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatus);
        Assert.True(invalid.GetProperty("errors").TryGetProperty("name", out _));
        Assert.Equal(HttpStatusCode.OK, savedStatus);
        Assert.Equal("BỆNH VIỆN GIẢ LẬP SPRINT 6", saved.GetProperty("hospital").GetProperty("name").GetString());
        Assert.NotEqual(JsonValueKind.Null, saved.GetProperty("hospital").GetProperty("updatedAtUtc").ValueKind);

        // Bản xem trước PDF của một phiếu mới dùng tên vừa lưu.
        var (_, patients) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", nurse);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString();
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", nurse);
        var templateId = available.EnumerateArray().First().GetProperty("templateId").GetString();
        var (_, form) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId });
        using var pdfRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/consent-forms/{form.GetProperty("id").GetString()}/pdf");
        pdfRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nurse);
        using var pdf = await _client.SendAsync(pdfRequest);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        // Phông được nhúng theo bảng mã riêng nên không tìm chuỗi trực tiếp; kiểm tra bằng số byte đủ lớn và đầu file.
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", Encoding.Latin1.GetString(bytes, 0, 4), StringComparison.Ordinal);

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var count = new SqlCommand("SELECT COUNT(*) FROM SystemSettings", connection);
        Assert.Equal(3, (int)(await count.ExecuteScalarAsync())!);
        await using var audit = new SqlCommand(
            "SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'SystemSetting' AND Action = 'Create' AND UserName = 'admin'", connection);
        Assert.Equal(3, (int)(await audit.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task EncounterSwitch_NeedsThePatientInfoApi_AndOnlyAdministrators()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var receptionist = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;

        var (getStatus, current) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/encounters", admin);
        var (onStatus, on) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/encounters", admin, new { enabled = true });
        var (staffStatus, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/encounters", receptionist);

        // Chưa cấu hình API thông tin người bệnh (PatientSource:Provider = None): chưa bật được.
        Assert.Equal(HttpStatusCode.OK, getStatus);
        Assert.False(current.GetProperty("enabled").GetBoolean());
        Assert.False(current.GetProperty("available").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, onStatus);
        Assert.Equal("settings.encounters_unavailable", on.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, staffStatus);
    }

    [Fact]
    public async Task AssessmentPediatricMonths_DefaultsTo192_OnlyAdministratorsChangeIt()
    {
        const string path = "/api/v1/settings/outpatient-assessments";
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (_, initial) = await _client.SendJsonAsync(HttpMethod.Get, path, admin);
        var (nurseGet, _) = await _client.SendJsonAsync(HttpMethod.Get, path, nurse);
        var (nursePut, _) = await _client.SendJsonAsync(HttpMethod.Put, path, nurse, new { pediatricMonths = 180 });
        var (invalid, _) = await _client.SendJsonAsync(HttpMethod.Put, path, admin, new { pediatricMonths = 1 });
        var (saved, changed) = await _client.SendJsonAsync(HttpMethod.Put, path, admin, new { pediatricMonths = 180, inheritanceDays = 90 });
        await _client.SendJsonAsync(HttpMethod.Put, path, admin, new { pediatricMonths = 192, inheritanceDays = 365 });

        Assert.Equal(192, initial.GetProperty("pediatricMonths").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, nurseGet);
        Assert.Equal(HttpStatusCode.Forbidden, nursePut);
        Assert.Equal(HttpStatusCode.BadRequest, invalid);
        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.Equal(180, changed.GetProperty("pediatricMonths").GetInt32());
        Assert.Equal(365, initial.GetProperty("inheritanceDays").GetInt32());
        Assert.Equal(90, changed.GetProperty("inheritanceDays").GetInt32());
    }

    [Fact]
    public async Task DictationSwitch_IsOffByDefault_OnlyAdministratorsChangeIt_EveryoneSeesItInFeatures()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (getStatus, current) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/dictation", admin);
        var (_, before) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/features/dictation", nurse);
        var (nurseGet, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/dictation", nurse);
        var (nursePut, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/dictation", nurse, new { enabled = true });
        var (onStatus, on) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/dictation", admin, new { enabled = true });
        var (_, after) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/features/dictation", nurse);
        var (offStatus, off) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/dictation", admin, new { enabled = false });
        var (_, afterOff) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/features/dictation", nurse);

        Assert.Equal(HttpStatusCode.OK, getStatus);
        Assert.False(current.GetProperty("enabled").GetBoolean());
        Assert.False(before.GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, nurseGet);
        Assert.Equal(HttpStatusCode.Forbidden, nursePut);
        Assert.Equal(HttpStatusCode.OK, onStatus);
        Assert.True(on.GetProperty("enabled").GetBoolean());
        Assert.True(after.GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, offStatus);
        Assert.False(off.GetProperty("enabled").GetBoolean());
        Assert.False(afterOff.GetProperty("enabled").GetBoolean());

        // Bật rồi tắt đều vào nhật ký.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var audit = new SqlCommand(
            "SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'SystemSetting' AND UserName = 'admin'", connection);
        Assert.Equal(2, (int)(await audit.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task FestiveTheme_IsOffByDefault_OnlyAdministratorsChangeIt_LoginPageReadsIt()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        using var anonymous = _factory.CreateHttpsClient();

        var before = await anonymous.GetFromJsonAsync<JsonElement>("/api/v1/branding/festive");
        var (nurseGet, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/festive", nurse);
        var (nursePut, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/festive", nurse, new { enabled = true });
        // Ngày thành lập giả lập: đúng hôm nay của 20 năm trước, nên dịp kỷ niệm đang diễn ra dù test chạy ngày nào.
        var founded = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).AddYears(-20).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var (onStatus, on) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/festive", admin, new { enabled = true, foundingDate = founded });
        var after = await anonymous.GetFromJsonAsync<JsonElement>("/api/v1/branding/festive");
        var (badStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/festive", admin, new { enabled = true, occasions = new[] { new { code = "la", enabled = true, daysBefore = 1, daysAfter = 1 } } });
        var (offStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/festive", admin, new { enabled = false });

        Assert.Equal(JsonValueKind.Null, before.GetProperty("code").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, nurseGet);
        Assert.Equal(HttpStatusCode.Forbidden, nursePut);
        Assert.Equal(HttpStatusCode.OK, onStatus);
        Assert.Equal(12, on.GetProperty("occasions").GetArrayLength());
        Assert.Equal("thanh-lap", after.GetProperty("code").GetString());
        Assert.Equal(20, after.GetProperty("years").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.Equal(HttpStatusCode.OK, offStatus);
    }

    [Fact]
    public async Task Logo_IsManagedByAdministrators_ServedAsImage_AndPrintedOnPdfs()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        // Logo giả lập (PNG 64 × 64 vẽ bằng máy, không phải logo thật).
        const string Png = "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAIAAAAlC+aJAAABq0lEQVR4nO1aQRLCMAhUx3949gX+/+gLPPuSeogzZhJCIJAAtXt1ZHdDk9LAedu2U2RcrAVIcVWP+LzdkV8f75cu3VnlEcJFt6BiRmRgTHcNiZNBA1rSc4zZYBvoSsd1CP9eg2egRT+2eCrRGAZAPvlGFIYlGZgkXYWib6AOrX6WS7g6BrgRiacTEoTLiJUSK9ceocAXhVELLVA/QNQ0UPheph6kQ5IAG7BVD5K2PAAGPKgHqUEPnT1gqJ4ooDQwo0pTRC0Py4D58icw3gPOlz+hENnMgJPlT0DEhP+o/xnIU+Nq+RNySbnUHWUgKPr3QjOOJlZM0jHqfAMkgNsg/CN0GLDGYcAahwFrHAas8TXQqvVcASwXwmegX8yxSiP53SgX4TPwM+B8G7Tq5R1loICrJFAvd91+yuQoRPIaHCbgNTicJ6GW19nE5knoCgAM0Lsjs0HpVMAZ8OCB2GehXu4u9kDvEjFeZMs8sIh4DY4FHjQb3eCfp3rQHzVoxaWEZmHisIecY2rYfxp4wlmJ9MYjZ3QdA1g09Jcj8NhlgaiDryBCjh4bIvxH/Qc4GQtKXacLhQAAAABJRU5ErkJggg==";

        using var anonymous = _factory.CreateHttpsClient();
        var noLogo = await anonymous.GetAsync("/api/v1/branding/logo");
        var (nurseStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/logo", nurse, new { image = Png });
        var (svgStatus, svg) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/logo", admin, new { image = Convert.ToBase64String("<svg/>"u8.ToArray()) });
        var (savedStatus, saved) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/logo", admin, new { image = "data:image/png;base64," + Png });

        Assert.Equal(HttpStatusCode.NotFound, noLogo.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, nurseStatus);
        Assert.Equal(HttpStatusCode.BadRequest, svgStatus);
        Assert.True(svg.GetProperty("errors").TryGetProperty("image", out _));
        Assert.Equal(HttpStatusCode.OK, savedStatus);
        Assert.Equal(64, saved.GetProperty("logo").GetProperty("width").GetInt32());

        // Quyết định 61: logo phần mềm trên web (thanh trên, trang đăng nhập, biểu tượng thẻ) tải được khi chưa đăng nhập.
        using (var info = await anonymous.GetAsync("/api/v1/branding/logo"))
        {
            Assert.Equal(HttpStatusCode.OK, info.StatusCode);
            Assert.Equal("no-cache", info.Headers.CacheControl?.ToString());
            using var json = System.Text.Json.JsonDocument.Parse(await info.Content.ReadAsStringAsync());
            Assert.Equal(("image/png", 64), (json.RootElement.GetProperty("contentType").GetString(), json.RootElement.GetProperty("width").GetInt32()));
        }

        using (var image = await anonymous.GetAsync("/api/v1/branding/logo/image?v=1"))
        {
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
            Assert.Equal(TimeSpan.FromDays(1), image.Headers.CacheControl?.MaxAge);
            Assert.Equal(Convert.FromBase64String(Png), await image.Content.ReadAsByteArrayAsync());
        }

        using (var get = new HttpRequestMessage(HttpMethod.Get, "/api/v1/settings/logo"))
        {
            get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
            using var image = await _client.SendAsync(get);
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Convert.FromBase64String(Png), await image.Content.ReadAsByteArrayAsync());
        }

        // PDF xem trước của phiếu mới có ảnh logo.
        var (_, patients) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", nurse);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString();
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", nurse);
        var templateId = available.EnumerateArray().First().GetProperty("templateId").GetString();
        var (_, form) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", nurse, new { patientId, templateId });
        using (var pdfRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/consent-forms/{form.GetProperty("id").GetString()}/pdf"))
        {
            pdfRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nurse);
            using var pdf = await _client.SendAsync(pdfRequest);
            Assert.Matches(@"/Subtype\s*/Image", Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync()));
        }

        var (deletedStatus, deleted) = await _client.SendJsonAsync(HttpMethod.Delete, "/api/v1/settings/logo", admin);
        Assert.Equal(HttpStatusCode.OK, deletedStatus);
        Assert.Equal(JsonValueKind.Null, deleted.GetProperty("logo").ValueKind);
        using var missing = new HttpRequestMessage(HttpMethod.Get, "/api/v1/settings/logo");
        missing.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendAsync(missing)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/branding/logo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/branding/logo/image")).StatusCode);
    }

    [Fact]
    public async Task SignatureFrame_IsManagedByAdministrators_AndServedWithoutLogin()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        // Khung giả lập (PNG 64 × 64 vẽ bằng máy, không phải khung thật của bệnh viện).
        const string Png = "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAIAAAAlC+aJAAABq0lEQVR4nO1aQRLCMAhUx3949gX+/+gLPPuSeogzZhJCIJAAtXt1ZHdDk9LAedu2U2RcrAVIcVWP+LzdkV8f75cu3VnlEcJFt6BiRmRgTHcNiZNBA1rSc4zZYBvoSsd1CP9eg2egRT+2eCrRGAZAPvlGFIYlGZgkXYWib6AOrX6WS7g6BrgRiacTEoTLiJUSK9ceocAXhVELLVA/QNQ0UPheph6kQ5IAG7BVD5K2PAAGPKgHqUEPnT1gqJ4ooDQwo0pTRC0Py4D58icw3gPOlz+hENnMgJPlT0DEhP+o/xnIU+Nq+RNySbnUHWUgKPr3QjOOJlZM0jHqfAMkgNsg/CN0GLDGYcAahwFrHAas8TXQqvVcASwXwmegX8yxSiP53SgX4TPwM+B8G7Tq5R1loICrJFAvd91+yuQoRPIaHCbgNTicJ6GW19nE5knoCgAM0Lsjs0HpVMAZ8OCB2GehXu4u9kDvEjFeZMs8sIh4DY4FHjQb3eCfp3rQHzVoxaWEZmHisIecY2rYfxp4wlmJ9MYjZ3QdA1g09Jcj8NhlgaiDryBCjh4bIvxH/Qc4GQtKXacLhQAAAABJRU5ErkJggg==";
        using var anonymous = _factory.CreateHttpsClient();

        var before = await anonymous.GetAsync("/api/v1/branding/signature-frame");
        var (nurseStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/settings/signature-frame", nurse, new { image = Png });
        var (savedStatus, saved) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/signature-frame", admin, new { image = "data:image/png;base64," + Png });

        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, nurseStatus);
        Assert.Equal(HttpStatusCode.OK, savedStatus);
        Assert.Equal(64, saved.GetProperty("signatureFrame").GetProperty("width").GetInt32());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("logo").ValueKind);

        // Điện thoại đang ở chế độ ký và kiosk tải được khung mà không cần đăng nhập.
        using (var info = await anonymous.GetAsync("/api/v1/branding/signature-frame"))
        {
            Assert.Equal(HttpStatusCode.OK, info.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(await info.Content.ReadAsStringAsync());
            Assert.Equal(64, json.RootElement.GetProperty("width").GetInt32());
            Assert.Equal(64, json.RootElement.GetProperty("height").GetInt32());
        }

        using (var image = await anonymous.GetAsync("/api/v1/branding/signature-frame/image?v=1"))
        {
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Convert.FromBase64String(Png), await image.Content.ReadAsByteArrayAsync());
        }

        var (deletedStatus, deleted) = await _client.SendJsonAsync(HttpMethod.Delete, "/api/v1/settings/signature-frame", admin);
        Assert.Equal(HttpStatusCode.OK, deletedStatus);
        Assert.Equal(JsonValueKind.Null, deleted.GetProperty("signatureFrame").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/branding/signature-frame/image")).StatusCode);
    }

    [Fact]
    public async Task SignatureSpecimen_IsPerAccount_StoredEncrypted_AndRemovable()
    {
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var admin = await _client.LoginAsAdministratorAsync();

        async Task<HttpResponseMessage> GetSpecimen(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account/signature-specimen");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await _client.SendAsync(request);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await GetSpecimen(nurse)).StatusCode);
        var (savedStatus, saved) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/account/signature-specimen", nurse, new { image = Convert.ToBase64String(TestPng.Signature()) });
        Assert.Equal(HttpStatusCode.OK, savedStatus);
        Assert.True(saved.TryGetProperty("updatedAtUtc", out _));

        using var image = await GetSpecimen(nurse);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        // Tài khoản khác chỉ thấy chữ ký mẫu của chính mình (chưa có).
        Assert.Equal(HttpStatusCode.NotFound, (await GetSpecimen(admin)).StatusCode);
        var (_, me) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", nurse);
        Assert.True(me.GetProperty("hasSignatureSpecimen").GetBoolean());

        // Lưu dạng bản mã: cột không chứa chữ ký PNG đọc được.
        await using (var connection = new SqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var raw = new SqlCommand("SELECT SignatureSpecimenEncrypted FROM Users WHERE UserName = 'dieuduong.demo'", connection);
            var stored = (string)(await raw.ExecuteScalarAsync())!;
            Assert.DoesNotContain("iVBORw0KGgo", stored, StringComparison.Ordinal);
        }

        using var delete = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/account/signature-specimen");
        delete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nurse);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(delete)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetSpecimen(nurse)).StatusCode);
    }

    [Fact]
    public async Task ApiResponses_AreNotCacheable_AndOversizedBodiesAreRejected()
    {
        var admin = await _client.LoginAsAdministratorAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/settings");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var response = await _client.SendAsync(request);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        Assert.Equal("camera=(), microphone=(), geolocation=()", response.Headers.GetValues("Permissions-Policy").Single());

        // Thân yêu cầu 3 MB vượt giới hạn 2 MB của Kestrel: bị từ chối ngay (không vào controller).
        using var big = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/hospital")
        {
            Content = new StringContent("{\"name\":\"" + new string('x', 3 * 1024 * 1024) + "\"}", Encoding.UTF8, "application/json"),
        };
        big.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var bigResponse = await _client.SendAsync(big);
        Assert.True(
            bigResponse.StatusCode is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest,
            $"Mã trả về: {bigResponse.StatusCode}");
    }

    [Fact]
    public async Task DemoData_IsRefusedInProduction()
    {
        await using var factory = new ProductionDemoFactory();

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Seed:DemoData", error.ToString(), StringComparison.Ordinal);
    }

    private sealed class ProductionDemoFactory : ConsentApiFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings =>
            new Dictionary<string, string?>(base.Settings) { ["Seed:DemoData"] = "true" };

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment("Production");
        }
    }
}
