using System.Globalization;
using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Một lượt điểm danh (quyết định 81b): người, thời điểm (ngày, giờ theo giờ bệnh viện), cách điểm danh (quét mã QR tại khoa, bấm
/// trên điện thoại), khoa đặt màn hình mã QR (chỉ ghi nhận nơi điểm danh, không dùng để tính giờ), điện thoại đã đăng ký, địa chỉ mạng.
/// Lượt điểm danh là bản ghi lịch sử: không sửa, không xóa (như lịch sử tài sản), nên không ghi thêm nhật ký audit.
/// </summary>
public sealed class AttendancePunch : Entity
{
    public const int AddressMaxLength = AttendanceDevice.AddressMaxLength;

    private AttendancePunch(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    /// <summary>Ngày theo giờ bệnh viện.</summary>
    public DateOnly Date { get; private set; }

    /// <summary>Giờ theo giờ bệnh viện (đến giây).</summary>
    public TimeOnly Time { get; private set; }

    public AttendancePunchMethod Method { get; private set; }

    /// <summary>Khoa đặt màn hình mã QR đã quét; rỗng khi bấm trên điện thoại.</summary>
    public Guid? DepartmentId { get; private set; }

    public Guid? DeviceId { get; private set; }

    public string? ClientAddress { get; private set; }

    /// <param name="userId">Người điểm danh.</param>
    /// <param name="occurredAt">Thời điểm điểm danh, đã đổi sang múi giờ của bệnh viện (ngày, giờ lấy theo múi giờ này).</param>
    /// <param name="method">Cách điểm danh.</param>
    /// <param name="departmentId">Khoa đặt màn hình mã QR (bắt buộc khi quét mã QR).</param>
    /// <param name="deviceId">Điện thoại đã đăng ký dùng để điểm danh.</param>
    /// <param name="clientAddress">Địa chỉ mạng của điện thoại.</param>
    public static AttendancePunch Create(
        Guid userId,
        DateTimeOffset occurredAt,
        AttendancePunchMethod method,
        Guid? departmentId,
        Guid? deviceId,
        string? clientAddress)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Nhân viên không hợp lệ.");
        }

        if (!Enum.IsDefined(method))
        {
            throw new DomainException("Cách điểm danh không hợp lệ.");
        }

        if (method == AttendancePunchMethod.Qr && (departmentId is null || departmentId == Guid.Empty))
        {
            throw new DomainException("Điểm danh bằng mã QR phải có khoa đặt màn hình mã.");
        }

        var local = occurredAt.DateTime;
        var ip = clientAddress?.Trim();
        return new AttendancePunch(Guid.CreateVersion7())
        {
            UserId = userId,
            OccurredAtUtc = occurredAt.ToUniversalTime(),
            Date = DateOnly.FromDateTime(local),
            Time = new TimeOnly(local.Hour, local.Minute, local.Second),
            Method = method,
            DepartmentId = method == AttendancePunchMethod.Qr ? departmentId : null,
            DeviceId = deviceId == Guid.Empty ? null : deviceId,
            ClientAddress = string.IsNullOrEmpty(ip) ? null : ip.Length > AddressMaxLength ? ip[..AddressMaxLength] : ip,
        };
    }

    public AttendancePunchTime ToTime() => new(UserId, Date, Time);
}

/// <summary>Giờ một lượt điểm danh (giờ bệnh viện) dùng khi tính công.</summary>
public sealed record AttendancePunchTime(Guid UserId, DateOnly Date, TimeOnly Time);

/// <summary>Lịch làm việc hành chính của nhân viên: giờ của cơ sở và thứ Bảy theo khoa/phòng chính (quyết định 81b).</summary>
public sealed record AttendanceWorkSchedule(AttendanceWorkHours Hours, AttendanceSaturday Saturday)
{
    private static readonly AttendanceHalf[] BothHalves = [AttendanceHalf.Morning, AttendanceHalf.Afternoon];
    private static readonly AttendanceHalf[] MorningOnly = [AttendanceHalf.Morning];

