using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Domain.Emr;
using Consent.Infrastructure.PatientSource;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Emr;

/// <summary>Kết nối HTTP tới các dịch vụ HIS (xác thực, lưu tệp); tách riêng để kiểm thử thay được bộ xử lý HTTP.</summary>
public sealed class EmrSendHttp(HttpMessageHandler handler) : IDisposable
{
    /// <summary>Phản hồi xác thực, lưu tệp chỉ vài trăm byte: không đọc phản hồi lớn hơn 1 MB.</summary>
    public HttpClient Client { get; } = new(handler, disposeHandler: true)
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 1 << 20,
    };

    /// <summary>Không tự theo chuyển hướng: mật khẩu HIS không bị gửi lại sang địa chỉ khác.</summary>
    public static EmrSendHttp CreateDefault() =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AllowAutoRedirect = false });

    public void Dispose() => Client.Dispose();
}

/// <summary>Chưa cấu hình đẩy PDF lên HIS (mục <c>EmrSend</c> để trống).</summary>
internal sealed class DisabledEmrGateway : IEmrGateway
{
    public EmrTarget? Target => null;

    public Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken) => Task.FromResult(EmrCatalog.Unavailable);

    public Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken) =>
        Task.FromResult(HisLoginResult.Of(HisLoginStatus.Unavailable));

    public Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, CancellationToken cancellationToken) =>
        Task.FromResult(EmrRecordResult.Of(EmrRecordStatus.Unavailable));

    public Task<EmrCheckStatus> IsAttachedAsync(string attachmentId, CancellationToken cancellationToken) =>
        Task.FromResult(EmrCheckStatus.Unavailable);

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(EmrUploadResult.Of(EmrUploadStatus.Unavailable));

    public Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken) =>
        Task.FromResult(new EmrWriteResult(EmrWriteStatus.Unavailable));
}

/// <summary>
/// Đẩy PDF lên HIS theo cách công cụ ghi file của HIS làm (quyết định 196):
/// <list type="bullet">
/// <item>xác thực: POST JSON <c>username</c>, <c>password</c>; thành công khi HTTP 200, <c>success</c> đúng (true, 1, "true", "yes",
/// "success"), <c>code</c> = "00", <c>data.employeeid</c> là chuỗi hoặc số nguyên khác rỗng, khác "0";</item>
/// <item>lưu tệp: POST multipart/form-data, trường <c>file</c>; nội dung phản hồi (bỏ khoảng trắng hai đầu và dấu nháy kép) là đường dẫn
/// tệp;</item>
/// <item>CSDL HIS: các câu SQL cấu hình được, mọi giá trị truyền bằng tham số chuỗi; câu ghi chạy trong giao dịch, kiểm tra lại bằng mã
/// đính kèm trước khi xác nhận.</item>
/// </list>
/// Nhật ký chỉ ghi mã HTTP, mã lỗi SQL; không ghi mật khẩu, mã người bệnh hay nội dung tệp.
/// </summary>
internal sealed partial class EmrGateway(EmrSendHttp http, IOptions<EmrSendOptions> options, ILogger<EmrGateway> logger) : IEmrGateway
{
    /// <summary>Số loại tài liệu, số thư mục tối đa đọc từ HIS.</summary>
    private const int MaxCatalogRows = 1000;

    /// <summary>Số dòng tối đa đọc khi tra lượt tiếp nhận (đủ để nhận ra trùng).</summary>
    private const int MaxRecordRows = 20;

    /// <summary>Mã lỗi SQL quá thời gian chờ.</summary>
    private const int SqlTimeout = -2;

