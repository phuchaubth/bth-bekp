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
/// Bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c; SRS 4.4): Phòng CNTT lập kế hoạch theo loại thiết bị (có thể giới hạn một
/// khoa), chu kỳ tháng, các mục kiểm tra; phiếu của từng thiết bị đang sử dụng sinh trước ngày đến hạn (tính khi có người mở danh
/// sách, số liệu: máy chủ không chạy việc nền), mỗi kế hoạch và thiết bị chỉ một phiếu chưa làm (BR-PM-01). Kỹ thuật viên ghi Đạt,
/// Không đạt cho từng mục rồi hoàn thành (mục không đạt có thể lập ngay phiếu sửa chữa) hoặc bỏ qua kỳ có lý do. Khoa xem phiếu của
/// khoa mình.
/// </summary>
public sealed class EquipmentMaintenanceService(
    IMaintenanceRepository maintenance,
    IEquipmentRepository equipment,
    IMaintenanceNumberGenerator numbers,
    IRepairRepository repairs,
    RepairService repairService,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số liệu mặc định tính bấy nhiêu ngày gần đây (chu kỳ bảo trì thường theo tháng, quý).</summary>
    public const int DefaultSummaryDays = 90;

    public const int MaxSummaryDays = 366;

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private bool CanWork => currentUser.HasPermission(Permissions.EquipmentRepair) || currentUser.HasPermission(Permissions.EquipmentManage);

    private bool Manages => currentUser.HasPermission(Permissions.EquipmentManage);

    public async Task<Result<IReadOnlyList<MaintenancePlanDto>>> ListPlansAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.SeesAll(currentUser))
        {
            return Error.Forbidden("equipment.forbidden", "Kế hoạch bảo trì dành cho phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo.");
        }

        var plans = await maintenance.ListPlansAsync(cancellationToken).ConfigureAwait(false);
        return await ToPlanDtosAsync(plans, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenancePlanDto>> CreatePlanAsync(SaveMaintenancePlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        var details = await DetailsAsync(request, cancellationToken).ConfigureAwait(false);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        MaintenancePlan plan;
        try
        {
            plan = MaintenancePlan.Create(details.Value, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        maintenance.Add(plan);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToPlanDtosAsync([plan], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<Result<MaintenancePlanDto>> UpdatePlanAsync(Guid id, SaveMaintenancePlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly();
        }

        var plan = await maintenance.GetPlanAsync(id, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return Error.NotFound("equipment.maintenance_plan_not_found", "Không tìm thấy kế hoạch bảo trì.");
        }

        var details = await DetailsAsync(request, cancellationToken).ConfigureAwait(false);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        try
        {
            plan.Update(details.Value, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToPlanDtosAsync([plan], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<Result<PagedResult<MaintenanceListItemDto>>> ListAsync(MaintenanceListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        if (!Enum.IsDefined(query.View))
        {
            return Error.ValidationField("view", "Bộ lọc không hợp lệ.");
        }

        var scope = EquipmentAccess.Scope(currentUser);
        if (query.DepartmentId is { } department && scope is not null && !scope.Contains(department))
        {
            return OtherDepartment();
        }

        var now = clock.UtcNow;
        var today = Today(now);
        await GenerateAsync(today, now, cancellationToken).ConfigureAwait(false);
        var found = await maintenance.SearchAsync(
            new MaintenanceSearch(
                query.Search?.Trim(),
                scope,
                query.View,
                today,
                query.DepartmentId,
                query.PlanId,
                query.AssetId,
                Math.Max(1, query.Page),
                Math.Clamp(query.PageSize, 1, PagedResult<MaintenanceListItemDto>.MaxPageSize)),
            cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return new PagedResult<MaintenanceListItemDto>(
            [.. found.Items.Select(o => ToListItem(o, today, names))], found.Page, found.PageSize, found.TotalCount);
    }

    public async Task<Result<MaintenanceOrderDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var order = await maintenance.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return NotFound();
        }

        return EquipmentAccess.CanSee(currentUser, order.DepartmentId)
            ? await ToDetailAsync(order, cancellationToken).ConfigureAwait(false)
            : OtherDepartment();
    }

    /// <summary>
    /// Hoàn thành phiếu. Có mục không đạt và chọn lập phiếu sửa chữa: thiết bị đang có phiếu sửa chữa chưa xong thì gắn phiếu đó, chưa
    /// có thì báo hỏng thay khoa (mức trung bình, mô tả là các mục không đạt).
    /// </summary>
    public async Task<Result<MaintenanceOrderDto>> CompleteAsync(Guid id, CompleteMaintenanceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanWork)
        {
            return WorkOnly();
        }

        var order = await maintenance.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return NotFound();
        }

        var now = clock.UtcNow;
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            order.Complete(
                [.. (request.Items ?? []).Select(i => new MaintenanceItemInput(i.Result, i.Note))],
                request.Note,
                request.LaborHours ?? 0,
                actor,
                Today(now),
                now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        var failed = order.Items.Where(i => i.Result == MaintenanceItemResult.Fail).OrderBy(i => i.Position).ToList();
        AddEvent(
            order,
            failed.Count == 0
                ? $"Bảo trì định kỳ ({order.PlanName}): đạt cả {order.Items.Count} mục."
                : $"Bảo trì định kỳ ({order.PlanName}): {failed.Count}/{order.Items.Count} mục không đạt: {string.Join("; ", failed.Select(i => i.Text))}.",
            actor,
            now);

        if (failed.Count > 0 && request.CreateRepair == true)
        {
            var open = await repairs.FindOpenForAssetAsync(order.AssetId, cancellationToken).ConfigureAwait(false);
            if (open is not null)
            {
                order.LinkRepair(open.Id, open.Number, now);
            }
            else
            {
                var description = $"Bảo trì định kỳ {order.Number}, mục không đạt: "
                    + string.Join("; ", failed.Select(i => i.Note is null ? i.Text : $"{i.Text} ({i.Note})"));
                if (description.Length > RepairTicket.DescriptionMaxLength)
                {
                    description = string.Concat(description.AsSpan(0, RepairTicket.DescriptionMaxLength - 1), "…");
                }

                // Báo hỏng lưu luôn phiếu bảo trì (cùng một lần ghi); lỗi thì không lưu gì.
                var reported = await repairService.ReportAsync(
                    new ReportRepairRequest(order.AssetId, description, RepairPriority.Medium, null), cancellationToken).ConfigureAwait(false);
                if (reported.IsFailure)
                {
                    return reported.Error!;
                }

                order.LinkRepair(reported.Value.Id, reported.Value.Number, now);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceOrderDto>> SkipAsync(Guid id, SkipMaintenanceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanWork)
        {
            return WorkOnly();
        }

        var order = await maintenance.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return NotFound();
        }

        var now = clock.UtcNow;
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            order.Skip(request.Reason, actor, Today(now), now);
        }
        catch (DomainException exception)
        {
            return FieldError(exception);
        }

        AddEvent(order, $"Bỏ qua kỳ bảo trì ({order.PlanName}, hạn {order.DueDate.ToString("dd/MM/yyyy", Vietnamese)}): {order.SkipReason}", actor, now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceSummaryDto>> SummaryAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Forbidden();
        }

        var now = clock.UtcNow;
        var today = Today(now);
        var end = to ?? today;
        var start = from ?? end.AddDays(-(DefaultSummaryDays - 1));
        if (start > end || end.DayNumber - start.DayNumber >= MaxSummaryDays)
        {
            return Error.ValidationField("from", $"Chọn từ ngày đến ngày, tối đa {MaxSummaryDays} ngày.");
        }

        await GenerateAsync(today, now, cancellationToken).ConfigureAwait(false);
        var orders = await maintenance.ListForSummaryAsync(start, end, EquipmentAccess.Scope(currentUser), cancellationToken)
            .ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var open = orders.Where(o => o.Status == MaintenanceStatus.Open).ToList();
        var overdue = open.Where(o => o.IsOverdue(today)).ToList();
        // Tuân thủ (BR-PM-04): phiếu đến hạn trong khoảng (tới hôm nay) làm xong trước hoặc trong ngày đến hạn.
        var due = orders.Where(o => o.DueDate >= start && o.DueDate <= end && o.DueDate <= today).ToList();
        var onTime = due.Count(o => o.DoneOnTime);
        var closed = orders.Where(o => o.ClosedOn is { } c && c >= start && c <= end).ToList();
        var done = closed.Where(o => o.Status == MaintenanceStatus.Done).ToList();
        return new MaintenanceSummaryDto(
            start,
            end,
            open.Count,
            overdue.Count,
            due.Count,
            onTime,
            due.Count == 0 ? null : Math.Round(onTime * 100.0 / due.Count, 1),
            done.Count,
            closed.Count(o => o.Status == MaintenanceStatus.Skipped),
            done.Sum(o => o.FailedCount),
            [
                .. overdue
                    .GroupBy(o => o.DepartmentId)
                    .Select(g => new RepairCountDto(
                        g.Key?.ToString() ?? "kho",
                        DepartmentName(g.Key, names) ?? EquipmentText.Warehouse,
                        g.Count()))
                    .OrderByDescending(c => c.Count)
                    .ThenBy(c => c.Label, StringComparer.Ordinal)
                    .Take(10),
            ]);
    }

    /// <summary>Sinh phiếu bảo trì đến kỳ trước khi đếm (dashboard trang thiết bị; máy chủ không chạy việc nền).</summary>
    internal Task EnsureOrdersAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        return GenerateAsync(Today(now), now, cancellationToken);
    }

    /// <summary>
    /// Sinh phiếu đến kỳ cho thiết bị đang sử dụng của các kế hoạch đang dùng. Kỳ đầu của mỗi thiết bị là kỳ kế hoạch gần nhất từ hôm
    /// nay trở đi; kỳ sau là kỳ kế tiếp sau hạn và ngày làm (hoặc bỏ qua) kỳ trước, nên làm trễ không dồn nhiều phiếu. Phiếu sinh khi
    /// còn không quá số ngày sinh trước của kế hoạch, không quá ngày kết thúc (BR-PM-06).
    /// </summary>
    private async Task GenerateAsync(DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var plans = (await maintenance.ListPlansAsync(cancellationToken).ConfigureAwait(false))
            .Where(p => p.IsActive && p.StartDate.AddDays(-p.LeadDays) <= today && (p.EndDate is null || p.EndDate >= today))
            .ToList();
        if (plans.Count == 0)
        {
            return;
        }

        var assets = await equipment.ListInUseByTypesAsync([.. plans.Select(p => p.TypeId).Distinct()], cancellationToken)
            .ConfigureAwait(false);
        var history = (await maintenance.ListHistoryAsync([.. plans.Select(p => p.Id)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(h => (h.PlanId, h.AssetId));
        var created = 0;
        foreach (var plan in plans)
        {
            foreach (var asset in assets.Where(a => a.TypeId == plan.TypeId && (plan.DepartmentId is null || a.DepartmentId == plan.DepartmentId)))
            {
                DateOnly? due;
                if (history.TryGetValue((plan.Id, asset.Id), out var last))
                {
                    if (last.HasOpen)
                    {
                        continue;
                    }

                    due = plan.NextDueAfter(last.LastClosed is { } closed && closed > last.LastDue ? closed : last.LastDue);
                }
                else
                {
                    due = plan.NextDueAfter(today.AddDays(-1));
                }

                if (due is not { } dueDate || dueDate.AddDays(-plan.LeadDays) > today)
                {
                    continue;
                }

                var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
                maintenance.Add(MaintenanceOrder.Generate(number, plan, asset, dueDate, now));
                created++;
            }
        }

        if (created == 0)
        {
            return;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            // Yêu cầu khác vừa sinh cùng các phiếu (chỉ mục duy nhất kế hoạch, thiết bị, hạn): không báo lỗi cho người đang xem.
            // Các yêu cầu gọi hàm này chỉ đọc sau đó, không ghi lại các phiếu trùng.
        }
    }

    private async Task<Result<MaintenancePlanDetails>> DetailsAsync(SaveMaintenancePlanRequest request, CancellationToken cancellationToken)
    {
        if (request.TypeId is not { } typeId || await equipment.GetTypeAsync(typeId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Error.ValidationField("typeId", "Chọn loại thiết bị.");
        }

        if (request.DepartmentId is { } departmentId
            && !(await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).Any(d => d.Id == departmentId))
        {
            return Error.ValidationField("departmentId", "Khoa không có trong danh mục.");
        }

        if (request.IntervalMonths is not { } interval)
        {
            return Error.ValidationField("intervalMonths", "Nhập chu kỳ (tháng).");
        }

        if (request.StartDate is not { } start)
        {
            return Error.ValidationField("startDate", "Chọn ngày bắt đầu (kỳ đầu đến hạn).");
        }

        return new MaintenancePlanDetails(
            request.Name,
            typeId,
            request.DepartmentId,
            interval,
            start,
            request.EndDate,
            request.LeadDays ?? 7,
            request.Items,
            request.IsActive ?? true);
    }

    private async Task<List<MaintenancePlanDto>> ToPlanDtosAsync(IReadOnlyList<MaintenancePlan> plans, CancellationToken cancellationToken)
    {
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Name);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var assets = await equipment.ListInUseByTypesAsync([.. plans.Select(p => p.TypeId).Distinct()], cancellationToken)
            .ConfigureAwait(false);
        var open = await maintenance.CountOpenByPlanAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. plans
                .OrderByDescending(p => p.IsActive)
                .ThenBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => new MaintenancePlanDto(
                    p.Id,
                    p.Name,
                    p.TypeId,
                    types.GetValueOrDefault(p.TypeId, string.Empty),
                    p.DepartmentId,
                    DepartmentName(p.DepartmentId, names),
                    p.IntervalMonths,
                    p.StartDate,
                    p.EndDate,
                    p.LeadDays,
                    p.IsActive,
                    p.Items,
                    assets.Count(a => a.TypeId == p.TypeId && (p.DepartmentId is null || a.DepartmentId == p.DepartmentId)),
                    open.GetValueOrDefault(p.Id),
                    p.UpdatedAtUtc)),
        ];
    }

    private async Task<MaintenanceOrderDto> ToDetailAsync(MaintenanceOrder order, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var today = Today(clock.UtcNow);
        var open = order.Status == MaintenanceStatus.Open;
        return new MaintenanceOrderDto(
            order.Id,
            order.Number,
            order.PlanId,
            order.PlanName,
            order.AssetId,
            order.AssetCode,
            order.AssetName,
            order.DepartmentId,
            DepartmentName(order.DepartmentId, names),
            order.DueDate,
            order.Status,
            order.IsOverdue(today),
            order.DoneOnTime,
            [.. order.Items.OrderBy(i => i.Position).Select(i => new MaintenanceItemDto(i.Position, i.Text, i.Result, i.Note))],
            order.Note,
            order.LaborHours,
            order.SkipReason,
            order.ClosedAtUtc,
            order.ClosedByName,
            order.RepairTicketId,
            order.RepairTicketNumber,
            order.CreatedAtUtc,
            new MaintenanceActionsDto(open && CanWork, open && CanWork));
    }

    private static MaintenanceListItemDto ToListItem(MaintenanceOrder o, DateOnly today, IReadOnlyDictionary<Guid, string> names) =>
        new(
            o.Id,
            o.Number,
            o.PlanId,
            o.PlanName,
            o.AssetId,
            o.AssetCode,
            o.AssetName,
            o.DepartmentId,
            DepartmentName(o.DepartmentId, names),
            o.DueDate,
            o.Status,
            o.IsOverdue(today),
            o.ClosedAtUtc,
            o.ClosedByName,
            o.FailedCount);

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private static string? DepartmentName(Guid? id, IReadOnlyDictionary<Guid, string> names) =>
        id is { } value && names.TryGetValue(value, out var name) ? name : null;

    private void AddEvent(MaintenanceOrder order, string text, RepairActor actor, DateTimeOffset now) =>
        equipment.Add(AssetEvent.Create(order.AssetId, AssetEventKind.Maintenance, text, actor.UserId, actor.Name, now, order.Id, order.Number));

    private async Task<RepairActor> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return new RepairActor(currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Lỗi của thực thể gắn vào ô tương ứng trên giao diện (theo tên trường trong thông báo); còn lại là lỗi nghiệp vụ.</summary>
    private static Error FieldError(DomainException exception)
    {
        (string Prefix, string Field)[] fields =
        [
            ("Tên kế hoạch", "name"), ("Chọn loại thiết bị", "typeId"), ("Khoa", "departmentId"), ("Chu kỳ", "intervalMonths"),
            ("Số ngày sinh phiếu", "leadDays"), ("Ngày kết thúc", "endDate"), ("Mục kiểm tra", "items"), ("Giờ công", "laborHours"),
            ("Ghi chú mục", "items"), ("Chọn Đạt hoặc Không đạt", "items"), ("Ghi kết quả", "items"), ("Ghi chú", "note"),
            ("Lý do bỏ qua", "reason"),
        ];
        var match = fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + EquipmentText.LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : EquipmentErrors.Rule(exception);
    }

    private static Error Forbidden() => Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");

    private static Error ManageOnly() => Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị lập, sửa kế hoạch bảo trì.");

    private static Error WorkOnly() => Error.Forbidden("equipment.forbidden", "Kỹ thuật viên hoặc phòng quản lý thiết bị làm phiếu bảo trì.");

    private static Error OtherDepartment() => Error.Forbidden("equipment.other_department", "Phiếu bảo trì không thuộc khoa của bạn.");

    private static Error NotFound() => Error.NotFound("equipment.maintenance_not_found", "Không tìm thấy phiếu bảo trì.");
}
