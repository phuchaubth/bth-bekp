using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Điện thoại nhân viên đăng ký để điểm danh (quyết định 81b): chống điểm danh hộ bằng hai điều kiện, điện thoại dùng mạng Wi-Fi của
/// bệnh viện và đúng điện thoại đã đăng ký. Nhân viên đăng ký khi đang dùng mạng của bệnh viện; Phòng TCCB duyệt (chỉ Phòng TCCB).
/// Mỗi người một điện thoại: duyệt điện thoại mới thì điện thoại cũ hết hiệu lực; đổi điện thoại thì đăng ký lại, chờ duyệt.
/// <list type="bullet">
/// <item>Phần mềm cấp cho điện thoại một khóa ngẫu nhiên (lưu trên trình duyệt của điện thoại); chỉ lưu mã băm SHA-256 của khóa.</item>
/// <item>Nhân viên tự gỡ điện thoại của mình được; Phòng TCCB gỡ được điện thoại của mọi người (mất máy, nghỉ việc).</item>
/// </list>
/// </summary>
public sealed class AttendanceDevice : Entity, IAuditableEntity
{
    /// <summary>Độ dài chuỗi hex của mã băm SHA-256.</summary>
    public const int HashLength = 64;

    public const int NameMaxLength = 100;

    /// <summary>Địa chỉ IPv6 dài nhất ở dạng chữ.</summary>
    public const int AddressMaxLength = 45;

    public const int NoteMaxLength = 500;

    public const int ActorNameMaxLength = 200;

    private AttendanceDevice(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>Tên gợi nhớ của điện thoại (ví dụ "Android · Chrome"), nhân viên đặt khi đăng ký.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>SHA-256 (hex chữ thường) của khóa cấp cho điện thoại.</summary>
    [SensitiveData]
    public string TokenHash { get; private set; } = string.Empty;

    public AttendanceDeviceStatus Status { get; private set; }

    public DateTimeOffset RegisteredAtUtc { get; private set; }

    /// <summary>Địa chỉ mạng của điện thoại lúc đăng ký (để Phòng TCCB đối chiếu).</summary>
    public string? RegisteredFromAddress { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecidedByName { get; private set; }

    public string? DecisionNote { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    public bool IsApproved => Status == AttendanceDeviceStatus.Approved;

    /// <summary>Còn hiệu lực hoặc đang chờ duyệt (chưa bị gỡ, chưa bị từ chối).</summary>
    public bool IsOpen => Status is AttendanceDeviceStatus.Pending or AttendanceDeviceStatus.Approved;

    public static AttendanceDevice Register(Guid userId, string? name, string tokenHash, string? address, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Nhân viên không hợp lệ.");
        }

        if (tokenHash is not { Length: HashLength } || !tokenHash.All(char.IsAsciiHexDigitLower))
        {
            throw new DomainException("Mã băm không hợp lệ.");
        }

        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("Nhập tên điện thoại (ví dụ: Điện thoại Android của tôi).");
        }

        if (trimmed.Length > NameMaxLength)
        {
            throw new DomainException($"Tên điện thoại tối đa {NameMaxLength} ký tự.");
        }

        var ip = address?.Trim();
        return new AttendanceDevice(Guid.CreateVersion7())
        {
            UserId = userId,
            Name = trimmed,
            TokenHash = tokenHash,
            Status = AttendanceDeviceStatus.Pending,
            RegisteredAtUtc = nowUtc,
            RegisteredFromAddress = string.IsNullOrEmpty(ip) ? null : ip.Length > AddressMaxLength ? ip[..AddressMaxLength] : ip,
        };
    }

    /// <summary>Phòng TCCB duyệt điện thoại đang chờ.</summary>
    public void Approve(AttendanceActor by, DateTimeOffset nowUtc)
    {
        if (Status != AttendanceDeviceStatus.Pending)
        {
            throw new DomainException("Chỉ duyệt được điện thoại đang chờ duyệt.");
        }

        Decide(by, AttendanceDeviceStatus.Approved, null, nowUtc);
    }

    /// <summary>Phòng TCCB không duyệt: phải ghi lý do để nhân viên biết.</summary>
    public void Reject(AttendanceActor by, string? note, DateTimeOffset nowUtc)
    {
        if (Status != AttendanceDeviceStatus.Pending)
        {
            throw new DomainException("Chỉ từ chối được điện thoại đang chờ duyệt.");
        }

        Decide(by, AttendanceDeviceStatus.Rejected, Note(note) ?? throw new DomainException("Nhập lý do không duyệt."), nowUtc);
    }

    /// <summary>Gỡ điện thoại (đang chờ hoặc đã duyệt): nhân viên tự gỡ, Phòng TCCB gỡ, hoặc phần mềm gỡ khi có điện thoại thay thế.</summary>
    public void Revoke(AttendanceActor by, string? note, DateTimeOffset nowUtc)
    {
        if (!IsOpen)
        {
            throw new DomainException("Điện thoại này đã bị gỡ hoặc không được duyệt.");
        }

        Decide(by, AttendanceDeviceStatus.Revoked, Note(note), nowUtc);
    }

    private void Decide(AttendanceActor by, AttendanceDeviceStatus status, string? note, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        var name = by.Name.Trim();
        Status = status;
        DecidedByUserId = by.UserId;
        DecidedByName = name.Length > ActorNameMaxLength ? name[..ActorNameMaxLength] : name;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }

    private static string? Note(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > NoteMaxLength ? throw new DomainException($"Lý do tối đa {NoteMaxLength} ký tự.") : trimmed;
    }
}
