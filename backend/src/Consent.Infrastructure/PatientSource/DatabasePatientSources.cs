using System.Data;
using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Patients;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.PatientSource;

/// <summary>
/// Đọc thẳng CSDL chung (các view bệnh viện tạo đọc sang HIS) bằng câu truy vấn cấu hình được (<c>PatientSource:Provider</c> =
/// <c>Database</c>, quyết định 103). Giá trị luôn truyền qua tham số, không ghép chuỗi. Mỗi dòng kết quả đổi thành từ điển
/// theo tên cột (không phân biệt hoa thường) để ánh xạ như PatientInfo.Api.
/// </summary>
public sealed class HisDatabaseReader(IOptions<PatientSourceOptions> options)
{
    /// <summary>Đọc tối đa <paramref name="limit"/> dòng của <paramref name="query"/>.</summary>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ReadAsync(
        string query, IEnumerable<SqlParameter> parameters, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(parameters);
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = query.Trim().TrimEnd(';');
        command.CommandTimeout = Math.Max(1, settings.QueryTimeoutSeconds);
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (rows.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount)
                .ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i), StringComparer.OrdinalIgnoreCase));
        }

        return rows;
    }

    internal static SqlParameter PatientCode(string? value) =>
        new("@PatientCode", SqlDbType.NVarChar, 50) { Value = (object?)value ?? DBNull.Value };

    internal static SqlParameter CitizenId(string? value) =>
        new("@CitizenId", SqlDbType.NVarChar, 20) { Value = (object?)value ?? DBNull.Value };

    internal static SqlParameter FullName(string? value) =>
        new("@FullName", SqlDbType.NVarChar, 100) { Value = (object?)value ?? DBNull.Value };

    internal static SqlParameter BirthYear(int? value) =>
        new("@BirthYear", SqlDbType.Int) { Value = (object?)value ?? DBNull.Value };

    internal static SqlParameter Day(string name, DateOnly value) =>
        new(name, SqlDbType.DateTime2) { Value = value.ToDateTime(TimeOnly.MinValue) };

    /// <summary>Lỗi đọc CSDL (kết nối, quá thời gian, sai câu truy vấn, không có quyền): người dùng vẫn nhập tay được.</summary>
    internal static bool IsDatabaseError(Exception ex, CancellationToken cancellationToken) =>
        ex is SqlException or InvalidOperationException or TimeoutException
        || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    /// <summary>Mã lỗi SQL để ghi nhật ký (không ghi nội dung lỗi vì có thể chứa giá trị tham số).</summary>
    internal static string ErrorCode(Exception ex) =>
        ex is SqlException sql ? sql.Number.ToString(CultureInfo.InvariantCulture) : ex.GetType().Name;
}

