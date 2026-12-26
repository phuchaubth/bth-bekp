using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.ConsentForms;
using Consent.Application.Kiosk;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132) qua API với SQL Server thật, khi máy chủ bật công tắc riêng
/// <c>SigningMode:Fingerprint:Enabled</c>: mở phiên ký trả câu đồng ý lấy dấu vân tay, người bệnh điểm chỉ thay chữ ký, ảnh lưu
/// mã hóa; phiên ký người bệnh tự mở bằng mã QR trên điện thoại riêng thì chỉ ký tay. Ảnh điểm chỉ là ảnh tổng hợp (giả lập),
/// không phải vân tay thật.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SigningFingerprintApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";
    private const string DemoBirthDate = "1985-03-12";

    private readonly DatabaseApiFactory _factory = new(sql, new Dictionary<string, string?> { ["SigningMode:Fingerprint:Enabled"] = "true" });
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

    private static object Fingerprint(object? finger = null, string? image = null, string consentVersion = "1") => new
    {
        image = image ?? "data:image/png;base64," + Convert.ToBase64String(TestPng.Fingerprint()),
        finger = finger ?? "RightIndex",
        consentVersion,
    };

    /// <summary>Tiếp đón lập và trình ký một phiếu QT-KNGT-BM02 (mẫu chỉ ký xác nhận) cho người bệnh mẫu.</summary>
    private async Task<string> PendingFormAsync(string receptionist, object? signer = null)
    {
        var (_, patients) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", receptionist);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString();
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var templateId = available.EnumerateArray()
            .Single(t => t.GetProperty("templateCode").GetString() == "QT-KNGT-BM02").GetProperty("templateId").GetString();
        var (_, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId });
        var id = created.GetProperty("id").GetString()!;
        var (updated, updatedBody) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/consent-forms/{id}", receptionist,
            signer ?? new { data = new { careScheme = "nonInsurance" }, signerKind = "Patient" });
        Assert.True(updated == HttpStatusCode.OK, updatedBody.ToString());
        var (submitted, body) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{id}/submit", receptionist);
        Assert.True(submitted == HttpStatusCode.OK, body.ToString());
        return id;
    }

    [Fact]
    public async Task PatientFingerprints_InASessionOpenedOnTheStaffDevice_AndTheImageIsStoredEncrypted()
    {
        var receptionist = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;

        // Giao diện biết máy chủ đã bật điểm chỉ cho chế độ ký; công tắc của kiosk vẫn tắt (hai công tắc độc lập).
        var (_, features) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/features", receptionist);
        Assert.True(features.GetProperty("signingFingerprint").GetBoolean());
        Assert.False(_factory.Services.GetRequiredService<IOptions<KioskFingerprintOptions>>().Value.Enabled);

        // Mở phiên ký cho phiếu người bệnh tự ký: câu trả lời kèm câu đồng ý lấy dấu vân tay (phiên bản hiện hành).
        var formId = await PendingFormAsync(receptionist);
        var form = $"/api/v1/consent-forms/{formId}";
        var (sessionStatus, session) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", receptionist);
        Assert.True(sessionStatus == HttpStatusCode.OK, session.ToString());
        var consent = session.GetProperty("fingerprint");
        Assert.Equal("1", consent.GetProperty("consentVersion").GetString());
        Assert.Equal("Đồng ý lấy dấu vân tay để điểm chỉ", consent.GetProperty("consentTitle").GetString());
        Assert.Equal(
            FingerprintConsentTexts.Current.Paragraphs,
            consent.GetProperty("consentParagraphs").EnumerateArray().Select(p => p.GetString()!));
        var signingToken = session.GetProperty("token").GetString()!;

        // Yêu cầu sai bị từ chối theo tên trường hoặc mã lỗi, không ký.
        var (bothStatus, both) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken,
            new { image = Convert.ToBase64String(TestPng.Signature()), statement = Statement, fingerprint = Fingerprint() });
        Assert.Equal(HttpStatusCode.BadRequest, bothStatus);
        Assert.Equal("Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.", both.GetProperty("errors").GetProperty("image")[0].GetString());
        foreach (var finger in new object[] { 2, "rightIndex", true })
        {
            var (fingerStatus, fingerBody) = await _client.SendJsonAsync(
                HttpMethod.Post, $"{form}/patient-signature", signingToken, new { statement = Statement, fingerprint = Fingerprint(finger) });
            Assert.Equal(HttpStatusCode.BadRequest, fingerStatus);
            Assert.Equal("Ngón tay không hợp lệ.", fingerBody.GetProperty("errors").GetProperty("fingerprint.finger")[0].GetString());
        }

        var (outdatedStatus, outdated) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken,
            new { statement = Statement, fingerprint = Fingerprint(consentVersion: "0") });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, outdatedStatus);
        Assert.Equal("consent_forms.fingerprint_consent_outdated", outdated.GetProperty("code").GetString());
        var (blankStatus, blank) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken,
            new { statement = Statement, fingerprint = Fingerprint(image: Convert.ToBase64String(WhiteGrayPng())) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blankStatus);
        Assert.Equal("consent_forms.fingerprint_blank", blank.GetProperty("code").GetString());

        // Người bệnh điểm chỉ: phiếu có chữ ký kiểu điểm chỉ, ghi ngón tay và phiên bản câu đồng ý; ảnh lưu mã hóa.
        var (signedStatus, signed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", signingToken, new { statement = Statement, fingerprint = Fingerprint() });
        Assert.True(signedStatus == HttpStatusCode.OK, signed.ToString());
        var row = Assert.Single(await QueryAsync(
            "SELECT s.Method, s.Finger, s.FingerprintConsentVersion, s.ImagePngEncrypted FROM ConsentSignatures s " +
            "WHERE s.FormId = @id AND s.Role = 'Patient'",
            formId));
        Assert.Equal(["Fingerprint", "RightIndex", "1"], row.Take(3));
        Assert.StartsWith("v1:", row[3], StringComparison.Ordinal);
        var (_, detail) = await _client.SendJsonAsync(HttpMethod.Get, form, receptionist);
        var signature = Assert.Single(detail.GetProperty("signatures").EnumerateArray());
        Assert.Equal("Fingerprint", signature.GetProperty("method").GetString());
        Assert.Equal("RightIndex", signature.GetProperty("finger").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("kioskIdentity").ValueKind);

        // Nhật ký: ghi ngón tay và phiên bản câu đồng ý, không bao giờ ghi ảnh.
        var audits = await QueryAsync("SELECT Details FROM AuditLogs WHERE Action = 'ConsentForms.PatientSigned'");
        Assert.Contains(audits, a => a[0]!.Contains("\"fingerprint\":{\"finger\":\"RightIndex\",\"consentVersion\":\"1\"}", StringComparison.Ordinal));
        Assert.Equal("0", (await QueryAsync("SELECT CAST(COUNT(*) AS nvarchar(10)) FROM AuditLogs WHERE Details LIKE '%iVBOR%'"))[0][0]);

        // Nhân viên xác nhận như thường lệ; PDF đã ký tải được.
        var (confirmStatus, confirmed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/complete", receptionist, new { image = Convert.ToBase64String(TestPng.Signature()) });
        Assert.True(confirmStatus == HttpStatusCode.OK, confirmed.ToString());
        Assert.Equal("Completed", confirmed.GetProperty("status").GetString());
    }

    [Fact]
    public async Task RepresentativesAndQrSessionsOnThePatientsPhone_SignByHandOnly()
    {
        var receptionist = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;

        // Phiếu do người đại diện ký: phiên ký không kèm câu đồng ý, điểm chỉ gửi lên bị từ chối.
        var (_, patients) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", receptionist);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString();
        var (representativeAdded, patient) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/patients/{patientId}/representatives", receptionist,
            new { fullName = "Trần Văn Đại Diện (giả lập)", relationship = "Spouse" });
        Assert.True(representativeAdded is HttpStatusCode.OK or HttpStatusCode.Created, patient.ToString());
        var representativeId = patient.GetProperty("representatives")[0].GetProperty("id").GetString();
        var byRepresentative = await PendingFormAsync(
            receptionist, new { data = new { careScheme = "nonInsurance" }, signerKind = "Representative", representativeId });
        var (_, representativeSession) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/consent-forms/{byRepresentative}/signing-session", receptionist);
        Assert.Equal(JsonValueKind.Null, representativeSession.GetProperty("fingerprint").ValueKind);
        var (representativeStatus, representative) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/consent-forms/{byRepresentative}/patient-signature",
            representativeSession.GetProperty("token").GetString()!, new { statement = Statement, fingerprint = Fingerprint() });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, representativeStatus);
        Assert.Equal("consent_forms.fingerprint_patient_only", representative.GetProperty("code").GetString());

        // Người bệnh tự mở phiên ký trên điện thoại riêng bằng mã QR: điểm chỉ bị từ chối dù máy chủ đã bật, ký tay như trước.
        var formId = await PendingFormAsync(receptionist);
        var (_, link) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{formId}/remote-signing", receptionist);
        var (openedStatus, opened) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/remote-signing/claim", null, new { code = link.GetProperty("code").GetString(), dateOfBirth = DemoBirthDate });
        Assert.True(openedStatus == HttpStatusCode.OK, opened.ToString());
        Assert.False(opened.TryGetProperty("fingerprint", out _));
        var phoneToken = opened.GetProperty("token").GetString()!;
        var (phoneStatus, phone) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/consent-forms/{formId}/patient-signature", phoneToken,
            new { statement = Statement, fingerprint = Fingerprint() });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, phoneStatus);
        Assert.Equal("consent_forms.fingerprint_disabled", phone.GetProperty("code").GetString());
        Assert.Equal("Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.", phone.GetProperty("title").GetString());
        var (byHandStatus, byHand) = await _client.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/consent-forms/{formId}/patient-signature", phoneToken,
            new { image = Convert.ToBase64String(TestPng.Signature()), statement = Statement });
        Assert.True(byHandStatus == HttpStatusCode.OK, byHand.ToString());
        Assert.Equal(
            ["Handwritten"],
            (await QueryAsync("SELECT s.Method FROM ConsentSignatures s WHERE s.FormId = @id AND s.Role = 'Patient'", formId)).Select(r => r[0]!));
    }

    /// <summary>Ảnh xám 300 × 400 trắng hoàn toàn: máy đọc chưa lấy được dấu.</summary>
    private static byte[] WhiteGrayPng()
    {
        var raw = new byte[400 * 301];
        for (var y = 0; y < 400; y++)
        {
            Array.Fill(raw, (byte)255, (y * 301) + 1, 300);
        }

        return TestPng.Build(300, 400, bitDepth: 8, colorType: 0, raw);
    }

    /// <summary>Chạy câu truy vấn (tham số <c>@id</c> nếu có), trả mọi dòng dưới dạng chuỗi.</summary>
    private async Task<List<string?[]>> QueryAsync(string query, string? id = null)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        if (id is not null)
        {
            command.Parameters.AddWithValue("@id", id);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string?[]>();
        while (await reader.ReadAsync())
        {
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? null : reader.GetString(i))]);
        }

        return rows;
    }
}

