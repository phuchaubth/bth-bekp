using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.Notifications;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Notifications;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Personnel;

/// <summary>
/// Đơn nghỉ phép năm (quyết định 78). Nhân viên làm đơn của mình bằng tài khoản của mình; Ban phụ trách khoa/phòng duyệt đơn của các
/// khoa/phòng của mình; Phòng Điều dưỡng cho ý kiến đơn của điều dưỡng trưởng, kỹ thuật viên trưởng; Phòng TCCB xác nhận (tham mưu với
/// đơn trình Giám đốc); Giám đốc duyệt đơn trình Giám đốc. Người làm đơn không tự duyệt. Phòng TCCB, Giám đốc xem mọi đơn; Ban phụ trách
/// xem đơn của khoa/phòng mình; Phòng Điều dưỡng xem đơn của điều dưỡng trưởng, kỹ thuật viên trưởng; mỗi người xem đơn của mình.
/// </summary>
public sealed class LeaveService(
    IPersonnelRepository personnel,
    ILeaveNumberGenerator numbers,
    IUserRepository users,
    IDepartmentRepository departments,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    PushNotifier push)
{
    /// <summary>Quyền của người có thể được hỏi duyệt ở một cấp nào đó (để tìm người nhận thông báo đẩy).</summary>
    private static readonly string[] DeciderPermissions =
        [Permissions.LeaveApprove, Permissions.LeaveNursing, Permissions.LeaveManage, Permissions.LeaveDirector];

    private bool CanRequest => currentUser.HasPermission(Permissions.LeaveRequest);

    private bool DepartmentApprover => currentUser.HasPermission(Permissions.LeaveApprove);

    private bool Nursing => currentUser.HasPermission(Permissions.LeaveNursing);

    private bool Manages => currentUser.HasPermission(Permissions.LeaveManage);

    private bool Director => currentUser.HasPermission(Permissions.LeaveDirector);

    private bool Approves => DepartmentApprover || Nursing || Manages || Director;

    private bool CanUse => CanRequest || Approves;

    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    /// <summary>Trang Đơn nghỉ phép của tôi: hồ sơ, số phép năm và các đơn của năm.</summary>
    public async Task<Result<LeaveMeDto>> MeAsync(int? year, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!CanUse)
        {
            return Forbidden();
        }

        var selected = year ?? Today.Year;
        if (!LeaveDtos.ValidYear(selected))
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var member = (await personnel.ListStaffAsync([me], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (member is null)
        {
            return Unauthorized();
        }

        var profile = (await personnel.ListProfilesAsync([me], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var entitlement = (await personnel.ListEntitlementsAsync([me], selected, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var requests = await personnel.ListRequestsAsync([me], selected, cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return new LeaveMeDto(
            LeaveDtos.Profile(member, profile),
            LeaveDtos.Balance(selected, profile, entitlement, requests),
            [.. requests.OrderByDescending(r => r.FromDate).ThenByDescending(r => r.CreatedAtUtc).Select(r => ToListItem(r, names))],
            CanRequest);
    }

    public async Task<Result<PagedResult<LeaveRequestListItemDto>>> ListAsync(LeaveListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CanUse)
        {
            return Forbidden();
        }

        if (!Enum.IsDefined(query.View))
        {
            return Error.ValidationField("view", "Nhóm đơn không hợp lệ.");
        }

        if (query.Status is { } status && !Enum.IsDefined(status))
        {
            return Error.ValidationField("status", "Trạng thái không hợp lệ.");
        }

        if (query.Year is { } year && !LeaveDtos.ValidYear(year))
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        if (query.View == LeaveView.AwaitingMe)
        {
            // Đơn chờ duyệt ít: lọc theo quyền duyệt cấp đang chờ trong bộ nhớ.
            var mine = (await personnel.ListPendingAsync(cancellationToken).ConfigureAwait(false))
                .Where(CanDecide)
                .Where(r => query.Year is not { } y || r.Year == y)
                .Where(r => query.DepartmentId is not { } department || r.DepartmentId == department)
                .Where(r => query.Status is not { } s || r.Status == s)
                .Where(r => text is null || Matches(r, text))
                .OrderBy(r => r.FromDate)
                .ThenBy(r => r.CreatedAtUtc)
                .ToList();
            return new PagedResult<LeaveRequestListItemDto>(
                [.. mine.Skip((page - 1) * pageSize).Take(pageSize).Select(r => ToListItem(r, names))], page, pageSize, mine.Count);
        }

        var found = await personnel.SearchAsync(
                new LeaveRequestSearch(
                    Manages || Director,
                    currentUser.UserId,
                    DepartmentApprover ? currentUser.DepartmentIds : [],
                    Nursing,
                    query.Year,
                    query.DepartmentId,
                    query.Status is { } only ? [only] : null,
                    text,
                    page,
                    pageSize),
                cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<LeaveRequestListItemDto>(
            [.. found.Items.Select(r => ToListItem(r, names))], found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>Số đơn đang chờ người xem quyết định (huy hiệu trên menu).</summary>
    public async Task<Result<LeaveCountsDto>> CountsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        if (!Approves)
        {
            return new LeaveCountsDto(0);
        }

        var pending = await personnel.ListPendingAsync(cancellationToken).ConfigureAwait(false);
        return new LeaveCountsDto(pending.Count(CanDecide));
    }

    public async Task<Result<LeaveRequestDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.IsFailure ? found.Error! : await ToDetailAsync(found.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Làm đơn bằng tài khoản của mình: khoa/phòng chính và đối tượng duyệt lấy theo tài khoản, hồ sơ lúc làm đơn.</summary>
    public async Task<Result<LeaveRequestDto>> CreateAsync(CreateLeaveRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Unauthorized();
        }

        if (!CanRequest)
        {
            return Error.Forbidden("leave.forbidden", "Tài khoản không có quyền làm đơn nghỉ phép.");
        }

        if (request.FromDate is not { } fromDate)
        {
            return Error.ValidationField("fromDate", "Chọn ngày bắt đầu nghỉ.");
        }

        if (request.ToDate is not { } toDate)
        {
            return Error.ValidationField("toDate", "Chọn ngày kết thúc nghỉ.");
        }

        if (request.Days is not { } days)
        {
            return Error.ValidationField("days", "Nhập số ngày nghỉ.");
        }

        // Kiểm tra lý do trước khi lấy số đơn để số đơn không bị nhảy vì lỗi nhập.
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Error.ValidationField("reason", "Nhập lý do nghỉ phép.");
        }

        var today = Today;
        try
        {
            LeaveRequest.CheckPeriod(today, fromDate, toDate, days);
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        if (await OverlapAsync(me, fromDate, toDate, null, cancellationToken).ConfigureAwait(false) is { } overlap)
        {
            return Error.ValidationField("fromDate", overlap);
        }

        var user = await users.GetByIdAsync(me, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Unauthorized();
        }

        var profile = (await personnel.ListProfilesAsync([me], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var now = clock.UtcNow;
        LeaveRequest leave;
        try
        {
            var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
            leave = LeaveRequest.Create(
                number,
                new LeaveActor(me, user.FullName),
                user.DepartmentId,
                profile?.LeaveTrack ?? LeaveTrack.Staff,
                today,
                fromDate,
                toDate,
                days,
                request.Reason,
                now);
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        personnel.Add(leave);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await PushAsync(leave, cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(leave, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Quyết định ở cấp đang chờ (đồng ý, không đồng ý kèm lý do).</summary>
    public async Task<Result<LeaveRequestDto>> DecideAsync(Guid id, LeaveDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var leave = found.Value;
        if (leave.CurrentStep is not null && !CanDecide(leave))
        {
            return DecideForbidden(leave);
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            leave.Decide(request.Approve, request.Note, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        return await SaveAsync(leave, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người làm đơn trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý (chú thích (**)(3) của mẫu).</summary>
    public async Task<Result<LeaveRequestDto>> EscalateAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var leave = found.Value;
        if (leave.UserId != currentUser.UserId)
        {
            return Error.Forbidden("leave.forbidden", "Chỉ người làm đơn trình Giám đốc.");
        }

        if (leave.CanEscalate
            && await OverlapAsync(leave.UserId, leave.FromDate, leave.ToDate, leave.Id, cancellationToken).ConfigureAwait(false) is { } overlap)
        {
            return Error.BusinessRule("leave.overlap", overlap);
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            leave.Escalate(actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        return await SaveAsync(leave, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người làm đơn rút đơn (hoặc hủy đơn đã duyệt chưa đến ngày nghỉ); Phòng TCCB hủy đơn, ghi lý do.</summary>
    public async Task<Result<LeaveRequestDto>> CancelAsync(Guid id, LeaveReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var leave = found.Value;
        if (leave.UserId != currentUser.UserId && !Manages)
        {
            return Error.Forbidden("leave.forbidden", "Người làm đơn hoặc Phòng TCCB hủy đơn.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            leave.Cancel(request.Reason, actor, Manages, Today, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        return await SaveAsync(leave, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<LeaveRequest>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is null)
        {
            return Unauthorized();
        }

        if (!CanUse)
        {
            return Forbidden();
        }

        var leave = await personnel.GetRequestAsync(id, cancellationToken).ConfigureAwait(false);
        if (leave is null)
        {
            return Error.NotFound("leave.not_found", "Không tìm thấy đơn nghỉ phép.");
        }

        return CanSee(leave) ? leave : Error.Forbidden("leave.other", "Bạn không xem được đơn nghỉ phép này.");
    }

    private async Task<Result<LeaveRequestDto>> SaveAsync(LeaveRequest leave, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("leave.changed", "Đơn vừa được người khác xử lý: tải lại để xem trạng thái mới.");
        }

        await PushAsync(leave, cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(leave, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Thông báo đẩy (quyết định 98) sau khi lưu: đơn đang chờ thì báo người duyệt cấp đang chờ (xét như lúc họ đăng nhập); đơn đã có kết
    /// quả hoặc bị Phòng TCCB hủy thì báo người làm đơn. Không báo người đang thao tác.
    /// </summary>
    private Task PushAsync(LeaveRequest leave, CancellationToken cancellationToken)
    {
        var when = leave.FromDate == leave.ToDate
            ? $"ngày {leave.FromDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}"
            : $"từ {leave.FromDate.ToString("dd/MM", CultureInfo.InvariantCulture)} đến {leave.ToDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        if (leave.IsPending)
        {
            return push.NotifyAsync(
                DeciderPermissions,
                r => CanDecide(r, leave),
                new PushPayload(PushTopics.Personnel, "Đơn nghỉ phép chờ duyệt", $"{leave.FullName} xin nghỉ {when}.", "/nghi-phep/duyet", $"leave-{leave.Id:N}"),
                cancellationToken);
        }

        var title = leave.Status switch
        {
            LeaveStatus.Approved => "Đơn nghỉ phép đã được duyệt",
            LeaveStatus.Rejected => "Đơn nghỉ phép không được duyệt",
            _ => "Đơn nghỉ phép đã bị hủy",
        };
        push.Notify(
            leave.UserId,
            new PushPayload(PushTopics.Personnel, title, $"Đơn {leave.Number} nghỉ {when}. Mở phần mềm để xem.", $"/nghi-phep/don/{leave.Id}", $"leave-{leave.Id:N}"));
        return Task.CompletedTask;
    }

    /// <summary>Câu báo khi đơn trùng ngày nghỉ với đơn đang chờ duyệt hoặc đã duyệt; <c>null</c> khi không trùng.</summary>
    private async Task<string?> OverlapAsync(Guid userId, DateOnly fromDate, DateOnly toDate, Guid? exceptId, CancellationToken cancellationToken)
    {
        var overlaps = await personnel.FindOverlapsAsync(userId, fromDate, toDate, exceptId, cancellationToken).ConfigureAwait(false);
        if (overlaps.Count == 0)
        {
            return null;
        }

        var first = overlaps.OrderBy(r => r.FromDate).First();
        return $"Trùng ngày nghỉ với đơn {first.Number} (từ {LeaveDtos.Date(first.FromDate)} đến {LeaveDtos.Date(first.ToDate)}, "
            + $"{LeaveDtos.LowerFirst(LeaveLabels.Status(first.Status))}).";
    }

    private Error DecideForbidden(LeaveRequest leave) =>
        leave.UserId == currentUser.UserId
            ? Error.Forbidden("leave.self", "Người làm đơn không tự duyệt đơn của mình.")
            : Error.Forbidden(
                "leave.step",
                $"Đơn đang {LeaveDtos.LowerFirst(LeaveLabels.Status(leave.Status))}: bạn không có quyền duyệt cấp này.");

    private bool CanSee(LeaveRequest leave) =>
        Manages
        || Director
        || leave.UserId == currentUser.UserId
        || (DepartmentApprover && leave.DepartmentId is { } department && currentUser.DepartmentIds.Contains(department))
        || (Nursing && leave.Track == LeaveTrack.HeadNurse);

    private bool CanDecide(LeaveRequest leave) => CanDecide(currentUser, leave);

    /// <summary>Người <paramref name="user"/> duyệt được cấp đang chờ của đơn (dùng cho người đang đăng nhập và người nhận thông báo).</summary>
    private static bool CanDecide(ICurrentUser user, LeaveRequest leave) =>
        user.UserId is { } me
        && leave.UserId != me
        && leave.CurrentStep switch
        {
            LeaveStep.Department => user.HasPermission(Permissions.LeaveApprove) && leave.DepartmentId is { } department && user.DepartmentIds.Contains(department),
            LeaveStep.Nursing => user.HasPermission(Permissions.LeaveNursing),
            LeaveStep.Hr => user.HasPermission(Permissions.LeaveManage),
            LeaveStep.Director => user.HasPermission(Permissions.LeaveDirector),
            _ => false,
        };

    private bool CanCancel(LeaveRequest leave) =>
        (leave.UserId == currentUser.UserId && (leave.IsPending || (leave.Status == LeaveStatus.Approved && leave.FromDate > Today)))
        || (Manages && leave.IsActive);

    private static bool Matches(LeaveRequest leave, string text) =>
        leave.Number.Contains(text, StringComparison.OrdinalIgnoreCase)
        || leave.FullName.Contains(text, StringComparison.OrdinalIgnoreCase)
        || leave.Reason.Contains(text, StringComparison.OrdinalIgnoreCase);

    private LeaveRequestListItemDto ToListItem(LeaveRequest r, IReadOnlyDictionary<Guid, string> names) => new(
        r.Id,
        r.Number,
        r.UserId,
        r.FullName,
        r.DepartmentId,
        r.DepartmentId is { } department ? names.GetValueOrDefault(department) : null,
        r.Year,
        r.RequestedOn,
        r.FromDate,
        r.ToDate,
        r.Days,
        r.Reason,
        r.Track,
        r.Status,
        r.CurrentStep,
        r.NeedsDirector,
        r.Escalated,
        CanDecide(r),
        r.CanEscalate && r.UserId == currentUser.UserId);

    private async Task<LeaveRequestDto> ToDetailAsync(LeaveRequest r, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var profile = (await personnel.ListProfilesAsync([r.UserId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var entitlement = (await personnel.ListEntitlementsAsync([r.UserId], r.Year, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var requests = (await personnel.ListRequestsAsync([r.UserId], r.Year, cancellationToken).ConfigureAwait(false))
            .Where(other => other.Id != r.Id)
            .Append(r);
        var steps = r.Steps
            .Select(step => r.DecisionAt(step) is { } decision
                ? new LeaveStepDto(
                    step,
                    decision.Kind == LeaveEntryKind.Approved ? LeaveStepState.Approved : LeaveStepState.Declined,
                    decision.ActorName,
                    decision.AtUtc,
                    decision.Note)
                : new LeaveStepDto(step, r.CurrentStep == step ? LeaveStepState.Current : LeaveStepState.Waiting, null, null, null))
            .ToList();
        return new LeaveRequestDto(
            r.Id,
            r.Number,
            r.UserId,
            r.FullName,
            r.DepartmentId,
            r.DepartmentId is { } department ? names.GetValueOrDefault(department) : null,
            r.Year,
            r.RequestedOn,
            r.FromDate,
            r.ToDate,
            r.Days,
            r.Reason,
            r.Track,
            r.Status,
            r.CurrentStep,
            r.NeedsDirector,
            r.Escalated,
            r.CreatedAtUtc,
            r.ClosedAtUtc,
            steps,
            [.. r.Entries
                .OrderBy(e => e.AtUtc)
                .ThenBy(e => e.Id)
                .Select(e => new LeaveEntryDto(e.Id, e.Kind, e.Step, e.Text, e.ActorName, e.AtUtc))],
            new LeaveActionsDto(CanDecide(r), CanCancel(r), r.CanEscalate && r.UserId == currentUser.UserId),
            LeaveDtos.Balance(r.Year, profile, entitlement, requests));
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<LeaveActor> ActorAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new LeaveActor(id, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    private static Error Unauthorized() => Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");

    private static Error Forbidden() => Error.Forbidden("leave.forbidden", "Bạn không có quyền dùng phân hệ nghỉ phép.");
}