/// <summary>Ánh xạ một dòng kết quả theo tên cột, cùng quy tắc với PatientInfo.Api.</summary>
internal static class HisRow
{
    private static readonly string[] DateFormats = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "yyyyMMdd", "dd-MM-yyyy"];

    private static readonly string[] DateTimeFormats =
        ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyyMMddHHmmss"];

    public static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is not null
            && Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } text
            ? text
            : null;

    public static DateOnly? Date(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value)
            ? value switch
            {
                DateTime dateTime => DateOnly.FromDateTime(dateTime),
                DateTimeOffset offset => DateOnly.FromDateTime(offset.Date),
                DateOnly date => date,
                string text when DateOnly.TryParseExact(text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) => parsed,
                _ => null,
            }
            : null;

    public static DateTime? DateTimeValue(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value)
            ? value switch
            {
                DateTime dateTime => DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified),
                DateTimeOffset offset => DateTime.SpecifyKind(offset.DateTime, DateTimeKind.Unspecified),
                string text when DateTime.TryParseExact(text.Trim(), DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) => parsed,
                _ => null,
            }
            : null;

    public static int? Number(IReadOnlyDictionary<string, object?> row, string column) =>
        Text(row, column) is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>Số nguyên ≥ 0 (số liệu trong ngày); kiểu khác hoặc số âm thì null.</summary>
    public static int? Count(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var raw)
            ? raw switch
            {
                int number when number >= 0 => number,
                long number when number is >= 0 and <= int.MaxValue => (int)number,
                short number when number >= 0 => number,
                byte number => number,
                decimal number when number >= 0 && number <= int.MaxValue && decimal.Truncate(number) == number => (int)number,
                string text when int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            }
            : null;

    /// <summary>
    /// Mã, họ tên, năm sinh trên HIS của một lượt tra theo họ tên (quyết định 126): năm sinh lấy cột BirthYear, không có thì năm
    /// của cột DateOfBirth; thiếu họ tên hoặc năm sinh thì null (không đối chiếu được).
    /// </summary>
    public static ExternalEncounterPatient? EncounterPatient(IReadOnlyDictionary<string, object?> row) =>
        Text(row, "FullName") is { } fullName && (Count(row, "BirthYear") ?? Date(row, "DateOfBirth")?.Year) is { } birthYear
            ? new ExternalEncounterPatient(Text(row, "PatientCode"), fullName, birthYear)
            : null;

    public static ExternalPatient Patient(IReadOnlyDictionary<string, object?> row, PatientSourceOptions settings) => new(
        Text(row, "PatientCode"),
        Text(row, "FullName"),
        Date(row, "DateOfBirth"),
        GenderOf(Text(row, "Gender"), settings),
        Text(row, "CitizenId"),
        Text(row, "PhoneNumber"),
        Text(row, "PermanentAddress"),
        Text(row, "CurrentAddress"),
        Text(row, "Ethnicity"),
        Text(row, "Occupation"),
        Text(row, "Nationality"),
        Text(row, "HealthInsuranceNumber")?.ToUpperInvariant(),
        Date(row, "CitizenIdIssueDate"),
        Text(row, "OldIdNumber"));

    private static Gender? GenderOf(string? value, PatientSourceOptions settings)
    {
        if (value is null)
        {
            return null;
        }

        if (settings.EffectiveMaleValues.Any(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase)))
        {
            return Gender.Male;
        }

        return settings.EffectiveFemaleValues.Any(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase)) ? Gender.Female : null;
    }
}