/// <summary>
/// Quyết định 132: công tắc <c>SigningMode:Fingerprint:Enabled</c> (biến môi trường <c>SigningMode__Fingerprint__Enabled</c> của
/// Application Pool) được đọc và kiểm tra ngay khi API khởi động như công tắc của kiosk: không đặt thì tắt, chỉ nhận true hoặc
/// false, giá trị khác làm API dừng với thông báo nêu đúng khóa cấu hình. Hai công tắc độc lập với nhau.
/// </summary>
public sealed class SigningFingerprintStartupTests
{
    /// <summary>Khóa cấu hình viết tay: tên khóa là giao ước với CNTT trong hướng dẫn triển khai, đổi tên trong mã thì test phải báo.</summary>
    private const string SwitchKey = "SigningMode:Fingerprint:Enabled";

    private const string KioskSwitchKey = "Kiosk:Fingerprint:Enabled";

    [Theory]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("")]
    public void UnreadableSwitch_StopsTheApiAtStartup_NamingTheSetting(string value)
    {
        using var factory = new SwitchFactory(new() { [SwitchKey] = value });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Chain(exception), e => e is InvalidOperationException
            && e.Message.Contains($"'{SwitchKey}'", StringComparison.Ordinal)
            && e.Message.Contains($"'{value}'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("true", null, true, false)]
    [InlineData("TRUE", "false", true, false)]
    [InlineData("false", "true", false, true)]
    [InlineData(null, "true", false, true)]
    [InlineData(null, null, false, false)]
    public async Task EachSwitch_IsReadOnItsOwn_AndTheFeaturesFlagFollowsTheSigningSwitchOnly(
        string? signing, string? kiosk, bool signingEnabled, bool kioskEnabled)
    {
        var settings = new Dictionary<string, string?>();
        if (signing is not null)
        {
            settings[SwitchKey] = signing;
        }

        if (kiosk is not null)
        {
            settings[KioskSwitchKey] = kiosk;
        }

        using var factory = new SwitchFactory(settings);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", factory.CreateAccessToken());

        using var response = await client.GetAsync(new Uri("/api/v1/features", UriKind.Relative));

        Assert.Equal(signingEnabled, factory.Services.GetRequiredService<IOptions<SigningModeFingerprintOptions>>().Value.Enabled);
        Assert.Equal(kioskEnabled, factory.Services.GetRequiredService<IOptions<KioskFingerprintOptions>>().Value.Enabled);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(signingEnabled, body.RootElement.GetProperty("signingFingerprint").GetBoolean());
    }

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }

    /// <summary>API không có CSDL (như các test khởi động khác), với các khóa cấu hình thêm vào.</summary>
    private sealed class SwitchFactory(Dictionary<string, string?> extra) : ConsentApiFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings
        {
            get
            {
                var settings = new Dictionary<string, string?>(base.Settings);
                foreach (var (key, value) in extra)
                {
                    settings[key] = value;
                }

                return settings;
            }
        }
    }
}
