using Consent.Application.Attendance;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Attendance;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Điểm danh vào/ra (quyết định 81b): Phòng TCCB khai báo cơ sở, khoa/phòng, người được miễn, ngày bắt đầu tính công theo điểm danh;
/// nhân viên đăng ký điện thoại trong mạng bệnh viện, Phòng TCCB duyệt (mỗi người một điện thoại); điểm danh phải dùng mạng bệnh viện
/// và đúng điện thoại đã duyệt, quét mã QR thì mã phải đúng và còn hạn; giải trình đi trễ, về sớm do người chấm công của khoa duyệt;
/// bảng chấm công tính ô theo điểm danh từ ngày áp dụng. Dữ liệu giả lập, địa chỉ mạng ví dụ.
/// </summary>
public sealed class AttendancePunchServiceTests
{
    private const string Inside = "192.168.1.20";
    private const string Outside = "203.0.113.7";

    private readonly AppTestContext _ctx = new();
    private readonly Department _ward;
    private readonly Department _surgery;
    private readonly User _nurse;
    private readonly User _keeper;
    private readonly User _hr;
    private readonly User _station;
    private readonly User _surgeryKeeper;

    public AttendancePunchServiceTests()
    {
        SetLocal(10, 15, 7, 28);
        _ward = _ctx.AddDepartment("NOI", "Khoa Nội (giả lập)");
        _surgery = _ctx.AddDepartment("NGOAI", "Khoa Ngoại (giả lập)");
        _nurse = _ctx.AddUser("dieuduong.a", SystemRoles.Nurse, departmentId: _ward.Id);
        _keeper = _ctx.AddUser("chamcong.noi", SystemRoles.AttendanceKeeper, departmentId: _ward.Id);
        _hr = _ctx.AddUser("tccb.chamcong", SystemRoles.AttendanceHr);
        _station = _ctx.AddUser("manhinh.diemdanh.noi", SystemRoles.AttendanceStation, departmentId: _ward.Id);
        _surgeryKeeper = _ctx.AddUser("chamcong.ngoai", SystemRoles.AttendanceKeeper, departmentId: _surgery.Id);
        _ctx.Store.AttendanceSymbols.AddRange(AttendanceSymbol.CreateDefaults(_ctx.Clock.UtcNow));
        _ctx.Store.AttendanceCampuses.Add(
            AttendanceCampus.Create(AttendanceCampus.DefaultId, "Cơ sở 1", AttendanceWorkHours.Default, 1, _ctx.Clock.UtcNow));
        _ctx.Request.IpAddress = Inside;
    }

    private AttendancePunchService Punches => _ctx.CreateAttendancePunchService();

    private AttendanceService Attendance => _ctx.CreateAttendanceService();

    private static DateOnly D(int month, int day) => new(2026, month, day);

    /// <summary>Giờ bệnh viện (UTC+7) của đồng hồ giả lập.</summary>
    private void SetLocal(int month, int day, int hour, int minute, int second = 0) =>
        _ctx.Clock.UtcNow = new DateTimeOffset(2026, month, day, hour, minute, second, TimeSpan.FromHours(7)).ToUniversalTime();

