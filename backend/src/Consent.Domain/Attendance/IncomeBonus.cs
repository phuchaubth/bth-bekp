using System.Globalization;
using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>Trang của bảng tổng hợp thu nhập tăng thêm theo mẫu bảng chấm công bệnh viện: TH1, TH2.</summary>
public enum BonusPage
{
    Th1 = 1,

    Th2 = 2,
}

/// <summary>Trạng thái bảng thu nhập tăng thêm của một tháng.</summary>
public enum BonusSheetStatus
{
    /// <summary>Phòng TCCB đang lập, sửa.</summary>
    Draft,

    /// <summary>Đã chốt: không sửa, không lập lại được; mở chốt phải ghi lý do.</summary>
    Locked,
}

/// <summary>
/// Quy tắc dùng chung của thu nhập tăng thêm (TNTT, quyết định 81e): mức hưởng từ 0 đến 1 (1; 0,7; 0,5), số ngày không tính TNTT theo
/// nửa ngày.
/// </summary>
public static class IncomeBonus
{
    public const decimal DefaultRate = 1m;

    public const decimal MaxRate = 1m;

    public const int NoteMaxLength = 500;

    public const int ReasonMaxLength = 500;

    public static string RateRule(string label) => $"{label} từ 0 đến 1, tối đa 2 chữ số thập phân (ví dụ 1; 0,7; 0,5).";

    public static void EnsureRate(decimal rate, string label)
    {
        if (rate < 0 || rate > MaxRate || decimal.Round(rate, 2) != rate)
        {
            throw new DomainException(RateRule(label));
        }
    }

    /// <summary>Số kiểu Việt Nam, bỏ số 0 thừa: 1; 0,7; 1,5.</summary>
    public static string Number(decimal value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Văn bản tùy chọn: bỏ khoảng trắng hai đầu, trống là null, quá dài thì báo lỗi.</summary>
    internal static string? Optional(string? value, int maxLength, string label)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > maxLength ? throw new DomainException($"{label} tối đa {maxLength} ký tự.") : trimmed;
    }
}

/// <summary>Ô của một người trên một bảng chấm công đã duyệt của kỳ: ô nửa ngày theo thứ tự ngày (Sáng rồi Chiều), như lúc duyệt.</summary>
public sealed record BonusTimesheetCells(Guid DepartmentId, IReadOnlyList<string?> Cells);

/// <summary>Phần hồ sơ nhân viên dùng khi tính: mức hưởng mặc định, ngày vào làm, ngày nghỉ việc.</summary>
public sealed record BonusProfile(decimal Rate, DateOnly? HireDate, DateOnly? TerminationDate)
{
    /// <summary>Người chưa có hồ sơ: mức hưởng 1, không có ngày vào làm, ngày nghỉ việc.</summary>
    public static BonusProfile Default { get; } = new(IncomeBonus.DefaultRate, null, null);
}

/// <summary>
/// Kết quả tính tự động của một người trong kỳ: mức hưởng, số ngày không tính TNTT, ghi chú; nghỉ cả kỳ (mức hưởng theo ký hiệu, không
/// trừ ngày); ngày mới vào làm, ngày nghỉ việc nằm trong kỳ.
/// </summary>
public sealed record BonusComputation(decimal Rate, decimal ExcludedDays, string? Note, bool FullPeriod, DateOnly? HiredOn, DateOnly? LeftOn);

/// <summary>
/// Tính thu nhập tăng thêm của một người từ bảng chấm công đã duyệt của kỳ (quyết định 81e):
/// <list type="bullet">
/// <item>Số ngày không tính TNTT = số nửa ngày có ký hiệu thuộc nhóm không tính (đi học không làm việc, nghỉ không lương, hưởng BHXH:
/// cột "Tổng ngày công không tính TNTT" của bảng chấm công) chia 2, cộng các ngày làm việc (thứ Hai–thứ Sáu, trừ ngày lễ) trước ngày vào
/// làm và từ ngày nghỉ việc (nửa ngày đã có ký hiệu không tính thì không cộng lại).</item>
/// <item>Nghỉ cả kỳ: mọi buổi của mọi ngày làm việc trong kỳ là ký hiệu có mức hưởng khi nghỉ cả kỳ (mặc định thai sản, dưỡng sức, đi học
/// không làm việc: 0,5) và làm việc trọn kỳ: mức hưởng là mức thấp nhất trong các ký hiệu đó (không cao hơn mức của hồ sơ), không trừ
/// ngày.</item>
/// <item>Người có trên nhiều bảng chấm công (chuyển khoa, kiêm nhiệm) tính một lần: mỗi nửa ngày lấy ký hiệu không tính TNTT ở bất kỳ
/// bảng nào, không cộng hai lần.</item>
/// <item>Ghi chú: số ngày theo từng ký hiệu không tính TNTT (theo thứ tự danh mục), "Mới vào làm từ …", "Nghỉ việc từ …".</item>
/// </list>
/// </summary>
public static class IncomeBonusCalculator
{
    /// <summary>
    /// Ngày nghỉ việc có hiệu lực (ngày đầu tiên không còn làm việc); bỏ qua khi ngày vào làm không trước ngày nghỉ việc (đã vào làm lại).
    /// </summary>
    public static DateOnly? EffectiveTermination(BonusProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.TerminationDate is { } left && (profile.HireDate is not { } hired || hired < left) ? left : null;
    }

    /// <summary>Có đưa vào bảng của kỳ bắt đầu từ <paramref name="from"/> không: người nghỉ việc từ ngày đầu kỳ trở về trước thì không.</summary>
    public static bool IsListed(BonusProfile profile, DateOnly from) => EffectiveTermination(profile) is not { } left || left > from;

