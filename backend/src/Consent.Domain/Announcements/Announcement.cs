using Consent.Domain.Common;

namespace Consent.Domain.Announcements;

/// <summary>Loại thông báo toàn hệ thống (quyết định 144).</summary>
public enum AnnouncementKind
{
    /// <summary>Nội dung cập nhật phần mềm khi cài gói mới.</summary>
    Update,

    /// <summary>Thông báo khác, người quản lý tự soạn.</summary>
    General,
}

/// <summary>Trạng thái tại một thời điểm.</summary>
public enum AnnouncementStatus
{
    Draft,
    Scheduled,
    Showing,
    Expired,
    Stopped,
}

/// <summary>
/// Thông báo hiện dạng hộp thoại cho mọi nhân viên đang dùng phần mềm (quyết định 144). Soạn nháp, đăng, dừng; chỉ hiện trong khoảng
/// thời gian đã đặt. Mỗi người bấm "Đã hiểu" thì không hiện lại (<see cref="AnnouncementRead"/>). Nội dung là JSON có cấu trúc do dịch
/// vụ kiểm tra (đoạn chữ, đậm, màu, hình), không phải HTML.
/// </summary>
public sealed class Announcement : Entity, IAuditableEntity
{
    public const int TitleMaxLength = 150;
    public const int IconMaxLength = 16;
    public const int ThemeMaxLength = 20;

    /// <summary>Một thông báo hiện tối đa bấy nhiêu ngày.</summary>
    public const int MaxDays = 366;

    private Announcement(Guid id)
        : base(id)
    {
    }

    public AnnouncementKind Kind { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Biểu tượng cảm xúc (emoji) ở đầu hộp thông báo; có thể không có.</summary>
    public string? Icon { get; private set; }

    /// <summary>Màu của đầu hộp thông báo (một khóa trong bảng màu của giao diện).</summary>
    public string Theme { get; private set; } = string.Empty;

    public string ContentJson { get; private set; } = string.Empty;

    public DateTimeOffset StartsAtUtc { get; private set; }

    public DateTimeOffset EndsAtUtc { get; private set; }

    /// <summary>
    /// Thông báo cập nhật: số mục cập nhật mới nhất đã gồm trong nội dung. Lần tạo sau chỉ lấy các mục mới hơn.
    /// </summary>
    public int? ReleaseThrough { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid? PublishedByUserId { get; private set; }

    public DateTimeOffset? PublishedAtUtc { get; private set; }

    public DateTimeOffset? StoppedAtUtc { get; private set; }

    public static Announcement Create(AnnouncementKind kind, Guid createdByUserId, DateTimeOffset nowUtc)
    {
        if (createdByUserId == Guid.Empty)
        {
            throw new DomainException("Thiếu người tạo thông báo.");
        }

        return new Announcement(Guid.CreateVersion7()) { Kind = kind, CreatedByUserId = createdByUserId, CreatedAtUtc = nowUtc };
    }

    public void SetContent(
        string title, string? icon, string theme, string contentJson, DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc, int? releaseThrough)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > TitleMaxLength)
        {
            throw new DomainException($"Tiêu đề thông báo bắt buộc, tối đa {TitleMaxLength} ký tự.");
        }

        if (string.IsNullOrWhiteSpace(contentJson) || string.IsNullOrWhiteSpace(theme))
        {
            throw new DomainException("Thiếu nội dung hoặc màu của thông báo.");
        }

        if (endsAtUtc <= startsAtUtc || endsAtUtc - startsAtUtc > TimeSpan.FromDays(MaxDays))
        {
            throw new DomainException($"Thời gian kết thúc phải sau lúc bắt đầu và trong vòng {MaxDays} ngày.");
        }

        Title = title.Trim();
        Icon = string.IsNullOrWhiteSpace(icon) ? null : icon.Trim();
        Theme = theme;
        ContentJson = contentJson;
        StartsAtUtc = startsAtUtc.ToUniversalTime();
        EndsAtUtc = endsAtUtc.ToUniversalTime();
        ReleaseThrough = Kind == AnnouncementKind.Update ? releaseThrough : null;
    }

    /// <summary>Đăng bản nháp, hoặc đăng lại thông báo đã dừng.</summary>
    public void Publish(Guid userId, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người đăng thông báo.");
        }

        if (EndsAtUtc <= nowUtc)
        {
            throw new DomainException("Thời gian hiện thông báo đã hết.");
        }

        if (PublishedAtUtc is not null && StoppedAtUtc is null)
        {
            throw new DomainException("Thông báo đã đăng.");
        }

        PublishedByUserId = userId;
        PublishedAtUtc = nowUtc;
        StoppedAtUtc = null;
    }

    /// <summary>Dừng thông báo đang đăng: không hiện cho ai nữa.</summary>
    public void Stop(DateTimeOffset nowUtc)
    {
        if (PublishedAtUtc is null || StoppedAtUtc is not null)
        {
            throw new DomainException("Thông báo chưa đăng hoặc đã dừng.");
        }

        StoppedAtUtc = nowUtc;
    }

    public AnnouncementStatus StatusAt(DateTimeOffset nowUtc) =>
        PublishedAtUtc is null ? AnnouncementStatus.Draft
        : StoppedAtUtc is not null ? AnnouncementStatus.Stopped
        : nowUtc >= EndsAtUtc ? AnnouncementStatus.Expired
        : nowUtc < StartsAtUtc ? AnnouncementStatus.Scheduled
        : AnnouncementStatus.Showing;
}

/// <summary>Một người đã bấm "Đã hiểu" ở một thông báo.</summary>
public sealed class AnnouncementRead
{
    public Guid AnnouncementId { get; init; }

    public Guid UserId { get; init; }

    public DateTimeOffset ReadAtUtc { get; init; }
}

/// <summary>
/// Hình chèn trong thông báo: tải lên trước khi lưu nên lúc đầu chưa thuộc thông báo nào; lưu thông báo thì hình được gắn vào. Hình
/// không dùng nữa, hình tải lên mà không lưu thông báo thì được dọn.
/// </summary>
public sealed class AnnouncementImage : Entity
{
    private AnnouncementImage(Guid id)
        : base(id)
    {
    }

    public Guid? AnnouncementId { get; private set; }

    public string ContentType { get; private set; } = string.Empty;

    public byte[] Content { get; private set; } = [];

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static AnnouncementImage Create(string contentType, byte[] content, Guid createdByUserId, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentType);
        ArgumentNullException.ThrowIfNull(content);
        return new AnnouncementImage(Guid.CreateVersion7())
        {
            ContentType = contentType,
            Content = content,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = nowUtc,
        };
    }

    public void AttachTo(Guid announcementId) => AnnouncementId = announcementId;
}
