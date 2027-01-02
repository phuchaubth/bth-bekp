using System.Net.Http.Json;
using System.Text.Json;
using Consent.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.PatientSource;

/// <summary>Chưa cấu hình API thông tin người bệnh: không hỏi được giờ khám.</summary>
internal sealed class DisabledExaminationSource : IExaminationSource
{
    public bool IsAvailable => false;

    public Task<IReadOnlyList<ExternalExamination>?> FindAsync(IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalExamination>?>(null);
}

/// <summary>
/// Gọi <c>POST api/v1/examinations/search</c> của API thông tin người bệnh (quyết định 181). Mọi lỗi, kể cả quá thời gian, API bản cũ (404)
/// hay chưa đặt câu truy vấn (501), đều trả về <c>null</c> để tiến trình nền giãn lần gọi sau.
/// </summary>
internal sealed partial class ApiExaminationSource(
    PatientSourceHttp http, IOptions<PatientSourceOptions> options, ILogger<ApiExaminationSource> logger) : IExaminationSource
{
    /// <summary>Dài hơn giới hạn 5 giây của API một chút, để nhận được câu trả lời lỗi của API.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool IsAvailable => true;

    public async Task<IReadOnlyList<ExternalExamination>?> FindAsync(IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.BaseUrl!), "api/v1/examinations/search"))
        {
            Content = JsonContent.Create(new SearchRequest(encounterNos), options: Json),
        };
        request.Headers.Add("X-Api-Key", settings.ApiKey);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);

        try
        {
            using var response = await http.Client.SendAsync(request, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogFailed(logger, (int)response.StatusCode);
                return null;
            }

            var found = await response.Content.ReadFromJsonAsync<SearchResponse>(Json, limit.Token).ConfigureAwait(false);
            return found?.Items is not { } items
                ? null
                :
                [
                    .. items
                        .Where(i => !string.IsNullOrWhiteSpace(i.EncounterNo) && i.StartedAt is not null && !string.IsNullOrWhiteSpace(i.DoctorCode))
                        .Select(i => new ExternalExamination(
                            i.EncounterNo!.Trim(), i.StartedAt!.Value, i.DoctorCode!.Trim(), string.IsNullOrWhiteSpace(i.DoctorName) ? null : i.DoctorName.Trim())),
                ];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, ex.GetType().Name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "API thông tin người bệnh trả mã {StatusCode} khi hỏi giờ khám.")]
    private static partial void LogFailed(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được API thông tin người bệnh để hỏi giờ khám ({Error}).")]
    private static partial void LogUnreachable(ILogger logger, string error);

    private sealed record SearchRequest(IReadOnlyCollection<string> EncounterNos);

    private sealed record SearchItem(string? EncounterNo, DateTime? StartedAt, string? DoctorCode, string? DoctorName);

    private sealed record SearchResponse(IReadOnlyList<SearchItem>? Items);
}
