using Consent.Application.Abstractions;
using Consent.Application.Attendance;
using Consent.Application.Common;
using Consent.Application.Notifications;
using Consent.Application.Settings;
using Consent.Domain.Authorization;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Meetings;

/// <summary>
/// Cuộc họp (quyết định 85). Mọi nhân viên (quyền <c>meetings.use</c>) tạo cuộc họp, đặt phòng, mời, trả lời lời mời, đăng ký họp mở; người tổ
/// chức và thư ký sửa, hủy, mời thêm; chủ trì, thư ký duyệt đề nghị cử người thay; Phòng HCQT (<c>meetings.manage</c>) duyệt đặt phòng. Người
/// có tên trong cuộc họp xem đủ; Phòng HCQT xem cuộc họp để duyệt phòng nhưng không thấy tên, nội dung, danh sách của họp kín; họp mở ai cũng
/// xem được để đăng ký (không thấy danh sách người). Điểm danh họp (quyết định 85b): xem <c>MeetingService.CheckIn.cs</c>. Sau họp (quyết
/// định 85c): xem <c>MeetingService.AfterMeeting.cs</c> (chốt điểm danh, biên bản, in, xuất) và <c>MeetingService.Tasks.cs</c> (việc
/// giao sau họp, file đính kèm).
/// </summary>
public sealed partial class MeetingService(
    IMeetingRepository meetings,
    IUserRepository users,
    IDepartmentRepository departments,
    IAttendancePunchRepository punches,
    NetworkAccessService network,
    IBlindIndexer blindIndexer,
    IDocumentStore documents,
    IMeetingPdfRenderer meetingPdf,
    IDigitalSigner signer,
    IEnumerable<ITabularFileWriter> writers,
    SettingsService hospital,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    PushNotifier push)
{
    /// <summary>Danh sách cuộc họp của tôi mặc định từ hôm nay đến 60 ngày tới.</summary>
    public const int UpcomingDays = 60;

    /// <summary>
    /// Họp mở để đăng ký và số việc cần chú ý tính trên mọi cuộc họp chưa kết thúc trong 400 ngày tới (họp định kỳ lập trước tối đa một
    /// năm): lời mời họp xa vẫn là lời mời chưa trả lời.
    /// </summary>
    public const int HorizonDays = 400;

    /// <summary>Khoảng ngày tối đa mỗi lần xem danh sách cuộc họp của tôi.</summary>
    public const int MaxListDays = 400;

    /// <summary>Khoảng ngày tối đa mỗi lần xem lịch phòng họp.</summary>
    public const int MaxScheduleDays = 31;

    private const string HiddenTitle = "Họp kín";

    private bool Manages => currentUser.HasPermission(Permissions.MeetingsManage);

    private bool CanUse => Manages || currentUser.HasPermission(Permissions.MeetingsUse);

    /// <summary>
    /// Tham gia cuộc họp của mình (xem, trả lời, cử người thay, điểm danh, việc được giao): người dùng phòng họp hoặc nhân viên bất kỳ
    /// (quyết định 95: chủ trì, thư ký, người được mời là mọi nhân viên, kể cả vai trò chưa có quyền dùng phòng họp). Tạo cuộc họp, đặt
    /// phòng, họp mở, lịch phòng vẫn cần quyền dùng phòng họp.
    /// </summary>
    private bool CanTakePart => CanUse || currentUser.IsStaff;

    private DateOnly Today => MeetingErrors.LocalDate(clock.UtcNow);

    /// <summary>Cuộc họp của tôi (tổ chức, chủ trì, thư ký, có tên trong danh sách) có giờ trong khoảng ngày (giờ Việt Nam), sớm trước.</summary>
    public async Task<Result<IReadOnlyList<MeetingListItemDto>>> MineAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanTakePart)
        {
            return MeetingErrors.Forbidden();
        }

        var fromDate = from ?? Today;
        var toDate = to ?? Today.AddDays(UpcomingDays);
        if (toDate < fromDate || toDate.DayNumber - fromDate.DayNumber > MaxListDays)
        {
            return Error.ValidationField("to", $"Khoảng ngày không hợp lệ (tối đa {MaxListDays} ngày).");
        }

        var found = await meetings.ListForUserAsync(me, StartOf(fromDate), StartOf(toDate.AddDays(1)), cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        var minutes = await meetings.MinutesStatusesAsync([.. found.Select(m => m.Id)], cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MeetingListItemDto>>(
            [.. found
                .OrderBy(m => m.StartsAtUtc)
                .ThenBy(m => m.Title, StringComparer.CurrentCulture)
                .Select(m => Summary(m, me, true, names) with { MinutesStatus = VisibleMinutesStatus(m, me, minutes) })]);
    }

    /// <summary>Họp mở sắp tới (chưa hủy, chưa kết thúc) để đăng ký.</summary>
    public async Task<Result<IReadOnlyList<MeetingListItemDto>>> OpenAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanUse)
        {
            return MeetingErrors.Forbidden();
        }

        var now = clock.UtcNow;
        var found = await meetings.ListOpenAsync(now, now.AddDays(HorizonDays), cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MeetingListItemDto>>(
            [.. found.OrderBy(m => m.StartsAtUtc).Select(m => Summary(m, me, IsParticipant(m, me), names))]);
    }

    /// <summary>
    /// Lịch phòng họp trong khoảng ngày (giờ Việt Nam): phòng đang dùng và các cuộc họp đang giữ phòng (chờ duyệt, đã duyệt). Họp kín của người
    /// khác chỉ hiện "Họp kín" và khoa/phòng tổ chức.
    /// </summary>
    public async Task<Result<MeetingRoomScheduleDto>> ScheduleAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanUse)
        {
            return MeetingErrors.Forbidden();
        }

        if (to < from || to.DayNumber - from.DayNumber >= MaxScheduleDays)
        {
            return Error.ValidationField("to", $"Xem lịch tối đa {MaxScheduleDays} ngày một lần.");
        }

        var rooms = await meetings.ListRoomsAsync(includeInactive: true, cancellationToken).ConfigureAwait(false);
        var bookings = await meetings.ListRoomScheduleAsync(StartOf(from), StartOf(to.AddDays(1)), cancellationToken).ConfigureAwait(false);
        var mine = await meetings.ParticipatingAsync(me, [.. bookings.Select(b => b.Id)], cancellationToken).ConfigureAwait(false);
        var departmentNames = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var used = bookings.Select(b => b.RoomId).ToHashSet();
        return new MeetingRoomScheduleDto(
            [.. rooms.Where(r => r.IsActive || used.Contains(r.Id)).Select(MeetingCatalogService.ToDto)],
            [.. bookings
                .Where(b => b.RoomId is not null)
                .OrderBy(b => b.StartsAtUtc)
                .Select(b =>
                {
                    var hidden = b.IsConfidential && !mine.Contains(b.Id);
                    return new MeetingRoomBookingDto(
                        b.Id,
                        b.RoomId!.Value,
                        b.StartsAtUtc,
                        b.EndsAtUtc,
                        hidden ? HiddenTitle : b.Title,
                        hidden,
                        b.DepartmentId is { } department ? departmentNames.GetValueOrDefault(department) : null,
                        hidden ? null : b.OrganizerName,
                        b.RoomStatus,
                        mine.Contains(b.Id));
                })]);
    }

    /// <summary>Đặt phòng chờ Phòng HCQT duyệt, sớm trước.</summary>
    public async Task<Result<IReadOnlyList<MeetingRoomRequestDto>>> RoomRequestsAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!Manages)
        {
            return ManageForbidden();
        }

        var pending = await meetings.ListPendingRoomsAsync(clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        var perSeries = pending.Where(m => m.SeriesId is not null).GroupBy(m => m.SeriesId!.Value).ToDictionary(g => g.Key, g => g.Count());
        return Result.Success<IReadOnlyList<MeetingRoomRequestDto>>(
            [.. pending
                .OrderBy(m => m.StartsAtUtc)
                .Select(m => new MeetingRoomRequestDto(
                    Summary(m, me, IsParticipant(m, me), names),
                    m.SeriesId is { } series ? perSeries.GetValueOrDefault(series) : 0))]);
    }

    /// <summary>Số việc cần chú ý cho dải nhắc ở trang Tổng quan và số trên menu.</summary>
    public async Task<Result<MeetingCountsDto>> CountsAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanTakePart)
        {
            return MeetingErrors.Forbidden();
        }

        var now = clock.UtcNow;
        var today = Today;
        var mine = (await meetings.ListForUserAsync(me, now, now.AddDays(HorizonDays), cancellationToken).ConfigureAwait(false))
            .Where(m => !m.HasEnded(now))
            .ToList();
        var live = mine.Where(m => !m.IsCancelled).ToList();
        var requests = Manages ? (await meetings.ListPendingRoomsAsync(now, cancellationToken).ConfigureAwait(false)).Count : 0;
        var myTasks = await meetings.ListTasksForUserAsync(me, assigned: false, CountedTasks, cancellationToken).ConfigureAwait(false);
        var ledTasks = await meetings.ListTasksForUserAsync(me, assigned: true, CountedTasks, cancellationToken).ConfigureAwait(false);
        var minutesToApprove = await meetings.CountMinutesToApproveAsync(me, cancellationToken).ConfigureAwait(false);
        var toLock = await meetings.CountAttendanceToLockAsync(me, now.AddDays(-LockReminderDays), now, cancellationToken).ConfigureAwait(false);
        return new MeetingCountsDto(
            live.Count(m => !m.IsLead(me) && m.InviteeOf(me) is { Response: MeetingResponse.Pending, SubstituteStatus: not MeetingSubstituteStatus.Pending }),
            live.Count(m => MeetingErrors.LocalDate(m.StartsAtUtc) == today && Attends(m, me)),
            mine.Count(m => IsChanged(m, me)),
            live.Where(m => m.IsLead(me)).Sum(m => m.Invitees.Count(i => i.SubstituteStatus == MeetingSubstituteStatus.Pending)),
            live.Count(m => (m.OrganizerUserId == me || m.SecretaryUserId == me) && m.RoomStatus == MeetingRoomStatus.Rejected),
            requests,
            myTasks.Count(t => t.IsUnseen || t.IsOverdue(today) || t.IsDueSoon(today)),
            ledTasks.Count(t => t.Status == MeetingTaskStatus.Reported),
            minutesToApprove,
            toLock);
    }

    /// <summary>Chi tiết cuộc họp.</summary>
    public async Task<Result<MeetingDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.IsFailure ? found.Error! : await ToDetailAsync(found.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cuộc họp (theo dõi thay đổi) người xem được: có tên trong cuộc họp, Phòng HCQT, hoặc họp mở.</summary>
    private async Task<Result<Meeting>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanTakePart)
        {
            return MeetingErrors.Forbidden();
        }

        var meeting = await meetings.GetMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (meeting is null)
        {
            return MeetingErrors.NotFound();
        }

        return IsParticipant(meeting, me) || Manages || (meeting.Kind == MeetingKind.Open && CanUse)
            ? meeting
            : Error.Forbidden("meetings.not_invited", "Bạn không có tên trong cuộc họp này.");
    }

    private async Task<MeetingDto> ToDetailAsync(Meeting m, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId ?? Guid.Empty;
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        var participant = IsParticipant(m, me);
        var summary = Summary(m, me, participant, names);
        var showInvitees = participant || (Manages && !m.IsConfidential);
        int? seriesIndex = null;
        int? seriesTotal = null;
        if (m.SeriesId is { } seriesId)
        {
            var series = await meetings.ListSeriesAsync(seriesId, cancellationToken).ConfigureAwait(false);
            seriesTotal = series.Count;
            seriesIndex = series.OrderBy(s => s.StartsAtUtc).Select((s, i) => (s.Id, i)).First(x => x.Id == m.Id).i + 1;
        }

        var now = clock.UtcNow;
        var open = !m.IsCancelled && !m.HasEnded(now);
        var marker = IsMarker(m, me);
        var runs = open && marker;
        var mine = m.InviteeOf(me);
        var overseer = marker || m.IsLead(me);
        var after = participant ? await AfterMeetingAsync(m, me, overseer, cancellationToken).ConfigureAwait(false) : AfterMeetingView.None;
        var minutes = after.Minutes;
        var started = !m.IsCancelled && (now >= m.StartsAtUtc || m.IsStarted);
        var chair = m.ChairUserId == me;
        return new MeetingDto(
            summary,
            summary.Hidden ? null : m.Content,
            m.OrganizerUserId,
            m.ChairUserId,
            m.SecretaryUserId,
            m.CancelReason,
            m.CancelledByName,
            m.CancelledAtUtc,
            m.RoomDecidedByName,
            m.RoomDecisionNote,
            m.RoomDecidedAtUtc,
            seriesIndex,
            seriesTotal,
            showInvitees
                ? [.. m.Invitees
                    .OrderBy(i => i.UserId == m.ChairUserId ? 0 : i.UserId == m.SecretaryUserId ? 1 : 2)
                    .ThenBy(i => i.FullName, StringComparer.CurrentCulture)
                    .Select(i => ToDto(m, i, names, overseer || i.UserId == me))]
                : [],
            new MeetingActionsDto(
                Edit: runs,
                Cancel: runs,
                Invite: runs,
                Respond: open && mine is not null && mine.Response != MeetingResponse.Replaced && !m.IsLead(me),
                Register: open && m.Kind == MeetingKind.Open && (mine is null || mine.Response == MeetingResponse.Declined)
                    && (m.Capacity is not { } capacity || m.AttendingCount < capacity),
                Unregister: open && mine?.Source == MeetingInviteSource.SelfRegistered,
                DecideSubstitutes: open && m.IsLead(me) && m.Invitees.Any(i => i.SubstituteStatus == MeetingSubstituteStatus.Pending),
                DecideRoom: open && Manages && m.RoomStatus == MeetingRoomStatus.Pending,
                RevokeRoom: open && Manages && m.RoomStatus == MeetingRoomStatus.Approved,
                CheckInCode: runs,
                MarkAttendance: marker && !m.IsCancelled && now >= m.CheckInOpensAtUtc && !m.IsAttendanceLocked,
                LockAttendance: marker && !m.IsCancelled && m.HasEnded(now) && !m.IsAttendanceLocked,
                ReopenAttendance: overseer && !m.IsCancelled && m.IsAttendanceLocked,
                ExportAttendance: overseer && !m.IsCancelled,
                WriteMinutes: marker && started && (minutes is null || minutes.Status == MeetingMinutesStatus.Draft),
                DecideMinutes: chair && minutes?.Status == MeetingMinutesStatus.Submitted,
                ReopenMinutes: chair && minutes?.Status == MeetingMinutesStatus.Approved,
                PrintMinutes: after.MinutesVisible && minutes?.Body is not null,
                AssignTasks: overseer && started,
                Start: runs && !m.IsStarted && now >= m.CheckInOpensAtUtc,
                End: runs && m.IsStarted,
                Reschedule: runs,
                MinutesSigning: signer.IsEnabled),
            CheckInInfo(m, now, overseer),
            after.MinutesVisible ? ToDto(minutes!) : null,
            after.Files,
            after.Tasks,
            summary.Hidden
                ? null
                : new MeetingProgressDto(
                    m.StartedAtUtc, m.StartedByName, m.EndedAtUtc, m.EndedByName, m.RescheduleNote, m.RescheduledByName, m.RescheduledAtUtc));
    }

    /// <summary>
    /// Giờ điểm danh của cuộc họp; số người có mặt, đi trễ, vắng chỉ người tổ chức, chủ trì, thư ký xem. Tổng là mọi người có tên (trừ
    /// người đã có người dự thay), như danh sách dự họp và biên bản: người đã báo vắng cũng tính, chốt điểm danh thì thành vắng, nên
    /// có mặt + vắng + chưa điểm danh luôn bằng tổng (quyết định 85c).
    /// </summary>
    private static MeetingCheckInInfoDto CheckInInfo(Meeting m, DateTimeOffset now, bool overseer)
    {
        var listed = m.Invitees.Where(i => i.Response != MeetingResponse.Replaced).ToList();
        return new MeetingCheckInInfoDto(
            m.LateAfterMinutes,
            m.CheckInOpensAtUtc,
            m.IsCheckInOpen(now),
            overseer ? listed.Count : null,
            overseer ? listed.Count(i => i.Attendance == MeetingAttendance.Present) : null,
            overseer ? listed.Count(i => m.LateMinutes(i) > 0) : null,
            overseer ? listed.Count(i => i.Attendance == MeetingAttendance.Absent) : null,
            m.IsAttendanceLocked,
            m.AttendanceLockedAtUtc,
            m.AttendanceLockedByName,
            overseer ? m.AttendanceReopenNote : null,
            overseer ? m.AttendanceReopenedByName : null,
            overseer ? m.AttendanceReopenedAtUtc : null);
    }

    private MeetingListItemDto Summary(Meeting m, Guid me, bool participant, Names names)
    {
        var hidden = m.IsConfidential && !participant;
        var mine = m.InviteeOf(me);
        return new MeetingListItemDto(
            m.Id,
            hidden ? HiddenTitle : m.Title,
            hidden,
            m.Kind,
            m.IsConfidential,
            m.StartsAtUtc,
            m.EndsAtUtc,
            m.RoomId,
            m.RoomId is { } room ? names.Rooms.GetValueOrDefault(room) : null,
            m.Location,
            m.RoomStatus,
            m.Status,
            m.HasEnded(clock.UtcNow),
            m.OrganizerName,
            m.DepartmentId,
            m.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) : null,
            hidden ? string.Empty : m.ChairName,
            hidden ? string.Empty : m.SecretaryName,
            m.SeriesId,
            m.SeriesRule,
            m.AttendingCount,
            m.Invitees.Count,
            m.Capacity,
            new MeetingMyRoleDto(
                m.OrganizerUserId == me,
                m.ChairUserId == me,
                m.SecretaryUserId == me,
                mine is not null,
                mine?.Response,
                mine?.SubstituteStatus,
                mine?.SubstituteName,
                mine?.Source == MeetingInviteSource.SelfRegistered,
                mine?.Attendance,
                mine?.CheckedInAtUtc,
                mine is null ? 0 : m.LateMinutes(mine)),
            IsChanged(m, me),
            m.IsLead(me) ? m.Invitees.Count(i => i.SubstituteStatus == MeetingSubstituteStatus.Pending) : 0,
            !hidden && m.IsAttendanceLocked,
            StartedAtUtc: m.StartedAtUtc);
    }

    /// <summary>Trạng thái biên bản người xem được thấy: người tổ chức, chủ trì, thư ký thấy mọi trạng thái; người có tên khác chỉ khi đã duyệt.</summary>
    private static MeetingMinutesStatus? VisibleMinutesStatus(Meeting m, Guid me, IReadOnlyDictionary<Guid, MeetingMinutesStatus> statuses) =>
        statuses.TryGetValue(m.Id, out var status) && (IsOverseer(m, me) || status == MeetingMinutesStatus.Approved) ? status : null;

    /// <summary>Một người trong danh sách; điểm danh chỉ có khi người xem được xem (<paramref name="showAttendance"/>).</summary>
    private static MeetingInviteeDto ToDto(Meeting m, MeetingInvitee i, Names names, bool showAttendance) => new(
        i.Id,
        i.UserId,
        i.FullName,
        i.DepartmentId,
        i.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) : null,
        i.Source,
        i.SourceName,
        i.UserId == m.ChairUserId,
        i.UserId == m.SecretaryUserId,
        i.Response,
        i.ResponseNote,
        i.RespondedAtUtc,
        i.SubstituteStatus,
        i.SubstituteUserId,
        i.SubstituteName,
        i.SubstituteDecidedByName,
        i.SubstituteDecisionNote,
        i.SubstituteForInviteeId,
        showAttendance
            ? new MeetingInviteeAttendanceDto(i.Attendance, i.CheckedInAtUtc, i.CheckInMethod, m.LateMinutes(i), i.AttendanceByName, i.AttendanceNote)
            : null);

    private static bool IsParticipant(Meeting m, Guid me) => m.OrganizerUserId == me || m.IsLead(me) || m.InviteeOf(me) is not null;

    /// <summary>Người điểm danh của cuộc họp (quyết định 85b): người tổ chức, thư ký.</summary>
    private static bool IsMarker(Meeting m, Guid me) => m.OrganizerUserId == me || m.SecretaryUserId == me;

    /// <summary>Người này dự cuộc họp: chủ trì, thư ký hoặc có tên, chưa báo vắng, chưa cử người thay.</summary>
    private static bool Attends(Meeting m, Guid me) =>
        m.IsLead(me) || m.InviteeOf(me) is { Response: MeetingResponse.Pending or MeetingResponse.Accepted };

    /// <summary>Cuộc họp đổi giờ, phòng, địa điểm hoặc bị hủy sau lần cuối người có tên xem.</summary>
    private static bool IsChanged(Meeting m, Guid me) =>
        m.ChangedAtUtc is { } changed
        && m.InviteeOf(me) is { } invitee
        && invitee.Response != MeetingResponse.Replaced
        && (invitee.SeenAtUtc is not { } seen || seen < changed);

    private static DateTimeOffset StartOf(DateOnly date) => MeetingErrors.Utc(date.ToDateTime(TimeOnly.MinValue));

    private async Task<Names> NamesAsync(CancellationToken cancellationToken)
    {
        var rooms = await meetings.ListRoomsAsync(includeInactive: true, cancellationToken).ConfigureAwait(false);
        return new Names(rooms.ToDictionary(r => r.Id, r => r.Name), await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false));
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    /// <summary>Lưu; lưu được thì chạy <paramref name="saved"/> (thông báo đẩy, quyết định 98) rồi dựng kết quả.</summary>
    private async Task<Result<T>> SaveAsync<T>(Func<Task<T>> result, CancellationToken cancellationToken, Func<Task>? saved = null)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return MeetingErrors.Changed();
        }

        if (saved is not null)
        {
            await saved().ConfigureAwait(false);
        }

        return await result().ConfigureAwait(false);
    }

    private static Error ManageForbidden() =>
        Error.Forbidden("meetings.manage_forbidden", "Chỉ Phòng HCQT (phòng họp) duyệt đặt phòng.");

    private sealed record Names(IReadOnlyDictionary<Guid, string> Rooms, IReadOnlyDictionary<Guid, string> Departments);
}
