using Consent.Application.OutpatientAssessments;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Phiếu nhận định của điều dưỡng chưa ký, lượt chưa có phiếu, và các lần đã nhắc (quyết định 184).</summary>
internal sealed class NurseAssessmentAlertRepository(ConsentDbContext db) : INurseAssessmentAlertRepository
{
    public async Task<IReadOnlyList<UnsignedNurseForm>> ListUnsignedAsync(
        DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken) =>
        await db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.Kind == OutpatientAssessmentKind.Nurse && a.Status == OutpatientAssessmentStatus.Draft
                && ((a.ReopenedAtUtc == null && a.CreatedAtUtc > after && a.CreatedAtUtc <= until)
                    || (a.ReopenedAtUtc > after && a.ReopenedAtUtc <= until))
                && !db.NurseAssessmentAlerts.Any(x => x.AssessmentId == a.Id))
            .Select(a => new UnsignedNurseForm(a.Id, a.Number, a.PatientId, a.DepartmentId, a.CreatedByUserId, a.ReopenedAtUtc ?? a.CreatedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MissingNurseForm>> ListMissingAsync(
        string registrationTemplateCode, DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken) =>
        await db.ConsentForms.AsNoTracking()
            .Where(f => f.Status == ConsentFormStatus.Completed && f.EncounterNo != null && f.CompletedAtUtc > after && f.CompletedAtUtc <= until
                && db.ConsentTemplates.Any(t => t.Id == f.TemplateId && t.Code == registrationTemplateCode)
                // Phiếu điều dưỡng lập khi HIS lỗi thì không gắn lượt: tính là đã có.
                && !db.OutpatientAssessments.Any(a => a.PatientId == f.PatientId && a.Kind == OutpatientAssessmentKind.Nurse
                    && (a.EncounterNo == f.EncounterNo || (a.EncounterNo == null && a.CreatedAtUtc >= f.CreatedAtUtc)))
                && !db.NurseAssessmentAlerts.Any(x => x.EncounterNo == f.EncounterNo))
            .SelectMany(
                f => f.Signatures.Where(s => s.Role == ConsentSignerRole.Hospital && s.UserId != null),
                (f, s) => new MissingNurseForm(f.EncounterNo!, f.PatientId, f.DepartmentId, f.EncounterPlace, f.CompletedAtUtc!.Value, s.UserId!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(NurseAssessmentAlert alert) => db.NurseAssessmentAlerts.Add(alert);
}
