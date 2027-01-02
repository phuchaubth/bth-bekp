using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace PatientInfo.Api;

/// <summary>Lượt tiếp nhận đã bắt đầu khám (quyết định 181): giờ khám (giờ của bệnh viện) và mã HIS của bác sĩ khám.</summary>
public sealed record ExaminationDto(string EncounterNo, DateTime StartedAt, string DoctorCode, string? DoctorName);

/// <summary>
/// Đọc giờ khám của từng lượt tiếp nhận bằng câu truy vấn cấu hình được. Hỏi đúng các số tiếp nhận được gửi tới, từng số một trên cùng
/// một kết nối, để HIS tìm thẳng theo chỉ mục chứ không đọc cả danh sách ca khám.
/// </summary>
public sealed class ExaminationRepository(IOptions<PatientInfoOptions> options)
{
    private static readonly string[] DateTimeFormats =
        ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyyMMddHHmmss"];

    /// <summary>Các lượt đã bắt đầu khám; lượt có nhiều lần khám thì lấy lần sớm nhất.</summary>
    public async Task<IReadOnlyList<ExaminationDto>> FindAsync(IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encounterNos);
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = settings.ExaminationQuery!.Trim().TrimEnd(';');
        command.CommandTimeout = (int)PatientInfoProgram.ExaminationTimeout.TotalSeconds;
        var number = command.Parameters.Add(new SqlParameter("@EncounterNo", SqlDbType.NVarChar, PatientInfoProgram.MaxEncounterNoLength));

        var result = new List<ExaminationDto>();
        foreach (var encounterNo in encounterNos)
        {
            number.Value = encounterNo;
            ExaminationDto? first = null;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var row = Enumerable.Range(0, reader.FieldCount)
                    .ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i), StringComparer.OrdinalIgnoreCase);
                if (Map(encounterNo, row) is { } examination && (first is null || examination.StartedAt < first.StartedAt))
                {
                    first = examination;
                }
            }

            if (first is not null)
            {
                result.Add(first);
            }
        }

        return result;
    }

    /// <summary>Đổi một dòng kết quả; chưa có giờ khám hoặc chưa có bác sĩ thì coi như chưa khám.</summary>
    public static ExaminationDto? Map(string encounterNo, IReadOnlyDictionary<string, object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var code = Text(row, "DoctorCode");
        var startedAt = row.TryGetValue("StartedAt", out var value)
            ? value switch
            {
                DateTime dateTime => dateTime,
                DateTimeOffset offset => offset.DateTime,
                string text when DateTime.TryParseExact(text.Trim(), DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) => parsed,
                _ => (DateTime?)null,
            }
            : null;
        return code is null || startedAt is null
            ? null
            : new ExaminationDto(encounterNo, DateTime.SpecifyKind(startedAt.Value, DateTimeKind.Unspecified), code, Text(row, "DoctorName"));
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is not null
            && Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } text
            ? text
            : null;
}
