using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.Emr;

/// <summary>Đưa phiếu của hai loại về dạng chung để gửi lên HIS.</summary>
public sealed class EmrFormReader(
    IConsentTemplateRepository templates,
    IConsentPdfRenderer pdfRenderer,
    IConsentFormRepository forms,
    IOutpatientAssessmentRepository assessments,
    ConsentFormService formService,
    OutpatientAssessmentService assessmentService)
{
    /// <summary>Đọc thẳng, không xét quyền và khoa: chỉ dùng cho việc phần mềm tự làm (quyết định 206), không có ai đăng nhập.</summary>
    internal async Task<EmrSourceForm?> LoadAsync(EmrFormKey key, CancellationToken cancellationToken)
    {
        if (key.Kind == EmrFormKind.Assessment)
        {
            return await assessments.GetAsync(key.FormId, cancellationToken).ConfigureAwait(false) is { } assessment ? Read(assessment) : null;
        }

        return await forms.GetByIdAsync(key.FormId, cancellationToken).ConfigureAwait(false) is { } form
            ? await ReadAsync(form, cancellationToken).ConfigureAwait(false)
            : null;
    }

    internal async Task<EmrSourceForm> ReadAsync(ConsentForm form, CancellationToken cancellationToken)
    {
        var template = await templates.GetByIdAsync(form.TemplateId, cancellationToken).ConfigureAwait(false);
        return new EmrSourceForm(
            new EmrFormKey(EmrFormKind.ConsentForm, form.Id),
            form.FormNo,
            form.PatientId,
            template?.Code ?? string.Empty,
            template?.Name ?? string.Empty,
            form.EncounterNo,
            form.Status == ConsentFormStatus.Completed ? form.CompletedAtUtc : null,
            RenderAsync: null,
            (action, details) => formService.AddAudit(action, form.Id, JsonSerializer.Serialize(details)))
        {
            SignedPdfKey = form.SignedPdfKey,
            SignedPdfSha256 = form.SignedPdfSha256,
            SignerUserId = form.HospitalSignature?.UserId,
        };
    }

    internal EmrSourceForm Read(OutpatientAssessment assessment)
    {
        var code = OutpatientAssessmentDefinitions.CodeOf(assessment.Kind);
        return new EmrSourceForm(
            new EmrFormKey(EmrFormKind.Assessment, assessment.Id),
            assessment.Number,
            assessment.PatientId,
            code,
            OutpatientAssessmentDefinitions.NameOf(code),
            assessment.EncounterNo,
            assessment.IsCompleted ? assessment.CompletedAtUtc : null,
            // PDF phiếu nhận định không lưu trên máy chủ: dựng lúc gửi rồi lưu lại đúng bản đã gửi.
            async token => pdfRenderer.Render(await assessmentService.BuildPdfDocumentAsync(assessment, token).ConfigureAwait(false)),
            (action, details) => assessmentService.AddAudit(action, assessment.Id, details))
        {
            SignerUserId = assessment.CompletedByUserId,
        };
    }
}
