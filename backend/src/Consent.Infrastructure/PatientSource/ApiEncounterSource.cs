using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.PatientSource;

/// <summary>Chưa cấu hình API thông tin người bệnh: không tra được lượt tiếp nhận.</summary>
internal sealed class DisabledEncounterSource : IEncounterSource
{
    public bool IsEnabled => false;

    public Task<EncounterSourceResult> FindAsync(
        string? patientCode, string? citizenId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult(EncounterSourceResult.Disabled);

    public Task<EncounterSourceResult> FindByNameAsync(
        string fullName, int birthYear, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult(EncounterSourceResult.Disabled);
}

/// <summary>
/// Gọi <c>POST api/v1/encounters/search</c> của API thông tin người bệnh (quyết định 25; mã/CCCD đi trong thân, không nằm trên
/// URL). Lỗi kết nối, quá thời gian, chưa cấu hình truy vấn hay phản hồi lạ đều trả về
/// <see cref="EncounterSourceStatus.Unavailable"/>. Tra theo họ tên kèm năm sinh (quyết định 126) mà API báo chưa hỗ trợ (501:
/// câu truy vấn chưa dùng @FullName, @BirthYear; 400: API bản cũ chỉ nhận mã hoặc CCCD) thì trả về
/// <see cref="EncounterSourceStatus.NotSupported"/>.
/// </summary>
internal sealed partial class ApiEncounterSource(PatientSourceHttp http, IOptions<PatientSourceOptions> options, ILogger<ApiEncounterSource> logger)
    : IEncounterSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool IsEnabled => true;

    public Task<EncounterSourceResult> FindAsync(
        string? patientCode, string? citizenId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        SearchAsync(new SearchRequest(patientCode, citizenId, from, to), byName: false, cancellationToken);

    public Task<EncounterSourceResult> FindByNameAsync(
        string fullName, int birthYear, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        SearchAsync(new NameSearchRequest(fullName, birthYear, from, to), byName: true, cancellationToken);

    private async Task<EncounterSourceResult> SearchAsync<TRequest>(TRequest body, bool byName, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.BaseUrl!), "api/v1/encounters/search"))
        {
            Content = JsonContent.Create(body, options: Json),
        };
        request.Headers.Add("X-Api-Key", settings.ApiKey);

        try
        {
            using var response = await http.Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (byName && response.StatusCode is HttpStatusCode.NotImplemented or HttpStatusCode.BadRequest)
            {
                LogNameSearchNotSupported(logger, (int)response.StatusCode);
                return EncounterSourceResult.NotSupported;
            }

            if (!response.IsSuccessStatusCode)
            {
                LogFailed(logger, (int)response.StatusCode);
                return EncounterSourceResult.Unavailable;
            }

            var found = await response.Content.ReadFromJsonAsync<SearchResponse>(Json, cancellationToken).ConfigureAwait(false);
            if (found?.Items is not { } items)
            {
                return EncounterSourceResult.Unavailable;
            }

            // Tra theo họ tên: lượt thiếu họ tên hoặc năm sinh trên HIS thì không đối chiếu được, bỏ.
            List<ExternalEncounter> encounters =
            [
                .. items
                    .Where(i => !string.IsNullOrWhiteSpace(i.EncounterNo) && i.ReceivedAt is not null)
                    .Select(i => new ExternalEncounter(
                        i.EncounterNo!.Trim(),
                        i.ReceivedAt!.Value,
                        Clean(i.Place),
                        Clean(i.ReceivedBy),
                        byName ? PatientOf(i) : null,
                        Clean(i.PatientCode)))
                    .Where(e => !byName || e.Patient is not null)
                    .OrderByDescending(e => e.ReceivedAt),
            ];
            return new EncounterSourceResult(EncounterSourceStatus.Found, encounters);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, ex.GetType().Name);
            return EncounterSourceResult.Unavailable;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ExternalEncounterPatient? PatientOf(SearchItem item) =>
        Clean(item.FullName) is { } fullName && item.BirthYear is { } birthYear
            ? new ExternalEncounterPatient(Clean(item.PatientCode), fullName, birthYear)
            : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "API thông tin người bệnh trả mã {StatusCode} khi tra lượt tiếp nhận.")]
    private static partial void LogFailed(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được API thông tin người bệnh để tra lượt tiếp nhận ({Error}).")]
    private static partial void LogUnreachable(ILogger logger, string error);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "API thông tin người bệnh chưa tra lượt tiếp nhận theo họ tên (mã {StatusCode}); không có gợi ý theo họ tên.")]
    private static partial void LogNameSearchNotSupported(ILogger logger, int statusCode);

    private sealed record SearchRequest(string? PatientCode, string? CitizenId, DateOnly From, DateOnly To);

    private sealed record NameSearchRequest(string FullName, int BirthYear, DateOnly From, DateOnly To);

    private sealed record SearchItem(
        string? EncounterNo, DateTime? ReceivedAt, string? Place, string? ReceivedBy, string? PatientCode, string? FullName, int? BirthYear);

    private sealed record SearchResponse(IReadOnlyList<SearchItem>? Items);
}
