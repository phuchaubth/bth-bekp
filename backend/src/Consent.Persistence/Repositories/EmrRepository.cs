using Consent.Application.Emr;
using Consent.Domain.Emr;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class EmrRepository(ConsentDbContext db) : IEmrRepository
{
    public async Task<IReadOnlyList<EmrFilingPlace>> ListPlacesAsync(EmrTarget target, CancellationToken cancellationToken) =>
        await db.EmrFilingPlaces.AsNoTracking().Where(p => p.Target == target).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<EmrFilingPlace?> GetPlaceAsync(
        EmrTarget target, EmrFormKind formKind, string templateCode, CancellationToken cancellationToken) =>
        db.EmrFilingPlaces.FirstOrDefaultAsync(
            p => p.Target == target && p.FormKind == formKind && p.TemplateCode == templateCode, cancellationToken);

    public void Add(EmrFilingPlace place) => db.EmrFilingPlaces.Add(place);

    public void Remove(EmrFilingPlace place) => db.EmrFilingPlaces.Remove(place);

    public Task<HisAccountLink?> GetLinkAsync(EmrTarget target, Guid userId, CancellationToken cancellationToken) =>
        db.HisAccountLinks.FirstOrDefaultAsync(l => l.Target == target && l.UserId == userId, cancellationToken);

    public void Add(HisAccountLink link) => db.HisAccountLinks.Add(link);

    public void Remove(HisAccountLink link) => db.HisAccountLinks.Remove(link);

    public Task<EmrSubmission?> GetSubmissionAsync(
        EmrTarget target, EmrFormKind formKind, Guid formId, DateTimeOffset signedAtUtc, CancellationToken cancellationToken) =>
        db.EmrSubmissions.FirstOrDefaultAsync(
            s => s.FormId == formId && s.Target == target && s.FormKind == formKind && s.SignedAtUtc == signedAtUtc, cancellationToken);

    public Task<EmrSubmission?> GetSubmissionAsync(Guid id, CancellationToken cancellationToken) =>
        db.EmrSubmissions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EmrSubmission>> ListSubmissionsAsync(
        EmrTarget target, EmrFormKind formKind, IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        formIds.Count == 0
            ? []
            : await db.EmrSubmissions.AsNoTracking()
                .Where(s => s.Target == target && s.FormKind == formKind && formIds.Contains(s.FormId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    public void Add(EmrSubmission submission) => db.EmrSubmissions.Add(submission);
}
