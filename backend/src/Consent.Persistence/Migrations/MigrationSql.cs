namespace Consent.Persistence.Migrations;

/// <summary>
/// Lệnh SQL viết tay trong migration. Gói cài cập nhật CSDL bằng script SQL idempotent (<c>cap-nhat-csdl.sql</c>, thay efbundle.exe
/// từ gói 124): mỗi migration nằm trong khối <c>IF NOT EXISTS (…) BEGIN … END</c> và nhiều migration chung một lô lệnh, nên lệnh
/// phải đứng đầu lô (CREATE TRIGGER) hoặc dùng cột vừa thêm trong cùng lô (cập nhật dữ liệu sau ALTER TABLE ADD) phải bọc trong
/// <c>EXEC</c> để SQL Server chỉ biên dịch khi chạy. Kết quả như chạy trực tiếp.
/// </summary>
internal static class MigrationSql
{
    public static string Exec(string sql) => $"EXEC(N'{sql.Replace("'", "''", StringComparison.Ordinal)}');";
}