    /// <param name="sheets">Các bảng chấm công đã duyệt có người này, bảng của khoa/phòng hiển thị trước.</param>
    public static BonusComputation Compute(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<BonusTimesheetCells> sheets,
        BonusProfile profile,
        AttendanceSymbolCatalog catalog,
        AttendanceCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(calendar);
        if (to < from)
        {
            throw new DomainException("Kỳ chấm công không hợp lệ.");
        }

        var symbols = MergedSymbols(AttendanceGrid.CellCount(from, to), sheets, catalog);
        var left = EffectiveTermination(profile);
        var hiredOn = profile.HireDate is { } hired && hired > from ? hired : (DateOnly?)null;
        var leftOn = left is { } l && l > from && l <= to ? l : (DateOnly?)null;
        var wholePeriod = hiredOn is null && (left is not { } stop || stop > to);
        var fullRate = wholePeriod ? FullPeriodRate(from, symbols, calendar) : null;
        var parts = new List<string>();
        decimal rate;
        decimal excluded;
        if (fullRate is { } full)
        {
            rate = Math.Min(full, profile.Rate);
            excluded = 0;
            var names = WorkingSymbols(from, symbols, calendar).OfType<AttendanceSymbol>().Select(s => s.Name).Distinct(StringComparer.Ordinal);
            parts.Add($"{string.Join(", ", names)} cả kỳ");
        }
        else
        {
            rate = profile.Rate;
            excluded = ExcludedHalves(from, symbols, profile.HireDate, left, calendar) / 2m;
            parts.AddRange(symbols
                .OfType<AttendanceSymbol>()
                .Where(s => s.NotCountedForBonus)
                .GroupBy(s => s.Id)
                .OrderBy(g => IndexOf(catalog, g.Key))
                .Select(g => $"{g.First().Name} {IncomeBonus.Number(g.Count() / 2m)} ngày"));
        }

        if (hiredOn is { } start)
        {
            parts.Add($"Mới vào làm từ {Text(start)}");
        }

        if (leftOn is { } end)
        {
            parts.Add($"Nghỉ việc từ {Text(end)}");
        }

        var note = parts.Count == 0 ? null : string.Join("; ", parts);
        if (note is { Length: > IncomeBonus.NoteMaxLength })
        {
            note = note[..IncomeBonus.NoteMaxLength];
        }

        return new BonusComputation(rate, excluded, note, fullRate is not null, hiredOn, leftOn);
    }

    /// <summary>
    /// Ký hiệu của từng nửa ngày gộp các bảng: ký hiệu không tính TNTT ở bất kỳ bảng nào (bảng trước được ưu tiên), không có thì ký hiệu
    /// đầu tiên có trong danh mục.
    /// </summary>
    private static AttendanceSymbol?[] MergedSymbols(int count, IReadOnlyList<BonusTimesheetCells> sheets, AttendanceSymbolCatalog catalog)
    {
        var symbols = new AttendanceSymbol?[count];
        for (var i = 0; i < count; i++)
        {
            AttendanceSymbol? first = null;
            foreach (var sheet in sheets)
            {
                if (i >= sheet.Cells.Count || catalog.Find(sheet.Cells[i]) is not { } symbol)
                {
                    continue;
                }

                if (symbol.NotCountedForBonus)
                {
                    first = symbol;
                    break;
                }

                first ??= symbol;
            }

            symbols[i] = first;
        }

        return symbols;
    }

    /// <summary>Mức hưởng khi nghỉ cả kỳ (mức thấp nhất của các ký hiệu); null khi có buổi làm việc không phải ký hiệu nghỉ cả kỳ.</summary>
    private static decimal? FullPeriodRate(DateOnly from, AttendanceSymbol?[] symbols, AttendanceCalendar calendar)
    {
        decimal? lowest = null;
        foreach (var symbol in WorkingSymbols(from, symbols, calendar))
        {
            if (symbol?.FullPeriodBonusRate is not { } rate)
            {
                return null;
            }

            lowest = lowest is { } current ? Math.Min(current, rate) : rate;
        }

        return lowest;
    }

    /// <summary>Ký hiệu các buổi của ngày làm việc trong kỳ (null là ô trống).</summary>
    private static IEnumerable<AttendanceSymbol?> WorkingSymbols(DateOnly from, AttendanceSymbol?[] symbols, AttendanceCalendar calendar)
    {
        var day = from;
        for (var i = 0; i + 1 < symbols.Length; i += 2, day = day.AddDays(1))
        {
            if (calendar.IsWorkingDay(day))
            {
                yield return symbols[i];
                yield return symbols[i + 1];
            }
        }
    }

    /// <summary>
    /// Số nửa ngày không tính TNTT: nửa ngày có ký hiệu không tính, cộng nửa ngày của ngày làm việc trước ngày vào làm hoặc từ ngày nghỉ
    /// việc chưa có ký hiệu không tính.
    /// </summary>
    private static int ExcludedHalves(DateOnly from, AttendanceSymbol?[] symbols, DateOnly? hired, DateOnly? left, AttendanceCalendar calendar)
    {
        var halves = 0;
        var day = from;
        for (var i = 0; i + 1 < symbols.Length; i += 2, day = day.AddDays(1))
        {
            var outside = (hired is { } start && day < start) || (left is { } end && day >= end);
            for (var k = i; k <= i + 1; k++)
            {
                if (symbols[k] is { NotCountedForBonus: true } || (outside && calendar.IsWorkingDay(day)))
                {
                    halves++;
                }
            }
        }

        return halves;
    }

    private static int IndexOf(AttendanceSymbolCatalog catalog, Guid id)
    {
        for (var i = 0; i < catalog.Symbols.Count; i++)
        {
            if (catalog.Symbols[i].Id == id)
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private static string Text(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
