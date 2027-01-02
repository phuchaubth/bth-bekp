using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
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

    /// <summary>
    /// Không tự theo chuyển hướng: mật khẩu HIS không bị gửi lại sang địa chỉ khác. Không giữ cookie: phiên HIS cấp cho người này không
    /// đi kèm lần xác thực hay gửi tệp của người khác.
    /// </summary>
    public static EmrSendHttp CreateDefault() =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AllowAutoRedirect = false, UseCookies = false });

    public void Dispose() => Client.Dispose();
}

/// <summary>Chưa cấu hình đẩy PDF lên HIS (mục <c>EmrSend</c> để trống).</summary>
internal sealed class DisabledEmrGateway : IEmrGateway
{
    public EmrTarget? Target => null;

    public string? InpatientProblem => "chưa cấu hình";

    public Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken) => Task.FromResult(EmrCatalog.Unavailable);

    public Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken) =>
        Task.FromResult(HisLoginResult.Of(HisLoginStatus.Unavailable));

    public Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, string folderId, bool inpatient, CancellationToken cancellationToken) =>
        Task.FromResult(EmrRecordResult.Of(EmrRecordStatus.Unavailable));

    public Task<EmrCheckResult> IsAttachedAsync(string attachmentId, string encounterNo, CancellationToken cancellationToken) =>
        Task.FromResult(new EmrCheckResult(EmrCheckStatus.Unavailable));

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(EmrUploadResult.Of(EmrUploadStatus.Unavailable));

    public Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken) =>
        Task.FromResult(new EmrWriteResult(EmrWriteStatus.Unavailable));
}

/// <summary>
/// Đẩy PDF lên HIS theo cách công cụ ghi file của HIS làm (quyết định 196, 200):
/// <list type="bullet">
/// <item>xác thực: POST JSON <c>username</c>, <c>password</c>; thành công khi HTTP 200, <c>success</c> đúng (true, 1, "true", "yes",
/// "success"), <c>code</c> = "00", <c>data.employeeid</c> là chuỗi hoặc số nguyên khác rỗng, khác "0". HIS nói rõ là không được
/// (<c>success</c> sai, <c>code</c> khác "00", HTTP 401, HTTP 400 hay 403 kèm JSON) mới là sai tài khoản; phản hồi thiếu mục là HIS trả
/// lời lạ;</item>
/// <item>lưu tệp: POST multipart/form-data, trường <c>file</c>; nội dung phản hồi (bỏ khoảng trắng hai đầu và dấu nháy kép) là đường dẫn
/// tệp;</item>
/// <item>CSDL HIS: các câu SQL cấu hình được, mọi giá trị truyền bằng tham số chuỗi; câu ghi chạy trong giao dịch, kiểm tra lại bằng mã
/// đính kèm trước khi xác nhận.</item>
/// </list>
/// Nhật ký và lý do trả về chỉ có mã HTTP, mã lỗi SQL; không có mật khẩu, mã người bệnh, tên bảng, địa chỉ hay nội dung phản hồi.
/// </summary>
internal sealed partial class EmrGateway(EmrSendHttp http, IOptions<EmrSendOptions> options, ILogger<EmrGateway> logger) : IEmrGateway
{
    /// <summary>Số loại tài liệu, số thư mục tối đa đọc từ HIS.</summary>
    private const int MaxCatalogRows = 1000;

    /// <summary>
    /// Số dòng tối đa đọc khi tra lượt tiếp nhận. Rộng vì câu tra bệnh án nội trú có thể trả mỗi lượt của người bệnh một dòng.
    /// </summary>
    internal const int MaxRecordRows = 1000;

    /// <summary>Mã lỗi SQL quá thời gian chờ.</summary>
    private const int SqlTimeout = -2;

    /// <summary>Tên cột bắt buộc trong kết quả của các câu truy vấn cấu hình được.</summary>
    private static readonly string[] DocumentTypeColumns = ["Id", "Code", "Name"];

    private static readonly string[] FolderColumns = ["Id", "Name"];

    private static readonly string[] RecordColumns = ["PatientId", "EncounterId"];

    private static readonly string[] InpatientRecordColumns = [.. RecordColumns, "InpatientId", "InpatientNo"];

