using Consent.Application.Common;
using Consent.Domain.Attendance;
using Consent.Domain.Common;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Lịch trực của tôi và đổi trực (quyết định 81c): người trên lịch đã duyệt đề nghị đổi với người cùng lịch các ngày cụ thể, người được
/// đề nghị đồng ý trên phần mềm, Phòng KHTH duyệt thì lịch đổi theo (bảng chấm công điền theo lịch mới ở ô chưa ghi tay); đề nghị đã
/// duyệt là lịch sử đổi trực.
/// </summary>
public sealed partial class DutyRosterService
{
    /// <summary>Lịch trực của tôi trong tháng (các lịch đã duyệt) và các lịch đã duyệt có tôi trên lịch (để đề nghị đổi trực).</summary>
    public async Task<Result<DutyMyMonthDto>> MyMonthAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!CanUse || currentUser.UserId is not { } me)
        {
            return Forbidden();
        }

        var range = MonthOf(year, month);
        if (range.IsFailure)
        {
            return range.Error!;
        }

        var (from, to) = range.Value;
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var days = await rosters.ListApprovedDaysAsync([me], from, to, cancellationToken).ConfigureAwait(false);
        var mine = await rosters.ListApprovedOfMemberAsync(me, year, month, cancellationToken).ConfigureAwait(false);
        return new DutyMyMonthDto(
            year,
            month,
            from,
            to,
            [
                .. days.OrderBy(d => d.Date).ThenBy(d => d.ApprovedAtUtc)
                    .Select(d => new DutyMyDayDto(d.Date, d.Code, d.RosterId, RosterName(d.Kind, d.DepartmentId, d.Title, names))),
            ],
            [
                .. mine.Select(r => new DutyMyRosterDto(r.Id, r.Kind, RosterName(r.Kind, r.DepartmentId, r.Title, names)))
                    .OrderBy(r => r.Kind)
                    .ThenBy(r => r.Name, VietnameseComparer.Instance),
            ]);
    }

    /// <summary>
    /// Đề nghị đổi trực của tôi (tôi đề nghị hoặc được đề nghị); Phòng KHTH thêm mọi đề nghị trên lịch của tháng. Mới nhất trước.
    /// </summary>
    public async Task<Result<IReadOnlyList<DutySwapDto>>> ListSwapsAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!CanUse || currentUser.UserId is not { } me)
        {
            return Forbidden();
        }

        var range = MonthOf(year, month);
        if (range.IsFailure)
        {
            return range.Error!;
        }

        var swaps = (await rosters.ListSwapsAsync(new DutySwapSearch(ParticipantUserId: me, Year: year, Month: month), cancellationToken)
            .ConfigureAwait(false)).ToList();
        if (Approver)
        {
            var known = swaps.Select(s => s.Id).ToHashSet();
            swaps.AddRange((await rosters.ListSwapsAsync(new DutySwapSearch(Year: year, Month: month), cancellationToken).ConfigureAwait(false))
                .Where(s => known.Add(s.Id)));
        }

        return Result.Success(await ToSwapDtosAsync([.. swaps.OrderByDescending(s => s.CreatedAtUtc)], cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Đề nghị đổi trực trên lịch đã duyệt có tôi trên lịch: người được đề nghị cùng lịch, các ngày thuộc tháng của lịch (ghi kèm ô của hai
    /// người lúc đề nghị), lý do. Không trùng ngày với đề nghị đổi trực khác còn chờ của một trong hai người trên lịch; người nhận ô trực
    /// không có lịch trực khác đã duyệt cùng ngày.
    /// </summary>
    public async Task<Result<DutySwapDto>> CreateSwapAsync(DutySwapCreateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanUse || currentUser.UserId is not { } me)
        {
            return Forbidden();
        }

        var roster = await rosters.GetAsync(request.RosterId, cancellationToken).ConfigureAwait(false);
        if (roster is null || !Sees(roster))
        {
            return NotFoundRoster();
        }

        if (roster.Status != DutyRosterStatus.Approved)
        {
            return Error.BusinessRule("duty.swap.roster", "Chỉ đề nghị đổi trực trên lịch trực đã duyệt.");
        }

        if (!roster.HasMember(me))
        {
            return Error.BusinessRule("duty.swap.member", "Bạn không có trên lịch trực này.");
        }

        if (request.CounterpartUserId == me || !roster.HasMember(request.CounterpartUserId))
        {
            return Error.ValidationField("counterpartUserId", "Chọn người khác trên cùng lịch trực.");
        }

        var dates = (request.Dates ?? []).Distinct().Order().ToList();
        if (dates.Count is 0 or > DutySwapRequest.MaxDays)
        {
            return Error.ValidationField("dates", $"Chọn từ 1 đến {DutySwapRequest.MaxDays} ngày đổi trực.");
        }

        if (dates.FirstOrDefault(d => !roster.Contains(d)) is var outside && outside != default)
        {
            return Error.ValidationField("dates", $"Ngày {Text(outside)} không thuộc tháng {roster.Month:D2}/{roster.Year} của lịch trực.");
        }

        var counterpart = request.CounterpartUserId;
        var pending = (await rosters.ListPendingSwapsAsync(roster.Id, cancellationToken).ConfigureAwait(false))
            .Where(s => s.RequesterUserId == me || s.CounterpartUserId == me || s.RequesterUserId == counterpart || s.CounterpartUserId == counterpart)
            .SelectMany(s => s.Dates)
            .ToHashSet();
        if (dates.FirstOrDefault(pending.Contains) is var busy && busy != default)
        {
            return Error.BusinessRule("duty.swap.pending", $"Ngày {Text(busy)} đã có đề nghị đổi trực đang chờ: chờ xử lý xong hoặc rút đề nghị đó.");
        }

        var days = dates.Select(d => new DutySwapDay(d, roster.CodeOf(me, d), roster.CodeOf(counterpart, d))).ToList();
        if (await SwapConflictAsync(roster, me, counterpart, days, cancellationToken).ConfigureAwait(false) is { } conflict)
        {
            return conflict;
        }

        var requester = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var other = (await attendance.ListStaffAsync([counterpart], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        DutySwapRequest swap;
        try
        {
            swap = DutySwapRequest.Create(roster.Id, requester, new AttendanceActor(counterpart, other?.FullName ?? DeletedAccount), days, request.Reason, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField(exception.Message.Contains("lý do", StringComparison.OrdinalIgnoreCase) || exception.Message.StartsWith("Tối đa", StringComparison.Ordinal)
                ? "reason"
                : "dates", exception.Message);
        }

        rosters.AddSwap(swap);
        return await SaveSwapAsync(swap, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người được đề nghị đồng ý: đề nghị chuyển Phòng KHTH duyệt.</summary>
    public Task<Result<DutySwapDto>> AcceptSwapAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeSwapAsync(id, (swap, me) =>
        {
            swap.Accept(me, clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);

    /// <summary>Người được đề nghị không đồng ý (ý kiến không bắt buộc).</summary>
    public Task<Result<DutySwapDto>> DeclineSwapAsync(Guid id, DutySwapNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeSwapAsync(id, (swap, me) =>
        {
            swap.Decline(me, request.Note, clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    /// <summary>Người đề nghị rút đề nghị còn chờ.</summary>
    public Task<Result<DutySwapDto>> CancelSwapAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeSwapAsync(id, (swap, me) =>
        {
            swap.Cancel(me, clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);

    /// <summary>
    /// Phòng KHTH duyệt đề nghị đã được người kia đồng ý: lịch đổi theo. Không duyệt được khi ô của hai người các ngày đó đã khác lúc đề
    /// nghị (lịch đã đổi vì đề nghị khác), hoặc người nhận ô trực có lịch trực khác đã duyệt cùng ngày.
    /// </summary>
    public async Task<Result<DutySwapDto>> ApproveSwapAsync(Guid id, DutySwapNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Approver)
        {
            return Forbidden();
        }

        var swap = await rosters.GetSwapAsync(id, cancellationToken).ConfigureAwait(false);
        if (swap is null)
        {
            return NotFoundSwap();
        }

        var roster = await rosters.GetAsync(swap.RosterId, cancellationToken).ConfigureAwait(false);
        if (roster is null || roster.Status != DutyRosterStatus.Approved)
        {
            return Error.BusinessRule("duty.swap.roster", "Lịch trực của đề nghị không còn ở trạng thái đã duyệt.");
        }

        if (swap.Status != DutySwapStatus.PendingApproval)
        {
            return Error.BusinessRule("duty.swap.state", "Đề nghị đổi trực không ở bước chờ duyệt (người được đề nghị chưa đồng ý, hoặc đã xử lý).");
        }

        var changed = swap.Items.FirstOrDefault(i =>
            !SameCell(roster.CodeOf(swap.RequesterUserId, i.Date), i.RequesterCode) || !SameCell(roster.CodeOf(swap.CounterpartUserId, i.Date), i.CounterpartCode));
        if (changed is not null)
        {
            return Error.BusinessRule(
                "duty.swap.changed", $"Lịch trực ngày {Text(changed.Date)} đã khác lúc đề nghị: không duyệt được, ghi lý do không duyệt để người đề nghị lập đề nghị mới.");
        }

        var days = swap.Items.Select(i => new DutySwapDay(i.Date, i.RequesterCode, i.CounterpartCode)).ToList();
        if (await SwapConflictAsync(roster, swap.RequesterUserId, swap.CounterpartUserId, days, cancellationToken).ConfigureAwait(false) is { } conflict)
        {
            return conflict;
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            swap.Approve(actor, request.Note, now);
            roster.Swap(swap.RequesterUserId, swap.CounterpartUserId, swap.Dates, actor.UserId, now);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("duty.swap.state", exception.Message);
        }

        return await SaveSwapAsync(swap, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng KHTH không duyệt đề nghị: phải ghi lý do.</summary>
    public async Task<Result<DutySwapDto>> RejectSwapAsync(Guid id, DutySwapNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Approver)
        {
            return Forbidden();
        }

        var swap = await rosters.GetSwapAsync(id, cancellationToken).ConfigureAwait(false);
        if (swap is null)
        {
            return NotFoundSwap();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            swap.Reject(actor, request.Note, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return swap.Status == DutySwapStatus.PendingApproval
                ? Error.ValidationField("note", exception.Message)
                : Error.BusinessRule("duty.swap.state", exception.Message);
        }

        return await SaveSwapAsync(swap, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Số việc cần chú ý về lịch trực trên menu.</summary>
    public async Task<Result<DutyCountsDto>> CountsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse || currentUser.UserId is not { } me)
        {
            return Forbidden();
        }

        var toAnswer = await rosters.CountSwapsAsync(DutySwapStatus.PendingCounterpart, me, cancellationToken).ConfigureAwait(false);
        if (!Approver)
        {
            return new DutyCountsDto(toAnswer, 0, 0);
        }

        return new DutyCountsDto(
            toAnswer,
            await rosters.CountSwapsAsync(DutySwapStatus.PendingApproval, null, cancellationToken).ConfigureAwait(false),
            await rosters.CountRostersAsync(DutyRosterStatus.Submitted, cancellationToken).ConfigureAwait(false));
    }

    // ----- Dựng đề nghị -----

    /// <summary>
    /// Sau khi đổi, người nhận ô của người kia (ô không trống) không được có ô ở lịch trực khác đã duyệt cùng ngày (mỗi ngày công một ký
    /// hiệu).
    /// </summary>
    private async Task<Error?> SwapConflictAsync(
        DutyRoster roster, Guid requester, Guid counterpart, IReadOnlyList<DutySwapDay> days, CancellationToken cancellationToken)
    {
        var receives = days
            .SelectMany(d => new[] { (UserId: requester, d.Date, Code: d.CounterpartCode), (UserId: counterpart, d.Date, Code: d.RequesterCode) })
            .Where(x => x.Code is not null)
            .ToList();
        if (receives.Count == 0)
        {
            return null;
        }

        var others = (await rosters.ListApprovedDaysAsync([requester, counterpart], days.Min(d => d.Date), days.Max(d => d.Date), cancellationToken)
                .ConfigureAwait(false))
            .Where(o => o.RosterId != roster.Id)
            .ToList();
        var clash = receives
            .Select(r => (Receive: r, Other: others.FirstOrDefault(o => o.UserId == r.UserId && o.Date == r.Date)))
            .FirstOrDefault(x => x.Other is not null);
        if (clash.Other is null)
        {
            return null;
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var person = (await attendance.ListStaffAsync([clash.Receive.UserId], cancellationToken).ConfigureAwait(false)).FirstOrDefault()?.FullName
            ?? DeletedAccount;
        return Error.BusinessRule(
            "duty.swap.conflict",
            $"{person} ngày {Text(clash.Receive.Date)} đã có {clash.Other.Code} ở lịch {RosterName(clash.Other.Kind, clash.Other.DepartmentId, clash.Other.Title, names)}: không nhận thêm ô trực ngày này được.");
    }

    private async Task<Result<DutySwapDto>> ChangeSwapAsync(Guid id, Func<DutySwapRequest, Guid, Task<Error?>> change, CancellationToken cancellationToken)
    {
        if (!CanUse || currentUser.UserId is not { } me)
        {
            return Forbidden();
        }

        var swap = await rosters.GetSwapAsync(id, cancellationToken).ConfigureAwait(false);
        if (swap is null || (swap.RequesterUserId != me && swap.CounterpartUserId != me && !Approver))
        {
            return NotFoundSwap();
        }

        try
        {
            if (await change(swap, me).ConfigureAwait(false) is { } error)
            {
                return error;
            }
        }
        catch (DomainException exception)
        {
            return exception.Message.StartsWith("Tối đa", StringComparison.Ordinal)
                ? Error.ValidationField("note", exception.Message)
                : Error.BusinessRule("duty.swap.state", exception.Message);
        }

        return await SaveSwapAsync(swap, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<DutySwapDto>> SaveSwapAsync(DutySwapRequest swap, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("duty.swap.changed", "Đề nghị đổi trực hoặc lịch trực vừa được người khác cập nhật: tải lại rồi làm lại.");
        }

        await PushSwapAsync(swap, cancellationToken).ConfigureAwait(false);
        return (await ToSwapDtosAsync([swap], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>
    /// Thông báo đẩy đổi trực (quyết định 98) sau khi lưu: đề nghị mới báo người được đề nghị; người kia đồng ý thì báo Phòng KHTH duyệt;
    /// kết quả (đồng ý/không, duyệt/không duyệt) báo người đề nghị, duyệt thì báo cả người kia; rút đề nghị thì báo người kia. Không báo
    /// người đang thao tác.
    /// </summary>
    private Task PushSwapAsync(DutySwapRequest swap, CancellationToken cancellationToken)
    {
        var dates = swap.Dates;
        var when = dates.Count == 1 ? $"ngày {Text(dates[0])}" : $"{dates.Count} ngày từ {Text(dates[0])}";
        Domain.Notifications.PushTopics topic = Domain.Notifications.PushTopics.Personnel;
        const string url = "/cham-cong/lich-truc";
        var tag = $"duty-swap-{swap.Id:N}";
        switch (swap.Status)
        {
            case DutySwapStatus.PendingCounterpart:
                push.Notify(swap.CounterpartUserId, new Notifications.PushPayload(topic, "Đề nghị đổi trực", $"{swap.RequesterName} đề nghị đổi trực với bạn {when}. Mở phần mềm để trả lời.", url, tag));
                break;
            case DutySwapStatus.PendingApproval:
                push.Notify(swap.RequesterUserId, new Notifications.PushPayload(topic, "Đổi trực: người kia đã đồng ý", $"{swap.CounterpartName} đồng ý đổi trực {when}, chờ duyệt.", url, tag));
                return push.NotifyAsync(
                    [Domain.Authorization.Permissions.DutyApprove],
                    _ => true,
                    new Notifications.PushPayload(topic, "Đổi trực chờ duyệt", $"{swap.RequesterName} đổi trực với {swap.CounterpartName} {when}.", url, tag),
                    cancellationToken);
            case DutySwapStatus.Declined:
                push.Notify(swap.RequesterUserId, new Notifications.PushPayload(topic, "Đổi trực không được đồng ý", $"{swap.CounterpartName} không đồng ý đổi trực {when}.", url, tag));
                break;
            case DutySwapStatus.Approved:
                push.Notify([swap.RequesterUserId, swap.CounterpartUserId], new Notifications.PushPayload(topic, "Đổi trực đã được duyệt", $"Đổi trực giữa {swap.RequesterName} và {swap.CounterpartName} {when} đã được duyệt.", url, tag));
                break;
            case DutySwapStatus.Rejected:
                push.Notify([swap.RequesterUserId, swap.CounterpartUserId], new Notifications.PushPayload(topic, "Đổi trực không được duyệt", $"Đổi trực giữa {swap.RequesterName} và {swap.CounterpartName} {when} không được duyệt.", url, tag));
                break;
            case DutySwapStatus.Cancelled:
                push.Notify(swap.CounterpartUserId, new Notifications.PushPayload(topic, "Đề nghị đổi trực đã rút", $"{swap.RequesterName} đã rút đề nghị đổi trực {when}.", url, tag));
                break;
        }

        return Task.CompletedTask;
    }

    private async Task<IReadOnlyList<DutySwapDto>> ToSwapDtosAsync(IReadOnlyList<DutySwapRequest> swaps, CancellationToken cancellationToken)
    {
        if (swaps.Count == 0)
        {
            return [];
        }

        var summaries = (await rosters.ListByIdsAsync([.. swaps.Select(s => s.RosterId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.Id);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var me = currentUser.UserId;
        return
        [
            .. swaps.Select(s =>
            {
                var roster = summaries.GetValueOrDefault(s.RosterId);
                var counterpartTurn = s.Status == DutySwapStatus.PendingCounterpart && s.CounterpartUserId == me;
                var approverTurn = s.Status == DutySwapStatus.PendingApproval && Approver;
                return new DutySwapDto(
                    s.Id,
                    s.RosterId,
                    roster is null ? string.Empty : RosterName(roster.Kind, roster.DepartmentId, roster.Title, names),
                    roster?.Year ?? 0,
                    roster?.Month ?? 0,
                    s.RequesterUserId,
                    s.RequesterName,
                    s.CounterpartUserId,
                    s.CounterpartName,
                    s.Reason,
                    s.Status,
                    [.. s.Items.OrderBy(i => i.Date).Select(i => new DutySwapItemDto(i.Date, i.RequesterCode, i.CounterpartCode))],
                    s.CreatedAtUtc,
                    s.AnsweredAtUtc,
                    s.AnswerNote,
                    s.DecidedByName,
                    s.DecidedAtUtc,
                    s.DecisionNote,
                    CanAccept: counterpartTurn,
                    CanDecline: counterpartTurn,
                    CanCancel: s.IsPending && s.RequesterUserId == me,
                    CanApprove: approverTurn,
                    CanReject: approverTurn);
            }),
        ];
    }

    /// <summary>Hai ô giống nhau: cùng trống, hoặc cùng ký hiệu (không phân biệt hoa thường).</summary>
    private static bool SameCell(string? a, string? b) => (a is null && b is null) || AttendanceSymbol.SameCode(a, b);

    private static Error NotFoundSwap() => Error.NotFound("duty.swap.not_found", "Không tìm thấy đề nghị đổi trực.");
}
