using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Kiosk;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Điểm chỉ tại kiosk (quyết định 130) qua API với SQL Server thật, khi máy chủ bật điểm chỉ (<c>Kiosk:Fingerprint:Enabled</c>):
/// cấu hình kiosk có câu đồng ý lấy dấu vân tay, người bệnh điểm chỉ một lần cho cả bộ phiếu, ảnh lưu mã hóa, nhân viên xác
/// nhận, PDF in ảnh xám đủ điểm ảnh; yêu cầu sai bị từ chối đúng mã lỗi mà không lập phiếu. Ảnh điểm chỉ là ảnh tổng hợp
/// (giả lập), không phải vân tay thật.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class KioskFingerprintApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";
    private const string TemporaryPassword = "Kiosk@TamThoi2026";
    private const string KioskPassword = "Kiosk@KiemThu2026";

    private readonly DatabaseApiFactory _factory = new(sql, new Dictionary<string, string?> { ["Kiosk:Fingerprint:Enabled"] = "true" });
    private HttpClient _client = null!;
    private string _admin = null!;

    public async Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        _admin = await _client.LoginAsAdministratorAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task PatientMarksTheWholeBundleWithOneFingerprint_StaffConfirm_AndThePdfPrintsTheGreyImage()
    {
        var templates = await ConfigureKioskTemplatesAsync();
        var kiosk = await NewKioskAccountAsync();

        // Cấu hình kiosk có câu đồng ý lấy dấu vân tay (phiên bản hiện hành) để hiện trước khi lấy dấu.
        var (configStatus, config) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/kiosk/config", kiosk);
        Assert.Equal(HttpStatusCode.OK, configStatus);
        var consent = config.GetProperty("fingerprint");
        Assert.Equal("1", consent.GetProperty("consentVersion").GetString());
        Assert.Equal("Đồng ý lấy dấu vân tay để điểm chỉ", consent.GetProperty("consentTitle").GetString());
        Assert.Equal(
            FingerprintConsentTexts.Current.Paragraphs,
            consent.GetProperty("consentParagraphs").EnumerateArray().Select(p => p.GetString()!));

        var png = TestPng.Fingerprint();
        var (submittedStatus, submitted) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/kiosk/submit", kiosk, Submit(
            templates,
            image: null,
            fingerprint: new { image = "data:image/png;base64," + Convert.ToBase64String(png), finger = "RightIndex", consentVersion = "1" }));
        Assert.True(submittedStatus == HttpStatusCode.OK, submitted.ToString());
        Assert.Equal(3, submitted.GetProperty("forms").GetArrayLength());
        var bundleId = submitted.GetProperty("bundleId").GetString()!;

        // Mỗi phiếu một chữ ký người bệnh kiểu điểm chỉ, ghi ngón tay và phiên bản câu đồng ý; ảnh lưu mã hóa.
        var rows = await QueryAsync(
            "SELECT s.Method, s.Finger, s.FingerprintConsentVersion, s.ImagePngEncrypted FROM ConsentSignatures s " +
            "JOIN ConsentForms f ON f.Id = s.FormId WHERE f.BundleId = @id AND s.Role = 'Patient'",
            bundleId);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal(["Fingerprint", "RightIndex", "1"], row.Take(3));
            Assert.StartsWith("v1:", row[3], StringComparison.Ordinal);
        });

        // Nhật ký: ghi ngón tay và phiên bản câu đồng ý, không bao giờ ghi ảnh (ảnh trong nhật ký tự động bị che).
        var audits = await QueryAsync("SELECT Action, Details FROM AuditLogs WHERE Action IN ('ConsentForms.PatientSigned', 'Kiosk.Submitted', 'Create')");
        Assert.Equal(3, audits.Count(a => a[0] == "ConsentForms.PatientSigned" && a[1]!.Contains("\"fingerprint\":{\"finger\":\"RightIndex\",\"consentVersion\":\"1\"}", StringComparison.Ordinal)));
        Assert.Single(audits, a => a[0] == "Kiosk.Submitted" && a[1]!.Contains("\"fingerprint\":true", StringComparison.Ordinal));
        var created = audits.Where(a => a[0] == "Create" && a[1]!.Contains("\"FingerprintConsentVersion\":\"1\"", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, created.Count);
        Assert.All(created, a =>
        {
            Assert.Contains("\"Finger\":2", a[1], StringComparison.Ordinal);
            Assert.Contains("\"ImagePng\":\"***\"", a[1], StringComparison.Ordinal);
        });
        Assert.Equal("0", (await QueryAsync("SELECT CAST(COUNT(*) AS nvarchar(10)) FROM AuditLogs WHERE Details LIKE '%iVBOR%'"))[0][0]);

        // Nhân viên thấy bộ phiếu chờ xác nhận và cách người bệnh đã ký trên từng phiếu.
        var receptionist = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;
        var bundle = $"/api/v1/consent-forms/bundles/{bundleId}";
        var (bundleStatus, before) = await _client.SendJsonAsync(HttpMethod.Get, bundle, receptionist);
        Assert.True(bundleStatus == HttpStatusCode.OK, before.ToString());
        Assert.True(before.GetProperty("canConfirm").GetBoolean());
        // Thanh bộ phiếu ghi "Người bệnh đã điểm chỉ": bộ phiếu trả cách ký của người bệnh cho từng phiếu.
        Assert.All(before.GetProperty("forms").EnumerateArray(), f =>
            Assert.Equal("Fingerprint", f.GetProperty("patientSignatureMethod").GetString()));
        var bm02 = before.GetProperty("forms").EnumerateArray()
            .Single(f => f.GetProperty("templateCode").GetString() == "QT-KNGT-BM02").GetProperty("id").GetString()!;
        var (detailStatus, detail) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{bm02}", receptionist);
        Assert.True(detailStatus == HttpStatusCode.OK, detail.ToString());
        var signature = Assert.Single(detail.GetProperty("signatures").EnumerateArray());
        Assert.Equal("Patient", signature.GetProperty("role").GetString());
        Assert.Equal("Fingerprint", signature.GetProperty("method").GetString());
        Assert.Equal("RightIndex", signature.GetProperty("finger").GetString());
        Assert.Equal("1", signature.GetProperty("fingerprintConsentVersion").GetString());

        var (confirmStatus, confirmed) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{bundle}/confirm", receptionist, new { image = Convert.ToBase64String(TestPng.Signature()) });
        Assert.True(confirmStatus == HttpStatusCode.OK, confirmed.ToString());
        Assert.Contains(confirmed.GetProperty("confirmed").EnumerateArray(), c => c.GetProperty("id").GetString() == bm02);
        Assert.Equal(0, confirmed.GetProperty("failed").GetArrayLength());
        var (_, completed) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{bm02}", receptionist);
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.Contains(completed.GetProperty("signatures").EnumerateArray(), s =>
            s.GetProperty("method").GetString() == "Fingerprint" && s.GetProperty("finger").GetString() == "RightIndex");

        // PDF đã lưu in ảnh điểm chỉ xám, đủ 300 × 400 điểm ảnh; file trên đĩa được mã hóa.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/consent-forms/{bm02}/pdf");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", receptionist);
        using var pdf = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.Single(PdfImages(bytes), i => i == new PdfImage(300, 400, "/DeviceGray", 8, HasMask: false));
        var key = (await QueryAsync("SELECT SignedPdfKey FROM ConsentForms WHERE Id = @id", bm02))[0][0]!;
        var onDisk = System.Text.Encoding.Latin1.GetString(
            await File.ReadAllBytesAsync(Path.Combine(_factory.DocumentsPath, key.Replace('/', Path.DirectorySeparatorChar))));
        Assert.StartsWith("CDOC", onDisk, StringComparison.Ordinal);
        Assert.DoesNotContain("%PDF", onDisk, StringComparison.Ordinal);
    }

    /// <summary>
    /// Yêu cầu điểm chỉ sai bị từ chối trước khi tra cứu hồ sơ, không lập phiếu, không ghi nhật ký: ngón tay không đúng từng
    /// chữ một trong mười tên (lỗi của trường fingerprint.finger), gửi cả chữ ký lẫn điểm chỉ, câu đồng ý cũ, ảnh thiếu, sai
    /// định dạng hoặc trắng trơn. Sau đó mười tên ngón tay đều được nhận, lưu và trả về đúng như đã gửi; ô ảnh chữ ký tay rỗng
    /// gửi kèm điểm chỉ coi như không gửi chữ ký.
    /// </summary>
    [Fact]
    public async Task WrongFingerprintRequests_AreRefusedWithTheirOwnErrors_AndNothingIsSaved()
    {
        var templates = await ConfigureKioskTemplatesAsync();
        var kiosk = await NewKioskAccountAsync();
        var image = Convert.ToBase64String(TestPng.Fingerprint());
        var savedBefore = await CountSavedAsync();

        async Task<(HttpStatusCode Status, JsonElement Problem)> SubmitAsync(string? handwritten, object fingerprint) =>
            await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/kiosk/submit", kiosk, Submit(templates, handwritten, fingerprint));

        // Ngón tay phải là chuỗi đúng từng chữ một trong mười tên. Nhiều tên cách nhau dấu phẩy (cách đọc enum chung từng lưu
        // thành một ngón khác), chữ thường, tên lạ, số (kể cả số của một ngón có thật), sai kiểu hay thiếu đều là lỗi của trường.
        object?[] wrongFingers =
        [
            "RightThumb,RightIndex", "RightIndex, LeftThumb", "rightindex", "RIGHTINDEX", "Thumb", "", " RightIndex",
            2, 99, 0, -1, 2.5, true, new { name = "RightIndex" }, new[] { "RightIndex" }, null,
        ];
        foreach (var finger in wrongFingers)
        {
            var (status, problem) = await SubmitAsync(null, new { image, finger, consentVersion = "1" });
            AssertFieldError(status, problem, "fingerprint.finger", "Ngón tay không hợp lệ.");
        }

        var (bothStatus, both) = await SubmitAsync(Convert.ToBase64String(TestPng.Signature()), new { image, finger = "RightIndex", consentVersion = "1" });
        AssertFieldError(bothStatus, both, "image", "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.");

        var (outdatedStatus, outdated) = await SubmitAsync(null, new { image, finger = "RightIndex", consentVersion = "0" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, outdatedStatus);
        Assert.Equal("kiosk.fingerprint_consent_outdated", outdated.GetProperty("code").GetString());
        Assert.Equal("Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.", outdated.GetProperty("title").GetString());

        var (missingStatus, missing) = await SubmitAsync(null, new { image = "", finger = "RightIndex", consentVersion = "1" });
        AssertFieldError(missingStatus, missing, "fingerprint.image", "Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại.");

        // Ảnh chữ ký tay (PNG màu có lớp trong suốt) không phải ảnh của máy đọc.
        var (invalidStatus, invalid) = await SubmitAsync(
            null, new { image = Convert.ToBase64String(TestPng.Signature()), finger = "RightIndex", consentVersion = "1" });
        AssertFieldError(invalidStatus, invalid, "fingerprint.image", "Ảnh điểm chỉ không hợp lệ.");

        var (blankStatus, blank) = await SubmitAsync(null, new { image = Convert.ToBase64String(WhiteGrayPng()), finger = "RightIndex", consentVersion = "1" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blankStatus);
        Assert.Equal("consent_forms.fingerprint_blank", blank.GetProperty("code").GetString());
        Assert.Equal("Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.", blank.GetProperty("title").GetString());

        Assert.Equal("0", (await QueryAsync("SELECT CAST(COUNT(*) AS nvarchar(10)) FROM AuditLogs WHERE Action IN ('Kiosk.Submitted', 'Kiosk.LookupFailed')"))[0][0]);
        Assert.Equal(savedBefore, await CountSavedAsync());

        // Mười tên ngón tay (đúng từng chữ) đều được nhận; CSDL lưu và trang chi tiết phiếu trả về đúng tên đã gửi.
        var receptionist = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;
        string[] names = ["RightThumb", "RightIndex", "RightMiddle", "RightRing", "RightLittle", "LeftThumb", "LeftIndex", "LeftMiddle", "LeftRing", "LeftLittle"];
        foreach (var name in names)
        {
            var (acceptedStatus, accepted) = await SubmitAsync(null, new { image, finger = name, consentVersion = "1" });
            Assert.True(acceptedStatus == HttpStatusCode.OK, accepted.ToString());
            var stored = await QueryAsync(
                "SELECT s.Finger FROM ConsentSignatures s JOIN ConsentForms f ON f.Id = s.FormId WHERE f.BundleId = @id AND s.Role = 'Patient'",
                accepted.GetProperty("bundleId").GetString());
            Assert.Equal([name, name, name], stored.Select(row => row[0]));
            var formId = accepted.GetProperty("forms")[0].GetProperty("id").GetString();
            var (detailStatus, detail) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/consent-forms/{formId}", receptionist);
            Assert.True(detailStatus == HttpStatusCode.OK, detail.ToString());
            Assert.Equal(name, Assert.Single(detail.GetProperty("signatures").EnumerateArray()).GetProperty("finger").GetString());
        }

        // Ô ảnh chữ ký tay rỗng (hoặc chỉ dấu cách) gửi kèm điểm chỉ không bị coi là gửi cả hai.
        foreach (var empty in new[] { string.Empty, " " })
        {
            var (acceptedStatus, accepted) = await SubmitAsync(empty, new { image, finger = "LeftThumb", consentVersion = "1" });
            Assert.True(acceptedStatus == HttpStatusCode.OK, accepted.ToString());
        }
    }

    /// <summary>Số phiếu, chữ ký, hồ sơ người bệnh và dòng nhật ký về kiosk, phiếu, hồ sơ đang có trong CSDL.</summary>
    private async Task<string?[]> CountSavedAsync() =>
        (await QueryAsync(
            "SELECT CAST((SELECT COUNT(*) FROM ConsentForms) AS nvarchar(10)), CAST((SELECT COUNT(*) FROM ConsentSignatures) AS nvarchar(10)), " +
            "CAST((SELECT COUNT(*) FROM Patients) AS nvarchar(10)), CAST((SELECT COUNT(*) FROM AuditLogs WHERE Action LIKE 'Kiosk.%' " +
            "OR Action LIKE 'ConsentForms.%' OR EntityType IN ('ConsentForm', 'ConsentSignature', 'Patient')) AS nvarchar(10))"))[0];

    private static void AssertFieldError(HttpStatusCode status, JsonElement problem, string field, string message)
    {
        Assert.True(status == HttpStatusCode.BadRequest, problem.ToString());
        Assert.Equal("validation", problem.GetProperty("code").GetString());
        Assert.Equal([message], problem.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>Phiếu gửi từ kiosk cho ba mẫu đã chọn, người bệnh mới (quét thẻ CCCD, dữ liệu giả lập).</summary>
    private static object Submit(Dictionary<string, string> templates, string? image, object fingerprint) => new
    {
        identity = new
        {
            method = "CitizenIdCard",
            dateOfBirth = "1985-03-12",
            citizenId = $"079085{Random.Shared.Next(100000, 999999)}",
            card = new { fullName = "Hoàng Văn Điểm Chỉ (giả lập)", gender = "Male", permanentAddress = "Số 10 Đường Thử Nghiệm, Phường Mẫu" },
        },
        phoneNumber = "0900000456",
        forms = new object[]
        {
            new { templateId = templates["QT-KNGT-BM02"], data = new { careScheme = "nonInsurance" } },
            new
            {
                templateId = templates["TTNB-NGOAITRU"],
                data = new
                {
                    ethnicity = "Kinh",
                    religion = "buddhism",
                    educationLevel = "12/12",
                    occupation = "Kỹ sư",
                    familyName = "Hoàng Thị Nhà (giả lập)",
                    familyRelationship = "Vợ",
                    familyPhone = "0900000457",
                    familyIsEmergencyContact = "yes",
                },
            },
            new { templateId = templates["TUVAN-CONGTT"], data = new { }, decision = "Agreed" },
        },
        statement = Statement,
        image,
        fingerprint,
    };

    /// <summary>Ảnh xám trắng trơn 300 × 400: máy đọc không lấy được dấu.</summary>
    private static byte[] WhiteGrayPng()
    {
        var raw = new byte[400 * 301];
        for (var y = 0; y < 400; y++)
        {
            Array.Fill(raw, (byte)255, (y * 301) + 1, 300);
        }

        return TestPng.Build(300, 400, bitDepth: 8, colorType: 0, raw);
    }

    /// <summary>Tài khoản kiosk mới của Khoa Khám bệnh (đã đổi mật khẩu lần đầu).</summary>
    private async Task<string> NewKioskAccountAsync()
    {
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", _admin);
        var kioskRole = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "KIOSK").GetProperty("id").GetString();
        var (_, departments) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/departments", _admin);
        var kkb = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "KKB").GetProperty("id").GetString();
        var userName = $"kiosk.{Guid.NewGuid():N}"[..20];
        var (created, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", _admin, new
        {
            userName,
            fullName = "Kiosk Khoa Khám bệnh",
            departmentId = kkb,
            roleIds = new[] { kioskRole },
            password = TemporaryPassword,
        });
        Assert.True(created == HttpStatusCode.Created, user.ToString());
        var login = await _client.LoginAsync(userName, TemporaryPassword);
        var (changed, session) = await _client.SendJsonAsync(
            HttpMethod.Post, "/api/v1/auth/change-password", login.AccessToken,
            new { currentPassword = TemporaryPassword, newPassword = KioskPassword });
        Assert.True(changed == HttpStatusCode.OK, session.ToString());
        return session.GetProperty("accessToken").GetString()!;
    }

    private async Task<Dictionary<string, string>> ConfigureKioskTemplatesAsync()
    {
        var (_, templates) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates", _admin);
        var ids = new[] { "QT-KNGT-BM02", "TTNB-NGOAITRU", "TUVAN-CONGTT" }.ToDictionary(
            code => code,
            code => templates.EnumerateArray().Single(t => t.GetProperty("code").GetString() == code).GetProperty("id").GetString()!);
        var (saved, settings) = await _client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/kiosk", _admin, new { templateIds = ids.Values.ToArray() });
        Assert.True(saved == HttpStatusCode.OK, settings.ToString());
        return ids;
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

    private sealed record PdfImage(int Width, int Height, string ColorSpace, int BitsPerComponent, bool HasMask);

    /// <summary>Các ảnh (XObject /Image) mà trang PDF dùng, mỗi ảnh một lần.</summary>
    private static List<PdfImage> PdfImages(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        var seen = new HashSet<PdfObjectID>();
        var images = new List<PdfImage>();
        foreach (var page in document.Pages.Cast<PdfPage>())
        {
            if (page.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject") is not { } objects)
            {
                continue;
            }

            foreach (var key in objects.Elements.Keys)
            {
                if (objects.Elements[key] is PdfReference { Value: PdfDictionary image } reference
                    && image.Elements.GetName("/Subtype") == "/Image"
                    && seen.Add(reference.ObjectID))
                {
                    images.Add(new PdfImage(
                        image.Elements.GetInteger("/Width"),
                        image.Elements.GetInteger("/Height"),
                        image.Elements.GetName("/ColorSpace"),
                        image.Elements.GetInteger("/BitsPerComponent"),
                        image.Elements.ContainsKey("/SMask") || image.Elements.ContainsKey("/Mask")));
                }
            }
        }

        return images;
    }
}
