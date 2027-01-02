using Consent.Domain.Common;

namespace Consent.Domain.Exports;

/// <summary>
/// Phiếu đã được xuất PDF ra thư mục (quyết định 114), mỗi phiếu một bản ghi: lần xuất đầu tiên, lần gần nhất (lúc nào, ai, ghi vào
/// đâu) và số lần xuất. Chỉ ghi khi trình duyệt đã ghi file vào thư mục người dùng chọn hoặc thấy đúng file đó đã có sẵn ở đó; tải
/// một file lẻ không tính là đã xuất.
/// </summary>
public sealed class ConsentFormPdfExport : Entity
{
    /// <summary>Độ dài tối đa của đường dẫn (tên thư mục đã chọn, thư mục con theo mẫu và tên file).</summary>
    public const int PathMaxLength = 1000;

    private ConsentFormPdfExport(Guid id, Guid formId, DateTimeOffset firstExportedAtUtc, Guid lastExportedByUserId, string lastPath)
        : base(id)
    {
        FormId = formId;
        FirstExportedAtUtc = firstExportedAtUtc;
        LastExportedAtUtc = firstExportedAtUtc;
        LastExportedByUserId = lastExportedByUserId;
        LastPath = lastPath;
        ExportCount = 1;
    }

    public Guid FormId { get; private set; }

    public DateTimeOffset FirstExportedAtUtc { get; private set; }

    public DateTimeOffset LastExportedAtUtc { get; private set; }

    public Guid LastExportedByUserId { get; private set; }

    /// <summary>
    /// Nơi ghi file lần gần nhất, tính từ thư mục người dùng chọn, ví dụ <c>PDF phiếu\CK-01\TN0001-YT000123.pdf</c>. Trình duyệt
    /// không cho biết đường dẫn đầy đủ trên máy người dùng, chỉ biết tên thư mục đã chọn.
    /// </summary>
    public string LastPath { get; private set; }

    public int ExportCount { get; private set; }

    /// <summary>
    /// Kiểm tra đường dẫn: bỏ khoảng trắng hai đầu, không rỗng, không có ký tự điều khiển, dài tối đa <see cref="PathMaxLength"/>
    /// ký tự. Hợp lệ: trả <c>null</c> và <paramref name="normalized"/> là đường dẫn đã chuẩn hóa; không hợp lệ: trả thông báo lỗi.
    /// </summary>
    public static string? ValidatePath(string? path, out string normalized)
    {
        normalized = path?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return "Thiếu nơi đã ghi file.";
        }

        if (normalized.Length > PathMaxLength)
        {
            return $"Nơi ghi file dài tối đa {PathMaxLength} ký tự.";
        }

        return normalized.Any(char.IsControl) ? "Nơi ghi file không được có ký tự điều khiển." : null;
    }

    /// <summary>Lần xuất đầu tiên của phiếu.</summary>
    public static ConsentFormPdfExport Record(Guid formId, Guid userId, string path, DateTimeOffset nowUtc)
    {
        if (formId == Guid.Empty)
        {
            throw new DomainException("Thiếu phiếu.");
        }

        return new ConsentFormPdfExport(Guid.CreateVersion7(), formId, nowUtc, UserOf(userId), PathOf(path));
    }

    /// <summary>Xuất lại phiếu đã xuất: cập nhật lần gần nhất, tăng số lần xuất; lần đầu tiên giữ nguyên.</summary>
    public void RecordAgain(Guid userId, string path, DateTimeOffset nowUtc)
    {
        LastExportedByUserId = UserOf(userId);
        LastPath = PathOf(path);
        LastExportedAtUtc = nowUtc;
        ExportCount++;
    }

    private static Guid UserOf(Guid userId) => userId == Guid.Empty ? throw new DomainException("Thiếu người xuất.") : userId;

    private static string PathOf(string path) =>
        ValidatePath(path, out var normalized) is { } error ? throw new DomainException(error) : normalized;
}
