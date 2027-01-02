using Consent.Domain.Equipment;

namespace Consent.Application.Equipment;

/// <summary>File tải xuống của phân hệ thiết bị (danh sách tài sản, file mẫu nhập).</summary>
public sealed record AssetFile(byte[] Content, string ContentType, string FileName);

/// <summary>
/// Nhập danh sách tài sản từ file Excel (quyết định 72): nội dung file .xlsx dạng Base64 (có hoặc không có tiền tố data:…;base64,).
/// <paramref name="Commit"/> sai là chỉ kiểm tra; đúng là kiểm tra rồi nhập tất cả (có lỗi thì không nhập dòng nào).
/// </summary>
public sealed record ImportAssetsRequest(string? FileName, string? ContentBase64, bool Commit);

/// <summary>Một lỗi của file nhập: số dòng trên Excel, tên cột (nếu lỗi thuộc một cột) và nội dung.</summary>
public sealed record AssetImportErrorDto(int Row, string? Column, string Message);

/// <summary>Một tài sản hợp lệ của file nhập: mã (null là sẽ tự sinh khi nhập), tên, loại, khoa (null là kho Phòng CNTT), trạng thái.</summary>
public sealed record AssetImportRowDto(int Row, string? Code, string Name, string TypeName, string? DepartmentName, AssetStatus Status);

/// <summary>
/// Kết quả kiểm tra hoặc nhập: <paramref name="Committed"/> đúng khi đã lưu mọi tài sản (khi đó <paramref name="Rows"/> có mã đã sinh);
/// <paramref name="RowCount"/> là số dòng có dữ liệu dưới dòng tiêu đề.
/// </summary>
public sealed record AssetImportResultDto(bool Committed, int RowCount, IReadOnlyList<AssetImportErrorDto> Errors, IReadOnlyList<AssetImportRowDto> Rows);
