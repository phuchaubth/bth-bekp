using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>Danh mục ký hiệu dùng khi ghi ô, tính tổng: tìm theo mã (không phân biệt hoa thường), chọn biến thể đúng loại ngày.</summary>
public sealed class AttendanceSymbolCatalog
{
    private readonly IReadOnlyList<AttendanceSymbol> _symbols;

    public AttendanceSymbolCatalog(IEnumerable<AttendanceSymbol> symbols)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        _symbols = [.. symbols];
    }

    public IReadOnlyList<AttendanceSymbol> Symbols => _symbols;

    public AttendanceSymbol? Find(string? code) =>
        code is null ? null : _symbols.FirstOrDefault(s => AttendanceSymbol.SameCode(s.Code, code));

    /// <summary>
    /// Mã ghi vào ô ngày có loại <paramref name="dayKind"/>: ký hiệu đang dùng; ký hiệu có biến thể theo ngày thì đổi sang biến thể
    /// đang dùng đúng loại ngày (T ghi vào thứ Bảy thành T1, ngày lễ thành T2), không có biến thể đó thì giữ mã đã nhập. Null khi mã
    /// không có trong danh mục hoặc đã ngưng dùng.
    /// </summary>
    public string? ResolveForDay(string? code, AttendanceDayKind dayKind)
    {
        var symbol = Find(code);
        if (symbol is not { IsActive: true })
        {
            return null;
        }

        if (symbol.Family is null || symbol.DayKind == dayKind)
        {
            return symbol.Code;
        }

        var variant = _symbols.FirstOrDefault(s => s.IsActive && s.DayKind == dayKind && AttendanceSymbol.SameCode(s.Family, symbol.Family));
        return variant?.Code ?? symbol.Code;
    }

    /// <summary>Tổng ngày công của một dòng (mỗi ô nửa ngày, ngày công = số ô chia 2); mã không có trong danh mục không tính.</summary>
    public AttendanceTotals Totals(IEnumerable<string?> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var halves = new Dictionary<AttendanceCategory, int>();
        var hazard = 0;
        foreach (var code in codes)
        {
            if (Find(code) is not { } symbol)
            {
                continue;
            }

            halves[symbol.Category] = halves.GetValueOrDefault(symbol.Category) + 1;
            if (symbol.Hazard)
            {
                hazard++;
            }
        }

        decimal Days(AttendanceCategory category) => halves.GetValueOrDefault(category) / 2m;
        return new AttendanceTotals(
            Days(AttendanceCategory.TimeWork),
            Days(AttendanceCategory.Duty24),
            Days(AttendanceCategory.DutyShift),
            Days(AttendanceCategory.CompensatoryRest),
            Days(AttendanceCategory.PaidPersonalLeave),
            Days(AttendanceCategory.PaidOther),
            Days(AttendanceCategory.StudyNoWork),
            Days(AttendanceCategory.UnpaidLeave),
            Days(AttendanceCategory.SocialInsurance),
            hazard / 2m);
    }
}

/// <summary>
/// Các cột tổng của bảng chấm công bệnh viện (đơn vị: ngày công). Tên theo cột của mẫu: BL hưởng lương thời gian, BM trực 24/24, BN
/// trực ca 1,2, BO nghỉ bù, BP nghỉ việc riêng hưởng nguyên lương, BQ hội nghị, công tác, lễ, học có tham gia công tác, BR đi học
/// không làm việc, BT nghỉ không lương, BU hưởng BHXH; <see cref="Hazard"/> số ngày làm việc có độc hại.
/// </summary>
public sealed record AttendanceTotals(
    decimal TimeWork,
    decimal Duty24,
    decimal DutyShift,
    decimal CompensatoryRest,
    decimal PaidPersonalLeave,
    decimal PaidOther,
    decimal StudyNoWork,
    decimal UnpaidLeave,
    decimal SocialInsurance,
    decimal Hazard)
{
    /// <summary>Tổng ngày công hưởng lương (cột BK = BL..BR).</summary>
    public decimal Paid => TimeWork + Duty24 + DutyShift + CompensatoryRest + PaidPersonalLeave + PaidOther + StudyNoWork;

    /// <summary>Tổng ngày công nghỉ không lương (cột BS = BT + BU).</summary>
    public decimal Unpaid => UnpaidLeave + SocialInsurance;

    /// <summary>Tổng ngày công không tính thu nhập tăng thêm (cột BV = BR + BS).</summary>
    public decimal NotCountedForBonus => StudyNoWork + Unpaid;

    /// <summary>Ngày công hưởng phụ cấp cơm, xăng xe (cột BW, theo công thức mẫu: BK nhỏ hơn BS thì BK, không thì BL..BO).</summary>
    public decimal MealAllowance => Paid < Unpaid ? Paid : TimeWork + Duty24 + DutyShift + CompensatoryRest;
}

