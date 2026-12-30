using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;

namespace Consent.Application.SigningTimes;

/// <summary>
/// Thứ tự thời gian của các phiếu ngoại trú (quyết định 185): người bệnh ký phiếu đăng ký khám bệnh trước giờ tiếp nhận; điều dưỡng ký
/// phiếu nhận định trước giờ khám và trước phiếu của bác sĩ; bác sĩ ký phiếu nhận định trước giờ khám. Sai thứ tự thì phải được duyệt thời
/// gian ký mới ký được. Mỗi quy định bật riêng, mặc định tắt. Không biết giờ khám (HIS lỗi, chưa cấu hình) thì không chặn.
/// </summary>
public sealed class SigningOrderRules(
    SigningTimeSettingsService settings, IExaminationSource examinations, IOutpatientAssessmentRepository assessments, IClock clock)
{
    /// <summary>Phần sai thứ tự của phiếu đăng ký khám bệnh; <c>null</c> khi đúng, không áp dụng hoặc HIS chỉ trả ngày tiếp nhận.</summary>
    public async Task<string?> RegistrationAsync(
        ConsentForm form, string templateCode, DateTimeOffset? receivedAt, CancellationToken cancellationToken)
    {
        if (templateCode != DefaultConsentTemplates.OutpatientRegistrationCode || form.PatientSignature is not { } signature
            || receivedAt is not { } received || received.ToOffset(ConsentFormService.VietnamOffset).TimeOfDay == TimeSpan.Zero
            || !(await settings.GetAsync(cancellationToken).ConfigureAwait(false)).RegistrationBeforeReception)
        {
            return null;
        }

        return After(signature.SignedAtUtc, received)
            ? $"Người bệnh ký phiếu đăng ký lúc {Text(signature.SignedAtUtc)}, sau giờ tiếp nhận {Text(received)}"
            : null;
    }

    /// <summary>Phần sai thứ tự nếu ký phiếu nhận định lúc này.</summary>
    public async Task<string?> AssessmentAsync(OutpatientAssessment assessment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        var config = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var nurse = assessment.Kind == OutpatientAssessmentKind.Nurse;
        if (assessment.EncounterNo is not { } encounterNo || !(nurse ? config.NurseBeforeExamination : config.DoctorBeforeExamination))
        {
            return null;
        }

        var now = clock.UtcNow;
        if (nurse)
        {
            var doctor = (await assessments.ListByEncountersAsync(assessment.PatientId, OutpatientAssessmentKind.Doctor, [encounterNo], cancellationToken).ConfigureAwait(false))
                .FirstOrDefault();
            if (doctor is { CompletedAtUtc: { } completed } && After(now, doctor.ApprovedSigningAtUtc ?? completed))
            {
                return $"Bác sĩ đã ký phiếu nhận định {doctor.Number} lúc {Text(doctor.ApprovedSigningAtUtc ?? completed)}";
            }
        }

        if (!examinations.IsAvailable
            || await examinations.FindAsync([encounterNo], cancellationToken).ConfigureAwait(false) is not { } found
            || found.FirstOrDefault(e => string.Equals(e.EncounterNo, encounterNo, StringComparison.OrdinalIgnoreCase)) is not { } examination)
        {
            return null;
        }

        var startedAt = new DateTimeOffset(DateTime.SpecifyKind(examination.StartedAt, DateTimeKind.Unspecified), ConsentFormService.VietnamOffset);
        return startedAt.TimeOfDay != TimeSpan.Zero && After(now, startedAt) ? $"Lượt này đã bắt đầu khám lúc {Text(startedAt)}" : null;
    }

    /// <summary>So theo phút: HIS chỉ ghi đến phút.</summary>
    private static bool After(DateTimeOffset value, DateTimeOffset milestone) =>
        SigningTimeRequest.ToMinute(value) > SigningTimeRequest.ToMinute(milestone);

    private static string Text(DateTimeOffset value) =>
        value.ToOffset(ConsentFormService.VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
}
