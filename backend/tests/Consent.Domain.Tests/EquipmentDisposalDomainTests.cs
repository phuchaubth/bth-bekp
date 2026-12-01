using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Hồ sơ thanh lý thiết bị CNTT (quyết định 70, phần 70d; QĐ-03): lập hồ sơ khóa tài sản (Chờ thanh lý), ghi nhận tháo ổ lưu trữ, lãnh
/// đạo duyệt theo quyết định, không duyệt hoặc hủy thì tài sản về trạng thái trước, ghi giảm chặn khi còn ổ chưa ghi nhận. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentDisposalDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly RepairActor It = new(Guid.NewGuid(), "Phòng CNTT (giả lập)");
    private static readonly RepairActor Technician = new(Guid.NewGuid(), "Kỹ thuật viên (giả lập)");
    private static readonly RepairActor Director = new(Guid.NewGuid(), "Lãnh đạo (giả lập)");

    private static Asset NewAsset(string code, AssetStatus status = AssetStatus.Broken, decimal cost = 10_000_000, Guid? department = null)
    {
        var manual = Asset.ManualStatuses.Contains(status) ? status : AssetStatus.InUse;
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", Guid.NewGuid(), null, null, $"SN-{code}", department ?? Ward, null, null, null, null, cost, null, null, null, null),
            manual,
            AssetConfiguration.Empty,
            Now);
        if (status != manual)
        {
            asset.SetStatus(status, Now);
        }

        return asset;
    }

    private static DisposalCase Create(params DisposalAsset[] assets) =>
        DisposalCase.Create("TL-2026-000001", assets, "Hỏng không sửa được, hết khấu hao (giả lập)", It, Now);

    private static DiskRemoval Stored(string serial = "WD-0001") => new(serial, " Kỹ thuật viên (giả lập) ", new DateOnly(2026, 12, 2), null, DiskHandling.Stored, null, null);

    private static DisposalCompletion Sold => new(DisposalMethod.Sale, new DateOnly(2026, 12, 10), " Công ty thu mua (giả lập) ", 1_500_000.4m, null);

    [Fact]
    public void Create_LocksAssets_KeepsPreviousStatus()
    {
        var pc = NewAsset("PC-02", AssetStatus.Broken, 12_000_000);
        var printer = NewAsset("MIN-01", AssetStatus.InUse, 6_000_000);

        var disposal = Create(new DisposalAsset(pc, true), new DisposalAsset(printer, false));

        Assert.Equal((DisposalStatus.PendingApproval, 18_000_000m), (disposal.Status, disposal.TotalCost));
        Assert.True(disposal.IsActive);
        Assert.Equal(["MIN-01", "PC-02"], disposal.Items.Select(i => i.AssetCode));
        Assert.Equal([AssetStatus.InUse, AssetStatus.Broken], disposal.Items.Select(i => i.PreviousStatus));
        Assert.Equal((AssetStatus.PendingDisposal, AssetStatus.PendingDisposal), (pc.Status, printer.Status));
        Assert.Equal(("PC-02", true), (disposal.MissingDiskRecords.Single().AssetCode, disposal.Items[1].HasStorage));
        Assert.Equal("Lập hồ sơ thanh lý 2 tài sản: Hỏng không sửa được, hết khấu hao (giả lập)", Assert.Single(disposal.Entries).Text);
    }

    [Fact]
    public void Create_RejectsAssetsThatCannotBeDisposed()
    {
        var ok = NewAsset("PC-01");
        Assert.Throws<DomainException>(() => Create());
        Assert.Throws<DomainException>(() => Create(new DisposalAsset(ok, true), new DisposalAsset(ok, true)));
        foreach (var status in new[] { AssetStatus.UnderRepair, AssetStatus.PendingDisposal, AssetStatus.Disposed })
        {
            var asset = NewAsset($"PC-{status}".ToUpperInvariant(), status);
            var error = Assert.Throws<DomainException>(() => Create(new DisposalAsset(ok, true), new DisposalAsset(asset, true)));
            Assert.Contains(asset.Code, error.Message, StringComparison.Ordinal);
            Assert.Equal(AssetStatus.Broken, ok.Status);
        }

        Assert.Equal("Nhập lý do thanh lý.", Assert.Throws<DomainException>(() => DisposalCase.Create("TL-1", [new DisposalAsset(ok, true)], " ", It, Now)).Message);
        Assert.Equal(AssetStatus.Broken, ok.Status);
        Assert.Throws<DomainException>(() => DisposalCase.Create("TL-1", [.. Enumerable.Range(1, DisposalCase.MaxAssets + 1).Select(i => new DisposalAsset(NewAsset($"X-{i}"), false))], "Lý do", It, Now));
    }

    [Fact]
    public void RecordDisk_ValidatesAndDestroyedNeedsMinutes()
    {
        var pc = NewAsset("PC-01");
        var printer = NewAsset("MIN-01");
        var disposal = Create(new DisposalAsset(pc, true), new DisposalAsset(printer, false));

        Assert.Equal("Tài sản MIN-01 không thuộc loại có ổ lưu trữ.", Assert.Throws<DomainException>(() => disposal.RecordDisk(printer.Id, Stored(), Technician, Now)).Message);
        Assert.Throws<DomainException>(() => disposal.RecordDisk(Guid.NewGuid(), Stored(), Technician, Now));
        Assert.Equal("Nhập serial ổ lưu trữ.", Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, Stored(" "), Technician, Now)).Message);
        Assert.Equal("Nhập ngày tháo ổ.", Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, Stored() with { RemovedOn = null }, Technician, Now)).Message);
        Assert.Equal("Nhập người tháo ổ.", Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, Stored() with { RemovedBy = null }, Technician, Now)).Message);
        var destroyed = Stored() with { Handling = DiskHandling.Destroyed };
        Assert.Equal("Nhập ngày hủy ổ.", Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, destroyed, Technician, Now)).Message);
        Assert.Equal("Ngày hủy ổ không được trước ngày tháo.", Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, destroyed with { DestroyedOn = new DateOnly(2026, 12, 1) }, Technician, Now)).Message);
        Assert.Equal("Nhập số biên bản hủy ổ.", Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, destroyed with { DestroyedOn = new DateOnly(2026, 12, 3) }, Technician, Now)).Message);
        Assert.False(disposal.Items.Single(i => i.AssetId == pc.Id).DiskRecorded);

        var item = disposal.RecordDisk(pc.Id, Stored(), Technician, Now);
        Assert.Equal(("WD-0001", "Kỹ thuật viên (giả lập)", DisposalItem.DefaultStoragePlace, DiskHandling.Stored), (item.DiskSerial, item.DiskRemovedBy, item.DiskStoragePlace, item.DiskHandling));
        Assert.Empty(disposal.MissingDiskRecords);
        Assert.Equal(
            "Tháo ổ lưu trữ của PC-01 (serial WD-0001), người tháo Kỹ thuật viên (giả lập), ngày 02/12/2026, lưu tại Kho Phòng CNTT.",
            disposal.Entries[^1].Text);

        disposal.RecordDisk(pc.Id, destroyed with { DestroyedOn = new DateOnly(2026, 12, 3), DestructionMinutes = "BB-01/2026" }, Technician, Now);
        Assert.Equal((DiskHandling.Destroyed, "BB-01/2026"), (item.DiskHandling, item.DestructionMinutes));
        Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, Stored(), Technician, Now));
    }

    [Fact]
    public void Approve_NeedsDecision_CreatorCannotApprove_ThenComplete()
    {
        var pc = NewAsset("PC-01");
        var printer = NewAsset("MIN-01", AssetStatus.InUse);
        var disposal = Create(new DisposalAsset(pc, true), new DisposalAsset(printer, false));
        Assert.Throws<DomainException>(() => disposal.Complete(Sold, [pc, printer], It, Now));

        Assert.Equal("Người lập hồ sơ không tự duyệt hồ sơ của mình.", Assert.Throws<DomainException>(() => disposal.Approve("12/QĐ-BV", new DateOnly(2026, 12, 5), It, Now)).Message);
        Assert.Equal("Nhập số quyết định.", Assert.Throws<DomainException>(() => disposal.Approve(" ", new DateOnly(2026, 12, 5), Director, Now)).Message);
        Assert.Equal("Nhập ngày quyết định.", Assert.Throws<DomainException>(() => disposal.Approve("12/QĐ-BV", null, Director, Now)).Message);
        disposal.Approve(" 12/QĐ-BV ", new DateOnly(2026, 12, 5), Director, Now.AddHours(1));
        Assert.Equal((DisposalStatus.Approved, "12/QĐ-BV", "Lãnh đạo (giả lập)"), (disposal.Status, disposal.DecisionNumber, disposal.ApprovedByName));
        Assert.Equal("Duyệt thanh lý theo quyết định số 12/QĐ-BV ngày 05/12/2026.", disposal.Entries[^1].Text);
        Assert.Throws<DomainException>(() => disposal.Approve("13", new DateOnly(2026, 12, 5), Director, Now));

        var noDisk = Assert.Throws<DomainException>(() => disposal.Complete(Sold, [pc, printer], It, Now));
        Assert.Equal("Chưa ghi nhận tháo ổ lưu trữ của PC-01: ghi nhận tháo ổ trước khi ghi giảm (QĐ-03).", noDisk.Message);
        disposal.RecordDisk(pc.Id, Stored(), Technician, Now);
        Assert.Throws<DomainException>(() => disposal.Complete(Sold with { DisposedOn = null }, [pc, printer], It, Now));
        Assert.Throws<DomainException>(() => disposal.Complete(Sold with { Proceeds = -1 }, [pc, printer], It, Now));
        Assert.Throws<DomainException>(() => disposal.Complete(Sold, [pc], It, Now));
        Assert.Equal((AssetStatus.PendingDisposal, AssetStatus.PendingDisposal), (pc.Status, printer.Status));

        disposal.Complete(Sold, [pc, printer], It, Now.AddDays(9));

        Assert.Equal((DisposalStatus.Completed, DisposalMethod.Sale, 1_500_000m, "Công ty thu mua (giả lập)"), (disposal.Status, disposal.Method, disposal.Proceeds, disposal.Recipient));
        Assert.False(disposal.IsActive);
        Assert.Equal((AssetStatus.Disposed, AssetStatus.Disposed), (pc.Status, printer.Status));
        Assert.Equal("Thanh lý, ghi giảm: bán ngày 10/12/2026, Công ty thu mua (giả lập).", disposal.Entries[^1].Text);
        Assert.Throws<DomainException>(() => disposal.Cancel("Hủy", [pc, printer], It, Now));

        // Sau khi ghi giảm vẫn ghi được hủy vật lý ổ đang lưu kho; không ghi lại lưu kho.
        Assert.Throws<DomainException>(() => disposal.RecordDisk(pc.Id, Stored("WD-0002"), Technician, Now));
        disposal.RecordDisk(pc.Id, Stored() with { Handling = DiskHandling.Destroyed, DestroyedOn = new DateOnly(2026, 12, 20), DestructionMinutes = "BB-02/2026" }, Technician, Now);
        Assert.Equal(DiskHandling.Destroyed, disposal.Items.Single(i => i.AssetId == pc.Id).DiskHandling);
    }

    [Fact]
    public void RejectAndCancel_RestorePreviousStatus()
    {
        var pc = NewAsset("PC-01", AssetStatus.Broken);
        var spare = NewAsset("PC-02", AssetStatus.InStock);
        var rejected = Create(new DisposalAsset(pc, true), new DisposalAsset(spare, true));
        Assert.Throws<DomainException>(() => rejected.Reject(" ", [pc, spare], Director, Now));
        Assert.Throws<DomainException>(() => rejected.Reject("Còn dùng được", [pc, spare], It, Now));

        rejected.Reject("Còn dùng được", [pc, spare], Director, Now.AddHours(2));

        Assert.Equal((DisposalStatus.Rejected, "Còn dùng được"), (rejected.Status, rejected.CloseReason));
        Assert.Equal((AssetStatus.Broken, AssetStatus.InStock), (pc.Status, spare.Status));
        Assert.Throws<DomainException>(() => rejected.RecordDisk(pc.Id, Stored(), Technician, Now));

        var cancelled = Create(new DisposalAsset(pc, true));
        cancelled.Approve("12/QĐ-BV", new DateOnly(2026, 12, 5), Director, Now);
        pc.SetStatus(AssetStatus.Broken, Now);
        Assert.StartsWith("Tài sản PC-01 không còn", Assert.Throws<DomainException>(() => cancelled.Cancel("Lập nhầm", [pc], It, Now)).Message, StringComparison.Ordinal);
        pc.SetStatus(AssetStatus.PendingDisposal, Now);
        Assert.Equal("Nhập lý do hủy.", Assert.Throws<DomainException>(() => cancelled.Cancel(null, [pc], It, Now)).Message);
        cancelled.Cancel("Lập nhầm", [pc], It, Now);
        Assert.Equal((DisposalStatus.Cancelled, AssetStatus.Broken), (cancelled.Status, pc.Status));
        Assert.Equal("Hủy hồ sơ: Lập nhầm", cancelled.Entries[^1].Text);
    }

    [Fact]
    public void Labels_CoverEveryValue()
    {
        Assert.All(Enum.GetValues<DisposalStatus>(), s => Assert.NotEqual(s.ToString(), DisposalLabels.Status(s)));
        Assert.All(Enum.GetValues<DisposalMethod>(), m => Assert.NotEqual(m.ToString(), DisposalLabels.Method(m)));
        Assert.All(Enum.GetValues<DiskHandling>(), h => Assert.NotEqual(h.ToString(), DisposalLabels.Handling(h)));
    }
}
