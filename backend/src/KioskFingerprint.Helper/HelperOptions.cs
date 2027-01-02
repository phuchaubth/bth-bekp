using System.Globalization;
using KioskFingerprint.Helper.Readers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace KioskFingerprint.Helper;

/// <summary>Loại máy đọc (<c>Reader:Kind</c>).</summary>
internal enum ReaderKind
{
    SecuGen,

    /// <summary>Máy đọc giả lập: chỉ ở môi trường Development.</summary>
    Simulated,
}

/// <summary>
/// Cấu hình chương trình điểm chỉ, chỉ đọc từ appsettings.json cạnh file chương trình (script cài trên kiosk ghi), thêm
/// appsettings.Development.json trên máy phát triển. Không có mã ghép nối: chỉ địa chỉ trang kiosk (Origin) và Host
/// 127.0.0.1:18130 quyết định ai được gọi. Sai cấu hình thì chương trình ghi nhật ký rồi thoát với mã 2.
/// </summary>
internal sealed class HelperSettings
{
    public const int DefaultQualityMinimum = 50;

    public const int MaxFakeDetectionLevel = 9;

    private readonly List<string> _errors = [];

    /// <summary>Địa chỉ trang kiosk đã chuẩn hóa (<see cref="OriginNormalizer"/>), so khớp từng ký tự với header Origin.</summary>
    public string AllowedOrigin { get; private set; } = string.Empty;

    public ReaderKind ReaderKind { get; private set; } = ReaderKind.SecuGen;

    /// <summary>Đường dẫn đầy đủ tới sgfplib.dll của FDx SDK Pro (bản x64) đã cài trên kiosk.</summary>
    public string LibraryPath { get; private set; } = string.Empty;

    /// <summary>Chất lượng ảnh tối thiểu (1–100) để nhận dấu vân tay; chỉnh khi chạy thử với máy đọc thật.</summary>
    public int QualityMinimum { get; private set; } = DefaultQualityMinimum;

    /// <summary>Mức chống ngón giả của SDK (0 = tắt, 1–9); chọn khi chạy thử.</summary>
    public int FakeDetectionLevel { get; private set; }

    public SimulatedBehavior SimulatedBehavior { get; private set; } = SimulatedBehavior.Ok;

    public IReadOnlyList<string> Errors => _errors;

    /// <summary>Đọc và kiểm tra cấu hình; lỗi ghi vào <see cref="Errors"/> (tiếng Việt, cho CNTT đọc trong nhật ký).</summary>
    public void Load(IConfiguration configuration, bool development)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _errors.Clear();

        if (OriginNormalizer.TryNormalize(configuration["Helper:AllowedOrigin"], development, out var origin, out var originError))
        {
            AllowedOrigin = origin;
        }
        else
        {
            _errors.Add(originError);
        }

        var kind = configuration["Reader:Kind"]?.Trim();
        if (string.IsNullOrEmpty(kind) || string.Equals(kind, nameof(ReaderKind.SecuGen), StringComparison.OrdinalIgnoreCase))
        {
            ReaderKind = ReaderKind.SecuGen;
        }
        else if (string.Equals(kind, nameof(ReaderKind.Simulated), StringComparison.OrdinalIgnoreCase))
        {
            ReaderKind = ReaderKind.Simulated;
        }
        else
        {
            _errors.Add("Reader:Kind phải là SecuGen (máy đọc thật) hoặc Simulated (máy đọc giả lập, chỉ trên máy phát triển).");
        }

        if (ReaderKind == ReaderKind.Simulated)
        {
            if (!development)
            {
                _errors.Add("Máy đọc giả lập (Reader:Kind=Simulated) chỉ chạy ở môi trường Development; trên kiosk phải dùng Reader:Kind=SecuGen.");
            }

            var behavior = configuration["Simulated:Behavior"]?.Trim();
            if (!string.IsNullOrEmpty(behavior))
            {
                var parsed = Enum.GetValues<SimulatedBehavior>()
                    .Where(value => string.Equals(value.ToString(), behavior, StringComparison.OrdinalIgnoreCase))
                    .Select(value => (SimulatedBehavior?)value)
                    .FirstOrDefault();
                if (parsed is { } value)
                {
                    SimulatedBehavior = value;
                }
                else
                {
                    _errors.Add($"Simulated:Behavior phải là một trong: {string.Join(", ", Enum.GetNames<SimulatedBehavior>())}.");
                }
            }

            return;
        }

