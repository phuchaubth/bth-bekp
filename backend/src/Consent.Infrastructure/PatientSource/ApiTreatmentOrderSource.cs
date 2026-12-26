using System.Net.Http.Json;
using System.Text.Json;
using Consent.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.PatientSource;

/// <summary>Chưa cấu hình nguồn thông tin người bệnh: không đọc được y lệnh điều trị.</summary>
internal sealed class DisabledTreatmentOrderSource : ITreatmentOrderSource
{
    public Task<TreatmentOrderSourceResult> FindAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult(TreatmentOrderSourceResult.Disabled);
}

/// <summary>
/// Gọi <c>POST api/v1/treatment-orders/search</c> của API thông tin người bệnh (quyết định 135; mã người bệnh đi trong thân, không
/// nằm trên URL). Lỗi kết nối, quá thời gian, chưa cấu hình câu truy vấn y lệnh (501), API bản cũ (404) hay phản hồi lạ đều trả về
/// <see cref="TreatmentOrderSourceStatus.Unavailable"/>.
/// </summary>
internal sealed partial class ApiTreatmentOrderSource(
    PatientSourceHttp http, IOptions<PatientSourceOptions> options, ILogger<ApiTreatmentOrderSource> logger) : ITreatmentOrderSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TreatmentOrderSourceResult> FindAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.BaseUrl!), "api/v1/treatment-orders/search"))
        {
            Content = JsonContent.Create(new SearchRequest(patientCode, from, to), options: Json),
        };
        request.Headers.Add("X-Api-Key", settings.ApiKey);

        try
        {
            using var response = await http.Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogFailed(logger, (int)response.StatusCode);
                return TreatmentOrderSourceResult.Unavailable;
            }

            var found = await response.Content.ReadFromJsonAsync<SearchResponse>(Json, cancellationToken).ConfigureAwait(false);
            if (found?.Items is not { } items)
            {
                return TreatmentOrderSourceResult.Unavailable;
            }

            List<ExternalTreatmentOrder> orders =
            [
                .. items
                    .Where(i => !string.IsNullOrWhiteSpace(i.OrderId) && i.OrderedAt is not null && !string.IsNullOrWhiteSpace(i.Content))
                    .Select(i => new ExternalTreatmentOrder(
                        i.OrderId!.Trim(), i.OrderedAt!.Value, i.Content!.Trim(), string.IsNullOrWhiteSpace(i.OrderedBy) ? null : i.OrderedBy.Trim())),
            ];
            return new TreatmentOrderSourceResult(TreatmentOrderSourceStatus.Found, orders);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, ex.GetType().Name);
            return TreatmentOrderSourceResult.Unavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "API thông tin người bệnh trả mã {StatusCode} khi đọc y lệnh điều trị.")]
    private static partial void LogFailed(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được API thông tin người bệnh để đọc y lệnh điều trị ({Error}).")]
    private static partial void LogUnreachable(ILogger logger, string error);

    private sealed record SearchRequest(string PatientCode, DateOnly From, DateOnly To);

    private sealed record SearchItem(string? OrderId, DateTime? OrderedAt, string? Content, string? OrderedBy);

    private sealed record SearchResponse(IReadOnlyList<SearchItem>? Items);
}
