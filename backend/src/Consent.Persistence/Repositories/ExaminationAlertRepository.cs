using Consent.Application.OutpatientAssessments;
using Consent.Domain.OutpatientAssessments;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

/// <summary>Lượt đang chờ phiếu bác sĩ và các lần đã báo (quyết định 181).</summary>
internal sealed class ExaminationAlertRepository(ConsentDbContext db) : IExaminationAlertRepository
{
    public async Task<IReadOnlyList<WaitingExamination>> ListWaitingAsync(DateTimeOffset sinceUtc, int take, CancellationToken cancellationToken) =>
        await db.OutpatientAssessments.AsNoTracking()
            .Where(a => a.Kind == OutpatientAssessmentKind.Nurse && a.EncounterNo != null && a.CreatedAtUtc >= sinceUtc
                && !db.OutpatientAssessments.Any(d =>
                    d.PatientId == a.PatientId && d.EncounterNo == a.EncounterNo && d.Kind == OutpatientAssessmentKind.Doctor)
                && !db.ExaminationAlerts.Any(x => x.EncounterNo == a.EncounterNo))
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(take)
            .Select(a => new WaitingExamination(a.EncounterNo!, a.PatientId, a.EncounterPlace, a.CreatedByUserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<UnmatchedDoctorDto>> ListUnmatchedAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        await db.ExaminationAlerts.AsNoTracking()
            // Mã đã khai cho một tài khoản thì thôi hiện, dù trước đó từng không báo được.
            .Where(a => a.Outcome == ExaminationAlertOutcome.NoDoctor && a.CreatedAtUtc >= sinceUtc
                && !db.Users.Any(u => u.HisCode == a.DoctorCode && u.DeletedAtUtc == null))
            .GroupBy(a => a.DoctorCode)
            .Select(g => new { Code = g.Key, Name = g.Max(a => a.DoctorName), Count = g.Count(), LastAtUtc = g.Max(a => a.CreatedAtUtc) })
            .OrderByDescending(x => x.Count)
            .Take(100)
            .Select(x => new UnmatchedDoctorDto(x.Code, x.Name, x.Count, x.LastAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(ExaminationAlert alert) => db.ExaminationAlerts.Add(alert);
}
