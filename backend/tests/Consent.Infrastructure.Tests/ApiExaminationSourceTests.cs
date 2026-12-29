using System.Net;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Infrastructure.PatientSource;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>Hỏi giờ khám qua API thông tin người bệnh (quyết định 181). Dữ liệu giả lập.</summary>
public sealed class ApiExaminationSourceTests
{
    private static readonly PatientSourceOptions Settings = new()
    {
        Provider = "Api",
        BaseUrl = "https://thongtinbn.gia-lap.local/goc/",
        ApiKey = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001",
    };

    [Fact]
    public async Task Found_KeepsCompleteItems_AndSendsNumbersInTheBody()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """
            {"items":[
              {"encounterNo":"TN-1","startedAt":"2026-12-29T08:15:00","doctorCode":" BS-01 ","doctorName":" "},
              {"encounterNo":"TN-2","startedAt":null,"doctorCode":"BS-01"},
              {"encounterNo":"TN-3","startedAt":"2026-12-29T08:15:00","doctorCode":""}
            ]}
            """);

        var found = await Create(handler).FindAsync(["TN-1", "TN-2", "TN-3"], CancellationToken.None);

        Assert.Equal([new ExternalExamination("TN-1", new DateTime(2026, 12, 29, 8, 15, 0), "BS-01", null)], found!);
        Assert.Equal("https://thongtinbn.gia-lap.local/goc/api/v1/examinations/search", handler.Url);
        Assert.Contains("\"encounterNos\":[\"TN-1\",\"TN-2\",\"TN-3\"]", handler.Body, StringComparison.Ordinal);
        Assert.Equal(Settings.ApiKey, handler.ApiKey);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotImplemented, "{}")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "không phải JSON")]
    [InlineData(null, "")]
    public async Task AnyFailure_IsNull(HttpStatusCode? status, string body) =>
        Assert.Null(await Create(new StubHandler(status, body)).FindAsync(["TN-1"], CancellationToken.None));

    [Fact]
    public async Task WithoutAPatientSource_CannotBeEnabled()
    {
        var source = new DisabledExaminationSource();
        Assert.False(source.IsAvailable);
        Assert.Null(await source.FindAsync(["TN-1"], CancellationToken.None));
    }

    private static ApiExaminationSource Create(HttpMessageHandler handler) =>
        new(new PatientSourceHttp(handler), Options.Create(Settings), NullLogger<ApiExaminationSource>.Instance);

    private sealed class StubHandler(HttpStatusCode? status, string body) : HttpMessageHandler
    {
        public string Url { get; private set; } = string.Empty;

        public string Body { get; private set; } = string.Empty;

        public string? ApiKey { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            ApiKey = request.Headers.GetValues("X-Api-Key").Single();
            return status is { } code
                ? new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : throw new HttpRequestException("Không kết nối được (giả lập).");
        }
    }
}