/// <summary>Đơn nghỉ phép năm đã duyệt (quyết định 78) dùng để điền sẵn ký hiệu phép.</summary>
public sealed record AttendanceLeave(Guid UserId, DateOnly FromDate, DateOnly ToDate, decimal Days);

/// <summary>Ký hiệu điền sẵn: ngày làm việc (X), ngày lễ (L), ngày nghỉ phép năm đã duyệt (P).</summary>
public sealed record AttendanceDefaultCodes(string WorkCode, string HolidayCode, string AnnualLeaveCode);

/// <summary>Nguồn giá trị của ô: điền sẵn theo ngày làm việc, ngày lễ, đơn nghỉ phép, người chấm công ghi, hay theo điểm danh.</summary>
public enum AttendanceCellSource
{
    Default,

    Holiday,

    Leave,

    Manual,

    /// <summary>Tính theo điểm danh vào/ra (quyết định 81b): X khi buổi được tính công, trống khi không.</summary>
    Punch,

    /// <summary>Theo lịch trực đã duyệt (quyết định 81c): ký hiệu trực hoặc nghỉ bù của ngày, cả hai buổi.</summary>
    Duty,
}

/// <summary>
/// Một ngày trên lịch trực đã duyệt (quyết định 81c) dùng để điền sẵn bảng chấm công: <see cref="Code"/> là ký hiệu đã đổi sang biến
/// thể đúng loại ngày (T thứ Bảy thành T1).
/// </summary>
public sealed record AttendanceDutyDay(Guid UserId, DateOnly Date, string Code);

/// <summary>Một ô nửa ngày; <see cref="Locked"/> là ô của ngày nghỉ phép đã duyệt (không chấm công được).</summary>
public sealed record AttendanceCell(string? Code, AttendanceCellSource Source, bool Locked = false);

/// <summary>
/// Dựng lưới chấm công (quyết định 81): mỗi nhân viên một mảng ô theo thứ tự ngày, mỗi ngày Sáng rồi Chiều. Ngày nghỉ phép đã duyệt
/// (đơn nghỉ phép năm: cấp từ ngày đầu đơn, chỉ ngày làm việc, đủ số ngày của đơn) là P và khóa: không chấm công được, ô người chấm
/// công đã ghi trước đó không tính. Đơn có nửa ngày lẻ: đơn không ghi buổi nên nửa ngày đó điền P buổi sáng nhưng không khóa (người
/// chấm công đổi buổi được). Ô khác = ô người chấm công đã ghi; không có thì nghỉ lễ (ngày lễ); không có thì theo buổi phải làm của
/// nhân viên (thứ Hai–thứ Sáu, thứ Bảy theo khoa/phòng chính, quyết định 81b): ký hiệu làm việc, hoặc từ ngày tính công theo điểm danh
/// (người không được miễn) thì X khi buổi được tính công theo điểm danh, trống khi không, ngày chưa đến để trống; buổi không phải làm
/// để trống. Ngày có trên lịch trực đã duyệt (quyết định 81c): cả hai buổi là ký hiệu trên lịch (thay giá trị mặc định, kể cả ngày lễ);
/// ô người chấm công đã ghi và ngày nghỉ phép đã duyệt vẫn được ưu tiên như trên.
/// </summary>
public static class AttendanceGrid
{
    public const string LockedByLeaveMessage = "Ngày này đã được duyệt nghỉ phép: không chấm công được.";

    /// <summary>
    /// Các buổi nghỉ của một đơn đã duyệt: lần lượt từ ngày đầu đơn, chỉ ngày làm việc, đủ số ngày của đơn (làm tròn nửa ngày). Ngày
    /// nghỉ trọn ngày khóa cả hai buổi; nửa ngày lẻ là buổi sáng, không khóa.
    /// </summary>
    public static IEnumerable<(DateOnly Date, AttendanceHalf Half, bool Locked)> LeaveHalves(AttendanceLeave leave, AttendanceCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(leave);
        ArgumentNullException.ThrowIfNull(calendar);
        var halves = (int)Math.Round(leave.Days * 2, MidpointRounding.AwayFromZero);
        for (var day = leave.FromDate; day <= leave.ToDate && halves > 0; day = day.AddDays(1))
        {
            if (!calendar.IsWorkingDay(day))
            {
                continue;
            }

            if (halves >= 2)
            {
                yield return (day, AttendanceHalf.Morning, true);
                yield return (day, AttendanceHalf.Afternoon, true);
                halves -= 2;
            }
            else
            {
                yield return (day, AttendanceHalf.Morning, false);
                halves = 0;
            }
        }
    }

