using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Meetings;

/// <summary>Người thao tác trên cuộc họp: tài khoản và họ tên lúc thao tác.</summary>
public sealed record MeetingActor(Guid UserId, string Name);

/// <summary>Một người trong cuộc họp: tài khoản, họ tên, khoa/phòng chính lúc có tên.</summary>
public sealed record MeetingPerson(Guid UserId, string Name, Guid? DepartmentId);

/// <summary>Người được mời thêm và cách mời (từng người, cả khoa/phòng, nhóm, vai trò) để hiện trong danh sách.</summary>
public sealed record MeetingInviteDraft(MeetingPerson Person, MeetingInviteSource Source, string? SourceName);

/// <summary>Nội dung cuộc họp nhập trên biểu mẫu (giờ theo UTC). <paramref name="LateAfterMinutes"/>: đến sau giờ họp quá số phút này là đi trễ.</summary>
public sealed record MeetingDetails(
    string? Title,
    string? Content,
    MeetingKind Kind,
    bool IsConfidential,
    int? Capacity,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    Guid? RoomId,
    string? Location,
    int LateAfterMinutes = Meeting.DefaultLateAfterMinutes);

/// <summary>Kết quả điểm danh bằng mã: dòng của người dự, đã có mặt từ trước, mới có tên trong danh sách (tự đăng ký họp mở, thư ký thêm).</summary>
public sealed record MeetingCheckIn(MeetingInvitee Invitee, bool Duplicate, bool Added);

/// <summary>
/// Cuộc họp (quyết định 85): người tổ chức lập, có chủ trì và thư ký; họp ở phòng họp của bệnh viện (Phòng HCQT duyệt đặt phòng) hoặc ở
/// địa điểm khác. Họp mời: người được mời trả lời tham dự, vắng (ghi lý do) hoặc đề nghị cử người thay (chủ trì hoặc thư ký duyệt). Họp
/// mở: nhân viên tự đăng ký, có thể giới hạn số chỗ. Họp kín: người ngoài cuộc họp chỉ thấy phòng đã đặt. Họp định kỳ là các cuộc họp
/// riêng cùng <see cref="SeriesId"/>, sửa hoặc hủy được từng buổi.
/// <list type="bullet">
/// <item>Đổi giờ hoặc đổi phòng thì đặt phòng phải được duyệt lại; người được mời thấy cuộc họp có thay đổi (<see cref="ChangedAtUtc"/>).</item>
/// <item>Cuộc họp đã hủy hoặc đã qua giờ kết thúc thì không sửa, không mời thêm, không trả lời được.</item>
/// <item>Chủ trì, thư ký luôn có tên trong danh sách (tham dự); không báo vắng, không cử người thay: đổi ở phần sửa cuộc họp.</item>
/// <item>
/// Điểm danh (quyết định 85b) mở từ 15 phút trước giờ họp: người dự quét mã của cuộc họp, thư ký quét mã cá nhân (đến giờ kết thúc)
/// hoặc ghi trên danh sách (cả sau giờ kết thúc). Đến sau giờ họp quá <see cref="LateAfterMinutes"/> phút là đi trễ. Điểm danh chỉ
/// đổi dòng của người dự, không đổi dòng cuộc họp (nhiều người quét cùng lúc không phải quét lại).
/// </item>
/// <item>
/// Bắt đầu, kết thúc (quyết định 95): điểm danh vẫn mở từ 15 phút trước giờ họp; cuộc họp "Chờ bắt đầu" đến khi thư ký (hoặc người
/// tổ chức) bấm Bắt đầu; đi trễ tính từ lúc bấm Bắt đầu (<see cref="StartedAtUtc"/>), không bấm thì không ai đi trễ. Bấm Kết thúc thì
/// giờ kết thúc là lúc bấm (đóng điểm danh bằng mã); không bấm thì kết thúc theo giờ đã hẹn.
/// </item>
/// <item>
/// Đổi giờ họp (quyết định 95): người tổ chức, thư ký đổi giờ mọi lúc trước khi cuộc họp kết thúc (kể cả đang họp: kéo dài, rút ngắn,
/// dời giờ), phải ghi lý do; người được mời thấy cuộc họp có thay đổi.
/// </item>
/// <item>
/// Chốt điểm danh (quyết định 85c): sau giờ kết thúc, người tổ chức hoặc thư ký chốt: người chưa điểm danh thành vắng, không sửa được
/// nữa; thư ký, người tổ chức hoặc chủ trì mở lại phải ghi lý do.
/// </item>
/// </list>
/// </summary>
public sealed class Meeting : Entity, IAuditableEntity
{
    public const int TitleMaxLength = 200;
    public const int ContentMaxLength = 4000;
    public const int LocationMaxLength = 200;
    public const int NameMaxLength = 200;
    public const int NoteMaxLength = 500;
    public const int SeriesRuleMaxLength = 100;
    public const int MaxCapacity = 5000;
    public const int MaxInvitees = 1000;

    /// <summary>Đến sau giờ họp quá số phút này là đi trễ, mặc định 10 phút (quyết định 85b).</summary>
    public const int DefaultLateAfterMinutes = 10;

    public const int MaxLateAfterMinutes = 60;

    /// <summary>Một cuộc họp dài tối đa 12 giờ (họp nhiều ngày thì tạo mỗi ngày một cuộc họp).</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(12);

    /// <summary>Điểm danh tự mở 15 phút trước giờ họp (quyết định 85b).</summary>
    public static readonly TimeSpan CheckInOpensBefore = TimeSpan.FromMinutes(15);

    /// <summary>Ghi chú của người thành vắng khi chốt điểm danh mà chưa điểm danh, chưa báo vắng (quyết định 85c).</summary>
    public const string NotCheckedNote = "Không điểm danh";

    private const string AttendanceLockedMessage = "Điểm danh đã chốt: thư ký, người tổ chức hoặc chủ trì mở lại điểm danh để sửa.";

    private readonly List<MeetingInvitee> _invitees = [];

    private Meeting(Guid id)
        : base(id)
    {
    }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Nội dung, chương trình họp.</summary>
    public string? Content { get; private set; }

    public MeetingKind Kind { get; private set; }

