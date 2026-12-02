using Consent.Application.Attendance;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Meetings;

/// <summary>
/// Điểm danh họp (quyết định 85b). Mở từ 15 phút trước giờ họp; đến sau giờ họp quá số phút của cuộc họp (mặc định 10) là đi trễ.
/// <list type="bullet">
/// <item>
/// Mã của cuộc họp đổi mỗi 30 giây, hiện trên màn hình phòng họp (tài khoản <see cref="Permissions.MeetingsScreen"/> được gán cho phòng)
/// hoặc máy chiếu (người tổ chức, thư ký mở). Người dự quét bằng điện thoại đã đăng ký, đã duyệt, đang dùng mạng của bệnh viện (như
/// điểm danh vào/ra, quyết định 81b).
/// </item>
/// <item>Mã cá nhân trên điện thoại của người dự (đổi mỗi 30 giây): người tổ chức, thư ký quét để điểm danh người đó.</item>
/// <item>Người tổ chức, thư ký điểm danh trên danh sách: có mặt (giờ đến), vắng, bỏ điểm danh.</item>
/// </list>
/// </summary>
public sealed partial class MeetingService
{
    /// <summary>Số ký tự hex của mã xác thực trong mã QR (80 bit), như mã điểm danh tại khoa.</summary>
    public const int QrCodeLength = AttendancePunchService.QrCodeLength;

    private const string HiddenScreenTitle = "Họp kín";

