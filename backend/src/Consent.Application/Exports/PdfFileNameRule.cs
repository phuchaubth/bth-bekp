using System.Globalization;
using System.Text;
using Consent.Application.ConsentForms;

namespace Consent.Application.Exports;

/// <summary>Giá trị của một phiếu dùng để đặt tên file PDF khi xuất.</summary>
public sealed record PdfFileNameValues(
    string? EncounterNo,
    string? PatientCode,
    string FormNo,
    string TemplateCode,
    string DepartmentCode,
    DateTimeOffset CompletedAtUtc);

/// <summary>Tên file đặt được (đã có đuôi <c>.pdf</c>) hoặc lý do không đặt được (phiếu thiếu giá trị của một trường).</summary>
public sealed record PdfFileName(string? FileName, string? Problem);

/// <summary>Một trường dùng được trong quy tắc đặt tên, kèm giá trị mẫu để xem trước.</summary>
public sealed record PdfFileNamePlaceholderDto(string Token, string Description, string Example);

/// <summary>
/// Quy tắc đặt tên file khi xuất PDF phiếu đã ký ra thư mục (quyết định 113): chữ cố định xen các trường trong ngoặc nhọn, ví dụ
/// <c>{SoTiepNhan}-{MaNguoiBenh}</c> cho <c>TN0001-YT000123.pdf</c>; đuôi <c>.pdf</c> tự thêm. Chữ cố định không được có ký tự
/// Windows cấm trong tên file (<c>\ / : * ? " &lt; &gt; |</c>); giá trị của trường có ký tự đó thì đổi thành <c>_</c>. Phiếu thiếu
/// giá trị của một trường có trong quy tắc (ví dụ chưa gắn lượt tiếp nhận) thì không xuất được và có lý do.
/// </summary>
public static class PdfFileNameRule
{
    /// <summary>Mặc định: số tiếp nhận - mã y tế, như cách đặt tên tệp quen dùng khi đưa PDF vào hồ sơ bệnh án của HIS.</summary>
    public const string Default = "{SoTiepNhan}-{MaNguoiBenh}";

    /// <summary>Độ dài tối đa của quy tắc.</summary>
    public const int MaxLength = 150;

    /// <summary>Tên file (chưa kể <c>.pdf</c>) dài hơn thì cắt bớt, để đường dẫn đầy đủ trên Windows không quá dài.</summary>
    public const int MaxNameLength = 180;

    private const string ForbiddenCharacters = "\\/:*?\"<>|";

    private const string PatientCodeToken = "MaNguoiBenh";

