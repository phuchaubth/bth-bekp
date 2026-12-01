using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Đợt kiểm kê thiết bị CNTT (quyết định 70, phần 70c; SRS 4.9): chốt danh sách sổ sách lúc lập đợt, ghi nhận (quét lại thì cập nhật),
/// tài sản thừa, đối chiếu khớp, thiếu, thừa, sai vị trí, sai tình trạng, khóa sổ. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentInventoryDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(7));
    private static readonly RepairActor Technician = new(Guid.NewGuid(), "Kỹ thuật viên CNTT Demo");
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly Guid Surgery = Guid.NewGuid();

    /// <summary>Tài sản ở trạng thái bất kỳ (đang sửa, chờ thanh lý do nghiệp vụ đặt sau khi lập hồ sơ).</summary>
    private static Asset NewAsset(string code, Guid? department, AssetStatus status = AssetStatus.InUse)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", Guid.NewGuid(), null, null, null, department, "Phòng 1", null, null, null, 0, null, null, null, null),
            Asset.ManualStatuses.Contains(status) ? status : AssetStatus.InUse,
            AssetConfiguration.Empty,
            Now);
        asset.SetStatus(status, Now);
        return asset;
    }

    private static InventoryFinding At(Guid? department, InventoryCondition condition = InventoryCondition.Good) => new(department, condition, false, null);

    [Fact]
    public void Open_SnapshotsBookRecords_SortedByCode()
    {
        var pc = NewAsset("PC-02", Ward);
        var printer = NewAsset("MIN-01", Ward, AssetStatus.Broken);

        var audit = InventoryAudit.Open(" Kiểm kê cuối năm ", "Khoa Nội tổng hợp", null, [pc, printer], Technician, Now);

        Assert.Equal(("Kiểm kê cuối năm", InventoryStatus.Open), (audit.Name, audit.Status));
        Assert.Equal(
            [("MIN-01", Ward, AssetStatus.Broken, "Phòng 1"), ("PC-02", Ward, AssetStatus.InUse, "Phòng 1")],
            audit.Lines.Select(l => (l.Code!, l.BookDepartmentId!.Value, l.BookStatus!.Value, l.BookLocation!)));
        Assert.All(audit.Lines, l => Assert.Equal(InventoryResult.Pending, audit.ResultOf(l)));
        Assert.Throws<DomainException>(() => InventoryAudit.Open("Đợt", "Khoa", null, [], Technician, Now));
        Assert.Throws<DomainException>(() => InventoryAudit.Open(" ", "Khoa", null, [pc], Technician, Now));
    }

    [Fact]
    public void Record_UpdatesOnRescan_AndAddsUnlistedAsExtra()
    {
        var pc = NewAsset("PC-02", Ward);
        var outside = NewAsset("PC-09", Surgery);
        var audit = InventoryAudit.Open("Đợt", "Khoa Nội", null, [pc], Technician, Now);

        var first = audit.Record(pc, At(Ward), Technician, Now);
        Assert.False(first.Again);
        Assert.Equal(InventoryResult.Matched, audit.ResultOf(first.Line));

        var again = audit.Record(pc, new InventoryFinding(Surgery, InventoryCondition.Broken, true, " Rơi vỡ "), Technician, Now.AddMinutes(5));
        Assert.True(again.Again);
        Assert.Same(first.Line, again.Line);
        Assert.Equal((InventoryResult.WrongLocation, true, true, "Rơi vỡ"), (audit.ResultOf(again.Line), again.Line.WrongCondition, again.Line.NeedsRelabel, again.Line.Note));

        var extra = audit.Record(outside, At(Ward), Technician, Now);
        Assert.Equal((false, InventoryResult.Extra), (extra.Line.Listed, audit.ResultOf(extra.Line)));
        Assert.Equal(2, audit.Lines.Count);
    }

    [Theory]
    [InlineData(AssetStatus.InUse, InventoryCondition.Broken, true)]
    [InlineData(AssetStatus.UnderRepair, InventoryCondition.Broken, false)]
    [InlineData(AssetStatus.PendingDisposal, InventoryCondition.Broken, false)]
    [InlineData(AssetStatus.Broken, InventoryCondition.Good, true)]
    [InlineData(AssetStatus.InStock, InventoryCondition.Good, false)]
    [InlineData(AssetStatus.InUse, InventoryCondition.Unused, true)]
    [InlineData(AssetStatus.InStock, InventoryCondition.Unused, false)]
    public void WrongCondition_ComparesWithBookStatus(AssetStatus book, InventoryCondition found, bool wrong)
    {
        var asset = NewAsset("PC-02", Ward, book);
        var audit = InventoryAudit.Open("Đợt", "Khoa Nội", null, [asset], Technician, Now);

        var line = audit.Record(asset, At(Ward, found), Technician, Now).Line;

        Assert.Equal(wrong, line.WrongCondition);
        Assert.Equal(wrong ? InventoryResult.WrongCondition : InventoryResult.Matched, audit.ResultOf(line));
    }

    [Fact]
    public void Close_TurnsPendingIntoMissing_AndLocksRecording()
    {
        var pc = NewAsset("PC-02", Ward);
        var printer = NewAsset("MIN-01", null, AssetStatus.InStock);
        var audit = InventoryAudit.Open("Đợt", "Toàn viện", null, [pc, printer], Technician, Now);
        audit.Record(printer, At(null), Technician, Now);
        var unknown = audit.RecordUnknown(" ", "Máy in cũ không tem (giả lập)", At(Ward, InventoryCondition.Unused), Technician, Now);
        Assert.Throws<DomainException>(() => audit.RecordUnknown("X1", "  ", At(Ward), Technician, Now));

        audit.Close(new RepairActor(Guid.NewGuid(), "Phòng CNTT Demo"), Now.AddHours(2));

        Assert.Equal((InventoryStatus.Closed, "Phòng CNTT Demo"), (audit.Status, audit.ClosedByName));
        Assert.Equal(InventoryResult.Missing, audit.ResultOf(audit.LineFor(pc.Id)!));
        Assert.Equal(InventoryResult.Matched, audit.ResultOf(audit.LineFor(printer.Id)!));
        Assert.Equal((InventoryResult.Extra, (Guid?)null, (string?)null), (audit.ResultOf(unknown), unknown.AssetId, unknown.Code));
        Assert.Throws<DomainException>(() => audit.Record(pc, At(Ward), Technician, Now));
        Assert.Throws<DomainException>(() => audit.Close(Technician, Now));
    }
}