    private static readonly string[] TruthyValues = ["true", "1", "yes", "success"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EmrTarget? Target => options.Value.Target;

    public string? InpatientProblem => options.Value.InpatientMissing is { Count: > 0 } missing
        ? "chưa đặt hoặc đặt chưa đúng " + string.Join(", ", missing)
        : null;

    public async Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken)
    {
        var reading = "loại tài liệu";
        // Các câu dùng chung một hạn chờ: cộng lại vẫn trả lời kịp trước khi máy chủ web ngắt.
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            // Dòng thiếu ID hoặc mã thì bỏ; thiếu tên thì lấy mã, ID làm tên; HIS trả trùng ID thì giữ dòng đầu.
            var documentTypes = (await ReadAsync(options.Value.DocumentTypeQuery!, [], DocumentTypeColumns, MaxCatalogRows, startedAt, cancellationToken)
                .ConfigureAwait(false))
                .Select(r => HisRow.Text(r, "Id") is { } id && HisRow.Text(r, "Code") is { } code
                    ? new EmrDocumentType(id, code, HisRow.Text(r, "Name") ?? code)
                    : null)
                .OfType<EmrDocumentType>()
                .DistinctBy(d => d.Id)
                .ToList();
            reading = "cây bệnh án";
            var folders = await ReadFoldersAsync(options.Value.FolderQuery!, inpatient: false, startedAt, cancellationToken).ConfigureAwait(false);
            var (inpatientFolders, inpatientProblem) = await ReadInpatientFoldersAsync(startedAt, cancellationToken).ConfigureAwait(false);
            // Cây ngoại trú đứng trước: câu nội trú viết nhầm thành cây ngoại trú thì các dòng trùng bị bỏ, không thành vị trí nội trú giả.
            return new EmrCatalog(
                true, documentTypes, [.. folders.Concat(inpatientFolders).DistinctBy(f => f.Id)], InpatientProblem: inpatientProblem);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, "đọc danh mục bệnh án", HisDatabaseReader.ErrorCode(ex));
            return EmrCatalog.Unavailable with { Reason = $"{reading}: {SqlReason(ex)}" };
        }
    }

    private async Task<IReadOnlyList<EmrFolder>> ReadFoldersAsync(
        string query, bool inpatient, long startedAt, CancellationToken cancellationToken) =>
        [.. (await ReadAsync(query, [], FolderColumns, MaxCatalogRows, startedAt, cancellationToken).ConfigureAwait(false))
            .Select(r => HisRow.Text(r, "Id") is { } id
                ? new EmrFolder(id, HisRow.Text(r, "Name") ?? id, HisRow.Text(r, "GroupName"), HisRow.Text(r, "ParentId"), inpatient)
                : null)
            .OfType<EmrFolder>()];

    /// <summary>Cây nội trú; chưa cấu hình hoặc câu truy vấn lỗi thì trả lý do, danh mục của phiếu ngoại trú vẫn dùng được.</summary>
    private async Task<(IReadOnlyList<EmrFolder> Folders, string? Problem)> ReadInpatientFoldersAsync(
        long startedAt, CancellationToken cancellationToken)
    {
        if (InpatientProblem is { } problem)
        {
            return ([], problem);
        }

        try
        {
            return (await ReadFoldersAsync(options.Value.InpatientFolderQuery!, inpatient: true, startedAt, cancellationToken).ConfigureAwait(false), null);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, "đọc cây bệnh án nội trú", HisDatabaseReader.ErrorCode(ex));
            return ([], SqlReason(ex));
        }
    }

    public async Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var timeout = WithTimeout(settings, cancellationToken);
        try
        {
            // Khai báo độ dài (Content-Length), không gửi chia khúc như JsonContent: nhiều dịch vụ đọc thân yêu cầu theo độ dài này, chia khúc
            // thì thấy thân rỗng và báo sai tài khoản.
            using var body = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new LoginBody(username, password), Json));
            body.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var message = new HttpRequestMessage(HttpMethod.Post, settings.LoginUrl) { Content = body };
            using var response = await http.Client.SendAsync(message, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                LogHttpFailed(logger, "xác thực", (int)response.StatusCode);
                // 400, 403 kèm JSON là dịch vụ xác thực trả lời về tài khoản; kèm trang HTML hay không kèm gì là máy chủ web, proxy, tường lửa
                // không nhận địa chỉ này: báo sai mật khẩu thì người dùng gõ lại mãi.
                var refused = response.StatusCode == HttpStatusCode.Unauthorized
                    || (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden
                        && IsJsonObject(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false)));
                return refused
                    ? HisLoginResult.Of(HisLoginStatus.Rejected)
                    : HisLoginResult.Of(HisLoginStatus.Unavailable, HttpReason(response.StatusCode));
            }

            return ParseLogin(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
        }
        catch (Exception ex) when (IsHttpError(ex, cancellationToken))
        {
            LogHttpUnreachable(logger, "xác thực", ex.GetType().Name);
            return HisLoginResult.Of(HisLoginStatus.Unavailable, HttpReason(ex));
        }
    }

    /// <summary>
    /// Đọc phản hồi xác thực theo quy tắc của công cụ ghi file của HIS. Chỉ báo sai tài khoản khi HIS nói rõ là không được; phản hồi thiếu
    /// mục hay không có mã nhân viên thì báo đúng chuyện đó, để người dùng không gõ lại mật khẩu mãi.
    /// </summary>
    internal HisLoginResult ParseLogin(string body)
    {
        HisLoginResult Strange(string step, string reason)
        {
            LogBadResponse(logger, step);
            return HisLoginResult.Of(HisLoginStatus.Unavailable, reason);
        }

        using (var document = ParseJson(body))
        {
            if (document?.RootElement is not { ValueKind: JsonValueKind.Object } root)
            {
                return Strange("xác thực", BadResponse);
            }

            var success = Property(root, "success");
            var code = Property(root, "code") is { ValueKind: JsonValueKind.String } value ? value.GetString()?.Trim() : null;
            if ((success is { } flag && !IsTruthy(flag)) || (code is not null && code != "00"))
            {
                return HisLoginResult.Of(HisLoginStatus.Rejected);
            }

            if (success is null || code is null)
            {
                return Strange("xác thực (thiếu success hoặc code)", BadResponse);
            }

            var data = Property(root, "data") is { ValueKind: JsonValueKind.Object } found ? found : (JsonElement?)null;
            var employeeId = data is { } employee ? EmployeeId(Property(employee, "employeeid")) : null;
            if (employeeId is null || employeeId.Length > HisAccountLink.EmployeeIdMaxLength)
            {
                return Strange("xác thực (mã nhân viên)", "HIS không trả mã nhân viên của tài khoản này");
            }

            var name = Property(data!.Value, "employeename") is { ValueKind: JsonValueKind.String } nameValue ? nameValue.GetString()?.Trim() : null;
            return new HisLoginResult(HisLoginStatus.Success, employeeId, string.IsNullOrEmpty(name) ? null : name);
        }
    }

    /// <summary><c>null</c> khi không phải JSON (trang HTML, chữ trống).</summary>
    private static JsonDocument? ParseJson(string body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsJsonObject(string body)
    {
        using var document = ParseJson(body);
        return document?.RootElement.ValueKind == JsonValueKind.Object;
    }

    public async Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var settings = options.Value;
        using var timeout = WithTimeout(settings, cancellationToken);
        try
        {
            // Phần tệp như curl, Postman và công cụ ghi file của HIS gửi: dòng đầu là name="file"; filename="<tên tệp>" (tên tệp chỉ có ký tự
            // ASCII), boundary không nằm trong dấu nháy.
            using var file = new ByteArrayContent(content);
            file.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"file\"", FileName = $"\"{fileName}\"" };
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            var boundary = Guid.NewGuid().ToString("N");
            using var form = new MultipartFormDataContent(boundary);
            form.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=" + boundary);
            form.Add(file);
            using var message = new HttpRequestMessage(HttpMethod.Post, settings.UploadUrl) { Content = form };
            using var response = await http.Client.SendAsync(message, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge
                or HttpStatusCode.UnsupportedMediaType or HttpStatusCode.UnprocessableEntity)
            {
                LogHttpFailed(logger, "lưu tệp", (int)response.StatusCode);
                return EmrUploadResult.Of(EmrUploadStatus.Failed, HttpReason(response.StatusCode), EmrFault.Unclear);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogHttpFailed(logger, "lưu tệp", (int)response.StatusCode);
                return EmrUploadResult.Of(
                    EmrUploadStatus.Unavailable, HttpReason(response.StatusCode), FaultOf(response.StatusCode));
            }

            var path = FilePathOf(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            if (path is null)
            {
                LogBadResponse(logger, "lưu tệp");
                return EmrUploadResult.Of(EmrUploadStatus.Unavailable, BadResponse, EmrFault.Configuration);
            }

            return new EmrUploadResult(EmrUploadStatus.Uploaded, path);
        }
        catch (Exception ex) when (IsHttpError(ex, cancellationToken))
        {
            LogHttpUnreachable(logger, "lưu tệp", ex.GetType().Name);
            return EmrUploadResult.Of(EmrUploadStatus.Unavailable, HttpReason(ex), FaultOf(ex));
        }
    }

    /// <summary>
    /// Đường dẫn tệp trong phản hồi: bỏ khoảng trắng hai đầu và dấu nháy kép; phải có dấu <c>/</c> hoặc <c>\</c>, trước dấu đó không có khoảng
    /// trắng, một dòng, không phải trang HTML hay JSON (đối tượng, danh sách), không quá độ dài cột. Phản hồi khác (<c>null</c>, <c>-1</c>, câu
    /// báo lỗi, kể cả câu có nhắc tên tệp) thì không ghi vào bệnh án một đường dẫn không mở được.
    /// </summary>
    internal static string? FilePathOf(string body)
    {
        var path = body.Trim().Replace("\"", string.Empty, StringComparison.Ordinal).Trim();
        var separator = path.AsSpan().IndexOfAny('/', '\\');
        return path.Length <= EmrSubmission.FilePathMaxLength && separator >= 0 && !path.AsSpan(0, separator).Contains(' ')
            && !path.Any(char.IsControl) && !path.Contains('<', StringComparison.Ordinal) && path[0] is not ('{' or '[')
            ? path
            : null;
    }

    public async Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, string folderId, bool inpatient, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await ReadAsync(
                inpatient ? options.Value.InpatientRecordQuery! : options.Value.RecordQuery!,
                [
                    Text("@EncounterNo", encounterNo), Text("@PatientCode", patientCode), Text("@DocumentTypeId", documentTypeId),
                    Text("@FolderId", folderId),
                ],
                inpatient ? InpatientRecordColumns : RecordColumns,
                MaxRecordRows,
                Stopwatch.GetTimestamp(),
                cancellationToken)
                .ConfigureAwait(false);
            return ToRecord(rows, inpatient);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, inpatient ? "tra bệnh án nội trú" : "tra lượt tiếp nhận", HisDatabaseReader.ErrorCode(ex));
            return EmrRecordResult.Of(EmrRecordStatus.Unavailable, SqlReason(ex), FaultOf(ex));
        }
    }

    /// <summary>
    /// Kết quả của câu tra. Tra nội trú thì chỉ dùng dòng có đủ ID và số bệnh án (HIS để 0 khi chưa có), lấy mọi giá trị từ cùng một dòng vì
    /// bệnh án có thể thuộc lượt khác lượt đã tra; có lượt mà chưa có bệnh án thì trả về lượt đó, không kèm bệnh án. Dòng của hai người bệnh,
    /// hoặc đủ số dòng tối đa (có thể còn bệnh án chưa đọc tới) thì không chọn dòng nào, kể cả khi chỉ một dòng có bệnh án.
    /// </summary>
    internal static EmrRecordResult ToRecord(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, bool inpatient)
    {
        string? InpatientValue(IReadOnlyDictionary<string, object?> row, string column) =>
            inpatient && HisRow.Text(row, column) is { } value && value != "0" ? value : null;

        var encounters = rows
            .Select(r => new EmrRecordResult(
                EmrRecordStatus.Found,
                HisRow.Text(r, "PatientId"),
                HisRow.Text(r, "EncounterId"),
                Count(r, "ExistingDocuments"),
                InpatientId: InpatientValue(r, "InpatientId"),
                InpatientNo: InpatientValue(r, "InpatientNo")))
            .Where(r => r.PatientId is not null && r.EncounterId is not null)
            .Select(r => r.InpatientId is null || r.InpatientNo is null ? r with { InpatientId = null, InpatientNo = null } : r)
            .GroupBy(r => r with { ExistingDocuments = null })
            .Select(g => g.Key with { ExistingDocuments = g.Max(r => r.ExistingDocuments) })
            .ToList();
        if (inpatient && (rows.Count >= MaxRecordRows || encounters.DistinctBy(r => r.PatientId).Count() > 1))
        {
            return EmrRecordResult.Of(EmrRecordStatus.Ambiguous);
        }

        var matches = inpatient ? encounters.FindAll(r => r.InpatientId is not null) : encounters;
        return matches.Count switch
        {
            1 => matches[0],
            > 1 => EmrRecordResult.Of(EmrRecordStatus.Ambiguous),
            _ when encounters.Count > 0 => encounters[0],
            _ => EmrRecordResult.Of(EmrRecordStatus.NotFound),
        };
    }

    public async Task<EmrCheckResult> IsAttachedAsync(string attachmentId, string encounterNo, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await ReadAsync(
                options.Value.AttachedQuery!, AttachedParameters(attachmentId, encounterNo), [], 1, Stopwatch.GetTimestamp(), cancellationToken)
                .ConfigureAwait(false);
            return new EmrCheckResult(IsFound(rows) ? EmrCheckStatus.Attached : EmrCheckStatus.NotAttached);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogSqlFailed(logger, "kiểm tra bản đính kèm", HisDatabaseReader.ErrorCode(ex));
            return new EmrCheckResult(EmrCheckStatus.Unavailable, SqlReason(ex), FaultOf(ex));
        }
    }

    /// <summary>
    /// Câu kiểm tra có thấy bản đính kèm không. Câu đếm (COUNT) luôn trả một dòng, kể cả khi không có bản nào: dòng chỉ có số 0 hoặc trống thì
    /// tính là không thấy, nếu không phần mềm báo đã lên HIS trong khi HIS không có gì.
    /// </summary>
    internal static bool IsFound(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows) =>
        rows.Any(row => row.Keys.Any(column => HisRow.Text(row, column) is not (null or "0" or "False")));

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
                return new EmrWriteResult(EmrWriteStatus.Unavailable, SqlReason(ex), FaultOf(ex));
            }

            try
            {
                var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    return await WriteAsync(connection, transaction, attachment, settings, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    await EndAsync(transaction).ConfigureAwait(false);
                }
            }
            catch (SqlException ex) when (ex.Number != SqlTimeout && ex.Class < 20)
            {
                // Giao dịch chưa xác nhận được hoàn tác khi đóng kết nối. Đứt kết nối (mức từ 20) thì không biết HIS đã ghi hay chưa.
                LogSqlFailed(logger, "ghi bản đính kèm", HisDatabaseReader.ErrorCode(ex));
                return new EmrWriteResult(EmrWriteStatus.Failed, SqlReason(ex), FaultOf(ex));
            }
            catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
            {
                LogSqlFailed(logger, "ghi bản đính kèm", HisDatabaseReader.ErrorCode(ex));
                return new EmrWriteResult(EmrWriteStatus.Unavailable, SqlReason(ex));
            }
        }
    }

    private async Task<EmrWriteResult> WriteAsync(
        SqlConnection connection, SqlTransaction transaction, EmrAttachment attachment, EmrSendOptions settings, CancellationToken cancellationToken)
    {
        var command = attachment.InpatientId is null ? settings.InsertCommand! : settings.InpatientInsertCommand!;
        await using var insert = Command(connection, transaction, command, settings);
        insert.Parameters.AddRange(InsertParameters(attachment));
        var written = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (written < 1)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            LogNotWritten(logger, "câu ghi không ghi dòng nào");
            return new EmrWriteResult(EmrWriteStatus.Failed, "câu ghi không ghi dòng nào", EmrFault.Unclear);
        }

        await using var check = Command(connection, transaction, settings.AttachedQuery!, settings);
        check.Parameters.AddRange(AttachedParameters(attachment.AttachmentId, attachment.EncounterNo));
        bool found;
        await using (var reader = await check.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            found = IsFound(await RowsAsync(reader, [], 1, cancellationToken).ConfigureAwait(false));
        }

        if (!found)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            LogNotWritten(logger, "câu kiểm tra không thấy bản vừa ghi");
            return new EmrWriteResult(
                EmrWriteStatus.Failed, "câu kiểm tra không thấy bản vừa ghi, cần phòng CNTT xem lại cấu hình", EmrFault.Configuration);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new EmrWriteResult(EmrWriteStatus.Written);
    }

    /// <summary>
    /// Đóng giao dịch. Kết nối đứt đúng lúc này thì SqlClient có khi tự lỗi (NullReferenceException), che mất lỗi thật là mất kết nối. Bỏ qua được: giao
    /// dịch chưa xác nhận luôn được hoàn tác khi đóng kết nối ngay sau đó.
    /// </summary>
    private static async ValueTask EndAsync(SqlTransaction transaction)
    {
        try
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
        }
        catch (NullReferenceException)
        {
            // Lỗi thật đang trên đường về nơi gọi.
        }
    }

    private static SqlParameter[] AttachedParameters(string attachmentId, string encounterNo) =>
        [Text("@AttachmentId", attachmentId), Text("@EncounterNo", encounterNo)];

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
        // Hồ sơ ngoại trú ghi "0", như công cụ ghi file của HIS.
        Text("@InpatientId", a.InpatientId ?? "0"),
    ];

    private static int? Count(IReadOnlyDictionary<string, object?> row, string column) =>
        int.TryParse(HisRow.Text(row, column), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : null;

    private static SqlParameter Text(string name, string? value) =>
        new(name, SqlDbType.NVarChar, 4000) { Value = (object?)value ?? DBNull.Value };

    private static SqlCommand Command(SqlConnection connection, SqlTransaction? transaction, string text, EmrSendOptions settings) =>
        new(text.Trim().TrimEnd(';'), connection, transaction) { CommandTimeout = settings.TimeoutSeconds };

    /// <summary>Chạy một câu truy vấn; hạn chờ tính từ <paramref name="startedAt"/>, gồm cả lúc mở kết nối.</summary>
    private async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ReadAsync(
        string query, SqlParameter[] parameters, string[] columns, int limit, long startedAt, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, query, settings);
        command.CommandTimeout = Math.Max(1, settings.TimeoutSeconds - (int)Stopwatch.GetElapsedTime(startedAt).TotalSeconds);
        command.Parameters.AddRange(parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await RowsAsync(reader, columns, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Các dòng kết quả theo tên cột (không phân biệt hoa thường; tên lặp lại thì lấy cột đầu). Thiếu cột bắt buộc thì báo, kể cả khi không có
    /// dòng nào: im lặng bỏ qua thì màn hình nói HIS chưa có dữ liệu, trong khi chỗ sai là câu truy vấn.
    /// </summary>
    internal static async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> RowsAsync(
        DbDataReader reader, string[] columns, int limit, CancellationToken cancellationToken)
    {
        var names = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
        var missing = columns.Except(names, StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
        {
            throw new MissingColumnsException(string.Join(", ", missing));
        }

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        while (rows.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < names.Count; i++)
            {
                row.TryAdd(names[i], reader.IsDBNull(i) ? null : reader.GetValue(i));
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Câu truy vấn cấu hình chạy được nhưng kết quả thiếu cột bắt buộc.</summary>
    internal sealed class MissingColumnsException(string columns) : InvalidOperationException("kết quả câu truy vấn thiếu cột " + columns);

    private static CancellationTokenSource WithTimeout(EmrSendOptions settings, CancellationToken cancellationToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        return timeout;
    }

    private static bool IsHttpError(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or InvalidOperationException or NotSupportedException
        || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    /// <summary>Phản hồi của dịch vụ HIS không như tài liệu kết nối.</summary>
    private const string BadResponse = "HIS trả lời không đúng dạng";

    private static string HttpReason(HttpStatusCode status) => "mã HTTP " + ((int)status).ToString(CultureInfo.InvariantCulture);

    private static string HttpReason(Exception ex) => ex switch
    {
        OperationCanceledException => "quá thời gian chờ",
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } => "không tìm thấy tên máy chủ",
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => "không thiết lập được kết nối HTTPS",
        _ => "không kết nối được",
    };

    private static string SqlReason(Exception ex) => ex switch
    {
        SqlException sql => SqlReason(sql.Number, sql.Class),
        MissingColumnsException => ex.Message,
        _ => "không kết nối được máy chủ SQL",
    };

    private static EmrFault FaultOf(Exception ex) => ex switch
    {
        SqlException sql => FaultOf(sql.Number, sql.Class),
        MissingColumnsException => EmrFault.Configuration,
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => EmrFault.Configuration,
        _ => EmrFault.Temporary,
    };

    /// <summary>Địa chỉ sai (kể cả khi HIS chỉ sang địa chỉ khác), hoặc dịch vụ không cho máy chủ này gọi, thì phải có người sửa.</summary>
    private static EmrFault FaultOf(HttpStatusCode status) =>
        (int)status is >= 500 or 408 or 425 or 429 ? EmrFault.Temporary : EmrFault.Configuration;

    /// <param name="severity">15 là câu lệnh cấu hình sai cú pháp; từ 17 là máy chủ SQL hết tài nguyên hoặc mất kết nối.</param>
    internal static EmrFault FaultOf(int number, byte severity) => number switch
    {
        // Thiếu quyền; sai bảng, cột, hàm, cú pháp, tham số; không vào, không ghi được CSDL; tài khoản SQL sai, bị khóa, hết hạn; chưa tin chứng chỉ.
        229 or 230 or 262 or 297 or 300
            or 102 or 137 or 156 or 170 or 201 or 207 or 208 or 209 or 213 or 243 or 264 or 544 or 2812 or 4104 or 4121 or 8120 or 8144
            or 916 or 911 or 3906 or 4060
            or 18452 or 18456 or 18470 or 18486 or 18487 or 18488 or -2146893019 => EmrFault.Configuration,
        // Khóa chết, chờ khóa, xung đột phiên bản; CSDL hoặc máy chủ SQL đang khởi động, khôi phục, bảo trì.
        SqlTimeout or 1205 or 1222 or 3960 or 921 or 922 or 924 or 927 or 942 or 945 or 17142 or 17187 or 18401 => EmrFault.Temporary,
        _ => severity switch { 15 => EmrFault.Configuration, >= 17 => EmrFault.Temporary, _ => EmrFault.Unclear },
    };

    /// <summary>Nghĩa của các mã lỗi SQL hay gặp khi nối HIS, để biết phải sửa gì mà không phải mở nhật ký máy chủ.</summary>
    /// <param name="severity">Mức nghiêm trọng của lỗi; từ 20 là lỗi kết nối (mã lỗi khi đó tùy hệ điều hành).</param>
    internal static string SqlReason(int number, byte severity)
    {
        var meaning = number switch
        {
            229 or 230 => "tài khoản SQL chưa có quyền trên bảng",
            208 => "không có bảng này, có thể chọn nhầm CSDL",
            207 => "bảng không có cột ghi trong câu lệnh",
            916 => "tài khoản SQL chưa được vào CSDL chứa bảng",
            4060 => "không mở được CSDL này, sai tên hoặc tài khoản SQL chưa được vào",
            18452 or 18456 => "SQL Server không nhận tài khoản hoặc mật khẩu",
            18470 or 18486 or 18487 or 18488 => "tài khoản SQL đang bị khóa, bị tắt hoặc hết hạn mật khẩu",
            SqlTimeout => "quá thời gian chờ",
            _ when severity >= 20 => "không kết nối được máy chủ SQL",
            _ => "câu lệnh SQL lỗi",
        };
        return $"{meaning}, mã lỗi {number.ToString(CultureInfo.InvariantCulture)}";
    }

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