    private static readonly string[] TruthyValues = ["true", "1", "yes", "success"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EmrTarget? Target => options.Value.Target;

    public async Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Dòng thiếu ID hoặc mã thì bỏ; thiếu tên thì lấy mã, ID làm tên; HIS trả trùng ID thì giữ dòng đầu.
            var documentTypes = (await ReadAsync(options.Value.DocumentTypeQuery!, [], MaxCatalogRows, cancellationToken).ConfigureAwait(false))
                .Select(r => HisRow.Text(r, "Id") is { } id && HisRow.Text(r, "Code") is { } code
                    ? new EmrDocumentType(id, code, HisRow.Text(r, "Name") ?? code)
                    : null)
                .OfType<EmrDocumentType>()
                .DistinctBy(d => d.Id)
                .ToList();
            var folders = (await ReadAsync(options.Value.FolderQuery!, [], MaxCatalogRows, cancellationToken).ConfigureAwait(false))
                .Select(r => HisRow.Text(r, "Id") is { } id ? new EmrFolder(id, HisRow.Text(r, "Name") ?? id, HisRow.Text(r, "GroupName")) : null)
                .OfType<EmrFolder>()
                .DistinctBy(f => f.Id)
                .ToList();
            return new EmrCatalog(true, documentTypes, folders);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, "đọc danh mục bệnh án", HisDatabaseReader.ErrorCode(ex));
            return EmrCatalog.Unavailable;
        }
    }

    public async Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var timeout = WithTimeout(settings, cancellationToken);
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, settings.LoginUrl)
            {
                Content = JsonContent.Create(new LoginBody(username, password), options: Json),
            };
            using var response = await http.Client.SendAsync(message, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return HisLoginResult.Of(HisLoginStatus.Rejected);
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                LogHttpFailed(logger, "xác thực", (int)response.StatusCode);
                return HisLoginResult.Of(HisLoginStatus.Unavailable);
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            return ParseLogin(body);
        }
        catch (Exception ex) when (IsHttpError(ex, cancellationToken))
        {
            LogHttpUnreachable(logger, "xác thực", ex.GetType().Name);
            return HisLoginResult.Of(HisLoginStatus.Unavailable);
        }
    }

    /// <summary>Đọc phản hồi xác thực theo quy tắc của công cụ ghi file của HIS.</summary>
    internal HisLoginResult ParseLogin(string body)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            LogBadResponse(logger, "xác thực");
            return HisLoginResult.Of(HisLoginStatus.Unavailable);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                LogBadResponse(logger, "xác thực");
                return HisLoginResult.Of(HisLoginStatus.Unavailable);
            }

            var success = Property(root, "success") is { } flag && IsTruthy(flag);
            var code = Property(root, "code") is { ValueKind: JsonValueKind.String } codeValue ? codeValue.GetString()?.Trim() : null;
            if (!success || code != "00")
            {
                return HisLoginResult.Of(HisLoginStatus.Rejected);
            }

            if (Property(root, "data") is not { ValueKind: JsonValueKind.Object } data)
            {
                return HisLoginResult.Of(HisLoginStatus.Rejected);
            }

            var employeeId = EmployeeId(Property(data, "employeeid"));
            if (employeeId is null || employeeId.Length > HisAccountLink.EmployeeIdMaxLength)
            {
                LogBadResponse(logger, "xác thực (mã nhân viên)");
                return HisLoginResult.Of(HisLoginStatus.Rejected);
            }

            var name = Property(data, "employeename") is { ValueKind: JsonValueKind.String } nameValue ? nameValue.GetString()?.Trim() : null;
            return new HisLoginResult(HisLoginStatus.Success, employeeId, string.IsNullOrEmpty(name) ? null : name);
        }
    }

    public async Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var settings = options.Value;
        using var timeout = WithTimeout(settings, cancellationToken);
        try
        {
            // Phần tệp như trình duyệt và công cụ ghi file của HIS gửi: name="file"; filename="<tên tệp>" (tên tệp chỉ có ký tự ASCII).
            using var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            file.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"file\"", FileName = $"\"{fileName}\"" };
            using var form = new MultipartFormDataContent();
            form.Add(file);
            using var message = new HttpRequestMessage(HttpMethod.Post, settings.UploadUrl) { Content = form };
            using var response = await http.Client.SendAsync(message, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge
                or HttpStatusCode.UnsupportedMediaType or HttpStatusCode.UnprocessableEntity)
            {
                LogHttpFailed(logger, "lưu tệp", (int)response.StatusCode);
                return EmrUploadResult.Of(EmrUploadStatus.Failed);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogHttpFailed(logger, "lưu tệp", (int)response.StatusCode);
                return EmrUploadResult.Of(EmrUploadStatus.Unavailable);
            }

            var path = FilePathOf(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            if (path is null)
            {
                LogBadResponse(logger, "lưu tệp");
                return EmrUploadResult.Of(EmrUploadStatus.Unavailable);
            }

            return new EmrUploadResult(EmrUploadStatus.Uploaded, path);
        }
        catch (Exception ex) when (IsHttpError(ex, cancellationToken))
        {
            LogHttpUnreachable(logger, "lưu tệp", ex.GetType().Name);
            return EmrUploadResult.Of(EmrUploadStatus.Unavailable);
        }
    }

    /// <summary>
    /// Đường dẫn tệp trong phản hồi: bỏ khoảng trắng hai đầu và dấu nháy kép; phải có giá trị, một dòng, không phải trang HTML, không quá
    /// độ dài cột.
    /// </summary>
    internal static string? FilePathOf(string body)
    {
        var path = body.Trim().Replace("\"", string.Empty, StringComparison.Ordinal).Trim();
        return path.Length is > 0 and <= EmrSubmission.FilePathMaxLength && !path.Any(char.IsControl) && !path.Contains('<', StringComparison.Ordinal)
            ? path
            : null;
    }

    public async Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await ReadAsync(
                options.Value.RecordQuery!,
                [Text("@EncounterNo", encounterNo), Text("@PatientCode", patientCode), Text("@DocumentTypeId", documentTypeId)],
                MaxRecordRows,
                cancellationToken)
                .ConfigureAwait(false);
            var matches = rows
                .Select(r => (PatientId: HisRow.Text(r, "PatientId"), EncounterId: HisRow.Text(r, "EncounterId"), Existing: Count(r, "ExistingDocuments")))
                .Where(m => m.PatientId is not null && m.EncounterId is not null)
                .GroupBy(m => (m.PatientId, m.EncounterId))
                .Select(g => (g.Key.PatientId, g.Key.EncounterId, Existing: g.Max(m => m.Existing)))
                .ToList();
            return matches.Count switch
            {
                0 => EmrRecordResult.Of(EmrRecordStatus.NotFound),
                1 => new EmrRecordResult(EmrRecordStatus.Found, matches[0].PatientId, matches[0].EncounterId, matches[0].Existing),
                _ => EmrRecordResult.Of(EmrRecordStatus.Ambiguous),
            };
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, "tra lượt tiếp nhận", HisDatabaseReader.ErrorCode(ex));
            return EmrRecordResult.Of(EmrRecordStatus.Unavailable);
        }
    }

    public async Task<EmrCheckStatus> IsAttachedAsync(string attachmentId, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await ReadAsync(options.Value.AttachedQuery!, [Text("@AttachmentId", attachmentId)], 1, cancellationToken)
                .ConfigureAwait(false);
            return rows.Count > 0 ? EmrCheckStatus.Attached : EmrCheckStatus.NotAttached;
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, "kiểm tra bản đính kèm", HisDatabaseReader.ErrorCode(ex));
            return EmrCheckStatus.Unavailable;
        }
    }

    public async Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        var settings = options.Value;
        var connection = new SqlConnection(settings.ConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
            {
                LogSqlFailed(logger, "ghi bản đính kèm (kết nối)", HisDatabaseReader.ErrorCode(ex));
                return new EmrWriteResult(EmrWriteStatus.Unavailable);
            }

            try
            {
                await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                await using var insert = Command(connection, transaction, settings.InsertCommand!, settings);
                insert.Parameters.AddRange(InsertParameters(attachment));
                var written = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                if (written < 1)
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    LogNotWritten(logger, "câu ghi không ghi dòng nào");
                    return new EmrWriteResult(EmrWriteStatus.Failed, "câu ghi không ghi dòng nào");
                }

                await using var check = Command(connection, transaction, settings.AttachedQuery!, settings);
                check.Parameters.Add(Text("@AttachmentId", attachment.AttachmentId));
                var found = await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
                if (!found)
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    LogNotWritten(logger, "câu kiểm tra không thấy bản vừa ghi");
                    return new EmrWriteResult(EmrWriteStatus.Failed, "câu kiểm tra không thấy bản vừa ghi, cần phòng CNTT xem lại cấu hình");
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new EmrWriteResult(EmrWriteStatus.Written);
            }
            catch (SqlException ex) when (ex.Number != SqlTimeout)
            {
                // Giao dịch chưa xác nhận được hoàn tác khi đóng kết nối.
                LogSqlFailed(logger, "ghi bản đính kèm", HisDatabaseReader.ErrorCode(ex));
                return new EmrWriteResult(EmrWriteStatus.Failed, "mã lỗi SQL " + ex.Number.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
            {
                LogSqlFailed(logger, "ghi bản đính kèm", HisDatabaseReader.ErrorCode(ex));
                return new EmrWriteResult(EmrWriteStatus.Unavailable);
            }
        }
    }

    /// <summary>Mọi giá trị là chuỗi, như công cụ ghi file của HIS; tham số không dùng trong câu thì SQL Server bỏ qua.</summary>
    internal static SqlParameter[] InsertParameters(EmrAttachment a) =>
    [
        Text("@AttachmentId", a.AttachmentId),
        Text("@DocumentTypeId", a.DocumentTypeId),
        Text("@DocumentTypeCode", a.DocumentTypeCode),
        Text("@DocumentTypeName", a.DocumentTypeName),
        Text("@FolderId", a.FolderId),
        Text("@FolderGroupName", a.FolderGroupName),
        Text("@PatientId", a.PatientId),
        Text("@EncounterId", a.EncounterId),
        Text("@EncounterNo", a.EncounterNo),
        Text("@PatientCode", a.PatientCode),
        Text("@FileName", a.FileName),
        Text("@FileTitle", a.FileTitle),
        Text("@FileType", a.FileType),
        Text("@FilePath", a.FilePath),
        Text("@EmployeeId", a.EmployeeId),
        Text("@ParentKey", a.ParentKey),
        Text("@FormNo", a.FormNo),
        Text("@TemplateName", a.TemplateName),
    ];

    private static int Count(IReadOnlyDictionary<string, object?> row, string column) =>
        int.TryParse(HisRow.Text(row, column), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0;

    private static SqlParameter Text(string name, string? value) =>
        new(name, SqlDbType.NVarChar, 4000) { Value = (object?)value ?? DBNull.Value };

    private static SqlCommand Command(SqlConnection connection, SqlTransaction? transaction, string text, EmrSendOptions settings) =>
        new(text.Trim().TrimEnd(';'), connection, transaction) { CommandTimeout = settings.TimeoutSeconds };

    private async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ReadAsync(
        string query, SqlParameter[] parameters, int limit, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, query, settings);
        command.Parameters.AddRange(parameters);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (rows.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount)
                .ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i), StringComparer.OrdinalIgnoreCase));
        }

        return rows;
    }

    private static CancellationTokenSource WithTimeout(EmrSendOptions settings, CancellationToken cancellationToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        return timeout;
    }

    private static bool IsHttpError(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or InvalidOperationException or NotSupportedException
        || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static JsonElement? Property(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static bool IsTruthy(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.Number => value.TryGetInt64(out var number) && number == 1,
        JsonValueKind.String => TruthyValues.Contains(value.GetString()?.Trim().ToLowerInvariant()),
        _ => false,
    };

    /// <summary>Chuỗi hoặc số nguyên (không nhận true/false), khác rỗng, khác "0".</summary>
    private static string? EmployeeId(JsonElement? value)
    {
        var text = value switch
        {
            { ValueKind: JsonValueKind.String } s => s.GetString()?.Trim(),
            { ValueKind: JsonValueKind.Number } n when n.TryGetInt64(out var number) => number.ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
        return string.IsNullOrEmpty(text) || text == "0" ? null : text;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dịch vụ HIS trả mã HTTP {StatusCode} khi {Step}.")]
    private static partial void LogHttpFailed(ILogger logger, string step, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không gọi được dịch vụ HIS khi {Step} ({Error}).")]
    private static partial void LogHttpUnreachable(ILogger logger, string step, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dịch vụ HIS trả phản hồi không dùng được khi {Step}.")]
    private static partial void LogBadResponse(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lỗi CSDL HIS khi {Step} (mã lỗi {Error}).")]
    private static partial void LogSqlFailed(ILogger logger, string step, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Không ghi bản đính kèm vào HIS: {Reason} (đã hoàn tác).")]
    private static partial void LogNotWritten(ILogger logger, string reason);

    private sealed record LoginBody(string Username, string Password);
}
