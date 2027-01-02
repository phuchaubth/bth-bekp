namespace Consent.Application.Abstractions;

/// <summary>
/// Một dòng đọc được từ trang tính: số dòng trên Excel (bắt đầu từ 1) và giá trị từng ô theo thứ tự cột (A là 0). Giá trị ô là
/// <c>string</c>, <c>double</c> (số, ngày của Excel là số ngày từ 30/12/1899), <c>bool</c> hoặc <c>null</c> (ô trống).
/// </summary>
public sealed record TabularSheetRow(int Number, IReadOnlyList<object?> Cells)
{
    /// <summary>Dòng không có ô nào có giá trị (ô chỉ có khoảng trắng coi là trống).</summary>
    public bool IsEmpty => Cells.All(c => c is null || (c is string text && string.IsNullOrWhiteSpace(text)));
}

/// <summary>Trang tính đã đọc: tên trang và các dòng có dữ liệu theo thứ tự (bỏ dòng trống).</summary>
public sealed record TabularSheet(string Name, IReadOnlyList<TabularSheetRow> Rows);

/// <summary>File tải lên không đọc được (không phải .xlsx, hỏng, quá lớn, quá nhiều dòng); thông báo dành cho người dùng.</summary>
public sealed class TabularFileException : Exception
{
    public TabularFileException()
        : base("Không đọc được file Excel.")
    {
    }

    public TabularFileException(string message)
        : base(message)
    {
    }

    public TabularFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Đọc bảng dữ liệu từ file người dùng tải lên (quyết định 72: nhập danh sách thiết bị từ Excel).</summary>
public interface ITabularFileReader
{
    /// <summary>
    /// Đọc trang tính tên <paramref name="sheetName"/> (không phân biệt hoa thường; không có thì trang đầu tiên) của file .xlsx.
    /// Đọc tối đa <paramref name="maxRows"/> dòng có dữ liệu; nhiều hơn thì báo lỗi. Lỗi định dạng ném
    /// <see cref="TabularFileException"/>.
    /// </summary>
    TabularSheet ReadXlsx(ReadOnlyMemory<byte> content, string? sheetName, int maxRows);
}