    /// <summary>Họp kín: người không có tên trong cuộc họp chỉ thấy phòng đã đặt, không thấy tên, nội dung.</summary>
    public bool IsConfidential { get; private set; }

    /// <summary>Số chỗ của họp mở (giới hạn đăng ký); <c>null</c> là không giới hạn.</summary>
    public int? Capacity { get; private set; }

    public DateTimeOffset StartsAtUtc { get; private set; }

    public DateTimeOffset EndsAtUtc { get; private set; }

    /// <summary>Phòng họp của bệnh viện; <c>null</c> khi họp ở nơi khác (<see cref="Location"/>).</summary>
    public Guid? RoomId { get; private set; }

    /// <summary>Địa điểm khác hoặc ghi chú địa điểm (hội trường ngoài bệnh viện, đường dẫn họp trực tuyến).</summary>
    public string? Location { get; private set; }

    /// <summary>Đến sau giờ họp quá số phút này là đi trễ (0–60, mặc định 10).</summary>
    public int LateAfterMinutes { get; private set; } = DefaultLateAfterMinutes;

    public MeetingRoomStatus RoomStatus { get; private set; }

    public Guid? RoomDecidedByUserId { get; private set; }

    public string? RoomDecidedByName { get; private set; }

    public string? RoomDecisionNote { get; private set; }

    public DateTimeOffset? RoomDecidedAtUtc { get; private set; }

    /// <summary>Người tổ chức (tạo cuộc họp, đặt phòng): sửa, hủy, mời thêm được.</summary>
    public Guid OrganizerUserId { get; private set; }

    public string OrganizerName { get; private set; } = string.Empty;

    /// <summary>Khoa/phòng tổ chức (lưu theo lúc tạo, không khóa ngoại tới danh mục khoa).</summary>
    public Guid? DepartmentId { get; private set; }

    public Guid ChairUserId { get; private set; }

    public string ChairName { get; private set; } = string.Empty;

    public Guid SecretaryUserId { get; private set; }

    public string SecretaryName { get; private set; } = string.Empty;

    public MeetingStatus Status { get; private set; }

    public string? CancelReason { get; private set; }