    private static readonly Field[] Fields =
    [
        new("SoTiepNhan", "Số tiếp nhận (lượt tiếp nhận HIS gắn với phiếu)", "TN0001", "Phiếu chưa gắn lượt tiếp nhận.", v => v.EncounterNo),
        new(PatientCodeToken, "Mã y tế của người bệnh", "YT000123", "Hồ sơ người bệnh chưa có mã y tế.", v => v.PatientCode),
        new("SoPhieu", "Số phiếu", "PDT-2026-000123", "Phiếu chưa có số phiếu.", v => v.FormNo),
        new("MaMau", "Mã mẫu phiếu", "QT-KNGT-BM02", "Mẫu phiếu chưa có mã.", v => v.TemplateCode),
        new("MaKhoa", "Mã khoa", "KKB", "Khoa chưa có mã.", v => v.DepartmentCode),
        new(
            "NgayHoanTat",
            "Ngày hoàn tất phiếu (năm tháng ngày, giờ Việt Nam)",
            "20261212",
            "Phiếu chưa có thời điểm hoàn tất.",
            v => Local(v).ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
        new(
            "GioHoanTat",
            "Giờ hoàn tất phiếu (giờ phút giây, giờ Việt Nam)",
            "093015",
            "Phiếu chưa có thời điểm hoàn tất.",
            v => Local(v).ToString("HHmmss", CultureInfo.InvariantCulture)),
    ];

    private static readonly HashSet<string> ReservedNames = new(
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Các trường dùng được, theo thứ tự hiện trên màn hình.</summary>
    public static IReadOnlyList<PdfFileNamePlaceholderDto> Placeholders { get; } =
        Fields.Select(f => new PdfFileNamePlaceholderDto("{" + f.Token + "}", f.Description, f.Example)).ToList();

    /// <summary>
    /// Kiểm tra quy tắc. Hợp lệ: trả <c>null</c> và <paramref name="normalized"/> là quy tắc đã chuẩn hóa (bỏ khoảng trắng hai đầu,
    /// tên trường viết đúng hoa thường); không hợp lệ: trả thông báo lỗi.
    /// </summary>
    public static string? Validate(string? rule, out string normalized)
    {
        normalized = string.Empty;
        if (Parse(rule, out var segments) is { } error)
        {
            return error;
        }

        normalized = string.Concat(segments.Select(s => s.Field is { } field ? "{" + field.Token + "}" : s.Literal));
        return null;
    }

    /// <summary>Đặt tên file cho một phiếu theo quy tắc (quy tắc không hợp lệ thì dùng quy tắc mặc định).</summary>
    public static PdfFileName Render(string rule, PdfFileNameValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var name = new StringBuilder();
        foreach (var segment in SegmentsOrDefault(rule))
        {
            if (segment.Field is not { } field)
            {
                name.Append(segment.Literal);
                continue;
            }

            var value = field.Value(values)?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                return new PdfFileName(null, field.Missing);
            }

            name.Append(Clean(value));
        }

        return Finish(name.ToString()) is { Length: > 0 } fileName
            ? new PdfFileName(fileName + ".pdf", null)
            : new PdfFileName(null, "Tên file rỗng sau khi bỏ ký tự không hợp lệ: hãy sửa quy tắc đặt tên.");
    }

    /// <summary>
    /// Tên thư mục con chứa PDF của một mẫu phiếu khi xuất (quyết định 114): mã mẫu, ký tự Windows cấm trong tên đổi thành <c>_</c>,
    /// hoàn thiện như tên file (bỏ dấu chấm, khoảng trắng ở cuối; thêm <c>_</c> trước tên thiết bị dành riêng). Mã rỗng sau khi làm
    /// sạch thì dùng <c>_</c>.
    /// </summary>
    public static string FolderName(string? templateCode) =>
        Finish(Clean(templateCode?.Trim() ?? string.Empty)) is { Length: > 0 } folder ? folder : "_";

    /// <summary>
    /// Quy tắc (không hợp lệ thì quy tắc mặc định) có dùng mã y tế của người bệnh không: có thì phiếu của hồ sơ chưa có mã không xuất
    /// được cho tới khi điền mã (quyết định 127).
    /// </summary>
    public static bool UsesPatientCode(string rule) => SegmentsOrDefault(rule).Exists(s => s.Field?.Token == PatientCodeToken);

    /// <summary>Tên file mẫu của quy tắc (dùng giá trị mẫu của từng trường) để người cấu hình xem trước.</summary>
    public static string Example(string rule) =>
        Finish(string.Concat(SegmentsOrDefault(rule).Select(s => s.Field is { } field ? field.Example : s.Literal))) + ".pdf";

    private static List<Segment> SegmentsOrDefault(string rule)
    {
        if (Parse(rule, out var segments) is null)
        {
            return segments;
        }

        _ = Parse(Default, out segments);
        return segments;
    }

    private static string? Parse(string? rule, out List<Segment> segments)
    {
        segments = [];
        var text = rule?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return "Nhập quy tắc đặt tên, ví dụ " + Default + ".";
        }

        if (text.Length > MaxLength)
        {
            return $"Quy tắc đặt tên dài tối đa {MaxLength} ký tự.";
        }

        var literal = new StringBuilder();
        var index = 0;
        while (index < text.Length)
        {
            var character = text[index];
            if (character == '{')
            {
                var close = text.IndexOf('}', index + 1);
                if (close < 0)
                {
                    return "Thiếu dấu } đóng tên trường (trường viết trong cặp ngoặc nhọn, ví dụ {SoPhieu}).";
                }

                var token = text[(index + 1)..close];
                var field = Array.Find(Fields, f => string.Equals(f.Token, token, StringComparison.OrdinalIgnoreCase));
                if (field is null)
                {
                    return $"Không có trường {{{token}}}. Các trường dùng được: {string.Join(", ", Fields.Select(f => "{" + f.Token + "}"))}.";
                }

                if (literal.Length > 0)
                {
                    segments.Add(new Segment(null, literal.ToString()));
                    literal.Clear();
                }

                segments.Add(new Segment(field, string.Empty));
                index = close + 1;
                continue;
            }

            if (character == '}')
            {
                return "Thừa dấu } (trường viết trong cặp ngoặc nhọn, ví dụ {SoPhieu}).";
            }

            if (char.IsControl(character) || ForbiddenCharacters.Contains(character, StringComparison.Ordinal))
            {
                return "Tên file không được có ký tự \\ / : * ? \" < > | hoặc ký tự điều khiển.";
            }

            literal.Append(character);
            index++;
        }

        if (literal.Length > 0)
        {
            segments.Add(new Segment(null, literal.ToString()));
        }

        if (!segments.Exists(s => s.Field is not null))
        {
            return "Quy tắc đặt tên phải có ít nhất một trường, ví dụ {SoPhieu}, để mỗi phiếu có tên riêng.";
        }

        return text.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? "Không ghi đuôi .pdf trong quy tắc: phần mềm tự thêm."
            : null;
    }

    /// <summary>Đổi ký tự Windows cấm trong tên file (và ký tự điều khiển) của giá trị thành <c>_</c>.</summary>
    private static string Clean(string value) =>
        string.Concat(value.Select(c => char.IsControl(c) || ForbiddenCharacters.Contains(c, StringComparison.Ordinal) ? '_' : c));

    /// <summary>
    /// Hoàn thiện tên file theo quy định của Windows: cắt bớt khi quá dài, bỏ dấu chấm và khoảng trắng ở cuối (Windows tự bỏ), thêm
    /// <c>_</c> trước tên thiết bị dành riêng (CON, NUL, COM1…).
    /// </summary>
    private static string Finish(string name)
    {
        name = name.Trim();
        if (name.Length > MaxNameLength)
        {
            name = name[..MaxNameLength];
        }

        name = name.TrimEnd('.', ' ');
        var stem = name.Split('.')[0].TrimEnd(' ');
        return name.Length > 0 && ReservedNames.Contains(stem) ? "_" + name : name;
    }

    private static DateTimeOffset Local(PdfFileNameValues values) => values.CompletedAtUtc.ToOffset(ConsentFormService.VietnamOffset);

    private sealed record Field(string Token, string Description, string Example, string Missing, Func<PdfFileNameValues, string?> Value);

    private sealed record Segment(Field? Field, string Literal);
}
