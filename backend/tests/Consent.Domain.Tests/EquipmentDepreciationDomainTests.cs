using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91): công thức tính một năm, danh mục mặc định theo Phụ lục I, bộ
/// quy định theo năm áp dụng, kỳ hao mòn năm (chốt, mở chốt có lý do), thay đổi nguyên giá. Số liệu giả lập, tính tay theo thông tư.
/// </summary>
public sealed class EquipmentDepreciationDomainTests
{
    private const DepreciationTransitionMethod Remaining = DepreciationTransitionMethod.RemainingValueOverRemainingYears;

    private static DepreciationInput Input(
        int year, int start, int life, decimal? rate, decimal cost, decimal prior, DepreciationPrevious? previous = null,
        DepreciationTransitionMethod method = Remaining, bool changedBeforeExpiry = false) =>
        new(year, start, life, rate, cost, prior, "MM3", previous, method, changedBeforeExpiry);

    /// <summary>Tính lần lượt các năm, năm sau lấy dòng năm trước (cùng bộ quy định).</summary>
    private static List<DepreciationOutcome> Run(int fromYear, int count, int start, int life, decimal? rate, decimal cost, decimal prior, bool firstHasPrevious = false)
    {
        var results = new List<DepreciationOutcome>();
        DepreciationPrevious? previous = firstHasPrevious ? new DepreciationPrevious(cost, life, "MM3", 0, DepreciationBasis.Missing) : null;
        for (var year = fromYear; year < fromYear + count; year++)
        {
            var outcome = DepreciationCalculator.Compute(Input(year, start, life, rate, cost, prior, previous));
            results.Add(outcome);
            prior += outcome.Amount;
            previous = new DepreciationPrevious(cost, life, "MM3", outcome.AnnualAmount, outcome.Basis);
        }

        return results;
    }

    [Fact]
    public void NewAsset_CostTimesRate_FinalYearTakesTheRemainder_TotalEqualsCost()
    {
        // Máy vi tính mua 2026, nguyên giá 21.000.000, 7 năm, 14,29%: mỗi năm 3.000.900; năm thứ 7 là phần còn lại 2.994.600.
        var years = Run(2026, 8, 2026, 7, 14.29m, 21_000_000m, 0);

        Assert.All(years.Take(6), y => Assert.Equal((3_000_900m, DepreciationBasis.Rate), (y.Amount, y.Basis)));
        Assert.Equal((2_994_600m, DepreciationBasis.FinalYear), (years[6].Amount, years[6].Basis));
        Assert.Equal((0m, DepreciationBasis.FullyDepreciated), (years[7].Amount, years[7].Basis));
        Assert.Equal(21_000_000m, years.Sum(y => y.Amount));
    }

    [Fact]
    public void AssetOnBooksBefore2026_UsesRemainingValueOverRemainingYears_AndKeepsThatAmount()
    {
        // Mua 2022 (trước đây 5 năm), nguyên giá 20.000.000, lũy kế đến 31/12/2025 là 16.000.000. Theo quy định mới 7 năm: đã dùng 4 năm,
        // còn 3 năm; mức hằng năm = 4.000.000 ÷ 3 = 1.333.333; năm cuối 1.333.334.
        var years = Run(2026, 4, 2022, 7, 14.29m, 20_000_000m, 16_000_000m);

        Assert.Equal((1_333_333m, 1_333_333m, DepreciationBasis.Transition), (years[0].AnnualAmount, years[0].Amount, years[0].Basis));
        Assert.Equal((1_333_333m, DepreciationBasis.Transition), (years[1].Amount, years[1].Basis));
        Assert.Equal((1_333_334m, DepreciationBasis.FinalYear), (years[2].Amount, years[2].Basis));
        Assert.Equal(0m, years[3].Amount);
    }

    [Fact]
    public void TransitionMethodCostTimesRate_UsesTheRateOnCost()
    {
        var outcome = DepreciationCalculator.Compute(
            Input(2026, 2022, 7, 14.29m, 20_000_000m, 8_000_000m, method: DepreciationTransitionMethod.CostTimesRate));

        Assert.Equal((2_858_000m, DepreciationBasis.Rate), (outcome.Amount, outcome.Basis));
    }

