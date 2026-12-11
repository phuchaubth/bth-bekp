using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.PatientSource;

/// <summary>Chưa cấu hình API thông tin người bệnh: chưa có danh mục EMR.</summary>
internal sealed class DisabledEmrCatalogSource : IEmrCatalogSource
{
    public bool IsEnabled => false;

    public Task<EmrCatalog> GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(EmrCatalog.WithStatus(EmrCatalogStatus.Disabled));
}

/// <summary>
/// Gọi <c>GET api/v1/emr/document-types</c> và <c>GET api/v1/emr/folders</c> của API thông tin người bệnh (quyết định 101).
/// API chưa cấu hình câu truy vấn (501) trả về <see cref="EmrCatalogStatus.NotConfigured"/>; lỗi kết nối, quá thời gian, mã
/// lỗi khác hay phản hồi lạ trả về <see cref="EmrCatalogStatus.Unavailable"/>.
/// </summary>
internal sealed partial class ApiEmrCatalogSource(
    PatientSourceHttp http, IOptions<PatientSourceOptions> options, ILogger<ApiEmrCatalogSource> logger)
    : IEmrCatalogSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool IsEnabled => true;

    public async Task<EmrCatalog> GetAsync(CancellationToken cancellationToken)
    {
        var (typesStatus, types) = await GetListAsync<DocumentTypeItem>("api/v1/emr/document-types", cancellationToken).ConfigureAwait(false);
        if (typesStatus != EmrCatalogStatus.Found)
        {
            return EmrCatalog.WithStatus(typesStatus);
        }

        var (foldersStatus, folders) = await GetListAsync<FolderItem>("api/v1/emr/folders", cancellationToken).ConfigureAwait(false);
        if (foldersStatus != EmrCatalogStatus.Found)
        {
            return EmrCatalog.WithStatus(foldersStatus);
        }

        List<ExternalEmrDocumentType> documentTypes =
        [
            .. types
                .Where(t => !string.IsNullOrWhiteSpace(t.Id) && !string.IsNullOrWhiteSpace(t.Code))
                .Select(t => new ExternalEmrDocumentType(
                    t.Id!.Trim(), t.Code!.Trim(), string.IsNullOrWhiteSpace(t.Name) ? t.Code.Trim() : t.Name.Trim())),
        ];
        List<ExternalEmrFolder> folderList =
        [
            .. folders
                .Where(f => !string.IsNullOrWhiteSpace(f.Id))
                .Select(f => new ExternalEmrFolder(
                    f.Id!.Trim(),
                    string.IsNullOrWhiteSpace(f.Name) ? f.Id.Trim() : f.Name.Trim(),
                    string.IsNullOrWhiteSpace(f.GroupName) ? null : f.GroupName.Trim(),
                    string.IsNullOrWhiteSpace(f.ParentId) ? null : f.ParentId.Trim(),
                    f.Level,
                    f.SortOrder)),
        ];
        return new EmrCatalog(EmrCatalogStatus.Found, documentTypes, folderList);
    }

    private async Task<(EmrCatalogStatus Status, IReadOnlyList<T> Items)> GetListAsync<T>(string path, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(settings.BaseUrl!), path));
        request.Headers.Add("X-Api-Key", settings.ApiKey);
        try
        {
            using var response = await http.Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotImplemented)
            {
                return (EmrCatalogStatus.NotConfigured, []);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogFailed(logger, (int)response.StatusCode, path);
                return (EmrCatalogStatus.Unavailable, []);
            }

            var body = await response.Content.ReadFromJsonAsync<ListResponse<T>>(Json, cancellationToken).ConfigureAwait(false);
            return body?.Items is { } items ? (EmrCatalogStatus.Found, items) : (EmrCatalogStatus.Unavailable, []);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, ex.GetType().Name, path);
            return (EmrCatalogStatus.Unavailable, []);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "API thông tin người bệnh trả mã {StatusCode} khi gọi {Path}.")]
    private static partial void LogFailed(ILogger logger, int statusCode, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được API thông tin người bệnh ({Error}) khi gọi {Path}.")]
    private static partial void LogUnreachable(ILogger logger, string error, string path);

    private sealed record DocumentTypeItem(string? Id, string? Code, string? Name);

    private sealed record FolderItem(string? Id, string? Name, string? GroupName, string? ParentId, int? Level, int? SortOrder);

    private sealed record ListResponse<T>(IReadOnlyList<T>? Items);
}
