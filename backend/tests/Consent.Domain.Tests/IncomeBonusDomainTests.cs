using Consent.Domain.Attendance;
using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Tests;

/// <summary>
/// Thu nhập tăng thêm (quyết định 81e): số ngày không tính TNTT, ghi chú, mức hưởng (nghỉ cả kỳ, mới vào làm, nghỉ việc, nhiều bảng chấm
/// công); nhóm; bảng tháng (lập, sửa có lý do, lập lại giữ chỗ sửa tay, chốt, mở chốt); phần TNTT của hồ sơ; mức hưởng khi nghỉ cả kỳ của
/// ký hiệu. Dữ liệu giả lập.
/// </summary>
public sealed class IncomeBonusDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 2, 0, 0, TimeSpan.Zero);

    // Kỳ thử: thứ Hai 07/12/2026 đến Chủ nhật 13/12/2026 (5 ngày làm việc, 2 ngày cuối tuần).
    private static readonly DateOnly From = new(2026, 12, 7);
    private static readonly DateOnly To = new(2026, 12, 13);
    private static readonly AttendanceSymbolCatalog Catalog = new(AttendanceSymbol.CreateDefaults(Now));
    private static readonly AttendanceCalendar NoHolidays = new([]);
    private static readonly AttendanceActor Hr = new(Guid.NewGuid(), "Phòng TCCB (giả lập)");

    private static DateOnly D(int day) => new(2026, 12, day);

    /// <summary>Ô của kỳ thử: mỗi ngày (thứ Hai đến Chủ nhật) một mã cho cả hai buổi.</summary>
    private static string?[] Week(params string?[] days) => [.. days.SelectMany(d => new[] { d, d })];

    private static BonusComputation Compute(BonusProfile profile, params string?[][] sheets) =>
        Compute(profile, NoHolidays, sheets);

    private static BonusComputation Compute(BonusProfile profile, AttendanceCalendar calendar, params string?[][] sheets) =>
        IncomeBonusCalculator.Compute(From, To, [.. sheets.Select(c => new BonusTimesheetCells(Guid.NewGuid(), c))], profile, Catalog, calendar);

    private static BonusProfile Profile(decimal rate = 1m, DateOnly? hired = null, DateOnly? left = null) => new(rate, hired, left);

    // ----- Tính tự động -----

    [Fact]
    public void Compute_WorkedWholePeriod_ProfileRate_NoExcludedDays_NoNote()
    {
        Assert.Equal(
            new BonusComputation(1m, 0m, null, false, null, null),
            Compute(BonusProfile.Default, Week("X", "X", "X", "X", "X", null, null)));
        Assert.Equal(
            new BonusComputation(0.7m, 0m, null, false, null, null),
            Compute(Profile(0.7m), Week("X", "X", "X", "X", "X", null, null)));
    }

    [Fact]
    public void Compute_NotCountedSymbols_HalfDays_AnyDay_NoteInCatalogOrder()
    {
        var cells = Week("NKL", "O", "X", "O", "X", "NKL", null);
        cells[4] = "X"; // thứ Tư: sáng X, chiều O
        cells[5] = "O";
        cells[8] = "H1"; // thứ Sáu sáng: đi học không làm việc

        var result = Compute(BonusProfile.Default, cells);

        // NKL: thứ Hai, thứ Bảy (cuối tuần vẫn tính, như cột "Tổng ngày công không tính TNTT") = 4 buổi; O: thứ Ba 2 buổi, thứ Tư
        // chiều, thứ Năm 2 buổi = 5 buổi; H1: thứ Sáu sáng.
        Assert.Equal(5m, result.ExcludedDays);
        Assert.Equal(1m, result.Rate);
        Assert.False(result.FullPeriod);
        Assert.Equal("Đi học KHÔNG tham gia công tác 0,5 ngày; Nghỉ không hưởng lương 2 ngày; Nghỉ ốm hưởng BHXH (bản thân ốm) 2,5 ngày", result.Note);
    }

    [Fact]
    public void Compute_FullPeriodSymbolOnEveryWorkingHalf_SymbolRate_NoDaysExcluded()
    {
        var result = Compute(BonusProfile.Default, Week("TS", "TS", "TS", "TS", "TS", null, null));

        Assert.Equal(new BonusComputation(0.5m, 0m, "Nghỉ thai sản hưởng BHXH cả kỳ", true, null, null), result);

        // Cuối tuần cũng ghi thai sản, ngày lễ để trống: vẫn là nghỉ cả kỳ.
        var holiday = new AttendanceCalendar([D(8)]);
        Assert.True(Compute(BonusProfile.Default, holiday, Week("TS", null, "TS", "TS", "TS", "TS", "TS")).FullPeriod);
    }

    [Fact]
    public void Compute_FullPeriod_LowestSymbolRate_CappedByProfileRate_NamesInOrder()
    {
        var symbols = AttendanceSymbol.CreateDefaults(Now).ToList();
        var ds = symbols.Single(s => s.Code == "DS");
        ds.SetFullPeriodBonusRate(0.3m, Now);
        var catalog = new AttendanceSymbolCatalog(symbols);

        var mixed = IncomeBonusCalculator.Compute(
            From, To, [new(Guid.NewGuid(), Week("TS", "TS", "DS", "DS", "H1", null, null))], BonusProfile.Default, catalog, NoHolidays);
        Assert.Equal(0.3m, mixed.Rate);
        Assert.Equal("Nghỉ thai sản hưởng BHXH, Nghỉ dưỡng sức hưởng BHXH, Đi học KHÔNG tham gia công tác cả kỳ", mixed.Note);

        // Bác sĩ hợp đồng mức 0,4: không cao hơn mức của hồ sơ.
        Assert.Equal(0.4m, Compute(Profile(0.4m), Week("TS", "TS", "TS", "TS", "TS", null, null)).Rate);
    }

    [Fact]
    public void Compute_FullPeriodSymbol_NotEveryWorkingHalf_CountsDaysInstead()
    {
        var cells = Week("TS", "TS", "TS", "TS", "TS", null, null);
        cells[9] = "X"; // thứ Sáu chiều đi làm

        var result = Compute(BonusProfile.Default, cells);

        Assert.False(result.FullPeriod);
        Assert.Equal((1m, 4.5m), (result.Rate, result.ExcludedDays));
        Assert.Equal("Nghỉ thai sản hưởng BHXH 4,5 ngày", result.Note);

        // Ô trống một buổi làm việc, ký hiệu không có mức nghỉ cả kỳ (ốm): không phải nghỉ cả kỳ.
        var blank = Week("TS", "TS", "TS", "TS", "TS", null, null);
        blank[0] = null;
        Assert.False(Compute(BonusProfile.Default, blank).FullPeriod);
        Assert.False(Compute(BonusProfile.Default, Week("O", "O", "O", "O", "O", null, null)).FullPeriod);
        Assert.Equal(5m, Compute(BonusProfile.Default, Week("O", "O", "O", "O", "O", null, null)).ExcludedDays);
    }

    [Fact]
    public void Compute_HiredInPeriod_WorkingDaysBefore_NotCounted_NoteAndNoFullPeriod()
    {
        var result = Compute(Profile(hired: D(9)), Week(null, "NKL", "TS", "TS", "TS", null, null));

        // Thứ Hai (2 buổi) trước ngày vào làm, thứ Ba ghi NKL (không cộng lại), thai sản thứ Tư–Sáu (6 buổi) nhưng không trọn kỳ.
        Assert.Equal(5m, result.ExcludedDays);
        Assert.False(result.FullPeriod);
        Assert.Equal(D(9), result.HiredOn);
        Assert.Null(result.LeftOn);
        Assert.Equal("Nghỉ không hưởng lương 1 ngày; Nghỉ thai sản hưởng BHXH 3 ngày; Mới vào làm từ 09/12/2026", result.Note);

        // Ngày vào làm đã là ngày làm việc: chỉ trừ hai ngày trước đó.
        Assert.Equal(2m, Compute(Profile(hired: D(9)), Week("X", "X", "X", "X", "X", null, null)).ExcludedDays);

        // Vào làm từ ngày đầu kỳ trở về trước: không phải mới vào làm.
        Assert.Null(Compute(Profile(hired: From), Week("X", "X", "X", "X", "X", null, null)).HiredOn);
    }

    [Fact]
    public void Compute_LeftInPeriod_WorkingDaysFromLeaveDay_NotCounted_WeekendAndHolidayFree()
    {
        var holiday = new AttendanceCalendar([D(11)]);
        var result = Compute(Profile(0.7m, left: D(10)), holiday, Week("X", "X", "X", null, null, null, null));

        // Từ thứ Năm 10/12: thứ Năm 2 buổi; thứ Sáu là ngày lễ giả lập, cuối tuần: không tính.
        Assert.Equal(new BonusComputation(0.7m, 1m, "Nghỉ việc từ 10/12/2026", false, null, D(10)), result);

        // Nghỉ việc từ đúng ngày cuối kỳ (Chủ nhật): vẫn là nghỉ việc trong kỳ, không trọn kỳ nên thai sản tính theo ngày.
        Assert.Equal(
            new BonusComputation(1m, 5m, "Nghỉ thai sản hưởng BHXH 5 ngày; Nghỉ việc từ 13/12/2026", false, null, To),
            Compute(Profile(left: To), Week("TS", "TS", "TS", "TS", "TS", null, null)));

        // Nghỉ việc sau cuối kỳ: không ghi, không trừ.
        Assert.Equal(
            new BonusComputation(1m, 0m, null, false, null, null),
            Compute(Profile(left: To.AddDays(1)), Week("X", "X", "X", "X", "X", null, null)));
    }

    [Fact]
    public void EffectiveTermination_RehiredAfterLeaving_Ignored_ListedOnlyIfLeftAfterPeriodStart()
    {
        Assert.Equal(D(10), IncomeBonusCalculator.EffectiveTermination(Profile(hired: D(1), left: D(10))));
        Assert.Null(IncomeBonusCalculator.EffectiveTermination(Profile(hired: D(10), left: D(10))));
        Assert.Null(IncomeBonusCalculator.EffectiveTermination(Profile(hired: D(12), left: D(1))));
        Assert.Equal(D(10), IncomeBonusCalculator.EffectiveTermination(Profile(left: D(10))));

        Assert.True(IncomeBonusCalculator.IsListed(BonusProfile.Default, From));
        Assert.True(IncomeBonusCalculator.IsListed(Profile(left: From.AddDays(1)), From));
        Assert.False(IncomeBonusCalculator.IsListed(Profile(left: From), From));
        Assert.False(IncomeBonusCalculator.IsListed(Profile(left: From.AddDays(-30)), From));
        Assert.True(IncomeBonusCalculator.IsListed(Profile(hired: From.AddDays(-5), left: From.AddDays(-30)), From));

        // Đã vào làm lại: ngày nghỉ việc cũ không trừ ngày.
        Assert.Equal(0m, Compute(Profile(hired: D(1), left: D(1).AddDays(-60)), Week("X", "X", "X", "X", "X", null, null)).ExcludedDays);
    }

    [Fact]
    public void Compute_SeveralTimesheets_NotCountedOnAnySheetWins_NotCountedTwice()
    {
        var shown = Week("X", "X", "CK", "CK", "CK", null, null);
        var other = Week("NKL", "CK", "X", "NKL", "X", null, null);
        shown[0] = "NKL"; // thứ Hai sáng NKL ở cả hai bảng

        var result = Compute(BonusProfile.Default, shown, other);

        // Thứ Hai: sáng NKL (cả hai bảng, tính một lần), chiều NKL (bảng sau); thứ Năm NKL (bảng sau).
        Assert.Equal(2m, result.ExcludedDays);
        Assert.Equal("Nghỉ không hưởng lương 2 ngày", result.Note);
    }

    [Fact]
    public void Compute_TwoSheets_FullPeriodNeedsEveryWorkingHalf_AcrossSheets()
    {
        var before = Week("TS", "TS", "CK", "CK", "CK", null, null);
        var after = Week("CK", "CK", "TS", "TS", "TS", null, null);

        Assert.True(Compute(BonusProfile.Default, before, after).FullPeriod);
        Assert.False(Compute(BonusProfile.Default, before).FullPeriod);
    }

    [Fact]
    public void Compute_ShortCells_Unknown_Codes_TreatedBlank_InvalidPeriodRejected()
    {
        var result = IncomeBonusCalculator.Compute(
            From, To, [new(Guid.NewGuid(), ["NKL", "??"])], BonusProfile.Default, Catalog, NoHolidays);
        Assert.Equal(0.5m, result.ExcludedDays);

        var exception = Assert.Throws<DomainException>(() =>
            IncomeBonusCalculator.Compute(To, From, [], BonusProfile.Default, Catalog, NoHolidays));
        Assert.Equal("Kỳ chấm công không hợp lệ.", exception.Message);
    }

    [Fact]
    public void Number_VietnameseDecimal_NoTrailingZeros()
    {
        Assert.Equal("1", IncomeBonus.Number(1m));
        Assert.Equal("0,7", IncomeBonus.Number(0.70m));
        Assert.Equal("1,5", IncomeBonus.Number(1.5m));
        Assert.Equal("0,25", IncomeBonus.Number(0.25m));
    }

    [Theory]
    [InlineData("-0.1")]
    [InlineData("1.01")]
    [InlineData("0.705")]
    public void EnsureRate_OutOfRangeOrTooPrecise_Rejected(string value)
    {
        var rate = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        var exception = Assert.Throws<DomainException>(() => IncomeBonus.EnsureRate(rate, "Mức hưởng"));
        Assert.Equal("Mức hưởng từ 0 đến 1, tối đa 2 chữ số thập phân (ví dụ 1; 0,7; 0,5).", exception.Message);
    }

    // ----- Nhóm -----

    [Fact]
    public void Group_Create_TrimsName_DistinctDepartments_Active()
    {
        var ward = Guid.NewGuid();
        var lab = Guid.NewGuid();

        var group = BonusGroup.Create("  Khối lâm sàng (giả lập) ", BonusPage.Th2, 20, [ward, lab, ward], Now);

        Assert.Equal(("Khối lâm sàng (giả lập)", BonusPage.Th2, 20, true), (group.Name, group.Page, group.SortOrder, group.IsActive));
        Assert.Equal([ward, lab], group.DepartmentIds);
        Assert.All(group.Departments, d => Assert.Equal(group.Id, d.GroupId));
    }

    [Fact]
    public void Group_Update_ReplacesDepartments_KeepsExisting_SetsActive()
    {
        var ward = Guid.NewGuid();
        var lab = Guid.NewGuid();
        var pharmacy = Guid.NewGuid();
        var group = BonusGroup.Create("Khối cận lâm sàng (giả lập)", BonusPage.Th1, 10, [ward, lab], Now);
        var kept = group.Departments.Single(d => d.DepartmentId == lab);

        group.Update("Khối cận lâm sàng, dược (giả lập)", BonusPage.Th1, 11, false, [lab, pharmacy], Now.AddHours(1));

        Assert.Equal([lab, pharmacy], group.DepartmentIds);
        Assert.Same(kept, group.Departments[0]);
        Assert.Equal(("Khối cận lâm sàng, dược (giả lập)", 11, false), (group.Name, group.SortOrder, group.IsActive));
        Assert.Equal(Now.AddHours(1), group.UpdatedAtUtc);
    }

    [Fact]
    public void Group_InvalidInput_Rejected()
    {
        Assert.Equal("Nhập tên nhóm.", Assert.Throws<DomainException>(() => BonusGroup.Create("  ", BonusPage.Th1, 0, null, Now)).Message);
        Assert.Equal(
            "Tên nhóm tối đa 200 ký tự.",
            Assert.Throws<DomainException>(() => BonusGroup.Create(new string('a', 201), BonusPage.Th1, 0, null, Now)).Message);
        Assert.Equal(
            "Chọn trang TH1 hoặc TH2.",
            Assert.Throws<DomainException>(() => BonusGroup.Create("Nhóm (giả lập)", (BonusPage)3, 0, null, Now)).Message);
        Assert.Equal(
            "Thứ tự từ 0 đến 9999.",
            Assert.Throws<DomainException>(() => BonusGroup.Create("Nhóm (giả lập)", BonusPage.Th1, -1, null, Now)).Message);
        Assert.Equal(
            "Thứ tự từ 0 đến 9999.",
            Assert.Throws<DomainException>(() => BonusGroup.Create("Nhóm (giả lập)", BonusPage.Th1, 10000, null, Now)).Message);
        Assert.Equal(
            "Khoa/phòng không hợp lệ.",
            Assert.Throws<DomainException>(() => BonusGroup.Create("Nhóm (giả lập)", BonusPage.Th1, 0, [Guid.Empty], Now)).Message);
        Assert.Equal(
            "Mỗi nhóm tối đa 500 khoa/phòng.",
            Assert.Throws<DomainException>(() =>
                BonusGroup.Create("Nhóm (giả lập)", BonusPage.Th1, 0, Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()), Now)).Message);
        Assert.Equal(9999, BonusGroup.Create("Nhóm (giả lập)", BonusPage.Th1, 9999, null, Now).SortOrder);
    }

    // ----- Bảng tháng -----

    private static BonusRowDraft Draft(
        Guid userId,
        decimal rate = 1m,
        decimal excluded = 0m,
        string? note = null,
        string name = "Nhân viên (giả lập)",
        BonusPage page = BonusPage.Th1) =>
        new(userId, Guid.NewGuid(), "Khoa Nội (giả lập)", name, "NV-01", "TC-01", null, "Khối lâm sàng (giả lập)", page, 10,
            new BonusComputation(rate, excluded, note, false, null, null));

    private static BonusSheet Sheet(params BonusRowDraft[] drafts) => BonusSheet.Create(2026, 12, D(1), D(30), drafts, Hr, Now);

    [Fact]
    public void Sheet_Create_RowsInOrder_AutoValues_Draft()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        var sheet = Sheet(Draft(a, 0.7m, 1.5m, "Nghỉ ốm 1,5 ngày"), Draft(b));

        Assert.Equal(BonusSheetStatus.Draft, sheet.Status);
        Assert.True(sheet.IsEditable);
        Assert.Equal(30, sheet.PeriodDays);
        Assert.Equal(("Phòng TCCB (giả lập)", Now), (sheet.BuiltByName, sheet.BuiltAtUtc));
        Assert.Equal([a, b], sheet.Rows.Select(r => r.UserId));
        Assert.Equal([1, 2], sheet.Rows.Select(r => r.SortOrder));
        var row = sheet.Rows[0];
        Assert.Equal((0.7m, 0.7m, 1.5m, 1.5m), (row.Rate, row.AutoRate, row.ExcludedDays, row.AutoExcludedDays));
        Assert.Equal(("Nghỉ ốm 1,5 ngày", "Nghỉ ốm 1,5 ngày", false), (row.Note, row.AutoNote, row.NoteEdited));
        Assert.Null(row.RateNote);
        Assert.Null(row.ExcludedReason);
        Assert.Equal(sheet.Id, row.SheetId);
    }

    [Fact]
    public void Sheet_Create_InvalidMonthOrRows_Rejected()
    {
        var user = Guid.NewGuid();
        Assert.Equal(
            "Tháng chấm công không hợp lệ.",
            Assert.Throws<DomainException>(() => BonusSheet.Create(2026, 13, D(1), D(30), [], Hr, Now)).Message);
        Assert.Equal(
            "Tháng chấm công không hợp lệ.",
            Assert.Throws<DomainException>(() => BonusSheet.Create(2026, 12, D(30), D(1), [], Hr, Now)).Message);
        Assert.Equal(
            "Mỗi người chỉ một dòng trên bảng thu nhập tăng thêm.",
            Assert.Throws<DomainException>(() => Sheet(Draft(user), Draft(user))).Message);
        Assert.Equal(
            "Dòng của bảng thu nhập tăng thêm không hợp lệ.",
            Assert.Throws<DomainException>(() => Sheet(Draft(Guid.Empty))).Message);
        Assert.Equal(
            "Dòng của bảng thu nhập tăng thêm không hợp lệ.",
            Assert.Throws<DomainException>(() => Sheet(Draft(user, page: (BonusPage)9))).Message);
        Assert.Equal(
            "Mức hưởng từ 0 đến 1, tối đa 2 chữ số thập phân (ví dụ 1; 0,7; 0,5).",
            Assert.Throws<DomainException>(() => Sheet(Draft(user, rate: 1.2m))).Message);
    }

    [Fact]
    public void EditRow_RateOrExcludedDaysDifferentFromAuto_NeedsReason()
    {
        var user = Guid.NewGuid();
        var sheet = Sheet(Draft(user, 1m, 2m, "Nghỉ không hưởng lương 2 ngày"));
        var id = sheet.Rows[0].Id;

        Assert.Equal(
            BonusRow.RateNoteRequiredMessage,
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 0.5m, "  ", 2m, null, null, Hr, Now)).Message);
        Assert.Equal(
            BonusRow.ExcludedReasonRequiredMessage,
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, 3m, null, null, Hr, Now)).Message);
        Assert.Equal(
            "Số ngày không tính TNTT từ 0 đến 30, theo nửa ngày (ví dụ 1,5).",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, 1.3m, "Sửa (giả lập)", null, Hr, Now)).Message);
        Assert.Equal(
            "Số ngày không tính TNTT từ 0 đến 30, theo nửa ngày (ví dụ 1,5).",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, 1.25m, "Sửa (giả lập)", null, Hr, Now)).Message);
        Assert.Equal(
            "Số ngày không tính TNTT từ 0 đến 30, theo nửa ngày (ví dụ 1,5).",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, 30.5m, "Sửa (giả lập)", null, Hr, Now)).Message);
        Assert.Equal(
            "Số ngày không tính TNTT từ 0 đến 30, theo nửa ngày (ví dụ 1,5).",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, -0.5m, "Sửa (giả lập)", null, Hr, Now)).Message);
        Assert.Equal(
            "Mức hưởng từ 0 đến 1, tối đa 2 chữ số thập phân (ví dụ 1; 0,7; 0,5).",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1.5m, "Lý do (giả lập)", 2m, null, null, Hr, Now)).Message);
        Assert.Equal(
            "Ghi chú tối đa 500 ký tự.",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, 2m, null, new string('a', 501), Hr, Now)).Message);
        Assert.Equal(
            "Lý do đổi mức hưởng tối đa 500 ký tự.",
            Assert.Throws<DomainException>(() => sheet.EditRow(id, 0.5m, new string('a', 501), 2m, null, null, Hr, Now)).Message);
        Assert.Equal(
            "Không tìm thấy dòng của bảng thu nhập tăng thêm.",
            Assert.Throws<DomainException>(() => sheet.EditRow(Guid.NewGuid(), 1m, null, 2m, null, null, Hr, Now)).Message);

        var row = sheet.EditRow(id, 0.5m, " Thai sản cả kỳ (giả lập) ", 0m, "Không trừ khi hưởng 50% (giả lập)", "Ghi chú mới", Hr, Now.AddHours(1));

        Assert.Equal((0.5m, "Thai sản cả kỳ (giả lập)"), (row.Rate, row.RateNote));
        Assert.Equal((0m, "Không trừ khi hưởng 50% (giả lập)"), (row.ExcludedDays, row.ExcludedReason));
        Assert.Equal(("Ghi chú mới", true), (row.Note, row.NoteEdited));
        Assert.Equal(("Phòng TCCB (giả lập)", Now.AddHours(1)), (row.EditedByName, row.EditedAtUtc));
        Assert.Equal(Now.AddHours(1), sheet.UpdatedAtUtc);
    }

    [Fact]
    public void EditRow_BackToAutoValues_DropsReasons_NoteEqualToAuto_NotEdited()
    {
        var sheet = Sheet(Draft(Guid.NewGuid(), 1m, 2m, "Nghỉ không hưởng lương 2 ngày"));
        var id = sheet.Rows[0].Id;
        sheet.EditRow(id, 0.5m, "Lý do (giả lập)", 1m, "Lý do (giả lập)", "Khác", Hr, Now);

        var row = sheet.EditRow(id, 1m, "Lý do cũ", 2m, "Lý do cũ", " Nghỉ không hưởng lương 2 ngày ", Hr, Now);

        Assert.Null(row.RateNote);
        Assert.Null(row.ExcludedReason);
        Assert.False(row.NoteEdited);
        Assert.Equal("Nghỉ không hưởng lương 2 ngày", row.Note);

        // Xóa trống ghi chú tự ghi: là đã sửa ghi chú (lập lại vẫn để trống).
        Assert.True(sheet.EditRow(id, 1m, null, 2m, null, "  ", Hr, Now).NoteEdited);
        Assert.Null(sheet.Rows[0].Note);
    }

    [Fact]
    public void Rebuild_KeepsManualValues_RefreshesAuto_DropsAndAddsPeople_ReordersRows()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var sheet = Sheet(Draft(a, 1m, 2m, "Cũ"), Draft(b, 1m, 0m));
        var rowA = sheet.Rows[0];
        sheet.EditRow(rowA.Id, 0.5m, "Thai sản (giả lập)", 0m, "Không trừ (giả lập)", "Ghi chú tay", Hr, Now);

        sheet.Rebuild([Draft(c, 1m, 1m, "Mới", name: "Người mới (giả lập)"), Draft(a, 0.7m, 3m, "Tự ghi mới", name: "Tên mới (giả lập)")], Hr, Now.AddDays(1));

        Assert.Equal([c, a], sheet.Rows.Select(r => r.UserId));
        Assert.Equal([1, 2], sheet.Rows.Select(r => r.SortOrder));
        Assert.Same(rowA, sheet.Rows[1]);
        Assert.Equal((0.5m, 0.7m, "Thai sản (giả lập)"), (rowA.Rate, rowA.AutoRate, rowA.RateNote));
        Assert.Equal((0m, 3m, "Không trừ (giả lập)"), (rowA.ExcludedDays, rowA.AutoExcludedDays, rowA.ExcludedReason));
        Assert.Equal(("Ghi chú tay", "Tự ghi mới", true), (rowA.Note, rowA.AutoNote, rowA.NoteEdited));
        Assert.Equal("Tên mới (giả lập)", rowA.FullName);
        Assert.Equal(Now.AddDays(1), sheet.BuiltAtUtc);

        // Dòng chưa sửa tay theo số tự tính mới.
        var rowC = sheet.Rows[0];
        Assert.Equal((1m, 1m, "Mới"), (rowC.Rate, rowC.ExcludedDays, rowC.Note));
    }

    [Fact]
    public void Lock_BlocksEditAndRebuild_UnlockNeedsReason()
    {
        var sheet = Sheet(Draft(Guid.NewGuid()));
        var id = sheet.Rows[0].Id;

        Assert.Equal("Bảng thu nhập tăng thêm chưa chốt.", Assert.Throws<DomainException>(() => sheet.Unlock(Hr, "Lý do", Now)).Message);
        sheet.Lock(Hr, Now.AddHours(1));

        Assert.Equal(BonusSheetStatus.Locked, sheet.Status);
        Assert.False(sheet.IsEditable);
        Assert.Equal(("Phòng TCCB (giả lập)", Now.AddHours(1)), (sheet.LockedByName, sheet.LockedAtUtc));
        Assert.Equal(BonusSheet.LockedMessage, Assert.Throws<DomainException>(() => sheet.EditRow(id, 1m, null, 0m, null, null, Hr, Now)).Message);
        Assert.Equal(BonusSheet.LockedMessage, Assert.Throws<DomainException>(() => sheet.Rebuild([Draft(Guid.NewGuid())], Hr, Now)).Message);
        Assert.Equal(BonusSheet.LockedMessage, Assert.Throws<DomainException>(() => sheet.Lock(Hr, Now)).Message);
        Assert.Equal("Ghi lý do mở chốt.", Assert.Throws<DomainException>(() => sheet.Unlock(Hr, "   ", Now)).Message);
        Assert.Equal(
            "Lý do mở chốt tối đa 500 ký tự.",
            Assert.Throws<DomainException>(() => sheet.Unlock(Hr, new string('a', 501), Now)).Message);

        sheet.Unlock(Hr, " Sửa mức hưởng (giả lập) ", Now.AddHours(2));

        Assert.True(sheet.IsEditable);
        Assert.Equal(("Sửa mức hưởng (giả lập)", Now.AddHours(2)), (sheet.UnlockReason, sheet.UnlockedAtUtc));
        sheet.EditRow(id, 1m, null, 0m, null, "Sửa sau khi mở chốt", Hr, Now.AddHours(3));
        Assert.Equal("Sửa sau khi mở chốt", sheet.Rows[0].Note);
    }

    [Fact]
    public void Sheet_LongNames_Truncated()
    {
        var sheet = BonusSheet.Create(
            2026, 12, D(1), D(30), [Draft(Guid.NewGuid(), name: new string('b', 250))], new AttendanceActor(Guid.NewGuid(), new string('a', 250)), Now);

        Assert.Equal(200, sheet.CreatedByName.Length);
        Assert.Equal(200, sheet.Rows[0].FullName.Length);
    }

    // ----- Hồ sơ -----

    [Fact]
    public void Profile_UpdateBonus_NormalizesCode_SetsFields()
    {
        var profile = EmployeeProfile.Create(Guid.NewGuid(), Now);
        Assert.Equal(1m, profile.BonusRate);
        var group = Guid.NewGuid();

        profile.UpdateBonus(" tc-0001 ", 0.7m, D(20), group, D(3), Now.AddHours(1));

        Assert.Equal(("TC-0001", 0.7m, D(20), group), (profile.FinanceCode, profile.BonusRate, profile.TerminationDate, profile.BonusGroupId));
        Assert.Equal(Now.AddHours(1), profile.UpdatedAtUtc);

        profile.UpdateBonus("  ", 1m, null, null, D(3), Now);
        Assert.Equal(((string?)null, 1m, (DateOnly?)null, (Guid?)null), (profile.FinanceCode, profile.BonusRate, profile.TerminationDate, profile.BonusGroupId));
    }

    [Fact]
    public void Profile_UpdateBonus_InvalidInput_Rejected()
    {
        var profile = EmployeeProfile.Create(Guid.NewGuid(), Now);
        profile.Update("NV-01", null, null, D(1), 12, LeaveTrack.Staff, D(3), Now);

        Assert.Equal(
            EmployeeProfile.FinanceCodeInvalidMessage,
            Assert.Throws<DomainException>(() => profile.UpdateBonus("TC 01", 1m, null, null, D(3), Now)).Message);
        Assert.Equal(
            EmployeeProfile.FinanceCodeInvalidMessage,
            Assert.Throws<DomainException>(() => profile.UpdateBonus("MÃ01", 1m, null, null, D(3), Now)).Message);
        Assert.Equal(
            EmployeeProfile.FinanceCodeInvalidMessage,
            Assert.Throws<DomainException>(() => profile.UpdateBonus(new string('A', 21), 1m, null, null, D(3), Now)).Message);
        Assert.Equal(
            "Mức hưởng từ 0 đến 1, tối đa 2 chữ số thập phân (ví dụ 1; 0,7; 0,5).",
            Assert.Throws<DomainException>(() => profile.UpdateBonus(null, 1.1m, null, null, D(3), Now)).Message);
        Assert.Equal(
            EmployeeProfile.TerminationBeforeHireMessage,
            Assert.Throws<DomainException>(() => profile.UpdateBonus(null, 1m, D(1), null, D(3), Now)).Message);
        Assert.Equal(
            "Ngày nghỉ việc không hợp lệ.",
            Assert.Throws<DomainException>(() => profile.UpdateBonus(null, 1m, D(3).AddYears(1).AddDays(1), null, D(3), Now)).Message);
        Assert.Equal(
            "Ngày nghỉ việc không hợp lệ.",
            Assert.Throws<DomainException>(() => profile.UpdateBonus(null, 1m, new DateOnly(1949, 12, 31), null, D(3), Now)).Message);
        Assert.Equal(
            "Nhóm thu nhập tăng thêm không hợp lệ.",
            Assert.Throws<DomainException>(() => profile.UpdateBonus(null, 1m, null, Guid.Empty, D(3), Now)).Message);
        Assert.Null(profile.FinanceCode);

        profile.UpdateBonus(null, 0m, D(2), null, D(3), Now);
        Assert.Equal((0m, D(2)), (profile.BonusRate, profile.TerminationDate));
    }

    [Fact]
    public void Profile_SetFinanceCode_And_FinanceCodeOf()
    {
        var profile = EmployeeProfile.Create(Guid.NewGuid(), Now);
        profile.SetFinanceCode("ab.12/3_x", Now.AddMinutes(5));

        Assert.Equal("AB.12/3_X", profile.FinanceCode);
        Assert.Equal(Now.AddMinutes(5), profile.UpdatedAtUtc);
        Assert.Null(EmployeeProfile.FinanceCodeOf(" "));
        Assert.Null(EmployeeProfile.FinanceCodeOf(null));
        Assert.Throws<DomainException>(() => EmployeeProfile.FinanceCodeOf("-AB"));
    }

    // ----- Ký hiệu -----

    [Fact]
    public void Symbol_Defaults_HalfRateForMaternityConvalescenceStudy()
    {
        var symbols = AttendanceSymbol.CreateDefaults(Now);

        Assert.Equal(
            ["H1", "TS", "DS"],
            symbols.Where(s => s.FullPeriodBonusRate is not null).Select(s => s.Code));
        Assert.All(symbols.Where(s => s.FullPeriodBonusRate is not null), s => Assert.Equal(0.5m, s.FullPeriodBonusRate));
        Assert.Equal(
            ["H1", "NKL", "O", "CO", "TS", "DS", "KT"],
            symbols.Where(s => s.NotCountedForBonus).Select(s => s.Code));
    }

    [Fact]
    public void Symbol_FullPeriodRate_OnlyNotCountedCategories_ClearedWhenCategoryChanges()
    {
        var unpaid = AttendanceSymbol.Create("NKL2", "Nghỉ không lương (giả lập)", AttendanceCategory.UnpaidLeave, false, null, AttendanceDayKind.Any, 500, Now);
        unpaid.SetFullPeriodBonusRate(0.25m, Now.AddHours(1));
        Assert.Equal((0.25m, Now.AddHours(1)), (unpaid.FullPeriodBonusRate, unpaid.UpdatedAtUtc));

        Assert.Equal(
            "Mức hưởng khi nghỉ cả kỳ từ 0 đến 1, tối đa 2 chữ số thập phân (ví dụ 1; 0,7; 0,5).",
            Assert.Throws<DomainException>(() => unpaid.SetFullPeriodBonusRate(2m, Now)).Message);

        unpaid.Update("Nghỉ không lương (giả lập)", AttendanceCategory.PaidOther, false, null, AttendanceDayKind.Any, 500, true, Now);
        Assert.Null(unpaid.FullPeriodBonusRate);
        Assert.Equal(
            AttendanceSymbol.FullPeriodRateCategoryMessage,
            Assert.Throws<DomainException>(() => unpaid.SetFullPeriodBonusRate(0.5m, Now)).Message);
        unpaid.SetFullPeriodBonusRate(null, Now);

        Assert.Throws<DomainException>(() =>
            AttendanceSymbol.Create("XX", "Làm (giả lập)", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Any, 1, Now, fullPeriodBonusRate: 0.5m));
    }
}