    [Fact]
    public void ExpiredWithRemainingValue_TakesItAllInTheYear_FullyDepreciatedTakesNothing()
    {
        // Mua 2018, 7 năm: đến 2026 đã hết thời gian sử dụng mà còn 1.000.000: năm 2026 tính hết (khoản 1 Điều 18).
        var expired = DepreciationCalculator.Compute(Input(2026, 2018, 7, 14.29m, 10_000_000m, 9_000_000m));
        var done = DepreciationCalculator.Compute(Input(2026, 2018, 7, 14.29m, 10_000_000m, 10_000_000m));

        Assert.Equal((1_000_000m, DepreciationBasis.Expired), (expired.Amount, expired.Basis));
        Assert.Equal((0m, DepreciationBasis.FullyDepreciated), (done.Amount, done.Basis));
    }

    [Fact]
    public void CostIncreasedBeforeExpiry_UsesNewCostTimesRate_UntilRemainingValueIsNotAboveTheAnnualAmount()
    {
        // Mua 2026, 20.000.000, 5 năm, 20%: 4.000.000/năm. Năm 2028 lắp thêm bộ phận 5.000.000 → nguyên giá 25.000.000, lũy kế 8.000.000.
        // Từ 2028: 25.000.000 × 20% = 5.000.000/năm (khoản 7 Điều 14); 2030 là năm thứ 5 nhưng còn 7.000.000 > 5.000.000 nên tính tiếp
        // 5.000.000, năm 2031 tính 2.000.000 còn lại (điểm d.1 khoản 1 Điều 13).
        var previous = new DepreciationPrevious(20_000_000m, 5, "MM3", 4_000_000m, DepreciationBasis.Rate);
        decimal prior = 8_000_000m;
        var amounts = new List<(decimal Amount, DepreciationBasis Basis)>();
        for (var year = 2028; year <= 2032; year++)
        {
            var outcome = DepreciationCalculator.Compute(Input(year, 2026, 5, 20m, 25_000_000m, prior, previous, changedBeforeExpiry: true));
            amounts.Add((outcome.Amount, outcome.Basis));
            prior += outcome.Amount;
            previous = new DepreciationPrevious(25_000_000m, 5, "MM3", outcome.AnnualAmount, outcome.Basis);
        }

        Assert.Equal(
            [(5_000_000m, DepreciationBasis.Rate), (5_000_000m, DepreciationBasis.Rate), (5_000_000m, DepreciationBasis.Rate), (2_000_000m, DepreciationBasis.Expired), (0m, DepreciationBasis.FullyDepreciated)],
            amounts);
    }

    [Fact]
    public void CostIncreasedAfterExpiry_TakesTheIncreaseInTheYearOfChange()
    {
        // Đã tính đủ hao mòn 10.000.000 (mua 2020, 5 năm); năm 2027 lắp thêm 3.000.000: năm 2027 tính 3.000.000 (điểm b khoản 7 Điều 14).
        var outcome = DepreciationCalculator.Compute(
            Input(2027, 2020, 5, 20m, 13_000_000m, 10_000_000m, new DepreciationPrevious(10_000_000m, 5, "MM3", 0, DepreciationBasis.FullyDepreciated)));

        Assert.Equal((3_000_000m, DepreciationBasis.Expired), (outcome.Amount, outcome.Basis));
    }

    [Fact]
    public void OwnLifeWithoutRate_DividesCostByLife_AndNeverExceedsRemainingValue()
    {
        var own = DepreciationCalculator.Compute(Input(2026, 2026, 3, null, 30_000_001m, 0));
        var capped = DepreciationCalculator.Compute(Input(2027, 2026, 5, 20m, 20_000_000m, 19_000_000m, new DepreciationPrevious(20_000_000m, 5, "MM3", 4_000_000m, DepreciationBasis.Rate)));

        Assert.Equal(10_000_000m, own.Amount);
        Assert.Equal((1_000_000m, DepreciationBasis.FinalYear), (capped.Amount, capped.Basis));
        Assert.Throws<ArgumentOutOfRangeException>(() => DepreciationCalculator.Compute(Input(2026, 2026, 0, null, 1, 0)));
    }

