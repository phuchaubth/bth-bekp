using Consent.Application.Equipment;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT (quyết định 70, phần 70b): báo hỏng theo khoa, hạn xử lý theo tham số và lịch làm việc, tiếp nhận,
/// giao, tạm dừng dời hạn, hoàn thành đổi trạng thái thiết bị, nghiệm thu theo QĐ-01, tự nghiệm thu, hủy, danh sách, dashboard.
/// Giờ bệnh viện: 01/12/2026 là thứ Ba. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentRepairServiceTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly AppTestContext _ctx = new();
    private readonly Department _ward = Department.Create("K01", "Khoa Nội tổng hợp");
    private readonly Department _surgery = Department.Create("K02", "Khoa Ngoại tổng hợp");
    private readonly EquipmentType _printer;
    private readonly User _technician;

    public EquipmentRepairServiceTests()
    {
        _ctx.Clock.UtcNow = Local(1, 9);
        _ctx.Store.Departments.AddRange([_ward, _surgery]);
        _printer = EquipmentType.Create("MIN", "Máy in", hasStorage: false, 5, _ctx.Clock.UtcNow);
        _ctx.Store.EquipmentTypes.Add(_printer);
        _technician = User.Create("kythuat", "Kỹ thuật viên CNTT (giả lập)", _ctx.Clock.UtcNow);
        _technician.SetRoles([_ctx.RoleByCode(SystemRoles.ItTechnician).Id]);
        _ctx.Store.Users.Add(_technician);
    }

    private static DateTimeOffset Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, Vn);

    private User ActAs(string userName, Guid? department, params string[] permissions)
    {
        var user = _ctx.Store.Users.Find(u => u.UserName == userName) ?? User.Create(userName, $"Người dùng {userName} (giả lập)", _ctx.Clock.UtcNow);
        if (!_ctx.Store.Users.Contains(user))
        {
            _ctx.Store.Users.Add(user);
        }

        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = userName;
        _ctx.CurrentUser.DepartmentId = department;
        _ctx.CurrentUser.AdditionalDepartmentIds.Clear();
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in permissions)
        {
            _ctx.CurrentUser.Permissions.Add(permission);
        }

        return user;
    }

    private void ActAsNurse() => ActAs("dieuduong", _ward.Id, Permissions.EquipmentReport);

    private void ActAsHead(Department department) => ActAs($"truongkhoa-{department.Code}", department.Id, Permissions.EquipmentReport, Permissions.EquipmentApprove);

    private void ActAsTechnician() => ActAs("kythuat", null, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private void ActAsIt() => ActAs("cntt", null, Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport);

    private Asset AddAsset(
        Department? department, string code = "MIN-NOI-2026-00001", AssetStatus status = AssetStatus.InUse, EquipmentType? type = null)
    {
        var asset = Asset.Create(
            code,
            new AssetDetails("Máy in buồng 3 (giả lập)", (type ?? _printer).Id, null, null, null, department?.Id, null, null, null, null, 0, null, null, null, null),
            status,
            AssetConfiguration.Empty,
            _ctx.Clock.UtcNow);
        _ctx.Store.Assets.Add(asset);
        return asset;
    }

    private async Task<RepairDetailDto> ReportAsync(Asset asset, RepairPriority priority = RepairPriority.High)
    {
        var result = await _ctx.CreateRepairService().ReportAsync(
            new ReportRepairRequest(asset.Id, "Máy in kẹt giấy liên tục", priority, "0900000001"), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    private static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error!.Message);
        return result.Value;
    }

    [Fact]
    public async Task Report_DepartmentAsset_DueByPriority_AssetUnderRepair_SecondReportBlocked()
    {
        var asset = AddAsset(_ward);
        ActAsNurse();
        var ticket = await ReportAsync(asset);
        Assert.Equal(("SC-2026-000001", RepairStatus.New, RepairPriority.High), (ticket.Number, ticket.Status, ticket.Priority));
        // Thứ Ba 09:00, mức Cao 8 giờ làm việc → 17:00 cùng ngày.
        Assert.Equal(Local(1, 17), ticket.DueAtUtc);
        Assert.Equal(("Khoa Nội tổng hợp", false), (ticket.DepartmentName, ticket.Critical));
        Assert.Equal(AssetStatus.UnderRepair, asset.Status);
        var assetEvent = Assert.Single(_ctx.Store.AssetEvents);
        Assert.Equal((AssetEventKind.Repair, "SC-2026-000001"), (assetEvent.Kind, assetEvent.ReferenceNumber));
        Assert.StartsWith("Báo hỏng, mức cao: Máy in kẹt giấy", assetEvent.Description, StringComparison.Ordinal);
        // Người báo chỉ được hủy khi phiếu còn Mới; không tiếp nhận, nghiệm thu.
        Assert.Equal(new RepairActionsDto(false, false, false, false, false, false, false, true), ticket.Actions);

        var again = await _ctx.CreateRepairService().ReportAsync(new ReportRepairRequest(asset.Id, "Lại hỏng", null, null), CancellationToken.None);
        Assert.Equal(("equipment.repair_open", ErrorType.BusinessRule), (again.Error!.Code, again.Error.Type));
        Assert.Contains("SC-2026-000001", again.Error.Message, StringComparison.Ordinal);

        var blank = await _ctx.CreateRepairService().ReportAsync(new ReportRepairRequest(AddAsset(_ward, "MIN-NOI-2026-00002").Id, " ", null, null), CancellationToken.None);
        Assert.Contains("description", blank.Error!.FieldErrors!.Keys);

        ActAs("dieuduong-ngoai", _surgery.Id, Permissions.EquipmentReport);
        var other = await _ctx.CreateRepairService().ReportAsync(
            new ReportRepairRequest(AddAsset(_ward, "MIN-NOI-2026-00003").Id, "Hỏng", null, null), CancellationToken.None);
        Assert.Equal(("equipment.other_department", ErrorType.Forbidden), (other.Error!.Code, other.Error.Type));
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().GetAsync(ticket.Id, CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task CriticalDepartment_AndHolidays_ChangeDue_ForNewTickets()
    {
        ActAsIt();
        var service = _ctx.CreateRepairService();
        Assert.Equal([_ward.Id], Ok(await service.SetCriticalDepartmentsAsync(new([_ward.Id, _ward.Id]), CancellationToken.None)));
        Assert.Contains("departmentIds", (await service.SetCriticalDepartmentsAsync(new([Guid.NewGuid()]), CancellationToken.None)).Error!.FieldErrors!.Keys);
        var holidays = Ok(await service.AddHolidaysAsync(new(new DateOnly(2026, 12, 2), null, "Nghỉ bù (giả lập)"), CancellationToken.None));
        Assert.Equal([new HolidayDto(new DateOnly(2026, 12, 2), "Nghỉ bù (giả lập)")], holidays);
        Assert.Contains("to", (await service.AddHolidaysAsync(new(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1), "Dài"), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("name", (await service.AddHolidaysAsync(new(new DateOnly(2027, 1, 1), null, " "), CancellationToken.None)).Error!.FieldErrors!.Keys);

        // Khoa trọng yếu, Khẩn cấp: 2 giờ x 0,5, tính 24/7 (báo 20:00 → hạn 21:00).
        _ctx.Clock.UtcNow = Local(1, 20);
        ActAsNurse();
        var critical = await ReportAsync(AddAsset(_ward), RepairPriority.Emergency);
        Assert.Equal((true, Local(1, 21)), (critical.Critical, critical.DueAtUtc));

        // Khoa thường, mức Cao báo 16:00 thứ Ba: thứ Ba 1 giờ, thứ Tư nghỉ, thứ Năm 7 giờ → 14:00 thứ Năm.
        _ctx.Clock.UtcNow = Local(1, 16);
        ActAs("dieuduong-ngoai", _surgery.Id, Permissions.EquipmentReport);
        var normal = await ReportAsync(AddAsset(_surgery, "MIN-NGOAI-2026-00001"));
        Assert.Equal((false, Local(3, 14)), (normal.Critical, normal.DueAtUtc));

        ActAsIt();
        Assert.Empty(Ok(await _ctx.CreateRepairService().RemoveHolidayAsync(new DateOnly(2026, 12, 2), CancellationToken.None)));
        ActAsNurse();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().AddHolidaysAsync(new(new DateOnly(2027, 1, 1), null, "Tết"), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Receive_SelfOrAssignedByIt_PriorityChangeRecomputesDue()
    {
        ActAsNurse();
        var ticket = await ReportAsync(AddAsset(_ward));
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().ReceiveAsync(ticket.Id, new(null, null, null), CancellationToken.None)).Error!.Type);

        ActAsTechnician();
        var technicians = Ok(await _ctx.CreateRepairService().TechniciansAsync(CancellationToken.None));
        Assert.Equal(["Kỹ thuật viên CNTT (giả lập)"], technicians.Select(t => t.FullName));
        var received = Ok(await _ctx.CreateRepairService().ReceiveAsync(ticket.Id, new(null, RepairMethod.InHouse, null), CancellationToken.None));
        Assert.Equal((RepairStatus.Received, _technician.Id, "Kỹ thuật viên CNTT (giả lập)"), (received.Status, received.TechnicianUserId, received.TechnicianName));
        Assert.True(received.Actions.Start && received.Actions.Pause && received.Actions.Complete);
        Assert.False(received.Actions.Receive || received.Actions.Assign || received.Actions.Accept);
        // Kỹ thuật viên không giao phiếu cho người khác.
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().ReceiveAsync(ticket.Id, new(Guid.NewGuid(), null, null), CancellationToken.None)).Error!.Type);

        // Phòng CNTT giao lại, nâng Khẩn cấp: hạn tính lại từ lúc báo (09:00 + 2 giờ).
        var it = ActAs("cntt", null, Permissions.EquipmentManage);
        Assert.Contains("technicianUserId", (await _ctx.CreateRepairService().ReceiveAsync(ticket.Id, new(it.Id, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("technicianUserId", (await _ctx.CreateRepairService().ReceiveAsync(ticket.Id, new(null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        _ctx.Clock.UtcNow = Local(1, 10);
        var assigned = Ok(await _ctx.CreateRepairService().ReceiveAsync(
            ticket.Id, new(_technician.Id, RepairMethod.Warranty, RepairPriority.Emergency), CancellationToken.None));
        Assert.Equal((RepairPriority.Emergency, Local(1, 11), RepairMethod.Warranty), (assigned.Priority, assigned.DueAtUtc, assigned.Method));
        Assert.Contains("đổi mức ưu tiên thành khẩn cấp", assigned.Entries[^1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PauseStopsClock_ResumeShiftsDue_CompleteSetsAssetStatus()
    {
        var asset = AddAsset(_ward);
        ActAsNurse();
        var ticket = await ReportAsync(asset, RepairPriority.Medium);
        Assert.Equal(Local(3, 13), ticket.DueAtUtc);
        ActAsTechnician();
        var service = _ctx.CreateRepairService();
        Ok(await service.ReceiveAsync(ticket.Id, new(null, null, null), CancellationToken.None));
        Assert.Contains("reason", (await service.PauseAsync(ticket.Id, new(RepairStatus.InProgress, null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);

        // Gửi hãng 10:00 thứ Tư (còn 13 giờ làm việc), nhận về 08:00 thứ Hai: hạn dời sang 11:00 thứ Ba tuần sau.
        _ctx.Clock.UtcNow = Local(2, 10);
        var sent = Ok(await service.PauseAsync(ticket.Id, new(RepairStatus.SentToVendor, "RMA-0001", new DateOnly(2026, 12, 5), null), CancellationToken.None));
        Assert.True(sent.Paused);
        Assert.Contains(_ctx.Store.AssetEvents, e => e.Description == "Gửi hãng, bảo hành, số phiếu hãng RMA-0001, hẹn trả 05/12/2026.");
        _ctx.Clock.UtcNow = Local(7, 8);
        Assert.True(Ok(await service.GetAsync(ticket.Id, CancellationToken.None)).VendorLate);
        var resumed = Ok(await service.StartAsync(ticket.Id, CancellationToken.None));
        Assert.Equal((RepairStatus.InProgress, Local(8, 11), false), (resumed.Status, resumed.DueAtUtc, resumed.Overdue));

        Assert.Contains("fixed", (await service.CompleteAsync(ticket.Id, new(null, null, null, "x", null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("resolution", (await service.CompleteAsync(ticket.Id, new(true, null, null, " ", null, null, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        _ctx.Clock.UtcNow = Local(7, 10);
        var done = Ok(await service.CompleteAsync(
            ticket.Id, new(true, RepairCause.Hardware, null, "Hãng thay bộ sấy", RepairAction.SendToVendor, 1.5m, 0), CancellationToken.None));
        Assert.Equal((RepairStatus.Completed, true), (done.Status, done.Fixed));
        Assert.Equal(AssetStatus.InUse, asset.Status);
        Assert.Contains(_ctx.Store.AssetEvents, e => e.Description == "Sửa xong (nguyên nhân: phần cứng hỏng, hao mòn): Hãng thay bộ sấy");

        // Không sửa được: thiết bị chuyển Hỏng.
        var other = AddAsset(_ward, "MIN-NOI-2026-00009");
        ActAsNurse();
        var second = await ReportAsync(other);
        ActAsTechnician();
        Ok(await _ctx.CreateRepairService().ReceiveAsync(second.Id, new(null, null, null), CancellationToken.None));
        Ok(await _ctx.CreateRepairService().CompleteAsync(second.Id, new(false, null, null, "Đề nghị thay máy", null, null, null), CancellationToken.None));
        Assert.Equal(AssetStatus.Broken, other.Status);
    }

    [Fact]
    public async Task Acceptance_FollowsQd01_ReturnReopens_AutoAcceptAfterDays()
    {
        var asset = AddAsset(_ward);
        ActAsNurse();
        var ticket = await ReportAsync(asset);
        ActAsTechnician();
        Ok(await _ctx.CreateRepairService().ReceiveAsync(ticket.Id, new(null, null, null), CancellationToken.None));
        Ok(await _ctx.CreateRepairService().CompleteAsync(ticket.Id, new(true, null, null, "Lau trục cuốn giấy", null, null, null), CancellationToken.None));

        // Kỹ thuật viên không tự nghiệm thu; trưởng khoa khác không nghiệm thu.
        var self = await _ctx.CreateRepairService().AcceptAsync(ticket.Id, new(5, null), CancellationToken.None);
        Assert.Equal(("equipment.accept_forbidden", ErrorType.Forbidden), (self.Error!.Code, self.Error.Type));
        ActAsHead(_surgery);
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().ReturnAsync(ticket.Id, new("Không"), CancellationToken.None)).Error!.Type);

        // Người báo không đồng ý: trả lại kỹ thuật viên, thiết bị về Đang sửa chữa.
        ActAsNurse();
        var view = Ok(await _ctx.CreateRepairService().GetAsync(ticket.Id, CancellationToken.None));
        Assert.True(view.Actions.Accept && view.Actions.Return);
        Assert.Contains("reason", (await _ctx.CreateRepairService().ReturnAsync(ticket.Id, new(" "), CancellationToken.None)).Error!.FieldErrors!.Keys);
        var returned = Ok(await _ctx.CreateRepairService().ReturnAsync(ticket.Id, new("Vẫn kẹt giấy"), CancellationToken.None));
        Assert.Equal((RepairStatus.InProgress, 1, AssetStatus.UnderRepair), (returned.Status, returned.ReturnCount, asset.Status));

        ActAsTechnician();
        Ok(await _ctx.CreateRepairService().CompleteAsync(ticket.Id, new(true, null, null, "Thay trục cuốn", null, null, null), CancellationToken.None));
        // Trưởng khoa của khoa có thiết bị nghiệm thu được.
        ActAsHead(_ward);
        Assert.Contains("rating", (await _ctx.CreateRepairService().AcceptAsync(ticket.Id, new(0, null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        var accepted = Ok(await _ctx.CreateRepairService().AcceptAsync(ticket.Id, new(4, "Ổn"), CancellationToken.None));
        Assert.Equal((RepairStatus.Accepted, 4, false), (accepted.Status, accepted.Rating, accepted.AutoAccepted));
        Assert.Contains(_ctx.Store.AssetEvents, e => e.Description == "Nghiệm thu sửa chữa, đánh giá 4/5.");

        // Phiếu khác hoàn thành, khoa không phản hồi 3 ngày: mở danh sách thì tự nghiệm thu.
        ActAsNurse();
        var quiet = await ReportAsync(AddAsset(_ward, "MIN-NOI-2026-00005"));
        ActAsTechnician();
        Ok(await _ctx.CreateRepairService().ReceiveAsync(quiet.Id, new(null, null, null), CancellationToken.None));
        Ok(await _ctx.CreateRepairService().CompleteAsync(quiet.Id, new(true, null, null, "Cài lại driver", null, null, null), CancellationToken.None));
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddDays(3).AddMinutes(-1);
        ActAsNurse();
        var waiting = Ok(await _ctx.CreateRepairService().ListAsync(new(null, RepairView.AwaitingAcceptance), CancellationToken.None));
        Assert.Equal([quiet.Number], waiting.Items.Select(i => i.Number));
        _ctx.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(Ok(await _ctx.CreateRepairService().ListAsync(new(null, RepairView.AwaitingAcceptance), CancellationToken.None)).Items);
        var auto = Ok(await _ctx.CreateRepairService().GetAsync(quiet.Id, CancellationToken.None));
        Assert.Equal((RepairStatus.Accepted, true), (auto.Status, auto.AutoAccepted));
        Assert.Contains(_ctx.Store.AssetEvents, e => e.Description == "Tự nghiệm thu: khoa không phản hồi sau 3 ngày.");
    }

    [Fact]
    public async Task Cancel_ReporterWhileNew_ItBeforeCompletion_RestoresAssetStatus()
    {
        var asset = AddAsset(_ward, status: AssetStatus.Broken);
        ActAsNurse();
        var ticket = await ReportAsync(asset);
        Assert.Contains("reason", (await _ctx.CreateRepairService().CancelAsync(ticket.Id, new(" "), CancellationToken.None)).Error!.FieldErrors!.Keys);
        var cancelled = Ok(await _ctx.CreateRepairService().CancelAsync(ticket.Id, new("Báo nhầm máy"), CancellationToken.None));
        Assert.Equal((RepairStatus.Cancelled, "Báo nhầm máy"), (cancelled.Status, cancelled.CancelReason));
        Assert.Equal(AssetStatus.Broken, asset.Status);

        var second = await ReportAsync(asset);
        ActAsTechnician();
        Ok(await _ctx.CreateRepairService().ReceiveAsync(second.Id, new(null, null, null), CancellationToken.None));
        ActAsNurse();
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().CancelAsync(second.Id, new("Thôi"), CancellationToken.None)).Error!.Type);
        ActAsIt();
        Ok(await _ctx.CreateRepairService().CancelAsync(second.Id, new("Trùng phiếu"), CancellationToken.None));
        Assert.Equal(AssetStatus.Broken, asset.Status);
    }

    [Fact]
    public async Task List_ByScopeAndView_Summary()
    {
        ActAsNurse();
        var wardTicket = await ReportAsync(AddAsset(_ward));
        ActAs("dieuduong-ngoai", _surgery.Id, Permissions.EquipmentReport);
        var surgeryTicket = await ReportAsync(AddAsset(_surgery, "MIN-NGOAI-2026-00001"), RepairPriority.Emergency);
        ActAsIt();
        var stockTicket = await ReportAsync(AddAsset(null, "MIN-KHO-2026-00001", AssetStatus.InStock), RepairPriority.Low);

        ActAsNurse();
        Assert.Equal([wardTicket.Number], Ok(await _ctx.CreateRepairService().ListAsync(new(null), CancellationToken.None)).Items.Select(i => i.Number));
        Assert.Equal(ErrorType.Forbidden, (await _ctx.CreateRepairService().ListAsync(new(null, DepartmentId: _surgery.Id), CancellationToken.None)).Error!.Type);

        ActAsIt();
        var service = _ctx.CreateRepairService();
        // Còn việc: hạn gần nhất trước (Khẩn cấp 11:00, Cao 17:00, Thấp sau 3 ngày).
        Assert.Equal(
            [surgeryTicket.Number, wardTicket.Number, stockTicket.Number],
            Ok(await service.ListAsync(new(null), CancellationToken.None)).Items.Select(i => i.Number));
        Assert.Equal([stockTicket.Number], Ok(await service.ListAsync(new("kho"), CancellationToken.None)).Items.Select(i => i.Number));
        Ok(await service.ReceiveAsync(wardTicket.Id, new(_technician.Id, null, null), CancellationToken.None));

        _ctx.Clock.UtcNow = Local(1, 12);
        var overdue = Ok(await service.ListAsync(new(null, RepairView.Overdue), CancellationToken.None));
        Assert.Equal([surgeryTicket.Number], overdue.Items.Select(i => i.Number));
        Assert.True(overdue.Items[0].Overdue);

        ActAsTechnician();
        Assert.Equal(
            [wardTicket.Number],
            Ok(await _ctx.CreateRepairService().ListAsync(new(null, Mine: true), CancellationToken.None)).Items.Select(i => i.Number));
        Ok(await _ctx.CreateRepairService().CompleteAsync(wardTicket.Id, new(true, RepairCause.Consumables, null, "Thay hộp mực", null, null, null), CancellationToken.None));

        ActAsIt();
        var summary = Ok(await _ctx.CreateRepairService().SummaryAsync(null, null, CancellationToken.None));
        Assert.Equal((2, 1, 1, 3, 1, 1), (summary.Open, summary.Overdue, summary.AwaitingAcceptance, summary.Reported, summary.Completed, summary.CompletedOnTime));
        Assert.Equal(100, summary.OnTimeRate);
        Assert.Equal(3, summary.AverageResolutionHours);
        Assert.Equal("Vật tư tiêu hao (mực, giấy…)", Assert.Single(summary.ByCause).Label);
        Assert.Equal(
            ["Kho thiết bị", "Khoa Ngoại tổng hợp", "Khoa Nội tổng hợp"],
            summary.ByDepartment.Select(d => d.Label).Order(StringComparer.Ordinal));

        ActAsNurse();
        var wardSummary = Ok(await _ctx.CreateRepairService().SummaryAsync(null, null, CancellationToken.None));
        Assert.Equal((0, 1), (wardSummary.Open, wardSummary.Reported));
        Assert.Contains("from", (await _ctx.CreateRepairService().SummaryAsync(new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 1), CancellationToken.None)).Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task List_ByEquipmentGroup_MedicalAndItSeparated()
    {
        // Quyết định 74: phòng quản lý thiết bị y tế lọc phiếu sửa chữa thiết bị y tế (theo nhóm của loại thiết bị).
        var monitorType = EquipmentType.Create("MON", "Monitor theo dõi", hasStorage: false, 8, _ctx.Clock.UtcNow, EquipmentGroup.Medical);
        _ctx.Store.EquipmentTypes.Add(monitorType);
        var monitor = AddAsset(_ward, "MON-NOI-2026-00001", type: monitorType);

        ActAsNurse();
        var printerTicket = await ReportAsync(AddAsset(_ward));
        var monitorTicket = await ReportAsync(monitor);

        ActAsIt();
        var service = _ctx.CreateRepairService();
        Assert.Equal(2, Ok(await service.ListAsync(new(null), CancellationToken.None)).TotalCount);
        Assert.Equal(
            [monitorTicket.Number],
            Ok(await service.ListAsync(new(null, Group: EquipmentGroup.Medical), CancellationToken.None)).Items.Select(i => i.Number));
        Assert.Equal(
            [printerTicket.Number],
            Ok(await service.ListAsync(new(null, Group: EquipmentGroup.It), CancellationToken.None)).Items.Select(i => i.Number));
    }

    [Fact]
    public async Task SlaSettings_ValidatedAndUsed()
    {
        ActAsIt();
        var settings = _ctx.CreateEquipmentSettingsService();
        var invalid = await settings.UpdateAsync(
            EquipmentSettings.Default with { WorkdayStart = "17:00", WorkdayEnd = "07:00", WorkDays = "", SlaLowHours = 0, AutoAcceptDays = 31 },
            CancellationToken.None);
        Assert.Equal(
            ["autoAcceptDays", "slaLowHours", "workDays", "workdayEnd"],
            invalid.Error!.FieldErrors!.Keys.Order(StringComparer.Ordinal));

        // Giờ hành chính 7:30–16:30, thứ Hai đến thứ Sáu, mức Cao 4 giờ: báo 15:00 thứ Sáu (còn 1,5 giờ), bỏ thứ Bảy, Chủ nhật,
        // thứ Hai 2,5 giờ → 10:00 thứ Hai.
        var saved = Ok(await settings.UpdateAsync(
            EquipmentSettings.Default with { WorkdayStart = "7:30", WorkdayEnd = "16:30", WorkDays = "5, 1,2,3,4", SlaHighHours = 4 },
            CancellationToken.None));
        Assert.Equal(("07:30", "1,2,3,4,5"), (saved.Values.WorkdayStart, saved.Values.WorkDays));
        _ctx.Clock.UtcNow = Local(4, 15);
        ActAsNurse();
        Assert.Equal(Local(7, 10), (await ReportAsync(AddAsset(_ward))).DueAtUtc);
    }
}
