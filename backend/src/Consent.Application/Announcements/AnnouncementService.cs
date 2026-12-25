using Consent.Application.Abstractions;
using Consent.Application.Settings;
using Consent.Domain.Announcements;
using Consent.Domain.Authorization;
using Consent.Shared;

namespace Consent.Application.Announcements;

/// <summary>Thông báo cho người xem: chỉ những gì cần để hiện hộp thông báo.</summary>
public sealed record ActiveAnnouncementDto(
    Guid Id, AnnouncementKind Kind, string Title, string? Icon, string Theme, IReadOnlyList<AnnouncementBlock> Blocks, DateTimeOffset PublishedAtUtc);

/// <summary>Thông báo cho người quản lý, kèm trạng thái và số người đã đọc.</summary>
public sealed record AnnouncementDto(
    Guid Id,
    AnnouncementKind Kind,
    AnnouncementStatus Status,
    string Title,
    string? Icon,
    string Theme,
    IReadOnlyList<AnnouncementBlock> Blocks,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    int? ReleaseThrough,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? PublishedBy,
    DateTimeOffset? PublishedAtUtc,
    int ReadCount);

/// <param name="ShowAgain">Thông báo đã đăng: hiện lại cho cả những người đã bấm "Đã hiểu".</param>
public sealed record SaveAnnouncementRequest(
    AnnouncementKind Kind,
    string? Title,
    string? Icon,
    string? Theme,
    IReadOnlyList<AnnouncementBlock>? Blocks,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    int? ReleaseThrough = null,
    bool ShowAgain = false);

public sealed record UploadAnnouncementImageRequest(string? Image);

public sealed record AnnouncementImageDto(Guid Id);

public sealed record AnnouncementImageFile(byte[] Content, string ContentType);