    private void ConfigureNetworks() =>
        _ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.NetworkAccessNetworks, "192.168.1.0/24", _ctx.Clock.UtcNow));

    private void SetPunchFrom(DateOnly date) =>
        _ctx.Store.SystemSettings.Add(SystemSetting.Create(
            AttendanceSettings.PunchFromDateKey, date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), _ctx.Clock.UtcNow));

    private void ActAs(User user)
    {
        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = user.UserName;
        _ctx.CurrentUser.DepartmentId = user.DepartmentId;
        _ctx.CurrentUser.AdditionalDepartmentIds.Clear();
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in user.RoleIds.SelectMany(id => _ctx.Store.Roles.Single(r => r.Id == id).PermissionCodes))
        {
            _ctx.CurrentUser.Permissions.Add(permission);
        }
    }

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess ? result.Value : throw new Xunit.Sdk.XunitException($"{result.Error!.Code}: {result.Error.Message}");

    private static void Fails<T>(Result<T> result, ErrorType type, string code)
    {
        Assert.True(result.IsFailure, "Phải báo lỗi.");
        Assert.Equal((type, code), (result.Error!.Type, result.Error.Code));
    }

    /// <summary>Nhân viên đăng ký điện thoại, Phòng TCCB duyệt; trả về khóa của điện thoại.</summary>
    private async Task<string> ApprovedDeviceAsync(User user, string name = "Android · Chrome")
    {
        ActAs(user);
        var registered = Ok(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest(name), CancellationToken.None));
        ActAs(_hr);
        Ok(await Punches.ApproveDeviceAsync(registered.Device.Id, CancellationToken.None));
        ActAs(user);
        return registered.Token;
    }

    private void AddPunch(User user, int month, int day, int hour, int minute) =>
        _ctx.Store.AttendancePunches.Add(AttendancePunch.Create(
            user.Id, new DateTimeOffset(2026, month, day, hour, minute, 0, TimeSpan.FromHours(7)), AttendancePunchMethod.Phone, null, null, Inside));

    [Fact]
    public async Task Campuses_DepartmentRules_Exemptions_Settings_OnlyHrChanges()
    {
        ActAs(_hr);
        var second = Ok(await Punches.CreateCampusAsync(
            new AttendanceCampusRequest(" Cơ sở 2 (giả lập) ", "7:00", "11:00", "13:00", "16:30", 10, 2), CancellationToken.None));
        Assert.Equal(("Cơ sở 2 (giả lập)", "07:00", "16:30", 10, 0), (second.Name, second.MorningStart, second.AfternoonEnd, second.GraceMinutes, second.DepartmentCount));

        var badTime = await Punches.CreateCampusAsync(new AttendanceCampusRequest("Cơ sở 3", "7h", "11:00", "13:00", "17:00", 5, 3), CancellationToken.None);
        Fails(badTime, ErrorType.Validation, "validation");
        Assert.Contains("morningStart", badTime.Error!.FieldErrors!.Keys);
        Assert.Contains("graceMinutes", (await Punches.CreateCampusAsync(
            new AttendanceCampusRequest("Cơ sở 3", "07:00", "11:00", "13:00", "17:00", 200, 3), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("afternoonStart", (await Punches.CreateCampusAsync(
            new AttendanceCampusRequest("Cơ sở 3", "07:00", "13:30", "13:00", "17:00", 5, 3), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("name", (await Punches.CreateCampusAsync(
            new AttendanceCampusRequest("cơ sở 1", "07:00", "11:00", "13:00", "17:00", 5, 3), CancellationToken.None)).Error!.FieldErrors!.Keys);

        // Khoa Nội thuộc cơ sở 2, làm sáng thứ Bảy; khoa chưa khai báo dùng cơ sở đầu danh mục, không làm thứ Bảy.
        var ward = Ok(await Punches.UpdateDepartmentRuleAsync(_ward.Id, new AttendanceDepartmentRuleRequest(second.Id, AttendanceSaturday.Morning), CancellationToken.None));
        Assert.Equal(("Cơ sở 2 (giả lập)", AttendanceSaturday.Morning), (ward.CampusName, ward.Saturday));
        var all = Ok(await Punches.ListDepartmentRulesAsync(CancellationToken.None));
        Assert.Equal(("Cơ sở 1", AttendanceSaturday.None, (Guid?)null), (all.Single(r => r.DepartmentId == _surgery.Id).CampusName,
            all.Single(r => r.DepartmentId == _surgery.Id).Saturday, all.Single(r => r.DepartmentId == _surgery.Id).CampusId));
        Assert.Equal(1, Ok(await Punches.ListCampusesAsync(CancellationToken.None)).Single(c => c.Id == second.Id).DepartmentCount);
        Fails(await Punches.UpdateDepartmentRuleAsync(_ward.Id, new AttendanceDepartmentRuleRequest(Guid.NewGuid(), AttendanceSaturday.None), CancellationToken.None),
            ErrorType.Validation, "validation");
        Fails(await Punches.UpdateDepartmentRuleAsync(Guid.NewGuid(), new AttendanceDepartmentRuleRequest(null, AttendanceSaturday.None), CancellationToken.None),
            ErrorType.NotFound, "attendance.department.not_found");

        // Không xóa cơ sở đang có khoa/phòng; phải còn ít nhất một cơ sở.
        Fails(await Punches.DeleteCampusAsync(second.Id, CancellationToken.None), ErrorType.BusinessRule, "attendance.campus.in_use");
        Ok(await Punches.UpdateDepartmentRuleAsync(_ward.Id, new AttendanceDepartmentRuleRequest(null, AttendanceSaturday.Morning), CancellationToken.None));
        Assert.True(Ok(await Punches.DeleteCampusAsync(second.Id, CancellationToken.None)));
        Fails(await Punches.DeleteCampusAsync(AttendanceCampus.DefaultId, CancellationToken.None), ErrorType.BusinessRule, "attendance.campus.last");

        // Người được miễn điểm danh.
        var exemption = Ok(await Punches.AddExemptionAsync(new AttendanceExemptionRequest(_keeper.Id, "Lãnh đạo khoa (giả lập)"), CancellationToken.None));
        Assert.Equal(("chamcong.noi Demo", "Khoa Nội (giả lập)", "Lãnh đạo khoa (giả lập)"), (exemption.FullName, exemption.DepartmentName, exemption.Note));
        Fails(await Punches.AddExemptionAsync(new AttendanceExemptionRequest(_keeper.Id, null), CancellationToken.None), ErrorType.Conflict, "attendance.exemption.exists");
        Fails(await Punches.AddExemptionAsync(new AttendanceExemptionRequest(Guid.NewGuid(), null), CancellationToken.None), ErrorType.Validation, "validation");
        Assert.Single(Ok(await Punches.ListExemptionsAsync(CancellationToken.None)));

        // Ngày bắt đầu tính công theo điểm danh: không chọn ngày đã qua; để trống là thôi.
        Fails(await Punches.UpdateSettingsAsync(new AttendancePunchSettingsRequest(D(10, 14)), CancellationToken.None), ErrorType.Validation, "validation");
        var saved = Ok(await Punches.UpdateSettingsAsync(new AttendancePunchSettingsRequest(D(10, 15)), CancellationToken.None));
        Assert.Equal((D(10, 15), false), (saved.PunchFromDate!.Value, saved.NetworksConfigured));
        SetLocal(10, 20, 8, 0);
        Assert.Equal(D(10, 15), Ok(await Punches.UpdateSettingsAsync(new AttendancePunchSettingsRequest(D(10, 15)), CancellationToken.None)).PunchFromDate);
        Assert.Null(Ok(await Punches.UpdateSettingsAsync(new AttendancePunchSettingsRequest(null), CancellationToken.None)).PunchFromDate);
        Assert.DoesNotContain(_ctx.Store.SystemSettings, x => x.Key == AttendanceSettings.PunchFromDateKey);

        // Người chấm công chỉ xem; nhân viên không xem danh sách khoa/phòng, người được miễn.
        ActAs(_keeper);
        Fails(await Punches.CreateCampusAsync(new AttendanceCampusRequest("X", "07:00", "11:00", "13:00", "17:00", 5, 3), CancellationToken.None),
            ErrorType.Forbidden, "attendance.forbidden");
        Assert.Equal([_ward.Id], Ok(await Punches.ListDepartmentRulesAsync(CancellationToken.None)).Select(r => r.DepartmentId));
        Fails(await Punches.UpdateSettingsAsync(new AttendancePunchSettingsRequest(null), CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        Fails(await Punches.RemoveExemptionAsync(_keeper.Id, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        ActAs(_nurse);
        Fails(await Punches.ListDepartmentRulesAsync(CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        Fails(await Punches.ListExemptionsAsync(CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        Assert.Single(Ok(await Punches.ListCampusesAsync(CancellationToken.None)));
        ActAs(_hr);
        Assert.True(Ok(await Punches.RemoveExemptionAsync(_keeper.Id, CancellationToken.None)));
        Fails(await Punches.RemoveExemptionAsync(_keeper.Id, CancellationToken.None), ErrorType.NotFound, "attendance.exemption.not_found");
    }

    [Fact]
    public async Task RegisterDevice_OnlyOnHospitalNetwork_HrApproves_OneDevicePerPerson()
    {
        ActAs(_nurse);
        Fails(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("Điện thoại"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.no_networks");
        ConfigureNetworks();
        _ctx.Request.IpAddress = Outside;
        Fails(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("Điện thoại"), CancellationToken.None),
            ErrorType.Forbidden, "attendance.punch.outside_network");
        _ctx.Request.IpAddress = Inside;
        Fails(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("  "), CancellationToken.None), ErrorType.Validation, "validation");

        var first = Ok(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("Android · Chrome"), CancellationToken.None));
        Assert.Equal(43, first.Token.Length);
        Assert.Equal((AttendanceDeviceStatus.Pending, Inside, "dieuduong.a Demo", "Khoa Nội (giả lập)"),
            (first.Device.Status, first.Device.RegisteredFromAddress, first.Device.FullName, first.Device.DepartmentName));
        var stored = _ctx.Store.AttendanceDevices.Single();
        Assert.NotEqual(first.Token, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);

        // Đăng ký lại khi còn chờ: đăng ký cũ bị thay.
        var second = Ok(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("iPhone · Safari"), CancellationToken.None));
        Assert.NotEqual(first.Token, second.Token);
        Assert.Equal(AttendanceDeviceStatus.Revoked, _ctx.Store.AttendanceDevices.Single(d => d.Id == first.Device.Id).Status);

        // Chỉ Phòng TCCB duyệt.
        ActAs(_keeper);
        Fails(await Punches.ApproveDeviceAsync(second.Device.Id, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        Fails(await Punches.ListDevicesAsync(null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        ActAs(_hr);
        Assert.Equal([second.Device.Id], Ok(await Punches.ListDevicesAsync(AttendanceDeviceStatus.Pending, CancellationToken.None)).Select(d => d.Id));
        var approved = Ok(await Punches.ApproveDeviceAsync(second.Device.Id, CancellationToken.None));
        Assert.Equal((AttendanceDeviceStatus.Approved, "tccb.chamcong Demo"), (approved.Status, approved.DecidedByName));
        Fails(await Punches.ApproveDeviceAsync(second.Device.Id, CancellationToken.None), ErrorType.BusinessRule, "attendance.device.state");
        Fails(await Punches.ApproveDeviceAsync(Guid.NewGuid(), CancellationToken.None), ErrorType.NotFound, "attendance.device.not_found");

        // Đổi điện thoại: điện thoại cũ vẫn dùng được đến khi điện thoại mới được duyệt.
        ActAs(_nurse);
        var third = Ok(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("Điện thoại mới"), CancellationToken.None));
        Assert.Equal(AttendanceDeviceStatus.Approved, _ctx.Store.AttendanceDevices.Single(d => d.Id == second.Device.Id).Status);
        ActAs(_hr);
        Fails(await Punches.RejectDeviceAsync(third.Device.Id, new AttendanceDecisionRequest(" "), CancellationToken.None), ErrorType.Validation, "validation");
        Ok(await Punches.ApproveDeviceAsync(third.Device.Id, CancellationToken.None));
        var old = _ctx.Store.AttendanceDevices.Single(d => d.Id == second.Device.Id);
        Assert.Equal((AttendanceDeviceStatus.Revoked, "Thay bằng điện thoại mới được duyệt."), (old.Status, old.DecisionNote));
        Fails(await Punches.RejectDeviceAsync(third.Device.Id, new AttendanceDecisionRequest("Không đúng"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.device.state");

        // Phòng TCCB không duyệt (kèm lý do); nhân viên tự gỡ điện thoại của mình, không gỡ được của người khác.
        ActAs(_keeper);
        var keeperDevice = Ok(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("Điện thoại khoa"), CancellationToken.None));
        ActAs(_hr);
        var rejected = Ok(await Punches.RejectDeviceAsync(keeperDevice.Device.Id, new AttendanceDecisionRequest("Máy dùng chung của khoa (giả lập)"), CancellationToken.None));
        Assert.Equal((AttendanceDeviceStatus.Rejected, "Máy dùng chung của khoa (giả lập)"), (rejected.Status, rejected.DecisionNote));
        ActAs(_keeper);
        Fails(await Punches.RevokeMyDeviceAsync(third.Device.Id, CancellationToken.None), ErrorType.NotFound, "attendance.device.not_found");
        ActAs(_nurse);
        Assert.Equal(AttendanceDeviceStatus.Revoked, Ok(await Punches.RevokeMyDeviceAsync(third.Device.Id, CancellationToken.None)).Status);
        Fails(await Punches.RevokeMyDeviceAsync(third.Device.Id, CancellationToken.None), ErrorType.BusinessRule, "attendance.device.state");
        ActAs(_hr);
        Assert.Equal(
            [AttendanceDeviceStatus.Rejected, AttendanceDeviceStatus.Revoked, AttendanceDeviceStatus.Revoked, AttendanceDeviceStatus.Revoked],
            Ok(await Punches.ListDevicesAsync(null, CancellationToken.None)).Select(d => d.Status).Order());
        Fails(await Punches.RevokeDeviceAsync(third.Device.Id, new AttendanceDecisionRequest(null), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.device.state");
    }

    [Fact]
    public async Task Punch_NeedsHospitalNetworkAndOwnApprovedDevice_QrMustBeValidAndFresh_RepeatWithinMinuteIgnored()
    {
        ConfigureNetworks();
        SetPunchFrom(D(10, 12));
        ActAs(_nurse);
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(null), null, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.device_unregistered");
        var pending = Ok(await Punches.RegisterDeviceAsync(new AttendanceDeviceRegisterRequest("Điện thoại"), CancellationToken.None));
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(null), pending.Token, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.device_pending");
        var token = await ApprovedDeviceAsync(_nurse);
        var keeperToken = await ApprovedDeviceAsync(_keeper);

        // Đăng nhập tài khoản người khác trên điện thoại của mình (điểm danh hộ): không được.
        ActAs(_nurse);
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(null), keeperToken, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.device_unregistered");
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(null), "khoa sai dạng!", CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.device_unregistered");
        _ctx.Request.IpAddress = Outside;
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(null), token, CancellationToken.None),
            ErrorType.Forbidden, "attendance.punch.outside_network");
        _ctx.Request.IpAddress = Inside;

        // Bấm trên điện thoại lúc 7:28; bấm lại sau 30 giây không ghi thêm.
        var phone = Ok(await Punches.PunchAsync(new AttendancePunchRequest(null), token, CancellationToken.None));
        Assert.Equal((AttendancePunchMethod.Phone, new TimeOnly(7, 28), false, (Guid?)null), (phone.Punch.Method, phone.Punch.Time, phone.Duplicate, phone.Punch.DepartmentId));
        Assert.Equal((AttendancePunchDayStatus.InProgress, (TimeOnly?)new TimeOnly(7, 28)), (phone.Day.Status, phone.Day.In));
        SetLocal(10, 15, 7, 28, 30);
        var again = Ok(await Punches.PunchAsync(new AttendancePunchRequest(null), token, CancellationToken.None));
        Assert.True(again.Duplicate);
        Assert.Equal(phone.Punch.OccurredAtUtc, again.Punch.OccurredAtUtc);
        Assert.Single(_ctx.Store.AttendancePunches);
        Assert.Equal(_ctx.Store.AttendanceDevices.Single(d => d.UserId == _nurse.Id && d.IsApproved).Id, _ctx.Store.AttendancePunches.Single().DeviceId);

        // Màn hình điểm danh của khoa Nội hiện mã; nhân viên quét lúc 17:01 (giờ ra).
        SetLocal(10, 15, 17, 1);
        ActAs(_station);
        var code = Ok(await Punches.StationCodeAsync(CancellationToken.None));
        Assert.Equal((_ward.Id, "Khoa Nội (giả lập)", 30, AttendancePunchService.QrCodeLength), (code.DepartmentId, code.DepartmentName, code.StepSeconds, code.Code.Length));
        Assert.True(code.ExpiresAtUtc > _ctx.Clock.UtcNow && code.ExpiresAtUtc <= _ctx.Clock.UtcNow.AddSeconds(30));
        ActAs(_nurse);
        var bad = (code.Code[0] == '0' ? "1" : "0") + code.Code[1..];
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, code.Step, bad)), token, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_invalid");
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_surgery.Id, code.Step, code.Code)), token, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_invalid");
        var unknown = Guid.NewGuid();
        var forged = new FakeBlindIndexer().Compute(AttendanceQr.Payload(unknown, code.Step, code.Seq))[..AttendancePunchService.QrCodeLength];
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(unknown, code.Step, forged)), token, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_invalid");
        var qr = Ok(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, code.Step, code.Code.ToUpperInvariant())), token, CancellationToken.None));
        Assert.Equal((AttendancePunchMethod.Qr, (Guid?)_ward.Id, "Khoa Nội (giả lập)", false), (qr.Punch.Method, qr.Punch.DepartmentId, qr.Punch.DepartmentName, qr.Duplicate));
        Assert.Equal((AttendancePunchDayStatus.Complete, true, true, 0, 0), (qr.Day.Status, qr.Day.MorningPresent, qr.Day.AfternoonPresent, qr.Day.LateMinutes, qr.Day.EarlyMinutes));

        // Mã đã đổi quá 2 phút: hết hạn (chụp mã gửi người ở nơi khác không dùng được).
        SetLocal(10, 15, 17, 4);
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, code.Step, code.Code)), token, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_expired");
        Assert.Equal(2, _ctx.Store.AttendancePunches.Count);

        // Màn hình điểm danh: chỉ tài khoản màn hình, phải có khoa/phòng chính.
        Fails(await Punches.StationCodeAsync(CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        var lost = _ctx.AddUser("manhinh.chuagan", SystemRoles.AttendanceStation);
        ActAs(lost);
        Fails(await Punches.StationCodeAsync(CancellationToken.None), ErrorType.BusinessRule, "attendance.station.no_department");
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(null), token, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
    }

    [Fact]
    public async Task QrCode_IsSingleUse_ScreenShowsNextCodeRightAway_RepeatWithinMinuteDoesNotUseCode()
    {
        ConfigureNetworks();
        SetPunchFrom(D(10, 12));
        var nurseToken = await ApprovedDeviceAsync(_nurse);
        var keeperToken = await ApprovedDeviceAsync(_keeper);
        SetLocal(10, 15, 7, 20);

        ActAs(_station);
        var first = Ok(await Punches.StationCodeAsync(CancellationToken.None));
        Assert.Equal(0, first.Seq);
        Assert.Equal(first, Ok(await Punches.StationCodeAsync(CancellationToken.None)));

        // Điều dưỡng quét mã đầu: mã bị khóa, màn hình hiện ngay mã kế tiếp (cùng bước 30 giây, số thứ tự 1).
        ActAs(_nurse);
        Ok(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, first.Step, first.Code, first.Seq)), nurseToken, CancellationToken.None));
        var use = Assert.Single(_ctx.Store.AttendanceQrUses);
        Assert.Equal((AttendanceQrKind.Station, _ward.Id, first.Step, 0, _nurse.Id), (use.Kind, use.ScopeId, use.Step, use.Seq, use.UsedByUserId));
        ActAs(_station);
        var second = Ok(await Punches.StationCodeAsync(CancellationToken.None));
        Assert.Equal((first.Step, 1), (second.Step, second.Seq));
        Assert.NotEqual(first.Code, second.Code);

        // Người khác dùng lại mã đã quét (vd. ảnh chụp): bị từ chối, không ghi giờ.
        ActAs(_keeper);
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, first.Step, first.Code, first.Seq)), keeperToken, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_used");
        Assert.Single(_ctx.Store.AttendancePunches);
        // Sửa số thứ tự để ghép với mã cũ: sai mã.
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, first.Step, first.Code, 1)), keeperToken, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_invalid");
        Fails(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, first.Step, first.Code, -1)), keeperToken, CancellationToken.None),
            ErrorType.BusinessRule, "attendance.punch.qr_invalid");

        // Điều dưỡng quét lại trong 1 phút: trùng, không ghi thêm và không làm mất mã đang hiện của người kế tiếp.
        ActAs(_nurse);
        Assert.True(Ok(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, second.Step, second.Code, second.Seq)), nurseToken, CancellationToken.None)).Duplicate);
        Assert.Single(_ctx.Store.AttendanceQrUses);

        // Người kế tiếp quét mã mới được; màn hình lại đổi.
        ActAs(_keeper);
        Assert.False(Ok(await Punches.PunchAsync(new AttendancePunchRequest(new AttendanceQrRequest(_ward.Id, second.Step, second.Code, second.Seq)), keeperToken, CancellationToken.None)).Duplicate);
        Assert.Equal(2, _ctx.Store.AttendancePunches.Count);
        ActAs(_station);
        Assert.Equal(2, Ok(await Punches.StationCodeAsync(CancellationToken.None)).Seq);

        // Sang bước 30 giây mới: số thứ tự bắt đầu lại từ 0.
        SetLocal(10, 15, 7, 21);
        var next = Ok(await Punches.StationCodeAsync(CancellationToken.None));
        Assert.Equal(0, next.Seq);
        Assert.True(next.Step > first.Step);
    }

    [Fact]
    public async Task Me_ShowsNetworkDeviceAndToday_CanPunchOnlyOnRegisteredPhoneInHospital()
    {
        ConfigureNetworks();
        ActAs(_nurse);
        var before = Ok(await Punches.MeAsync(null, CancellationToken.None));
        Assert.Equal((D(10, 15), true, true, false, false, (AttendanceDeviceDto?)null), (before.Today, before.NetworksConfigured, before.InsideNetwork, before.CanPunch, before.ThisDevice, before.Device));
        Assert.Equal(("Cơ sở 1", "07:30", "11:30", "13:30", "17:00", 5), (before.CampusName, before.MorningStart, before.MorningEnd, before.AfternoonStart, before.AfternoonEnd, before.GraceMinutes));
        Assert.Equal([AttendanceHalf.Morning, AttendanceHalf.Afternoon], before.RequiredHalves);
        Assert.Equal(AttendancePunchDayStatus.NotRequired, before.Day.Status);

        var token = await ApprovedDeviceAsync(_nurse);
        var me = Ok(await Punches.MeAsync(token, CancellationToken.None));
        Assert.Equal((true, true, AttendanceDeviceStatus.Approved), (me.CanPunch, me.ThisDevice, me.Device!.Status));
        var otherPhone = Ok(await Punches.MeAsync("khac-dien-thoai-da-dang-ky", CancellationToken.None));
        Assert.Equal((false, false), (otherPhone.CanPunch, otherPhone.ThisDevice));
        _ctx.Request.IpAddress = Outside;
        var outside = Ok(await Punches.MeAsync(token, CancellationToken.None));
        Assert.Equal((false, false, true), (outside.InsideNetwork, outside.CanPunch, outside.ThisDevice));
        _ctx.Request.IpAddress = Inside;

        SetPunchFrom(D(10, 12));
        Ok(await Punches.PunchAsync(new AttendancePunchRequest(null), token, CancellationToken.None));
        var today = Ok(await Punches.MeAsync(token, CancellationToken.None));
        Assert.Equal((AttendancePunchDayStatus.InProgress, 1, D(10, 12)), (today.Day.Status, today.Punches.Count, today.PunchFromDate!.Value));

        ActAs(_station);
        Fails(await Punches.MeAsync(null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
    }

    [Fact]
    public async Task Explanation_OnlyWhenBeyondGrace_KeeperOfDepartmentDecides_OncePerKind()
    {
        SetPunchFrom(D(10, 12));
        AddPunch(_nurse, 10, 13, 7, 50);
        AddPunch(_nurse, 10, 13, 17, 0);
        AddPunch(_nurse, 10, 14, 7, 34);
        AddPunch(_nurse, 10, 14, 16, 30);
        ActAs(_nurse);

        Fails(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Early, "Lý do"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.explanation.not_needed");
        Fails(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 14), AttendanceExplanationKind.Late, "Lý do"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.explanation.not_needed");
        Fails(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 16), AttendanceExplanationKind.Late, "Lý do"), CancellationToken.None),
            ErrorType.Validation, "validation");
        Fails(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, " "), CancellationToken.None),
            ErrorType.Validation, "validation");

        var late = Ok(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, "Kẹt xe (giả lập)"), CancellationToken.None));
        Assert.Equal((20, AttendanceExplanationStatus.Pending, _ward.Id, "Khoa Nội (giả lập)", false),
            (late.Minutes, late.Status, late.DepartmentId, late.DepartmentName, late.CanDecide));
        Fails(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, "Lần hai"), CancellationToken.None),
            ErrorType.Conflict, "attendance.explanation.exists");
        var early = Ok(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 14), AttendanceExplanationKind.Early, "Đưa con đi khám (giả lập)"), CancellationToken.None));
        Assert.Equal(30, early.Minutes);

        // Người chấm công khoa khác không thấy; Phòng TCCB thấy nhưng không duyệt; người chấm công khoa Nội duyệt.
        ActAs(_surgeryKeeper);
        Assert.Empty(Ok(await Punches.ListExplanationsAsync(null, CancellationToken.None)));
        Fails(await Punches.AcceptExplanationAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None),
            ErrorType.NotFound, "attendance.explanation.not_found");
        ActAs(_hr);
        Assert.Equal(2, Ok(await Punches.ListExplanationsAsync(AttendanceExplanationStatus.Pending, CancellationToken.None)).Count);
        Fails(await Punches.AcceptExplanationAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None),
            ErrorType.Forbidden, "attendance.forbidden");
        ActAs(_nurse);
        Fails(await Punches.ListExplanationsAsync(null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        ActAs(_keeper);
        var pending = Ok(await Punches.ListExplanationsAsync(AttendanceExplanationStatus.Pending, CancellationToken.None));
        Assert.All(pending, e => Assert.True(e.CanDecide));
        var accepted = Ok(await Punches.AcceptExplanationAsync(late.Id, new AttendanceDecisionRequest(" "), CancellationToken.None));
        Assert.Equal((AttendanceExplanationStatus.Accepted, "chamcong.noi Demo", (string?)null), (accepted.Status, accepted.DecidedByName, accepted.DecisionNote));
        Fails(await Punches.RejectExplanationAsync(late.Id, new AttendanceDecisionRequest("Đổi ý"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.explanation.decided");
        Fails(await Punches.RejectExplanationAsync(early.Id, new AttendanceDecisionRequest(" "), CancellationToken.None), ErrorType.Validation, "validation");
        var rejected = Ok(await Punches.RejectExplanationAsync(early.Id, new AttendanceDecisionRequest("Không báo trước (giả lập)"), CancellationToken.None));
        Assert.Equal(AttendanceExplanationStatus.Rejected, rejected.Status);

        // Không có khoa/phòng chính: chưa giải trình được.
        var nobody = _ctx.AddUser("khongkhoa", SystemRoles.Nurse);
        ActAs(nobody);
        Fails(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, "Lý do"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.no_department");
    }

    [Fact]
    public async Task Explanation_NotSelfApproved_HeadOrOtherKeeperDecides_HrDecidesKeepersOnly()
    {
        // Quyết định 88: người chấm công không tự duyệt giải trình của mình; Trưởng khoa (người chấm công khác của khoa) hoặc Phòng TCCB
        // duyệt; Phòng TCCB không duyệt giải trình của nhân viên (người chấm công của khoa duyệt).
        SetPunchFrom(D(10, 12));
        var head = _ctx.AddUser("truongkhoa.noi", SystemRoles.DepartmentHead, departmentId: _ward.Id);
        AddPunch(_keeper, 10, 13, 7, 50);
        AddPunch(_keeper, 10, 13, 17, 0);
        AddPunch(_keeper, 10, 14, 7, 30);
        AddPunch(_keeper, 10, 14, 16, 30);
        AddPunch(_nurse, 10, 13, 7, 50);
        AddPunch(_nurse, 10, 13, 17, 0);
        ActAs(_keeper);
        var late = Ok(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, "Kẹt xe (giả lập)"), CancellationToken.None));
        var early = Ok(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 14), AttendanceExplanationKind.Early, "Họp ở Sở (giả lập)"), CancellationToken.None));
        Assert.False(late.CanDecide);
        Assert.All(Ok(await Punches.ListExplanationsAsync(AttendanceExplanationStatus.Pending, CancellationToken.None)), e => Assert.False(e.CanDecide));
        Fails(await Punches.AcceptExplanationAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.explanation.own");
        Fails(await Punches.RejectExplanationAsync(early.Id, new AttendanceDecisionRequest("Tự không chấp nhận"), CancellationToken.None),
            ErrorType.BusinessRule, "attendance.explanation.own");
        ActAs(_nurse);
        var nurseLate = Ok(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, "Kẹt xe (giả lập)"), CancellationToken.None));

        ActAs(_hr);
        var forHr = Ok(await Punches.ListExplanationsAsync(AttendanceExplanationStatus.Pending, CancellationToken.None)).ToDictionary(e => e.Id, e => e.CanDecide);
        Assert.Equal((true, true, false), (forHr[late.Id], forHr[early.Id], forHr[nurseLate.Id]));
        Fails(await Punches.AcceptExplanationAsync(nurseLate.Id, new AttendanceDecisionRequest(null), CancellationToken.None),
            ErrorType.Forbidden, "attendance.forbidden");
        var accepted = Ok(await Punches.AcceptExplanationAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Assert.Equal((AttendanceExplanationStatus.Accepted, "tccb.chamcong Demo"), (accepted.Status, accepted.DecidedByName));

        // Trưởng khoa duyệt giải trình của người chấm công và của nhân viên khoa mình.
        ActAs(head);
        Assert.All(Ok(await Punches.ListExplanationsAsync(AttendanceExplanationStatus.Pending, CancellationToken.None)), e => Assert.True(e.CanDecide));
        Assert.Equal(AttendanceExplanationStatus.Rejected,
            Ok(await Punches.RejectExplanationAsync(early.Id, new AttendanceDecisionRequest("Không báo trước (giả lập)"), CancellationToken.None)).Status);
        Assert.Equal(AttendanceExplanationStatus.Accepted,
            Ok(await Punches.AcceptExplanationAsync(nurseLate.Id, new AttendanceDecisionRequest(null), CancellationToken.None)).Status);

        // Người chấm công khoa khác vẫn không thấy, không duyệt.
        ActAs(_surgeryKeeper);
        Assert.Empty(Ok(await Punches.ListExplanationsAsync(null, CancellationToken.None)));
    }

    [Fact]
    public async Task Board_KeeperSeesTodayOfOwnDepartment_ExemptMarked_StationNotListed()
    {
        SetPunchFrom(D(10, 12));
        SetLocal(10, 15, 12, 0);
        AddPunch(_nurse, 10, 15, 7, 45);
        ActAs(_hr);
        Ok(await Punches.AddExemptionAsync(new AttendanceExemptionRequest(_keeper.Id, null), CancellationToken.None));

        ActAs(_keeper);
        var board = Ok(await Punches.BoardAsync(_ward.Id, null, CancellationToken.None));
        Assert.Equal((D(10, 15), "Khoa Nội (giả lập)", D(10, 12)), (board.Date, board.DepartmentName, board.PunchFromDate!.Value));
        Assert.Equal([_keeper.Id, _nurse.Id], board.Rows.Select(r => r.UserId));
        var nurse = board.Rows.Single(r => r.UserId == _nurse.Id);
        Assert.Equal((false, AttendancePunchDayStatus.InProgress, 15, true, 1), (nurse.Exempt, nurse.Day.Status, nurse.Day.LateMinutes, nurse.Day.LateBeyondGrace, nurse.Punches.Count));
        var keeper = board.Rows.Single(r => r.UserId == _keeper.Id);
        Assert.Equal((true, AttendancePunchDayStatus.NotRequired), (keeper.Exempt, keeper.Day.Status));

        var yesterday = Ok(await Punches.BoardAsync(_ward.Id, D(10, 14), CancellationToken.None));
        Assert.Equal(AttendancePunchDayStatus.NoPunch, yesterday.Rows.Single(r => r.UserId == _nurse.Id).Day.Status);

        ActAs(_surgeryKeeper);
        Fails(await Punches.BoardAsync(_ward.Id, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        ActAs(_nurse);
        Fails(await Punches.BoardAsync(_ward.Id, null, CancellationToken.None), ErrorType.Forbidden, "attendance.forbidden");
        ActAs(_hr);
        Assert.Equal(2, Ok(await Punches.BoardAsync(_ward.Id, null, CancellationToken.None)).Rows.Count);
        Fails(await Punches.BoardAsync(Guid.NewGuid(), null, CancellationToken.None), ErrorType.NotFound, "attendance.department.not_found");
    }

    [Fact]
    public async Task Sheet_FromPunchDate_CellsByPunches_SaturdayByDepartment_ExemptX_SummariesCountLateUnacceptedIncomplete()
    {
        // Điểm danh áp dụng từ thứ Hai 12/10/2026; hôm nay thứ Năm 15/10, 18:00. Khoa Nội làm sáng thứ Bảy.
        SetPunchFrom(D(10, 12));
        SetLocal(10, 15, 18, 0);
        _ctx.Store.AttendanceDepartmentRules.Add(AttendanceDepartmentRule.Create(_ward.Id, null, AttendanceSaturday.Morning, _ctx.Clock.UtcNow));
        _ctx.Store.AttendanceExemptions.Add(AttendanceExemption.Create(_keeper.Id, null, new AttendanceActor(_hr.Id, "Phòng TCCB (giả lập)"), _ctx.Clock.UtcNow));
        AddPunch(_nurse, 10, 12, 7, 28);
        AddPunch(_nurse, 10, 12, 17, 2);
        AddPunch(_nurse, 10, 13, 7, 50);   // trễ 20 phút
        AddPunch(_nurse, 10, 13, 17, 0);
        AddPunch(_nurse, 10, 14, 7, 30);   // quên điểm danh ra
        AddPunch(_nurse, 10, 15, 7, 29);
        AddPunch(_nurse, 10, 15, 17, 1);

        ActAs(_keeper);
        var sheet = Ok(await Attendance.CreateSheetAsync(new AttendanceCreateSheetRequest(_ward.Id, 2026, 10), CancellationToken.None));
        AttendanceCellDto Cell(User user, int day, AttendanceHalf half) =>
            sheet.Rows.Single(r => r.UserId == user.Id).Cells[AttendanceGrid.Index(sheet.FromDate, D(10, day), half)];
        (string?, string?, AttendanceCellSource) Day(User user, int day) =>
            (Cell(user, day, AttendanceHalf.Morning).Code, Cell(user, day, AttendanceHalf.Afternoon).Code, Cell(user, day, AttendanceHalf.Morning).Source);

        Assert.Equal(D(10, 12), sheet.PunchFromDate);
        Assert.Equal(("X", "X", AttendanceCellSource.Default), Day(_nurse, 9));
        Assert.Equal(("X", (string?)null, AttendanceCellSource.Default), Day(_nurse, 10));
        Assert.Equal(((string?)null, (string?)null, AttendanceCellSource.Default), Day(_nurse, 11));
        Assert.Equal(("X", "X", AttendanceCellSource.Punch), Day(_nurse, 12));
        Assert.Equal(("X", "X", AttendanceCellSource.Punch), Day(_nurse, 13));
        Assert.Equal(((string?)null, (string?)null, AttendanceCellSource.Punch), Day(_nurse, 14));
        Assert.Equal(("X", "X", AttendanceCellSource.Punch), Day(_nurse, 15));
        Assert.Equal(((string?)null, (string?)null, AttendanceCellSource.Default), Day(_nurse, 16));
        Assert.Equal(("X", "X", AttendanceCellSource.Default), Day(_keeper, 14));
        Assert.Equal(("X", "X", AttendanceCellSource.Default), Day(_keeper, 16));
        Assert.Equal(("X", (string?)null, AttendanceCellSource.Default), Day(_keeper, 17));
        Assert.Equal(new AttendancePunchSummaryDto(_nurse.Id, 1, 0, 1, 1), sheet.PunchSummaries.Single(p => p.UserId == _nurse.Id));
        Assert.Equal(new AttendancePunchSummaryDto(_keeper.Id, 0, 0, 0, 0), sheet.PunchSummaries.Single(p => p.UserId == _keeper.Id));

        // Nhân viên giải trình đi trễ, đề nghị sửa công ngày quên điểm danh ra; người chấm công chấp nhận, duyệt.
        ActAs(_nurse);
        var late = Ok(await Punches.ExplainAsync(new AttendanceExplanationRequest(D(10, 13), AttendanceExplanationKind.Late, "Kẹt xe (giả lập)"), CancellationToken.None));
        var correction = Ok(await Attendance.CreateCorrectionAsync(
            new AttendanceCorrectionRequest(D(10, 14), AttendanceCorrectionPart.WholeDay, "X", "Quên điểm danh ra (giả lập)"), CancellationToken.None));
        Assert.Equal("/", correction.CurrentCodes);
        var waiting = Ok(await Attendance.MeAsync(2026, 10, CancellationToken.None));
        Assert.Equal((AttendancePunchDayStatus.MissingOut, true), (waiting.Days.Single(d => d.Date == D(10, 14)).Punch!.Status, waiting.Days.Single(d => d.Date == D(10, 14)).PunchMissing));
        Assert.False(waiting.Days.Single(d => d.Date == D(10, 13)).PunchMissing);
        ActAs(_keeper);
        Ok(await Punches.AcceptExplanationAsync(late.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        Ok(await Attendance.ApproveCorrectionAsync(correction.Id, new AttendanceDecisionRequest(null), CancellationToken.None));
        sheet = Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None));
        Assert.Equal(("X", "X", AttendanceCellSource.Manual), Day(_nurse, 14));
        Assert.Equal(new AttendancePunchSummaryDto(_nurse.Id, 1, 0, 0, 0), sheet.PunchSummaries.Single(p => p.UserId == _nurse.Id));

        // Công của tôi: giờ vào/ra từng ngày, giải trình.
        ActAs(_nurse);
        var me = Ok(await Attendance.MeAsync(2026, 10, CancellationToken.None));
        Assert.Equal(D(10, 12), me.PunchFromDate);
        var day13 = me.Days.Single(d => d.Date == D(10, 13)).Punch!;
        Assert.Equal((AttendancePunchDayStatus.Complete, (TimeOnly?)new TimeOnly(7, 50), 20, true, AttendanceExplanationStatus.Accepted),
            (day13.Status, day13.In, day13.LateMinutes, day13.LateBeyondGrace, day13.LateExplanation!.Status));
        // Ngày quên điểm danh ra đã được sửa công (ô ghi tay): vẫn ghi thiếu giờ ra nhưng không còn báo thiếu.
        Assert.Equal((AttendancePunchDayStatus.MissingOut, false), (me.Days.Single(d => d.Date == D(10, 14)).Punch!.Status, me.Days.Single(d => d.Date == D(10, 14)).PunchMissing));
        Assert.Equal(AttendancePunchDayStatus.NotRequired, me.Days.Single(d => d.Date == D(10, 11)).Punch!.Status);
        Assert.Equal(AttendancePunchDayStatus.Upcoming, me.Days.Single(d => d.Date == D(10, 16)).Punch!.Status);
        Assert.Single(me.Explanations);
        Assert.Equal(("X", "X"), (me.Days.Single(d => d.Date == D(10, 12)).Morning, me.Days.Single(d => d.Date == D(10, 12)).Afternoon));

        // Chưa dùng điểm danh: không có giờ vào/ra, ô như trước.
        _ctx.Store.SystemSettings.RemoveAll(x => x.Key == AttendanceSettings.PunchFromDateKey);
        var before = Ok(await Attendance.MeAsync(2026, 10, CancellationToken.None));
        Assert.Null(before.PunchFromDate);
        Assert.Null(before.Days.Single(d => d.Date == D(10, 9)).Punch);
        Assert.NotNull(before.Days.Single(d => d.Date == D(10, 12)).Punch);
        Assert.Equal(AttendancePunchDayStatus.NotRequired, before.Days.Single(d => d.Date == D(10, 12)).Punch!.Status);
        Assert.Equal(("X", "X"), (before.Days.Single(d => d.Date == D(10, 16)).Morning, before.Days.Single(d => d.Date == D(10, 16)).Afternoon));
        ActAs(_keeper);
        Assert.All(Ok(await Attendance.GetSheetAsync(_ward.Id, 2026, 10, CancellationToken.None)).PunchSummaries, p => Assert.Equal(0, p.LateDays + p.Incomplete));
    }
}