    /// <summary>Lịch khi chưa khai báo: giờ mặc định, không làm thứ Bảy (như chấm công trước khi có điểm danh).</summary>
    public static AttendanceWorkSchedule Default { get; } = new(AttendanceWorkHours.Default, AttendanceSaturday.None);

    /// <summary>Các buổi phải làm trong ngày: thứ Hai–thứ Sáu cả ngày; thứ Bảy theo khoa/phòng; Chủ nhật và ngày lễ không.</summary>
    public IReadOnlyList<AttendanceHalf> RequiredHalves(DateOnly date, AttendanceCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (calendar.IsHoliday(date) || date.DayOfWeek == DayOfWeek.Sunday)
        {
            return [];
        }

        if (date.DayOfWeek != DayOfWeek.Saturday)
        {
            return BothHalves;
        }

        return Saturday switch
        {
            AttendanceSaturday.Morning => MorningOnly,
            AttendanceSaturday.FullDay => BothHalves,
            _ => [],
        };
    }
}

/// <summary>Cách tính công của một nhân viên: lịch làm việc theo khoa/phòng chính, có được miễn điểm danh không.</summary>
public sealed record AttendanceMemberPlan(AttendanceWorkSchedule Schedule, bool Exempt)
{
    public static AttendanceMemberPlan Default { get; } = new(AttendanceWorkSchedule.Default, false);
}

