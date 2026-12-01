using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT (quyết định 70, phần 70b), như ứng dụng Quản lý trang thiết bị CNTT: khoa báo hỏng thiết bị của
/// khoa mình (thiết bị chuyển Đang sửa chữa), hạn xử lý theo mức ưu tiên và lịch làm việc (QĐ-04); kỹ thuật viên tiếp nhận (Phòng
/// CNTT giao), xử lý, tạm dừng khi chờ linh kiện, gửi hãng, hoàn thành; người báo hoặc trưởng khoa nghiệm thu hoặc trả lại (QĐ-01),
/// quá số ngày không phản hồi thì tự nghiệm thu (tính khi mở danh sách, phiếu, dashboard: máy chủ không chạy việc nền).
/// </summary>
public sealed class RepairService(
    IRepairRepository repairs,
    IEquipmentRepository equipment,
    IRepairNumberGenerator numbers,
    IDepartmentRepository departments,
    IUserRepository users,
    IRoleRepository roles,
    EquipmentSettingsService settings,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Thêm ngày nghỉ một lần tối đa bấy nhiêu ngày.</summary>
    public const int MaxHolidayRange = 31;

    /// <summary>Khoảng ngày dashboard tối đa.</summary>
    public const int MaxSummaryDays = 366;

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Phiếu còn việc (chưa hoàn thành, chưa hủy); dashboard trang thiết bị dùng chung.</summary>
    internal static readonly RepairStatus[] OpenStatuses =
    [
        RepairStatus.New, RepairStatus.Received, RepairStatus.InProgress, RepairStatus.WaitingParts, RepairStatus.SentToVendor,
    ];

    private bool CanRepair => currentUser.HasPermission(Permissions.EquipmentRepair) || currentUser.HasPermission(Permissions.EquipmentManage);

    private bool Manages => currentUser.HasPermission(Permissions.EquipmentManage);

    private bool DepartmentHead => currentUser.HasPermission(Permissions.EquipmentApprove);

    public async Task<Result<RepairDetailDto>> ReportAsync(ReportRepairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        if (request.AssetId is not { } assetId)
        {
            return Error.ValidationField("assetId", "Chọn thiết bị.");
        }

        var asset = await equipment.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("equipment.asset_not_found", "Không tìm thấy thiết bị.");
        }

        if (!EquipmentAccess.CanSee(currentUser, asset.DepartmentId))
        {
            return Error.Forbidden("equipment.other_department", "Thiết bị không thuộc khoa của bạn.");
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            return Error.ValidationField("description", "Nhập mô tả sự cố.");
        }

        if (request.Priority is { } requested && !Enum.IsDefined(requested))
        {
            return Error.ValidationField("priority", "Mức ưu tiên không hợp lệ.");
        }

        var open = await repairs.FindOpenForAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        if (open is not null)
        {
            return Error.BusinessRule(
                "equipment.repair_open",
                open.Status == RepairStatus.Completed
                    ? $"Thiết bị có phiếu {open.Number} đã sửa xong, chờ nghiệm thu: vẫn hỏng thì mở phiếu đó, bấm Không đồng ý nghiệm thu."
                    : $"Thiết bị đang có phiếu {open.Number} chưa xử lý xong.");
        }

        var now = clock.UtcNow;
        var values = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var critical = asset.DepartmentId is { } department
            && (await repairs.ListCriticalDepartmentsAsync(cancellationToken).ConfigureAwait(false)).Any(c => c.DepartmentId == department);
        var calendar = await CalendarAsync(values, cancellationToken).ConfigureAwait(false);
        var priority = request.Priority ?? RepairPriority.Medium;
        var due = RepairSla.Due(now, priority, critical, values.ToSlaHours(), calendar);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        RepairTicket ticket;
        try
        {
            var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
            ticket = RepairTicket.Report(number, asset, request.Description, priority, request.ContactPhone, critical, due, actor, now);
            asset.SetStatus(AssetStatus.UnderRepair, now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        repairs.Add(ticket);
        AddEvent(asset.Id, ticket, $"Báo hỏng, mức {EquipmentText.LowerFirst(RepairLabels.Priority(priority))}: {ticket.Description}", actor, now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(ticket, now, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var now = clock.UtcNow;
        await AutoAcceptAsync(now, cancellationToken).ConfigureAwait(false);
        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        return CanSee(ticket) ? await ToDetailAsync(ticket, now, cancellationToken).ConfigureAwait(false) : OtherDepartment();
    }

    public async Task<Result<PagedResult<RepairListItemDto>>> ListAsync(RepairListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        if (!Enum.IsDefined(query.View) || (query.Priority is { } priority && !Enum.IsDefined(priority)))
        {
            return Error.ValidationField("view", "Bộ lọc không hợp lệ.");
        }

        var scope = EquipmentAccess.Scope(currentUser);
        if (query.DepartmentId is { } department && scope is not null && !scope.Contains(department))
        {
            return OtherDepartment();
        }

        var now = clock.UtcNow;
        await AutoAcceptAsync(now, cancellationToken).ConfigureAwait(false);
        var pageSize = Math.Clamp(query.PageSize, 1, PagedResult<RepairListItemDto>.MaxPageSize);
        var found = await repairs.SearchAsync(
            new RepairSearch(
                query.Search?.Trim(),
                scope,
                currentUser.UserId,
                query.View,
                now,
                query.DepartmentId,
                query.Mine ? currentUser.UserId ?? Guid.Empty : null,
                query.AssetId,
                query.Priority,
                Math.Max(1, query.Page),
                pageSize,
                query.Group is { } group && Enum.IsDefined(group) ? group : null),
            cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return new PagedResult<RepairListItemDto>(
            [.. found.Items.Select(t => ToListItem(t, now, names))], found.Page, found.PageSize, found.TotalCount);
    }

    public async Task<Result<RepairDetailDto>> ReceiveAsync(Guid id, ReceiveRepairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanRepair)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị tiếp nhận phiếu.");
        }

        if ((request.Method is { } method && !Enum.IsDefined(method)) || (request.Priority is { } p && !Enum.IsDefined(p)))
        {
            return Error.ValidationField("method", "Hình thức xử lý hoặc mức ưu tiên không hợp lệ.");
        }

        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        RepairActor technician;
        if (request.TechnicianUserId is null || request.TechnicianUserId == currentUser.UserId)
        {
            if (!currentUser.HasPermission(Permissions.EquipmentRepair))
            {
                return Error.ValidationField("technicianUserId", "Chọn kỹ thuật viên nhận phiếu.");
            }

            technician = me;
        }
        else
        {
            if (!Manages)
            {
                return Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị giao phiếu cho kỹ thuật viên khác.");
            }

            var assignee = (await TechnicianUsersAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(u => u.Id == request.TechnicianUserId);
            if (assignee is null)
            {
                return Error.ValidationField("technicianUserId", "Người được giao không phải kỹ thuật viên đang làm việc.");
            }

            technician = new RepairActor(assignee.Id, assignee.FullName);
        }

        var now = clock.UtcNow;
        var priority = request.Priority ?? ticket.Priority;
        var due = ticket.DueAtUtc;
        if (priority != ticket.Priority)
        {
            var values = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
            var calendar = await CalendarAsync(values, cancellationToken).ConfigureAwait(false);
            due = RepairSla.Due(ticket.ReportedAtUtc, priority, ticket.Critical, values.ToSlaHours(), calendar);
        }

        return await ChangeAsync(
            ticket,
            now,
            () => ticket.Receive(technician, request.Method ?? RepairMethod.InHouse, priority, due, me, now),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> StartAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanRepair)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị xử lý phiếu.");
        }

        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        var now = clock.UtcNow;
        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var shift = await DueShiftAsync(ticket, cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(ticket, now, () => ticket.Start(me, now, shift), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> PauseAsync(Guid id, PauseRepairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanRepair)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị xử lý phiếu.");
        }

        if (request.Reason is not (RepairStatus.WaitingParts or RepairStatus.SentToVendor))
        {
            return Error.ValidationField("reason", "Chọn chờ linh kiện hoặc gửi hãng.");
        }

        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        var now = clock.UtcNow;
        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var values = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var reason = request.Reason.Value;
        return await ChangeAsync(
            ticket,
            now,
            () =>
            {
                ticket.Pause(reason, values.PauseSlaOnWait, request.VendorTicketNumber, request.VendorPromisedDate, request.Note, me, now);
                if (reason == RepairStatus.SentToVendor)
                {
                    var promised = ticket.VendorPromisedDate is { } date
                        ? $", hẹn trả {date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}"
                        : string.Empty;
                    var vendorTicket = ticket.VendorTicketNumber is { } number ? $", số phiếu hãng {number}" : string.Empty;
                    AddEvent(ticket.AssetId, ticket, $"Gửi hãng, bảo hành{vendorTicket}{promised}.", me, now);
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> CompleteAsync(Guid id, CompleteRepairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanRepair)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị xử lý phiếu.");
        }

        if (request.Fixed is not { } fixedIt)
        {
            return Error.ValidationField("fixed", "Chọn sửa được hay không sửa được.");
        }

        if (string.IsNullOrWhiteSpace(request.Resolution))
        {
            return Error.ValidationField("resolution", "Nhập biện pháp khắc phục.");
        }

        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        var asset = await equipment.GetAssetAsync(ticket.AssetId, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("equipment.asset_not_found", "Không tìm thấy thiết bị.");
        }

        var now = clock.UtcNow;
        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var shift = await DueShiftAsync(ticket, cancellationToken).ConfigureAwait(false);
        var completion = new RepairCompletion(
            fixedIt, request.Cause, request.CauseNote, request.Resolution, request.Action, request.LaborHours ?? 0, request.ExternalCost ?? 0);
        return await ChangeAsync(
            ticket,
            now,
            () =>
            {
                ticket.Complete(completion, me, now, shift);
                asset.SetStatus(ticket.AssetStatusAfterCompletion, now);
                var cause = ticket.Cause is { } c ? $" (nguyên nhân: {EquipmentText.LowerFirst(RepairLabels.Cause(c))})" : string.Empty;
                AddEvent(
                    asset.Id,
                    ticket,
                    fixedIt ? $"Sửa xong{cause}: {ticket.Resolution}" : $"Không sửa được{cause}, thiết bị chuyển Hỏng: {ticket.Resolution}",
                    me,
                    now);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> AcceptAsync(Guid id, AcceptRepairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        if (!ticket.CanAccept(currentUser.UserId, DepartmentHead, currentUser.DepartmentIds))
        {
            return AcceptForbidden();
        }

        if (request.Rating is < 1 or > 5)
        {
            return Error.ValidationField("rating", "Đánh giá từ 1 đến 5 sao.");
        }

        var now = clock.UtcNow;
        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(
            ticket,
            now,
            () =>
            {
                ticket.Accept(me, request.Rating, request.Feedback, now);
                var stars = ticket.Rating is { } rating ? $", đánh giá {rating}/5" : string.Empty;
                AddEvent(ticket.AssetId, ticket, $"Nghiệm thu sửa chữa{stars}.", me, now);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> ReturnAsync(Guid id, RepairReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        if (!ticket.CanAccept(currentUser.UserId, DepartmentHead, currentUser.DepartmentIds))
        {
            return AcceptForbidden();
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Error.ValidationField("reason", "Nhập lý do không đồng ý nghiệm thu.");
        }

        var asset = await equipment.GetAssetAsync(ticket.AssetId, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("equipment.asset_not_found", "Không tìm thấy thiết bị.");
        }

        var now = clock.UtcNow;
        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(
            ticket,
            now,
            () =>
            {
                ticket.Return(request.Reason, me, now);
                asset.SetStatus(AssetStatus.UnderRepair, now);
                AddEvent(asset.Id, ticket, $"Khoa không đồng ý nghiệm thu, trả lại kỹ thuật viên: {request.Reason!.Trim()}", me, now);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RepairDetailDto>> CancelAsync(Guid id, RepairReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticket = await repairs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound();
        }

        if (!CanCancel(ticket))
        {
            return Error.Forbidden(
                "equipment.forbidden", "Phòng quản lý thiết bị hủy phiếu; người báo tự hủy được khi phiếu còn Mới (chưa tiếp nhận).");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Error.ValidationField("reason", "Nhập lý do hủy phiếu.");
        }

        var asset = await equipment.GetAssetAsync(ticket.AssetId, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("equipment.asset_not_found", "Không tìm thấy thiết bị.");
        }

        var now = clock.UtcNow;
        var me = await ActorAsync(cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(
            ticket,
            now,
            () =>
            {
                ticket.Cancel(request.Reason, me, now);
                asset.SetStatus(ticket.PreviousAssetStatus, now);
                AddEvent(asset.Id, ticket, $"Hủy phiếu sửa chữa: {request.Reason!.Trim()}", me, now);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Kỹ thuật viên Phòng CNTT giao phiếu được: tài khoản đang dùng có vai trò mang quyền xử lý phiếu (không tính Quản trị).</summary>
    public async Task<Result<IReadOnlyList<TechnicianDto>>> TechniciansAsync(CancellationToken cancellationToken)
    {
        if (!CanRepair)
        {
            return Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị xem danh sách kỹ thuật viên.");
        }

        var list = await TechnicianUsersAsync(cancellationToken).ConfigureAwait(false);
        return list
            .Select(u => new TechnicianDto(u.Id, u.FullName, u.UserName))
            .OrderBy(u => u.FullName, StringComparer.Create(Vietnamese, CompareOptions.None))
            .ToList();
    }

    /// <summary>Dashboard sửa chữa trong khoảng ngày (mặc định 30 ngày đến hôm nay), theo phạm vi khoa của người xem.</summary>
    public async Task<Result<RepairSummaryDto>> SummaryAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var now = clock.UtcNow;
        var end = to ?? Today(now);
        var start = from ?? end.AddDays(-29);
        if (start > end || end.DayNumber - start.DayNumber >= MaxSummaryDays)
        {
            return Error.ValidationField("from", $"Chọn từ ngày đến ngày, tối đa {MaxSummaryDays} ngày.");
        }

        await AutoAcceptAsync(now, cancellationToken).ConfigureAwait(false);
        var fromUtc = Utc(start);
        var toUtc = Utc(end.AddDays(1));
        var tickets = await repairs.ListForSummaryAsync(fromUtc, toUtc, EquipmentAccess.Scope(currentUser), cancellationToken)
            .ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var open = tickets.Where(t => OpenStatuses.Contains(t.Status)).ToList();
        var reported = tickets.Where(t => t.ReportedAtUtc >= fromUtc && t.ReportedAtUtc < toUtc).ToList();
        var completed = tickets
            .Where(t => t.CompletedAtUtc is { } c && c >= fromUtc && c < toUtc && t.Status is RepairStatus.Completed or RepairStatus.Accepted)
            .ToList();
        var rated = completed.Where(t => t.Rating is not null).ToList();
        static IReadOnlyList<RepairCountDto> Counts(IEnumerable<(string Key, string Label)> items) =>
        [
            .. items
                .GroupBy(i => i.Key)
                .Select(g => new RepairCountDto(g.Key, g.First().Label, g.Count()))
                .OrderByDescending(c => c.Count)
                .ThenBy(c => c.Label, StringComparer.Ordinal)
                .Take(10),
        ];

        return new RepairSummaryDto(
            start,
            end,
            open.Count,
            open.Count(t => t.IsOverdue(now)),
            open.Count(t => t.IsPaused),
            tickets.Count(t => t.Status == RepairStatus.Completed),
            [
                .. OpenStatuses.Select(s => new RepairCountDto(s.ToString(), RepairLabels.Status(s), open.Count(t => t.Status == s))),
            ],
            reported.Count,
            completed.Count,
            completed.Count(t => t.CompletedOnTime),
            completed.Count == 0 ? null : Math.Round(completed.Count(t => t.CompletedOnTime) * 100.0 / completed.Count, 1),
            completed.Count == 0 ? null : Math.Round(completed.Average(t => t.ResolutionTime!.Value.TotalHours), 1),
            rated.Count == 0 ? null : Math.Round(rated.Average(t => t.Rating!.Value), 1),
            Counts(reported.Select(t => (
                t.DepartmentId?.ToString() ?? "kho",
                t.DepartmentId is { } d && names.TryGetValue(d, out var name) ? name : EquipmentText.Warehouse))),
            Counts(completed.Select(t => (t.Cause?.ToString() ?? "none", t.Cause is { } c ? RepairLabels.Cause(c) : "Chưa ghi nguyên nhân"))),
            Counts(completed.Select(t => (t.TechnicianUserId?.ToString() ?? "none", t.TechnicianName ?? "Không rõ"))));
    }

    public async Task<Result<IReadOnlyList<HolidayDto>>> HolidaysAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        return await HolidayListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng CNTT thêm ngày nghỉ (một ngày hoặc từ ngày đến ngày); ngày đã có thì bỏ qua. Áp dụng cho phiếu báo sau đó.</summary>
    public async Task<Result<IReadOnlyList<HolidayDto>>> AddHolidaysAsync(AddHolidaysRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        if (request.From is not { } from)
        {
            return Error.ValidationField("from", "Chọn ngày nghỉ.");
        }

        var to = request.To ?? from;
        if (to < from || to.DayNumber - from.DayNumber >= MaxHolidayRange)
        {
            return Error.ValidationField("to", $"Đến ngày không trước từ ngày, tối đa {MaxHolidayRange} ngày một lần.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Error.ValidationField("name", "Nhập tên ngày nghỉ, ví dụ Tết Dương lịch.");
        }

        var existing = (await repairs.ListHolidaysAsync(cancellationToken).ConfigureAwait(false)).Select(h => h.Date).ToHashSet();
        try
        {
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                if (!existing.Contains(day))
                {
                    repairs.Add(EquipmentHoliday.Create(day, request.Name));
                }
            }
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("name", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await HolidayListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<HolidayDto>>> RemoveHolidayAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (!Manages)
        {
            return ManageOnly();
        }

        var holiday = (await repairs.ListHolidaysAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(h => h.Date == date);
        if (holiday is null)
        {
            return Error.NotFound("equipment.holiday_not_found", "Không có ngày nghỉ này.");
        }

        repairs.Remove(holiday);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await HolidayListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<Guid>>> CriticalDepartmentsAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        return (await repairs.ListCriticalDepartmentsAsync(cancellationToken).ConfigureAwait(false)).Select(c => c.DepartmentId).ToList();
    }

    /// <summary>Phòng CNTT chọn các khoa trọng yếu (thay cả danh sách). Áp dụng cho phiếu báo sau đó.</summary>
    public async Task<Result<IReadOnlyList<Guid>>> SetCriticalDepartmentsAsync(CriticalDepartmentsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        var wanted = (request.DepartmentIds ?? []).Distinct().ToHashSet();
        var known = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).Select(d => d.Id).ToHashSet();
        if (wanted.Any(id => !known.Contains(id)))
        {
            return Error.ValidationField("departmentIds", "Có khoa không có trong danh mục.");
        }

        var current = await repairs.ListCriticalDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var removed in current.Where(c => !wanted.Contains(c.DepartmentId)))
        {
            repairs.Remove(removed);
        }

        foreach (var added in wanted.Where(id => current.All(c => c.DepartmentId != id)))
        {
            repairs.Add(EquipmentCriticalDepartment.Create(added));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return wanted.ToList();
    }

    /// <summary>
    /// QĐ-01: phiếu hoàn thành quá số ngày (tham số) mà khoa chưa nghiệm thu thì tự nghiệm thu. Chạy khi mở danh sách, phiếu,
    /// dashboard; hai yêu cầu cùng lúc thì một yêu cầu lưu, yêu cầu kia bỏ qua (cột rowversion).
    /// </summary>
    /// <summary>Tự nghiệm thu phiếu khoa không phản hồi trước khi đếm (dashboard trang thiết bị dùng chung).</summary>
    internal Task EnsureAutoAcceptedAsync(CancellationToken cancellationToken) => AutoAcceptAsync(clock.UtcNow, cancellationToken);

    private async Task AutoAcceptAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var values = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        if (values.AutoAcceptDays <= 0)
        {
            return;
        }

        var due = await repairs.ListCompletedBeforeAsync(now.AddDays(-values.AutoAcceptDays), cancellationToken).ConfigureAwait(false);
        var system = new RepairActor(null, "Hệ thống");
        var changed = false;
        foreach (var ticket in due)
        {
            if (ticket.AutoAccept(values.AutoAcceptDays, now))
            {
                AddEvent(ticket.AssetId, ticket, $"Tự nghiệm thu: khoa không phản hồi sau {values.AutoAcceptDays} ngày.", system, now);
                changed = true;
            }
        }

        if (!changed)
        {
            return;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            // Yêu cầu khác vừa tự nghiệm thu cùng phiếu: kết quả như nhau, không báo lỗi cho người đang xem.
        }
    }

    private async Task<Result<RepairDetailDto>> ChangeAsync(RepairTicket ticket, DateTimeOffset now, Action change, CancellationToken cancellationToken)
    {
        if (!CanSee(ticket))
        {
            return OtherDepartment();
        }

        try
        {
            change();
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(ticket, now, cancellationToken).ConfigureAwait(false);
    }

    private bool CanSee(RepairTicket ticket) =>
        EquipmentAccess.CanSee(currentUser, ticket.DepartmentId) || (currentUser.UserId is { } me && ticket.ReporterUserId == me);

    private bool CanCancel(RepairTicket ticket) =>
        ticket.Status is not (RepairStatus.Completed or RepairStatus.Accepted or RepairStatus.Cancelled)
        && (Manages || (ticket.Status == RepairStatus.New && currentUser.UserId is { } me && ticket.ReporterUserId == me));

    private RepairActionsDto ActionsFor(RepairTicket ticket)
    {
        var canWork = CanRepair && ticket.Status is RepairStatus.Received or RepairStatus.InProgress or RepairStatus.WaitingParts or RepairStatus.SentToVendor;
        var accepts = ticket.Status == RepairStatus.Completed && ticket.CanAccept(currentUser.UserId, DepartmentHead, currentUser.DepartmentIds);
        var receivable = ticket.Status is RepairStatus.New or RepairStatus.Received;
        return new RepairActionsDto(
            Receive: receivable && currentUser.HasPermission(Permissions.EquipmentRepair) && ticket.TechnicianUserId != currentUser.UserId,
            Assign: receivable && Manages,
            Start: canWork && ticket.Status != RepairStatus.InProgress,
            Pause: canWork,
            Complete: canWork,
            Accept: accepts,
            Return: accepts,
            Cancel: CanCancel(ticket));
    }

    private async Task<RepairDueShift> DueShiftAsync(RepairTicket ticket, CancellationToken cancellationToken)
    {
        var values = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(values, cancellationToken).ConfigureAwait(false);
        var aroundTheClock = RepairSla.IsAroundTheClock(ticket.Critical, values.ToSlaHours());
        return (due, paused, resumed) => RepairSla.ShiftAfterPause(due, paused, resumed, aroundTheClock, calendar);
    }

    private async Task<SlaCalendar> CalendarAsync(EquipmentSettings values, CancellationToken cancellationToken)
    {
        var holidays = await repairs.ListHolidaysAsync(cancellationToken).ConfigureAwait(false);
        return values.ToCalendar(holidays.Select(h => h.Date), ConsentFormService.VietnamOffset);
    }

    private async Task<IReadOnlyList<User>> TechnicianUsersAsync(CancellationToken cancellationToken)
    {
        var roleIds = (await roles.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => !r.IsAdministrator && r.Permissions.Any(p => p.PermissionCode == Permissions.EquipmentRepair))
            .Select(r => r.Id)
            .ToList();
        return roleIds.Count == 0 ? [] : await users.ListActiveInRolesAsync(roleIds, cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<HolidayDto>> HolidayListAsync(CancellationToken cancellationToken) =>
        (await repairs.ListHolidaysAsync(cancellationToken).ConfigureAwait(false))
            .OrderBy(h => h.Date)
            .Select(h => new HolidayDto(h.Date, h.Name))
            .ToList();

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<RepairDetailDto> ToDetailAsync(RepairTicket ticket, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return new RepairDetailDto(
            ticket.Id,
            ticket.Number,
            ticket.AssetId,
            ticket.AssetCode,
            ticket.AssetName,
            ticket.DepartmentId,
            DepartmentName(ticket.DepartmentId, names),
            ticket.Critical,
            ticket.ReporterName,
            ticket.ContactPhone,
            ticket.Description,
            ticket.Priority,
            ticket.Status,
            ticket.ReportedAtUtc,
            ticket.DueAtUtc,
            ticket.IsOverdue(now),
            ticket.IsPaused,
            ticket.ReceivedAtUtc,
            ticket.StartedAtUtc,
            ticket.CompletedAtUtc,
            ticket.AcceptedAtUtc,
            ticket.CancelledAtUtc,
            ticket.TechnicianUserId,
            ticket.TechnicianName,
            ticket.Method,
            ticket.VendorTicketNumber,
            ticket.VendorPromisedDate,
            ticket.VendorLate(Today(now)),
            ticket.Fixed,
            ticket.Cause,
            ticket.CauseNote,
            ticket.Resolution,
            ticket.Action,
            ticket.LaborHours,
            ticket.ExternalCost,
            ticket.AcceptedByName,
            ticket.AutoAccepted,
            ticket.Rating,
            ticket.Feedback,
            ticket.ReturnCount,
            ticket.CancelReason,
            ticket.ResolutionTime is { } time ? Math.Round(time.TotalHours, 1) : null,
            [
                .. ticket.Entries
                    .OrderBy(e => e.AtUtc)
                    .Select(e => new RepairEntryDto(e.Id, e.Kind, e.AtUtc, e.Text, e.ActorName)),
            ],
            ActionsFor(ticket));
    }

    private static RepairListItemDto ToListItem(RepairTicket t, DateTimeOffset now, IReadOnlyDictionary<Guid, string> names) =>
        new(
            t.Id,
            t.Number,
            t.AssetId,
            t.AssetCode,
            t.AssetName,
            t.DepartmentId,
            DepartmentName(t.DepartmentId, names),
            t.Critical,
            t.ReporterName,
            t.Description,
            t.Priority,
            t.Status,
            t.ReportedAtUtc,
            t.DueAtUtc,
            t.IsOverdue(now),
            t.IsPaused,
            t.TechnicianName,
            t.CompletedAtUtc);

    private static string? DepartmentName(Guid? id, IReadOnlyDictionary<Guid, string> names) =>
        id is { } value && names.TryGetValue(value, out var name) ? name : null;

    private void AddEvent(Guid assetId, RepairTicket ticket, string text, RepairActor actor, DateTimeOffset now) =>
        equipment.Add(AssetEvent.Create(assetId, AssetEventKind.Repair, text, actor.UserId, actor.Name, now, ticket.Id, ticket.Number));

    private async Task<RepairActor> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return new RepairActor(currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    private static DateTimeOffset Utc(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset).ToUniversalTime();

    /// <summary>Lỗi của thực thể gắn vào ô tương ứng trên giao diện (theo tên trường trong thông báo); còn lại là lỗi nghiệp vụ.</summary>
    private static Error FieldError(DomainException exception)
    {
        (string Prefix, string Field)[] fields =
        [
            ("Mô tả sự cố", "description"), ("Số điện thoại liên hệ", "contactPhone"), ("Biện pháp khắc phục", "resolution"),
            ("Nguyên nhân", "causeNote"), ("Giờ công", "laborHours"), ("Chi phí thuê ngoài", "externalCost"), ("Ý kiến", "feedback"),
            ("Số phiếu của hãng", "vendorTicketNumber"), ("Ghi chú", "note"), ("Lý do", "reason"),
        ];
        var match = fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + EquipmentText.LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : EquipmentErrors.Rule(exception);
    }

    private static Error Forbidden() => Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");

    private static Error ManageOnly() => Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị sửa lịch làm việc, khoa trọng yếu.");

    private static Error OtherDepartment() => Error.Forbidden("equipment.other_department", "Phiếu sửa chữa không thuộc khoa của bạn.");

    private static Error AcceptForbidden() =>
        Error.Forbidden(
            "equipment.accept_forbidden",
            "Người báo hỏng hoặc trưởng khoa của khoa có thiết bị nghiệm thu; kỹ thuật viên xử lý phiếu không tự nghiệm thu.");

    private static Error NotFound() => Error.NotFound("equipment.repair_not_found", "Không tìm thấy phiếu sửa chữa.");
}
