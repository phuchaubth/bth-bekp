using Consent.Application.Abstractions;
using Consent.Application.Chat;
using Consent.Application.ConsentForms;
using Consent.Application.Notifications;
using Consent.Application.Patients;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.CriticalResults;
using Consent.Domain.Departments;
using Consent.Domain.Notifications;
using Consent.Shared;

namespace Consent.Application.CriticalResults;

/// <summary>
/// Hồ sơ kết quả nguy cấp (quyết định 60, QT-KQNC lần 04). Khoa cận lâm sàng (<see cref="Permissions.CriticalRecord"/>, khoa của
/// mình) gọi điện rồi ghi kết quả và lần báo, hủy hồ sơ báo nhầm; khoa điều trị (<see cref="Permissions.CriticalReceive"/>) xác
/// nhận đã nhận hoặc trả lại lần báo không đúng khoa; bác sĩ (<see cref="Permissions.CriticalTreat"/>) ghi hướng xử trí bằng tài
/// khoản của mình; màn hình theo dõi tại khoa (<see cref="Permissions.CriticalDisplay"/>) chỉ đọc cảnh báo; QLCL
/// (<see cref="Permissions.CriticalMonitor"/>) xem mọi hồ sơ. Chưa gọi được thì khoa báo báo khoa nhận trên phần mềm rồi gọi sau
/// để ghi người nhận thông tin (quyết định 68). Quy tắc của hồ sơ nằm ở <see cref="CriticalResult"/>.
/// </summary>
public sealed class CriticalResultService(
    ICriticalResultRepository critical,
    ICriticalResultNumberGenerator numbers,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    CriticalSettingsService settings,
    PatientSourceService patientSource,
    PushNotifier push,
    ITreatmentOrderSource treatmentOrders,
    CriticalChatSignal chatAlerts)
{
    /// <summary>Dải cảnh báo, màn hình theo dõi: tối đa bấy nhiêu hồ sơ vừa hoàn tất.</summary>
    public const int RecentLimit = 10;

    /// <summary>Số y lệnh điều trị nhiều nhất hiện cho bác sĩ chọn (quyết định 135).</summary>
    public const int MaxListedOrders = 100;

    private static readonly Error Forbidden = Error.Forbidden(
        "critical.forbidden", "Không có quyền với hồ sơ kết quả nguy cấp này.");

    private static readonly Error NotFound = Error.NotFound("critical.not_found", "Không tìm thấy hồ sơ kết quả nguy cấp.");

    private bool AllDepartments => currentUser.HasPermission(Permissions.ScopeAllDepartments);

    private bool CanMonitor => currentUser.HasPermission(Permissions.CriticalMonitor);

    /// <summary>Tra người bệnh trên HIS theo mã để điền sẵn (khoa cận lâm sàng khi ghi).</summary>
    public async Task<Result<CriticalPatientLookupDto>> LookupPatientAsync(string? code, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(Permissions.CriticalRecord))
        {
            return Forbidden;
        }

        var lookup = await patientSource.LookupAsync(new PatientSourceLookupRequest(code, null), cancellationToken).ConfigureAwait(false);
        if (lookup.IsFailure)
        {
            return lookup.Error!;
        }

        var patient = lookup.Value.Patient;
        return new CriticalPatientLookupDto(
            lookup.Value.Status,
            patient?.PatientCode ?? code?.Trim(),
            patient?.FullName,
            patient?.DateOfBirth,
            patient?.Gender,
            patient?.CurrentAddress ?? patient?.PermanentAddress);
    }

    /// <summary>
    /// Khoa cận lâm sàng ghi kết quả nguy cấp; có lần báo thì ghi luôn: sau khi gọi điện xong, hoặc báo trên phần mềm khi chưa gọi
    /// được (quyết định 68).
    /// </summary>
    public async Task<Result<CriticalResultDto>> CreateAsync(CreateCriticalResultRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.CriticalRecord))
        {
            return Forbidden;
        }

        if (!CanRecord(request.SendingDepartmentId))
        {
            return Error.Forbidden("critical.forbidden", "Chỉ ghi kết quả nguy cấp cho khoa của mình.");
        }

        var all = await DepartmentsAsync(cancellationToken).ConfigureAwait(false);
        if (!all.TryGetValue(request.SendingDepartmentId, out var sending) || !sending.IsActive)
        {
            return Error.ValidationField("sendingDepartmentId", "Chọn khoa báo đang sử dụng.");
        }

        if (request.TestId == Guid.Empty || await critical.GetTestAsync(request.TestId, cancellationToken).ConfigureAwait(false) is not { } test)
        {
            return Error.ValidationField("testId", "Chọn xét nghiệm, kỹ thuật trong danh mục kết quả nguy cấp.");
        }

        var additionalRequests = request.AdditionalItems ?? [];
        if (additionalRequests.Count + 1 > CriticalResult.MaxIndicators)
        {
            return Error.ValidationField("additionalItems", $"Một hồ sơ ghi tối đa {CriticalResult.MaxIndicators} chỉ số.");
        }

        var additional = new List<CriticalIndicatorInput>(additionalRequests.Count);
        for (var i = 0; i < additionalRequests.Count; i++)
        {
            var item = additionalRequests[i];
            if (item is null || item.TestId == Guid.Empty
                || await critical.GetTestAsync(item.TestId, cancellationToken).ConfigureAwait(false) is not { } extra)
            {
                return Error.ValidationField(
                    $"additionalItems[{i}].testId", "Chọn xét nghiệm, kỹ thuật trong danh mục kết quả nguy cấp.");
            }

            additional.Add(new CriticalIndicatorInput(extra, item.Value, item.Unit));
        }

        if (request.Notification is { } notification
            && (!all.TryGetValue(notification.ReceivingDepartmentId, out var receiving) || !receiving.IsActive))
        {
            return Error.ValidationField("notification.receivingDepartmentId", "Chọn khoa nhận đang sử dụng.");
        }

        if (await ActorAsync(cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Forbidden;
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var patient = request.Patient ?? new CriticalPatientRequest(null, null, null, null, null, CriticalPatientSource.Manual);
        CriticalResult result;
        try
        {
            var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
            result = CriticalResult.Create(
                number,
                request.SendingDepartmentId,
                new CriticalPatient(patient.Code, patient.FullName, patient.DateOfBirth, patient.Gender, patient.Address, patient.Source),
                test,
                new CriticalResultDetails(request.Value, request.Unit, request.OrderDate, request.ResultAtUtc, request.SampleId, request.Urgent),
                current.Deadlines,
                actor,
                now,
                ConsentFormService.VietnamOffset,
                additional);
            if (request.Notification is { } call)
            {
                Notify(result, call, actor, now);
            }
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("critical.rule", ex.Message);
        }

        critical.Add(result);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        chatAlerts.Raise();
        await PushChangeAsync(result, null, all, cancellationToken).ConfigureAwait(false);
        return ToDto(result, all);
    }

    /// <summary>Khoa cận lâm sàng ghi lần báo (sau cuộc gọi, hoặc báo trên phần mềm) cho hồ sơ chưa báo hoặc bị khoa nhận trả lại.</summary>
    public Task<Result<CriticalResultDto>> NotifyAsync(Guid id, CriticalNotificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, r => CanRecord(r.SendingDepartmentId), (r, actor, now, all) =>
        {
            if (!all.TryGetValue(request.ReceivingDepartmentId, out var receiving) || !receiving.IsActive)
            {
                return Error.ValidationField("receivingDepartmentId", "Chọn khoa nhận đang sử dụng.");
            }

            Notify(r, request, actor, now);
            return null;
        }, cancellationToken);
    }

    /// <summary>Khoa báo ghi cuộc gọi xác nhận người nhận thông tin cho hồ sơ đã báo trên phần mềm (quyết định 68).</summary>
    public Task<Result<CriticalResultDto>> ConfirmCallAsync(Guid id, CriticalCallRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, r => CanRecord(r.SendingDepartmentId), (r, actor, now, _) =>
        {
            r.ConfirmCall(
                new CriticalCallDetails(
                    request.Method, request.CalledAtUtc, request.ReceiverName, request.ReadBackCorrect, request.IncorrectReadBacks, request.RepeatedTwice),
                actor,
                now);
            return null;
        }, cancellationToken);
    }

    /// <summary>Khoa điều trị (người nghe máy) xác nhận đã nhận.</summary>
    public Task<Result<CriticalResultDto>> AcknowledgeAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, CanReceiveResult, (r, actor, now, _) =>
        {
            r.Acknowledge(actor, now);
            return null;
        }, cancellationToken);

    /// <summary>Khoa nhận trả lại lần báo: không phải khoa của người bệnh, thông tin không khớp.</summary>
    public Task<Result<CriticalResultDto>> RejectAsync(Guid id, CriticalReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, CanReceiveResult, (r, actor, now, _) =>
        {
            r.RejectNotification(request.Reason, actor, now);
            return null;
        }, cancellationToken);
    }

    /// <summary>
    /// Y lệnh điều trị của người bệnh trên HIS để bác sĩ khoa nhận chọn làm hướng xử trí (quyết định 135): từ giờ báo khoa nhận đến
    /// lúc này, cũ trước. Chỉ bác sĩ của khoa nhận, khi hồ sơ còn chờ xác nhận hoặc chờ xử trí.
    /// </summary>
    public async Task<Result<CriticalTreatmentOrdersDto>> ListTreatmentOrdersAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await critical.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } result || !CanViewDetail(result))
        {
            return NotFound;
        }

        if (!CanAct(result))
        {
            return Forbidden;
        }

        var (status, items) = await OrdersOnHisAsync(result, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        return new CriticalTreatmentOrdersDto(status, items);
    }

    /// <summary>Bác sĩ khoa nhận lưu tạm: ghi nhận giờ bác sĩ đã nhận thông tin, chọn y lệnh điều trị sau (quyết định 135).</summary>
    public Task<Result<CriticalResultDto>> SaveActionDraftAsync(Guid id, CriticalActionDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, r => r.ReceivingDepartmentId is { } d && CanTreat(d), (r, actor, now, _) =>
        {
            r.SaveActionDraft(request.Note, actor, now);
            return null;
        }, cancellationToken);
    }

    /// <summary>
    /// Bác sĩ khoa nhận xác nhận đã nhận và kết thúc bước xử trí. Chọn y lệnh điều trị (quyết định 135) thì máy chủ đọc lại HIS,
    /// chỉ nhận mã y lệnh từ giao diện: nội dung và giờ y lệnh lấy từ HIS.
    /// </summary>
    public async Task<Result<CriticalResultDto>> ActAsync(Guid id, CriticalActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var orderIds = (request.OrderIds ?? []).Select(o => o?.Trim() ?? string.Empty).ToList();
        List<CriticalTreatmentOrderInput> orders = [];
        if (orderIds.Count > 0)
        {
            if (orderIds.Count > CriticalResult.MaxOrders)
            {
                return Error.ValidationField("orderIds", $"Chọn tối đa {CriticalResult.MaxOrders} y lệnh điều trị.");
            }

            if (orderIds.Any(o => o.Length == 0) || orderIds.Distinct(StringComparer.Ordinal).Count() != orderIds.Count)
            {
                return Error.ValidationField("orderIds", "Mã y lệnh điều trị không hợp lệ hoặc bị trùng.");
            }

            if (await critical.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } result || !CanViewDetail(result))
            {
                return NotFound;
            }

            if (!CanAct(result))
            {
                return result.ReceivingDepartmentId is { } d && CanTreat(d)
                    ? Error.BusinessRule("critical.rule", "Hồ sơ không còn chờ bác sĩ xử trí.")
                    : Forbidden;
            }

            var (status, onHis) = await OrdersOnHisAsync(result, clock.UtcNow, cancellationToken).ConfigureAwait(false);
            if (status != TreatmentOrderSourceStatus.Found)
            {
                return Error.BusinessRule(
                    "critical.orders_unavailable",
                    "Không đọc được y lệnh điều trị từ HIS. Thử lại; HIS còn lỗi thì kết thúc kèm lý do không chọn được y lệnh.");
            }

            var byId = onHis.ToDictionary(o => o.OrderId, StringComparer.Ordinal);
            foreach (var orderId in orderIds)
            {
                if (!byId.TryGetValue(orderId, out var found))
                {
                    return Error.BusinessRule(
                        "critical.order_missing", "Y lệnh đã chọn không còn trên HIS. Tải lại danh sách y lệnh rồi chọn lại.");
                }

                orders.Add(new CriticalTreatmentOrderInput(found.OrderId, found.OrderedAtUtc, found.Content, found.OrderedBy));
            }
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(id, r => r.ReceivingDepartmentId is { } d && CanTreat(d), (r, actor, now, _) =>
        {
            r.RecordAction(
                new CriticalActionDetails(
                    request.Summary,
                    request.ActionAtUtc,
                    request.RecordedInMedicalRecord,
                    orders,
                    request.Note,
                    request.NoOrderReason,
                    current.RequireTreatmentOrder),
                actor,
                now);
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Đọc y lệnh của người bệnh trên HIS từ ngày báo khoa nhận đến hôm nay (ngày của bệnh viện), giữ y lệnh có giờ từ giờ báo khoa
    /// nhận đến lúc này, đủ mã và nội dung, mã không trùng; nội dung dài thì cắt cho vừa hồ sơ. Cũ trước, tối đa
    /// <see cref="MaxListedOrders"/>.
    /// </summary>
    private async Task<(TreatmentOrderSourceStatus Status, IReadOnlyList<CriticalTreatmentOrderDto> Items)> OrdersOnHisAsync(
        CriticalResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (result.NotifiedAtUtc is not { } notified)
        {
            return (TreatmentOrderSourceStatus.Found, []);
        }

        static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(ConsentFormService.VietnamOffset).DateTime);
        var found = await treatmentOrders.FindAsync(result.PatientCode, Day(notified), Day(now), cancellationToken).ConfigureAwait(false);
        if (found.Status != TreatmentOrderSourceStatus.Found)
        {
            return (found.Status, []);
        }

        var latest = now.AddMinutes(CriticalResult.FutureToleranceMinutes);
        List<CriticalTreatmentOrderDto> items =
        [
            .. found.Orders
                .Select(o => new CriticalTreatmentOrderDto(
                    o.OrderId.Trim(),
                    ConsentEncounterService.ToHospitalTime(o.OrderedAt).ToUniversalTime(),
                    Shorten(o.Content.Trim(), CriticalResultOrder.ContentMaxLength),
                    string.IsNullOrWhiteSpace(o.OrderedBy) ? null : Shorten(o.OrderedBy.Trim(), CriticalResultOrder.OrderedByMaxLength)))
                .Where(o => o.OrderId.Length is > 0 and <= CriticalResultOrder.HisOrderIdMaxLength && o.Content.Length > 0
                    && o.OrderedAtUtc >= notified && o.OrderedAtUtc <= latest)
                .DistinctBy(o => o.OrderId, StringComparer.Ordinal)
                .OrderBy(o => o.OrderedAtUtc)
                .Take(MaxListedOrders),
        ];
        return (TreatmentOrderSourceStatus.Found, items);
    }

    private static string Shorten(string text, int maxLength) =>
        text.Length <= maxLength ? text : string.Concat(text.AsSpan(0, maxLength - 1), "…");

    /// <summary>Bác sĩ của khoa nhận, hồ sơ còn chờ xác nhận hoặc chờ xử trí.</summary>
    private bool CanAct(CriticalResult r) =>
        r.Status is CriticalResultStatus.AwaitingAcknowledgement or CriticalResultStatus.AwaitingAction
        && r.ReceivingDepartmentId is { } d && CanTreat(d);

    /// <summary>Khoa báo hủy hồ sơ báo nhầm (bắt buộc lý do).</summary>
    public Task<Result<CriticalResultDto>> CancelAsync(Guid id, CriticalCancelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, r => CanRecord(r.SendingDepartmentId), (r, actor, now, _) =>
        {
            r.Cancel(request.Reason, request.ReceivingDepartmentInformed, actor, now);
            return null;
        }, cancellationToken);
    }

    public async Task<Result<CriticalResultDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await critical.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } result || !CanViewDetail(result))
        {
            return NotFound;
        }

        return ToDto(result, await DepartmentsAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Bàn làm việc "Khoa tôi báo": hồ sơ đang mở và vừa xong (trong thời gian giữ trên bàn làm việc) của khoa báo.</summary>
    public async Task<Result<CriticalResultListDto>> ListSentAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(Permissions.CriticalRecord) && !CanMonitor)
        {
            return Forbidden;
        }

        if (departmentId is { } only && !CanRecord(only) && !CanMonitor)
        {
            return Forbidden;
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        IReadOnlyCollection<Guid>? scope = departmentId is { } d ? [d] : AllDepartments || CanMonitor ? null : currentUser.DepartmentIds;
        var items = await critical.ListSentAsync(scope, now.AddHours(-current.KeepHours), cancellationToken).ConfigureAwait(false);
        return await ListAsync(items, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bàn làm việc "Gửi đến khoa tôi": hồ sơ khoa nhận đang mở và vừa xong.</summary>
    public async Task<Result<CriticalResultListDto>> ListReceivedAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var receives = currentUser.HasPermission(Permissions.CriticalReceive) || currentUser.HasPermission(Permissions.CriticalTreat);
        if (!receives && !CanMonitor)
        {
            return Forbidden;
        }

        if (departmentId is { } only && !(receives && InScope(only)) && !CanMonitor)
        {
            return Forbidden;
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        IReadOnlyCollection<Guid>? scope = departmentId is { } d ? [d] : AllDepartments || CanMonitor ? null : currentUser.DepartmentIds;
        var items = await critical.ListReceivedAsync(scope, now.AddHours(-current.KeepHours), cancellationToken).ConfigureAwait(false);
        return await ListAsync(items, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Cảnh báo cho dải đỏ trên mọi trang và màn hình theo dõi tại khoa: hồ sơ gửi đến khoa của mình chờ xác nhận, chờ bác sĩ, vừa
    /// hoàn tất; số hồ sơ khoa báo của mình chưa báo. Tài khoản chỉ có quyền màn hình theo dõi thấy tên viết tắt (trừ khi cấu hình
    /// cho hiện đầy đủ). Màn hình theo dõi (quyết định 66): <paramref name="departmentId"/> là một khoa (khoa của mình; QLCL, tài
    /// khoản xem mọi khoa thì khoa bất kỳ); <paramref name="allDepartments"/> là mọi khoa, chỉ cho QLCL và tài khoản xem mọi khoa.
    /// Bỏ trống cả hai là các khoa của mình như cũ (dải cảnh báo trên các trang làm việc không đổi).
    /// </summary>
    public async Task<Result<CriticalAlertsDto>> AlertsAsync(Guid? departmentId, bool allDepartments, CancellationToken cancellationToken)
    {
        var staff = currentUser.HasPermission(Permissions.CriticalReceive) || currentUser.HasPermission(Permissions.CriticalTreat);
        var display = currentUser.HasPermission(Permissions.CriticalDisplay);
        var records = currentUser.HasPermission(Permissions.CriticalRecord);
        if (!staff && !display && !records && !CanMonitor)
        {
            return Forbidden;
        }

        var everyDepartment = AllDepartments || CanMonitor;
        if (allDepartments && !everyDepartment)
        {
            return Error.Forbidden("critical.forbidden", "Chỉ QLCL, tài khoản xem mọi khoa xem được màn hình theo dõi của mọi khoa.");
        }

        if (departmentId is { } only && !everyDepartment && !currentUser.DepartmentIds.Contains(only))
        {
            return Error.Forbidden("critical.forbidden", "Chỉ xem được màn hình theo dõi của khoa mình.");
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var all = await DepartmentsAsync(cancellationToken).ConfigureAwait(false);
        if (departmentId is { } unknown && !all.ContainsKey(unknown))
        {
            return Error.ValidationField("departmentId", "Không có khoa/phòng này.");
        }

        IReadOnlyCollection<Guid>? scope = departmentId is { } one ? [one] : allDepartments || AllDepartments ? null : currentUser.DepartmentIds;
        IReadOnlyList<CriticalResult> received = staff || display || CanMonitor
            ? await critical.ListReceivedAsync(scope, now.AddHours(-current.KeepHours), cancellationToken).ConfigureAwait(false)
            : [];
        IReadOnlyList<CriticalResult> sent = records
            ? [.. (await critical.ListSentAsync(scope, now, cancellationToken).ConfigureAwait(false))
                .Where(r => r.Status == CriticalResultStatus.AwaitingNotification)]
            : [];
        var fullNames = staff || records || CanMonitor || current.DisplayFullName;
        var today = LocalDate(now);
        var todayReceived = received.Where(r => r.NotifiedAtUtc is { } at && LocalDate(at) == today).ToList();
        var todayActed = todayReceived.Where(r => r.ActedOnTime is not null).ToList();
        return new CriticalAlertsDto(
            now,
            new CriticalAlertSettingsDto(
                current.WarnMinutes, current.PollSeconds, current.SoundEnabled, current.SoundRepeatSeconds, current.FlashEnabled, current.FlashPeriodMs),
            scope is null
                ? ["Toàn viện"]
                : [.. scope.Select(id => all.TryGetValue(id, out var dept) ? dept.Name : null).OfType<string>()],
            [.. received.Where(r => r.Status == CriticalResultStatus.AwaitingAcknowledgement).OrderBy(r => r.NotifiedAtUtc).Select(r => Alert(r, all, fullNames))],
            [.. received.Where(r => r.Status == CriticalResultStatus.AwaitingAction).OrderBy(r => r.ActionDueAtUtc).Select(r => Alert(r, all, fullNames))],
            [.. received.Where(r => r.Status == CriticalResultStatus.Completed).OrderByDescending(r => r.ActionAtUtc).Take(RecentLimit).Select(r => Alert(r, all, fullNames))],
            todayReceived.Count,
            todayActed.Count(r => r.ActedOnTime == true),
            todayActed.Count,
            sent.Count,
            sent.Count(r => now > r.NotifyDueAtUtc));
    }

    /// <summary>Tên viết tắt: chữ đầu mỗi tiếng, viết hoa, cách nhau bằng dấu chấm ("Nguyễn Thị Hoa" thành "N.T.H").</summary>
    public static string Initials(string fullName) =>
        string.Join('.', (fullName ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => char.ToUpperInvariant(part[0]).ToString()));

    internal static DateOnly LocalDate(DateTimeOffset utc) =>
        DateOnly.FromDateTime(utc.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Báo trên phần mềm (chưa gọi được) hoặc ghi lần báo sau cuộc gọi.</summary>
    private static void Notify(CriticalResult result, CriticalNotificationRequest request, CriticalActor actor, DateTimeOffset now)
    {
        if (request.Method == CriticalNotificationMethod.App)
        {
            result.NotifyByApp(request.ReceivingDepartmentId, actor, now);
            return;
        }

        result.RecordNotification(
            new CriticalNotificationDetails(
                request.ReceivingDepartmentId,
                request.Method,
                request.NotifiedAtUtc,
                request.ReceiverName,
                request.ReadBackCorrect,
                request.IncorrectReadBacks,
                request.RepeatedTwice),
            actor,
            now);
    }

    private static string Name(IReadOnlyDictionary<Guid, Department> all, Guid id) =>
        all.TryGetValue(id, out var department) ? department.Name : "Không rõ";

    private static CriticalAlertItemDto Alert(CriticalResult r, IReadOnlyDictionary<Guid, Department> all, bool fullNames)
    {
        var notification = r.CurrentNotification!;
        var code = r.PatientCode;
        return new CriticalAlertItemDto(
            r.Id,
            r.Number,
            r.Status,
            r.ReceivingDepartmentId!.Value,
            Name(all, r.ReceivingDepartmentId.Value),
            Name(all, r.SendingDepartmentId),
            fullNames ? r.PatientName : Initials(r.PatientName),
            r.PatientDateOfBirth.Year,
            code.Length <= 4 ? code : "…" + code[^4..],
            r.TestName,
            r.Value,
            r.Unit,
            r.NotifiedAtUtc!.Value,
            r.ActionDueAtUtc!.Value,
            notification.ReceiverName,
            notification.CallPending,
            notification.NotifiedByName,
            r.AcknowledgedByName,
            r.AcknowledgedAtUtc,
            r.ActionByName,
            r.ActionAtUtc,
            r.ActedOnTime,
            CriticalResultItemDto.ListFrom(r),
            r.DoctorReceivedAtUtc);
    }

    private bool InScope(Guid departmentId) => AllDepartments || currentUser.DepartmentIds.Contains(departmentId);

    private bool CanRecord(Guid departmentId) => currentUser.HasPermission(Permissions.CriticalRecord) && InScope(departmentId);

    private bool CanReceive(Guid departmentId) => currentUser.HasPermission(Permissions.CriticalReceive) && InScope(departmentId);

    private bool CanTreat(Guid departmentId) => currentUser.HasPermission(Permissions.CriticalTreat) && InScope(departmentId);

    /// <summary>Người nghe máy hoặc bác sĩ của khoa nhận.</summary>
    private bool CanReceiveResult(CriticalResult result) =>
        result.ReceivingDepartmentId is { } d && (CanReceive(d) || CanTreat(d));

    /// <summary>Xem chi tiết: khoa báo, khoa nhận (người nghe máy, bác sĩ), QLCL; tài khoản màn hình theo dõi thì không.</summary>
    private bool CanViewDetail(CriticalResult result) =>
        CanMonitor || CanRecord(result.SendingDepartmentId) || CanReceiveResult(result);

    private async Task<Result<CriticalResultListDto>> ListAsync(
        IReadOnlyList<CriticalResult> items, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var all = await DepartmentsAsync(cancellationToken).ConfigureAwait(false);
        static bool Closed(CriticalResult r) => r.Status is CriticalResultStatus.Completed or CriticalResultStatus.Cancelled;

        // Hồ sơ đang mở theo hạn gần nhất trước (hạn báo khi chưa báo, hạn bác sĩ khi đã báo); hồ sơ đã xong mới nhất trước.
        var open = items
            .Where(r => !Closed(r))
            .OrderBy(r => r.Status == CriticalResultStatus.AwaitingNotification ? r.NotifyDueAtUtc : r.ActionDueAtUtc ?? r.NotifyDueAtUtc);
        var closed = items.Where(Closed).OrderByDescending(r => r.UpdatedAtUtc);
        return new CriticalResultListDto(now, [.. open.Concat(closed).Select(r => ToDto(r, all))]);
    }

    private async Task<Result<CriticalResultDto>> ChangeAsync(
        Guid id,
        Func<CriticalResult, bool> allowed,
        Func<CriticalResult, CriticalActor, DateTimeOffset, IReadOnlyDictionary<Guid, Department>, Error?> change,
        CancellationToken cancellationToken)
    {
        if (await critical.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } result || !CanViewDetail(result))
        {
            return NotFound;
        }

        if (!allowed(result) || await ActorAsync(cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Forbidden;
        }

        var all = await DepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var before = result.Status;
        try
        {
            if (change(result, actor, clock.UtcNow, all) is { } error)
            {
                return error;
            }
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("critical.rule", ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        chatAlerts.Raise();
        await PushChangeAsync(result, before, all, cancellationToken).ConfigureAwait(false);
        return ToDto(result, all);
    }

    /// <summary>
    /// Thông báo đẩy (quyết định 98) khi hồ sơ chuyển bước: vừa báo thì người nghe máy, bác sĩ của khoa nhận; khoa nhận đã nhận thì bác sĩ
    /// khoa nhận (ghi hướng xử trí); khoa nhận trả lại thì khoa báo. Chỉ ghi tên khoa, không có thông tin người bệnh, kết quả xét nghiệm.
    /// </summary>
    private async Task PushChangeAsync(
        CriticalResult result, CriticalResultStatus? before, IReadOnlyDictionary<Guid, Department> all, CancellationToken cancellationToken)
    {
        if (result.Status == before || !push.IsEnabled)
        {
            return;
        }

        var sending = Name(all, result.SendingDepartmentId);
        var tag = $"critical-{result.Id:N}";
        switch (result.Status)
        {
            case CriticalResultStatus.AwaitingAcknowledgement when result.ReceivingDepartmentId is { } receiving:
                await push.NotifyDepartmentAsync(
                    [Permissions.CriticalReceive, Permissions.CriticalTreat],
                    receiving,
                    new PushPayload(
                        PushTopics.Critical,
                        "Kết quả nguy cấp mới",
                        $"{sending} báo kết quả nguy cấp cho {Name(all, receiving)}. Mở phần mềm để xác nhận đã nhận.",
                        "/ket-qua-nguy-cap/khoa-nhan",
                        tag,
                        Urgent: true),
                    cancellationToken).ConfigureAwait(false);
                break;
            case CriticalResultStatus.AwaitingAction when result.ReceivingDepartmentId is { } receiving:
                await push.NotifyDepartmentAsync(
                    [Permissions.CriticalTreat],
                    receiving,
                    new PushPayload(
                        PushTopics.Critical,
                        "Kết quả nguy cấp chờ xử trí",
                        $"{Name(all, receiving)} đã nhận kết quả nguy cấp từ {sending}. Bác sĩ ghi hướng xử trí.",
                        "/ket-qua-nguy-cap/khoa-nhan",
                        tag,
                        Urgent: true),
                    cancellationToken).ConfigureAwait(false);
                break;
            case CriticalResultStatus.AwaitingNotification when before == CriticalResultStatus.AwaitingAcknowledgement:
                await push.NotifyDepartmentAsync(
                    [Permissions.CriticalRecord],
                    result.SendingDepartmentId,
                    new PushPayload(
                        PushTopics.Critical,
                        "Kết quả nguy cấp bị trả lại",
                        $"Khoa nhận trả lại lần báo kết quả nguy cấp của {sending}. Kiểm tra và báo lại.",
                        "/ket-qua-nguy-cap/khoa-bao",
                        tag,
                        Urgent: true),
                    cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private async Task<CriticalActor?> ActorAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } id)
        {
            return null;
        }

        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        var name = user?.FullName ?? currentUser.UserName ?? "Không rõ";
        return new CriticalActor(id, name.Length <= CriticalResult.ActorNameMaxLength ? name : name[..CriticalResult.ActorNameMaxLength]);
    }

    private async Task<IReadOnlyDictionary<Guid, Department>> DepartmentsAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id);

    private CriticalResultDto ToDto(CriticalResult r, IReadOnlyDictionary<Guid, Department> all)
    {
        var receiving = r.ReceivingDepartmentId;
        var can = new CriticalResultPermissionsDto(
            Notify: r.Status == CriticalResultStatus.AwaitingNotification && CanRecord(r.SendingDepartmentId),
            Acknowledge: r.Status == CriticalResultStatus.AwaitingAcknowledgement && CanReceiveResult(r),
            Reject: r.Status == CriticalResultStatus.AwaitingAcknowledgement && CanReceiveResult(r),
            Act: CanAct(r),
            Cancel: r.Status != CriticalResultStatus.Cancelled && CanRecord(r.SendingDepartmentId),
            ConfirmCall: r.CallPending && CanRecord(r.SendingDepartmentId));
        return new CriticalResultDto(
            r.Id,
            r.Number,
            r.Status,
            r.SendingDepartmentId,
            Name(all, r.SendingDepartmentId),
            receiving,
            receiving is { } id ? Name(all, id) : null,
            r.PatientCode,
            r.PatientName,
            Initials(r.PatientName),
            r.PatientDateOfBirth,
            r.PatientGender,
            r.PatientAddress,
            r.PatientSource,
            r.TestId,
            r.TestName,
            r.TestAdultRange,
            r.TestChildRange,
            r.Logbook,
            r.TextResult,
            r.Value,
            r.Unit,
            r.OrderDate,
            r.ResultAtUtc,
            r.SampleId,
            r.Urgent,
            r.NotifyDeadlineMinutes,
            r.ActionDeadlineMinutes,
            r.NotifyDueAtUtc,
            r.NotifiedAtUtc,
            r.ActionDueAtUtc,
            r.RecordedByName,
            r.RecordedAtUtc,
            r.AcknowledgedByName,
            r.AcknowledgedAtUtc,
            r.ActionByName,
            r.ActionAtUtc,
            r.ActionSummary,
            r.RecordedInMedicalRecord,
            r.ActionRecordedAtUtc,
            r.CancelledByName,
            r.CancelledAtUtc,
            r.CancelReason,
            r.ReceivingDepartmentInformed,
            r.NotifiedOnTime,
            r.ActedOnTime,
            r.LateEntry,
            r.CallPending,
            [.. r.Notifications.OrderBy(n => n.AttemptNo).Select(n => new CriticalNotificationDto(
                n.Id,
                n.AttemptNo,
                n.ReceivingDepartmentId,
                Name(all, n.ReceivingDepartmentId),
                n.Method,
                n.NotifiedAtUtc,
                n.ReceiverName,
                n.IncorrectReadBacks,
                n.RepeatedTwice,
                n.NotifiedByName,
                n.RecordedAtUtc,
                n.RejectedAtUtc,
                n.RejectedByName,
                n.RejectReason,
                n.CalledAtUtc,
                n.CallRecordedByName,
                n.CallRecordedAtUtc,
                n.CallPending,
                [.. n.Escalations.OrderBy(e => e.Step).Select(e => new CriticalEscalationDto(e.Step, e.AtUtc, e.Recipients))]))],
            can,
            CriticalResultItemDto.ListFrom(r),
            r.DoctorReceivedByName,
            r.DoctorReceivedAtUtc,
            r.ActionNote,
            r.NoOrderReason,
            [.. r.Orders.OrderBy(o => o.Sequence).Select(o => new CriticalTreatmentOrderDto(o.HisOrderId, o.OrderedAtUtc, o.Content, o.OrderedBy))]);
    }
}