    public string? CancelledByName { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    /// <summary>Các buổi của cùng một cuộc họp định kỳ có cùng mã chuỗi.</summary>
    public Guid? SeriesId { get; private set; }

    /// <summary>Cách lặp của chuỗi để hiện (ví dụ "Hằng tuần, thứ Hai, đến 29/06/2027").</summary>
    public string? SeriesRule { get; private set; }

    /// <summary>Lần cuối đổi giờ, đổi phòng, địa điểm, phòng không được duyệt hoặc hủy họp: người đã xem trước lúc này thấy "có thay đổi".</summary>
    public DateTimeOffset? ChangedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Lúc chốt điểm danh (quyết định 85c); <c>null</c> khi chưa chốt hoặc đã mở lại.</summary>
    public DateTimeOffset? AttendanceLockedAtUtc { get; private set; }

    public string? AttendanceLockedByName { get; private set; }

    /// <summary>Lý do lần mở lại điểm danh gần nhất.</summary>
    public string? AttendanceReopenNote { get; private set; }

    public string? AttendanceReopenedByName { get; private set; }

    public DateTimeOffset? AttendanceReopenedAtUtc { get; private set; }

    /// <summary>Lúc thư ký (hoặc người tổ chức) bấm Bắt đầu (quyết định 95); <c>null</c> khi chưa bấm: chưa ai đi trễ.</summary>
    public DateTimeOffset? StartedAtUtc { get; private set; }

    public string? StartedByName { get; private set; }

    /// <summary>Lúc bấm Kết thúc họp (quyết định 95); giờ kết thúc <see cref="EndsAtUtc"/> thành lúc này.</summary>
    public DateTimeOffset? EndedAtUtc { get; private set; }

    public string? EndedByName { get; private set; }

    /// <summary>Lý do lần đổi giờ họp gần nhất (quyết định 95).</summary>
    public string? RescheduleNote { get; private set; }

    public string? RescheduledByName { get; private set; }

    public DateTimeOffset? RescheduledAtUtc { get; private set; }

    public IReadOnlyList<MeetingInvitee> Invitees => _invitees;

    public bool IsStarted => StartedAtUtc is not null;

    public bool IsAttendanceLocked => AttendanceLockedAtUtc is not null;

    public bool IsCancelled => Status == MeetingStatus.Cancelled;

    /// <summary>Số người dự: có tên trong danh sách, không báo vắng, không cử người thay.</summary>
    public int AttendingCount => _invitees.Count(i => i.Response is MeetingResponse.Pending or MeetingResponse.Accepted);

    /// <summary>Phòng đang giữ chỗ: chờ duyệt hoặc đã duyệt, cuộc họp chưa hủy.</summary>
    public bool HoldsRoom => RoomId is not null && !IsCancelled && RoomStatus is MeetingRoomStatus.Pending or MeetingRoomStatus.Approved;

    public bool HasEnded(DateTimeOffset nowUtc) => nowUtc >= EndsAtUtc;

    /// <summary>Lúc mở điểm danh: 15 phút trước giờ họp.</summary>
    public DateTimeOffset CheckInOpensAtUtc => StartsAtUtc - CheckInOpensBefore;

    /// <summary>Đang trong giờ điểm danh bằng mã: cuộc họp chưa hủy, từ lúc mở điểm danh đến giờ kết thúc.</summary>
    public bool IsCheckInOpen(DateTimeOffset nowUtc) => !IsCancelled && nowUtc >= CheckInOpensAtUtc && nowUtc < EndsAtUtc;

    /// <summary>Số người đã điểm danh có mặt.</summary>
    public int PresentCount => _invitees.Count(i => i.Attendance == MeetingAttendance.Present);

    /// <summary>
    /// Số phút đi trễ của người có mặt, tính từ lúc bấm Bắt đầu theo phút đồng hồ (giờ đến hiện theo giờ:phút; quyết định 95); 0 khi
    /// đến không quá <see cref="LateAfterMinutes"/> phút sau lúc bắt đầu, chưa có mặt hoặc cuộc họp chưa bấm Bắt đầu.
    /// </summary>
    public int LateMinutes(MeetingInvitee invitee)
    {
        ArgumentNullException.ThrowIfNull(invitee);
        if (invitee.Attendance != MeetingAttendance.Present || invitee.CheckedInAtUtc is not { } arrived || StartedAtUtc is not { } started)
        {
            return 0;
        }

        var minutes = (int)Math.Floor((arrived - started).TotalMinutes);
        return minutes > LateAfterMinutes ? minutes : 0;
    }

    public bool IsLead(Guid userId) => userId == ChairUserId || userId == SecretaryUserId;

    public MeetingInvitee? InviteeOf(Guid userId) => _invitees.FirstOrDefault(i => i.UserId == userId);

    public static Meeting Create(
        MeetingDetails details,
        MeetingActor organizer,
        Guid? departmentId,
        MeetingPerson chair,
        MeetingPerson secretary,
        Guid? seriesId,
        string? seriesRule,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(organizer);
        var meeting = new Meeting(Guid.CreateVersion7())
        {
            OrganizerUserId = organizer.UserId,
            OrganizerName = PersonnelText.Clip(organizer.Name, NameMaxLength),
            DepartmentId = departmentId,
            Status = MeetingStatus.Scheduled,
            SeriesId = seriesId,
            SeriesRule = seriesRule is null ? null : PersonnelText.Clip(seriesRule, SeriesRuleMaxLength),
            CreatedAtUtc = nowUtc,
        };
        meeting.Apply(details, nowUtc, timeChanged: true);
        meeting.RoomStatus = meeting.RoomId is null ? MeetingRoomStatus.None : MeetingRoomStatus.Pending;
        meeting.SetLeads(chair, secretary, nowUtc);
        meeting.UpdatedAtUtc = nowUtc;
        return meeting;
    }

    /// <summary>
    /// Sửa cuộc họp (người tổ chức, thư ký). Đổi giờ hoặc phòng thì đặt phòng chờ Phòng HCQT duyệt lại; đổi giờ, phòng, địa điểm thì người
    /// được mời thấy có thay đổi.
    /// </summary>
    public void Update(MeetingDetails details, MeetingPerson chair, MeetingPerson secretary, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        EnsureOpen(nowUtc, "sửa");
        var timeChanged = details.StartsAtUtc != StartsAtUtc || details.EndsAtUtc != EndsAtUtc;
        var roomChanged = details.RoomId != RoomId;
        var oldLocation = Location;
        Apply(details, nowUtc, timeChanged);
        if (Kind == MeetingKind.Open && Capacity is { } capacity && AttendingCount > capacity)
        {
            throw new DomainException($"Số chỗ ít hơn số người đã có tên ({AttendingCount} người).");
        }

        if (timeChanged || roomChanged)
        {
            RoomStatus = RoomId is null ? MeetingRoomStatus.None : MeetingRoomStatus.Pending;
            ClearRoomDecision();
        }

        if (timeChanged || roomChanged || !string.Equals(oldLocation, Location, StringComparison.Ordinal))
        {
            ChangedAtUtc = nowUtc;
        }

        SetLeads(chair, secretary, nowUtc);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Bắt đầu cuộc họp (thư ký, người tổ chức; quyết định 95): từ lúc mở điểm danh (15 phút trước giờ họp) đến trước giờ kết thúc; đi trễ
    /// tính từ lúc này.
    /// </summary>
    public void Start(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "bắt đầu");
        if (IsStarted)
        {
            throw new DomainException("Cuộc họp đã bắt đầu.");
        }

        if (nowUtc < CheckInOpensAtUtc)
        {
            throw new DomainException("Chưa đến giờ: bắt đầu được từ 15 phút trước giờ họp.");
        }

        StartedAtUtc = nowUtc;
        StartedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Kết thúc cuộc họp (thư ký, người tổ chức; quyết định 95) sau khi đã bắt đầu: giờ kết thúc thành lúc này, điểm danh bằng mã đóng, trả
    /// phòng sớm. Bắt đầu sớm và kết thúc trước giờ hẹn thì giờ bắt đầu thành lúc bấm Bắt đầu (giờ kết thúc luôn sau giờ bắt đầu).
    /// </summary>
    public void End(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "kết thúc");
        if (StartedAtUtc is not { } started)
        {
            throw new DomainException("Cuộc họp chưa bắt đầu: bấm Bắt đầu trước, hoặc hủy cuộc họp nếu không họp.");
        }

        if (nowUtc <= StartsAtUtc)
        {
            StartsAtUtc = started;
        }

        EndsAtUtc = nowUtc > StartsAtUtc ? nowUtc : StartsAtUtc.AddMinutes(1);
        EndedAtUtc = nowUtc;
        EndedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Đổi giờ họp (người tổ chức, thư ký; quyết định 95) mọi lúc trước khi cuộc họp kết thúc, kể cả đang họp; phải ghi lý do. Đã bấm Bắt
    /// đầu thì chỉ đổi giờ kết thúc (kéo dài, rút ngắn); chưa bắt đầu thì dời được giờ bắt đầu nhưng không về trước lúc đổi. Giờ kết thúc
    /// phải sau lúc đổi (kết thúc ngay thì bấm Kết thúc). Người được mời thấy cuộc họp có thay đổi; đặt phòng giữ nguyên trạng thái (nơi gọi
    /// kiểm tra phòng còn trống ở giờ mới).
    /// </summary>
    public void Reschedule(DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc, string? reason, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "đổi giờ");
        var note = PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do đổi giờ");
        if (startsAtUtc == StartsAtUtc && endsAtUtc == EndsAtUtc)
        {
            throw new DomainException("Giờ họp chưa đổi.");
        }

        if (startsAtUtc != StartsAtUtc)
        {
            if (IsStarted)
            {
                throw new DomainException("Cuộc họp đã bắt đầu: chỉ đổi được giờ kết thúc.");
            }

            if (startsAtUtc < nowUtc)
            {
                throw new DomainException("Giờ bắt đầu đã qua.");
            }
        }

        if (endsAtUtc <= startsAtUtc)
        {
            throw new DomainException("Giờ kết thúc phải sau giờ bắt đầu.");
        }

        if (endsAtUtc <= nowUtc)
        {
            throw new DomainException("Giờ kết thúc đã qua: muốn kết thúc ngay thì bấm Kết thúc họp.");
        }

        if (endsAtUtc - startsAtUtc > MaxDuration)
        {
            throw new DomainException("Thời gian họp tối đa 12 giờ: họp nhiều ngày thì tạo mỗi ngày một cuộc họp.");
        }

        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
        RescheduleNote = note;
        RescheduledByName = PersonnelText.Clip(by.Name, NameMaxLength);
        RescheduledAtUtc = nowUtc;
        ChangedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Hủy cuộc họp (người tổ chức, thư ký): phải ghi lý do; phòng đã đặt được trả lại.</summary>
    public void Cancel(string? reason, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "hủy");
        CancelReason = PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy họp");
        Status = MeetingStatus.Cancelled;
        CancelledByName = PersonnelText.Clip(by.Name, NameMaxLength);
        CancelledAtUtc = nowUtc;
        ChangedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phòng HCQT duyệt hoặc không duyệt đặt phòng đang chờ (không duyệt phải ghi lý do).</summary>
    public void DecideRoom(bool approve, string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "duyệt phòng cho");
        if (RoomStatus != MeetingRoomStatus.Pending)
        {
            throw new DomainException("Đặt phòng không còn chờ duyệt.");
        }

        var text = approve
            ? PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú")
            : PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do không duyệt");
        RoomStatus = approve ? MeetingRoomStatus.Approved : MeetingRoomStatus.Rejected;
        SetRoomDecision(by, text, nowUtc);
        if (!approve)
        {
            ChangedAtUtc = nowUtc;
        }
    }

    /// <summary>Phòng HCQT thu hồi phòng đã duyệt (phòng sửa chữa, có việc gấp hơn): phải ghi lý do; người tổ chức chọn phòng khác.</summary>
    public void RevokeRoom(string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "thu hồi phòng của");
        if (RoomStatus != MeetingRoomStatus.Approved)
        {
            throw new DomainException("Chỉ thu hồi được phòng đã duyệt.");
        }

        RoomStatus = MeetingRoomStatus.Rejected;
        SetRoomDecision(by, PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do thu hồi phòng"), nowUtc);
        ChangedAtUtc = nowUtc;
    }

    /// <summary>Mời thêm (người tổ chức, thư ký): bỏ qua người đã có tên. Trả về số người mới có tên.</summary>
    public int Invite(IEnumerable<MeetingInviteDraft> drafts, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        EnsureOpen(nowUtc, "mời thêm người vào");
        var added = 0;
        foreach (var draft in drafts)
        {
            if (draft.Person.UserId == Guid.Empty || InviteeOf(draft.Person.UserId) is not null)
            {
                continue;
            }

            if (_invitees.Count >= MaxInvitees)
            {
                throw new DomainException($"Một cuộc họp mời tối đa {MaxInvitees} người.");
            }

            _invitees.Add(MeetingInvitee.Create(Id, draft.Person, draft.Source, draft.SourceName, MeetingResponse.Pending, nowUtc));
            added++;
        }

        UpdatedAtUtc = nowUtc;
        return added;
    }

    /// <summary>Bỏ một người khỏi danh sách (người tổ chức, thư ký). Bỏ người dự thay thì người được mời ban đầu phải trả lời lại.</summary>
    public void RemoveInvitee(Guid inviteeId, DateTimeOffset nowUtc)
    {
        EnsureOpen(nowUtc, "sửa danh sách của");
        var invitee = _invitees.FirstOrDefault(i => i.Id == inviteeId) ?? throw new DomainException("Không tìm thấy người trong danh sách.");
        if (IsLead(invitee.UserId))
        {
            throw new DomainException("Không bỏ được chủ trì, thư ký: đổi chủ trì, thư ký ở phần sửa cuộc họp.");
        }

        if (invitee.SubstituteForInviteeId is { } originalId && _invitees.FirstOrDefault(i => i.Id == originalId) is { } original)
        {
            original.ResetSubstitute();
        }

        _invitees.Remove(invitee);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Người được mời trả lời: tham dự, hoặc vắng (phải ghi lý do). Trả lời lại thì bỏ đề nghị cử người thay đang chờ.</summary>
    public void Respond(Guid userId, MeetingResponse response, string? note, DateTimeOffset nowUtc)
    {
        EnsureOpen(nowUtc, "trả lời");
        var invitee = Invited(userId);
        if (response is not (MeetingResponse.Accepted or MeetingResponse.Declined))
        {
            throw new DomainException("Chọn Tham dự hoặc Vắng.");
        }

        if (response == MeetingResponse.Declined && IsLead(userId))
        {
            throw new DomainException("Chủ trì, thư ký không báo vắng được: đổi chủ trì, thư ký ở phần sửa cuộc họp.");
        }

        if (response == MeetingResponse.Declined && invitee.Attendance == MeetingAttendance.Present)
        {
            throw new DomainException("Bạn đã điểm danh có mặt, không báo vắng được.");
        }

        var text = response == MeetingResponse.Declined
            ? PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do vắng")
            : PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú");
        invitee.Answer(response, text, nowUtc);
    }

    /// <summary>Người được mời đề nghị cử người khác dự thay: chờ chủ trì hoặc thư ký duyệt.</summary>
    public void RequestSubstitute(Guid userId, MeetingPerson substitute, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(substitute);
        EnsureOpen(nowUtc, "đổi người dự");
        var invitee = Invited(userId);
        if (IsLead(userId))
        {
            throw new DomainException("Chủ trì, thư ký không cử người thay được: đổi chủ trì, thư ký ở phần sửa cuộc họp.");
        }

        if (invitee.Attendance == MeetingAttendance.Present)
        {
            throw new DomainException("Bạn đã điểm danh có mặt, không cử người thay được.");
        }

        if (substitute.UserId == Guid.Empty || substitute.UserId == userId)
        {
            throw new DomainException("Chọn người dự thay khác bạn.");
        }

        if (InviteeOf(substitute.UserId) is not null)
        {
            throw new DomainException($"Người dự thay {substitute.Name} đã có tên trong danh sách mời.");
        }

        invitee.AskSubstitute(substitute, PersonnelText.Multiline(note, NoteMaxLength, "Lý do cử người thay"), nowUtc);
    }

    /// <summary>
    /// Chủ trì hoặc thư ký duyệt đề nghị cử người thay. Đồng ý: người dự thay có tên (tham dự, ghi "dự thay cho …"), người được mời ban
    /// đầu là đã cử người thay. Không đồng ý: phải ghi lý do; người được mời trả lời lại.
    /// </summary>
    public void DecideSubstitute(Guid inviteeId, bool approve, string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen(nowUtc, "duyệt đổi người cho");
        var invitee = _invitees.FirstOrDefault(i => i.Id == inviteeId) ?? throw new DomainException("Không tìm thấy người trong danh sách.");
        if (invitee.SubstituteStatus != MeetingSubstituteStatus.Pending || invitee.SubstituteUserId is not { } substituteId)
        {
            throw new DomainException("Không có đề nghị cử người thay đang chờ duyệt.");
        }

        if (!approve)
        {
            invitee.DecideSubstitute(false, PersonnelText.RequiredMultiline(note, NoteMaxLength, "Lý do không đồng ý"), by, nowUtc);
            return;
        }

        if (InviteeOf(substituteId) is not null)
        {
            throw new DomainException($"Người dự thay {invitee.SubstituteName} đã có tên trong danh sách mời.");
        }

        var substitute = new MeetingPerson(substituteId, invitee.SubstituteName ?? string.Empty, invitee.SubstituteDepartmentId);
        invitee.DecideSubstitute(true, PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú"), by, nowUtc);
        _invitees.Add(MeetingInvitee.CreateSubstitute(Id, substitute, invitee, nowUtc));
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Nhân viên tự đăng ký họp mở (còn chỗ). Đã báo vắng thì đăng ký lại là tham dự.</summary>
    public void Register(MeetingPerson person, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(person);
        EnsureOpen(nowUtc, "đăng ký");
        if (Kind != MeetingKind.Open)
        {
            throw new DomainException("Chỉ đăng ký được họp mở; họp mời chỉ người được mời dự.");
        }

        var existing = InviteeOf(person.UserId);
        if (existing is not null && existing.Response != MeetingResponse.Declined)
        {
            throw new DomainException("Bạn đã có tên trong danh sách cuộc họp này.");
        }

        if (Capacity is { } capacity && AttendingCount >= capacity)
        {
            throw new DomainException($"Họp đã đủ {capacity} chỗ.");
        }

        if (existing is not null)
        {
            existing.Answer(MeetingResponse.Accepted, null, nowUtc);
        }
        else
        {
            if (_invitees.Count >= MaxInvitees)
            {
                throw new DomainException($"Một cuộc họp có tối đa {MaxInvitees} người.");
            }

            _invitees.Add(MeetingInvitee.Create(Id, person, MeetingInviteSource.SelfRegistered, null, MeetingResponse.Accepted, nowUtc));
        }

        // Đổi dòng cuộc họp để hai người đăng ký chỗ cuối cùng một lúc thì một người phải đăng ký lại (rowversion).
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Bỏ đăng ký họp mở (người tự đăng ký).</summary>
    public void Unregister(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureOpen(nowUtc, "bỏ đăng ký");
        var invitee = InviteeOf(userId);
        if (invitee is null || invitee.Source != MeetingInviteSource.SelfRegistered)
        {
            throw new DomainException("Bạn không tự đăng ký cuộc họp này: báo vắng ở phần trả lời lời mời.");
        }

        _invitees.Remove(invitee);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Người có tên đã xem cuộc họp (bỏ dấu "có thay đổi").</summary>
    public void MarkSeen(Guid userId, DateTimeOffset nowUtc) => InviteeOf(userId)?.See(nowUtc);

    /// <summary>
    /// Điểm danh có mặt bằng mã, trong giờ điểm danh: người dự quét mã của cuộc họp (<see cref="MeetingCheckInMethod.RoomCode"/>) hoặc
    /// thư ký quét mã cá nhân của người dự (<see cref="MeetingCheckInMethod.PersonalCode"/>, <paramref name="by"/> là thư ký). Người chưa có
    /// tên: họp mở thì tự đăng ký (còn chỗ); họp mời thì thư ký quét mã cá nhân được thêm vào danh sách, người tự quét phải báo thư ký.
    /// Đã có mặt thì giữ giờ đến cũ. Có mặt là tham dự: bỏ đề nghị cử người thay đang chờ, đã báo vắng thì thành tham dự.
    /// </summary>
    public MeetingCheckIn CheckIn(MeetingPerson person, MeetingCheckInMethod method, MeetingActor? by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (method is not (MeetingCheckInMethod.RoomCode or MeetingCheckInMethod.PersonalCode))
        {
            throw new DomainException("Cách điểm danh không hợp lệ.");
        }

        if (IsCancelled)
        {
            throw new DomainException("Cuộc họp đã hủy, không điểm danh được.");
        }

        if (nowUtc < CheckInOpensAtUtc)
        {
            throw new DomainException("Chưa đến giờ điểm danh: điểm danh mở từ 15 phút trước giờ họp.");
        }

        if (HasEnded(nowUtc))
        {
            throw new DomainException("Cuộc họp đã kết thúc, không điểm danh bằng mã được: báo thư ký ghi trên danh sách.");
        }

        var self = method == MeetingCheckInMethod.RoomCode;
        var invitee = InviteeOf(person.UserId);
        var added = false;
        if (invitee is null)
        {
            if (Kind == MeetingKind.Invited && self)
            {
                throw new DomainException("Bạn không có tên trong cuộc họp này: báo thư ký điểm danh.");
            }

            if (Kind == MeetingKind.Open && Capacity is { } capacity && AttendingCount >= capacity)
            {
                throw new DomainException($"Họp đã đủ {capacity} chỗ: báo thư ký.");
            }

            if (_invitees.Count >= MaxInvitees)
            {
                throw new DomainException($"Một cuộc họp có tối đa {MaxInvitees} người.");
            }

            var source = Kind == MeetingKind.Open ? MeetingInviteSource.SelfRegistered : MeetingInviteSource.WalkIn;
            invitee = MeetingInvitee.Create(Id, person, source, null, MeetingResponse.Accepted, nowUtc);
            _invitees.Add(invitee);
            added = true;

            // Thêm người vào danh sách thì đổi dòng cuộc họp như khi đăng ký họp mở (giữ đúng số chỗ khi nhiều người cùng lúc).
            UpdatedAtUtc = nowUtc;
        }
        else if (invitee.Response == MeetingResponse.Replaced)
        {
            throw new DomainException(self
                ? "Bạn đã cử người dự thay: người dự thay điểm danh."
                : $"{invitee.FullName} đã cử người dự thay: điểm danh người dự thay.");
        }

        if (invitee.Attendance == MeetingAttendance.Present)
        {
            return new MeetingCheckIn(invitee, Duplicate: true, Added: false);
        }

        invitee.MarkPresent(nowUtc, method, by?.Name, null, nowUtc);
        return new MeetingCheckIn(invitee, Duplicate: false, added);
    }

    /// <summary>
    /// Thư ký (người tổ chức) điểm danh trên danh sách, từ lúc mở điểm danh (cả sau giờ kết thúc): có mặt với giờ đến (trong giờ điểm
    /// danh, không sau lúc ghi), vắng (ghi chú, ví dụ có phép), hoặc bỏ điểm danh.
    /// </summary>
    public void MarkAttendance(
        Guid inviteeId, MeetingAttendance attendance, DateTimeOffset? arrivedAtUtc, string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (IsCancelled)
        {
            throw new DomainException("Cuộc họp đã hủy, không điểm danh được.");
        }

        if (nowUtc < CheckInOpensAtUtc)
        {
            throw new DomainException("Chưa đến giờ điểm danh: điểm danh mở từ 15 phút trước giờ họp.");
        }

        if (IsAttendanceLocked)
        {
            throw new DomainException(AttendanceLockedMessage);
        }

        var invitee = _invitees.FirstOrDefault(i => i.Id == inviteeId) ?? throw new DomainException("Không tìm thấy người trong danh sách.");
        if (invitee.Response == MeetingResponse.Replaced)
        {
            throw new DomainException($"{invitee.FullName} đã cử người dự thay: điểm danh người dự thay.");
        }

        var text = PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú");
        switch (attendance)
        {
            case MeetingAttendance.Present:
                var arrived = arrivedAtUtc ?? throw new DomainException("Giờ đến: chọn giờ đến.");
                if (arrived < CheckInOpensAtUtc || arrived > EndsAtUtc)
                {
                    throw new DomainException("Giờ đến phải từ lúc mở điểm danh (15 phút trước giờ họp) đến giờ kết thúc.");
                }

                if (arrived > nowUtc.AddMinutes(1))
                {
                    throw new DomainException("Giờ đến chưa tới.");
                }

                invitee.MarkPresent(arrived, MeetingCheckInMethod.Secretary, by.Name, text, nowUtc);
                break;
            case MeetingAttendance.Absent:
                invitee.MarkAbsent(text, by.Name, nowUtc);
                break;
            case MeetingAttendance.NotChecked:
                invitee.ClearAttendance(by.Name, nowUtc);
                break;
            default:
                throw new DomainException("Chọn Có mặt, Vắng hoặc Chưa điểm danh.");
        }
    }

    /// <summary>
    /// Chốt điểm danh (người tổ chức, thư ký), sau giờ kết thúc: người có tên chưa điểm danh thành vắng ("Không điểm danh"; người đã báo
    /// vắng ghi kèm lý do). Trả về số người thành vắng.
    /// </summary>
    public int LockAttendance(MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (IsCancelled)
        {
            throw new DomainException("Cuộc họp đã hủy, không chốt điểm danh được.");
        }

        if (!HasEnded(nowUtc))
        {
            throw new DomainException("Cuộc họp chưa kết thúc: chốt điểm danh sau giờ kết thúc.");
        }

        if (IsAttendanceLocked)
        {
            throw new DomainException("Điểm danh đã chốt.");
        }

        var absent = 0;
        foreach (var invitee in _invitees.Where(i => i.Response != MeetingResponse.Replaced && i.Attendance == MeetingAttendance.NotChecked))
        {
            var note = invitee.Response == MeetingResponse.Declined
                ? PersonnelText.Clip(invitee.ResponseNote is { Length: > 0 } reason ? $"Đã báo vắng: {reason}" : "Đã báo vắng", NoteMaxLength)
                : NotCheckedNote;
            invitee.MarkAbsent(note, by.Name, nowUtc);
            absent++;
        }

        AttendanceLockedAtUtc = nowUtc;
        AttendanceLockedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        UpdatedAtUtc = nowUtc;
        return absent;
    }

    /// <summary>Mở lại điểm danh đã chốt (thư ký, người tổ chức, chủ trì): phải ghi lý do; người đã thành vắng khi chốt vẫn là vắng.</summary>
    public void ReopenAttendance(string? reason, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (!IsAttendanceLocked)
        {
            throw new DomainException("Điểm danh chưa chốt.");
        }

        AttendanceReopenNote = PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do mở lại điểm danh");
        AttendanceReopenedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        AttendanceReopenedAtUtc = nowUtc;
        AttendanceLockedAtUtc = null;
        AttendanceLockedByName = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Biên bản, việc giao sau họp (quyết định 85c) chỉ ghi khi cuộc họp chưa hủy và đã đến giờ họp; <paramref name="action"/> là việc
    /// đang làm (ví dụ "ghi biên bản").
    /// </summary>
    public void EnsureStarted(DateTimeOffset nowUtc, string action)
    {
        if (IsCancelled)
        {
            throw new DomainException($"Cuộc họp đã hủy, không {action} được.");
        }

        if (nowUtc < StartsAtUtc)
        {
            throw new DomainException($"Chưa đến giờ họp: {action} từ giờ bắt đầu cuộc họp.");
        }
    }

    private MeetingInvitee Invited(Guid userId)
    {
        var invitee = InviteeOf(userId) ?? throw new DomainException("Bạn không có tên trong danh sách mời của cuộc họp này.");
        return invitee.Response == MeetingResponse.Replaced ? throw new DomainException("Bạn đã cử người dự thay.") : invitee;
    }

    private void EnsureOpen(DateTimeOffset nowUtc, string action)
    {
        if (IsCancelled)
        {
            throw new DomainException($"Cuộc họp đã hủy, không {action} được.");
        }

        if (HasEnded(nowUtc))
        {
            throw new DomainException($"Cuộc họp đã kết thúc, không {action} được.");
        }
    }

    private void Apply(MeetingDetails details, DateTimeOffset nowUtc, bool timeChanged)
    {
        if (!Enum.IsDefined(details.Kind))
        {
            throw new DomainException("Chọn loại cuộc họp.");
        }

        if (details.Kind == MeetingKind.Open && details.IsConfidential)
        {
            throw new DomainException("Họp mở không đặt là họp kín được.");
        }

        if (details.Kind == MeetingKind.Open && details.Capacity is < 1 or > MaxCapacity)
        {
            throw new DomainException($"Số chỗ từ 1 đến {MaxCapacity}.");
        }

        if (details.EndsAtUtc <= details.StartsAtUtc)
        {
            throw new DomainException("Giờ kết thúc phải sau giờ bắt đầu.");
        }

        if (details.EndsAtUtc - details.StartsAtUtc > MaxDuration)
        {
            throw new DomainException("Thời gian họp tối đa 12 giờ: họp nhiều ngày thì tạo mỗi ngày một cuộc họp.");
        }

        if (timeChanged && details.StartsAtUtc < nowUtc)
        {
            throw new DomainException("Giờ bắt đầu đã qua.");
        }

        var location = PersonnelText.Optional(details.Location, LocationMaxLength, "Địa điểm");
        if (details.RoomId is null && location is null)
        {
            throw new DomainException("Chọn phòng họp hoặc nhập địa điểm.");
        }

        if (details.LateAfterMinutes is < 0 or > MaxLateAfterMinutes)
        {
            throw new DomainException($"Số phút tính đi trễ từ 0 đến {MaxLateAfterMinutes}.");
        }

        Title = PersonnelText.Required(details.Title, TitleMaxLength, "Tên cuộc họp");
        Content = PersonnelText.Multiline(details.Content, ContentMaxLength, "Nội dung");
        Kind = details.Kind;
        IsConfidential = details.IsConfidential;
        Capacity = details.Kind == MeetingKind.Open ? details.Capacity : null;
        StartsAtUtc = details.StartsAtUtc;
        EndsAtUtc = details.EndsAtUtc;
        RoomId = details.RoomId;
        Location = location;
        LateAfterMinutes = details.LateAfterMinutes;
    }

    private void SetLeads(MeetingPerson chair, MeetingPerson secretary, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(chair);
        ArgumentNullException.ThrowIfNull(secretary);
        if (chair.UserId == Guid.Empty)
        {
            throw new DomainException("Chọn người chủ trì.");
        }

        if (secretary.UserId == Guid.Empty)
        {
            throw new DomainException("Chọn thư ký.");
        }

        ChairUserId = chair.UserId;
        ChairName = PersonnelText.Clip(chair.Name, NameMaxLength);
        SecretaryUserId = secretary.UserId;
        SecretaryName = PersonnelText.Clip(secretary.Name, NameMaxLength);
        foreach (var lead in new[] { chair, secretary })
        {
            if (InviteeOf(lead.UserId) is { } existing)
            {
                existing.MakeLead(nowUtc);
            }
            else
            {
                _invitees.Add(MeetingInvitee.Create(Id, lead, MeetingInviteSource.Lead, null, MeetingResponse.Accepted, nowUtc));
            }
        }
    }

    private void SetRoomDecision(MeetingActor by, string? note, DateTimeOffset nowUtc)
    {
        RoomDecidedByUserId = by.UserId;
        RoomDecidedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        RoomDecisionNote = note;
        RoomDecidedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    private void ClearRoomDecision()
    {
        RoomDecidedByUserId = null;
        RoomDecidedByName = null;
        RoomDecisionNote = null;
        RoomDecidedAtUtc = null;
    }
}

/// <summary>Một người có tên trong cuộc họp: được mời, tự đăng ký họp mở, chủ trì, thư ký hoặc người dự thay.</summary>
public sealed class MeetingInvitee : Entity
{
    private MeetingInvitee(Guid id)
        : base(id)
    {
    }

    public Guid MeetingId { get; private set; }

    public Guid UserId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    /// <summary>Khoa/phòng chính lúc có tên.</summary>
    public Guid? DepartmentId { get; private set; }

    public MeetingInviteSource Source { get; private set; }

    /// <summary>Tên khoa/phòng, nhóm, vai trò khi mời theo cách đó; người được thay khi dự thay.</summary>
    public string? SourceName { get; private set; }

    public MeetingResponse Response { get; private set; }

    /// <summary>Lý do vắng, ghi chú khi trả lời, lý do cử người thay.</summary>
    public string? ResponseNote { get; private set; }

    public DateTimeOffset? RespondedAtUtc { get; private set; }

    public MeetingSubstituteStatus SubstituteStatus { get; private set; }

    public Guid? SubstituteUserId { get; private set; }

    public string? SubstituteName { get; private set; }

    public Guid? SubstituteDepartmentId { get; private set; }

    public string? SubstituteDecidedByName { get; private set; }

    public string? SubstituteDecisionNote { get; private set; }

    public DateTimeOffset? SubstituteDecidedAtUtc { get; private set; }

    /// <summary>Người dự thay: dòng của người được mời ban đầu.</summary>
    public Guid? SubstituteForInviteeId { get; private set; }

    public DateTimeOffset InvitedAtUtc { get; private set; }

    /// <summary>Lần cuối người này xem cuộc họp.</summary>
    public DateTimeOffset? SeenAtUtc { get; private set; }

    public MeetingAttendance Attendance { get; private set; }

    /// <summary>Giờ đến khi có mặt.</summary>
    public DateTimeOffset? CheckedInAtUtc { get; private set; }

    public MeetingCheckInMethod CheckInMethod { get; private set; }

    /// <summary>Thư ký ghi điểm danh hoặc quét mã cá nhân.</summary>
    public string? AttendanceByName { get; private set; }

    /// <summary>Ghi chú của thư ký (vắng có phép…).</summary>
    public string? AttendanceNote { get; private set; }

    public DateTimeOffset? AttendanceUpdatedAtUtc { get; private set; }

    internal static MeetingInvitee Create(
        Guid meetingId, MeetingPerson person, MeetingInviteSource source, string? sourceName, MeetingResponse response, DateTimeOffset nowUtc) =>
        new(Guid.CreateVersion7())
        {
            MeetingId = meetingId,
            UserId = person.UserId,
            FullName = PersonnelText.Clip(person.Name, Meeting.NameMaxLength),
            DepartmentId = person.DepartmentId,
            Source = source,
            SourceName = sourceName is null ? null : PersonnelText.Clip(sourceName, Meeting.NameMaxLength),
            Response = response,
            RespondedAtUtc = response == MeetingResponse.Pending ? null : nowUtc,
            SubstituteStatus = MeetingSubstituteStatus.None,
            InvitedAtUtc = nowUtc,
            SeenAtUtc = nowUtc,
            Attendance = MeetingAttendance.NotChecked,
            CheckInMethod = MeetingCheckInMethod.None,
        };

    internal static MeetingInvitee CreateSubstitute(Guid meetingId, MeetingPerson person, MeetingInvitee original, DateTimeOffset nowUtc)
    {
        var invitee = Create(meetingId, person, MeetingInviteSource.Substitute, original.FullName, MeetingResponse.Accepted, nowUtc);
        invitee.SubstituteForInviteeId = original.Id;
        invitee.SeenAtUtc = null;
        return invitee;
    }

    internal void Answer(MeetingResponse response, string? note, DateTimeOffset nowUtc)
    {
        Response = response;
        ResponseNote = note;
        RespondedAtUtc = nowUtc;
        if (SubstituteStatus == MeetingSubstituteStatus.Pending)
        {
            ClearSubstitute();
        }
    }

    internal void AskSubstitute(MeetingPerson substitute, string? note, DateTimeOffset nowUtc)
    {
        Response = MeetingResponse.Pending;
        ResponseNote = note;
        RespondedAtUtc = nowUtc;
        SubstituteStatus = MeetingSubstituteStatus.Pending;
        SubstituteUserId = substitute.UserId;
        SubstituteName = PersonnelText.Clip(substitute.Name, Meeting.NameMaxLength);
        SubstituteDepartmentId = substitute.DepartmentId;
        SubstituteDecidedByName = null;
        SubstituteDecisionNote = null;
        SubstituteDecidedAtUtc = null;
    }

    internal void DecideSubstitute(bool approve, string? note, MeetingActor by, DateTimeOffset nowUtc)
    {
        SubstituteStatus = approve ? MeetingSubstituteStatus.Approved : MeetingSubstituteStatus.Rejected;
        SubstituteDecidedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength);
        SubstituteDecisionNote = note;
        SubstituteDecidedAtUtc = nowUtc;
        Response = approve ? MeetingResponse.Replaced : MeetingResponse.Pending;
    }

    /// <summary>Người dự thay bị bỏ khỏi danh sách: người được mời ban đầu trả lời lại.</summary>
    internal void ResetSubstitute()
    {
        Response = MeetingResponse.Pending;
        RespondedAtUtc = null;
        ClearSubstitute();
    }

    internal void MakeLead(DateTimeOffset nowUtc)
    {
        if (Response != MeetingResponse.Accepted)
        {
            Response = MeetingResponse.Accepted;
            RespondedAtUtc = nowUtc;
        }

        if (SubstituteStatus == MeetingSubstituteStatus.Pending)
        {
            ClearSubstitute();
        }
    }

    internal void See(DateTimeOffset nowUtc) => SeenAtUtc = nowUtc;

    /// <summary>Có mặt: người dự đã báo vắng hoặc chưa trả lời thì thành tham dự (bỏ đề nghị cử người thay đang chờ).</summary>
    internal void MarkPresent(DateTimeOffset arrivedAtUtc, MeetingCheckInMethod method, string? byName, string? note, DateTimeOffset nowUtc)
    {
        if (Response != MeetingResponse.Accepted || SubstituteStatus == MeetingSubstituteStatus.Pending)
        {
            Answer(MeetingResponse.Accepted, Response == MeetingResponse.Accepted ? ResponseNote : null, nowUtc);
        }

        Attendance = MeetingAttendance.Present;
        CheckedInAtUtc = arrivedAtUtc;
        CheckInMethod = method;
        AttendanceByName = byName is null ? null : PersonnelText.Clip(byName, Meeting.NameMaxLength);
        AttendanceNote = note;
        AttendanceUpdatedAtUtc = nowUtc;
    }

    internal void MarkAbsent(string? note, string byName, DateTimeOffset nowUtc)
    {
        Attendance = MeetingAttendance.Absent;
        CheckedInAtUtc = null;
        CheckInMethod = MeetingCheckInMethod.None;
        AttendanceByName = PersonnelText.Clip(byName, Meeting.NameMaxLength);
        AttendanceNote = note;
        AttendanceUpdatedAtUtc = nowUtc;
    }

    internal void ClearAttendance(string byName, DateTimeOffset nowUtc)
    {
        Attendance = MeetingAttendance.NotChecked;
        CheckedInAtUtc = null;
        CheckInMethod = MeetingCheckInMethod.None;
        AttendanceByName = PersonnelText.Clip(byName, Meeting.NameMaxLength);
        AttendanceNote = null;
        AttendanceUpdatedAtUtc = nowUtc;
    }

    private void ClearSubstitute()
    {
        SubstituteStatus = MeetingSubstituteStatus.None;
        SubstituteUserId = null;
        SubstituteName = null;
        SubstituteDepartmentId = null;
        SubstituteDecidedByName = null;
        SubstituteDecisionNote = null;
        SubstituteDecidedAtUtc = null;
    }
}
