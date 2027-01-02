using Consent.Domain.Common;

namespace Consent.Domain.Settings;

public enum RemoteAccessRequestStatus
{
    /// <summary>Chờ quản trị duyệt.</summary>
    Pending = 0,

    /// <summary>Đã duyệt: tài khoản dùng được từ địa chỉ đã gửi tới hết <see cref="RemoteAccessRequest.ValidUntilUtc"/>.</summary>
    Approved = 1,

    /// <summary>Không duyệt.</summary>
    Rejected = 2,

    /// <summary>Đã duyệt rồi bị thu hồi trước hạn.</summary>
    Revoked = 3,
}

/// <summary>
/// Yêu cầu dùng phần mềm từ ngoài mạng bệnh viện (quyết định 92). Người bị chặn ở trang đăng nhập gửi yêu cầu kèm địa chỉ máy (máy
/// chủ tự ghi, người gửi không nhập); quản trị duyệt có thời hạn. Khi còn hạn, đúng tài khoản đó dùng được phần mềm từ đúng địa chỉ
/// đó. Địa chỉ được duyệt không thành mạng của bệnh viện: không điểm danh, không đăng ký điện thoại được từ đó.
/// </summary>
public sealed class RemoteAccessRequest : Entity
{
    public const int IpMaxLength = 64;
    public const int ReasonMaxLength = 300;
    public const int NoteMaxLength = 300;
    public const int NameMaxLength = 200;

    /// <summary>Thời hạn duyệt ngắn nhất và dài nhất (giờ): 30 ngày.</summary>
    public const int MinHours = 1;
    public const int MaxHours = 720;

    private RemoteAccessRequest(Guid id, Guid userId, string requesterName, string ipAddress, string reason, DateTimeOffset requestedAtUtc)
        : base(id)
    {
        UserId = userId;
        RequesterName = requesterName;
        IpAddress = ipAddress;
        Reason = reason;
        RequestedAtUtc = requestedAtUtc;
    }

    public Guid UserId { get; private set; }

    /// <summary>"Họ tên (tên đăng nhập)" của người gửi lúc gửi.</summary>
    public string RequesterName { get; private set; }

    /// <summary>Địa chỉ máy người gửi, máy chủ thấy lúc gửi.</summary>
    public string IpAddress { get; private set; }

    public string Reason { get; private set; }

    public DateTimeOffset RequestedAtUtc { get; private set; }

    public RemoteAccessRequestStatus Status { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    /// <summary>"Họ tên (tên đăng nhập)" của người duyệt, không duyệt hoặc thu hồi lần cuối.</summary>
    public string? DecidedByName { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    public string? DecisionNote { get; private set; }

    public DateTimeOffset? ValidUntilUtc { get; private set; }

    public static RemoteAccessRequest Create(Guid userId, string requesterName, string ipAddress, string reason, DateTimeOffset nowUtc)
    {
        var name = (requesterName ?? string.Empty).Trim();
        if (userId == Guid.Empty || name.Length == 0)
        {
            throw new DomainException("Yêu cầu phải thuộc về một tài khoản.");
        }

        return new RemoteAccessRequest(
            Guid.CreateVersion7(), userId, name.Length > NameMaxLength ? name[..NameMaxLength] : name, NormalizeIp(ipAddress), NormalizeReason(reason), nowUtc);
    }

    /// <summary>Đang được dùng từ ngoài: đã duyệt và chưa hết hạn.</summary>
    public bool IsActive(DateTimeOffset nowUtc) =>
        Status == RemoteAccessRequestStatus.Approved && ValidUntilUtc is { } until && nowUtc < until;

    /// <summary>Gửi lại khi yêu cầu cũ còn chờ duyệt: ghi địa chỉ, lý do và thời điểm mới (mạng di động hay đổi địa chỉ).</summary>
    public void Resubmit(string ipAddress, string reason, DateTimeOffset nowUtc)
    {
        EnsurePending();
        IpAddress = NormalizeIp(ipAddress);
        Reason = NormalizeReason(reason);
        RequestedAtUtc = nowUtc;
    }

    public void Approve(int hours, Guid deciderId, string deciderName, DateTimeOffset nowUtc)
    {
        EnsurePending();
        if (hours is < MinHours or > MaxHours)
        {
            throw new DomainException($"Thời hạn duyệt từ {MinHours} đến {MaxHours} giờ.");
        }

        Status = RemoteAccessRequestStatus.Approved;
        ValidUntilUtc = nowUtc.AddHours(hours);
        Decide(deciderId, deciderName, null, nowUtc);
    }

    public void Reject(string? note, Guid deciderId, string deciderName, DateTimeOffset nowUtc)
    {
        EnsurePending();
        Status = RemoteAccessRequestStatus.Rejected;
        Decide(deciderId, deciderName, note, nowUtc);
    }

    public void Revoke(string? note, Guid deciderId, string deciderName, DateTimeOffset nowUtc)
    {
        if (!IsActive(nowUtc))
        {
            throw new DomainException("Chỉ thu hồi được yêu cầu đã duyệt và còn hạn.");
        }

        Status = RemoteAccessRequestStatus.Revoked;
        Decide(deciderId, deciderName, note, nowUtc);
    }

    private void EnsurePending()
    {
        if (Status != RemoteAccessRequestStatus.Pending)
        {
            throw new DomainException("Yêu cầu này đã được xử lý.");
        }
    }

    private void Decide(Guid deciderId, string deciderName, string? note, DateTimeOffset nowUtc)
    {
        var name = (deciderName ?? string.Empty).Trim();
        if (deciderId == Guid.Empty || name.Length == 0)
        {
            throw new DomainException("Phải ghi người xử lý yêu cầu.");
        }

        var trimmed = note?.Trim();
        if (trimmed is { Length: > NoteMaxLength })
        {
            throw new DomainException($"Ghi chú tối đa {NoteMaxLength} ký tự.");
        }

        DecidedByUserId = deciderId;
        DecidedByName = name.Length > NameMaxLength ? name[..NameMaxLength] : name;
        DecidedAtUtc = nowUtc;
        DecisionNote = string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string NormalizeIp(string ipAddress)
    {
        var value = (ipAddress ?? string.Empty).Trim();
        if (value.Length == 0 || value.Length > IpMaxLength)
        {
            throw new DomainException("Địa chỉ máy không hợp lệ.");
        }

        return value;
    }

    private static string NormalizeReason(string reason)
    {
        var value = (reason ?? string.Empty).Trim();
        if (value.Length == 0 || value.Length > ReasonMaxLength)
        {
            throw new DomainException($"Lý do phải có từ 1 đến {ReasonMaxLength} ký tự.");
        }

        return value;
    }
}
