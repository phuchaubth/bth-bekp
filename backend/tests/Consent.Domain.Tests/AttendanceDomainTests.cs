using System.Globalization;
using Consent.Domain.Attendance;
using Consent.Domain.Common;

namespace Consent.Domain.Tests;

/// <summary>
/// Chấm công (quyết định 81, phần 81a): kỳ chấm công theo ngày bắt đầu kỳ (mẫu bệnh viện: 21 tháng trước đến 20 tháng này), lịch ngày
/// làm việc và ngày lễ, danh mục ký hiệu theo trang Ký hiệu của mẫu (biến thể trực theo loại ngày), tổng ngày công theo các cột của mẫu,
/// lưới ô nửa ngày điền sẵn X, L, P, bảng chấm công của khoa (ghi ô, gửi, duyệt, trả lại). Dữ liệu giả lập.
/// </summary>
public sealed class AttendanceDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly Guid Nurse = Guid.NewGuid();
    private static readonly Guid Doctor = Guid.NewGuid();
    private static readonly AttendanceActor Keeper = new(Guid.NewGuid(), "Người chấm công khoa (giả lập)");
    private static readonly AttendanceActor Hr = new(Guid.NewGuid(), "Phòng TCCB (giả lập)");

    private static AttendanceSymbolCatalog DefaultCatalog() => new(AttendanceSymbol.CreateDefaults(Now));

    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Theory]
    [InlineData(2026, 10, 21, "2026-09-21", "2026-10-20")]
    [InlineData(2026, 1, 21, "2025-12-21", "2026-01-20")]
    [InlineData(2026, 3, 26, "2026-02-26", "2026-03-25")]
    [InlineData(2026, 2, 1, "2026-02-01", "2026-02-28")]
    [InlineData(2026, 12, 1, "2026-12-01", "2026-12-31")]
    public void Period_FromStartDayOfPreviousMonth_ToDayBeforeStartDay_StartDayOneIsCalendarMonth(
        int year, int month, int startDay, string from, string to)
    {
        var period = AttendanceCalendar.Period(year, month, startDay);

        Assert.Equal((DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture)), period);
    }

    [Theory]
    [InlineData(2026, 10, 0)]
    [InlineData(2026, 10, 29)]
    [InlineData(2026, 13, 21)]
    [InlineData(2026, 0, 21)]
    [InlineData(1999, 10, 21)]
    public void Period_InvalidMonthOrStartDay_Rejected(int year, int month, int startDay)
    {
        Assert.Throws<DomainException>(() => AttendanceCalendar.Period(year, month, startDay));
    }

    [Theory]
    [InlineData("2026-10-20", 21, 2026, 10)]
    [InlineData("2026-10-21", 21, 2026, 11)]
    [InlineData("2026-12-25", 21, 2027, 1)]
    [InlineData("2026-12-25", 1, 2026, 12)]
    [InlineData("2026-09-21", 21, 2026, 10)]
    public void MonthOf_DayFromStartDayBelongsToNextMonthPeriod(string date, int startDay, int year, int month)
    {
        var day = DateOnly.Parse(date, CultureInfo.InvariantCulture);

        Assert.Equal((year, month), AttendanceCalendar.MonthOf(day, startDay));
        var (from, to) = AttendanceCalendar.Period(year, month, startDay);
        Assert.InRange(day, from, to);
    }

    [Fact]
    public void Calendar_HolidayBeforeWeekend_WorkingDays_NextWorkingDaySkipsWeekendAndHoliday()
    {
        // 02/09/2026 thứ Tư, 05/09/2026 thứ Bảy (ngày lễ rơi vào cuối tuần), 19/10/2026 thứ Hai.
        var calendar = new AttendanceCalendar([D(9, 2), D(9, 5), D(10, 19)]);

        Assert.Equal(AttendanceDayKind.Holiday, calendar.DayKind(D(9, 2)));
        Assert.Equal(AttendanceDayKind.Holiday, calendar.DayKind(D(9, 5)));
        Assert.Equal(AttendanceDayKind.Weekend, calendar.DayKind(D(10, 17)));
        Assert.Equal(AttendanceDayKind.Weekday, calendar.DayKind(D(10, 20)));
        Assert.False(calendar.IsWorkingDay(D(9, 2)));
        Assert.False(calendar.IsWorkingDay(D(10, 18)));
        Assert.True(calendar.IsWorkingDay(D(10, 16)));

        // Thứ Sáu 16/10 → thứ Hai 19/10 là ngày lễ → thứ Ba 20/10.
        Assert.Equal(D(10, 20), calendar.NextWorkingDay(D(10, 16)));
        Assert.Equal(D(10, 21), calendar.NextWorkingDay(D(10, 20)));
        Assert.Equal(5, AttendanceCalendar.Days(D(10, 16), D(10, 20)).Count());
    }

    [Theory]
    [InlineData(" Đ1 ", "Đ1")]
    [InlineData("Pdd", "Pdd")]
    [InlineData("Ơ", "Ơ")]
    [InlineData("T16", "T16")]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("T 1", null)]
    [InlineData("X-1", null)]
    [InlineData("ABCDEFGHIJK", null)]
    [InlineData(null, null)]
    public void NormalizeCode_TrimsAndComposes_OnlyLettersOrDigitsUpTo10(string? code, string? expected)
    {
        Assert.Equal(expected, AttendanceSymbol.NormalizeCode(code));
    }

    [Theory]
    [InlineData("pdd", "Pdd", true)]
    [InlineData("đh", "ĐH", true)]
    [InlineData("T1", "T", false)]
    [InlineData(null, "T", false)]
    public void SameCode_IgnoresCase_LikeExcelCountIf(string? a, string? b, bool expected)
    {
        Assert.Equal(expected, AttendanceSymbol.SameCode(a, b));
    }

    [Fact]
    public void Symbol_Create_Validates_FamilyNeedsDayKind_NoFamilyMeansAnyDay()
    {
        var plain = AttendanceSymbol.Create(" X2 ", " Đi làm buổi tối (giả lập) ", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Weekend, 5, Now);
        Assert.Equal("X2", plain.Code);
        Assert.Equal("Đi làm buổi tối (giả lập)", plain.Name);
        Assert.Null(plain.Family);
        Assert.Equal(AttendanceDayKind.Any, plain.DayKind);
        Assert.True(plain.IsActive);

        var variant = AttendanceSymbol.Create("K1", "Trực K cuối tuần (giả lập)", AttendanceCategory.DutyShift, false, " k ", AttendanceDayKind.Weekend, 6, Now);
        Assert.Equal("k", variant.Family);
        Assert.Equal(AttendanceDayKind.Weekend, variant.DayKind);

        Assert.Equal(AttendanceSymbol.CodeInvalidMessage, Assert.Throws<DomainException>(
            () => AttendanceSymbol.Create("X 2", "Tên", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Any, 1, Now)).Message);
        Assert.Equal(AttendanceSymbol.NameRequiredMessage, Assert.Throws<DomainException>(
            () => AttendanceSymbol.Create("X2", "  ", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Any, 1, Now)).Message);
        Assert.Equal(AttendanceSymbol.DayKindNeedsFamilyMessage, Assert.Throws<DomainException>(
            () => AttendanceSymbol.Create("K", "Trực K", AttendanceCategory.DutyShift, false, "K", AttendanceDayKind.Any, 1, Now)).Message);
        Assert.Equal(AttendanceSymbol.FamilyInvalidMessage, Assert.Throws<DomainException>(
            () => AttendanceSymbol.Create("K", "Trực K", AttendanceCategory.DutyShift, false, "K-1", AttendanceDayKind.Weekday, 1, Now)).Message);
        Assert.Throws<DomainException>(
            () => AttendanceSymbol.Create("K", new string('a', AttendanceSymbol.NameMaxLength + 1), AttendanceCategory.DutyShift, false, null, AttendanceDayKind.Any, 1, Now));
        Assert.Throws<DomainException>(
            () => AttendanceSymbol.Create("K", "Trực K", (AttendanceCategory)99, false, null, AttendanceDayKind.Any, 1, Now));

        plain.Update("Đi làm (giả lập)", AttendanceCategory.PaidOther, true, null, AttendanceDayKind.Any, 7, isActive: false, Now.AddDays(1));
        Assert.Equal(AttendanceCategory.PaidOther, plain.Category);
        Assert.True(plain.Hazard);
        Assert.False(plain.IsActive);
        Assert.Equal(Now.AddDays(1), plain.UpdatedAtUtc);
        Assert.Equal("X2", plain.Code);
    }

    [Fact]
    public void Defaults_FollowSymbolSheetOfTemplate_UniqueCodesAndIds_DutyVariantsPerDayKind()
    {
        var defaults = AttendanceSymbol.Defaults;

        Assert.Equal(33, defaults.Count);
        Assert.Equal(defaults.Count, defaults.Select(d => d.Code.ToUpperInvariant()).Distinct().Count());
        Assert.Equal(defaults.Count, defaults.Select(d => d.Id).Distinct().Count());
        Assert.All(defaults, d => Assert.Equal(d.Code, AttendanceSymbol.NormalizeCode(d.Code)));

        string[] Variants(string family) =>
            [.. defaults.Where(d => d.Family == family).OrderBy(d => d.DayKind).Select(d => $"{d.Code}:{d.DayKind}")];
        Assert.Equal(["N:Weekday", "N1:Weekend", "N2:Holiday"], Variants("N"));
        Assert.Equal(["Đ:Weekday", "Đ1:Weekend", "Đ2:Holiday"], Variants("Đ"));
        Assert.Equal(["T:Weekday", "T1:Weekend", "T2:Holiday"], Variants("T"));
        Assert.Equal(["HC:Weekend", "HC1:Holiday"], Variants("HC"));

        AttendanceCategory Category(string code) => defaults.Single(d => d.Code == code).Category;
        Assert.Equal(AttendanceCategory.TimeWork, Category("X"));
        Assert.Equal(AttendanceCategory.Duty24, Category("T2"));
        Assert.Equal(AttendanceCategory.CompensatoryRest, Category("BL"));
        Assert.Equal(AttendanceCategory.PaidPersonalLeave, Category("Ptg"));
        Assert.Equal(AttendanceCategory.PaidOther, Category("L"));
        Assert.Equal(AttendanceCategory.StudyNoWork, Category("H1"));
        Assert.Equal(AttendanceCategory.UnpaidLeave, Category("NKL"));
        Assert.Equal(AttendanceCategory.SocialInsurance, Category("KT"));
        Assert.Equal(AttendanceCategory.NotCounted, Category("CK"));
        Assert.Equal(["ĐH"], defaults.Where(d => d.Hazard).Select(d => d.Code));

        var created = AttendanceSymbol.CreateDefaults(Now);
        Assert.Equal(defaults.Select(d => d.Id), created.Select(s => s.Id));
        Assert.Equal([10, 20, 30], created.Take(3).Select(s => s.SortOrder));
        Assert.All(created, s => Assert.True(s.IsActive));
    }

    /// <summary>
    /// Tên ký hiệu theo bảng ký hiệu bệnh viện gửi (02/12/2026), sửa lỗi gõ: "ngày ngày cuối tuần" (Đ1), dấu "/" thừa (B), khoảng
    /// trắng trước dấu hai chấm (N, Đ).
    /// </summary>
    [Fact]
    public void Defaults_NamesFollowHospitalLegend()
    {
        Assert.Equal(
            [
                "N: Trực ca 1: 12g/12g ngày thường",
                "N1: Trực ca 1: 12g/12g ngày cuối tuần",
                "N2: Trực ca 1: 12g/12g ngày lễ",
                "Đ: Trực ca 2: 12g/12g ngày thường",
                "Đ1: Trực ca 2: 12g/12g ngày cuối tuần",
                "Đ2: Trực ca 2: 12g/12g ngày lễ",
                "T: Trực 24g/24g ngày thường",
                "T1: Trực 24g/24g ngày cuối tuần",
                "T2: Trực 24g/24g ngày lễ",
                "HC: Trực hành chánh thứ 7, Chủ nhật",
                "HC1: Trực hành chánh ngày lễ",
                "T16: Trực từ 16g hôm nay (ngày chấm công) đến 08g00 hôm sau",
                "X: Đi làm hành chính ngày thường",
                "H: Đi học có tham gia công tác",
                "H1: Đi học KHÔNG tham gia công tác",
                "ĐH: Làm việc có độc hại (không thường xuyên)",
                "CK: Chuyển khoa",
                "B: Nghỉ bù trực 24/24",
                "B1: Nghỉ bù trực 12/24",
                "BL: Nghỉ bù trực bù lễ",
                "L: Nghỉ lễ",
                "CT: Đi công tác",
                "HN: Hội nghị",
                "P: Phép năm",
                "Pdd: Phép đi đường",
                "Pc: Phép cưới (bản thân cưới, con cưới)",
                "Ptg: Phép tang (tứ thân phụ mẫu, vợ chồng hoặc con mất)",
                "NKL: Nghỉ không hưởng lương",
                "O: Nghỉ ốm hưởng BHXH (bản thân ốm)",
                "CO: Nghỉ ốm hưởng BHXH (con ốm, ...)",
                "TS: Nghỉ thai sản hưởng BHXH",
                "DS: Nghỉ dưỡng sức hưởng BHXH",
                "KT: Khám thai",
            ],
            AttendanceSymbol.Defaults.Select(d => $"{d.Code}: {d.Name}"));
    }

    [Theory]
    [InlineData("T", AttendanceDayKind.Weekday, "T")]
    [InlineData("T", AttendanceDayKind.Weekend, "T1")]
    [InlineData("t", AttendanceDayKind.Holiday, "T2")]
    [InlineData("T1", AttendanceDayKind.Weekday, "T")]
    [InlineData("đ", AttendanceDayKind.Weekend, "Đ1")]
    [InlineData("HC", AttendanceDayKind.Holiday, "HC1")]
    [InlineData("HC", AttendanceDayKind.Weekday, "HC")]
    [InlineData("x", AttendanceDayKind.Holiday, "X")]
    [InlineData("ZZ", AttendanceDayKind.Weekday, null)]
    [InlineData(null, AttendanceDayKind.Weekday, null)]
    public void ResolveForDay_SwitchesDutyVariantByDayKind_KeepsOtherCodes(string? code, AttendanceDayKind dayKind, string? expected)
    {
        Assert.Equal(expected, DefaultCatalog().ResolveForDay(code, dayKind));
    }

    [Fact]
    public void ResolveForDay_InactiveSymbolRejected_InactiveVariantKeepsEnteredCode()
    {
        var symbols = AttendanceSymbol.CreateDefaults(Now);
        var t1 = symbols.Single(s => s.Code == "T1");
        t1.Update(t1.Name, t1.Category, t1.Hazard, t1.Family, t1.DayKind, t1.SortOrder, isActive: false, Now);
        var catalog = new AttendanceSymbolCatalog(symbols);

        Assert.Null(catalog.ResolveForDay("T1", AttendanceDayKind.Weekend));
        Assert.Equal("T", catalog.ResolveForDay("T", AttendanceDayKind.Weekend));
    }

    [Fact]
    public void Totals_HalfDayCells_TemplateColumns_UnknownAndNotCountedIgnored()
    {
        var totals = DefaultCatalog().Totals(["X", "x", "T", "T", "P", null, "ĐH", "đh", "NKL", "O", "CK", "ZZ", "B", "H1"]);

        Assert.Equal(2m, totals.TimeWork);
        Assert.Equal(1m, totals.Duty24);
        Assert.Equal(0m, totals.DutyShift);
        Assert.Equal(0.5m, totals.CompensatoryRest);
        Assert.Equal(0.5m, totals.PaidPersonalLeave);
        Assert.Equal(0m, totals.PaidOther);
        Assert.Equal(0.5m, totals.StudyNoWork);
        Assert.Equal(0.5m, totals.UnpaidLeave);
        Assert.Equal(0.5m, totals.SocialInsurance);
        Assert.Equal(1m, totals.Hazard);
        Assert.Equal(4.5m, totals.Paid);
        Assert.Equal(1m, totals.Unpaid);
        Assert.Equal(1.5m, totals.NotCountedForBonus);
        Assert.Equal(3.5m, totals.MealAllowance);
    }

    [Fact]
    public void Totals_MealAllowance_IsPaidWhenPaidLessThanUnpaid()
    {
        var totals = DefaultCatalog().Totals(["X", "O", "O", "TS", "NKL"]);

        Assert.Equal(0.5m, totals.Paid);
        Assert.Equal(2m, totals.Unpaid);
        Assert.Equal(0.5m, totals.MealAllowance);
    }

    [Fact]
    public void Grid_DefaultsXOnWeekdays_LOnHolidays_BlankWeekend_LeaveOnWorkingDays_FullDaysLocked_ManualOtherwise()
    {
        // Thứ Sáu 16/10 đến thứ Ba 20/10/2026, thứ Hai 19/10 là ngày lễ.
        var from = D(10, 16);
        var to = D(10, 20);
        var calendar = new AttendanceCalendar([D(10, 19)]);
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse, Doctor], Now);
        sheet.SetMark(Doctor, D(10, 20), AttendanceHalf.Afternoon, "T", Keeper, Now);
        sheet.SetMark(Doctor, D(10, 17), AttendanceHalf.Morning, null, Keeper, Now);

        // Đơn 1,5 ngày từ thứ Sáu: cả ngày thứ Sáu (khóa), bỏ cuối tuần và ngày lễ, sáng thứ Ba (nửa ngày lẻ, không khóa).
        var leaves = new[] { new AttendanceLeave(Nurse, D(10, 16), D(10, 20), 1.5m), new AttendanceLeave(Guid.NewGuid(), from, to, 1m) };
        var grid = AttendanceGrid.Build(from, to, [Nurse, Doctor], sheet.Marks, calendar, leaves, new AttendanceDefaultCodes("X", "L", "P"));

        Assert.Equal(10, AttendanceGrid.CellCount(from, to));
        Assert.Equal(2, grid.Count);
        Assert.Equal(["P", "P", null, null, null, null, "L", "L", "P", "X"], grid[Nurse].Select(c => c.Code));
        Assert.Equal(
            [AttendanceCellSource.Leave, AttendanceCellSource.Leave, AttendanceCellSource.Default, AttendanceCellSource.Default,
             AttendanceCellSource.Default, AttendanceCellSource.Default, AttendanceCellSource.Holiday, AttendanceCellSource.Holiday,
             AttendanceCellSource.Leave, AttendanceCellSource.Default],
            grid[Nurse].Select(c => c.Source));
        Assert.Equal([true, true, false, false, false, false, false, false, false, false], grid[Nurse].Select(c => c.Locked));
        Assert.Equal(["X", "X", null, null, null, null, "L", "L", "X", "T"], grid[Doctor].Select(c => c.Code));
        Assert.All(grid[Doctor], c => Assert.False(c.Locked));
        Assert.Equal(AttendanceCellSource.Manual, grid[Doctor][AttendanceGrid.Index(from, D(10, 20), AttendanceHalf.Afternoon)].Source);
        Assert.Equal(AttendanceCellSource.Manual, grid[Doctor][AttendanceGrid.Index(from, D(10, 17), AttendanceHalf.Morning)].Source);
    }

    [Fact]
    public void Grid_LeaveStartedBeforePeriod_ConsumesDaysFromLeaveStart()
    {
        // Đơn 3 ngày từ thứ Tư 14/10: thứ Tư, thứ Năm (ngoài kỳ đang xem), thứ Sáu 16/10 (trong kỳ); thứ Hai 19/10 không còn phép.
        var from = D(10, 16);
        var to = D(10, 19);
        var grid = AttendanceGrid.Build(
            from, to, [Nurse], [], new AttendanceCalendar([]), [new AttendanceLeave(Nurse, D(10, 14), D(10, 23), 3m)],
            new AttendanceDefaultCodes("X", "L", "P"));

        Assert.Equal(["P", "P", null, null, null, null, "X", "X"], grid[Nurse].Select(c => c.Code));
        Assert.Equal([true, true, false, false, false, false, false, false], grid[Nurse].Select(c => c.Locked));
        Assert.Throws<DomainException>(() => AttendanceGrid.Build(
            to, from, [Nurse], [], new AttendanceCalendar([]), [], new AttendanceDefaultCodes("X", "L", "P")));
    }

    [Fact]
    public void Grid_ApprovedLeaveDaysLocked_ManualMarksThereIgnored_HalfDayRemainderEditable()
    {
        // Người chấm công đã ghi X sáng thứ Sáu 16/10 và T sáng thứ Ba 20/10, sau đó đơn nghỉ 1,5 ngày từ thứ Sáu được duyệt.
        var from = D(10, 16);
        var to = D(10, 20);
        var calendar = new AttendanceCalendar([]);
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse], Now);
        sheet.SetMark(Nurse, D(10, 16), AttendanceHalf.Morning, "X", Keeper, Now);
        sheet.SetMark(Nurse, D(10, 20), AttendanceHalf.Morning, "T", Keeper, Now);
        var leave = new AttendanceLeave(Nurse, D(10, 16), D(10, 30), 1.5m);

        var cells = AttendanceGrid.Build(from, to, [Nurse], sheet.Marks, calendar, [leave], new AttendanceDefaultCodes("X", "L", "P"))[Nurse];

        // Thứ Sáu nghỉ trọn ngày: P, khóa, ô X đã ghi không tính. Thứ Hai 19/10 là nửa ngày lẻ: P sáng, không khóa. Thứ Ba giữ T.
        Assert.Equal(["P", "P", null, null, null, null, "P", "X", "T", "X"], cells.Select(c => c.Code));
        Assert.Equal([true, true, false, false, false, false, false, false, false, false], cells.Select(c => c.Locked));
        Assert.Equal(
            [(D(10, 16), AttendanceHalf.Morning, true), (D(10, 16), AttendanceHalf.Afternoon, true), (D(10, 19), AttendanceHalf.Morning, false)],
            AttendanceGrid.LeaveHalves(leave, calendar));
        Assert.Equal(
            [(D(10, 19), AttendanceHalf.Morning, false)],
            AttendanceGrid.LeaveHalves(new AttendanceLeave(Nurse, D(10, 17), D(10, 19), 0.5m), calendar));

        // Nửa ngày lẻ đã có ô ghi tay (người chấm công đổi P sang buổi chiều): giữ ô ghi tay.
        sheet.SetMark(Nurse, D(10, 19), AttendanceHalf.Morning, "X", Keeper, Now);
        sheet.SetMark(Nurse, D(10, 19), AttendanceHalf.Afternoon, "P", Keeper, Now);
        cells = AttendanceGrid.Build(from, to, [Nurse], sheet.Marks, calendar, [leave], new AttendanceDefaultCodes("X", "L", "P"))[Nurse];
        Assert.Equal(["P", "P", null, null, null, null, "X", "P", "T", "X"], cells.Select(c => c.Code));
        Assert.Equal(AttendanceCellSource.Manual, cells[AttendanceGrid.Index(from, D(10, 19), AttendanceHalf.Morning)].Source);
    }

    [Fact]
    public void Sheet_Create_PeriodFromCalendar_MembersInOrderWithoutDuplicates()
    {
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse, Doctor, Nurse], Now);

        Assert.Equal((D(9, 21), D(10, 20)), (sheet.FromDate, sheet.ToDate));
        Assert.Equal([Nurse, Doctor], sheet.MemberIds);
        Assert.Equal(AttendanceSheetStatus.Draft, sheet.Status);
        Assert.True(sheet.IsEditable);
        Assert.True(sheet.Contains(D(9, 21)));
        Assert.False(sheet.Contains(D(10, 21)));
        Assert.Throws<DomainException>(() => AttendanceSheet.Create(Guid.Empty, 2026, 10, 21, [Nurse], Now));
        Assert.Throws<DomainException>(() => AttendanceSheet.Create(Ward, 2026, 10, 21, [Guid.Empty], Now));
    }

    [Fact]
    public void Sheet_Members_AddRemoveReorder_RemovedKeepsMarks_NewMembersSkipRemoved()
    {
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse, Doctor], Now);
        sheet.SetMark(Nurse, D(10, 1), AttendanceHalf.Morning, "CT", Keeper, Now);

        Assert.Throws<DomainException>(() => sheet.AddMember(Nurse, Now));
        sheet.RemoveMember(Nurse, Now);
        Assert.Equal([Doctor], sheet.MemberIds);
        Assert.Throws<DomainException>(() => sheet.RemoveMember(Nurse, Now));
        Assert.Throws<DomainException>(() => sheet.SetMark(Nurse, D(10, 1), AttendanceHalf.Afternoon, "X", Keeper, Now));

        var newcomer = Guid.NewGuid();
        Assert.Equal(1, sheet.AddNewMembers([Nurse, Doctor, newcomer, newcomer], Now.AddMinutes(1)));
        Assert.Equal([Doctor, newcomer], sheet.MemberIds);

        sheet.AddMember(Nurse, Now);
        Assert.Equal([Doctor, newcomer, Nurse], sheet.MemberIds);
        Assert.Equal("CT", sheet.Marks.Single(m => m.UserId == Nurse).Code);

        sheet.Reorder([Nurse, Doctor, newcomer], Now);
        Assert.Equal([Nurse, Doctor, newcomer], sheet.MemberIds);
        Assert.Throws<DomainException>(() => sheet.Reorder([Nurse, Doctor], Now));
        Assert.Throws<DomainException>(() => sheet.Reorder([Nurse, Nurse, Doctor], Now));
        Assert.Throws<DomainException>(() => sheet.Reorder([Nurse, Doctor, Guid.NewGuid()], Now));
    }

    [Fact]
    public void Sheet_SetMark_NormalizesCode_Overwrites_BlankCell_Clear_RejectsOutsidePeriod()
    {
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse], Now);

        sheet.SetMark(Nurse, D(10, 3), AttendanceHalf.Morning, " t1 ", Keeper, Now);
        Assert.Equal("t1", sheet.Marks.Single().Code);
        sheet.SetMark(Nurse, D(10, 3), AttendanceHalf.Morning, "T1", Keeper, Now.AddMinutes(5));
        var mark = Assert.Single(sheet.Marks);
        Assert.Equal("T1", mark.Code);
        Assert.Equal(Keeper.UserId, mark.UpdatedByUserId);
        Assert.Equal(Now.AddMinutes(5), mark.UpdatedAtUtc);

        sheet.SetMark(Nurse, D(10, 3), AttendanceHalf.Afternoon, null, Keeper, Now);
        Assert.Null(sheet.Marks.Single(m => m.Half == AttendanceHalf.Afternoon).Code);

        Assert.True(sheet.ClearMark(Nurse, D(10, 3), AttendanceHalf.Morning, Now));
        Assert.False(sheet.ClearMark(Nurse, D(10, 3), AttendanceHalf.Morning, Now));
        Assert.Single(sheet.Marks);

        var outside = Assert.Throws<DomainException>(() => sheet.SetMark(Nurse, D(10, 21), AttendanceHalf.Morning, "X", Keeper, Now));
        Assert.Equal("Ngày 21/10/2026 không thuộc kỳ chấm công 21/09/2026–20/10/2026.", outside.Message);
        Assert.Throws<DomainException>(() => sheet.SetMark(Nurse, D(10, 3), AttendanceHalf.Morning, "X 1", Keeper, Now));
        Assert.Throws<DomainException>(() => sheet.SetMark(Nurse, D(10, 3), (AttendanceHalf)5, "X", Keeper, Now));
        Assert.Throws<DomainException>(() => sheet.SetMark(Doctor, D(10, 3), AttendanceHalf.Morning, "X", Keeper, Now));
    }

    [Fact]
    public void Sheet_SubmitApproveReturn_LocksAndUnlocks_ReturnNeedsReason()
    {
        var empty = AttendanceSheet.Create(Ward, 2026, 10, 21, [], Now);
        Assert.Throws<DomainException>(() => empty.Submit(Keeper, Now));

        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse], Now);
        Assert.Throws<DomainException>(() => sheet.Approve(Hr, "{}", Now));
        Assert.Throws<DomainException>(() => sheet.Return(Hr, "Sai (giả lập)", Now));

        sheet.Submit(Keeper, Now.AddHours(1));
        Assert.Equal(AttendanceSheetStatus.Submitted, sheet.Status);
        Assert.Equal(Keeper.Name, sheet.SubmittedByName);
        Assert.False(sheet.IsEditable);
        Assert.Equal(AttendanceSheet.NotEditableMessage, Assert.Throws<DomainException>(
            () => sheet.SetMark(Nurse, D(10, 1), AttendanceHalf.Morning, "X", Keeper, Now)).Message);
        Assert.Throws<DomainException>(() => sheet.AddMember(Doctor, Now));
        Assert.Throws<DomainException>(() => sheet.Submit(Keeper, Now));
        Assert.Throws<DomainException>(() => sheet.Approve(Hr, "  ", Now));

        sheet.Approve(Hr, "{\"rows\":[]}", Now.AddHours(2));
        Assert.Equal(AttendanceSheetStatus.Approved, sheet.Status);
        Assert.Equal("{\"rows\":[]}", sheet.LockedGrid);
        Assert.Equal(Hr.UserId, sheet.ApprovedByUserId);
        Assert.Throws<DomainException>(() => sheet.ClearMark(Nurse, D(10, 1), AttendanceHalf.Morning, Now));

        Assert.Throws<DomainException>(() => sheet.Return(Hr, "  ", Now));
        Assert.Throws<DomainException>(() => sheet.Return(Hr, new string('a', AttendanceSheet.ReasonMaxLength + 1), Now));
        sheet.Return(Hr, " Thiếu công trực ngày 05/10 (giả lập) ", Now.AddHours(3));
        Assert.Equal(AttendanceSheetStatus.Draft, sheet.Status);
        Assert.True(sheet.IsEditable);
        Assert.Null(sheet.LockedGrid);
        Assert.Null(sheet.ApprovedByUserId);
        Assert.Equal("Thiếu công trực ngày 05/10 (giả lập)", sheet.ReturnReason);
        Assert.Equal(Hr.Name, sheet.ReturnedByName);
        sheet.SetMark(Nurse, D(10, 5), AttendanceHalf.Morning, "T", Keeper, Now.AddHours(4));
        Assert.Equal(Now.AddHours(4), sheet.UpdatedAtUtc);
    }

    [Fact]
    public void Sheet_ActorNameTruncated_MemberLimit()
    {
        var sheet = AttendanceSheet.Create(Ward, 2026, 10, 21, [Nurse], Now);
        sheet.Submit(new AttendanceActor(Guid.NewGuid(), " " + new string('n', AttendanceSheet.ActorNameMaxLength + 50)), Now);
        Assert.Equal(AttendanceSheet.ActorNameMaxLength, sheet.SubmittedByName!.Length);

        var full = AttendanceSheet.Create(Ward, 2026, 10, 21, Enumerable.Range(0, AttendanceSheet.MaxMembers).Select(_ => Guid.NewGuid()), Now);
        Assert.Equal(AttendanceSheet.MaxMembers, full.MemberIds.Count);
        Assert.Throws<DomainException>(() => full.AddMember(Guid.NewGuid(), Now));
    }

    [Fact]
    public void Confirmation_DeadlineIsNextWorkingDay_LateAfterwards_SnapshotsCodes()
    {
        // Thứ Sáu 16/10/2026; thứ Hai 19/10 là ngày lễ nên hạn xác nhận là hết thứ Ba 20/10.
        var calendar = new AttendanceCalendar([D(10, 19)]);

        var onTime = AttendanceConfirmation.Create(Nurse, D(10, 16), "X", "T", calendar, D(10, 20), Now);
        Assert.Equal("X/T", onTime.Codes);
        Assert.Equal(D(10, 20), onTime.Deadline);
        Assert.False(onTime.Late);
        Assert.Equal(Now, onTime.ConfirmedAtUtc);
        Assert.False(AttendanceConfirmation.Create(Nurse, D(10, 21), "X", "X", calendar, D(10, 21), Now).Late);

        var late = AttendanceConfirmation.Create(Nurse, D(10, 16), "T1", null, calendar, D(10, 21), Now);
        Assert.Equal("T1/", late.Codes);
        Assert.True(late.Late);

        Assert.Throws<DomainException>(() => AttendanceConfirmation.Create(Nurse, D(10, 22), "X", "X", calendar, D(10, 21), Now));
        Assert.Throws<DomainException>(() => AttendanceConfirmation.Create(Nurse, D(10, 17), null, null, calendar, D(10, 21), Now));
        Assert.Throws<DomainException>(() => AttendanceConfirmation.Create(Guid.Empty, D(10, 16), "X", "X", calendar, D(10, 21), Now));
        Assert.Equal(AttendanceSymbol.CodeInvalidMessage, Assert.Throws<DomainException>(
            () => AttendanceConfirmation.Create(Nurse, D(10, 16), "X 1", "X", calendar, D(10, 21), Now)).Message);
    }

    [Fact]
    public void Correction_Create_Approve_RejectNeedsReason_OnlyRequesterCancels_OnlyWhilePending()
    {
        var staff = new AttendanceActor(Nurse, "Điều dưỡng A (giả lập)");
        AttendanceCorrection New(AttendanceCorrectionPart part = AttendanceCorrectionPart.WholeDay) =>
            AttendanceCorrection.Create(staff, Ward, D(10, 5), part, "X", "X", " T ", " Trực thay đồng nghiệp (giả lập) ", D(10, 6), Now);

        var correction = New();
        Assert.Equal(AttendanceCorrectionStatus.Pending, correction.Status);
        Assert.Equal("X/X", correction.CurrentCodes);
        Assert.Equal("T", correction.RequestedCode);
        Assert.Equal("Trực thay đồng nghiệp (giả lập)", correction.Reason);
        Assert.Equal("Điều dưỡng A (giả lập)", correction.RequestedByName);
        Assert.Equal([AttendanceHalf.Morning, AttendanceHalf.Afternoon], correction.Halves);
        Assert.Equal([AttendanceHalf.Morning], New(AttendanceCorrectionPart.Morning).Halves);
        Assert.Equal([AttendanceHalf.Afternoon], New(AttendanceCorrectionPart.Afternoon).Halves);

        correction.Approve(Keeper, "  ", Now.AddHours(1));
        Assert.Equal(AttendanceCorrectionStatus.Approved, correction.Status);
        Assert.Null(correction.DecisionNote);
        Assert.Equal(Keeper.UserId, correction.DecidedByUserId);
        Assert.Equal(Keeper.Name, correction.DecidedByName);
        Assert.Equal(Now.AddHours(1), correction.DecidedAtUtc);
        Assert.Throws<DomainException>(() => correction.Reject(Keeper, "Sai (giả lập)", Now));
        Assert.Throws<DomainException>(() => correction.Cancel(Nurse, Now));

        var rejected = New();
        Assert.Throws<DomainException>(() => rejected.Reject(Keeper, " ", Now));
        rejected.Reject(Keeper, " Ngày này không có lịch trực (giả lập) ", Now);
        Assert.Equal(AttendanceCorrectionStatus.Rejected, rejected.Status);
        Assert.Equal("Ngày này không có lịch trực (giả lập)", rejected.DecisionNote);

        var cancelled = New();
        Assert.Throws<DomainException>(() => cancelled.Cancel(Doctor, Now));
        cancelled.Cancel(Nurse, Now);
        Assert.Equal(AttendanceCorrectionStatus.Cancelled, cancelled.Status);
        Assert.Throws<DomainException>(() => cancelled.Approve(Keeper, null, Now));

        AttendanceCorrection Invalid(Guid department, DateOnly date, AttendanceCorrectionPart part, string? code, string? reason) =>
            AttendanceCorrection.Create(staff, department, date, part, "X", "X", code, reason, D(10, 6), Now);
        Assert.Throws<DomainException>(() => Invalid(Ward, D(10, 7), AttendanceCorrectionPart.Morning, "T", "Lý do"));
        Assert.Throws<DomainException>(() => Invalid(Ward, D(10, 5), AttendanceCorrectionPart.Morning, "T 1", "Lý do"));
        Assert.Throws<DomainException>(() => Invalid(Ward, D(10, 5), AttendanceCorrectionPart.Morning, null, "Lý do"));
        Assert.Throws<DomainException>(() => Invalid(Ward, D(10, 5), AttendanceCorrectionPart.Morning, "T", "  "));
        Assert.Throws<DomainException>(() => Invalid(Ward, D(10, 5), AttendanceCorrectionPart.Morning, "T", new string('a', AttendanceCorrection.ReasonMaxLength + 1)));
        Assert.Throws<DomainException>(() => Invalid(Ward, D(10, 5), (AttendanceCorrectionPart)9, "T", "Lý do"));
        Assert.Throws<DomainException>(() => Invalid(Guid.Empty, D(10, 5), AttendanceCorrectionPart.Morning, "T", "Lý do"));
    }

    [Fact]
    public void Holiday_Create_TrimsName_Validates()
    {
        var holiday = AttendanceHoliday.Create(D(9, 2), " Quốc khánh ", Now);
        Assert.Equal("Quốc khánh", holiday.Name);
        Assert.Equal(D(9, 2), holiday.Date);

        Assert.Throws<DomainException>(() => AttendanceHoliday.Create(D(9, 2), " ", Now));
        Assert.Throws<DomainException>(() => AttendanceHoliday.Create(D(9, 2), new string('a', AttendanceHoliday.NameMaxLength + 1), Now));
        Assert.Throws<DomainException>(() => AttendanceHoliday.Create(new DateOnly(1999, 9, 2), "Quốc khánh", Now));
    }
}