/// <summary>Tra người bệnh trên CSDL chung (quyết định 103). Lỗi CSDL trả về <see cref="PatientSourceStatus.Unavailable"/>.</summary>
internal sealed partial class DatabasePatientSource(
    HisDatabaseReader reader, IOptions<PatientSourceOptions> options, ILogger<DatabasePatientSource> logger) : IPatientSource
{
    public bool IsEnabled => true;

    public async Task<PatientSourceResult> FindAsync(string? patientCode, string? citizenId, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        try
        {
            var rows = await reader.ReadAsync(
                settings.Query!, [HisDatabaseReader.PatientCode(patientCode), HisDatabaseReader.CitizenId(citizenId)], 1, cancellationToken)
                .ConfigureAwait(false);
            return rows.Count == 0
                ? PatientSourceResult.NotFound
                : new PatientSourceResult(PatientSourceStatus.Found, HisRow.Patient(rows[0], settings));
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogFailed(logger, HisDatabaseReader.ErrorCode(ex));
            return PatientSourceResult.Unavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lỗi CSDL chung khi tra người bệnh (mã lỗi {Error}).")]
    private static partial void LogFailed(ILogger logger, string error);
}

/// <summary>
/// Lượt tiếp nhận trên CSDL chung (quyết định 25, 103): mới nhất trước, tối đa 200 lượt. Câu truy vấn dùng @FullName, @BirthYear
/// thì tra được theo họ tên kèm năm sinh (quyết định 126); không dùng thì báo <see cref="EncounterSourceStatus.NotSupported"/>.
/// </summary>
internal sealed partial class DatabaseEncounterSource(
    HisDatabaseReader reader, IOptions<PatientSourceOptions> options, ILogger<DatabaseEncounterSource> logger) : IEncounterSource
{
    public const int MaxEncounters = 200;

    public bool IsEnabled => true;

    public Task<EncounterSourceResult> FindAsync(
        string? patientCode, string? citizenId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        ReadAsync(patientCode, citizenId, null, null, from, to, cancellationToken);

    public Task<EncounterSourceResult> FindByNameAsync(
        string fullName, int birthYear, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        options.Value.SupportsNameSearch
            ? ReadAsync(null, null, fullName, birthYear, from, to, cancellationToken)
            : Task.FromResult(EncounterSourceResult.NotSupported);

    /// <summary>Tham số không dùng truyền NULL (câu truy vấn có thể nhắc tới cả bốn khóa).</summary>
    private async Task<EncounterSourceResult> ReadAsync(
        string? patientCode, string? citizenId, string? fullName, int? birthYear, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.HasEncounterQuery)
        {
            return EncounterSourceResult.Unavailable;
        }

        try
        {
            var rows = await reader.ReadAsync(
                settings.EncounterQuery!,
                [
                    HisDatabaseReader.PatientCode(patientCode),
                    HisDatabaseReader.CitizenId(citizenId),
                    HisDatabaseReader.FullName(fullName),
                    HisDatabaseReader.BirthYear(birthYear),
                    HisDatabaseReader.Day("@From", from),
                    HisDatabaseReader.Day("@To", to.AddDays(1)),
                ],
                int.MaxValue,
                cancellationToken).ConfigureAwait(false);
            var byName = fullName is not null;
            List<ExternalEncounter> encounters =
            [
                .. rows
                    .Select(r => (No: HisRow.Text(r, "EncounterNo"), At: HisRow.DateTimeValue(r, "ReceivedAt"), Row: r))
                    .Where(x => x.No is not null && x.At is not null)
                    .Select(x => new ExternalEncounter(
                        x.No!,
                        x.At!.Value,
                        HisRow.Text(x.Row, "Place"),
                        HisRow.Text(x.Row, "ReceivedBy"),
                        byName ? HisRow.EncounterPatient(x.Row) : null,
                        HisRow.Text(x.Row, "PatientCode")))
                    .Where(e => !byName || e.Patient is not null)
                    .OrderByDescending(e => e.ReceivedAt)
                    .Take(MaxEncounters),
            ];
            return new EncounterSourceResult(EncounterSourceStatus.Found, encounters);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogFailed(logger, HisDatabaseReader.ErrorCode(ex));
            return EncounterSourceResult.Unavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lỗi CSDL chung khi tra lượt tiếp nhận (mã lỗi {Error}).")]
    private static partial void LogFailed(ILogger logger, string error);
}

/// <summary>
/// Y lệnh điều trị của người bệnh trên CSDL chung (quyết định 135), tối đa 500 dòng. Chưa đặt câu truy vấn thì báo
/// <see cref="TreatmentOrderSourceStatus.Unavailable"/>.
/// </summary>
internal sealed partial class DatabaseTreatmentOrderSource(
    HisDatabaseReader reader, IOptions<PatientSourceOptions> options, ILogger<DatabaseTreatmentOrderSource> logger) : ITreatmentOrderSource
{
    public const int MaxRows = 500;

    public async Task<TreatmentOrderSourceResult> FindAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.HasTreatmentOrderQuery)
        {
            return TreatmentOrderSourceResult.Unavailable;
        }

        try
        {
            var rows = await reader.ReadAsync(
                settings.TreatmentOrderQuery!,
                [HisDatabaseReader.PatientCode(patientCode), HisDatabaseReader.Day("@From", from), HisDatabaseReader.Day("@To", to.AddDays(1))],
                MaxRows,
                cancellationToken).ConfigureAwait(false);
            List<ExternalTreatmentOrder> orders =
            [
                .. rows
                    .Select(r => (Id: HisRow.Text(r, "OrderId"), At: HisRow.DateTimeValue(r, "OrderedAt"), Content: HisRow.Text(r, "Content"), Row: r))
                    .Where(x => x.Id is not null && x.At is not null && x.Content is not null)
                    .Select(x => new ExternalTreatmentOrder(x.Id!, x.At!.Value, x.Content!, HisRow.Text(x.Row, "OrderedBy"))),
            ];
            return new TreatmentOrderSourceResult(TreatmentOrderSourceStatus.Found, orders);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogFailed(logger, HisDatabaseReader.ErrorCode(ex));
            return TreatmentOrderSourceResult.Unavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lỗi CSDL chung khi đọc y lệnh điều trị (mã lỗi {Error}).")]
    private static partial void LogFailed(ILogger logger, string error);
}

/// <summary>Số liệu trong ngày cho bảng tổng hợp điều dưỡng trên CSDL chung (quyết định 31, 103), tối đa 1000 dòng.</summary>
internal sealed partial class DatabaseDailyStatisticsSource(
    HisDatabaseReader reader, IOptions<PatientSourceOptions> options, ILogger<DatabaseDailyStatisticsSource> logger)
    : IDailyStatisticsSource
{
    public const int MaxRows = 1000;

    public bool IsEnabled => true;

    public async Task<DailyStatisticsResult> GetAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.HasDailyStatisticsQuery)
        {
            return DailyStatisticsResult.Unavailable;
        }

        try
        {
            var rows = await reader.ReadAsync(
                settings.DailyStatisticsQuery!,
                [HisDatabaseReader.Day("@From", date), HisDatabaseReader.Day("@To", date.AddDays(1))],
                MaxRows,
                cancellationToken).ConfigureAwait(false);
            List<ExternalDailyStatistic> items =
            [
                .. rows
                    .Select(r => (Indicator: HisRow.Text(r, "Indicator"), Value: HisRow.Count(r, "Value"), Row: r))
                    .Where(x => x.Indicator is not null && x.Value is not null)
                    .Select(x => new ExternalDailyStatistic(x.Indicator!, HisRow.Text(x.Row, "DepartmentCode"), x.Value!.Value)),
            ];
            return new DailyStatisticsResult(DailyStatisticsSourceStatus.Found, items);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogFailed(logger, HisDatabaseReader.ErrorCode(ex));
            return DailyStatisticsResult.Unavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lỗi CSDL chung khi lấy số liệu trong ngày (mã lỗi {Error}).")]
    private static partial void LogFailed(ILogger logger, string error);
}

/// <summary>
/// Danh mục khoa/phòng trên CSDL chung (quyết định 42, 103). Hơn 2000 dòng thì báo lỗi, không cắt bớt: khoa/phòng không có
/// trong danh mục sẽ thành ngừng sử dụng.
/// </summary>
internal sealed partial class DatabaseDepartmentSource(
    HisDatabaseReader reader, IOptions<PatientSourceOptions> options, ILogger<DatabaseDepartmentSource> logger) : IDepartmentSource
{
    public const int MaxRows = 2000;

    public bool IsEnabled => true;

    public async Task<DepartmentSourceResult> GetAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.HasDepartmentQuery)
        {
            return DepartmentSourceResult.NotConfigured;
        }

        try
        {
            var rows = await reader.ReadAsync(settings.DepartmentQuery!, [], MaxRows + 1, cancellationToken).ConfigureAwait(false);
            if (rows.Count > MaxRows)
            {
                LogTooMany(logger, MaxRows);
                return DepartmentSourceResult.Unavailable;
            }

            List<ExternalDepartment> items =
            [
                .. rows
                    .Select(r => (Code: HisRow.Text(r, "Code"), Name: HisRow.Text(r, "Name")))
                    .Where(x => x.Code is not null)
                    .Select(x => new ExternalDepartment(x.Code!, x.Name ?? x.Code!)),
            ];
            return new DepartmentSourceResult(DepartmentSourceStatus.Found, items);
        }
        catch (Exception ex) when (HisDatabaseReader.IsDatabaseError(ex, cancellationToken))
        {
            LogFailed(logger, HisDatabaseReader.ErrorCode(ex));
            return DepartmentSourceResult.Unavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lỗi CSDL chung khi lấy danh mục khoa/phòng (mã lỗi {Error}).")]
    private static partial void LogFailed(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Danh mục khoa/phòng có hơn {Max} dòng: chỉ lấy khoa/phòng đang hoạt động.")]
    private static partial void LogTooMany(ILogger logger, int max);
}
