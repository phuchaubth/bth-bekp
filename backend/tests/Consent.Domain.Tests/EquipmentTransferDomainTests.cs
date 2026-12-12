using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Phiếu điều chuyển thiết bị CNTT (quyết định 70, phần 70d; QĐ-02): cấp duyệt theo nơi đi, người lập và tổng nguyên giá; người lập không
/// tự duyệt, mỗi người một cấp; từ chối, hủy; chặn tài sản không điều chuyển được; bàn giao chuyển tài sản. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentTransferDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ward = Guid.NewGuid();
    private static readonly Guid Surgery = Guid.NewGuid();
    private static readonly RepairActor Creator = new(Guid.NewGuid(), "Phòng CNTT (giả lập)");
    private static readonly RepairActor Head = new(Guid.NewGuid(), "Trưởng khoa Nội (giả lập)");
    private static readonly RepairActor It = new(Guid.NewGuid(), "Cán bộ CNTT 2 (giả lập)");
    private static readonly RepairActor Director = new(Guid.NewGuid(), "Lãnh đạo (giả lập)");
    private static readonly RepairActor Technician = new(Guid.NewGuid(), "Kỹ thuật viên (giả lập)");

    private static Asset NewAsset(string code, Guid? department, decimal cost = 10_000_000, AssetStatus status = AssetStatus.InUse, string? location = "Phòng 1")
    {
        var manual = Asset.ManualStatuses.Contains(status) ? status : department is null ? AssetStatus.InStock : AssetStatus.InUse;
        var asset = Asset.Create(
            code,
            new AssetDetails($"Thiết bị {code} (giả lập)", Guid.NewGuid(), null, null, $"SN-{code}", department, location, "Người cũ", null, null, cost, null, null, null, null),
            manual,
            AssetConfiguration.Empty,
            Now);
        if (status != manual)
        {
            asset.SetStatus(status, Now);
        }

        return asset;
    }

    private static TransferTicket Create(
        IReadOnlyCollection<Asset> assets,
        Guid? to,
        decimal threshold = 30_000_000,
        bool creatorIsSourceHead = false,
        RepairActor? by = null,
        string? reason = "Khoa Ngoại cần thêm máy (giả lập)") =>
        TransferTicket.Create("DC-2026-000001", assets, to, " Phòng hành chính ", " Điều dưỡng trưởng (giả lập) ", reason, new DateOnly(2026, 12, 5), threshold, creatorIsSourceHead, by ?? Creator, Now);

    private static bool CanDecide(TransferTicket ticket, RepairActor actor, bool head = false, bool manage = false, bool director = false, params Guid[] departments) =>
        ticket.CanDecide(actor.UserId, head, manage, director, departments);

    [Fact]
    public void Create_FromDepartment_NeedsSourceHeadThenIt_UnderThreshold()
    {
        var a = NewAsset("PC-02", Ward, 12_000_000);
        var b = NewAsset("PC-01", Ward, 17_999_999);

        var ticket = Create([a, b], Surgery);

        Assert.Equal(TransferStatus.PendingSourceHead, ticket.Status);
        Assert.Equal(TransferStep.SourceHead, ticket.CurrentStep);
        Assert.Equal([TransferStep.SourceHead, TransferStep.It], ticket.Steps);
        Assert.Equal((Ward, Surgery), (ticket.FromDepartmentId, ticket.ToDepartmentId));
        Assert.Equal(("Phòng hành chính", "Điều dưỡng trưởng (giả lập)"), (ticket.ToLocation, ticket.ReceiverName));
        Assert.Equal(29_999_999, ticket.TotalCost);
        Assert.False(ticket.NeedsDirector);
        Assert.True(ticket.IsActive);
        Assert.Equal(["PC-01", "PC-02"], ticket.Items.Select(i => i.AssetCode));
        Assert.All(ticket.Items, i => Assert.True(i.Active));
        Assert.Equal(("SN-PC-01", "Phòng 1", 17_999_999m), (ticket.Items[0].SerialNumber, ticket.Items[0].FromLocation, ticket.Items[0].Cost));
        var entry = Assert.Single(ticket.Entries);
        Assert.Equal((TransferEntryKind.Created, Creator.Name), (entry.Kind, entry.ActorName));
        Assert.Equal("Lập phiếu điều chuyển 2 tài sản: Khoa Ngoại cần thêm máy (giả lập)", entry.Text);
    }

    [Fact]
    public void Create_ThresholdReached_AddsDirector_AndWarehouseOrHeadCreatorSkipsSourceHead()
    {
        var atThreshold = Create([NewAsset("PC-01", Ward, 30_000_000)], Surgery);
        Assert.True(atThreshold.NeedsDirector);
        Assert.Equal([TransferStep.SourceHead, TransferStep.It, TransferStep.Director], atThreshold.Steps);

        var fromWarehouse = Create([NewAsset("PC-02", null, 5_000_000, AssetStatus.InStock)], Ward);
        Assert.Equal(TransferStatus.PendingIt, fromWarehouse.Status);
        Assert.Equal([TransferStep.It], fromWarehouse.Steps);
        Assert.Null(fromWarehouse.FromDepartmentId);

        var byHead = Create([NewAsset("PC-03", Ward)], null, creatorIsSourceHead: true, by: Head);
        Assert.Equal(TransferStatus.PendingIt, byHead.Status);
        Assert.False(byHead.NeedsSourceHead);
        Assert.Null(byHead.ToDepartmentId);
        Assert.EndsWith("(trưởng khoa đi lập phiếu, không cần duyệt cấp khoa)", byHead.Entries[0].Text, StringComparison.Ordinal);

        var alwaysDirector = Create([NewAsset("PC-04", Ward, 0)], Surgery, threshold: 0);
        Assert.True(alwaysDirector.NeedsDirector);
    }

    [Fact]
    public void Create_RejectsInvalidSelections()
    {
        var ward = NewAsset("PC-01", Ward);
        Assert.Throws<DomainException>(() => Create([], Surgery));
        Assert.Throws<DomainException>(() => Create([ward, ward], Surgery));
        Assert.Throws<DomainException>(() => Create([.. Enumerable.Range(1, TransferTicket.MaxAssets + 1).Select(i => NewAsset($"PC-{i:000}", Ward))], Surgery));
        var mixed = Assert.Throws<DomainException>(() => Create([ward, NewAsset("PC-02", Surgery)], null));
        Assert.StartsWith("Các tài sản phải cùng nơi đi", mixed.Message, StringComparison.Ordinal);
        Assert.Equal("Nơi đến phải khác nơi đi.", Assert.Throws<DomainException>(() => Create([ward], Ward)).Message);
        Assert.Equal("Nơi đến phải khác nơi đi.", Assert.Throws<DomainException>(() => Create([NewAsset("PC-03", null, status: AssetStatus.InStock)], null)).Message);
        Assert.Throws<DomainException>(() => Create([ward], Guid.Empty));
        Assert.Equal("Nhập lý do điều chuyển.", Assert.Throws<DomainException>(() => Create([ward], Surgery, reason: " ")).Message);
        Assert.Throws<DomainException>(() => Create([ward], Surgery, threshold: -1));

        var repairing = NewAsset("PC-04", Ward, status: AssetStatus.UnderRepair);
        Assert.Equal("Tài sản PC-04 đang sửa chữa: chỉ điều chuyển về kho thiết bị.", Assert.Throws<DomainException>(() => Create([repairing], Surgery)).Message);
        Assert.Equal(TransferStatus.PendingSourceHead, Create([repairing], null).Status);
        Assert.Contains("chờ thanh lý", Assert.Throws<DomainException>(() => Create([NewAsset("PC-05", Ward, status: AssetStatus.PendingDisposal)], Surgery)).Message, StringComparison.Ordinal);
        Assert.Contains("đã thanh lý", Assert.Throws<DomainException>(() => Create([NewAsset("PC-06", Ward, status: AssetStatus.Disposed)], Surgery)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Approve_GoesThroughEveryStep_OnePersonOneStep_CreatorNever()
    {
        var ticket = Create([NewAsset("PC-01", Ward, 45_000_000)], Surgery);

        Assert.True(CanDecide(ticket, Head, head: true, departments: Ward));
        Assert.False(CanDecide(ticket, Head, head: true, departments: Surgery));
        Assert.False(CanDecide(ticket, It, manage: true, director: true));
        Assert.False(CanDecide(ticket, Creator, head: true, manage: true, departments: Ward));
        Assert.False(ticket.CanDecide(null, true, true, true, [Ward]));
        Assert.Equal("Người lập phiếu không tự duyệt phiếu của mình.", Assert.Throws<DomainException>(() => ticket.Approve(null, Creator, Now)).Message);

        ticket.Approve(" Đồng ý giao ", Head, Now.AddHours(1));
        Assert.Equal(TransferStatus.PendingIt, ticket.Status);
        Assert.Equal("Duyệt cấp Trưởng khoa đi: Đồng ý giao", ticket.Entries[^1].Text);
        Assert.Equal(TransferStep.SourceHead, ticket.Entries[^1].Step);
        Assert.False(CanDecide(ticket, Head, head: true, manage: true, departments: Ward));
        Assert.Equal("Mỗi người chỉ duyệt một cấp của phiếu.", Assert.Throws<DomainException>(() => ticket.Approve(null, Head, Now)).Message);
        Assert.True(CanDecide(ticket, It, manage: true));

        ticket.Approve(null, It, Now.AddHours(2));
        Assert.Equal(TransferStatus.PendingDirector, ticket.Status);
        Assert.Equal("Duyệt cấp Phòng quản lý thiết bị.", ticket.Entries[^1].Text);
        Assert.Null(ticket.ApprovedAtUtc);
        Assert.False(CanDecide(ticket, It, director: true));
        Assert.True(CanDecide(ticket, Director, director: true));

        ticket.Approve(null, Director, Now.AddHours(3));
        Assert.Equal(TransferStatus.Approved, ticket.Status);
        Assert.Equal(Now.AddHours(3), ticket.ApprovedAtUtc);
        Assert.Null(ticket.CurrentStep);
        Assert.True(ticket.IsActive);
        Assert.False(CanDecide(ticket, Technician, true, true, true, Ward));
        Assert.Throws<DomainException>(() => ticket.Approve(null, Technician, Now));
        Assert.Throws<DomainException>(() => ticket.Reject("Không", Technician, Now));
    }

    [Fact]
    public void Approve_ItIsLastStepUnderThreshold()
    {
        var ticket = Create([NewAsset("PC-01", null, 1_000_000, AssetStatus.InStock)], Ward);
        ticket.Approve(null, It, Now);
        Assert.Equal(TransferStatus.Approved, ticket.Status);
        Assert.Equal(Now, ticket.ApprovedAtUtc);
    }

    [Fact]
    public void Reject_RequiresReason_EndsTicket_ReleasesAssets()
    {
        var ticket = Create([NewAsset("PC-01", Ward)], Surgery);
        Assert.Equal("Nhập lý do từ chối.", Assert.Throws<DomainException>(() => ticket.Reject(" ", Head, Now)).Message);
        Assert.Throws<DomainException>(() => ticket.Reject("Tự từ chối", Creator, Now));

        ticket.Reject(" Khoa còn dùng ", Head, Now.AddHours(1));

        Assert.Equal(TransferStatus.Rejected, ticket.Status);
        Assert.Equal(("Khoa còn dùng", Now.AddHours(1)), (ticket.CloseReason, ticket.ClosedAtUtc));
        Assert.False(ticket.IsActive);
        Assert.All(ticket.Items, i => Assert.False(i.Active));
        Assert.Equal("Từ chối ở cấp Trưởng khoa đi: Khoa còn dùng", ticket.Entries[^1].Text);
        Assert.Equal(TransferEntryKind.Rejected, ticket.Entries[^1].Kind);
        Assert.Throws<DomainException>(() => ticket.Approve(null, It, Now));
        Assert.Throws<DomainException>(() => ticket.Cancel("Hủy", Creator, Now));
    }

    [Fact]
    public void Cancel_RequiresReason_BeforeHandover()
    {
        var ticket = Create([NewAsset("PC-01", null, status: AssetStatus.InStock)], Ward);
        ticket.Approve(null, It, Now);
        Assert.Equal("Nhập lý do hủy.", Assert.Throws<DomainException>(() => ticket.Cancel(null, Creator, Now)).Message);

        ticket.Cancel("Lập nhầm", Creator, Now.AddHours(1));

        Assert.Equal((TransferStatus.Cancelled, "Lập nhầm"), (ticket.Status, ticket.CloseReason));
        Assert.All(ticket.Items, i => Assert.False(i.Active));
        Assert.Equal("Hủy phiếu: Lập nhầm", ticket.Entries[^1].Text);
        Assert.Throws<DomainException>(() => ticket.Cancel("Lần nữa", Creator, Now));
    }

    [Fact]
    public void Complete_MovesAssets_RecordsConditions()
    {
        var pc = NewAsset("PC-01", Ward);
        var printer = NewAsset("MIN-01", Ward, status: AssetStatus.Broken);
        var ticket = Create([pc, printer], Surgery, creatorIsSourceHead: true, by: Head);
        var conditions = new Dictionary<Guid, string?> { [pc.Id] = " Tốt, đủ phụ kiện " };
        Assert.Equal("Phiếu chờ phòng quản lý thiết bị duyệt, chưa bàn giao được.",
            Assert.Throws<DomainException>(() => ticket.Complete([pc, printer], conditions, null, Technician, Now)).Message);
        ticket.Approve(null, It, Now);

        Assert.Equal("Danh sách tài sản bàn giao không khớp phiếu.", Assert.Throws<DomainException>(() => ticket.Complete([pc], conditions, null, Technician, Now)).Message);
        Assert.Throws<DomainException>(() => ticket.Complete([pc, NewAsset("PC-09", Ward)], conditions, null, Technician, Now));
        Assert.Throws<DomainException>(() => ticket.Complete([pc, printer], new Dictionary<Guid, string?> { [Guid.NewGuid()] = "Tốt" }, null, Technician, Now));
        Assert.Throws<DomainException>(() => ticket.Complete(
            [pc, printer], new Dictionary<Guid, string?> { [pc.Id] = new string('x', TransferItem.ConditionMaxLength + 1) }, null, Technician, Now));
        Assert.Equal(TransferStatus.Approved, ticket.Status);
        Assert.Equal(Ward, pc.DepartmentId);

        ticket.Complete([pc, printer], conditions, " Giao tận khoa ", Technician, Now.AddHours(4));

        Assert.Equal(TransferStatus.Completed, ticket.Status);
        Assert.Equal((Now.AddHours(4), Technician.UserId, Technician.Name, "Giao tận khoa"), (ticket.CompletedAtUtc, ticket.CompletedByUserId, ticket.CompletedByName, ticket.HandoverNote));
        Assert.False(ticket.IsActive);
        Assert.Equal((Surgery, "Phòng hành chính", "Điều dưỡng trưởng (giả lập)", AssetStatus.InUse), (pc.DepartmentId, pc.Location, pc.AssignedTo, pc.Status));
        Assert.Equal((Surgery, AssetStatus.Broken), (printer.DepartmentId, printer.Status));
        Assert.Equal("Tốt, đủ phụ kiện", ticket.Items.Single(i => i.AssetId == pc.Id).Condition);
        Assert.Null(ticket.Items.Single(i => i.AssetId == printer.Id).Condition);
        Assert.All(ticket.Items, i => Assert.False(i.Active));
        Assert.Equal("Bàn giao xong: Giao tận khoa", ticket.Entries[^1].Text);
        Assert.Throws<DomainException>(() => ticket.Complete([pc, printer], conditions, null, Technician, Now));
    }

    [Fact]
    public void Complete_ChecksAssetsAgain_WarehouseTurnsStock()
    {
        var pc = NewAsset("PC-01", Ward);
        var ticket = Create([pc], Surgery, creatorIsSourceHead: true, by: Head);
        ticket.Approve(null, It, Now);
        pc.SetStatus(AssetStatus.UnderRepair, Now);
        Assert.Equal("Tài sản PC-01 đang sửa chữa: chỉ điều chuyển về kho thiết bị.", Assert.Throws<DomainException>(() => ticket.Complete([pc], new Dictionary<Guid, string?>(), null, Technician, Now)).Message);
        pc.SetStatus(AssetStatus.InUse, Now);
        pc.MoveTo(Surgery, null, null, Now);
        Assert.StartsWith("Tài sản PC-01 không còn ở nơi đi của phiếu", Assert.Throws<DomainException>(() => ticket.Complete([pc], new Dictionary<Guid, string?>(), null, Technician, Now)).Message, StringComparison.Ordinal);
        pc.MoveTo(Ward, null, null, Now);
        pc.SetStatus(AssetStatus.PendingDisposal, Now);
        Assert.Throws<DomainException>(() => ticket.Complete([pc], new Dictionary<Guid, string?>(), null, Technician, Now));

        var back = NewAsset("PC-02", Ward, status: AssetStatus.UnderRepair);
        var toWarehouse = Create([back], null, creatorIsSourceHead: true, by: Head);
        toWarehouse.Approve(null, It, Now);
        toWarehouse.Complete([back], new Dictionary<Guid, string?>(), null, Technician, Now);
        Assert.Equal((null, AssetStatus.UnderRepair), (back.DepartmentId, back.Status));

        var used = NewAsset("PC-03", Ward);
        var store = Create([used], null, creatorIsSourceHead: true, by: Head);
        store.Approve(null, It, Now);
        store.Complete([used], new Dictionary<Guid, string?>(), null, Technician, Now);
        Assert.Equal((null, AssetStatus.InStock, "Phòng hành chính"), (used.DepartmentId, used.Status, used.Location));
    }

    [Fact]
    public void Labels_CoverEveryValue()
    {
        Assert.All(Enum.GetValues<TransferStatus>(), s => Assert.NotEqual(s.ToString(), TransferLabels.Status(s)));
        Assert.All(Enum.GetValues<TransferStep>(), s => Assert.NotEqual(s.ToString(), TransferLabels.Step(s)));
    }
}
