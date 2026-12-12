using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Kế hoạch và phiếu bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c; SRS 4.4): lịch đến hạn theo chu kỳ tháng tính từ ngày
/// bắt đầu, ngày kết thúc, kiểm tra kế hoạch, phiếu chép mục kiểm tra, hoàn thành phải ghi đủ kết quả (BR-PM-03), đúng hạn, bỏ qua có
/// lý do. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentMaintenanceDomainTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private static readonly RepairActor Technician = new(Guid.NewGuid(), "Kỹ thuật viên CNTT Demo");
    private static readonly Guid PcType = Guid.NewGuid();

    private static DateTimeOffset Local(int year, int month, int day) => new(year, month, day, 9, 0, 0, Vn);

    private static MaintenancePlanDetails Details(
        DateOnly start,
        int interval = 1,
        DateOnly? end = null,
        IReadOnlyList<string?>? items = null,
        string? name = "Vệ sinh máy tính hằng tháng") =>
        new(name, PcType, null, interval, start, end, 7, items ?? ["Vệ sinh bụi, quạt", " Quét virus ", "", null], IsActive: true);

    private static Asset NewAsset() =>
        Asset.Create(
            "PC-NOI-2026-00001",
            new AssetDetails("Máy tính điều dưỡng (giả lập)", PcType, null, null, null, Guid.NewGuid(), null, null, null, null, 0, null, null, null, null),
            AssetStatus.InUse,
            AssetConfiguration.Empty,
            Local(2026, 11, 1));

    private static MaintenanceOrder NewOrder(DateOnly due) =>
        MaintenanceOrder.Generate("BT-2026-000001", MaintenancePlan.Create(Details(due), Local(2026, 11, 1)), NewAsset(), due, Local(2026, 11, 25));

    [Fact]
    public void Plan_TrimsItems_AndSchedulesFromStartDate_KeepingMonthEnd()
    {
        var plan = MaintenancePlan.Create(Details(new DateOnly(2027, 1, 31)), Local(2026, 12, 1));

        Assert.Equal(["Vệ sinh bụi, quạt", "Quét virus"], plan.Items);
        // Luôn cộng tháng từ ngày bắt đầu: 31/01 → 28/02 → 31/03 (không trôi về 28 hằng tháng).
        Assert.Equal(new DateOnly(2027, 2, 28), plan.DueDate(1));
        Assert.Equal(new DateOnly(2027, 3, 31), plan.DueDate(2));
        Assert.Equal(new DateOnly(2027, 1, 31), plan.NextDueAfter(new DateOnly(2026, 12, 1)));
        Assert.Equal(new DateOnly(2027, 3, 31), plan.NextDueAfter(new DateOnly(2027, 2, 28)));
        Assert.Equal(new DateOnly(2027, 2, 28), plan.NextDueAfter(new DateOnly(2027, 2, 27)));
    }

    [Theory]
    [InlineData(3, "2027-05-15", "2027-07-01")]
    [InlineData(3, "2027-07-01", "2027-10-01")]
    [InlineData(12, "2030-06-30", "2031-01-01")]
    [InlineData(1, "2026-12-31", "2027-01-01")]
    public void NextDueAfter_JumpsToTheNextPeriod(int interval, string after, string expected)
    {
        var plan = MaintenancePlan.Create(Details(new DateOnly(2027, 1, 1), interval), Local(2026, 12, 1));

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), plan.NextDueAfter(DateOnly.Parse(after, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void NextDueAfter_StopsAtEndDate()
    {
        var plan = MaintenancePlan.Create(Details(new DateOnly(2027, 1, 1), interval: 3, end: new DateOnly(2027, 6, 30)), Local(2026, 12, 1));

        Assert.Equal(new DateOnly(2027, 4, 1), plan.NextDueAfter(new DateOnly(2027, 1, 1)));
        Assert.Null(plan.NextDueAfter(new DateOnly(2027, 4, 1)));
    }

    [Fact]
    public void Plan_RejectsBadValues()
    {
        var start = new DateOnly(2027, 1, 1);
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, interval: 0), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, interval: 61), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, end: new DateOnly(2026, 12, 31)), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, items: [" ", null]), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, items: ["Quét virus", "quét virus"]), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, items: [.. Enumerable.Range(1, 31).Select(i => $"Mục {i}")]), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, items: ["Dòng 1\nDòng 2"]), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Details(start, name: "  "), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(
            new MaintenancePlanDetails("Kế hoạch", PcType, null, 1, start, null, 61, ["Vệ sinh"], true), Local(2026, 12, 1)));
    }

    [Fact]
    public void Order_CopiesPlanItems_AndCompletesOnlyWithEveryResult()
    {
        var order = NewOrder(new DateOnly(2026, 12, 1));

        Assert.Equal(MaintenanceStatus.Open, order.Status);
        Assert.Equal([(1, "Vệ sinh bụi, quạt"), (2, "Quét virus")], order.Items.Select(i => (i.Position, i.Text)));
        Assert.True(order.IsOverdue(new DateOnly(2026, 12, 2)));
        Assert.False(order.IsOverdue(new DateOnly(2026, 12, 1)));

        var missing = Assert.Throws<DomainException>(() => order.Complete(
            [new MaintenanceItemInput(MaintenanceItemResult.Pass, null), new MaintenanceItemInput(null, null)],
            null, 0, Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1)));
        Assert.Contains("mục 2: Quét virus", missing.Message, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => order.Complete(
            [new MaintenanceItemInput(MaintenanceItemResult.Pass, null)], null, 0, Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1)));
        Assert.Throws<DomainException>(() => order.Complete(
            [new MaintenanceItemInput(MaintenanceItemResult.Pass, null), new MaintenanceItemInput(MaintenanceItemResult.Pass, null)],
            null, 1001, Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1)));
        Assert.Equal(MaintenanceStatus.Open, order.Status);
        Assert.All(order.Items, i => Assert.Null(i.Result));

        order.Complete(
            [new MaintenanceItemInput(MaintenanceItemResult.Pass, null), new MaintenanceItemInput(MaintenanceItemResult.Fail, " Có mã độc ")],
            " Đã cách ly ", 1.255m, Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1));

        Assert.Equal(MaintenanceStatus.Done, order.Status);
        Assert.True(order.DoneOnTime);
        Assert.Equal(1, order.FailedCount);
        Assert.Equal("Có mã độc", order.Items[1].Note);
        Assert.Equal("Đã cách ly", order.Note);
        Assert.Equal(1.26m, order.LaborHours);
        Assert.Equal(("Kỹ thuật viên CNTT Demo", new DateOnly(2026, 12, 1)), (order.ClosedByName, order.ClosedOn));
        Assert.Throws<DomainException>(() => order.Skip("Không có mặt", Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1)));
    }

    [Fact]
    public void Order_DoneAfterDueDate_IsNotOnTime_AndLinksRepairOnlyWithFailures()
    {
        var order = NewOrder(new DateOnly(2026, 12, 1));
        Assert.Throws<DomainException>(() => order.LinkRepair(Guid.NewGuid(), "SC-2026-000001", Local(2026, 12, 1)));

        order.Complete(
            [new MaintenanceItemInput(MaintenanceItemResult.Pass, null), new MaintenanceItemInput(MaintenanceItemResult.Pass, null)],
            null, 0, Technician, new DateOnly(2026, 12, 2), Local(2026, 12, 2));

        Assert.False(order.DoneOnTime);
        Assert.Throws<DomainException>(() => order.LinkRepair(Guid.NewGuid(), "SC-2026-000001", Local(2026, 12, 2)));
    }

    [Fact]
    public void Order_SkipNeedsReason_AndCountsAsNotDone()
    {
        var order = NewOrder(new DateOnly(2026, 12, 1));

        Assert.Throws<DomainException>(() => order.Skip("  ", Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1)));
        order.Skip("Máy đã chuyển về kho", Technician, new DateOnly(2026, 12, 1), Local(2026, 12, 1));

        Assert.Equal((MaintenanceStatus.Skipped, "Máy đã chuyển về kho"), (order.Status, order.SkipReason));
        Assert.False(order.DoneOnTime);
        Assert.False(order.IsOverdue(new DateOnly(2027, 1, 1)));
    }
}
