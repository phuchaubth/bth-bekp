using System.Net;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Infrastructure.PatientSource;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Nơi lưu PDF phiếu trong EMR theo mẫu phiếu (quyết định 101): danh mục EMR lấy qua API thông tin người bệnh giả lập theo
/// đúng hợp đồng <c>GET api/v1/emr/document-types</c> và <c>GET api/v1/emr/folders</c>, với SQL Server thật. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EmrMappingApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string ApiKey = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001";
    private readonly FakeEmrApi _api = new();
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
                ["PatientSource:ApiKey"] = ApiKey,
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

    private async Task<string> LoginDemoAsync(string userName)
    {
        var login = await _client.LoginAsync(userName, TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, login.Status);
        return login.AccessToken!;
    }

    private async Task<string> TemplateIdAsync(string token, string code)
    {
        var (_, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/template-mappings", token);
        return list.EnumerateArray().Single(t => t.GetProperty("templateCode").GetString() == code).GetProperty("templateId").GetString()!;
    }

    [Fact]
    public async Task Catalog_ComesFromHis_AndAChosenTypeAndFolderAreStoredWithTheirCodes()
    {
        var manager = await LoginDemoAsync("mauphieu.demo");

        var (catalogStatus, catalog) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/catalog", manager);
        Assert.True(catalogStatus == HttpStatusCode.OK, catalog.ToString());
        Assert.Equal(["14", "7"], catalog.GetProperty("documentTypes").EnumerateArray().Select(t => t.GetProperty("id").GetString()));
        Assert.Equal(
            [("40", (string?)null), ("43", "40")],
            catalog.GetProperty("folders").EnumerateArray().Select(f => (f.GetProperty("id").GetString(), f.GetProperty("parentId").GetString())));
        Assert.Equal(ApiKey, _api.ApiKey);

        var (_, before) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/template-mappings", manager);
        Assert.NotEmpty(before.EnumerateArray());
        Assert.All(before.EnumerateArray(), t => Assert.Equal(JsonValueKind.Null, t.GetProperty("target").ValueKind));
        Assert.Equal(
            before.EnumerateArray().Select(t => t.GetProperty("templateCode").GetString()).Order(StringComparer.Ordinal),
            before.EnumerateArray().Select(t => t.GetProperty("templateCode").GetString()));

        var templateId = await TemplateIdAsync(manager, "CK-01");
        var (setStatus, set) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "14", folderId = " 43 " });
        Assert.True(setStatus == HttpStatusCode.OK, set.ToString());
        var target = set.GetProperty("target");
        Assert.Equal(
            ("14", "DEMO", "Phiếu mẫu (giả lập)", "43", "Phiếu đồng thuận (giả lập)", "PK"),
            (target.GetProperty("documentTypeId").GetString(), target.GetProperty("documentTypeCode").GetString(),
                target.GetProperty("documentTypeName").GetString(), target.GetProperty("folderId").GetString(),
                target.GetProperty("folderName").GetString(), target.GetProperty("folderGroupName").GetString()));

        // Đổi sang loại khác: cập nhật đúng dòng cũ, không thêm dòng.
        var (changeStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "7", folderId = "40" });
        Assert.Equal(HttpStatusCode.OK, changeStatus);
        var (_, after) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/template-mappings", manager);
        var mapped = after.EnumerateArray().Single(t => t.GetProperty("templateId").GetString() == templateId).GetProperty("target");
        Assert.Equal(("7", "PCD", null), (mapped.GetProperty("documentTypeId").GetString(), mapped.GetProperty("documentTypeCode").GetString(),
            mapped.GetProperty("folderGroupName").GetString()));
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM TemplateEmrMappings"));
        Assert.True(await CountAsync("SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'TemplateEmrMapping'") >= 2);

        var (clearStatus, _) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/emr/template-mappings/{templateId}", manager);
        Assert.Equal(HttpStatusCode.NoContent, clearStatus);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM TemplateEmrMappings"));
    }

    [Fact]
    public async Task ASelectionNoLongerInTheHisCatalog_IsRefused()
    {
        var manager = await LoginDemoAsync("mauphieu.demo");
        var templateId = await TemplateIdAsync(manager, "CK-01");

        var (typeStatus, type) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "99", folderId = "43" });
        var (folderStatus, folder) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "14", folderId = "99" });
        var (emptyStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "14", folderId = " " });
        var (missingStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{Guid.NewGuid()}", manager, new { documentTypeId = "14", folderId = "43" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, typeStatus);
        Assert.Contains("emr.document_type_not_found", type.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, folderStatus);
        Assert.Contains("emr.folder_not_found", folder.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, emptyStatus);
        Assert.Equal(HttpStatusCode.NotFound, missingStatus);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM TemplateEmrMappings"));
    }

    [Fact]
    public async Task HisDown_CannotSave_ButClearingStillWorks()
    {
        var manager = await LoginDemoAsync("mauphieu.demo");
        var templateId = await TemplateIdAsync(manager, "CK-01");
        var (okStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "14", folderId = "43" });
        Assert.Equal(HttpStatusCode.OK, okStatus);
        _api.Down = true;

        var (catalogStatus, catalogBody) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/catalog", manager);
        var (setStatus, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", manager, new { documentTypeId = "7", folderId = "40" });
        var (listStatus, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/template-mappings", manager);
        var (clearStatus, _) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/emr/template-mappings/{templateId}", manager);

        // 422, không phải 503: giao diện coi 503 là hệ thống đang bảo trì.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, catalogStatus);
        Assert.Equal("emr.unavailable", catalogBody.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, setStatus);
        Assert.Equal(HttpStatusCode.OK, listStatus);
        Assert.Equal(
            "14",
            list.EnumerateArray().Single(t => t.GetProperty("templateId").GetString() == templateId)
                .GetProperty("target").GetProperty("documentTypeId").GetString());
        Assert.Equal(HttpStatusCode.NoContent, clearStatus);
    }

    [Fact]
    public async Task OnlyTemplateManagers_ChangeTheMapping_OrReadTheCatalog()
    {
        var nurse = await LoginDemoAsync("dieuduong.demo");
        var manager = await LoginDemoAsync("mauphieu.demo");
        var templateId = await TemplateIdAsync(manager, "CK-01");

        var (catalog, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/catalog", nurse);
        var (set, _) = await _client.SendJsonAsync(
            HttpMethod.Put, $"/api/v1/emr/template-mappings/{templateId}", nurse, new { documentTypeId = "14", folderId = "43" });
        var (clear, _) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/emr/template-mappings/{templateId}", nurse);
        var (anonymous, _) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/emr/template-mappings", null);

        Assert.Equal(HttpStatusCode.Forbidden, catalog);
        Assert.Equal(HttpStatusCode.Forbidden, set);
        Assert.Equal(HttpStatusCode.Forbidden, clear);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous);
    }

    private async Task<int> CountAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private sealed class FakeEmrApi : HttpMessageHandler
    {
        public bool Down { get; set; }

        public string? ApiKey { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Down)
            {
                throw new HttpRequestException("Không kết nối được (giả lập).");
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            ApiKey = request.Headers.TryGetValues("X-Api-Key", out var keys) ? keys.Single() : null;
            object items = request.RequestUri!.ToString() switch
            {
                "https://thongtinbn.gia-lap.local/api/v1/emr/document-types" => new object[]
                {
                    new { id = "14", code = "DEMO", name = "Phiếu mẫu (giả lập)" },
                    new { id = "7", code = "PCD", name = "Phiếu cam đoan (giả lập)" },
                },
                "https://thongtinbn.gia-lap.local/api/v1/emr/folders" => new object[]
                {
                    new { id = "40", name = "Hồ sơ ngoại trú (giả lập)", groupName = (string?)null, parentId = (string?)null, level = 1, sortOrder = 1 },
                    new { id = "43", name = "Phiếu đồng thuận (giả lập)", groupName = (string?)"PK", parentId = (string?)"40", level = 2, sortOrder = 2 },
                },
                var url => throw new InvalidOperationException("Địa chỉ lạ: " + url),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { items }, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
            });
        }
    }
}