    /// <summary>Mã cá nhân của người đang đăng nhập (đổi mỗi 30 giây) để thư ký quét.</summary>
    public async Task<Result<MeetingPersonalCodeDto>> PersonalCodeAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanUse)
        {
            return MeetingErrors.Forbidden();
        }

        var person = await PersonAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var step = AttendanceQr.Step(now);
        return new MeetingPersonalCodeDto(
            me, person.Name, step, Code(MeetingQr.PersonPayload(me, step)), AttendanceQr.StepEndUtc(step), now, AttendanceQr.StepSeconds);
    }

    /// <summary>Mã điểm danh của cuộc họp để mở trên máy chiếu (người tổ chức, thư ký); chưa đến giờ điểm danh thì chưa có mã.</summary>
    public async Task<Result<MeetingCodeDto>> CheckInCodeAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await MarkerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        if (meeting.IsCancelled)
        {
            return Error.BusinessRule("meetings.checkin.cancelled", "Cuộc họp đã hủy.");
        }

        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        return CodeDto(meeting, hidden: false, names, clock.UtcNow);
    }

    /// <summary>
    /// Người dự quét mã của cuộc họp: điện thoại đã đăng ký, đã duyệt, đang dùng mạng của bệnh viện (khóa điện thoại gửi trong header);
    /// mã đúng và còn hạn; đang trong giờ điểm danh.
    /// </summary>
    public async Task<Result<MeetingCheckInResultDto>> CheckInAsync(MeetingCheckInRequest request, string? deviceToken, CancellationToken cancellationToken)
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

        if (await AttendancePhones.OutsideHospitalAsync(
                network, "Điện thoại chưa dùng Wi-Fi của bệnh viện: bật Wi-Fi của bệnh viện rồi quét lại mã.", cancellationToken)
            .ConfigureAwait(false) is { } outside)
        {
            return outside;
        }

        var device = await AttendancePhones.ApprovedDeviceAsync(punches, me, deviceToken, cancellationToken).ConfigureAwait(false);
        if (device.IsFailure)
        {
            return device.Error!;
        }

        if (VerifyCode(request.Code, request.Step, MeetingQr.MeetingPayload(request.MeetingId, request.Step), MeetingCodeInvalid()) is { } invalid)
        {
            return invalid;
        }

        var meeting = await meetings.GetMeetingAsync(request.MeetingId, cancellationToken).ConfigureAwait(false);
        if (meeting is null)
        {
            return MeetingCodeInvalid();
        }

        var person = await PersonAsync(cancellationToken).ConfigureAwait(false);
        MeetingCheckIn result;
        try
        {
            result = meeting.CheckIn(person, MeetingCheckInMethod.RoomCode, null, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("meetings.checkin.rule", exception.Message);
        }

        if (await SaveCheckInAsync(cancellationToken).ConfigureAwait(false) is { } busy)
        {
            return busy;
        }

        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        return new MeetingCheckInResultDto(
            Summary(meeting, me, true, names),
            result.Invitee.CheckedInAtUtc!.Value,
            meeting.LateMinutes(result.Invitee),
            result.Duplicate,
            result.Added);
    }

    /// <summary>
    /// Người tổ chức, thư ký quét mã cá nhân trên điện thoại của người dự: mã đúng và còn hạn, tài khoản đang sử dụng, trong giờ điểm danh.
    /// Người chưa có tên trong họp mời được thêm vào danh sách (có mặt).
    /// </summary>
    public async Task<Result<MeetingScanResultDto>> ScanPersonalAsync(Guid id, MeetingPersonalScanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await MarkerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var invalidPersonal = Error.BusinessRule("meetings.checkin.personal_invalid", "Mã vừa quét không phải mã cá nhân điểm danh họp: quét lại mã trên điện thoại của người dự.");
        if (VerifyCode(request.Code, request.Step, MeetingQr.PersonPayload(request.UserId, request.Step), invalidPersonal) is { } invalid)
        {
            return invalid;
        }

        var user = await users.GetByIdAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            return Error.BusinessRule("meetings.checkin.user_inactive", "Tài khoản của người dự không còn sử dụng: điểm danh trên danh sách.");
        }

        var meeting = found.Value;
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        MeetingCheckIn result;
        try
        {
            result = meeting.CheckIn(new MeetingPerson(user.Id, user.FullName, user.DepartmentId), MeetingCheckInMethod.PersonalCode, by, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("meetings.checkin.rule", exception.Message);
        }

        if (await SaveCheckInAsync(cancellationToken).ConfigureAwait(false) is { } busy)
        {
            return busy;
        }

        return new MeetingScanResultDto(
            await ToDetailAsync(meeting, cancellationToken).ConfigureAwait(false),
            result.Invitee.FullName,
            result.Invitee.CheckedInAtUtc!.Value,
            meeting.LateMinutes(result.Invitee),
            result.Duplicate,
            result.Added);
    }

    /// <summary>Người tổ chức, thư ký điểm danh một người trên danh sách: có mặt (giờ đến), vắng (ghi chú), chưa điểm danh.</summary>
    public async Task<Result<MeetingDto>> MarkAttendanceAsync(
        Guid id, Guid inviteeId, MeetingAttendanceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await MarkerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.MarkAttendance(inviteeId, request.Attendance, request.ArrivedAt?.ToUniversalTime(), request.Note, by, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Màn hình phòng họp: phòng được gán cho tài khoản, các cuộc họp đã duyệt trong ngày, cuộc họp đang mở điểm danh kèm mã (đang họp
    /// trước, rồi cuộc họp sắp bắt đầu). Họp kín chỉ hiện "Họp kín" và khoa/phòng tổ chức.
    /// </summary>
    public async Task<Result<MeetingScreenDto>> ScreenAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!currentUser.HasPermission(Permissions.MeetingsScreen))
        {
            return Error.Forbidden("meetings.screen_forbidden", "Chỉ tài khoản màn hình phòng họp mở được trang này.");
        }

        var room = await meetings.GetRoomByScreenAsync(me, cancellationToken).ConfigureAwait(false);
        if (room is null)
        {
            return Error.BusinessRule(
                "meetings.screen.no_room",
                "Tài khoản màn hình chưa gán cho phòng họp nào: Phòng HCQT mở Phòng họp và nhóm mời, bấm Sửa ở phòng họp, chọn Tài khoản màn hình.");
        }

        var now = clock.UtcNow;
        var today = MeetingErrors.LocalDate(now);
        var dayEnd = StartOf(today.AddDays(1));

        // Lấy thêm 15 phút sau nửa đêm: cuộc họp đầu ngày mai đã mở điểm danh từ tối nay.
        var bookings = (await meetings.ListRoomScheduleAsync(StartOf(today), dayEnd + Meeting.CheckInOpensBefore, cancellationToken).ConfigureAwait(false))
            .Where(b => b.RoomId == room.Id && b.RoomStatus == MeetingRoomStatus.Approved && !b.IsCancelled)
            .OrderBy(b => b.StartsAtUtc)
            .ToList();
        var current = bookings.FirstOrDefault(b => b.StartsAtUtc <= now && now < b.EndsAtUtc)
            ?? bookings.FirstOrDefault(b => b.IsCheckInOpen(now));
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        MeetingCodeDto? code = null;
        if (current is not null && await meetings.GetMeetingAsync(current.Id, cancellationToken).ConfigureAwait(false) is { } meeting)
        {
            code = CodeDto(meeting, hidden: meeting.IsConfidential, names, now);
        }

        return new MeetingScreenDto(
            room.Id,
            room.Name,
            room.Location,
            now,
            code,
            [.. bookings.Where(b => b.StartsAtUtc < dayEnd).Select(b => new MeetingScreenItemDto(
                b.Id,
                b.IsConfidential ? HiddenScreenTitle : b.Title,
                b.IsConfidential,
                b.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) : null,
                b.StartsAtUtc,
                b.EndsAtUtc))]);
    }

    /// <summary>Cuộc họp (theo dõi thay đổi) người đang đăng nhập điểm danh được: người tổ chức, thư ký.</summary>
    private async Task<Result<Meeting>> MarkerMeetingAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found;
        }

        return IsMarker(found.Value, currentUser.UserId!.Value)
            ? found
            : Error.Forbidden("meetings.not_marker", "Người tổ chức hoặc thư ký cuộc họp mới điểm danh, mở mã điểm danh được.");
    }

    private MeetingCodeDto CodeDto(Meeting meeting, bool hidden, Names names, DateTimeOffset now)
    {
        var open = meeting.IsCheckInOpen(now);
        var step = AttendanceQr.Step(now);
        return new MeetingCodeDto(
            meeting.Id,
            hidden ? HiddenScreenTitle : meeting.Title,
            hidden,
            meeting.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) : null,
            meeting.StartsAtUtc,
            meeting.EndsAtUtc,
            meeting.RoomId is { } room ? names.Rooms.GetValueOrDefault(room) : null,
            meeting.Location,
            meeting.LateAfterMinutes,
            meeting.CheckInOpensAtUtc,
            open,
            open ? step : null,
            open ? Code(MeetingQr.MeetingPayload(meeting.Id, step)) : null,
            open ? AttendanceQr.StepEndUtc(step) : null,
            now,
            AttendanceQr.StepSeconds,
            meeting.PresentCount,
            meeting.AttendingCount);
    }

    private string Code(string payload) => blindIndexer.Compute(payload)[..QrCodeLength];

    /// <summary>Kiểm tra mã xác thực của mã QR: đúng dạng, còn hạn (2 phút), đúng mã máy chủ tính; <c>null</c> khi đúng.</summary>
    private Error? VerifyCode(string? code, long step, string payload, Error invalid)
    {
        var given = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (given.Length != QrCodeLength)
        {
            return invalid;
        }

        if (!AttendanceQr.IsFresh(step, clock.UtcNow))
        {
            return Error.BusinessRule("meetings.checkin.qr_expired", "Mã QR đã hết hạn: quét lại mã đang hiện.");
        }

        return AttendancePhones.SameCode(given, Code(payload)) ? null : invalid;
    }

    private static Error MeetingCodeInvalid() =>
        Error.BusinessRule("meetings.checkin.qr_invalid", "Mã QR không đúng: quét mã điểm danh đang hiện tại phòng họp.");

    /// <summary>Lưu điểm danh; người mới có tên (họp mở, thư ký thêm) đổi dòng cuộc họp nên có thể trùng lúc với người khác.</summary>
    private async Task<Error?> SaveCheckInAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Common.ConflictException)
        {
            return Error.Conflict("meetings.checkin_busy", "Có người vừa điểm danh cùng lúc: quét lại mã.");
        }
    }
}