/// <summary>
/// Điểm danh của một người trong một ngày (quyết định 81b). Giờ vào là lần điểm danh đầu, giờ ra là lần cuối (cần ít nhất hai lần).
/// Một buổi phải làm được tính công khi vào trước giờ kết thúc buổi và ra sau giờ bắt đầu buổi. Đi trễ tính từ giờ bắt đầu buổi đầu
/// được tính công, về sớm tính đến giờ kết thúc buổi cuối được tính công (phút tròn xuống); trễ, sớm quá số phút cho phép thì vẫn tính
/// công nhưng phải giải trình. Ngày đã qua chỉ có một lần điểm danh thì chưa tính công: nhân viên đề nghị sửa công. Chưa đủ hai lần
/// (hôm nay mới vào, quên điểm danh ra hoặc vào) thì trễ, sớm tính theo lần đã có để nhân viên giải trình được ngay.
/// </summary>
public sealed record AttendancePunchDay(
    DateOnly Date,
    AttendancePunchDayStatus Status,
    IReadOnlyList<AttendanceHalf> RequiredHalves,
    TimeOnly? In,
    TimeOnly? Out,
    bool MorningPresent,
    bool AfternoonPresent,
    int LateMinutes,
    int EarlyMinutes,
    int GraceMinutes)
{
    /// <summary>Đi trễ quá số phút cho phép: phải giải trình.</summary>
    public bool LateBeyondGrace => LateMinutes > GraceMinutes;

    /// <summary>Về sớm quá số phút cho phép: phải giải trình.</summary>
    public bool EarlyBeyondGrace => EarlyMinutes > GraceMinutes;

    public bool IsPresent(AttendanceHalf half) => half == AttendanceHalf.Morning ? MorningPresent : AfternoonPresent;

    /// <param name="date">Ngày.</param>
    /// <param name="times">Giờ các lần điểm danh trong ngày (giờ bệnh viện).</param>
    /// <param name="schedule">Lịch làm việc theo khoa/phòng chính.</param>
    /// <param name="calendar">Lịch ngày lễ.</param>
    /// <param name="today">Hôm nay theo giờ bệnh viện.</param>
    /// <param name="applies">Ngày này người này tính công theo điểm danh (từ ngày áp dụng, không được miễn).</param>
    public static AttendancePunchDay Evaluate(
        DateOnly date,
        IEnumerable<TimeOnly> times,
        AttendanceWorkSchedule schedule,
        AttendanceCalendar calendar,
        DateOnly today,
        bool applies)
    {
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(schedule);
        var sorted = times.Order().ToList();
        var required = schedule.RequiredHalves(date, calendar);
        var hours = schedule.Hours;
        var first = sorted.Count > 0 ? sorted[0] : (TimeOnly?)null;
        var last = sorted.Count > 1 ? sorted[^1] : (TimeOnly?)null;

        // Chưa đủ giờ vào và giờ ra: trễ tính từ giờ bắt đầu buổi đầu chưa kết thúc lúc vào; sớm tính đến giờ kết thúc buổi cuối đã
        // bắt đầu lúc ra.
        int LateFrom(TimeOnly at) => required.Where(h => at < hours.Half(h).End).Select(h => Minutes(hours.Half(h).Start, at)).FirstOrDefault();
        int EarlyTo(TimeOnly at) => required.Where(h => at > hours.Half(h).Start).Select(h => Minutes(at, hours.Half(h).End)).LastOrDefault();
        AttendancePunchDay Result(AttendancePunchDayStatus status, TimeOnly? inTime, TimeOnly? outTime, int late = 0, int early = 0) =>
            new(date, status, required, inTime, outTime, false, false, late, early, hours.GraceMinutes);

        if (!applies || required.Count == 0)
        {
            return Result(AttendancePunchDayStatus.NotRequired, first, last);
        }

        if (date > today)
        {
            return Result(AttendancePunchDayStatus.Upcoming, first, last);
        }

        if (sorted.Count < 2)
        {
            if (date == today)
            {
                return Result(AttendancePunchDayStatus.InProgress, first, null, first is { } at ? LateFrom(at) : 0);
            }

            if (first is not { } only)
            {
                return Result(AttendancePunchDayStatus.NoPunch, null, null);
            }

            // Một lần điểm danh: trước giữa giờ làm của ngày là giờ vào (quên điểm danh ra), từ giữa giờ làm trở đi là giờ ra.
            var start = hours.Half(required[0]).Start;
            var middle = start.Add((hours.Half(required[^1]).End - start) / 2);
            return only < middle
                ? Result(AttendancePunchDayStatus.MissingOut, only, null, late: LateFrom(only))
                : Result(AttendancePunchDayStatus.MissingIn, null, only, early: EarlyTo(only));
        }

        var inAt = sorted[0];
        var outAt = sorted[^1];
        var present = required.Where(half => inAt < hours.Half(half).End && outAt > hours.Half(half).Start).ToList();
        return new AttendancePunchDay(
            date,
            AttendancePunchDayStatus.Complete,
            required,
            inAt,
            outAt,
            present.Contains(AttendanceHalf.Morning),
            present.Contains(AttendanceHalf.Afternoon),
            present.Count == 0 ? 0 : Minutes(hours.Half(present[0]).Start, inAt),
            present.Count == 0 ? 0 : Minutes(outAt, hours.Half(present[^1]).End),
            hours.GraceMinutes);
    }

    /// <summary>Số phút tròn (bỏ phần lẻ) từ <paramref name="from"/> đến <paramref name="to"/>; 0 khi không muộn hơn.</summary>
    private static int Minutes(TimeOnly from, TimeOnly to) => to > from ? (int)(to - from).TotalMinutes : 0;
}

/// <summary>
/// Điểm danh vào/ra dùng khi dựng lưới chấm công và trang công của nhân viên (quyết định 81b): từ ngày Phòng TCCB chọn
/// (<see cref="FromDate"/>, trống là chưa dùng điểm danh), ô ngày làm việc của người không được miễn điểm danh tính theo điểm danh.
/// </summary>
public sealed class AttendancePunchBook
{
    private readonly IReadOnlyDictionary<Guid, AttendanceMemberPlan> _plans;
    private readonly Dictionary<(Guid UserId, DateOnly Date), List<TimeOnly>> _times = [];

