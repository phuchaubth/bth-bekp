using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Bước trước còn thiếu của lượt khám.</summary>
public enum AssessmentPriorStepIssue
{
    /// <summary>Chưa có phiếu đăng ký khám bệnh ngoại trú.</summary>
    RegistrationMissing,

    /// <summary>Phiếu đăng ký đã lập, người bệnh chưa ký.</summary>
    RegistrationUnsigned,

    /// <summary>Người bệnh đã ký, nhân viên chưa ký hoàn tất nên phiếu chưa gắn lượt tiếp nhận.</summary>
    RegistrationUnconfirmed,

    /// <summary>Phiếu đăng ký đã hoàn tất nhưng không gắn lượt tiếp nhận.</summary>
    RegistrationNotAttached,

    /// <summary>Chưa có phiếu nhận định ban đầu của điều dưỡng.</summary>
    NurseMissing,

    /// <summary>Phiếu nhận định của điều dưỡng chưa ký hoàn tất.</summary>
    NurseUnsigned,
}

/// <param name="Id">Chỉ có khi tài khoản mở được phiếu.</param>
public sealed record AssessmentPriorStepDto(AssessmentPriorStepIssue Issue, Guid? Id, string? Number);

/// <summary>Phiếu theo một mẫu của người bệnh, không đọc nội dung (phiếu đã hủy, đã thu hồi không tính).</summary>
public sealed record RegistrationFormRecord(
    Guid Id, string FormNo, ConsentFormStatus Status, bool PatientSigned, string? EncounterNo, Guid DepartmentId, DateTimeOffset CreatedAtUtc);

/// <summary>
/// Kiểm tra các bước trước khi làm phiếu nhận định ban đầu (quyết định 179): phiếu đăng ký khám bệnh ngoại trú đã có, người bệnh đã ký, đã
/// gắn lượt tiếp nhận; phiếu bác sĩ thì thêm phiếu điều dưỡng đã ký. Chỉ để nhắc, không chặn lập hay ký phiếu nhận định.
/// </summary>
public sealed class AssessmentPriorSteps(
    IConsentFormRepository forms, IConsentTemplateRepository templates, IOutpatientAssessmentRepository assessments, ICurrentUser currentUser)
{
    /// <summary>Đọc một lần các phiếu của người bệnh, dùng cho mọi lượt tiếp nhận trong danh sách.</summary>
    /// <param name="mustAttach">Bệnh viện đang bật gắn lượt tiếp nhận.</param>
    public async Task<AssessmentPriorStepCheck> LoadAsync(
        Guid patientId, OutpatientAssessmentKind kind, IReadOnlyCollection<string> encounterNumbers, bool mustAttach, CancellationToken cancellationToken)
    {
        // Bệnh viện không dùng mẫu này nữa thì không nhắc.
        var template = (await templates.ListAsync(includeInactive: false, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(t => t.Code == DefaultConsentTemplates.OutpatientRegistrationCode);
        var registrations = template is null
            ? null
            : await forms.ListByTemplateAsync(patientId, template.Id, cancellationToken).ConfigureAwait(false);
        var nurseForms = kind == OutpatientAssessmentKind.Doctor && encounterNumbers.Count > 0
            ? await assessments.ListByEncountersAsync(patientId, OutpatientAssessmentKind.Nurse, encounterNumbers, cancellationToken).ConfigureAwait(false)
            : [];
        return new AssessmentPriorStepCheck(
            kind,
            registrations,
            nurseForms,
            mustAttach,
            id => currentUser.HasPermission(Permissions.ConsentsRead) && InScope(id),
            InScope);
    }

    private bool InScope(Guid departmentId) =>
        currentUser.HasPermission(Permissions.ScopeAllDepartments) || currentUser.DepartmentIds.Contains(departmentId);
}

public sealed class AssessmentPriorStepCheck(
    OutpatientAssessmentKind kind,
    IReadOnlyList<RegistrationFormRecord>? registrations,
    IReadOnlyList<OutpatientAssessment> nurseForms,
    bool mustAttach,
    Func<Guid, bool> canOpenForm,
    Func<Guid, bool> canOpenAssessment)
{
    /// <param name="at">Giờ tiếp nhận của lượt; phiếu nhận định không gắn lượt thì là lúc lập.</param>
    /// <param name="unattachedNurseForm">Phiếu điều dưỡng dùng để đối chiếu khi không gắn lượt.</param>
    public IReadOnlyList<AssessmentPriorStepDto> For(string? encounterNo, DateTimeOffset at, OutpatientAssessment? unattachedNurseForm = null)
    {
        List<AssessmentPriorStepDto> steps = [];
        if (registrations is not null && Registration(encounterNo, at) is { } registration)
        {
            steps.Add(registration);
        }

        if (kind == OutpatientAssessmentKind.Doctor)
        {
            var nurse = encounterNo is null
                ? unattachedNurseForm
                : nurseForms.FirstOrDefault(a => string.Equals(a.EncounterNo, encounterNo, StringComparison.OrdinalIgnoreCase));
            if (nurse is null)
            {
                steps.Add(new AssessmentPriorStepDto(AssessmentPriorStepIssue.NurseMissing, null, null));
            }
            else if (!nurse.IsCompleted)
            {
                steps.Add(new AssessmentPriorStepDto(
                    AssessmentPriorStepIssue.NurseUnsigned, canOpenAssessment(nurse.DepartmentId) ? nurse.Id : null, nurse.Number));
            }
        }

        return steps;
    }

    /// <summary>
    /// Phiếu đã gắn đúng lượt là đủ. Chưa có thì xét các phiếu chưa gắn lượt nào, lập trong ngày tiếp nhận hoặc ngày kế (khám qua đêm), lấy
    /// phiếu đi được xa nhất để nhắc đúng việc còn lại.
    /// </summary>
    private AssessmentPriorStepDto? Registration(string? encounterNo, DateTimeOffset at)
    {
        var day = new DateTimeOffset(at.ToOffset(ConsentFormService.VietnamOffset).Date, ConsentFormService.VietnamOffset);
        var sameVisit = registrations!.Where(f => f.CreatedAtUtc >= day && f.CreatedAtUtc < day.AddDays(2)).ToList();
        if (registrations!.Any(f => f.Status == ConsentFormStatus.Completed && encounterNo is not null
                && string.Equals(f.EncounterNo?.Trim(), encounterNo, StringComparison.OrdinalIgnoreCase))
            || sameVisit.Exists(f => f.Status == ConsentFormStatus.Completed
                && (f.EncounterNo is null ? !mustAttach : encounterNo is null)))
        {
            return null;
        }

        var best = sameVisit.Where(f => f.EncounterNo is null).MaxBy(Progress);
        return best is null
            ? new AssessmentPriorStepDto(AssessmentPriorStepIssue.RegistrationMissing, null, null)
            : new AssessmentPriorStepDto(
                Progress(best) switch
                {
                    2 => AssessmentPriorStepIssue.RegistrationNotAttached,
                    1 => AssessmentPriorStepIssue.RegistrationUnconfirmed,
                    _ => AssessmentPriorStepIssue.RegistrationUnsigned,
                },
                canOpenForm(best.DepartmentId) ? best.Id : null,
                best.FormNo);

        static int Progress(RegistrationFormRecord form) => form.Status == ConsentFormStatus.Completed ? 2 : form.PatientSigned ? 1 : 0;
    }
}
