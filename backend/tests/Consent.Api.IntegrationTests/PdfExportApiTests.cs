using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Xuất PDF phiếu đã ký ra thư mục theo quy tắc đặt tên (quyết định 113) với SQL Server thật: quyền, phạm vi khoa, tên file theo quy
/// tắc, file khớp PDF đã ký, nhật ký mỗi lần tải, sửa quy tắc; ghi nhận phiếu đã xuất, lọc phiếu chưa xuất, thư mục con theo mã mẫu
/// (quyết định 114). Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PdfExportApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string EncounterNo = "TN-XP-1";
    private const string PatientCode = "BN-XP-0001";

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

    /// <summary>
    /// Tiếp đón (khoa Khám bệnh) lập, cho ký và xác nhận một phiếu CK-01 cho người bệnh demo; gắn lượt tiếp nhận và mã y tế của người
    /// bệnh (các bước đã có test riêng) thẳng trong CSDL khi có <paramref name="encounterNo"/>. Trả về mã phiếu.
    /// </summary>
    private async Task<string> CompletedCk01Async(string receptionist, string? encounterNo = EncounterNo)
    {
        var (_, patients) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", receptionist);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString()!;
        var (_, available) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var templateId = available.EnumerateArray()
            .Single(t => t.GetProperty("templateCode").GetString() == "CK-01").GetProperty("templateId").GetString()!;
        var (createdStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId });
        Assert.True(createdStatus == HttpStatusCode.Created, created.ToString());
        var id = created.GetProperty("id").GetString()!;
        var form = $"/api/v1/consent-forms/{id}";
        await _client.SendJsonAsync(HttpMethod.Put, form, receptionist, new
        {
            data = new
            {
                examType = "bhyt",
                insuranceNumber = "DN4790000000001",
                insuranceValidFrom = "2026-01-01",
                insuranceValidTo = "2026-12-31",
                primaryCareFacility = "Trạm Y tế Phường Mẫu",
                referralPaper = "no",
                acknowledged = true,
            },
            signerKind = "Patient",
        });
        var (submitted, submittedBody) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/submit", receptionist);
        Assert.True(submitted == HttpStatusCode.OK, submittedBody.ToString());
        var (_, session) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/signing-session", receptionist);
        var image = Convert.ToBase64String(TestPng.Signature());
        var (signed, signedBody) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{form}/patient-signature", session.GetProperty("token").GetString(),
            new { decision = "Agreed", image, statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.True(signed == HttpStatusCode.OK, signedBody.ToString());
        var (completed, completedBody) = await _client.SendJsonAsync(HttpMethod.Post, $"{form}/complete", receptionist, new { image });
        Assert.True(completed == HttpStatusCode.OK, completedBody.ToString());

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE ConsentForms SET EncounterNo = @encounterNo WHERE Id = @formId; UPDATE Patients SET PatientCode = @patientCode WHERE Id = @patientId;",
            connection);
        command.Parameters.AddWithValue("@encounterNo", (object?)encounterNo ?? DBNull.Value);
        command.Parameters.AddWithValue("@formId", Guid.Parse(id));
        command.Parameters.AddWithValue("@patientCode", PatientCode);
        command.Parameters.AddWithValue("@patientId", Guid.Parse(patientId));
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private async Task<object?> ScalarAsync(string query, string formId)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@id", formId);
        return await command.ExecuteScalarAsync();
    }

    private async Task<HttpResponseMessage> DownloadAsync(string token, string formId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/exports/pdf/{formId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private static JsonElement ItemOf(JsonElement list, string formId) =>
        list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("formId").GetString() == formId);

    [Fact]
    public async Task Export_ListsTodaysForms_WithTheRuleName_ReturnsTheSignedPdf_AndRecordsEachDownload()
    {
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var reporter = await LoginDemoAsync("baocao.demo");
        var departmentHead = await LoginDemoAsync("truongkhoa.demo");
        var formId = await CompletedCk01Async(receptionist);

        // Tiếp đón không có quyền xuất dữ liệu; trưởng khoa Nội chỉ xuất được phiếu của khoa mình.
        var (forbidden, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf", receptionist);
        using var forbiddenFile = await DownloadAsync(receptionist, formId);
        var (ownStatus, ownDepartment) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf", departmentHead);
        using var otherDepartmentFile = await DownloadAsync(departmentHead, formId);
        Assert.True(ownStatus == HttpStatusCode.OK, ownDepartment.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenFile.StatusCode);
        Assert.DoesNotContain(ownDepartment.GetProperty("items").EnumerateArray(), i => i.GetProperty("formId").GetString() == formId);
        Assert.Equal(HttpStatusCode.NotFound, otherDepartmentFile.StatusCode);

        var (listStatus, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf", reporter);
        Assert.True(listStatus == HttpStatusCode.OK, list.ToString());
        var sha256 = (string)(await ScalarAsync("SELECT SignedPdfSha256 FROM ConsentForms WHERE Id = @id", formId))!;
        var item = ItemOf(list, formId);
        Assert.Equal(
            ("{SoTiepNhan}-{MaNguoiBenh}", $"{EncounterNo}-{PatientCode}.pdf", sha256, JsonValueKind.Null),
            (list.GetProperty("rule").GetString(), item.GetProperty("fileName").GetString(), item.GetProperty("sha256").GetString(),
                item.GetProperty("problem").ValueKind));
        Assert.Equal(
            ("CK-01", JsonValueKind.Null, 0),
            (item.GetProperty("folder").GetString(), item.GetProperty("lastExportedAtUtc").ValueKind, item.GetProperty("exportCount").GetInt32()));
        Assert.False(item.GetProperty("canFillPatientCode").GetBoolean());

        using var file = await DownloadAsync(reporter, formId);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"{EncounterNo}-{PatientCode}.pdf", file.Content.Headers.ContentDisposition!.FileName?.Trim('"'));
        Assert.True(file.Headers.CacheControl!.NoStore);
        // Quyết định 115: file xuất là PDF đã ký được đóng watermark người xuất, nên khác bản lưu; mã băm của
        // bản đã ký đi kèm trong thông tin PDF để trình duyệt nhận ra file đã có trong thư mục.
        var content = await file.Content.ReadAsByteArrayAsync();
        Assert.NotEqual(sha256, Convert.ToHexStringLower(SHA256.HashData(content)));
        var marker = Regex.Matches(Encoding.Latin1.GetString(content), @"/ConsentSignedPdfSha256\s*\(([0-9a-f]{64})\)");
        Assert.Equal(sha256, Assert.Single(marker).Groups[1].Value);
        using (var stamped = PdfReader.Open(new MemoryStream(content), PdfDocumentOpenMode.Import))
        {
            Assert.True(stamped.PageCount >= 1);
        }
        var details = (string?)await ScalarAsync(
            "SELECT Details FROM AuditLogs WHERE Action = 'ConsentForms.PdfExported' AND EntityId = @id", formId);
        Assert.Contains($"{EncounterNo}-{PatientCode}.pdf", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rule_OnlySettingsManagersChangeIt_ItIsAudited_AndAppliesImmediately()
    {
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var reporter = await LoginDemoAsync("baocao.demo");
        var admin = await _client.LoginAsAdministratorAsync();
        var formId = await CompletedCk01Async(receptionist, encounterNo: null);

        var (beforeStatus, before) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf", reporter);
        using var beforeFile = await DownloadAsync(reporter, formId);
        Assert.True(beforeStatus == HttpStatusCode.OK, before.ToString());
        Assert.Equal("Phiếu chưa gắn lượt tiếp nhận.", ItemOf(before, formId).GetProperty("problem").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, beforeFile.StatusCode);

        var (ruleStatus, rule) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf/rule", reporter);
        var (reporterPut, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/exports/pdf/rule", reporter, new { rule = "{SoPhieu}" });
        var (invalidStatus, invalid) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/exports/pdf/rule", admin, new { rule = "{SoPhieu}/{MaMau}" });
        var (savedStatus, saved) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/exports/pdf/rule", admin, new { rule = " {sophieu}_{MaMau} " });

        Assert.Equal(HttpStatusCode.OK, ruleStatus);
        Assert.Equal(("{SoTiepNhan}-{MaNguoiBenh}", true, 7), (rule.GetProperty("rule").GetString(), rule.GetProperty("isDefault").GetBoolean(),
            rule.GetProperty("placeholders").GetArrayLength()));
        Assert.Equal(HttpStatusCode.Forbidden, reporterPut);
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatus);
        Assert.True(invalid.GetProperty("errors").TryGetProperty("rule", out _), invalid.ToString());
        Assert.True(savedStatus == HttpStatusCode.OK, saved.ToString());
        Assert.Equal(("{SoPhieu}_{MaMau}", false), (saved.GetProperty("rule").GetString(), saved.GetProperty("isDefault").GetBoolean()));
        Assert.Equal(1, await ScalarAsync(
            "SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'SystemSetting' AND Action = 'Create' AND UserName = 'admin' AND Details LIKE N'%' + @id + N'%'",
            "PdfExport.FileNameRule"));

        var formNo = (string)(await ScalarAsync("SELECT FormNo FROM ConsentForms WHERE Id = @id", formId))!;
        var (_, after) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf", reporter);
        using var afterFile = await DownloadAsync(reporter, formId);
        Assert.Equal($"{formNo}_CK-01.pdf", ItemOf(after, formId).GetProperty("fileName").GetString());
        Assert.Equal(HttpStatusCode.OK, afterFile.StatusCode);
        Assert.Equal($"{formNo}_CK-01.pdf", afterFile.Content.Headers.ContentDisposition!.FileName?.Trim('"'));
    }

    [Fact]
    public async Task MarkExported_OnlyByExportersInScope_ThenTheListShowsIt_AndFiltersByIt()
    {
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var reporter = await LoginDemoAsync("baocao.demo");
        var departmentHead = await LoginDemoAsync("truongkhoa.demo");
        var formId = await CompletedCk01Async(receptionist);
        var other = await CompletedCk01Async(receptionist);
        var marked = $"/api/v1/exports/pdf/{formId}/exported";
        const string FirstPath = @"PDF phiếu\CK-01\TN-XP-1-BN-XP-0001.pdf";

        var (receptionistStatus, _) = await _client.SendJsonAsync(HttpMethod.Post, marked, receptionist, new { path = FirstPath });
        var (otherDepartment, _) = await _client.SendJsonAsync(HttpMethod.Post, marked, departmentHead, new { path = FirstPath });
        var (unknown, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/exports/pdf/{Guid.NewGuid()}/exported", reporter, new { path = FirstPath });
        var (noPath, noPathBody) = await _client.SendJsonAsync(HttpMethod.Post, marked, reporter, new { path = " " });
        var (first, firstBody) = await _client.SendJsonAsync(HttpMethod.Post, marked, reporter, new { path = FirstPath });

        Assert.Equal(HttpStatusCode.Forbidden, receptionistStatus);
        Assert.Equal(HttpStatusCode.NotFound, otherDepartment);
        Assert.Equal(HttpStatusCode.NotFound, unknown);
        Assert.Equal(HttpStatusCode.BadRequest, noPath);
        Assert.True(noPathBody.GetProperty("errors").TryGetProperty("path", out _), noPathBody.ToString());
        Assert.True(first == HttpStatusCode.NoContent, firstBody.ToString());

        var (_, notExported) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf?exported=false", reporter);
        var (_, exported) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf?exported=true", reporter);
        Assert.DoesNotContain(notExported.GetProperty("items").EnumerateArray(), i => i.GetProperty("formId").GetString() == formId);
        Assert.Contains(notExported.GetProperty("items").EnumerateArray(), i => i.GetProperty("formId").GetString() == other);
        Assert.DoesNotContain(exported.GetProperty("items").EnumerateArray(), i => i.GetProperty("formId").GetString() == other);
        var item = ItemOf(exported, formId);
        Assert.Equal(
            (JsonValueKind.String, 1, FirstPath, "Báo cáo Demo", "CK-01"),
            (item.GetProperty("lastExportedAtUtc").ValueKind, item.GetProperty("exportCount").GetInt32(),
                item.GetProperty("lastExportedPath").GetString(), item.GetProperty("lastExportedByName").GetString(),
                item.GetProperty("folder").GetString()));

        // Xuất lại: cập nhật lần gần nhất, tăng số lần; vẫn một dòng cho phiếu.
        var (again, againBody) = await _client.SendJsonAsync(HttpMethod.Post, marked, reporter, new { path = @"PDF lần 2\CK-01\TN-XP-1-BN-XP-0001.pdf" });
        Assert.True(again == HttpStatusCode.NoContent, againBody.ToString());
        var (_, all) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf", reporter);
        Assert.Equal(
            (2, @"PDF lần 2\CK-01\TN-XP-1-BN-XP-0001.pdf"),
            (ItemOf(all, formId).GetProperty("exportCount").GetInt32(), ItemOf(all, formId).GetProperty("lastExportedPath").GetString()));
        Assert.Equal(1, await ScalarAsync("SELECT COUNT(*) FROM ConsentFormPdfExports WHERE FormId = @id", formId));
    }

    [Fact]
    public async Task PatientCodes_NeedTheExportPermission_OneToFiftyForms_AndAConnectedPatientInfoApi()
    {
        var receptionist = await LoginDemoAsync("tiepdon.demo");
        var reporter = await LoginDemoAsync("baocao.demo");
        const string Url = "/api/v1/exports/pdf/patient-codes";
        var one = new { formIds = new[] { Guid.NewGuid() } };

        var (forbidden, _) = await _client.SendJsonAsync(HttpMethod.Post, Url, receptionist, one);
        var (none, noneBody) = await _client.SendJsonAsync(HttpMethod.Post, Url, reporter, new { formIds = Array.Empty<Guid>() });
        var (tooMany, tooManyBody) = await _client.SendJsonAsync(
            HttpMethod.Post, Url, reporter, new { formIds = Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()).ToArray() });
        // Môi trường kiểm thử này không cấu hình API thông tin người bệnh: không tra được HIS.
        var (disabled, disabledBody) = await _client.SendJsonAsync(HttpMethod.Post, Url, reporter, one);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden);
        Assert.Equal(HttpStatusCode.BadRequest, none);
        Assert.True(noneBody.GetProperty("errors").TryGetProperty("formIds", out _), noneBody.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, tooMany);
        Assert.True(tooManyBody.GetProperty("errors").TryGetProperty("formIds", out _), tooManyBody.ToString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, disabled);
        Assert.Equal("pdf_export.his_disabled", disabledBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task List_RefusesAnInvalidRange()
    {
        var reporter = await LoginDemoAsync("baocao.demo");

        var (reversed, reversedBody) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf?from=2026-12-10&to=2026-12-09", reporter);
        var (tooLong, tooLongBody) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/exports/pdf?from=2026-11-01&to=2026-12-09", reporter);

        Assert.Equal(HttpStatusCode.BadRequest, reversed);
        Assert.True(reversedBody.GetProperty("errors").TryGetProperty("to", out _), reversedBody.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, tooLong);
        Assert.True(tooLongBody.GetProperty("errors").TryGetProperty("from", out _), tooLongBody.ToString());
    }
}