    public AttendancePunchBook(
        DateOnly? fromDate,
        DateOnly today,
        IReadOnlyDictionary<Guid, AttendanceMemberPlan> plans,
        IEnumerable<AttendancePunchTime> punches)
    {
        ArgumentNullException.ThrowIfNull(plans);
        ArgumentNullException.ThrowIfNull(punches);
        FromDate = fromDate;
        Today = today;
        _plans = plans;
        foreach (var punch in punches)
        {
            if (!_times.TryGetValue((punch.UserId, punch.Date), out var list))
            {
                list = [];
                _times[(punch.UserId, punch.Date)] = list;
            }

            list.Add(punch.Time);
        }
    }

    /// <summary>Ngày bắt đầu tính công theo điểm danh; trống là chưa dùng.</summary>
    public DateOnly? FromDate { get; }

    public DateOnly Today { get; }

    public AttendanceMemberPlan PlanOf(Guid userId) => _plans.GetValueOrDefault(userId) ?? AttendanceMemberPlan.Default;

    /// <summary>Ngày <paramref name="date"/> của người này tính công theo điểm danh.</summary>
    public bool Applies(Guid userId, DateOnly date) => FromDate is { } start && date >= start && !PlanOf(userId).Exempt;

    public IReadOnlyList<TimeOnly> TimesOf(Guid userId, DateOnly date) =>
        _times.TryGetValue((userId, date), out var list) ? [.. list.Order()] : [];

    public AttendancePunchDay Day(Guid userId, DateOnly date, AttendanceCalendar calendar) =>
        AttendancePunchDay.Evaluate(date, TimesOf(userId, date), PlanOf(userId).Schedule, calendar, Today, Applies(userId, date));
}

/// <summary>
/// Mã QR điểm danh tại khoa (quyết định 81b): màn hình đặt tại khoa hiện mã đổi mỗi <see cref="StepSeconds"/> giây. Mã gồm khoa, số
/// bước thời gian và mã xác thực máy chủ tính bằng khóa bí mật (không tự tạo được mã). Mã chỉ còn nhận trong
/// <see cref="AcceptedPastSteps"/> bước sau khi đổi: chụp mã gửi cho người ở nơi khác thì mã đã hết hạn. Mỗi mã chỉ dùng được một lần
/// (quyết định 94, <see cref="AttendanceQrUse"/>): có người điểm danh bằng mã thì màn hình hiện ngay mã kế tiếp.
/// </summary>
public static class AttendanceQr
{
    public const int StepSeconds = 30;

    /// <summary>Số bước đã qua vẫn nhận mã (4 bước = 2 phút): người quét chậm, mạng chậm, phải đăng nhập lại.</summary>
    public const int AcceptedPastSteps = 4;

    public static long Step(DateTimeOffset nowUtc) => nowUtc.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>Lúc mã của bước <paramref name="step"/> đổi sang mã mới.</summary>
    public static DateTimeOffset StepEndUtc(long step) => DateTimeOffset.FromUnixTimeSeconds((step + 1) * StepSeconds);

    /// <summary>Mã của bước <paramref name="step"/> còn nhận lúc <paramref name="nowUtc"/> (cho lệch đồng hồ một bước về sau).</summary>
    public static bool IsFresh(long step, DateTimeOffset nowUtc)
    {
        var current = Step(nowUtc);
        return step >= current - AcceptedPastSteps && step <= current + 1;
    }

    /// <summary>
    /// Chuỗi tính mã xác thực của mã QR (có tiền tố riêng để không trùng mục đích khác của khóa). Mã dùng một lần (quyết định 94): mỗi mã
    /// trong bước có số thứ tự riêng <paramref name="seq"/>.
    /// </summary>
    public static string Payload(Guid departmentId, long step, int seq) =>
        string.Create(CultureInfo.InvariantCulture, $"attendance-qr:{departmentId:N}:{step}:{seq}");
}
