using System.Net;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Infrastructure.PatientSource;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>Đọc y lệnh điều trị qua API thông tin người bệnh (quyết định 135). Dữ liệu giả lập.</summary>
public sealed class ApiTreatmentOrderSourceTests
{
    private static readonly PatientSourceOptions Settings = new()
    {
        Provider = "Api",
        BaseUrl = "https://thongtinbn.gia-lap.local/goc/",
        ApiKey = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001",
    };

    private static readonly DateOnly Day = new(2026, 11, 11);

    [Fact]
    public async Task Found_MapsCompleteItems_AndSendsKeyInHeaderAndPatientCodeInBody()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """
            {"items":[
              {"orderId":" YL-1 ","orderedAt":"2026-11-11T10:12:00","content":" Calci gluconat 10% (giả lập) ","orderedBy":" BS Giả Lập "},
              {"orderId":"YL-2","orderedAt":"2026-11-11T10:20:00","content":"Theo dõi điện tim (giả lập)","orderedBy":"  "},
              {"orderId":"","orderedAt":"2026-11-11T10:21:00","content":"Thiếu mã"},
              {"orderId":"YL-3","orderedAt":null,"content":"Thiếu giờ"},
              {"orderId":"YL-4","orderedAt":"2026-11-11T10:22:00","content":" "}
            ]}
            """);

        var result = await Create(handler).FindAsync("BN-GL-001", Day, Day.AddDays(1), CancellationToken.None);

        Assert.Equal(TreatmentOrderSourceStatus.Found, result.Status);
        Assert.Equal(
            [
                new ExternalTreatmentOrder("YL-1", new DateTime(2026, 11, 11, 10, 12, 0), "Calci gluconat 10% (giả lập)", "BS Giả Lập"),
                new ExternalTreatmentOrder("YL-2", new DateTime(2026, 11, 11, 10, 20, 0), "Theo dõi điện tim (giả lập)", null),
            ],
            result.Orders);
        Assert.Equal("https://thongtinbn.gia-lap.local/goc/api/v1/treatment-orders/search", handler.Url);
        Assert.DoesNotContain("BN-GL-001", handler.Url, StringComparison.Ordinal);
        Assert.Equal(Settings.ApiKey, handler.ApiKey);
        Assert.Contains("\"patientCode\":\"BN-GL-001\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"from\":\"2026-11-11\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"to\":\"2026-11-12\"", handler.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotImplemented, "{}")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "không phải JSON")]
    [InlineData(null, "")]
    public async Task ErrorsOldApiVersionsAndOddAnswers_AreUnavailable(HttpStatusCode? status, string body)
    {
        var result = await Create(new StubHandler(status, body)).FindAsync("BN-GL-001", Day, Day, CancellationToken.None);

        Assert.Equal(TreatmentOrderSourceStatus.Unavailable, result.Status);
        Assert.Empty(result.Orders);
    }

    [Fact]
    public async Task WithoutAPatientSource_IsDisabled()
    {
        var result = await new DisabledTreatmentOrderSource().FindAsync("BN-GL-001", Day, Day, CancellationToken.None);

        Assert.Equal(TreatmentOrderSourceStatus.Disabled, result.Status);
    }

    private static ApiTreatmentOrderSource Create(HttpMessageHandler handler) =>
        new(new PatientSourceHttp(handler), Options.Create(Settings), NullLogger<ApiTreatmentOrderSource>.Instance);

    private sealed class StubHandler(HttpStatusCode? status, string body) : HttpMessageHandler
    {
        public string? Url { get; private set; }

        public string? ApiKey { get; private set; }

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.ToString();
            ApiKey = request.Headers.GetValues("X-Api-Key").Single();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return status is null
                ? throw new HttpRequestException("Không kết nối được (giả lập).")
                : new HttpResponseMessage(status.Value) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
