using Consent.Application.Documents;
using Consent.Domain.Authorization;
using Consent.Domain.Documents;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Kho hồ sơ trình ký văn bản (quyết định 93).</summary>
internal sealed class DocRepository(ConsentDbContext db) : IDocRepository
{
    private static readonly DocStatus[] WithDrafter = [DocStatus.Requested, DocStatus.Drafting, DocStatus.Returned];

    public void Add(DocRequest request) => db.DocRequests.Add(request);

    public void Add(DocFile file) => db.DocFiles.Add(file);

    public void Remove(DocFile file) => db.DocFiles.Remove(file);

    public void Add(DocUpload upload) => db.DocUploads.Add(upload);

    public void Add(DocUploadChunk chunk) => db.DocUploadChunks.Add(chunk);

    public void Remove(DocUpload upload) => db.DocUploads.Remove(upload);

    public async Task<int> NextNumberAsync(int year, CancellationToken cancellationToken) =>
        ((await db.DocRequests.Where(r => r.Year == year).MaxAsync(r => (int?)r.Number, cancellationToken).ConfigureAwait(false)) ?? 0) + 1;

    public Task<DocRequest?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.DocRequests.Include(r => r.Steps).Include(r => r.Events).AsSplitQuery().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DocRequest>> ListAsync(DocListFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = Box(db.DocRequests.AsNoTracking(), filter.Box, filter.UserId, filter.IsClerk);
        if (filter.Status is { } status)
        {
            query = query.Where(r => r.Status == status);
        }

        if (filter.Text is { } text)
        {
            // Mã hồ sơ "TK-2026-0012": tìm theo số cuối; còn lại tìm trong tên văn bản, số ký hiệu, tên người soạn.
            var number = int.TryParse(text.Split('-')[^1], out var parsed) ? parsed : -1;
            query = query.Where(r => r.Title.Contains(text) || (r.IssuedNumber != null && r.IssuedNumber.Contains(text))
                || r.DrafterName.Contains(text) || r.Number == number);
        }

        return await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Number)
            .Take(filter.Take)
            .Include(r => r.Steps)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<int> CountTodoAsync(Guid userId, bool isClerk, CancellationToken cancellationToken) =>
        Box(db.DocRequests.AsNoTracking(), DocBox.Todo, userId, isClerk).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<DocFile>> ListFilesAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.DocFiles
            .AsNoTracking()
            .Where(f => f.RequestId == requestId)
            .OrderBy(f => f.UploadedAtUtc)
            .ThenBy(f => f.FileName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<DocFile?> GetFileAsync(Guid fileId, CancellationToken cancellationToken) =>
        db.DocFiles.FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

    public Task<DocUpload?> GetUploadAsync(Guid uploadId, CancellationToken cancellationToken) =>
        db.DocUploads.FirstOrDefaultAsync(u => u.Id == uploadId, cancellationToken);

    public async Task<IReadOnlyList<DocUploadChunk>> ListChunksAsync(Guid uploadId, CancellationToken cancellationToken) =>
        await db.DocUploadChunks
            .AsNoTracking()
            .Where(c => c.UploadId == uploadId)
            .OrderBy(c => c.Index)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> HasChunkAsync(Guid uploadId, int index, CancellationToken cancellationToken) =>
        db.DocUploadChunks.AnyAsync(c => c.UploadId == uploadId && c.Index == index, cancellationToken);

    public Task<int> DeleteUploadsBeforeAsync(DateTimeOffset beforeUtc, CancellationToken cancellationToken) =>
        db.DocUploads.Where(u => u.CreatedAtUtc < beforeUtc).ExecuteDeleteAsync(cancellationToken);

    public async Task<int> DeleteOlderUploadsAsync(Guid userId, int keepNewest, CancellationToken cancellationToken)
    {
        var older = await db.DocUploads
            .AsNoTracking()
            .Where(u => u.UserId == userId)
            .OrderByDescending(u => u.CreatedAtUtc)
            .ThenByDescending(u => u.Id)
            .Skip(keepNewest)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return older.Count == 0
            ? 0
            : await db.DocUploads.Where(u => older.Contains(u.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DocPersonDto>> ListPeopleAsync(
        IReadOnlyCollection<Guid>? userIds, string? text, int? take, CancellationToken cancellationToken)
    {
        var roleIds = db.Roles.Where(r => r.Permissions.Any(p => p.PermissionCode == Permissions.DocumentsUse)).Select(r => r.Id);
        var users = db.Users.AsNoTracking()
            .Where(u => u.DeletedAtUtc == null && u.IsActive && u.Roles.Any(ur => roleIds.Contains(ur.RoleId)));
        if (userIds is not null)
        {
            var ids = userIds.ToList();
            users = users.Where(u => ids.Contains(u.Id));
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var search = text.Trim();
            users = users.Where(u => u.FullName.Contains(search) || u.UserName.Contains(search) || (u.Title != null && u.Title.Contains(search)));
        }

        var ordered = users.OrderBy(u => u.FullName).ThenBy(u => u.UserName);
        var query = take is { } limit ? ordered.Take(limit) : ordered;
        return await query
            .Select(u => new DocPersonDto(
                u.Id,
                u.FullName,
                u.UserName,
                u.Title,
                u.DepartmentId,
                db.Departments.Where(d => d.Id == u.DepartmentId).Select(d => d.Name).FirstOrDefault()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static IQueryable<DocRequest> Box(IQueryable<DocRequest> query, DocBox box, Guid userId, bool isClerk) => box switch
    {
        DocBox.Todo => query.Where(r => (r.DrafterUserId == userId && WithDrafter.Contains(r.Status))
            || r.CurrentSignerUserId == userId
            || (isClerk && r.Status == DocStatus.Approved)),
        DocBox.Mine => query.Where(r => r.DrafterUserId == userId),
        DocBox.Assigned => query.Where(r => r.RequestedByUserId == userId),
        DocBox.Signing => query.Where(r => r.Steps.Any(s => s.SignerUserId == userId)),
        _ => query,
    };
}
