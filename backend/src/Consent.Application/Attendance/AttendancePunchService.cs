using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Personnel;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Điểm danh vào/ra (quyết định 81b). Nhân viên (<see cref="Permissions.AttendanceSelf"/>) đăng ký điện thoại khi đang dùng mạng của
/// bệnh viện, Phòng TCCB duyệt; điểm danh bằng cách quét mã QR trên màn hình điểm danh tại khoa (tài khoản
/// <see cref="Permissions.AttendanceStation"/>, mã đổi mỗi 30 giây) hoặc bấm trên điện thoại: phải dùng mạng của bệnh viện (các dải
/// mạng ở quyết định 80) và đúng điện thoại đã đăng ký, đã duyệt. Đi trễ, về sớm quá số phút cho phép thì giải trình, người chấm công
/// của khoa/phòng chính chấp nhận hoặc không. Phòng TCCB (<see cref="Permissions.AttendanceManage"/>) khai báo cơ sở và giờ làm việc,
/// cơ sở và thứ Bảy của từng khoa/phòng, người được miễn điểm danh, ngày bắt đầu tính công theo điểm danh; duyệt điện thoại.
/// </summary>
public sealed class AttendancePunchService(
    IAttendancePunchRepository punches,
    IAttendanceRepository attendance,
    IDepartmentRepository departments,
    IUserRepository users,
    IRoleRepository roles,
    ISystemSettingRepository settings,
    NetworkAccessService network,
    IBlindIndexer blindIndexer,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số ký tự hex của mã xác thực trong mã QR (80 bit).</summary>
    public const int QrCodeLength = 20;

    /// <summary>Bấm lại trong khoảng này không ghi thêm lượt điểm danh.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(1);

    private static readonly string[] TimeFormats = ["HH:mm", "H:mm"];

    private bool Self => currentUser.HasPermission(Permissions.AttendanceSelf);

    private bool Keeper => currentUser.HasPermission(Permissions.AttendanceDepartment);

    private bool Manager => currentUser.HasPermission(Permissions.AttendanceManage);

    private bool Station => currentUser.HasPermission(Permissions.AttendanceStation);

    /// <summary>Ban Giám đốc (quyết định 89): xem dashboard chấm công toàn viện; chỉ đọc danh sách khoa/phòng ở đây.</summary>
    private bool Overview => currentUser.HasPermission(Permissions.AttendanceOverview);

    private bool CanUse => Self || Keeper || Manager;

    private bool Keeps(Guid departmentId) => Keeper && currentUser.DepartmentIds.Contains(departmentId);

    private bool Sees(Guid departmentId) => Manager || Keeps(departmentId);

    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    private DateTimeOffset VietnamNow => clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);

    // ----- Cơ sở -----

    public async Task<Result<IReadOnlyList<AttendanceCampusDto>>> ListCampusesAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        var rules = await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AttendanceCampusDto>>([.. campuses.Select(c => ToDto(c, campuses, rules))]);
    }

    public async Task<Result<AttendanceCampusDto>> CreateCampusAsync(AttendanceCampusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var hours = Hours(request);
        if (hours.IsFailure)
        {
            return hours.Error!;
        }

        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        if (SameName(campuses, request.Name, null))
        {
            return Error.ValidationField("name", "Tên cơ sở đã có.");
        }

        AttendanceCampus campus;
        try
        {
            campus = AttendanceCampus.Create(request.Name, hours.Value, request.SortOrder, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return CampusError(exception);
        }

        punches.AddCampus(campus);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var rules = await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(campus, [.. campuses, campus], rules);
    }

    public async Task<Result<AttendanceCampusDto>> UpdateCampusAsync(Guid id, AttendanceCampusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        if (campuses.FirstOrDefault(c => c.Id == id) is not { } campus)
        {
            return NotFoundCampus();
        }

        var hours = Hours(request);
        if (hours.IsFailure)
        {
            return hours.Error!;
        }

        if (SameName(campuses, request.Name, id))
        {
            return Error.ValidationField("name", "Tên cơ sở đã có.");
        }

        try
        {
            campus.Update(request.Name, hours.Value, request.SortOrder, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return CampusError(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var rules = await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(campus, campuses, rules);
    }

    /// <summary>Xóa cơ sở không còn khoa/phòng nào gán; phải còn ít nhất một cơ sở.</summary>
    public async Task<Result<bool>> DeleteCampusAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Forbidden();
        }

        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        if (campuses.FirstOrDefault(c => c.Id == id) is not { } campus)
        {
            return NotFoundCampus();
        }

        var used = (await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false)).Count(r => r.CampusId == id);
        if (used > 0)
        {
            return Error.BusinessRule(
                "attendance.campus.in_use",
                $"Cơ sở đang gán cho {used} khoa/phòng: chuyển các khoa/phòng đó sang cơ sở khác trước khi xóa.");
        }

        if (campuses.Count == 1)
        {
            return Error.BusinessRule("attendance.campus.last", "Phải còn ít nhất một cơ sở.");
        }

        punches.RemoveCampus(campus);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    // ----- Khoa/phòng: cơ sở, thứ Bảy -----

    /// <summary>
    /// Khoa/phòng (Phòng TCCB, Ban Giám đốc: mọi khoa/phòng; người chấm công: khoa/phòng của mình) với cơ sở và cách làm thứ Bảy. Ban
    /// Giám đốc chỉ xem (chọn khoa/phòng trên dashboard chấm công, quyết định 89).
    /// </summary>
    public async Task<Result<IReadOnlyList<AttendanceDepartmentRuleDto>>> ListDepartmentRulesAsync(CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager && !Overview)
        {
            return Forbidden();
        }

        var all = await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false);
        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        var rules = (await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.DepartmentId);
        return Result.Success<IReadOnlyList<AttendanceDepartmentRuleDto>>(
        [
            .. all.Where(d => (Overview || Sees(d.Id)) && (d.IsActive || rules.ContainsKey(d.Id)))
                .OrderBy(d => d.Name, StringComparer.CurrentCulture)
                .Select(d => ToDto(d.Id, d.Name, d.IsActive, rules.GetValueOrDefault(d.Id), campuses)),
        ]);
    }

    public async Task<Result<AttendanceDepartmentRuleDto>> UpdateDepartmentRuleAsync(
        Guid departmentId, AttendanceDepartmentRuleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        if (await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false) is not { } department)
        {
            return Error.NotFound("attendance.department.not_found", "Không tìm thấy khoa/phòng.");
        }

        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        if (request.CampusId is { } campusId && campuses.All(c => c.Id != campusId))
        {
            return Error.ValidationField("campusId", "Cơ sở không có trong danh mục.");
        }

        if (!Enum.IsDefined(request.Saturday))
        {
            return Error.ValidationField("saturday", "Chọn khoa/phòng làm thứ Bảy: không làm, buổi sáng hoặc cả ngày.");
        }

        var rules = await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false);
        var rule = rules.FirstOrDefault(r => r.DepartmentId == departmentId);
        if (rule is null)
        {
            rule = AttendanceDepartmentRule.Create(departmentId, request.CampusId, request.Saturday, clock.UtcNow);
            punches.AddDepartmentRule(rule);
        }
        else
        {
            rule.Update(request.CampusId, request.Saturday, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(department.Id, department.Name, department.IsActive, rule, campuses);
    }

    // ----- Người được miễn điểm danh -----

    public async Task<Result<IReadOnlyList<AttendanceExemptionDto>>> ListExemptionsAsync(CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Forbidden();
        }

        var exemptions = await punches.ListExemptionsAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AttendanceExemptionDto>>(await ToDtosAsync(exemptions, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<AttendanceExemptionDto>> AddExemptionAsync(AttendanceExemptionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        if (await users.GetByIdAsync(request.UserId, cancellationToken).ConfigureAwait(false) is not { IsDeleted: false })
        {
            return Error.ValidationField("userId", "Chọn nhân viên.");
        }

        var exemptions = await punches.ListExemptionsAsync(cancellationToken).ConfigureAwait(false);
        if (exemptions.Any(e => e.UserId == request.UserId))
        {
            return Error.Conflict("attendance.exemption.exists", "Nhân viên này đã được miễn điểm danh.");
        }

        AttendanceExemption exemption;
        try
        {
            exemption = AttendanceExemption.Create(request.UserId, request.Note, await ActorAsync(cancellationToken).ConfigureAwait(false), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("note", exception.Message);
        }

        punches.AddExemption(exemption);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.exemption.exists", "Nhân viên này đã được miễn điểm danh.");
        }

        return (await ToDtosAsync([exemption], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<Result<bool>> RemoveExemptionAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Forbidden();
        }

        var exemptions = await punches.ListExemptionsAsync(cancellationToken).ConfigureAwait(false);
        if (exemptions.FirstOrDefault(e => e.UserId == userId) is not { } exemption)
        {
            return Error.NotFound("attendance.exemption.not_found", "Nhân viên này không có trong danh sách miễn điểm danh.");
        }

        punches.RemoveExemption(exemption);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    // ----- Tham số điểm danh -----

    public async Task<Result<AttendancePunchSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var state = await network.GetStateAsync(cancellationToken).ConfigureAwait(false);
        return new AttendancePunchSettingsDto(current.PunchFromDate, state.Networks.Count > 0);
    }

    /// <summary>
    /// Ngày bắt đầu tính công theo điểm danh: hôm nay hoặc ngày sau (ngày đã qua không đổi được cách tính công, trừ khi giữ nguyên ngày
    /// đang lưu); để trống là thôi tính công theo điểm danh.
    /// </summary>
    public async Task<Result<AttendancePunchSettingsDto>> UpdateSettingsAsync(AttendancePunchSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var stored = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var current = AttendanceSettings.Read(stored);
        if (request.PunchFromDate is { } date && date != current.PunchFromDate && date < Today)
        {
            return Error.ValidationField(
                "punchFromDate", "Chọn hôm nay hoặc ngày sau: ngày đã qua không đổi được cách tính công.");
        }

        var now = clock.UtcNow;
        var existing = stored.FirstOrDefault(s => s.Key == AttendanceSettings.PunchFromDateKey);
        if (request.PunchFromDate is { } value)
        {
            var text = value.ToString(AttendanceSettings.DateFormat, CultureInfo.InvariantCulture);
            if (existing is not null)
            {
                existing.Update(text, now);
            }
            else
            {
                settings.Add(SystemSetting.Create(AttendanceSettings.PunchFromDateKey, text, now));
            }
        }
        else if (existing is not null)
        {
            settings.Remove(existing);
        }

        var updatedBy = stored.FirstOrDefault(s => s.Key == AttendanceSettings.UpdatedByKey);
        var name = string.IsNullOrWhiteSpace(currentUser.UserName) ? "Không rõ" : currentUser.UserName;
        if (updatedBy is not null)
        {
            updatedBy.Update(name, now);
        }
        else
        {
            settings.Add(SystemSetting.Create(AttendanceSettings.UpdatedByKey, name, now));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var state = await network.GetStateAsync(cancellationToken).ConfigureAwait(false);
        return new AttendancePunchSettingsDto(request.PunchFromDate, state.Networks.Count > 0);
    }

    // ----- Điện thoại -----

    /// <summary>Phòng TCCB: điện thoại đăng ký theo trạng thái (để trống: mọi trạng thái), mới đăng ký trước.</summary>
    public async Task<Result<IReadOnlyList<AttendanceDeviceDto>>> ListDevicesAsync(AttendanceDeviceStatus? status, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Forbidden();
        }

        var devices = await punches.ListDevicesAsync(
            new AttendanceDeviceSearch(Statuses: status is { } s ? [s] : null), cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AttendanceDeviceDto>>(await ToDtosAsync(devices, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Phòng TCCB duyệt: điện thoại khác đã duyệt của cùng người hết hiệu lực (mỗi người một điện thoại).</summary>
    public async Task<Result<AttendanceDeviceDto>> ApproveDeviceAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Forbidden();
        }

        if (await punches.GetDeviceAsync(id, cancellationToken).ConfigureAwait(false) is not { } device)
        {
            return NotFoundDevice();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            device.Approve(actor, now);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("attendance.device.state", exception.Message);
        }

        var others = await punches.ListDevicesAsync(
            new AttendanceDeviceSearch(device.UserId, [AttendanceDeviceStatus.Approved]), cancellationToken).ConfigureAwait(false);
        foreach (var other in others.Where(d => d.Id != device.Id))
        {
            other.Revoke(actor, "Thay bằng điện thoại mới được duyệt.", now);
        }

        return await SaveDeviceAsync(device, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng TCCB không duyệt, kèm lý do.</summary>
    public async Task<Result<AttendanceDeviceDto>> RejectDeviceAsync(Guid id, AttendanceDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        if (await punches.GetDeviceAsync(id, cancellationToken).ConfigureAwait(false) is not { } device)
        {
            return NotFoundDevice();
        }

        if (device.Status != AttendanceDeviceStatus.Pending)
        {
            return Error.BusinessRule("attendance.device.state", "Chỉ từ chối được điện thoại đang chờ duyệt.");
        }

        try
        {
            device.Reject(await ActorAsync(cancellationToken).ConfigureAwait(false), request.Note, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("note", exception.Message);
        }

        return await SaveDeviceAsync(device, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng TCCB gỡ điện thoại (mất máy, nghỉ việc, đổi máy); lý do không bắt buộc.</summary>
    public async Task<Result<AttendanceDeviceDto>> RevokeDeviceAsync(Guid id, AttendanceDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        if (await punches.GetDeviceAsync(id, cancellationToken).ConfigureAwait(false) is not { } device)
        {
            return NotFoundDevice();
        }

        return await RevokeAsync(device, request.Note, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Đăng ký điện thoại đang dùng (phải dùng mạng của bệnh viện): cấp khóa mới cho điện thoại, chờ Phòng TCCB duyệt. Đăng ký đang chờ
    /// trước đó bị thay; điện thoại đã duyệt vẫn dùng được đến khi điện thoại mới được duyệt.
    /// </summary>
    public async Task<Result<AttendanceDeviceRegistrationDto>> RegisterDeviceAsync(AttendanceDeviceRegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        if (await InsideHospitalAsync("Đăng ký điện thoại khi đang dùng Wi-Fi của bệnh viện.", cancellationToken).ConfigureAwait(false) is { } outside)
        {
            return outside;
        }

        var token = AttendanceDeviceTokens.Create();
        var now = clock.UtcNow;
        AttendanceDevice device;
        try
        {
            device = AttendanceDevice.Register(me, request.Name, AttendanceDeviceTokens.Hash(token), network.ClientAddress()?.ToString(), now);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("name", exception.Message);
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var pending = await punches.ListDevicesAsync(
            new AttendanceDeviceSearch(me, [AttendanceDeviceStatus.Pending]), cancellationToken).ConfigureAwait(false);
        foreach (var old in pending)
        {
            old.Revoke(actor, "Đã đăng ký điện thoại khác.", now);
        }

        punches.AddDevice(device);
        var saved = await SaveDeviceAsync(device, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : new AttendanceDeviceRegistrationDto(saved.Value, token);
    }

    /// <summary>Nhân viên tự gỡ điện thoại của mình (đang chờ hoặc đã duyệt).</summary>
    public async Task<Result<AttendanceDeviceDto>> RevokeMyDeviceAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        if (await punches.GetDeviceAsync(id, cancellationToken).ConfigureAwait(false) is not { } device || device.UserId != me)
        {
            return NotFoundDevice();
        }

        return await RevokeAsync(device, "Nhân viên tự gỡ.", cancellationToken).ConfigureAwait(false);
    }

    // ----- Điểm danh -----

    /// <summary>
    /// Trang điểm danh của tôi: hôm nay, đang dùng mạng bệnh viện không, điện thoại đã đăng ký (khóa <paramref name="deviceToken"/> do
    /// điện thoại gửi kèm cho biết có đúng điện thoại đó không), giờ làm việc theo khoa/phòng chính, các lượt điểm danh hôm nay.
    /// </summary>
    public async Task<Result<AttendancePunchMeDto>> MeAsync(string? deviceToken, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        var state = await network.GetStateAsync(cancellationToken).ConfigureAwait(false);
        var inside = InternalNetworks.Contains(state.Networks, network.ClientAddress());
        var today = Today;
        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var staff = new AttendanceStaff(me, string.Empty, null, currentUser.DepartmentId);
        var book = await AttendancePunchPlans.BookAsync(punches, current.PunchFromDate, [staff], today, today, today, cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(today, today, cancellationToken).ConfigureAwait(false);
        var devices = await punches.ListDevicesAsync(
            new AttendanceDeviceSearch(me, [AttendanceDeviceStatus.Pending, AttendanceDeviceStatus.Approved]), cancellationToken).ConfigureAwait(false);
        var device = devices.OrderByDescending(d => d.IsApproved).ThenByDescending(d => d.RegisteredAtUtc).FirstOrDefault();
        var thisDevice = device is not null && SameToken(device, deviceToken);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var campuses = await punches.ListCampusesAsync(cancellationToken).ConfigureAwait(false);
        var rule = currentUser.DepartmentId is { } departmentId
            ? (await punches.ListDepartmentRulesAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(r => r.DepartmentId == departmentId)
            : null;
        var plan = book.PlanOf(me);
        var hours = plan.Schedule.Hours;
        var todays = await punches.ListPunchesAsync([me], today, today, cancellationToken).ConfigureAwait(false);
        var explanations = await ExplanationDtosAsync(new AttendanceExplanationSearch([me], From: today, To: today), names, cancellationToken)
            .ConfigureAwait(false);
        var deviceDtos = device is null ? [] : await ToDtosAsync([device], cancellationToken).ConfigureAwait(false);
        return new AttendancePunchMeDto(
            today,
            clock.UtcNow,
            CanPunch: state.Networks.Count > 0 && inside && thisDevice && device!.IsApproved,
            NetworksConfigured: state.Networks.Count > 0,
            InsideNetwork: inside,
            current.PunchFromDate,
            plan.Exempt,
            deviceDtos.FirstOrDefault(),
            thisDevice,
            AttendancePunchPlans.CampusOf(rule, campuses)?.Name,
            Text(hours.MorningStart),
            Text(hours.MorningEnd),
            Text(hours.AfternoonStart),
            Text(hours.AfternoonEnd),
            hours.GraceMinutes,
            plan.Schedule.RequiredHalves(today, calendar),
            DayDto(book.Day(me, today, calendar), explanations),
            [.. todays.OrderBy(p => p.OccurredAtUtc).Select(p => ToDto(p, names))]);
    }

    /// <summary>
    /// Điểm danh: phải dùng mạng của bệnh viện và đúng điện thoại đã đăng ký, đã được Phòng TCCB duyệt (<paramref name="deviceToken"/>);
    /// quét mã QR thì mã phải đúng, còn hạn và chưa ai dùng (mã dùng một lần, quyết định 94; ghi nhận khoa đặt màn hình). Bấm lại trong
    /// vòng 1 phút không ghi thêm lượt (mã vừa quét chưa bị dùng).
    /// </summary>
    public async Task<Result<AttendancePunchResultDto>> PunchAsync(AttendancePunchRequest request, string? deviceToken, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        if (await InsideHospitalAsync("Điện thoại chưa dùng Wi-Fi của bệnh viện: bật Wi-Fi của bệnh viện rồi điểm danh lại.", cancellationToken)
                .ConfigureAwait(false) is { } outside)
        {
            return outside;
        }

        var device = await DeviceForPunchAsync(me, deviceToken, cancellationToken).ConfigureAwait(false);
        if (device.IsFailure)
        {
            return device.Error!;
        }

        var method = AttendancePunchMethod.Phone;
        Guid? stationDepartment = null;
        var qr = request.Qr;
        if (qr is not null)
        {
            if (await VerifyQrAsync(qr, cancellationToken).ConfigureAwait(false) is { } invalid)
            {
                return invalid;
            }

            method = AttendancePunchMethod.Qr;
            stationDepartment = qr.DepartmentId;
        }

        var now = clock.UtcNow;
        var local = now.ToOffset(ConsentFormService.VietnamOffset);
        var today = DateOnly.FromDateTime(local.DateTime);
        var last = (await punches.ListPunchesAsync([me], today, today, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(p => p.OccurredAtUtc)
            .FirstOrDefault();
        var duplicate = last is not null && now - last.OccurredAtUtc < DuplicateWindow;
        var punch = duplicate
            ? last!
            : AttendancePunch.Create(me, local, method, stationDepartment, device.Value.Id, network.ClientAddress()?.ToString());
        if (!duplicate)
        {
            punches.AddPunch(punch);

            // Mã QR dùng một lần (quyết định 94): ghi mã đã dùng cùng lượt điểm danh; người khác vừa dùng mã này thì lưu báo trùng.
            if (qr is not null)
            {
                punches.AddQrUse(AttendanceQrUse.Create(AttendanceQrKind.Station, qr.DepartmentId, qr.Step, qr.Seq, me, now));
            }

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ConflictException)
            {
                return QrUsed();
            }
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var day = await MyDayAsync(me, today, names, cancellationToken).ConfigureAwait(false);
        return new AttendancePunchResultDto(ToDto(punch, names), duplicate, day);
    }

    /// <summary>Mã QR đang hiện trên màn hình điểm danh: khoa/phòng chính của tài khoản màn hình, đổi mỗi 30 giây và ngay khi có người điểm danh bằng mã đang hiện (số thứ tự tăng 1, mã dùng một lần).</summary>
    public async Task<Result<AttendanceStationCodeDto>> StationCodeAsync(CancellationToken cancellationToken)
    {
        if (!Station)
        {
            return Forbidden();
        }

        if (currentUser.DepartmentId is not { } departmentId
            || await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false) is not { } department)
        {
            return Error.BusinessRule(
                "attendance.station.no_department",
                "Tài khoản màn hình điểm danh chưa có khoa/phòng chính: quản trị gán khoa/phòng cho tài khoản ở trang Người dùng.");
        }

        var now = clock.UtcNow;
        var step = AttendanceQr.Step(now);
        var seq = await AttendancePhones.CurrentSeqAsync(punches, AttendanceQrKind.Station, departmentId, step, cancellationToken).ConfigureAwait(false);
        return new AttendanceStationCodeDto(
            departmentId,
            department.Name,
            step,
            QrCode(departmentId, step, seq),
            AttendanceQr.StepEndUtc(step),
            now,
            AttendanceQr.StepSeconds,
            seq);
    }

    /// <summary>Điểm danh trong ngày của nhân viên khoa/phòng (khoa/phòng chính là khoa này): người chấm công khoa, Phòng TCCB.</summary>
    public async Task<Result<AttendancePunchBoardDto>> BoardAsync(Guid departmentId, DateOnly? date, CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager)
        {
            return Forbidden();
        }

        if (!Sees(departmentId))
        {
            return Forbidden();
        }

        if (await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false) is not { } department)
        {
            return Error.NotFound("attendance.department.not_found", "Không tìm thấy khoa/phòng.");
        }

        var day = date ?? Today;
        var staff = await attendance.ListDepartmentStaffAsync(departmentId, cancellationToken).ConfigureAwait(false);
        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var book = await AttendancePunchPlans.BookAsync(punches, current.PunchFromDate, staff, day, day, Today, cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(day, day, cancellationToken).ConfigureAwait(false);
        var ids = staff.Select(s => s.UserId).ToList();
        var presence = await AttendancePresenceBook.LoadAsync(
                punches, attendance, departmentId, staff, day, day, Today, TimeOnly.FromDateTime(VietnamNow.DateTime), cancellationToken)
            .ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var explanations = (await ExplanationDtosAsync(new AttendanceExplanationSearch(ids, From: day, To: day), names, cancellationToken)
            .ConfigureAwait(false)).ToLookup(e => e.UserId);
        return new AttendancePunchBoardDto(
            departmentId,
            department.Name,
            day,
            current.PunchFromDate,
            [
                .. staff.Select(s =>
                {
                    var group = presence.Presence(s.UserId, day);
                    return new AttendancePunchBoardRowDto(
                        s.UserId,
                        s.FullName,
                        s.Title,
                        book.PlanOf(s.UserId).Exempt,
                        DayDto(book.Day(s.UserId, day, calendar), [.. explanations[s.UserId]]),
                        [.. presence.PunchesOf(s.UserId, day).Select(p => ToDto(p, names))],
                        group.Group,
                        group.NotDueYet,
                        AttendancePresenceBook.ReasonDtos(group));
                }),
            ]);
    }

    // ----- Giải trình -----

    /// <summary>
    /// Giải trình đi trễ hoặc về sớm của mình (hôm nay hoặc ngày đã qua): chỉ khi điểm danh cho thấy trễ, sớm quá số phút cho phép; mỗi
    /// loại mỗi ngày một lần. Người chấm công của khoa/phòng chính duyệt (người chấm công không tự duyệt của mình, quyết định 88).
    /// </summary>
    public async Task<Result<AttendanceExplanationDto>> ExplainAsync(AttendanceExplanationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!Self)
        {
            return Forbidden();
        }

        if (currentUser.DepartmentId is not { } departmentId)
        {
            return Error.BusinessRule("attendance.no_department", "Tài khoản chưa có khoa/phòng chính: chưa giải trình được.");
        }

        if (!Enum.IsDefined(request.Kind))
        {
            return Error.ValidationField("kind", "Chọn giải trình đi trễ hay về sớm.");
        }

        if (request.Date > Today)
        {
            return Error.ValidationField("date", "Chỉ giải trình cho hôm nay hoặc ngày đã qua.");
        }

        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var staff = new AttendanceStaff(me, string.Empty, null, departmentId);
        var book = await AttendancePunchPlans.BookAsync(punches, current.PunchFromDate, [staff], request.Date, request.Date, Today, cancellationToken)
            .ConfigureAwait(false);
        var day = book.Day(me, request.Date, await CalendarAsync(request.Date, request.Date, cancellationToken).ConfigureAwait(false));
        var minutes = request.Kind == AttendanceExplanationKind.Late
            ? (day.LateBeyondGrace ? day.LateMinutes : 0)
            : (day.EarlyBeyondGrace ? day.EarlyMinutes : 0);
        if (minutes == 0)
        {
            return Error.BusinessRule(
                "attendance.explanation.not_needed",
                $"Ngày {LeaveDtos.Date(request.Date)} không {KindText(request.Kind)} quá số phút cho phép: không cần giải trình.");
        }

        var existing = await punches.ListExplanationsAsync(
            new AttendanceExplanationSearch([me], From: request.Date, To: request.Date), cancellationToken).ConfigureAwait(false);
        if (existing.Any(e => e.Kind == request.Kind))
        {
            return ExplanationExists(request);
        }

        AttendanceExplanation explanation;
        try
        {
            explanation = AttendanceExplanation.Create(
                await ActorAsync(cancellationToken).ConfigureAwait(false), departmentId, request.Date, request.Kind, minutes, request.Reason, Today, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("reason", exception.Message);
        }

        punches.AddExplanation(explanation);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return ExplanationExists(request);
        }

        return ToDto(explanation, await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Giải trình của các khoa/phòng được xem (người chấm công: khoa/phòng của mình; Phòng TCCB: mọi khoa), mới nhất trước.</summary>
    public async Task<Result<IReadOnlyList<AttendanceExplanationDto>>> ListExplanationsAsync(
        AttendanceExplanationStatus? status, CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager)
        {
            return Forbidden();
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(await ExplanationDtosAsync(
            new AttendanceExplanationSearch(DepartmentIds: Manager ? null : currentUser.DepartmentIds, Status: status), names, cancellationToken)
            .ConfigureAwait(false));
    }

    /// <summary>
    /// Chấp nhận giải trình; ghi chú không bắt buộc. Người duyệt (quyết định 88): người chấm công khoa/phòng của nhân viên, trừ chính
    /// người giải trình; Phòng TCCB duyệt được giải trình của người chấm công khoa/phòng đó.
    /// </summary>
    public Task<Result<AttendanceExplanationDto>> AcceptExplanationAsync(Guid id, AttendanceDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecideAsync(id, (e, actor) => e.Accept(actor, request.Note, clock.UtcNow), cancellationToken);
    }

    /// <summary>Không chấp nhận, kèm lý do.</summary>
    public Task<Result<AttendanceExplanationDto>> RejectExplanationAsync(Guid id, AttendanceDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecideAsync(id, (e, actor) => e.Reject(actor, request.Note, clock.UtcNow), cancellationToken);
    }

    private async Task<Result<AttendanceExplanationDto>> DecideAsync(
        Guid id, Action<AttendanceExplanation, AttendanceActor> decide, CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager)
        {
            return Forbidden();
        }

        if (await punches.GetExplanationAsync(id, cancellationToken).ConfigureAwait(false) is not { } explanation || !Sees(explanation.DepartmentId))
        {
            return Error.NotFound("attendance.explanation.not_found", "Không tìm thấy giải trình.");
        }

        // Quyết định 88: không tự duyệt; Phòng TCCB duyệt được giải trình của người chấm công khoa/phòng đó.
        if (explanation.UserId == currentUser.UserId)
        {
            return Error.BusinessRule("attendance.explanation.own", AttendanceApprovers.OwnRequestMessage);
        }

        if (!AttendanceApprovers.CanDecide(
            currentUser, explanation.UserId, explanation.DepartmentId, await KeepersAsync(cancellationToken).ConfigureAwait(false)))
        {
            return Forbidden();
        }

        if (explanation.Status != AttendanceExplanationStatus.Pending)
        {
            return Error.BusinessRule("attendance.explanation.decided", "Giải trình đã được xử lý.");
        }

        try
        {
            decide(explanation, await ActorAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("note", exception.Message);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.changed", "Dữ liệu vừa được người khác sửa: tải lại rồi làm lại.");
        }

        return ToDto(explanation, await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false));
    }

    // ----- Dùng chung -----

    /// <summary>Lỗi khi điện thoại không dùng mạng của bệnh viện, hoặc chưa khai báo dải mạng của bệnh viện; <c>null</c> khi được.</summary>
    private Task<Error?> InsideHospitalAsync(string outsideMessage, CancellationToken cancellationToken) =>
        AttendancePhones.OutsideHospitalAsync(network, outsideMessage, cancellationToken);

    /// <summary>Điện thoại gửi khóa của điện thoại đã đăng ký, đã duyệt của chính người đang điểm danh.</summary>
    private Task<Result<AttendanceDevice>> DeviceForPunchAsync(Guid me, string? deviceToken, CancellationToken cancellationToken) =>
        AttendancePhones.ApprovedDeviceAsync(punches, me, deviceToken, cancellationToken);

    private async Task<Error?> VerifyQrAsync(AttendanceQrRequest qr, CancellationToken cancellationToken)
    {
        var invalid = Error.BusinessRule(
            "attendance.punch.qr_invalid", "Mã QR không đúng: quét mã đang hiện trên màn hình điểm danh của khoa/phòng.");
        var given = qr.Code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (qr.DepartmentId == Guid.Empty || given.Length != QrCodeLength || !AttendanceQrUse.IsValidSeq(qr.Seq))
        {
            return invalid;
        }

        if (!AttendanceQr.IsFresh(qr.Step, clock.UtcNow))
        {
            return Error.BusinessRule(
                "attendance.punch.qr_expired", "Mã QR đã hết hạn: quét lại mã đang hiện trên màn hình điểm danh.");
        }

        if (!AttendancePhones.SameCode(given, QrCode(qr.DepartmentId, qr.Step, qr.Seq)))
        {
            return invalid;
        }

        if (await departments.GetByIdAsync(qr.DepartmentId, cancellationToken).ConfigureAwait(false) is null)
        {
            return invalid;
        }

        return await punches.IsQrUsedAsync(AttendanceQrKind.Station, qr.DepartmentId, qr.Step, qr.Seq, cancellationToken).ConfigureAwait(false)
            ? QrUsed()
            : null;
    }

    /// <summary>Mã QR đã có người dùng để điểm danh (mã dùng một lần, quyết định 94).</summary>
    private static Error QrUsed() => AttendancePhones.UsedQr(
        "attendance.punch.qr_used", "Mã QR này đã được dùng để điểm danh: quét mã mới đang hiện trên màn hình điểm danh.");

    private string QrCode(Guid departmentId, long step, int seq) =>
        blindIndexer.Compute(AttendanceQr.Payload(departmentId, step, seq))[..QrCodeLength];

    private static bool SameToken(AttendanceDevice device, string? deviceToken)
    {
        var token = AttendanceDeviceTokens.Normalize(deviceToken);
        return token is not null
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(AttendanceDeviceTokens.Hash(token)), Encoding.ASCII.GetBytes(device.TokenHash));
    }

    private async Task<AttendancePunchDayDto> MyDayAsync(Guid me, DateOnly date, IReadOnlyDictionary<Guid, string> names, CancellationToken cancellationToken)
    {
        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var staff = new AttendanceStaff(me, string.Empty, null, currentUser.DepartmentId);
        var book = await AttendancePunchPlans.BookAsync(punches, current.PunchFromDate, [staff], date, date, Today, cancellationToken).ConfigureAwait(false);
        var explanations = await ExplanationDtosAsync(new AttendanceExplanationSearch([me], From: date, To: date), names, cancellationToken)
            .ConfigureAwait(false);
        return DayDto(book.Day(me, date, await CalendarAsync(date, date, cancellationToken).ConfigureAwait(false)), explanations);
    }

    internal static AttendancePunchDayDto DayDto(AttendancePunchDay day, IReadOnlyList<AttendanceExplanationDto> explanations) =>
        new(
            day.Date,
            day.Status,
            day.In,
            day.Out,
            day.MorningPresent,
            day.AfternoonPresent,
            day.LateMinutes,
            day.EarlyMinutes,
            day.LateBeyondGrace,
            day.EarlyBeyondGrace,
            explanations.FirstOrDefault(e => e.Date == day.Date && e.Kind == AttendanceExplanationKind.Late),
            explanations.FirstOrDefault(e => e.Date == day.Date && e.Kind == AttendanceExplanationKind.Early));

    private async Task<IReadOnlyList<AttendanceExplanationDto>> ExplanationDtosAsync(
        AttendanceExplanationSearch search, IReadOnlyDictionary<Guid, string> names, CancellationToken cancellationToken)
    {
        var list = await punches.ListExplanationsAsync(search, cancellationToken).ConfigureAwait(false);
        var keepers = list.Any(e => e.Status == AttendanceExplanationStatus.Pending)
            ? await KeepersAsync(cancellationToken).ConfigureAwait(false)
            : AttendanceKeepers.None;
        return [.. list.Select(e => ToDto(e, names, keepers))];
    }

    /// <summary>Người chấm công khoa/phòng (chỉ nạp khi người xem là Phòng TCCB, quyết định 88).</summary>
    private Task<AttendanceKeepers> KeepersAsync(CancellationToken cancellationToken) =>
        AttendanceApprovers.KeepersAsync(currentUser, roles, users, cancellationToken);

    private AttendanceExplanationDto ToDto(AttendanceExplanation e, IReadOnlyDictionary<Guid, string> names, AttendanceKeepers? keepers = null) =>
        new(
            e.Id,
            e.UserId,
            e.RequestedByName,
            e.DepartmentId,
            names.GetValueOrDefault(e.DepartmentId) ?? string.Empty,
            e.Date,
            e.Kind,
            e.Minutes,
            e.Reason,
            e.Status,
            e.CreatedAtUtc,
            e.DecidedByName,
            e.DecisionNote,
            e.DecidedAtUtc,
            CanDecide: e.Status == AttendanceExplanationStatus.Pending
                && AttendanceApprovers.CanDecide(currentUser, e.UserId, e.DepartmentId, keepers ?? AttendanceKeepers.None));

    private static AttendancePunchItemDto ToDto(AttendancePunch p, IReadOnlyDictionary<Guid, string> names) =>
        new(p.OccurredAtUtc, p.Time, p.Method, p.DepartmentId, p.DepartmentId is { } d ? names.GetValueOrDefault(d) : null);

    private static AttendanceCampusDto ToDto(AttendanceCampus c, IReadOnlyList<AttendanceCampus> campuses, IReadOnlyList<AttendanceDepartmentRule> rules) =>
        new(
            c.Id,
            c.Name,
            Text(c.MorningStart),
            Text(c.MorningEnd),
            Text(c.AfternoonStart),
            Text(c.AfternoonEnd),
            c.GraceMinutes,
            c.SortOrder,
            rules.Count(r => AttendancePunchPlans.CampusOf(r, campuses)?.Id == c.Id));

    private static AttendanceDepartmentRuleDto ToDto(
        Guid departmentId, string name, bool isActive, AttendanceDepartmentRule? rule, IReadOnlyList<AttendanceCampus> campuses) =>
        new(departmentId, name, isActive, rule?.CampusId, AttendancePunchPlans.CampusOf(rule, campuses)?.Name, rule?.Saturday ?? AttendanceSaturday.None);

    private async Task<IReadOnlyList<AttendanceExemptionDto>> ToDtosAsync(IReadOnlyList<AttendanceExemption> exemptions, CancellationToken cancellationToken)
    {
        var staff = (await attendance.ListStaffAsync([.. exemptions.Select(e => e.UserId)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.UserId);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. exemptions
                .Select(e => (Exemption: e, Person: staff.GetValueOrDefault(e.UserId)))
                .OrderBy(x => x.Person?.FullName ?? string.Empty, StringComparer.CurrentCulture)
                .Select(x => new AttendanceExemptionDto(
                    x.Exemption.UserId,
                    x.Person?.FullName ?? "(tài khoản đã xóa)",
                    x.Person?.DepartmentId is { } d ? names.GetValueOrDefault(d) : null,
                    x.Exemption.Note,
                    x.Exemption.CreatedByName,
                    x.Exemption.CreatedAtUtc)),
        ];
    }

    private async Task<IReadOnlyList<AttendanceDeviceDto>> ToDtosAsync(IReadOnlyList<AttendanceDevice> devices, CancellationToken cancellationToken)
    {
        var staff = (await attendance.ListStaffAsync([.. devices.Select(d => d.UserId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.UserId);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. devices.Select(d =>
            {
                var person = staff.GetValueOrDefault(d.UserId);
                return new AttendanceDeviceDto(
                    d.Id,
                    d.UserId,
                    person?.FullName ?? "(tài khoản đã xóa)",
                    person?.DepartmentId is { } department ? names.GetValueOrDefault(department) : null,
                    d.Name,
                    d.Status,
                    d.RegisteredAtUtc,
                    d.RegisteredFromAddress,
                    d.DecidedByName,
                    d.DecisionNote,
                    d.DecidedAtUtc);
            }),
        ];
    }

    private async Task<Result<AttendanceDeviceDto>> RevokeAsync(AttendanceDevice device, string? note, CancellationToken cancellationToken)
    {
        try
        {
            device.Revoke(await ActorAsync(cancellationToken).ConfigureAwait(false), note, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("attendance.device.state", exception.Message);
        }

        return await SaveDeviceAsync(device, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<AttendanceDeviceDto>> SaveDeviceAsync(AttendanceDevice device, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.changed", "Dữ liệu vừa được người khác sửa: tải lại rồi làm lại.");
        }

        return (await ToDtosAsync([device], cancellationToken).ConfigureAwait(false))[0];
    }

    private static Result<AttendanceWorkHours> Hours(AttendanceCampusRequest request)
    {
        var values = new[]
        {
            ("morningStart", request.MorningStart),
            ("morningEnd", request.MorningEnd),
            ("afternoonStart", request.AfternoonStart),
            ("afternoonEnd", request.AfternoonEnd),
        };
        var times = new TimeOnly[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (!TimeOnly.TryParseExact(values[i].Item2?.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out times[i]))
            {
                return Error.ValidationField(values[i].Item1, "Nhập giờ dạng giờ:phút, ví dụ 07:30.");
            }
        }

        return new AttendanceWorkHours(times[0], times[1], times[2], times[3], request.GraceMinutes);
    }

    private static Error CampusError(DomainException exception) =>
        Error.ValidationField(
            exception.Message.StartsWith("Số phút", StringComparison.Ordinal) ? "graceMinutes"
            : exception.Message.StartsWith("Giờ", StringComparison.Ordinal) ? "afternoonStart"
            : "name",
            exception.Message);

    private static bool SameName(IEnumerable<AttendanceCampus> campuses, string? name, Guid? exceptId)
    {
        var trimmed = name?.Trim();
        return !string.IsNullOrEmpty(trimmed)
            && campuses.Any(c => c.Id != exceptId && string.Equals(c.Name, trimmed, StringComparison.CurrentCultureIgnoreCase));
    }

    private static string Text(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string KindText(AttendanceExplanationKind kind) => kind == AttendanceExplanationKind.Late ? "đi trễ" : "về sớm";

    private static Error ExplanationExists(AttendanceExplanationRequest request) =>
        Error.Conflict(
            "attendance.explanation.exists", $"Đã giải trình {KindText(request.Kind)} ngày {LeaveDtos.Date(request.Date)}.");

    private async Task<AttendanceSettings> ReadSettingsAsync(CancellationToken cancellationToken) =>
        AttendanceSettings.Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));

    private async Task<AttendanceCalendar> CalendarAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        new((await attendance.ListHolidaysAsync(from, to, cancellationToken).ConfigureAwait(false)).Select(h => h.Date));

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<AttendanceActor> ActorAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new AttendanceActor(id, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    private static Error NotFoundCampus() => Error.NotFound("attendance.campus.not_found", "Không tìm thấy cơ sở.");

    private static Error NotFoundDevice() => Error.NotFound("attendance.device.not_found", "Không tìm thấy điện thoại đăng ký.");

    private static Error Forbidden() => Error.Forbidden("attendance.forbidden", "Bạn không có quyền với chức năng điểm danh này.");

    private static Error Unauthorized() => Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
}
