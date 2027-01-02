namespace Consent.Domain.Settings;

/// <param name="Code">Mã dịp, cũng là mã bộ màu và hình vẽ của giao diện.</param>
/// <param name="DaysBefore">Số ngày đổi giao diện trước ngày chính (mặc định, quản trị sửa được).</param>
public sealed record FestiveOccasion(string Code, string Name, int DaysBefore, int DaysAfter);

/// <summary>
/// Các dịp lễ, kỷ niệm trong năm và ngày chính của từng dịp (quyết định 159). Tết Nguyên đán và Trung thu theo âm lịch Việt Nam (múi giờ
/// UTC+7; lịch Trung Quốc của .NET lệch một ngày ở một số năm, ví dụ 2030) nên dùng bảng tính sẵn đến năm 2050.
/// </summary>
public static class FestiveCalendar
{
    public const string Founding = "thanh-lap";
    public const string LunarNewYear = "tet";
    public const string MidAutumn = "trung-thu";

    public static IReadOnlyList<FestiveOccasion> Occasions { get; } =
    [
        new(Founding, "Kỷ niệm thành lập bệnh viện", 3, 1),
        new("tet-duong", "Tết Dương lịch", 1, 1),
        new(LunarNewYear, "Tết Nguyên đán", 7, 5),
        new("thay-thuoc", "Ngày Thầy thuốc Việt Nam", 3, 0),
        new("phu-nu-83", "Quốc tế Phụ nữ", 1, 0),
        new("thong-nhat", "Lễ 30/4 và 1/5", 1, 1),
        new("dieu-duong", "Quốc tế Điều dưỡng", 1, 0),
        new("quoc-khanh", "Quốc khánh", 2, 0),
        new(MidAutumn, "Tết Trung thu", 2, 0),
        new("phu-nu-vn", "Phụ nữ Việt Nam", 1, 0),
        new("van-hoa", "Ngày Văn hóa Việt Nam", 2, 0),
        new("giang-sinh", "Giáng sinh", 5, 1),
    ];

    private static readonly Dictionary<string, (int Month, int Day)> FixedDates = new(StringComparer.Ordinal)
    {
        ["tet-duong"] = (1, 1),
        ["thay-thuoc"] = (2, 27),
        ["phu-nu-83"] = (3, 8),
        ["thong-nhat"] = (4, 30),
        ["dieu-duong"] = (5, 12),
        ["quoc-khanh"] = (9, 2),
        ["phu-nu-vn"] = (10, 20),
        ["van-hoa"] = (11, 24),
        ["giang-sinh"] = (12, 25),
    };

    /// <summary>Mùng 1 Tết và rằm tháng Tám theo dương lịch.</summary>
    private static readonly Dictionary<int, (DateOnly NewYear, DateOnly MidAutumn)> LunarDates = new()
    {
        [2026] = (new(2026, 2, 17), new(2026, 9, 25)),
        [2027] = (new(2027, 2, 6), new(2027, 9, 15)),
        [2028] = (new(2028, 1, 26), new(2028, 10, 3)),
        [2029] = (new(2029, 2, 13), new(2029, 9, 22)),
        [2030] = (new(2030, 2, 2), new(2030, 9, 12)),
        [2031] = (new(2031, 1, 23), new(2031, 10, 1)),
        [2032] = (new(2032, 2, 11), new(2032, 9, 19)),
        [2033] = (new(2033, 1, 31), new(2033, 9, 8)),
        [2034] = (new(2034, 2, 19), new(2034, 9, 26)),
        [2035] = (new(2035, 2, 8), new(2035, 9, 16)),
        [2036] = (new(2036, 1, 28), new(2036, 10, 4)),
        [2037] = (new(2037, 2, 15), new(2037, 9, 24)),
        [2038] = (new(2038, 2, 4), new(2038, 9, 13)),
        [2039] = (new(2039, 1, 24), new(2039, 10, 2)),
        [2040] = (new(2040, 2, 12), new(2040, 9, 20)),
        [2041] = (new(2041, 2, 1), new(2041, 9, 9)),
        [2042] = (new(2042, 1, 22), new(2042, 9, 28)),
        [2043] = (new(2043, 2, 10), new(2043, 9, 17)),
        [2044] = (new(2044, 1, 30), new(2044, 10, 5)),
        [2045] = (new(2045, 2, 17), new(2045, 9, 25)),
        [2046] = (new(2046, 2, 6), new(2046, 9, 15)),
        [2047] = (new(2047, 1, 26), new(2047, 10, 4)),
        [2048] = (new(2048, 2, 14), new(2048, 9, 22)),
        [2049] = (new(2049, 2, 2), new(2049, 9, 11)),
        [2050] = (new(2050, 1, 23), new(2050, 9, 30)),
    };

    /// <summary>Ngày chính của dịp trong năm; <c>null</c> khi chưa có ngày thành lập, trước năm thành lập hoặc ngoài bảng âm lịch.</summary>
    public static DateOnly? DateIn(string code, int year, DateOnly? founded)
    {
        if (code == Founding)
        {
            // Thành lập ngày 29/2: năm thường kỷ niệm ngày 28/2.
            return founded is { } date && year >= date.Year
                ? new DateOnly(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)))
                : null;
        }

        if (code is LunarNewYear or MidAutumn)
        {
            return LunarDates.TryGetValue(year, out var lunar) ? (code == LunarNewYear ? lunar.NewYear : lunar.MidAutumn) : null;
        }

        return FixedDates.TryGetValue(code, out var day) ? new DateOnly(year, day.Month, day.Day) : null;
    }
}