/// <summary>
/// Thông báo toàn hệ thống dạng hộp thoại (quyết định 144). Người có quyền <see cref="Permissions.AnnouncementsManage"/> soạn, đăng,
/// dừng; mọi tài khoản đã đăng nhập đọc thông báo đang hiện mà mình chưa bấm "Đã hiểu".
/// </summary>
public sealed class AnnouncementService(
    IAnnouncementRepository announcements,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    public static readonly IReadOnlyList<string> Themes = ["blue", "green", "orange", "red", "purple", "pink"];

    /// <summary>Hình tải lên mà không lưu thông báo thì dọn sau khoảng này.</summary>
    public static readonly TimeSpan UnusedImageLifetime = TimeSpan.FromDays(1);

    private static readonly Error Forbidden = Error.Forbidden("announcements.forbidden", "Bạn không có quyền quản lý thông báo hệ thống.");

    private static readonly Error NotFound = Error.NotFound("announcements.not_found", "Không tìm thấy thông báo.");

    private static readonly Error Unauthorized = Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");

    private bool CanManage => currentUser.HasPermission(Permissions.AnnouncementsManage);

    /// <summary>Thông báo đang hiện mà người dùng chưa bấm "Đã hiểu", thông báo mới đăng trước.</summary>
    public async Task<Result<IReadOnlyList<ActiveAnnouncementDto>>> ActiveAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Unauthorized;
        }

        var items = await announcements.ListUnreadAsync(userId, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ActiveAnnouncementDto> dtos = [.. items.Select(a => new ActiveAnnouncementDto(
            a.Id, a.Kind, a.Title, a.Icon, a.Theme, AnnouncementContent.Deserialize(a.ContentJson), a.PublishedAtUtc!.Value))];
        return Result.Success(dtos);
    }

    /// <summary>Người dùng bấm "Đã hiểu": không hiện lại cho người này, trên máy nào cũng vậy.</summary>
    public async Task<Result> AcknowledgeAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Result.Failure(Unauthorized);
        }

        if (await announcements.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { PublishedAtUtc: not null })
        {
            return Result.Failure(NotFound);
        }

        await announcements.MarkReadAsync(id, userId, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Hình của thông báo: người quản lý xem mọi hình; người khác chỉ xem hình của thông báo đang hiện.</summary>
    public async Task<Result<AnnouncementImageFile>> ImageAsync(Guid imageId, CancellationToken cancellationToken)
    {
        if (await announcements.GetImageAsync(imageId, cancellationToken).ConfigureAwait(false) is not { } image)
        {
            return NotFound;
        }

        if (!CanManage
            && (image.AnnouncementId is not { } owner
                || await announcements.GetAsync(owner, cancellationToken).ConfigureAwait(false) is not { } announcement
                || announcement.StatusAt(clock.UtcNow) != AnnouncementStatus.Showing))
        {
            return NotFound;
        }

        return new AnnouncementImageFile(image.Content, image.ContentType);
    }

    public async Task<Result<IReadOnlyList<AnnouncementDto>>> ListAsync(CancellationToken cancellationToken) =>
        CanManage
            ? Result.Success(await ToDtosAsync(await announcements.ListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false))
            : Forbidden;

    /// <summary>Tải lên một hình PNG hoặc JPG (tối đa 1 MB) để chèn vào thông báo.</summary>
    public async Task<Result<AnnouncementImageDto>> UploadImageAsync(UploadAnnouncementImageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage || currentUser.UserId is not { } userId)
        {
            return Forbidden;
        }

        var parsed = LogoImage.Parse(request.Image, "hình");
        if (!parsed.IsSuccess)
        {
            return parsed.Error!;
        }

        var image = AnnouncementImage.Create(parsed.Value.ContentType, parsed.Value.Content, userId, clock.UtcNow);
        announcements.Add(image);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new AnnouncementImageDto(image.Id);
    }

    /// <summary>Tạo bản nháp.</summary>
    public async Task<Result<AnnouncementDto>> CreateAsync(SaveAnnouncementRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage || currentUser.UserId is not { } userId)
        {
            return Forbidden;
        }

        if (!Enum.IsDefined(request.Kind))
        {
            return Error.ValidationField("kind", "Chọn loại thông báo.");
        }

        var announcement = Announcement.Create(request.Kind, userId, clock.UtcNow);
        if (await ApplyAsync(announcement, request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        announcements.Add(announcement);
        return await SaveAsync(announcement, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sửa thông báo (không đổi loại); thông báo đang đăng thì người chưa đọc thấy nội dung mới.</summary>
    public async Task<Result<AnnouncementDto>> UpdateAsync(Guid id, SaveAnnouncementRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return Forbidden;
        }

        if (await announcements.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } announcement)
        {
            return NotFound;
        }

        if (await ApplyAsync(announcement, request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        var saved = await SaveAsync(announcement, cancellationToken).ConfigureAwait(false);
        if (!request.ShowAgain)
        {
            return saved;
        }

        await announcements.ClearReadsAsync(id, cancellationToken).ConfigureAwait(false);
        return saved.Value with { ReadCount = 0 };
    }

    /// <summary>Đăng: hiện cho mọi người trong khoảng thời gian đã đặt.</summary>
    public async Task<Result<AnnouncementDto>> PublishAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanManage || currentUser.UserId is not { } userId)
        {
            return Forbidden;
        }

        if (await announcements.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } announcement)
        {
            return NotFound;
        }

        var now = clock.UtcNow;
        if (announcement.EndsAtUtc <= now)
        {
            return Error.BusinessRule("announcements.ended", "Thời gian hiện thông báo đã hết. Sửa thời gian kết thúc rồi đăng.");
        }

        if (announcement is { PublishedAtUtc: not null, StoppedAtUtc: null })
        {
            return Error.BusinessRule("announcements.published", "Thông báo đã đăng.");
        }

        announcement.Publish(userId, now);
        return await SaveAsync(announcement, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AnnouncementDto>> StopAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return Forbidden;
        }

        if (await announcements.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } announcement)
        {
            return NotFound;
        }

        if (announcement.PublishedAtUtc is null || announcement.StoppedAtUtc is not null)
        {
            return Error.BusinessRule("announcements.not_published", "Thông báo chưa đăng hoặc đã dừng.");
        }

        announcement.Stop(clock.UtcNow);
        return await SaveAsync(announcement, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa bản nháp. Thông báo đã đăng thì giữ lại (dừng được, không xóa).</summary>
    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return Result.Failure(Forbidden);
        }

        if (await announcements.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } announcement)
        {
            return Result.Failure(NotFound);
        }

        if (announcement.PublishedAtUtc is not null)
        {
            return Result.Failure(Error.BusinessRule("announcements.published", "Thông báo đã đăng thì không xóa được, chỉ dừng được."));
        }

        announcements.Remove(announcement);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await announcements.RemoveUnusedImagesAsync(id, [], clock.UtcNow - UnusedImageLifetime, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<Error?> ApplyAsync(Announcement announcement, SaveAnnouncementRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            errors["title"] = ["Nhập tiêu đề thông báo."];
        }
        else if (request.Title.Trim().Length > Announcement.TitleMaxLength)
        {
            errors["title"] = [$"Tiêu đề tối đa {Announcement.TitleMaxLength} ký tự."];
        }

        if (request.Icon?.Trim().Length > Announcement.IconMaxLength)
        {
            errors["icon"] = ["Chọn một biểu tượng."];
        }

        if (request.Theme is null || !Themes.Contains(request.Theme, StringComparer.Ordinal))
        {
            errors["theme"] = ["Chọn màu của thông báo."];
        }

        if (request.EndsAtUtc <= request.StartsAtUtc)
        {
            errors["endsAtUtc"] = ["Thời gian kết thúc phải sau lúc bắt đầu."];
        }
        else if (request.EndsAtUtc - request.StartsAtUtc > TimeSpan.FromDays(Announcement.MaxDays))
        {
            errors["endsAtUtc"] = [$"Thông báo hiện tối đa {Announcement.MaxDays} ngày."];
        }

        if (request.ReleaseThrough is < 1)
        {
            errors["releaseThrough"] = ["Mục cập nhật không hợp lệ."];
        }

        if (AnnouncementContent.Validate(request.Blocks) is { } contentError)
        {
            errors["blocks"] = [contentError];
        }

        if (errors.Count > 0)
        {
            return Error.Validation("validation", "Dữ liệu không hợp lệ.", errors);
        }

        // Hình phải đã tải lên và chưa thuộc thông báo khác.
        var imageIds = AnnouncementContent.ImageIds(request.Blocks!);
        var images = await announcements.ListImagesAsync(imageIds, cancellationToken).ConfigureAwait(false);
        if (images.Count != imageIds.Count || images.Any(i => i.AnnouncementId is { } owner && owner != announcement.Id))
        {
            return Error.ValidationField("blocks", "Không tìm thấy một hình trong thông báo. Xóa hình đó rồi chèn lại.");
        }

        foreach (var image in images)
        {
            image.AttachTo(announcement.Id);
        }

        announcement.SetContent(
            request.Title!, request.Icon, request.Theme!, AnnouncementContent.Serialize(request.Blocks!), request.StartsAtUtc, request.EndsAtUtc, request.ReleaseThrough);
        return null;
    }

    private async Task<Result<AnnouncementDto>> SaveAsync(Announcement announcement, CancellationToken cancellationToken)
    {
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var used = AnnouncementContent.ImageIds(AnnouncementContent.Deserialize(announcement.ContentJson));
        await announcements.RemoveUnusedImagesAsync(announcement.Id, used, clock.UtcNow - UnusedImageLifetime, cancellationToken).ConfigureAwait(false);
        return (await ToDtosAsync([announcement], cancellationToken).ConfigureAwait(false))[0];
    }

    private async Task<IReadOnlyList<AnnouncementDto>> ToDtosAsync(IReadOnlyList<Announcement> items, CancellationToken cancellationToken)
    {
        var reads = await announcements.CountReadsAsync([.. items.Select(a => a.Id)], cancellationToken).ConfigureAwait(false);
        var names = new Dictionary<Guid, string>();
        foreach (var id in items.SelectMany(a => new[] { a.CreatedByUserId, a.PublishedByUserId ?? a.CreatedByUserId }).Distinct())
        {
            names[id] = (await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false))?.FullName ?? "Không rõ";
        }

        var now = clock.UtcNow;
        return [.. items.Select(a => new AnnouncementDto(
            a.Id,
            a.Kind,
            a.StatusAt(now),
            a.Title,
            a.Icon,
            a.Theme,
            AnnouncementContent.Deserialize(a.ContentJson),
            a.StartsAtUtc,
            a.EndsAtUtc,
            a.ReleaseThrough,
            names[a.CreatedByUserId],
            a.CreatedAtUtc,
            a.PublishedByUserId is { } publisher ? names[publisher] : null,
            a.PublishedAtUtc,
            reads.GetValueOrDefault(a.Id)))];
    }
}
