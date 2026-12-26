using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Giờ làm việc hành chính của một cơ sở (quyết định 81b): vào, ra buổi sáng và buổi chiều; số phút cho phép đi trễ, về sớm (trễ,
/// sớm quá số phút này thì phải giải trình).
/// </summary>
public sealed record AttendanceWorkHours(TimeOnly MorningStart, TimeOnly MorningEnd, TimeOnly AfternoonStart, TimeOnly AfternoonEnd, int GraceMinutes)
{
    public const int MaxGraceMinutes = 120;

    /// <summary>Giờ mặc định của cơ sở có sẵn (bệnh viện xác nhận 02/12/2026): 7:30–11:30, 13:30–17:00, cho phép 5 phút.</summary>
    public static AttendanceWorkHours Default { get; } = new(new TimeOnly(7, 30), new TimeOnly(11, 30), new TimeOnly(13, 30), new TimeOnly(17, 0), 5);

    /// <summary>Kiểm tra thứ tự giờ: vào sáng &lt; ra sáng ≤ vào chiều &lt; ra chiều; số phút cho phép 0–120.</summary>
    public AttendanceWorkHours Validated()
    {
        if (!(MorningStart < MorningEnd && MorningEnd <= AfternoonStart && AfternoonStart < AfternoonEnd))
        {
            throw new DomainException("Giờ làm việc không hợp lệ: vào sáng trước ra sáng, ra sáng không sau vào chiều, vào chiều trước ra chiều.");
        }

        if (GraceMinutes is < 0 or > MaxGraceMinutes)
        {
            throw new DomainException($"Số phút cho phép đi trễ, về sớm từ 0 đến {MaxGraceMinutes}.");
        }

        return this with
        {
            MorningStart = Minute(MorningStart),
            MorningEnd = Minute(MorningEnd),
            AfternoonStart = Minute(AfternoonStart),
            AfternoonEnd = Minute(AfternoonEnd),
        };
    }

    public (TimeOnly Start, TimeOnly End) Half(AttendanceHalf half) =>
        half == AttendanceHalf.Morning ? (MorningStart, MorningEnd) : (AfternoonStart, AfternoonEnd);

    private static TimeOnly Minute(TimeOnly value) => new(value.Hour, value.Minute);
}

/// <summary>
/// Cơ sở của bệnh viện (quyết định 81b): bệnh viện có hai cơ sở, giờ làm việc khác nhau. Phòng TCCB khai tên và giờ làm việc từng cơ
/// sở, gán mỗi khoa/phòng vào một cơ sở; giờ đi trễ, về sớm của nhân viên tính theo cơ sở của khoa/phòng chính.
/// </summary>
public sealed class AttendanceCampus : Entity, IAuditableEntity
{
    public const int NameMaxLength = 100;

    /// <summary>Cơ sở có sẵn khi cài (migration ghi sẵn, giờ <see cref="AttendanceWorkHours.Default"/>).</summary>
    public static readonly Guid DefaultId = new("5b6d2b6e-3c1a-4f0e-9a51-81b000000001");

    private AttendanceCampus(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public TimeOnly MorningStart { get; private set; }

    public TimeOnly MorningEnd { get; private set; }

    public TimeOnly AfternoonStart { get; private set; }

    public TimeOnly AfternoonEnd { get; private set; }

    public int GraceMinutes { get; private set; }

    public int SortOrder { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public AttendanceWorkHours Hours => new(MorningStart, MorningEnd, AfternoonStart, AfternoonEnd, GraceMinutes);

    public static AttendanceCampus Create(string? name, AttendanceWorkHours hours, int sortOrder, DateTimeOffset nowUtc) =>
        Create(Guid.CreateVersion7(), name, hours, sortOrder, nowUtc);

    public static AttendanceCampus Create(Guid id, string? name, AttendanceWorkHours hours, int sortOrder, DateTimeOffset nowUtc)
    {
        var campus = new AttendanceCampus(id);
        campus.Update(name, hours, sortOrder, nowUtc);
        return campus;
    }

    public void Update(string? name, AttendanceWorkHours hours, int sortOrder, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(hours);
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("Nhập tên cơ sở.");
        }

        if (trimmed.Length > NameMaxLength)
        {
            throw new DomainException($"Tên cơ sở tối đa {NameMaxLength} ký tự.");
        }

        var valid = hours.Validated();
        Name = trimmed;
        MorningStart = valid.MorningStart;
        MorningEnd = valid.MorningEnd;
        AfternoonStart = valid.AfternoonStart;
        AfternoonEnd = valid.AfternoonEnd;
        GraceMinutes = valid.GraceMinutes;
        SortOrder = sortOrder;
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>
/// Cài đặt chấm công của một khoa/phòng (quyết định 81b): thuộc cơ sở nào (không gán thì cơ sở đầu danh mục) và làm thứ Bảy thế nào
/// (tùy khoa/phòng; giờ thứ Bảy như ngày thường của cơ sở).
/// </summary>
public sealed class AttendanceDepartmentRule : IAuditableEntity
{
    private AttendanceDepartmentRule()
    {
    }

    public Guid DepartmentId { get; private set; }

    public Guid? CampusId { get; private set; }

    public AttendanceSaturday Saturday { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static AttendanceDepartmentRule Create(Guid departmentId, Guid? campusId, AttendanceSaturday saturday, DateTimeOffset nowUtc)
    {
        if (departmentId == Guid.Empty)
        {
            throw new DomainException("Khoa/phòng không hợp lệ.");
        }

        var rule = new AttendanceDepartmentRule { DepartmentId = departmentId };
        rule.Update(campusId, saturday, nowUtc);
        return rule;
    }

    public void Update(Guid? campusId, AttendanceSaturday saturday, DateTimeOffset nowUtc)
    {
        if (!Enum.IsDefined(saturday))
        {
            throw new DomainException("Chọn khoa/phòng làm thứ Bảy: không làm, buổi sáng hoặc cả ngày.");
        }

        CampusId = campusId == Guid.Empty ? null : campusId;
        Saturday = saturday;
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>
/// Người được miễn điểm danh (quyết định 81b): Phòng TCCB đánh dấu (lãnh đạo, người đi công tác dài ngày…). Ngày làm việc của người
/// này điền sẵn X như trước khi dùng điểm danh.
/// </summary>
public sealed class AttendanceExemption : IAuditableEntity
{
    public const int NoteMaxLength = 200;

    private AttendanceExemption()
    {
    }

    public Guid UserId { get; private set; }

    public string? Note { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static AttendanceExemption Create(Guid userId, string? note, AttendanceActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (userId == Guid.Empty)
        {
            throw new DomainException("Nhân viên không hợp lệ.");
        }

        var trimmed = note?.Trim();
        if (trimmed is { Length: > NoteMaxLength })
        {
            throw new DomainException($"Ghi chú tối đa {NoteMaxLength} ký tự.");
        }

        var name = by.Name.Trim();
        return new AttendanceExemption
        {
            UserId = userId,
            Note = string.IsNullOrEmpty(trimmed) ? null : trimmed,
            CreatedByName = name.Length > 200 ? name[..200] : name,
            CreatedAtUtc = nowUtc,
        };
    }
}
