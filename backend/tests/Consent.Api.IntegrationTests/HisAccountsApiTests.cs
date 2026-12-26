using System.Net;
using System.Text;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Infrastructure.PatientSource;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>Kiểm soát tài khoản HIS (quyết định 149) qua API thông tin người bệnh giả lập. Dữ liệu giả lập.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class HisAccountsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/v1/his-accounts";
    private readonly FakeHisApi _his = new();
    private DatabaseApiFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new DatabaseApiFactory(
            sql,
            new Dictionary<string, string?>
            {
                ["PatientSource:Provider"] = "Api",
                ["PatientSource:BaseUrl"] = "https://thongtinbn.gia-lap.local/goc/",
                ["PatientSource:ApiKey"] = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001",
            },
            services => services.Replace(ServiceDescriptor.Singleton(new PatientSourceHttp(_his))));
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Administrator_SeesAccountsAndTheirPermissions_AndEachViewIsAudited()
    {
        var admin = await _client.LoginAsAdministratorAsync();

        var (listStatus, accounts) = await _client.SendJsonAsync(HttpMethod.Get, Path, admin);
        var (status, tables) = await _client.SendJsonAsync(HttpMethod.Post, Path + "/permissions", admin, new { accountName = " tk.mot " });
        var (_, audit) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/audit-logs?action=HisAccounts.PermissionsViewed", admin);

        Assert.Equal(HttpStatusCode.OK, listStatus);
        Assert.Equal(["tk.hai", "tk.mot"], accounts.EnumerateArray().Select(a => a.GetProperty("accountName").GetString()));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Màn hình", tables[0].GetProperty("rows")[0][0].GetString());
        Assert.Contains("\"accountName\":\"tk.mot\"", _his.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("tk.mot", _his.Url, StringComparison.Ordinal);
        Assert.Contains("tk.mot", audit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutThePermission_IsForbidden_AndHisIsNotCalled()
    {
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (list, _) = await _client.SendJsonAsync(HttpMethod.Get, Path, nurse);
        var (permissions, _) = await _client.SendJsonAsync(HttpMethod.Post, Path + "/permissions", nurse, new { accountName = "tk.mot" });

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (list, permissions));
        Assert.Equal("", _his.Url);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotImplemented, "his_accounts.not_configured")]
    [InlineData(HttpStatusCode.NotFound, "his_accounts.not_configured")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "his_accounts.unavailable")]
    [InlineData(HttpStatusCode.OK, "his_accounts.unavailable")]
    public async Task HisErrors_AreExplained(HttpStatusCode hisStatus, string code)
    {
        var admin = await _client.LoginAsAdministratorAsync();
        _his.Failure = hisStatus;

        var (status, error) = await _client.SendJsonAsync(HttpMethod.Get, Path, admin);
        var (permissionsStatus, permissionsError) = await _client.SendJsonAsync(HttpMethod.Post, Path + "/permissions", admin, new { accountName = "tk.mot" });
        var (invalid, _) = await _client.SendJsonAsync(HttpMethod.Post, Path + "/permissions", admin, new { accountName = " " });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity), (status, permissionsStatus));
        Assert.Equal((code, code), (error.GetProperty("code").GetString(), permissionsError.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, invalid);
    }

    private sealed class FakeHisApi : HttpMessageHandler
    {
        public HttpStatusCode? Failure { get; set; }

        public string Url { get; private set; } = "";

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.ToString();
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var json = Failure is not null
                ? "{}"
                : Url.EndsWith("/permissions", StringComparison.Ordinal)
                    ? """{"tables":[{"columns":["Nhom","TenQuyen"],"rows":[["Màn hình","Màn hình A (giả lập)"]],"truncated":false}]}"""
                    : """{"items":[{"accountName":"tk.mot","fullName":"Người Dùng Một (giả lập)","isActive":true},{"accountName":"tk.hai"},{"accountName":" "}]}""";
            return new HttpResponseMessage(Failure ?? HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
