using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.PatientSource;

/// <summary>Không đọc HIS qua API thông tin người bệnh (tắt, hoặc đọc thẳng CSDL chung): không có phần tài khoản HIS.</summary>
internal sealed class DisabledHisAccountSource : IHisAccountSource
{
    public Task<HisAccountSourceResult<ExternalHisAccount>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new HisAccountSourceResult<ExternalHisAccount>(HisAccountSourceStatus.Disabled, []));

    public Task<HisAccountSourceResult<ExternalHisPermissionTable>> GetPermissionsAsync(string accountName, CancellationToken cancellationToken) =>
        Task.FromResult(new HisAccountSourceResult<ExternalHisPermissionTable>(HisAccountSourceStatus.Disabled, []));
}

/// <summary>
/// Gọi <c>GET api/v1/his-accounts</c> và <c>POST api/v1/his-accounts/permissions</c> của API thông tin người bệnh (quyết định 149).
/// API chưa cấu hình (501) hoặc bản cũ (404) trả về <see cref="HisAccountSourceStatus.NotConfigured"/>; lỗi khác trả về
/// <see cref="HisAccountSourceStatus.Unavailable"/>.
/// </summary>
internal sealed partial class ApiHisAccountSource(
    PatientSourceHttp http, IOptions<PatientSourceOptions> options, ILogger<ApiHisAccountSource> logger) : IHisAccountSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<HisAccountSourceResult<ExternalHisAccount>> ListAsync(CancellationToken cancellationToken)
    {
        var (status, body) = await SendAsync<AccountsResponse>(HttpMethod.Get, "api/v1/his-accounts", null, cancellationToken).ConfigureAwait(false);
        return body?.Items is { } items
            ? new(status, [.. items.Where(i => !string.IsNullOrWhiteSpace(i.AccountName))])
            : new(status == HisAccountSourceStatus.Found ? HisAccountSourceStatus.Unavailable : status, []);
    }

    public async Task<HisAccountSourceResult<ExternalHisPermissionTable>> GetPermissionsAsync(string accountName, CancellationToken cancellationToken)
    {
        var (status, body) = await SendAsync<PermissionsResponse>(
            HttpMethod.Post, "api/v1/his-accounts/permissions", JsonContent.Create(new { accountName }), cancellationToken).ConfigureAwait(false);
        return body?.Tables is { } tables && tables.All(t => t.Columns is not null && t.Rows is not null)
            ? new(status, tables)
            : new(status == HisAccountSourceStatus.Found ? HisAccountSourceStatus.Unavailable : status, []);
    }

    private async Task<(HisAccountSourceStatus Status, T? Body)> SendAsync<T>(
        HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
        where T : class
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(method, new Uri(new Uri(settings.BaseUrl!), path)) { Content = content };
        request.Headers.Add("X-Api-Key", settings.ApiKey);
        try
        {
            using var response = await http.Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.NotImplemented or HttpStatusCode.NotFound)
            {
                return (HisAccountSourceStatus.NotConfigured, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogFailed(logger, (int)response.StatusCode);
                return (HisAccountSourceStatus.Unavailable, null);
            }

            return (HisAccountSourceStatus.Found, await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, ex.GetType().Name);
            return (HisAccountSourceStatus.Unavailable, null);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "API thông tin người bệnh trả mã {StatusCode} khi đọc tài khoản HIS.")]
    private static partial void LogFailed(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được API thông tin người bệnh để đọc tài khoản HIS ({Error}).")]
    private static partial void LogUnreachable(ILogger logger, string error);

    private sealed record AccountsResponse(IReadOnlyList<ExternalHisAccount>? Items);

    private sealed record PermissionsResponse(IReadOnlyList<ExternalHisPermissionTable>? Tables);
}
