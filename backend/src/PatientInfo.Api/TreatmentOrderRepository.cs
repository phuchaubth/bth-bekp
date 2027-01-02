using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace PatientInfo.Api;

/// <summary>Một y lệnh điều trị của người bệnh trên HIS (quyết định 135; thời gian là giờ của bệnh viện).</summary>
public sealed record TreatmentOrderDto(string OrderId, DateTime OrderedAt, string Content, string? OrderedBy);

/// <summary>Đọc y lệnh điều trị bằng câu truy vấn cấu hình được; giá trị luôn truyền qua tham số (không ghép chuỗi).</summary>
public sealed class TreatmentOrderRepository(IOptions<PatientInfoOptions> options)
{
    private static readonly string[] DateTimeFormats =
        ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyyMMddHHmmss"];

    /// <summary>Các y lệnh từ <paramref name="from"/> đến hết ngày <paramref name="to"/>, cũ trước, tối đa 500 y lệnh.</summary>
    public async Task<IReadOnlyList<TreatmentOrderDto>> SearchAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = settings.TreatmentOrderQuery!.Trim().TrimEnd(';');
        command.CommandTimeout = Math.Max(1, settings.QueryTimeoutSeconds);
        command.Parameters.Add(new SqlParameter("@PatientCode", SqlDbType.NVarChar, 50) { Value = patientCode });
        command.Parameters.Add(new SqlParameter("@From", SqlDbType.DateTime2) { Value = from.ToDateTime(TimeOnly.MinValue) });
        command.Parameters.Add(new SqlParameter("@To", SqlDbType.DateTime2) { Value = to.AddDays(1).ToDateTime(TimeOnly.MinValue) });

        var result = new List<TreatmentOrderDto>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = Enumerable.Range(0, reader.FieldCount)
                .ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i), StringComparer.OrdinalIgnoreCase);
            if (Map(row) is { } order)
            {
                result.Add(order);
            }
        }

        return [.. result.OrderBy(o => o.OrderedAt).Take(PatientInfoProgram.MaxTreatmentOrders)];
    }

    /// <summary>Đổi một dòng kết quả thành y lệnh; thiếu mã, thời gian hoặc nội dung thì bỏ dòng.</summary>
    public static TreatmentOrderDto? Map(IReadOnlyDictionary<string, object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var id = Text(row, "OrderId");
        var content = Text(row, "Content");
        var orderedAt = row.TryGetValue("OrderedAt", out var value)
            ? value switch
            {
                DateTime dateTime => dateTime,
                DateTimeOffset offset => offset.DateTime,
                string text when DateTime.TryParseExact(text.Trim(), DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) => parsed,
                _ => (DateTime?)null,
            }
            : null;
        return id is null || content is null || orderedAt is null
            ? null
            : new TreatmentOrderDto(id, DateTime.SpecifyKind(orderedAt.Value, DateTimeKind.Unspecified), content, Text(row, "OrderedBy"));
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is not null
            && Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } text
            ? text
            : null;
}
