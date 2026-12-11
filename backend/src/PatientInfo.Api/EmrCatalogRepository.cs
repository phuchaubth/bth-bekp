using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace PatientInfo.Api;

/// <summary>Một loại tài liệu EMR của HIS: ID, mã, tên (quyết định 101).</summary>
public sealed record EmrDocumentTypeDto(string Id, string Code, string Name);

/// <summary>
/// Một nút trong cây thư mục hồ sơ bệnh án điện tử (EMR) của HIS: ID, tên, nhóm (dùng khi ghép mã cha của bản đính kèm),
/// nút cha, cấp và thứ tự để vẽ cây (quyết định 101).
/// </summary>
public sealed record EmrFolderDto(string Id, string Name, string? GroupName, string? ParentId, int? Level, int? SortOrder);

/// <summary>
/// Đọc danh mục loại tài liệu và cây thư mục EMR của HIS bằng câu truy vấn cấu hình được (quyết định 101). Kết quả không
/// có thông tin người bệnh.
/// </summary>
public sealed class EmrCatalogRepository(IOptions<PatientInfoOptions> options)
{
    /// <summary>Đọc tối đa <paramref name="limit"/> loại tài liệu (dòng thiếu ID hoặc mã thì bỏ).</summary>
    public Task<IReadOnlyList<EmrDocumentTypeDto>> ListDocumentTypesAsync(int limit, CancellationToken cancellationToken) =>
        ReadAsync(options.Value.EmrDocumentTypeQuery!, limit, MapDocumentType, cancellationToken);

    /// <summary>Đọc tối đa <paramref name="limit"/> nút cây (dòng thiếu ID thì bỏ).</summary>
    public Task<IReadOnlyList<EmrFolderDto>> ListFoldersAsync(int limit, CancellationToken cancellationToken) =>
        ReadAsync(options.Value.EmrFolderQuery!, limit, MapFolder, cancellationToken);

    /// <summary>Đổi một dòng thành loại tài liệu: thiếu ID hoặc mã thì bỏ dòng; thiếu tên thì lấy mã làm tên.</summary>
    public static EmrDocumentTypeDto? MapDocumentType(IReadOnlyDictionary<string, object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Text(row, "Id") is { } id && Text(row, "Code") is { } code
            ? new EmrDocumentTypeDto(id, code, Text(row, "Name") ?? code)
            : null;
    }

    /// <summary>Đổi một dòng thành nút cây: thiếu ID thì bỏ dòng; thiếu tên thì lấy ID làm tên; nút cha trùng chính nó thì bỏ.</summary>
    public static EmrFolderDto? MapFolder(IReadOnlyDictionary<string, object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Text(row, "Id") is not { } id)
        {
            return null;
        }

        var parent = Text(row, "ParentId");
        return new EmrFolderDto(
            id,
            Text(row, "Name") ?? id,
            Text(row, "GroupName"),
            parent is null || parent == id || parent == "0" ? null : parent,
            Number(row, "Level"),
            Number(row, "SortOrder"));
    }

    private async Task<IReadOnlyList<T>> ReadAsync<T>(
        string query, int limit, Func<IReadOnlyDictionary<string, object?>, T?> map, CancellationToken cancellationToken)
        where T : class
    {
        var settings = options.Value;
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = query.Trim().TrimEnd(';');
        command.CommandTimeout = Math.Max(1, settings.QueryTimeoutSeconds);

        var result = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (result.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = Enumerable.Range(0, reader.FieldCount)
                .ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i), StringComparer.OrdinalIgnoreCase);
            if (map(row) is { } item)
            {
                result.Add(item);
            }
        }

        return result;
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is not null
            && Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } text
            ? text
            : null;

    private static int? Number(IReadOnlyDictionary<string, object?> row, string column) =>
        Text(row, column) is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
}