    public static int CellCount(DateOnly from, DateOnly to) => (to.DayNumber - from.DayNumber + 1) * 2;

    public static int Index(DateOnly from, DateOnly date, AttendanceHalf half) =>
        ((date.DayNumber - from.DayNumber) * 2) + (half == AttendanceHalf.Morning ? 0 : 1);

    public static IReadOnlyDictionary<Guid, AttendanceCell[]> Build(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<Guid> members,
        IEnumerable<AttendanceMark> marks,
        AttendanceCalendar calendar,
        IEnumerable<AttendanceLeave> leaves,
        AttendanceDefaultCodes defaults,
        AttendancePunchBook? punches = null,
        IEnumerable<AttendanceDutyDay>? duties = null)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(leaves);
        ArgumentNullException.ThrowIfNull(defaults);
        if (to < from)
        {
            throw new DomainException("Kỳ chấm công không hợp lệ.");
        }

        var count = CellCount(from, to);
        var grid = new Dictionary<Guid, AttendanceCell[]>();
        foreach (var userId in members)
        {
            var cells = new AttendanceCell[count];
            var day = from;
            for (var i = 0; i < count; i += 2, day = day.AddDays(1))
            {
                if (calendar.IsHoliday(day))
                {
                    cells[i] = cells[i + 1] = new AttendanceCell(defaults.HolidayCode, AttendanceCellSource.Holiday);
                    continue;
                }

                var required = (punches?.PlanOf(userId) ?? AttendanceMemberPlan.Default).Schedule.RequiredHalves(day, calendar);
                var punchDay = punches is not null && punches.Applies(userId, day) ? punches.Day(userId, day, calendar) : null;
                cells[i] = DefaultCell(AttendanceHalf.Morning, required, punchDay, defaults);
                cells[i + 1] = DefaultCell(AttendanceHalf.Afternoon, required, punchDay, defaults);
            }

            grid[userId] = cells;
        }

        foreach (var duty in duties ?? [])
        {
            if (duty.Date < from || duty.Date > to || !grid.TryGetValue(duty.UserId, out var cells))
            {
                continue;
            }

            var index = Index(from, duty.Date, AttendanceHalf.Morning);
            cells[index] = cells[index + 1] = new AttendanceCell(duty.Code, AttendanceCellSource.Duty);
        }

        foreach (var mark in marks)
        {
            if (mark.Date < from || mark.Date > to || !grid.TryGetValue(mark.UserId, out var cells))
            {
                continue;
            }

            cells[Index(from, mark.Date, mark.Half)] = new AttendanceCell(mark.Code, AttendanceCellSource.Manual);
        }

        foreach (var leave in leaves.OrderBy(l => l.FromDate))
        {
            if (!grid.TryGetValue(leave.UserId, out var cells))
            {
                continue;
            }

            foreach (var (day, half, locked) in LeaveHalves(leave, calendar))
            {
                if (from <= day && day <= to && !(cells[Index(from, day, half)] is { Source: AttendanceCellSource.Manual } && !locked))
                {
                    cells[Index(from, day, half)] = new AttendanceCell(defaults.AnnualLeaveCode, AttendanceCellSource.Leave, locked);
                }
            }
        }

        return grid;
    }

    /// <summary>Ô điền sẵn của một buổi không phải ngày lễ (trước khi áp ô người chấm công ghi và ngày nghỉ phép).</summary>
    private static AttendanceCell DefaultCell(
        AttendanceHalf half,
        IReadOnlyList<AttendanceHalf> required,
        AttendancePunchDay? punchDay,
        AttendanceDefaultCodes defaults) =>
        !required.Contains(half) ? new AttendanceCell(null, AttendanceCellSource.Default)
        : punchDay is null ? new AttendanceCell(defaults.WorkCode, AttendanceCellSource.Default)
        : punchDay.Status == AttendancePunchDayStatus.Upcoming ? new AttendanceCell(null, AttendanceCellSource.Default)
        : new AttendanceCell(punchDay.IsPresent(half) ? defaults.WorkCode : null, AttendanceCellSource.Punch);
}
