using Consent.Domain.Common;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Meetings;

public sealed partial class MeetingService
{
    /// <summary>Họp định kỳ: tổng số dòng người được mời của mọi buổi tối đa 20.000 (ví dụ 53 buổi × 377 người).</summary>
    public const int MaxSeriesInvitations = 20_000;

    /// <summary>
    /// Tạo cuộc họp (họp định kỳ: tạo mọi buổi). Phòng họp phải đang dùng và còn trống mọi buổi (trùng giờ với cuộc họp đang giữ phòng thì báo
    /// các buổi trùng); đặt phòng chờ Phòng HCQT duyệt.
    /// </summary>
    public async Task<Result<MeetingDto>> CreateAsync(CreateMeetingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanUse)
        {
            return MeetingErrors.Forbidden();
        }

        if (!Enum.IsDefined(request.Repeat))
        {
            return Error.ValidationField("repeat", "Cách lặp lại không hợp lệ.");
        }

        if (request.Repeat != MeetingRepeat.None && request.RepeatUntil is null)
        {
            return Error.ValidationField("repeatUntil", "Chọn ngày kết thúc lặp lại.");
        }

        var department = request.DepartmentId ?? currentUser.DepartmentId;
        if (request.DepartmentId is { } chosen && !currentUser.DepartmentIds.Contains(chosen))
        {
            return Error.ValidationField("departmentId", "Chỉ chọn được khoa/phòng của bạn làm đơn vị tổ chức.");
        }

        var room = await RoomAsync(request.RoomId, null, cancellationToken).ConfigureAwait(false);
        if (room.IsFailure)
        {
            return room.Error!;
        }

        var leads = await LeadsAsync(request.ChairUserId, request.SecretaryUserId, cancellationToken).ConfigureAwait(false);
        if (leads.IsFailure)
        {
            return leads.Error!;
        }

        var invitees = await ExpandAsync(request.Invitees, cancellationToken).ConfigureAwait(false);
        if (invitees.IsFailure)
        {
            return invitees.Error!;
        }

