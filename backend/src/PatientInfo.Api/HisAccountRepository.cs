using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace PatientInfo.Api;

/// <summary>Một tài khoản đăng nhập HIS (quyết định 149). <c>IsActive</c> là null khi câu truy vấn không trả cột này.</summary>
public sealed record HisAccountDto(string AccountName, string? FullName, string? EmployeeCode, string? Department, bool? IsActive);

/// <summary>Một bảng kết quả của thủ tục xem quyền: tên cột và các dòng như HIS trả về, giá trị đã đổi thành chữ.</summary>
/// <param name="Truncated">Còn dòng chưa lấy vì quá <see cref="HisAccountRepository.MaxPermissionRows"/>.</param>
public sealed record HisAccountPermissionTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows, bool Truncated);

/// <summary>
/// Đọc danh sách tài khoản HIS (câu SELECT) và quyền của một tài khoản (thủ tục có sẵn trên HIS). Dùng tài khoản SQL riêng, không
/// dùng chung với tài khoản đọc thông tin người bệnh; giá trị luôn truyền qua tham số.
/// </summary>
public sealed partial class HisAccountRepository(IOptions<PatientInfoOptions> options)
{
    public const int MaxAccounts = 20_000;

    /// <summary>Số bảng kết quả nhiều nhất và số dòng nhiều nhất mỗi bảng của một lần xem quyền.</summary>
    public const int MaxPermissionTables = 30;

    public const int MaxPermissionRows = 10_000;

    public async Task<IReadOnlyList<HisAccountDto>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.HisAccountConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = settings.HisAccountQuery!.Trim().TrimEnd(';');
        command.CommandTimeout = settings.HisAccountTimeoutSeconds;
        var result = new List<HisAccountDto>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (result.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = Enumerable.Range(0, reader.FieldCount)
                .ToDictionary(reader.GetName, i => Text(reader.IsDBNull(i) ? null : reader.GetValue(i)), StringComparer.OrdinalIgnoreCase);
            if (row.GetValueOrDefault("AccountName") is { } name)
            {
                result.Add(new HisAccountDto(
                    name,
                    row.GetValueOrDefault("FullName"),
                    row.GetValueOrDefault("EmployeeCode"),
                    row.GetValueOrDefault("Department"),
                    Flag(row.GetValueOrDefault("IsActive"))));
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<HisAccountPermissionTable>> GetPermissionsAsync(string accountName, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.HisAccountConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        // Truyền theo vị trí nên không phụ thuộc tên tham số của thủ tục; tên thủ tục đã kiểm tra lúc khởi động (chỉ là một tên).
        command.CommandText = $"EXEC {settings.HisAccountPermissionProcedure!.Trim()} @AccountName";
        command.CommandTimeout = settings.HisAccountTimeoutSeconds;
        command.Parameters.Add(new SqlParameter("@AccountName", SqlDbType.NVarChar, PatientInfoOptions.MaxHisAccountNameLength) { Value = accountName });

        var tables = new List<HisAccountPermissionTable>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        do
        {
            if (reader.FieldCount == 0)
            {
                continue;
            }

            // Cột có thể chứa mật khẩu thì không đọc, không trả về.
            var columns = Enumerable.Range(0, reader.FieldCount).Where(i => !IsSecretColumn(reader.GetName(i))).ToArray();
            var rows = new List<IReadOnlyList<string?>>();
            var truncated = false;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (rows.Count == MaxPermissionRows)
                {
                    truncated = true;
                    break;
                }

                rows.Add([.. columns.Select(i => reader.IsDBNull(i) ? null : Text(reader.GetValue(i), trim: false))]);
            }

            tables.Add(new HisAccountPermissionTable([.. columns.Select(reader.GetName)], rows, truncated));
        }
        while (tables.Count < MaxPermissionTables && await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));

        return tables;
    }

    /// <summary>Tên cột nghe như mật khẩu, mã băm, khóa.</summary>
    public static bool IsSecretColumn(string name) => SecretColumn().IsMatch(name);

    private static bool? Flag(string? value) => value?.ToUpperInvariant() switch
    {
        "1" or "TRUE" or "Y" or "YES" => true,
        "0" or "FALSE" or "N" or "NO" => false,
        _ => null,
    };

    /// <summary>Đổi giá trị thành chữ; dữ liệu nhị phân thì không hiện. Khoảng trắng đầu dòng của bảng quyền là thụt lề, giữ nguyên.</summary>
    private static string? Text(object? value, bool trim = true)
    {
        var text = value switch
        {
            null or byte[] => null,
            DateTime date => date.ToString(date.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
            bool flag => flag ? "1" : "0",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
        text = trim ? text?.Trim() : text?.TrimEnd();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    [GeneratedRegex("PASS|PWD|MAT_?KHAU|HASH|SALT|SECRET|TOKEN", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretColumn();
}
