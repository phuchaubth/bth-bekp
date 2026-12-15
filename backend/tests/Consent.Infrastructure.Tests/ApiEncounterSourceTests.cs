using System.Net;
using System.Text;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Infrastructure.PatientSource;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Tests;

/// <summary>Tra lượt tiếp nhận qua API thông tin người bệnh (quyết định 25).</summary>
public sealed class ApiEncounterSourceTests
{
    private static readonly PatientSourceOptions Settings = new()
    {
        Provider = "Api",
        BaseUrl = "https://thongtinbn.gia-lap.local/goc/",
        ApiKey = "khoa-api-gia-lap-chi-dung-trong-kiem-thu-0001",
    };

    private static readonly DateOnly Day = new(2026, 11, 11);

    [Fact]
    public async Task Found_MapsItemsNewestFirst_AndSendsKeyInHeaderAndIdentifiersInBody()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """
            {"items":[
              {"encounterNo":"TN-0001","receivedAt":"2026-11-11T07:30:00","place":" Phòng khám 1 ","receivedBy":"Người tiếp đón giả lập",
               "patientCode":"BN-GL-001","fullName":"Người bệnh giả lập","birthYear":1980},
              {"encounterNo":" TN-0002 ","receivedAt":"2026-11-11T10:45:00","place":null,"receivedBy":"  "},
              {"encounterNo":"","receivedAt":"2026-11-11T11:00:00"},
              {"encounterNo":"TN-0003","receivedAt":null}
            ]}
            """);

        var result = await Create(handler).FindAsync("BN-GL-001", null, Day, Day, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Found, result.Status);
        Assert.Equal(
            [
                new ExternalEncounter("TN-0002", new DateTime(2026, 11, 11, 10, 45, 0), null, null),
                new ExternalEncounter(
                    "TN-0001", new DateTime(2026, 11, 11, 7, 30, 0), "Phòng khám 1", "Người tiếp đón giả lập", PatientCode: "BN-GL-001"),
            ],
            result.Encounters);
        Assert.Equal("https://thongtinbn.gia-lap.local/goc/api/v1/encounters/search", handler.Url);
        Assert.Equal(Settings.ApiKey, handler.ApiKey);
        Assert.Contains("\"patientCode\":\"BN-GL-001\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"from\":\"2026-11-11\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"to\":\"2026-11-11\"", handler.Body, StringComparison.Ordinal);
        // Tra theo mã hoặc CCCD: không lấy thông tin người bệnh kèm theo (chỉ dùng khi gợi ý theo họ tên, quyết định 126), chỉ
        // giữ mã người bệnh trên HIS để điền cho hồ sơ chưa có mã (quyết định 127).
        Assert.All(result.Encounters, e => Assert.Null(e.Patient));
    }

    [Fact]
    public async Task ByCitizenId_KeepsTheHisPatientCodeOfEachEncounter_Trimmed()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """
            {"items":[
              {"encounterNo":"TN-0010","receivedAt":"2026-11-11T08:00:00","patientCode":" BN-GL-010 ","fullName":"Người bệnh giả lập","birthYear":1980},
              {"encounterNo":"TN-0011","receivedAt":"2026-11-11T09:00:00","patientCode":"  "},
              {"encounterNo":"TN-0012","receivedAt":"2026-11-11T10:00:00","patientCode":"BN-GL-012"}
            ]}
            """);

        var result = await Create(handler).FindAsync(null, "036090000127", Day, Day, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Found, result.Status);
        Assert.Equal(
            [("TN-0012", "BN-GL-012"), ("TN-0011", null), ("TN-0010", "BN-GL-010")],
            result.Encounters.Select(e => (e.EncounterNo, e.PatientCode)));
        Assert.All(result.Encounters, e => Assert.Null(e.Patient));
        Assert.Contains("\"citizenId\":\"036090000127\"", handler.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ByName_SendsOnlyTheNameAndBirthYear_AndKeepsTheHisPatient_DroppingItemsThatCannotBeChecked()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """
            {"items":[
              {"encounterNo":"TN-0700","receivedAt":"2026-11-11T11:20:00","place":"Phòng khám 7","patientCode":" BN-GL-700 ","fullName":" PHẠM THỊ GỢI Ý (GIẢ LẬP) ","birthYear":1988},
              {"encounterNo":"TN-0701","receivedAt":"2026-11-11T12:00:00","patientCode":"  ","fullName":"Phạm Thị Gợi Ý (giả lập)","birthYear":1988},
              {"encounterNo":"TN-0702","receivedAt":"2026-11-11T12:30:00","patientCode":"BN-GL-702","fullName":"  ","birthYear":1988},
              {"encounterNo":"TN-0703","receivedAt":"2026-11-11T13:00:00","patientCode":"BN-GL-703","fullName":"Phạm Thị Gợi Ý (giả lập)","birthYear":null},
              {"encounterNo":"TN-0704","receivedAt":"2026-11-11T13:30:00","patientCode":"BN-GL-704"}
            ]}
            """);

        var result = await Create(handler).FindByNameAsync("Phạm Thị Gợi Ý (giả lập)", 1988, Day, Day.AddDays(1), CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Found, result.Status);
        Assert.Equal(
            [
                new ExternalEncounter(
                    "TN-0701", new DateTime(2026, 11, 11, 12, 0, 0), null, null, new ExternalEncounterPatient(null, "Phạm Thị Gợi Ý (giả lập)", 1988)),
                new ExternalEncounter(
                    "TN-0700",
                    new DateTime(2026, 11, 11, 11, 20, 0),
                    "Phòng khám 7",
                    null,
                    new ExternalEncounterPatient("BN-GL-700", "PHẠM THỊ GỢI Ý (GIẢ LẬP)", 1988),
                    PatientCode: "BN-GL-700"),
            ],
            result.Encounters);
        Assert.Equal("https://thongtinbn.gia-lap.local/goc/api/v1/encounters/search", handler.Url);
        Assert.Equal(Settings.ApiKey, handler.ApiKey);
        using var sent = JsonDocument.Parse(handler.Body);
        Assert.Equal(
            ["fullName", "birthYear", "from", "to"],
            sent.RootElement.EnumerateObject().Select(p => p.Name).ToList());
        Assert.Equal(
            ("Phạm Thị Gợi Ý (giả lập)", 1988, "2026-11-11", "2026-11-12"),
            (sent.RootElement.GetProperty("fullName").GetString(), sent.RootElement.GetProperty("birthYear").GetInt32(),
                sent.RootElement.GetProperty("from").GetString(), sent.RootElement.GetProperty("to").GetString()));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotImplemented, EncounterSourceStatus.NotSupported)]
    [InlineData(HttpStatusCode.BadRequest, EncounterSourceStatus.NotSupported)]
    [InlineData(HttpStatusCode.Unauthorized, EncounterSourceStatus.Unavailable)]
    [InlineData(HttpStatusCode.InternalServerError, EncounterSourceStatus.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, EncounterSourceStatus.Unavailable)]
    public async Task ByName_AnApiOrQueryThatCannotSearchByName_IsNotSupported_OtherErrorsAreUnavailable(
        HttpStatusCode status, EncounterSourceStatus expected)
    {
        // 501: câu truy vấn chưa dùng @FullName, @BirthYear; 400: API thông tin người bệnh bản cũ chỉ nhận mã hoặc CCCD.
        var result = await Create(new StubHandler(status, "")).FindByNameAsync("Người bệnh giả lập", 1980, Day, Day, CancellationToken.None);

        Assert.Equal(expected, result.Status);
        Assert.Empty(result.Encounters);
    }

    [Fact]
    public async Task ByName_NetworkError_IsUnavailable()
    {
        var result = await Create(new StubHandler(null, "")).FindByNameAsync("Người bệnh giả lập", 1980, Day, Day, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Unavailable, result.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotImplemented)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ErrorStatuses_AreUnavailable(HttpStatusCode status)
    {
        var result = await Create(new StubHandler(status, "")).FindAsync(null, "079070000123", Day, Day, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Unavailable, result.Status);
        Assert.Empty(result.Encounters);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("""{"items":"khong-phai-danh-sach"}""")]
    public async Task UnexpectedBodies_AreUnavailable(string body)
    {
        var result = await Create(new StubHandler(HttpStatusCode.OK, body)).FindAsync("BN", null, Day, Day, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task NetworkError_IsUnavailable()
    {
        var result = await Create(new StubHandler(null, "")).FindAsync("BN", null, Day, Day, CancellationToken.None);

        Assert.Equal(EncounterSourceStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task DisabledSource_NeverCallsOut()
    {
        var source = new DisabledEncounterSource();

        Assert.False(source.IsEnabled);
        Assert.Equal(EncounterSourceStatus.Disabled, (await source.FindAsync("BN", null, Day, Day, CancellationToken.None)).Status);
        Assert.Equal(
            EncounterSourceStatus.Disabled, (await source.FindByNameAsync("Người bệnh giả lập", 1980, Day, Day, CancellationToken.None)).Status);
    }

    private static ApiEncounterSource Create(HttpMessageHandler handler) =>
        new(new PatientSourceHttp(handler), Options.Create(Settings), NullLogger<ApiEncounterSource>.Instance);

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
