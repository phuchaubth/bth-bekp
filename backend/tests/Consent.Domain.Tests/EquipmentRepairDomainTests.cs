using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT và hạn xử lý (quyết định 70, phần 70b; QĐ-01, QĐ-04 của ứng dụng Quản lý trang thiết bị CNTT).
/// Ngày giờ theo giờ bệnh viện (UTC+7): 01/12/2026 là thứ Ba. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentRepairDomainTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    /// <summary>Thứ Hai đến thứ Bảy, 07:00–17:00.</summary>
    private static readonly SlaCalendar Calendar = new(
        new TimeOnly(7, 0),
        new TimeOnly(17, 0),
        new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday },
        new HashSet<DateOnly>(),
        Vn);

    private static readonly SlaHours Hours = new(Emergency: 2, High: 8, Medium: 24, Low: 72, CriticalFactor: 0.5m, Critical24h: true);

    private static DateTimeOffset Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, Vn);

    private static readonly RepairActor Nurse = new(Guid.NewGuid(), "Điều dưỡng Demo");
    private static readonly RepairActor Technician = new(Guid.NewGuid(), "Kỹ thuật viên CNTT Demo");
    private static readonly RepairActor ItManager = new(Guid.NewGuid(), "Phòng CNTT Demo");

    private static Asset NewAsset(Guid? department, AssetStatus status = AssetStatus.InUse) =>
        Asset.Create(
            "PC-NOI-2026-00001",
            new AssetDetails("Máy tính (giả lập)", Guid.NewGuid(), null, null, null, department, null, null, null, null, 0, null, null, null, null),
            status,
            AssetConfiguration.Empty,
            Local(1, 8));

    private static RepairTicket Report(Asset asset, DateTimeOffset now, RepairActor? reporter = null) =>
        RepairTicket.Report("SC-2026-000001", asset, " Máy không lên nguồn ", RepairPriority.Medium, "0900000001", critical: false,
            RepairSla.Due(now, RepairPriority.Medium, false, Hours, Calendar), reporter ?? Nurse, now);

    /// <summary>Phiếu đã được kỹ thuật viên tiếp nhận ngay sau khi báo.</summary>
    private static RepairTicket Received(Asset asset, DateTimeOffset now)
    {
        var ticket = Report(asset, now);
        ticket.Receive(Technician, RepairMethod.InHouse, RepairPriority.Medium, ticket.DueAtUtc, Technician, now);
        return ticket;
    }

    [Fact]
    public void Duration_ByPriority_CriticalFactor_Minimum15Minutes()
    {
        Assert.Equal(TimeSpan.FromHours(2), RepairSla.Duration(RepairPriority.Emergency, false, Hours));
        Assert.Equal(TimeSpan.FromHours(1), RepairSla.Duration(RepairPriority.Emergency, true, Hours));
        Assert.Equal(TimeSpan.FromHours(72), RepairSla.Duration(RepairPriority.Low, false, Hours));
        Assert.Equal(TimeSpan.FromMinutes(15), RepairSla.Duration(RepairPriority.Emergency, true, Hours with { Emergency = 0.25m }));
    }

    [Fact]
    public void Due_CountsOnlyWorkingHours_SkipsSundayAndHolidays()
    {
        // Thứ Ba 09:00, 24 giờ làm việc: thứ Ba 8 giờ, thứ Tư 10 giờ, thứ Năm 6 giờ → 13:00 thứ Năm.
        Assert.Equal(Local(3, 13), RepairSla.Due(Local(1, 9), RepairPriority.Medium, false, Hours, Calendar));
        // Thứ Bảy 16:00, 8 giờ: thứ Bảy 1 giờ, bỏ Chủ nhật, thứ Hai 7 giờ → 14:00 thứ Hai.
        Assert.Equal(Local(7, 14), RepairSla.Due(Local(5, 16), RepairPriority.High, false, Hours, Calendar));
        // Thứ Hai là ngày nghỉ lễ thì sang thứ Ba.
        var holiday = Calendar with { Holidays = new HashSet<DateOnly> { new(2026, 12, 7) } };
        Assert.Equal(Local(8, 14), RepairSla.Due(Local(5, 16), RepairPriority.High, false, Hours, holiday));
        // Báo ngoài giờ (20:00 thứ Ba): tính từ 07:00 hôm sau.
        Assert.Equal(Local(2, 9), RepairSla.Due(Local(1, 20), RepairPriority.Emergency, false, Hours, Calendar));
    }

    [Fact]
    public void Due_CriticalDepartment_AroundTheClock_UnlessTurnedOff()
    {
        // Khoa trọng yếu: 2 giờ x 0,5 = 1 giờ, tính cả ngoài giờ.
        Assert.Equal(Local(5, 17), RepairSla.Due(Local(5, 16), RepairPriority.Emergency, true, Hours, Calendar));
        Assert.Equal(Local(1, 21), RepairSla.Due(Local(1, 20), RepairPriority.Emergency, true, Hours, Calendar));
        // Tắt 24/7: vẫn rút ngắn nhưng theo giờ hành chính.
        Assert.Equal(Local(2, 8), RepairSla.Due(Local(1, 20), RepairPriority.Emergency, true, Hours with { Critical24h = false }, Calendar));
        // Lịch sai (giờ kết thúc trước giờ bắt đầu) thì tính 24/7.
        var broken = Calendar with { WorkEnd = new TimeOnly(6, 0) };
        Assert.True(broken.IsAroundTheClock);
        Assert.Equal(Local(1, 22), RepairSla.Due(Local(1, 20), RepairPriority.Emergency, false, Hours, broken));
    }

    [Fact]
    public void WorkingTimeBetween_AndShiftAfterPause()
    {
        // Thứ Sáu 15:00 → thứ Hai 09:00: thứ Sáu 2 giờ, thứ Bảy 10 giờ, thứ Hai 2 giờ.
        Assert.Equal(TimeSpan.FromHours(14), RepairSla.WorkingTimeBetween(Local(4, 15), Local(7, 9), Calendar));
        Assert.Equal(TimeSpan.Zero, RepairSla.WorkingTimeBetween(Local(7, 9), Local(4, 15), Calendar));

        // Hạn 13:00 thứ Năm, dừng 10:00 thứ Tư (còn 13 giờ làm việc), làm tiếp 08:00 thứ Hai: thứ Hai 9 giờ, thứ Ba 4 giờ.
        Assert.Equal(Local(8, 11), RepairSla.ShiftAfterPause(Local(3, 13), Local(2, 10), Local(7, 8), aroundTheClock: false, Calendar));
        // 24/7: cộng đúng thời gian đã dừng.
        Assert.Equal(Local(3, 15), RepairSla.ShiftAfterPause(Local(3, 13), Local(2, 10), Local(2, 12), aroundTheClock: true, Calendar));
        // Đã quá hạn từ trước khi dừng: hạn giữ nguyên.
        Assert.Equal(Local(2, 9), RepairSla.ShiftAfterPause(Local(2, 9), Local(2, 10), Local(7, 8), aroundTheClock: false, Calendar));
        Assert.Equal(Local(2, 9), RepairSla.ShiftAfterPause(Local(2, 9), Local(2, 10), Local(7, 8), aroundTheClock: true, Calendar));
    }

    [Fact]
    public void Report_RecordsAssetSnapshot_RejectsWorkflowStatusesAndPastDue()
    {
        var department = Guid.NewGuid();
        var asset = NewAsset(department);
        var ticket = Report(asset, Local(1, 9));
        Assert.Equal(RepairStatus.New, ticket.Status);
        Assert.Equal((asset.Code, asset.Name, department, AssetStatus.InUse), (ticket.AssetCode, ticket.AssetName, ticket.DepartmentId, ticket.PreviousAssetStatus));
        Assert.Equal("Máy không lên nguồn", ticket.Description);
        Assert.Equal(Local(3, 13), ticket.DueAtUtc);
        Assert.Equal(RepairEntryKind.Reported, Assert.Single(ticket.Entries).Kind);
        Assert.True(ticket.IsOpen);

        asset.SetStatus(AssetStatus.UnderRepair, Local(1, 9));
        Assert.Throws<DomainException>(() => Report(asset, Local(1, 9)));
        Assert.Throws<DomainException>(() => RepairTicket.Report(
            "SC-2026-000002", NewAsset(department), "Hỏng", RepairPriority.Low, null, false, Local(1, 9), Nurse, Local(1, 9)));
        Assert.Throws<DomainException>(() => RepairTicket.Report(
            "SC-2026-000003", NewAsset(department), " ", RepairPriority.Low, null, false, Local(2, 9), Nurse, Local(1, 9)));
    }

    [Fact]
    public void Receive_Pause_Resume_ShiftsDueAndCountsPausedTime()
    {
        var ticket = Report(NewAsset(Guid.NewGuid()), Local(1, 9));
        Assert.Throws<DomainException>(() => ticket.Start(Technician, Local(1, 9), null));

        ticket.Receive(Technician, RepairMethod.InHouse, RepairPriority.Medium, ticket.DueAtUtc, Technician, Local(1, 10));
        Assert.Equal((RepairStatus.Received, Technician.UserId), (ticket.Status, ticket.TechnicianUserId));
        // Nhãn ghép vào câu chỉ hạ chữ đầu: chữ viết tắt CNTT giữ nguyên.
        Assert.Equal("Tiếp nhận, tự sửa (Phòng CNTT).", ticket.Entries[^1].Text);

        // Phòng CNTT giao lại cho người khác, nâng mức ưu tiên: hạn tính lại do máy chủ truyền vào.
        var other = new RepairActor(Guid.NewGuid(), "Kỹ thuật viên B");
        ticket.Receive(other, RepairMethod.Warranty, RepairPriority.High, Local(2, 9), ItManager, Local(1, 11));
        Assert.Equal((RepairPriority.High, Local(2, 9), RepairMethod.Warranty), (ticket.Priority, ticket.DueAtUtc, ticket.Method));
        Assert.Contains("Giao lại cho Kỹ thuật viên B", ticket.Entries[^1].Text, StringComparison.Ordinal);
        Assert.Contains("đổi mức ưu tiên thành cao", ticket.Entries[^1].Text, StringComparison.Ordinal);

        ticket.Start(other, Local(1, 12), null);
        ticket.Pause(RepairStatus.SentToVendor, stopClock: true, " RMA-01 ", new DateOnly(2026, 12, 10), null, other, Local(1, 14));
        Assert.True(ticket.IsPaused);
        Assert.False(ticket.IsOverdue(Local(9, 9)));
        Assert.Equal("RMA-01", ticket.VendorTicketNumber);
        Assert.True(ticket.VendorLate(new DateOnly(2026, 12, 11)));
        Assert.Throws<DomainException>(() => ticket.Pause(RepairStatus.SentToVendor, true, null, null, null, other, Local(1, 15)));

        // Nhận về sau 2 giờ: thời gian dừng cộng dồn, hạn dời theo hàm máy chủ truyền vào.
        ticket.Start(other, Local(1, 16), (due, paused, resumed) => due + (resumed - paused));
        Assert.Equal((RepairStatus.InProgress, 7200L, Local(2, 11)), (ticket.Status, ticket.PausedSeconds, ticket.DueAtUtc));
        Assert.Equal(Local(1, 16), ticket.ReturnedFromVendorAtUtc);
        Assert.True(ticket.IsOverdue(Local(2, 12)));

        // Tham số không dừng đồng hồ: chờ linh kiện nhưng hạn vẫn chạy.
        ticket.Pause(RepairStatus.WaitingParts, stopClock: false, null, null, "Chờ ổ cứng", other, Local(2, 8));
        Assert.False(ticket.IsPaused);
        Assert.Equal(RepairStatus.WaitingParts, ticket.Status);
    }

    [Fact]
    public void Complete_SetsResultAndAssetStatus_ResolutionExcludesPause()
    {
        var ticket = Report(NewAsset(Guid.NewGuid()), Local(1, 9));
        ticket.Receive(Technician, RepairMethod.InHouse, RepairPriority.Medium, ticket.DueAtUtc, Technician, Local(1, 9, 30));
        ticket.Pause(RepairStatus.WaitingParts, true, null, null, null, Technician, Local(1, 10));
        Assert.Throws<DomainException>(() => ticket.Complete(
            new RepairCompletion(true, null, null, " ", null, 0, 0), Technician, Local(1, 12), null));
        Assert.Throws<DomainException>(() => ticket.Complete(
            new RepairCompletion(true, null, null, "Thay nguồn", null, -1, 0), Technician, Local(1, 12), null));

        ticket.Complete(
            new RepairCompletion(true, RepairCause.Hardware, null, "Thay bộ nguồn", RepairAction.ReplacePart, 1.255m, 350_000.4m),
            Technician,
            Local(1, 12),
            null);
        Assert.Equal(RepairStatus.Completed, ticket.Status);
        Assert.Equal((1.26m, 350_000m), (ticket.LaborHours, ticket.ExternalCost));
        Assert.Equal(AssetStatus.InUse, ticket.AssetStatusAfterCompletion);
        // 3 giờ từ lúc báo, dừng 2 giờ: xử lý hiệu dụng 1 giờ.
        Assert.Equal(TimeSpan.FromHours(1), ticket.ResolutionTime);
        Assert.True(ticket.CompletedOnTime);
        Assert.False(ticket.IsOverdue(Local(9, 9)));

        // Không sửa được: thiết bị chuyển Hỏng; thiết bị trong kho sửa xong thì về kho.
        var broken = Received(NewAsset(Guid.NewGuid()), Local(1, 9));
        broken.Complete(new RepairCompletion(false, RepairCause.Hardware, "Mainboard cháy", "Đề nghị thay máy", null, 0, 0), Technician, Local(1, 10), null);
        Assert.Equal(AssetStatus.Broken, broken.AssetStatusAfterCompletion);
        var stock = Received(NewAsset(null, AssetStatus.InStock), Local(1, 9));
        stock.Complete(new RepairCompletion(true, null, null, "Vệ sinh", null, 0, 0), Technician, Local(1, 10), null);
        Assert.Equal(AssetStatus.InStock, stock.AssetStatusAfterCompletion);
    }

    [Fact]
    public void Acceptance_ReporterOrDepartmentHead_NeverTheTechnician()
    {
        var department = Guid.NewGuid();
        var ticket = Report(NewAsset(department), Local(1, 9));
        ticket.Receive(Technician, RepairMethod.InHouse, RepairPriority.Medium, ticket.DueAtUtc, Technician, Local(1, 10));
        ticket.Complete(new RepairCompletion(true, null, null, "Cài lại máy in", null, 0, 0), Technician, Local(1, 11), null);

        Assert.True(ticket.CanAccept(Nurse.UserId, departmentHead: false, []));
        Assert.True(ticket.CanAccept(Guid.NewGuid(), departmentHead: true, [department]));
        Assert.False(ticket.CanAccept(Guid.NewGuid(), departmentHead: true, [Guid.NewGuid()]));
        Assert.False(ticket.CanAccept(Guid.NewGuid(), departmentHead: false, [department]));
        Assert.False(ticket.CanAccept(Technician.UserId, departmentHead: true, [department]));
        Assert.False(ticket.CanAccept(null, departmentHead: true, [department]));

        // Kỹ thuật viên tự báo hỏng rồi tự sửa cũng không tự nghiệm thu.
        var own = Report(NewAsset(department), Local(1, 9), Technician);
        own.Receive(Technician, RepairMethod.InHouse, RepairPriority.Medium, own.DueAtUtc, Technician, Local(1, 10));
        Assert.False(own.CanAccept(Technician.UserId, false, []));

        Assert.Throws<DomainException>(() => ticket.Accept(Nurse, 6, null, Local(1, 12)));
        ticket.Accept(Nurse, 5, " Tốt ", Local(1, 12));
        Assert.Equal((RepairStatus.Accepted, 5, "Tốt", false), (ticket.Status, ticket.Rating, ticket.Feedback, ticket.AutoAccepted));
        Assert.True(ticket.IsClosed);
        Assert.Throws<DomainException>(() => ticket.Accept(Nurse, 5, null, Local(1, 12)));
    }

    [Fact]
    public void Return_GoesBackToTechnician_AutoAcceptAfterDays_CancelBeforeCompletion()
    {
        var ticket = Report(NewAsset(Guid.NewGuid()), Local(1, 9));
        ticket.Receive(Technician, RepairMethod.InHouse, RepairPriority.Medium, ticket.DueAtUtc, Technician, Local(1, 10));
        ticket.Complete(new RepairCompletion(true, null, null, "Cắm lại dây mạng", null, 0, 0), Technician, Local(1, 11), null);
        Assert.Throws<DomainException>(() => ticket.Return(" ", Nurse, Local(1, 12)));
        ticket.Return("Vẫn không vào mạng được", Nurse, Local(1, 12));
        Assert.Equal((RepairStatus.InProgress, 1, (DateTimeOffset?)null, (bool?)null), (ticket.Status, ticket.ReturnCount, ticket.CompletedAtUtc, ticket.Fixed));
        Assert.Throws<DomainException>(() => ticket.Cancel(" ", ItManager, Local(1, 12)));

        ticket.Complete(new RepairCompletion(true, RepairCause.Network, null, "Thay đầu RJ45", null, 0, 0), Technician, Local(1, 13), null);
        Assert.False(ticket.AutoAccept(3, Local(4, 12)));
        Assert.False(ticket.AutoAccept(0, Local(9, 12)));
        Assert.True(ticket.AutoAccept(3, Local(4, 13)));
        Assert.Equal((RepairStatus.Accepted, true, (Guid?)null), (ticket.Status, ticket.AutoAccepted, ticket.AcceptedByUserId));
        Assert.Contains("3 ngày", ticket.AcceptedByName, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => ticket.Cancel("Nhầm", ItManager, Local(4, 14)));

        var mistaken = Received(NewAsset(Guid.NewGuid()), Local(1, 9));
        mistaken.Pause(RepairStatus.WaitingParts, true, null, null, null, Technician, Local(1, 10));
        mistaken.Cancel("Báo nhầm thiết bị", ItManager, Local(1, 11));
        Assert.Equal((RepairStatus.Cancelled, false, "Báo nhầm thiết bị"), (mistaken.Status, mistaken.IsPaused, mistaken.CancelReason));
        Assert.Equal(AssetStatus.InUse, mistaken.PreviousAssetStatus);
    }
}