        var organizer = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var startsAt = request.StartsAt.ToUniversalTime();
        var duration = request.EndsAt.ToUniversalTime() - startsAt;
        var firstLocal = MeetingErrors.Local(startsAt);
        var created = new List<Meeting>();
        try
        {
            var starts = MeetingSchedule.Starts(firstLocal, request.Repeat, request.RepeatInterval, request.RepeatUntil ?? DateOnly.FromDateTime(firstLocal));
            if (starts.Count * (invitees.Value.Count + 2) > MaxSeriesInvitations)
            {
                return Error.ValidationField(
                    "repeatUntil", $"Họp định kỳ mời quá nhiều người cho {starts.Count} buổi: chọn ngày kết thúc lặp lại sớm hơn hoặc mời ít người hơn.");
            }

            var seriesId = starts.Count > 1 ? Guid.CreateVersion7() : (Guid?)null;
            var rule = seriesId is null
                ? null
                : MeetingSchedule.Describe(firstLocal, request.Repeat, request.RepeatInterval, request.RepeatUntil!.Value);
            foreach (var local in starts)
            {
                var start = MeetingErrors.Utc(local);
                var details = new MeetingDetails(
                    request.Title, request.Content, request.Kind, request.IsConfidential, request.Capacity, start, start + duration,
                    request.RoomId, request.Location, request.LateAfterMinutes ?? Meeting.DefaultLateAfterMinutes);
                var meeting = Meeting.Create(details, organizer, department, leads.Value.Chair, leads.Value.Secretary, seriesId, rule, now);
                meeting.Invite(invitees.Value, now);
                created.Add(meeting);
            }
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (room.Value is { } chosenRoom)
        {
            var busy = await ConflictsAsync(chosenRoom, created, cancellationToken).ConfigureAwait(false);
            if (busy is not null)
            {
                return Error.ValidationField("roomId", busy);
            }
        }

        foreach (var meeting in created)
        {
            meetings.Add(meeting);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        PushInvited(created[0], Participants(created[0]), created.Count);
        await PushRoomPendingAsync(created[0], created.Count, cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(created[0], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sửa một cuộc họp (người tổ chức, thư ký). Đổi giờ hoặc phòng thì kiểm tra phòng trống và đặt phòng chờ duyệt lại.</summary>
    public async Task<Result<MeetingDto>> UpdateAsync(Guid id, UpdateMeetingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await RunAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var room = await RoomAsync(request.RoomId, meeting.RoomId, cancellationToken).ConfigureAwait(false);
        if (room.IsFailure)
        {
            return room.Error!;
        }

        var leads = await LeadsAsync(request.ChairUserId, request.SecretaryUserId, cancellationToken).ConfigureAwait(false);
        if (leads.IsFailure)
        {
            return leads.Error!;
        }

        var startsAt = request.StartsAt.ToUniversalTime();
        var endsAt = request.EndsAt.ToUniversalTime();
        var retimed = startsAt != meeting.StartsAtUtc || endsAt != meeting.EndsAtUtc;
        var rebook = request.RoomId != meeting.RoomId || retimed;
        try
        {
            meeting.Update(
                new MeetingDetails(
                    request.Title, request.Content, request.Kind, request.IsConfidential, request.Capacity, startsAt, endsAt, request.RoomId, request.Location,
                    request.LateAfterMinutes ?? meeting.LateAfterMinutes),
                leads.Value.Chair,
                leads.Value.Secretary,
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (rebook && room.Value is { } chosenRoom)
        {
            var busy = await ConflictsAsync(chosenRoom, [meeting], cancellationToken).ConfigureAwait(false);
            if (busy is not null)
            {
                return Error.ValidationField("roomId", busy);
            }
        }

        return await SaveAsync(
            () => ToDetailAsync(meeting, cancellationToken),
            cancellationToken,
            async () =>
            {
                if (retimed)
                {
                    PushRescheduled(meeting);
                }

                if (rebook)
                {
                    await PushRoomPendingAsync(meeting, 1, cancellationToken).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
    }

    /// <summary>Bắt đầu cuộc họp (thư ký, người tổ chức; quyết định 95): đi trễ tính từ lúc này.</summary>
    public Task<Result<MeetingDto>> StartAsync(Guid id, CancellationToken cancellationToken) =>
        RunStepAsync(id, (meeting, actor, now) => meeting.Start(actor, now), cancellationToken);

    /// <summary>Kết thúc cuộc họp (thư ký, người tổ chức; quyết định 95): giờ kết thúc là lúc này, đóng điểm danh bằng mã.</summary>
    public Task<Result<MeetingDto>> EndAsync(Guid id, CancellationToken cancellationToken) =>
        RunStepAsync(id, (meeting, actor, now) => meeting.End(actor, now), cancellationToken);

    /// <summary>
    /// Đổi giờ họp (người tổ chức, thư ký; quyết định 95) mọi lúc trước khi kết thúc, có lý do; kiểm tra phòng còn trống ở giờ mới; người
    /// được mời thấy cuộc họp có thay đổi.
    /// </summary>
    public async Task<Result<MeetingDto>> RescheduleAsync(Guid id, RescheduleMeetingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await RunAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            meeting.Reschedule(request.StartsAt.ToUniversalTime(), request.EndsAt.ToUniversalTime(), request.Reason, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (meeting.HoldsRoom && await meetings.GetRoomAsync(meeting.RoomId!.Value, cancellationToken).ConfigureAwait(false) is { } room)
        {
            var busy = await ConflictsAsync(room, [meeting], cancellationToken).ConfigureAwait(false);
            if (busy is not null)
            {
                return Error.ValidationField("startsAt", busy);
            }
        }

        return await SaveAsync(
            () => ToDetailAsync(meeting, cancellationToken),
            cancellationToken,
            () =>
            {
                PushRescheduled(meeting);
                return PushRoomPendingAsync(meeting, 1, cancellationToken);
            }).ConfigureAwait(false);
    }

    /// <summary>Hủy cuộc họp (người tổ chức, thư ký), ghi lý do.</summary>
    public async Task<Result<MeetingDto>> CancelAsync(Guid id, MeetingReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await RunAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.Cancel(request.Reason, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken, Then(() => PushCancelled(found.Value)))
            .ConfigureAwait(false);
    }

    /// <summary>Hủy các buổi chưa diễn ra của cuộc họp định kỳ, từ buổi <c>FromMeetingId</c> trở đi (người tổ chức, thư ký của buổi đó).</summary>
    public async Task<Result<MeetingDto>> CancelSeriesAsync(Guid seriesId, CancelMeetingSeriesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await RunAsync(request.FromMeetingId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (found.Value.SeriesId != seriesId)
        {
            return Error.ValidationField("fromMeetingId", "Buổi họp không thuộc cuộc họp định kỳ này.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var series = await meetings.ListSeriesAsync(seriesId, cancellationToken).ConfigureAwait(false);
        var cancelled = series.Where(m => m.StartsAtUtc >= found.Value.StartsAtUtc && !m.IsCancelled && !m.HasEnded(now)).ToList();
        try
        {
            foreach (var meeting in cancelled)
            {
                meeting.Cancel(request.Reason, actor, now);
            }
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        var from = series.FirstOrDefault(m => m.Id == found.Value.Id) ?? found.Value;
        return await SaveAsync(
                () => ToDetailAsync(from, cancellationToken),
                cancellationToken,
                Then(() =>
                {
                    if (cancelled.Count > 0)
                    {
                        PushCancelled(cancelled[0], cancelled.Count);
                    }
                }))
            .ConfigureAwait(false);
    }

    /// <summary>Mời thêm (người tổ chức, thư ký): từng người, cả khoa/phòng, nhóm, vai trò; bỏ qua người đã có tên.</summary>
    public async Task<Result<MeetingDto>> InviteAsync(Guid id, MeetingInviteeSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var found = await RunAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var invitees = await ExpandAsync(selection, cancellationToken).ConfigureAwait(false);
        if (invitees.IsFailure)
        {
            return invitees.Error!;
        }

        if (invitees.Value.Count == 0)
        {
            return Error.ValidationField("invitees", "Chọn người, khoa/phòng, nhóm hoặc vai trò để mời.");
        }

        var before = Participants(found.Value).ToHashSet();
        try
        {
            found.Value.Invite(invitees.Value, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(
                () => ToDetailAsync(found.Value, cancellationToken),
                cancellationToken,
                Then(() => PushInvited(found.Value, Participants(found.Value).Where(id => !before.Contains(id)))))
            .ConfigureAwait(false);
    }

    /// <summary>Bỏ một người khỏi danh sách (người tổ chức, thư ký).</summary>
    public async Task<Result<MeetingDto>> RemoveInviteeAsync(Guid id, Guid inviteeId, CancellationToken cancellationToken)
    {
        var found = await RunAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        try
        {
            found.Value.RemoveInvitee(inviteeId, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Trả lời lời mời: tham dự, hoặc vắng kèm lý do.</summary>
    public async Task<Result<MeetingDto>> AnswerAsync(Guid id, MeetingAnswerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        try
        {
            found.Value.Respond(currentUser.UserId!.Value, request.Response, request.Note, clock.UtcNow);
            found.Value.MarkSeen(currentUser.UserId.Value, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Đề nghị cử người khác dự thay (chủ trì hoặc thư ký duyệt).</summary>
    public async Task<Result<MeetingDto>> RequestSubstituteAsync(Guid id, MeetingSubstituteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var substitute = (await meetings
            .ListPeopleAsync(new MeetingPeopleFilter(UserIds: [request.SubstituteUserId]), cancellationToken)
            .ConfigureAwait(false)).FirstOrDefault();
        if (substitute is null)
        {
            return Error.ValidationField("substituteUserId", "Chọn người dự thay (nhân viên đang dùng được phòng họp).");
        }

        try
        {
            found.Value.RequestSubstitute(
                currentUser.UserId!.Value,
                new MeetingPerson(substitute.UserId, substitute.FullName, substitute.DepartmentId),
                request.Note,
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Chủ trì hoặc thư ký đồng ý, không đồng ý (ghi lý do) đề nghị cử người thay.</summary>
    public async Task<Result<MeetingDto>> DecideSubstituteAsync(
        Guid id, Guid inviteeId, MeetingDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (!found.Value.IsLead(currentUser.UserId!.Value))
        {
            return Error.Forbidden("meetings.not_lead", "Chủ trì hoặc thư ký cuộc họp duyệt đề nghị cử người thay.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.DecideSubstitute(inviteeId, request.Approve, request.Note, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Đăng ký dự họp mở.</summary>
    public async Task<Result<MeetingDto>> RegisterAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var me = await PersonAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.Register(me, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Common.ConflictException)
        {
            return Error.Conflict("meetings.register_busy", "Có người vừa đăng ký cùng lúc: bấm Đăng ký lại.");
        }

        return await ToDetailAsync(found.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bỏ đăng ký họp mở.</summary>
    public async Task<Result<MeetingDto>> UnregisterAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        try
        {
            found.Value.Unregister(currentUser.UserId!.Value, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người có tên đã xem cuộc họp: bỏ dấu "có thay đổi".</summary>
    public async Task<Result> SeenAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return Result.Failure(found.Error!);
        }

        found.Value.MarkSeen(currentUser.UserId!.Value, clock.UtcNow);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Common.ConflictException)
        {
            // Đánh dấu đã xem không quan trọng: lần xem sau đánh dấu lại.
        }

        return Result.Success();
    }

    /// <summary>Phòng HCQT duyệt hoặc không duyệt (ghi lý do) đặt phòng của một cuộc họp.</summary>
    public async Task<Result<MeetingDto>> DecideRoomAsync(Guid id, MeetingDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageForbidden();
        }

        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.DecideRoom(request.Approve, request.Note, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken, Then(() => PushRoomDecided(found.Value)))
            .ConfigureAwait(false);
    }

    /// <summary>Phòng HCQT duyệt hoặc không duyệt cùng lúc mọi buổi đang chờ duyệt của cuộc họp định kỳ. Trả về số buổi đã xử lý.</summary>
    public async Task<Result<MeetingBatchResultDto>> DecideSeriesRoomAsync(
        Guid seriesId, MeetingDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is null)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!Manages)
        {
            return ManageForbidden();
        }

        var now = clock.UtcNow;
        var pending = (await meetings.ListSeriesAsync(seriesId, cancellationToken).ConfigureAwait(false))
            .Where(m => m.RoomStatus == MeetingRoomStatus.Pending && !m.IsCancelled && !m.HasEnded(now))
            .ToList();
        if (pending.Count == 0)
        {
            return Error.NotFound("meetings.series_not_pending", "Cuộc họp định kỳ không còn buổi nào chờ duyệt phòng.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var meeting in pending)
            {
                meeting.DecideRoom(request.Approve, request.Note, actor, now);
            }
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(
                () => Task.FromResult(new MeetingBatchResultDto(pending.Count)),
                cancellationToken,
                Then(() => PushRoomDecided(pending.MinBy(m => m.StartsAtUtc)!, pending.Count)))
            .ConfigureAwait(false);
    }

    /// <summary>Phòng HCQT thu hồi phòng đã duyệt (ghi lý do).</summary>
    public async Task<Result<MeetingDto>> RevokeRoomAsync(Guid id, MeetingReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageForbidden();
        }

        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.RevokeRoom(request.Reason, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken, Then(() => PushRoomRevoked(found.Value)))
            .ConfigureAwait(false);
    }

    private async Task<Result<MeetingDto>> RunStepAsync(Guid id, Action<Meeting, MeetingActor, DateTimeOffset> step, CancellationToken cancellationToken)
    {
        var found = await RunAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            step(found.Value, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cuộc họp người xem được điều hành (người tổ chức, thư ký).</summary>
    private async Task<Result<Meeting>> RunAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found;
        }

        var me = currentUser.UserId!.Value;
        return found.Value.OrganizerUserId == me || found.Value.SecretaryUserId == me
            ? found
            : Error.Forbidden("meetings.not_organizer", "Người tổ chức hoặc thư ký cuộc họp mới sửa, hủy, mời thêm được.");
    }

    /// <summary>Phòng họp đã chọn: phải có và đang dùng (giữ phòng cũ đã ngưng sử dụng thì vẫn được).</summary>
    private async Task<Result<MeetingRoom?>> RoomAsync(Guid? roomId, Guid? currentRoomId, CancellationToken cancellationToken)
    {
        if (roomId is not { } id)
        {
            return Result<MeetingRoom?>.Success(null);
        }

        var room = await meetings.GetRoomAsync(id, cancellationToken).ConfigureAwait(false);
        if (room is null)
        {
            return Error.ValidationField("roomId", "Không tìm thấy phòng họp.");
        }

        return room.IsActive || id == currentRoomId
            ? Result<MeetingRoom?>.Success(room)
            : Error.ValidationField("roomId", $"Phòng {room.Name} đã ngưng sử dụng: chọn phòng khác.");
    }

    private async Task<Result<(MeetingPerson Chair, MeetingPerson Secretary)>> LeadsAsync(
        Guid chairId, Guid secretaryId, CancellationToken cancellationToken)
    {
        if (chairId == Guid.Empty)
        {
            return Error.ValidationField("chairUserId", "Chọn người chủ trì.");
        }

        if (secretaryId == Guid.Empty)
        {
            return Error.ValidationField("secretaryUserId", "Chọn thư ký.");
        }

        var people = (await meetings.ListPeopleAsync(new MeetingPeopleFilter(UserIds: [chairId, secretaryId]), cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.UserId);
        if (!people.TryGetValue(chairId, out var chair))
        {
            return Error.ValidationField("chairUserId", "Người chủ trì không dùng được phòng họp (tài khoản ngưng sử dụng hoặc chưa có quyền).");
        }

        if (!people.TryGetValue(secretaryId, out var secretary))
        {
            return Error.ValidationField("secretaryUserId", "Thư ký không dùng được phòng họp (tài khoản ngưng sử dụng hoặc chưa có quyền).");
        }

        return (new MeetingPerson(chair.UserId, chair.FullName, chair.DepartmentId),
            new MeetingPerson(secretary.UserId, secretary.FullName, secretary.DepartmentId));
    }

    /// <summary>
    /// Người được mời theo lựa chọn trên biểu mẫu, mỗi người một lần (theo thứ tự: từng người, nhóm, vai trò, khoa/phòng). Mời theo khoa/phòng,
    /// nhóm, vai trò chỉ lấy nhân viên dùng được phòng họp; chọn từng người mà có người không dùng được thì báo lỗi.
    /// </summary>
    private async Task<Result<IReadOnlyList<MeetingInviteDraft>>> ExpandAsync(MeetingInviteeSelection? selection, CancellationToken cancellationToken)
    {
        var drafts = new List<MeetingInviteDraft>();
        if (selection is null)
        {
            return Result.Success<IReadOnlyList<MeetingInviteDraft>>(drafts);
        }

        var seen = new HashSet<Guid>();
        void Add(IEnumerable<MeetingPersonDto> people, MeetingInviteSource source, string? sourceName)
        {
            foreach (var person in people.Where(p => seen.Add(p.UserId)))
            {
                drafts.Add(new MeetingInviteDraft(new MeetingPerson(person.UserId, person.FullName, person.DepartmentId), source, sourceName));
            }
        }

        var userIds = (selection.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (userIds.Count > 0)
        {
            var people = await meetings.ListPeopleAsync(new MeetingPeopleFilter(UserIds: userIds), cancellationToken).ConfigureAwait(false);
            if (people.Count != userIds.Count)
            {
                return Error.ValidationField("invitees", "Có người được chọn không dùng được phòng họp (tài khoản ngưng sử dụng hoặc chưa có quyền).");
            }

            Add(people, MeetingInviteSource.Individual, null);
        }

        var groupIds = (selection.GroupIds ?? []).Distinct().ToList();
        if (groupIds.Count > 0)
        {
            var groups = (await meetings.ListGroupsAsync(includeInactive: false, cancellationToken).ConfigureAwait(false))
                .Where(g => groupIds.Contains(g.Id))
                .ToList();
            if (groups.Count != groupIds.Count)
            {
                return Error.ValidationField("invitees", "Có nhóm mời không còn sử dụng: tải lại trang rồi chọn lại.");
            }

            foreach (var group in groups)
            {
                var members = await meetings
                    .ListPeopleAsync(new MeetingPeopleFilter(UserIds: [.. group.Members.Select(m => m.UserId)]), cancellationToken)
                    .ConfigureAwait(false);
                Add(members, MeetingInviteSource.Group, group.Name);
            }
        }

        var roleIds = (selection.RoleIds ?? []).Distinct().ToList();
        if (roleIds.Count > 0)
        {
            var roles = (await meetings.ListRolesAsync(cancellationToken).ConfigureAwait(false)).Where(r => roleIds.Contains(r.Id)).ToList();
            if (roles.Count != roleIds.Count)
            {
                return Error.ValidationField("invitees", "Có vai trò không mời được (vai trò không có quyền dùng phòng họp).");
            }

            foreach (var role in roles)
            {
                var members = await meetings.ListPeopleAsync(new MeetingPeopleFilter(RoleIds: [role.Id]), cancellationToken).ConfigureAwait(false);
                Add(members, MeetingInviteSource.Role, role.Name);
            }
        }

        var departmentIds = (selection.DepartmentIds ?? []).Distinct().ToList();
        if (departmentIds.Count > 0)
        {
            var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
            if (departmentIds.Any(d => !names.ContainsKey(d)))
            {
                return Error.ValidationField("invitees", "Không tìm thấy khoa/phòng được chọn.");
            }

            foreach (var department in departmentIds)
            {
                var members = await meetings
                    .ListPeopleAsync(new MeetingPeopleFilter(DepartmentIds: [department]), cancellationToken)
                    .ConfigureAwait(false);
                Add(members, MeetingInviteSource.Department, names[department]);
            }
        }

        return drafts.Count > Meeting.MaxInvitees
            ? Error.ValidationField("invitees", $"Một cuộc họp mời tối đa {Meeting.MaxInvitees} người (đang chọn {drafts.Count} người).")
            : Result.Success<IReadOnlyList<MeetingInviteDraft>>(drafts);
    }

    /// <summary>Câu báo các buổi trùng giờ với cuộc họp đang giữ phòng (tối đa ba buổi); <c>null</c> khi phòng trống mọi buổi.</summary>
    private async Task<string?> ConflictsAsync(MeetingRoom room, IReadOnlyList<Meeting> planned, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId!.Value;
        var exceptIds = planned.Select(m => m.Id).ToList();
        var lines = new List<string>();
        foreach (var meeting in planned)
        {
            var busy = await meetings
                .FindRoomConflictsAsync(room.Id, meeting.StartsAtUtc, meeting.EndsAtUtc, exceptIds, cancellationToken)
                .ConfigureAwait(false);
            foreach (var other in busy.OrderBy(b => b.StartsAtUtc))
            {
                var title = other.IsConfidential && other.OrganizerUserId != me && !other.IsLead(me) ? "họp kín" : other.Title;
                lines.Add($"{MeetingErrors.When(other.StartsAtUtc, other.EndsAtUtc)} ({title})");
            }

            if (lines.Count >= 3)
            {
                break;
            }
        }

        return lines.Count == 0 ? null : $"Phòng {room.Name} đã có cuộc họp: {string.Join("; ", lines.Take(3))}.";
    }

    private async Task<MeetingActor> ActorAsync(CancellationToken cancellationToken)
    {
        var person = await PersonAsync(cancellationToken).ConfigureAwait(false);
        return new MeetingActor(person.UserId, person.Name);
    }

    private async Task<MeetingPerson> PersonAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new MeetingPerson(id, user?.FullName ?? currentUser.UserName ?? "Không rõ", user?.DepartmentId ?? currentUser.DepartmentId);
    }
}

/// <summary>Kết quả thao tác trên nhiều buổi họp: số buổi đã xử lý.</summary>
public sealed record MeetingBatchResultDto(int Count);