    [Fact]
    public void Defaults_MatchAppendixI()
    {
        var categories = DepreciationDefaults.Categories;
        (string Code, int? Life, decimal? Rate)[] expected =
        [
            ("N1", 80, 1.25m), ("N2", 80, 1.25m), ("N3", 50, 2m), ("N4", 25, 4m), ("N5", 15, 6.67m),
            ("VKT1", 20, 5m), ("VKT2", 10, 10m), ("OTO", 15, 6.67m), ("PTVT", 10, 10m),
            ("MM1", 10, 10m), ("MM2", 8, 12.5m), ("MM3", 7, 14.29m), ("MM4", null, null), ("MM5", 5, 20m), ("HHK", 8, 12.5m),
            ("VH-PM", 5, 20m), ("VH-K", 5, 20m),
        ];

        Assert.Equal(expected, categories.Select(c => (c.Code, c.LifeYears, c.RatePercent)));
        Assert.Equal(categories.Select(c => c.SortOrder).Order(), categories.Select(c => c.SortOrder));
        var regulation = DepreciationRegulation.Create(DepreciationDefaults.Regulation, DateTimeOffset.UnixEpoch);
        Assert.Equal((2026, 10_000_000m, 1, Remaining), (regulation.AppliesFromYear, regulation.MinCost, regulation.MinLifeYears, regulation.TransitionMethod));
        foreach (var details in categories)
        {
            var category = DepreciationCategory.Create(regulation.Id, details);
            Assert.Equal(details.RatePercent, category.RatePercent);
            if (details.LifeYears is { } life)
            {
                Assert.Equal(DepreciationCategory.DefaultRate(life), details.RatePercent);
            }
        }
    }

    [Fact]
    public void Regulation_ForYear_PicksLatestNotAfter_AndValidates()
    {
        var now = DateTimeOffset.UnixEpoch;
        var first = DepreciationRegulation.Create(DepreciationDefaults.Regulation, now);
        var second = DepreciationRegulation.Create(DepreciationDefaults.Regulation with { Name = "Quy định mới (giả lập)", AppliesFromYear = 2029 }, now);

        Assert.Null(DepreciationRegulation.For([first, second], 2025));
        Assert.Same(first, DepreciationRegulation.For([second, first], 2026));
        Assert.Same(first, DepreciationRegulation.For([second, first], 2028));
        Assert.Same(second, DepreciationRegulation.For([first, second], 2029));
        Assert.Throws<DomainException>(() => DepreciationRegulation.Create(DepreciationDefaults.Regulation with { Name = " " }, now));
        Assert.Throws<DomainException>(() => DepreciationRegulation.Create(DepreciationDefaults.Regulation with { AppliesFromYear = 1999 }, now));
        Assert.Throws<DomainException>(() => DepreciationRegulation.Create(DepreciationDefaults.Regulation with { MinCost = -1 }, now));
        Assert.Throws<DomainException>(() => DepreciationRegulation.Create(DepreciationDefaults.Regulation with { MinCost = 10.5m }, now));
        Assert.Throws<DomainException>(() => DepreciationRegulation.Create(DepreciationDefaults.Regulation with { MinLifeYears = 11 }, now));
    }

    [Fact]
    public void Category_Validates_AndDefaultsTheRate()
    {
        var id = Guid.NewGuid();
        var auto = DepreciationCategory.Create(id, new("tb-01", "Thiết bị (giả lập)", "Máy móc, thiết bị", 6, null, 5));

        Assert.Equal(("TB-01", 16.67m), (auto.Code, auto.RatePercent));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A B", "Tên", "Nhóm", 5, null, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "", "Nhóm", 5, null, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "Tên", "", 5, null, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "Tên", "Nhóm", 0, null, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "Tên", "Nhóm", 101, null, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "Tên", "Nhóm", 5, 0m, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "Tên", "Nhóm", 5, 20.123m, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(id, new("A", "Tên", "Nhóm", null, 20m, 0)));
        Assert.Throws<DomainException>(() => DepreciationCategory.Create(Guid.Empty, new("A", "Tên", "Nhóm", 5, null, 0)));
    }

