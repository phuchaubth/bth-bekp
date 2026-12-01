using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Consent.Application.Abstractions;
using Consent.Domain.Equipment;

namespace Consent.Application.Equipment;

/// <summary>Trường của một tài sản trên file Excel (quyết định 72).</summary>
public enum AssetSheetField
{
    Code,
    Name,
    Type,
    Manufacturer,
    Model,
    SerialNumber,
    Department,
    Location,
    AssignedTo,
    Status,
    PurchaseDate,
    InServiceDate,
    Cost,
    Supplier,
    WarrantyUntil,
    ContractNumber,
    Notes,
    Hostname,
    IpAddress,
    MacAddress,
    Cpu,
    Ram,
    Storage,
    OperatingSystem,
    License,
    Software,
    Detail,
}

/// <summary>Cột của file Excel tài sản: tiêu đề, kiểu ô, độ rộng, bắt buộc, hướng dẫn ghi trên trang "Hướng dẫn" của file mẫu.</summary>
public sealed record AssetSheetColumn(AssetSheetField Field, string Header, TabularCellKind Kind, double Width, bool Required, bool Multiline, string? Guide);

/// <summary>
/// Bố cục file Excel tài sản dùng chung cho xuất danh sách, file mẫu và nhập (quyết định 72): cùng tên cột, cùng thứ tự, nên file
/// xuất ra cũng dùng làm mẫu được. Khi nhập, cột nhận theo tên (không theo vị trí): thêm, bỏ, đổi thứ tự cột đều được.
/// </summary>
public static partial class AssetSheet
{
    public const string SheetName = "Thiết bị";

    public const string GuideSheetName = "Hướng dẫn";

    private const string DateGuide = "Ngày dạng dd/mm/yyyy (ví dụ 15/03/2024) hoặc ô ngày của Excel.";

    public static IReadOnlyList<AssetSheetColumn> Columns { get; } =
    [
        new(AssetSheetField.Code, "Mã tài sản", TabularCellKind.Text, 20, false, false,
            "Để trống: phần mềm tự sinh theo mẫu mã ở tham số. Có ghi thì dùng mã đó (chữ không dấu, số, - _ . /); mã đã có hoặc lặp trong file là lỗi."),
        new(AssetSheetField.Name, "Tên tài sản (*)", TabularCellKind.Text, 36, true, false, "Bắt buộc, tối đa 250 ký tự."),
        new(AssetSheetField.Type, "Loại thiết bị (*)", TabularCellKind.Text, 20, true, false,
            "Bắt buộc: mã loại (ví dụ PC) hoặc tên loại, xem danh sách loại bên dưới."),
        new(AssetSheetField.Manufacturer, "Hãng sản xuất", TabularCellKind.Text, 16, false, false, null),
        new(AssetSheetField.Model, "Model", TabularCellKind.Text, 18, false, false, null),
        new(AssetSheetField.SerialNumber, "Số serial", TabularCellKind.Text, 18, false, false,
            "Không trùng tài sản đã có, không lặp trong file (tránh nhập một máy hai lần). Ghi dạng chữ để Excel không làm tròn số dài."),
        new(AssetSheetField.Department, "Khoa sử dụng", TabularCellKind.Text, 24, false, false,
            "Mã khoa hoặc tên khoa (xem danh sách khoa bên dưới). Để trống là kho thiết bị (chưa giao khoa nào)."),
        new(AssetSheetField.Location, "Vị trí đặt", TabularCellKind.Text, 22, false, false, null),
        new(AssetSheetField.AssignedTo, "Người sử dụng", TabularCellKind.Text, 20, false, false, null),
        new(AssetSheetField.Status, "Trạng thái", TabularCellKind.Text, 14, false, false,
            "Trong kho, Đang sử dụng hoặc Hỏng. Để trống: có khoa là Đang sử dụng, không có khoa là Trong kho."),
        new(AssetSheetField.PurchaseDate, "Ngày mua", TabularCellKind.Date, 12, false, false, DateGuide),
        new(AssetSheetField.InServiceDate, "Ngày đưa vào sử dụng", TabularCellKind.Date, 12, false, false, DateGuide + " Không trước ngày mua."),
        new(AssetSheetField.Cost, "Nguyên giá (đồng)", TabularCellKind.Number, 14, false, false,
            "Số tiền bằng đồng (ví dụ 15000000 hoặc 15.000.000). Để trống là 0."),
        new(AssetSheetField.Supplier, "Nhà cung cấp", TabularCellKind.Text, 20, false, false, null),
        new(AssetSheetField.WarrantyUntil, "Bảo hành đến", TabularCellKind.Date, 12, false, false, DateGuide),
        new(AssetSheetField.ContractNumber, "Số hợp đồng", TabularCellKind.Text, 14, false, false, null),
        new(AssetSheetField.Notes, "Ghi chú", TabularCellKind.Text, 24, false, true, null),
        new(AssetSheetField.Hostname, "Tên máy", TabularCellKind.Text, 16, false, false, null),
        new(AssetSheetField.IpAddress, "Địa chỉ IP", TabularCellKind.Text, 14, false, false, "Ví dụ 10.20.1.11."),
        new(AssetSheetField.MacAddress, "Địa chỉ MAC", TabularCellKind.Text, 18, false, false, "Ví dụ AA:BB:CC:DD:EE:FF hoặc AA-BB-CC-DD-EE-FF."),
        new(AssetSheetField.Cpu, "CPU", TabularCellKind.Text, 24, false, false, null),
        new(AssetSheetField.Ram, "RAM", TabularCellKind.Text, 10, false, false, null),
        new(AssetSheetField.Storage, "Ổ cứng", TabularCellKind.Text, 16, false, false, null),
        new(AssetSheetField.OperatingSystem, "Hệ điều hành", TabularCellKind.Text, 20, false, false, null),
        new(AssetSheetField.License, "Bản quyền HĐH/Office", TabularCellKind.Text, 18, false, false, null),
        new(AssetSheetField.Software, "Phần mềm cài đặt", TabularCellKind.Text, 24, false, true, null),
        new(AssetSheetField.Detail, "Chi tiết cấu hình", TabularCellKind.Text, 40, false, true,
            "Nhiều dòng được (Alt+Enter trong ô), tối đa 4.000 ký tự; dán kết quả của công cụ lấy cấu hình máy vào đây."),
    ];

