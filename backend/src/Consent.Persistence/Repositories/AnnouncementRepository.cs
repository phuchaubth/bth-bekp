using Consent.Application.Abstractions;
using Consent.Domain.Announcements;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class AnnouncementRepository(ConsentDbContext db) : IAnnouncementRepository
{
    private const int MaxListed = 200;

    /// <summary>Một lần mở phần mềm không bắt người dùng xem quá nhiều thông báo; bấm "Đã hiểu" rồi mới tới thông báo cũ hơn.</summary>
    private const int MaxUnread = 10;

    public void Add(Announcement announcement) => db.Announcements.Add(announcement);

    public void Add(AnnouncementImage image) => db.AnnouncementImages.Add(image);

    public void Remove(Announcement announcement) => db.Announcements.Remove(announcement);

    public Task<Announcement?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Announcements.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Announcement>> ListAsync(CancellationToken cancellationToken) =>
        await db.Announcements.AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(MaxListed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Announcement>> ListUnreadAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        await db.Announcements.AsNoTracking()
            .Where(a => a.PublishedAtUtc != null && a.StoppedAtUtc == null && a.StartsAtUtc <= nowUtc && a.EndsAtUtc > nowUtc)
            .Where(a => !db.AnnouncementReads.Any(r => r.AnnouncementId == a.Id && r.UserId == userId))
            .OrderByDescending(a => a.PublishedAtUtc)
            .Take(MaxUnread)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Một câu lệnh, có khóa: hai thẻ trình duyệt cùng bấm thì vẫn chỉ có một dòng, không báo lỗi trùng khóa.</summary>
    public Task MarkReadAsync(Guid id, Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO dbo.AnnouncementReads (AnnouncementId, UserId, ReadAtUtc)
             SELECT {id}, {userId}, {nowUtc}
             WHERE NOT EXISTS (
                 SELECT 1 FROM dbo.AnnouncementReads WITH (UPDLOCK, HOLDLOCK) WHERE AnnouncementId = {id} AND UserId = {userId})
             """,
            cancellationToken);

    public Task ClearReadsAsync(Guid id, CancellationToken cancellationToken) =>
        db.AnnouncementReads.Where(r => r.AnnouncementId == id).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountReadsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.AnnouncementReads
            .Where(r => ids.Contains(r.AnnouncementId))
            .GroupBy(r => r.AnnouncementId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken)
            .ConfigureAwait(false);

    public Task<AnnouncementImage?> GetImageAsync(Guid id, CancellationToken cancellationToken) =>
        db.AnnouncementImages.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AnnouncementImage>> ListImagesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await db.AnnouncementImages.Where(i => ids.Contains(i.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task RemoveUnusedImagesAsync(
        Guid announcementId, IReadOnlyCollection<Guid> used, DateTimeOffset unusedBeforeUtc, CancellationToken cancellationToken) =>
        db.AnnouncementImages
            .Where(i => (i.AnnouncementId == announcementId && !used.Contains(i.Id)) || (i.AnnouncementId == null && i.CreatedAtUtc < unusedBeforeUtc))
            .ExecuteDeleteAsync(cancellationToken);
}