        var libraryPath = configuration["SecuGen:LibraryPath"]?.Trim() ?? string.Empty;
        if (SecuGenLibraryPath.IsValid(libraryPath))
        {
            LibraryPath = libraryPath;
        }
        else
        {
            _errors.Add(SecuGenLibraryPath.InvalidMessage);
        }

        if (ReadInt(configuration, "SecuGen:QualityMinimum", DefaultQualityMinimum) is { } quality and >= 1 and <= 100)
        {
            QualityMinimum = quality;
        }
        else
        {
            _errors.Add($"SecuGen:QualityMinimum phải là số nguyên 1–100 (mặc định {DefaultQualityMinimum}).");
        }

        if (ReadInt(configuration, "SecuGen:FakeDetectionLevel", 0) is { } level and >= 0 and <= MaxFakeDetectionLevel)
        {
            FakeDetectionLevel = level;
        }
        else
        {
            _errors.Add($"SecuGen:FakeDetectionLevel phải là số nguyên 0–{MaxFakeDetectionLevel} (0 = tắt chống ngón giả).");
        }
    }

    /// <summary>Số nguyên trong cấu hình; không có thì lấy mặc định, sai định dạng thì null.</summary>
    private static int? ReadInt(IConfiguration configuration, string key, int fallback)
    {
        var text = configuration[key]?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}

/// <summary>
/// Quy tắc cho <c>SecuGen:LibraryPath</c> (D5): đường dẫn đầy đủ trên ổ đĩa của kiosk, bắt đầu bằng ký tự ổ đĩa
/// (<c>C:\...</c>), không phải đường dẫn mạng (<c>\\máy\thư mục</c>) hay đường dẫn thiết bị (<c>\\?\</c>, <c>\\.\</c>), tên file
/// là sgfplib.dll (không phân biệt hoa thường). Chỉ xét chuỗi, không cần file có thật, kết quả như nhau trên mọi hệ điều hành.
/// </summary>
internal static class SecuGenLibraryPath
{
    public const string FileName = "sgfplib.dll";

    public const string InvalidMessage =
        @"SecuGen:LibraryPath phải là đường dẫn đầy đủ trên ổ đĩa của kiosk (dạng C:\...\sgfplib.dll; không dùng đường dẫn mạng \\... hay đường dẫn thiết bị \\?\, \\.\) tới sgfplib.dll (bản x64) trong thư mục FDx SDK Pro đã cài trên kiosk. Chạy lại script cài trên kiosk.";

    public static bool IsValid(string? path)
    {
        // Ký tự ổ đĩa, dấu hai chấm, dấu gạch: loại mọi đường dẫn bắt đầu bằng \ hoặc / (mạng, thiết bị, gốc ổ hiện tại) và
        // C:sgfplib.dll (tương đối theo thư mục hiện tại của ổ C).
        if (path is null || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/'))
        {
            return false;
        }

        for (var index = 2; index < path.Length; index++)
        {
            // Ký tự Windows không cho trong tên file; dấu hai chấm sau ổ đĩa là luồng dữ liệu phụ (file.dll:luồng).
            if (char.IsControl(path[index]) || path[index] is ':' or '<' or '>' or '"' or '|' or '?' or '*')
            {
                return false;
            }
        }

        var name = path.AsSpan(path.LastIndexOfAny(['\\', '/']) + 1);
        return name.Equals(FileName, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Kiểm tra cấu hình khi khởi động (ValidateOnStart): còn lỗi thì không mở cổng.</summary>
internal sealed class HelperSettingsValidator : IValidateOptions<HelperSettings>
{
    public ValidateOptionsResult Validate(string? name, HelperSettings options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(options.Errors);
    }
}