    /// <summary>Tên cột khác (viết tắt, file tự làm) cũng nhận khi nhập; so khớp sau khi chuẩn hóa như <see cref="Normalize"/>.</summary>
    private static readonly Dictionary<string, AssetSheetField> Aliases = BuildAliases();

    /// <summary>Trường của một tiêu đề cột (không phân biệt hoa thường, bỏ dấu *, phần trong ngoặc, khoảng trắng thừa); không nhận ra thì null.</summary>
    public static AssetSheetField? Match(string? header)
    {
        var key = Normalize(header);
        return key.Length > 0 && Aliases.TryGetValue(key, out var field) ? field : null;
    }

    /// <summary>Chuẩn hóa tiêu đề để so khớp: dạng Unicode dựng sẵn, chữ thường, bỏ "(...)" và "*", gộp khoảng trắng.</summary>
    internal static string Normalize(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return string.Empty;
        }

        var text = header.Normalize(NormalizationForm.FormC).ToLowerInvariant();
        text = Parentheses().Replace(text, " ").Replace("*", " ", StringComparison.Ordinal);
        return Spaces().Replace(text, " ").Trim();
    }

    /// <summary>Chữ trên ô theo cách nhập: chuỗi giữ nguyên, số thành chữ số không có phần mũ (serial, số hợp đồng gõ dạng số).</summary>
    internal static string? Text(object? value, bool multiline)
    {
        var text = value switch
        {
            null => null,
            string s => s,
            double d => FormatNumber(d),
            bool b => b ? "Có" : "Không",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = text.Normalize(NormalizationForm.FormC);
        if (multiline)
        {
            return text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        }

        // Ô một dòng: Alt+Enter, tab trong ô đổi thành khoảng trắng (máy chủ không nhận ký tự điều khiển ở ô một dòng).
        return Spaces().Replace(new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]), " ").Trim();
    }

    private static string FormatNumber(double value) =>
        Math.Abs(value) < 1e15 && Math.Floor(value) == value
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.##########", CultureInfo.InvariantCulture);

    /// <summary>Ngày từ ô Excel (số ngày từ 30/12/1899) hoặc chữ dd/mm/yyyy, d/m/yyyy, yyyy-mm-dd; ô trống là null.</summary>
    internal static (DateOnly? Value, string? Error) Date(object? value)
    {
        switch (value)
        {
            case null:
                return (null, null);
            case double serial when serial is >= 1 and < 2958466:
                return (DateOnly.FromDateTime(DateTime.FromOADate(Math.Floor(serial))), null);
            case string text when string.IsNullOrWhiteSpace(text):
                return (null, null);
            case string text:
                var trimmed = text.Trim();
                string[] formats = ["d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "dd-MM-yyyy", "d.M.yyyy", "yyyy-MM-dd", "yyyy/MM/dd"];
                if (DateOnly.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return (date, null);
                }

                // Ô kiểu ngày ISO (t="d") của file do công cụ khác tạo, ví dụ 2024-03-15T00:00:00.
                return DateTime.TryParseExact(
                    trimmed, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var stamp)
                    ? (DateOnly.FromDateTime(stamp), null)
                    : (null, $"Không đọc được ngày \"{trimmed}\" (ghi dạng dd/mm/yyyy).");
            default:
                return (null, "Không đọc được ngày (ghi dạng dd/mm/yyyy).");
        }
    }

    /// <summary>Số tiền (đồng): số của Excel hoặc chữ có dấu chấm, phẩy, khoảng trắng phân cách nghìn, chữ "đ", "VNĐ"; trống là 0.</summary>
    internal static (decimal Value, string? Error) Money(object? value)
    {
        switch (value)
        {
            case null:
                return (0, null);
            case double number when number is >= 0 and <= (double)Asset.MaxCost:
                return (Math.Round((decimal)number, 0, MidpointRounding.AwayFromZero), null);
            case double:
                return (0, "Nguyên giá phải từ 0 đến 100.000.000.000 đồng.");
            case string text when string.IsNullOrWhiteSpace(text):
                return (0, null);
            case string text:
                var digits = MoneyNoise().Replace(text.Normalize(NormalizationForm.FormC).ToLowerInvariant(), string.Empty);
                return digits.Length is > 0 and <= 15 && digits.All(char.IsAsciiDigit)
                    && decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount <= Asset.MaxCost
                    ? (amount, null)
                    : (0, $"Không đọc được nguyên giá \"{text.Trim()}\" (ghi số đồng, ví dụ 15000000).");
            default:
                return (0, "Không đọc được nguyên giá.");
        }
    }

    /// <summary>Trạng thái chọn tay (Trong kho, Đang sử dụng, Hỏng); trống là null (phần mềm chọn theo khoa).</summary>
    internal static (AssetStatus? Value, string? Error) Status(object? value)
    {
        var text = Text(value, multiline: false);
        if (text is null)
        {
            return (null, null);
        }

        var key = Normalize(text);
        foreach (var status in Asset.ManualStatuses)
        {
            if (key == Normalize(Asset.StatusLabel(status)) || string.Equals(key, status.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return (status, null);
            }
        }

        return (null, $"Trạng thái \"{text}\" không đúng; ghi Trong kho, Đang sử dụng hoặc Hỏng.");
    }

    private static Dictionary<string, AssetSheetField> BuildAliases()
    {
        var aliases = new Dictionary<string, AssetSheetField>(StringComparer.Ordinal);
        foreach (var column in Columns)
        {
            aliases[Normalize(column.Header)] = column.Field;
        }

        (string Name, AssetSheetField Field)[] extra =
        [
            ("mã", AssetSheetField.Code), ("mã thiết bị", AssetSheetField.Code),
            ("tên", AssetSheetField.Name), ("tên thiết bị", AssetSheetField.Name),
            ("loại", AssetSheetField.Type), ("mã loại", AssetSheetField.Type),
            ("hãng", AssetSheetField.Manufacturer),
            ("serial", AssetSheetField.SerialNumber), ("số sê-ri", AssetSheetField.SerialNumber),
            ("khoa", AssetSheetField.Department), ("mã khoa", AssetSheetField.Department), ("khoa, phòng", AssetSheetField.Department),
            ("vị trí", AssetSheetField.Location),
            ("nguyên giá", AssetSheetField.Cost),
            ("ip", AssetSheetField.IpAddress), ("mac", AssetSheetField.MacAddress),
            ("bản quyền", AssetSheetField.License), ("phần mềm", AssetSheetField.Software),
            ("chi tiết", AssetSheetField.Detail),
        ];
        foreach (var (name, field) in extra)
        {
            aliases[Normalize(name)] = field;
        }

        return aliases;
    }

    [GeneratedRegex(@"\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Parentheses();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\s.,]|vnđ|vnd|đồng|đ", RegexOptions.CultureInvariant)]
    private static partial Regex MoneyNoise();
}