    [Fact]
    public void Period_CloseReopen_RequiresReason_AndBlocksRecomputeWhenClosed()
    {
        var now = DateTimeOffset.UnixEpoch;
        var regulation = DepreciationRegulation.Create(DepreciationDefaults.Regulation, now);
        var actor = new RepairActor(Guid.NewGuid(), "Kế toán (giả lập)");
        var period = DepreciationPeriod.Create(2026, regulation, 3, actor, now);

        Assert.Equal(("Thông tư 141/2025/TT-BTC (141/2025/TT-BTC)", 3, DepreciationPeriodStatus.Draft), (period.RegulationName, period.ToolCount, period.Status));
        Assert.Throws<DomainException>(() => period.Reopen("Chưa chốt", actor, now));
        period.Close(actor, now.AddDays(1));
        Assert.True(period.IsClosed);
        Assert.Throws<DomainException>(() => period.Close(actor, now));
        Assert.Throws<DomainException>(() => period.MarkComputed(regulation, 0, actor, now));
        Assert.Throws<DomainException>(() => period.Reopen("  ", actor, now));
        period.Reopen("Nhập thiếu số dư đầu kỳ (giả lập)", actor, now.AddDays(2));
        Assert.Equal((DepreciationPeriodStatus.Draft, "Nhập thiếu số dư đầu kỳ (giả lập)", null), (period.Status, period.ReopenReason, period.ClosedByName));
        period.MarkComputed(regulation, 1, actor, now.AddDays(3));
        Assert.Equal(1, period.ToolCount);
        Assert.Throws<DomainException>(() => DepreciationPeriod.Create(1999, regulation, 0, actor, now));
    }

    [Fact]
    public void CostChange_And_Finance_Validate()
    {
        var now = DateTimeOffset.UnixEpoch;
        var today = new DateOnly(2026, 12, 15);
        var actor = new RepairActor(null, "Kế toán (giả lập)");
        var assetId = Guid.NewGuid();
        var change = AssetCostChange.Create(assetId, 20_000_000m, new(new DateOnly(2026, 6, 1), CostChangeReason.Dismantle, -5_000_000m, "BB-01", null), actor, today, now);

        Assert.Equal((20_000_000m, 15_000_000m), (change.CostBefore, change.CostAfter));
        Assert.Throws<DomainException>(() => AssetCostChange.Create(assetId, 1, new(today, CostChangeReason.AddPart, 0, null, null), actor, today, now));
        Assert.Throws<DomainException>(() => AssetCostChange.Create(assetId, 1, new(today, CostChangeReason.AddPart, 1.5m, null, null), actor, today, now));
        Assert.Throws<DomainException>(() => AssetCostChange.Create(assetId, 1, new(today.AddDays(1), CostChangeReason.AddPart, 1, null, null), actor, today, now));
        Assert.Throws<DomainException>(() => AssetCostChange.Create(assetId, 1_000m, new(today, CostChangeReason.Dismantle, -1_001m, null, null), actor, today, now));
        Assert.Throws<DomainException>(() => AssetCostChange.Create(assetId, 1, new(today, (CostChangeReason)99, 1, null, null), actor, today, now));

        var finance = AssetFinance.Create(assetId, new(AssetAccountingKind.Auto, " mm3 ", 6, 2022, 2025, 8_000_000m, null), now);
        Assert.Equal(("MM3", 6, 2022, 2025, 8_000_000m), (finance.CategoryCode, finance.LifeYears, finance.StartYear, finance.OpeningYear, finance.OpeningAccumulated));
        Assert.Throws<DomainException>(() => finance.Update(new(AssetAccountingKind.Auto, null, null, null, 2025, null, null), now));
        Assert.Throws<DomainException>(() => finance.Update(new(AssetAccountingKind.Auto, null, null, null, null, 1m, null), now));
        Assert.Throws<DomainException>(() => finance.Update(new(AssetAccountingKind.Auto, null, 0, null, null, null, null), now));
        Assert.Throws<DomainException>(() => finance.Update(new(AssetAccountingKind.Auto, null, null, null, 2025, -1m, null), now));
        Assert.Throws<DomainException>(() => finance.Update(new((AssetAccountingKind)9, null, null, null, null, null, null), now));
    }
}
