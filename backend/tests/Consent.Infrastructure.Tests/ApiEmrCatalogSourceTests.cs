using System.Net;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Infrastructure.PatientSource;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>Lấy danh mục loại tài liệu và cây thư mục EMR của HIS qua API thông tin người bệnh (quyết định 101). Dữ liệu giả lập.</summary>
public sealed class ApiEmrCatalogSourceTests
{
    private static readonly PatientSourceOptions Settings = new()
    {
        Provider = "Api",
        BaseUrl = "https://thongtinbn.gia-lap.local/goc/",
        ApiKey = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001",
    };

    private const string Types =
        """
        {"items":[
          {"id":" 14 ","code":" DEMO ","name":" Phiếu mẫu (giả lập) "},
          {"id":"7","code":"PCD","name":null},
          {"id":"","code":"KHONGID","name":"x"},
          {"id":"9","code":" ","name":"Không mã"}
        ]}
        """;

    private const string Folders =
        """
        {"items":[
          {"id":"40","name":"Hồ sơ ngoại trú (giả lập)","groupName":null,"parentId":null,"level":1,"sortOrder":1},
          {"id":" 43 ","name":" Phiếu đồng thuận (giả lập) ","groupName":" PK ","parentId":" 40 ","level":2,"sortOrder":2},
          {"id":"44","name":null,"groupName":"  ","parentId":"","level":null,"sortOrder":null},
          {"id":null,"name":"Không ID"}
        ]}
        """;

    [Fact]
    public async Task Found_ReadsBothCatalogs_DroppingRowsWithoutKeys_AndSendsTheKeyInTheHeader()
    {
        var handler = new StubHandler(new() { ["document-types"] = (HttpStatusCode.OK, Types), ["folders"] = (HttpStatusCode.OK, Folders) });

        var catalog = await Create(handler).GetAsync(CancellationToken.None);

        Assert.Equal(EmrCatalogStatus.Found, catalog.Status);
        Assert.Equal(
            [new ExternalEmrDocumentType("14", "DEMO", "Phiếu mẫu (giả lập)"), new ExternalEmrDocumentType("7", "PCD", "PCD")],
            catalog.DocumentTypes);
        Assert.Equal(
            [
                new ExternalEmrFolder("40", "Hồ sơ ngoại trú (giả lập)", null, null, 1, 1),
                new ExternalEmrFolder("43", "Phiếu đồng thuận (giả lập)", "PK", "40", 2, 2),
                new ExternalEmrFolder("44", "44", null, null, null, null),
            ],
            catalog.Folders);
        Assert.Equal(
            ["https://thongtinbn.gia-lap.local/goc/api/v1/emr/document-types", "https://thongtinbn.gia-lap.local/goc/api/v1/emr/folders"],
            handler.Urls);
        Assert.All(handler.ApiKeys, k => Assert.Equal(Settings.ApiKey, k));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotImplemented, HttpStatusCode.OK, EmrCatalogStatus.NotConfigured)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.NotImplemented, EmrCatalogStatus.NotConfigured)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK, EmrCatalogStatus.Unavailable)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity, EmrCatalogStatus.Unavailable)]
    [InlineData(HttpStatusCode.Unauthorized, HttpStatusCode.OK, EmrCatalogStatus.Unavailable)]
    public async Task EitherCatalogFailing_FailsTheWholeCatalog(HttpStatusCode types, HttpStatusCode folders, EmrCatalogStatus expected)
    {
        var handler = new StubHandler(new() { ["document-types"] = (types, Types), ["folders"] = (folders, Folders) });

        var catalog = await Create(handler).GetAsync(CancellationToken.None);

        Assert.Equal(expected, catalog.Status);
        Assert.Empty(catalog.DocumentTypes);
        Assert.Empty(catalog.Folders);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("""{"items":"khong-phai-danh-sach"}""")]
    public async Task UnexpectedBodies_AreUnavailable(string body)
    {
        var handler = new StubHandler(new() { ["document-types"] = (HttpStatusCode.OK, Types), ["folders"] = (HttpStatusCode.OK, body) });

        Assert.Equal(EmrCatalogStatus.Unavailable, (await Create(handler).GetAsync(CancellationToken.None)).Status);
    }

    [Fact]
    public async Task NetworkError_IsUnavailable()
    {
        var catalog = await Create(new StubHandler(null)).GetAsync(CancellationToken.None);

        Assert.Equal(EmrCatalogStatus.Unavailable, catalog.Status);
    }

    [Fact]
    public async Task WithoutTheApi_TheSourceIsDisabled()
    {
        var source = new DisabledEmrCatalogSource();

        Assert.False(source.IsEnabled);
        Assert.Equal(EmrCatalogStatus.Disabled, (await source.GetAsync(CancellationToken.None)).Status);
    }

    private static ApiEmrCatalogSource Create(StubHandler handler) =>
        new(new PatientSourceHttp(handler), Options.Create(Settings), NullLogger<ApiEmrCatalogSource>.Instance);

    private sealed class StubHandler(Dictionary<string, (HttpStatusCode Status, string Body)>? responses) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        public List<string?> ApiKeys { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            var url = request.RequestUri!.ToString();
            Urls.Add(url);
            ApiKeys.Add(request.Headers.TryGetValues("X-Api-Key", out var values) ? values.Single() : null);
            if (responses is null)
            {
                throw new HttpRequestException("Không kết nối được (giả lập).");
            }

            var (status, body) = responses[url[(url.LastIndexOf('/') + 1)..]];
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
