using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Chat;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Notifications;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Notifications;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Phiếu nhận định của điều dưỡng còn nháp, chưa nhắc.</summary>
/// <param name="Since">Lúc lập, hoặc lúc mở lại để sửa.</param>
public sealed record UnsignedNurseForm(Guid AssessmentId, string Number, Guid PatientId, Guid DepartmentId, Guid NurseUserId, DateTimeOffset Since);

/// <summary>Lượt có phiếu đăng ký khám bệnh đã ký xong, chưa có phiếu nhận định của điều dưỡng, chưa nhắc.</summary>
/// <param name="ConfirmedByUserId">Nhân viên ký hoàn tất phiếu đăng ký: tin nhắn đi từ người này để điều dưỡng hỏi lại được.</param>
public sealed record MissingNurseForm(
    string EncounterNo, Guid PatientId, Guid DepartmentId, string? Place, DateTimeOffset CompletedAt, Guid ConfirmedByUserId);

public interface INurseAssessmentAlertRepository
{
    /// <summary>Phiếu nháp lập (hoặc mở lại) sau <paramref name="after"/> và không sau <paramref name="until"/>.</summary>
    Task<IReadOnlyList<UnsignedNurseForm>> ListUnsignedAsync(DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Phiếu đăng ký khám bệnh hoàn tất sau <paramref name="after"/> và không sau <paramref name="until"/>.</summary>
    Task<IReadOnlyList<MissingNurseForm>> ListMissingAsync(
        string registrationTemplateCode, DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken);

    void Add(NurseAssessmentAlert alert);
}

/// <summary>
/// Nhắc điều dưỡng qua Trao đổi nội bộ (quyết định 184): phiếu nhận định đã lập mà chưa ký, lượt đã đăng ký khám mà chưa có phiếu. Chỉ đọc
/// dữ liệu của phần mềm, không hỏi HIS. Mỗi phiếu, mỗi lượt nhắc một lần, tin không có tên hay mã người bệnh.
/// </summary>
public sealed class NurseAssessmentAlerts(
    NurseAssessmentAlertSettingsService settings,
    INurseAssessmentAlertRepository alerts,
    ChatSettingsService chatSettings,
    ChatNotifier notifier,
    ChatStaffFinder staff,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    IClock clock,
    PushNotifier push)
{
    /// <summary>Quá hạn lâu hơn thế này thì thôi: vừa bật giữa buổi không nhắn dồn dập các ca đã qua.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(60);

    private static readonly IReadOnlySet<Guid> NoOne = new HashSet<Guid>();

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var config = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var time = TimeOnly.FromDateTime(now.ToOffset(ConsentFormService.VietnamOffset).DateTime);
        if ((!config.UnsignedEnabled && !config.MissingEnabled)
            || time < ExaminationAlertSettingsService.ParseTime(config.Start) || time >= ExaminationAlertSettingsService.ParseTime(config.End)
            || !(await chatSettings.GetAsync(cancellationToken).ConfigureAwait(false)).Enabled)
        {
            return;
        }

        List<Exception> errors = [];
        if (config.UnsignedEnabled)
        {
            var until = now.AddMinutes(-config.UnsignedMinutes);
            foreach (var form in await alerts.ListUnsignedAsync(until - GiveUpAfter, until, cancellationToken).ConfigureAwait(false))
            {
                await TryAsync(() => RemindToSignAsync(form, now, cancellationToken), errors).ConfigureAwait(false);
            }
        }

        if (config.MissingEnabled)
        {
            var until = now.AddMinutes(-config.MissingMinutes);
            var missing = await alerts.ListMissingAsync(
                DefaultConsentTemplates.OutpatientRegistrationCode, until - GiveUpAfter, until, cancellationToken).ConfigureAwait(false);
            foreach (var visit in missing.DistinctBy(m => m.EncounterNo, StringComparer.OrdinalIgnoreCase))
            {
                await TryAsync(() => RemindToRecordAsync(visit, config.MissingTo, now, cancellationToken), errors).ConfigureAwait(false);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(errors);
        }
    }

    private static async Task TryAsync(Func<Task> remind, List<Exception> errors)
    {
        try
        {
            await remind().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Một ca lỗi không được làm các ca khác không được nhắc; lần sau làm lại.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            errors.Add(exception);
        }
    }

    /// <summary>Báo người lập phiếu; tin đứng tên Trưởng khoa vì không tự nhắn cho mình được.</summary>
    private async Task RemindToSignAsync(UnsignedNurseForm form, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var nurse = await staff.ReachableAsync([form.NurseUserId], NoOne, cancellationToken).ConfigureAwait(false);
        var alert = NurseAssessmentAlert.ForUnsigned(form.PatientId, form.AssessmentId, nurse.Count, now);
        if (nurse.Count > 0)
        {
            var heads = await HeadsAsync(form.DepartmentId, form.NurseUserId, cancellationToken).ConfigureAwait(false);
            await SendAsync(
                alert,
                heads.Count > 0 ? heads[0].Id : form.NurseUserId,
                form.NurseUserId,
                $"Tin tự động: phiếu nhận định {form.Number} lập lúc {Local(form.Since)} chưa ký hoàn tất.",
                "Phiếu nhận định chưa ký",
                cancellationToken).ConfigureAwait(false);
        }

        await SaveAsync(alert, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task RemindToRecordAsync(MissingNurseForm visit, NurseAlertAudience audience, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var people = audience == NurseAlertAudience.Nurses
            ? await staff.ReachableAsync(
                await staff.WithPermissionAsync(Permissions.AssessmentsRecord, visit.DepartmentId, cancellationToken).ConfigureAwait(false),
                NoOne,
                cancellationToken).ConfigureAwait(false)
            : [];
        // Khoa chưa có ai lập được phiếu điều dưỡng thì Trưởng khoa cần biết.
        if (people.Count == 0)
        {
            people = await HeadsAsync(visit.DepartmentId, null, cancellationToken).ConfigureAwait(false);
        }

        var alert = NurseAssessmentAlert.ForMissing(visit.PatientId, visit.EncounterNo, people.Count, now);
        var place = string.IsNullOrWhiteSpace(visit.Place) ? string.Empty : $", {visit.Place}";
        foreach (var person in people)
        {
            await SendAsync(
                alert,
                visit.ConfirmedByUserId,
                person.Id,
                $"Tin tự động: lượt tiếp nhận {visit.EncounterNo}{place}, đăng ký khám xong lúc {Local(visit.CompletedAt)}, chưa có phiếu nhận định của điều dưỡng.",
                "Chưa có phiếu nhận định của điều dưỡng",
                cancellationToken).ConfigureAwait(false);
        }

        await SaveAsync(alert, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ChatPerson>> HeadsAsync(Guid departmentId, Guid? except, CancellationToken cancellationToken) =>
        await staff.ReachableAsync(
            await staff.HeadsAsync(new HashSet<Guid> { departmentId }, cancellationToken).ConfigureAwait(false),
            except is { } id ? new HashSet<Guid> { id } : NoOne,
            cancellationToken).ConfigureAwait(false);

    /// <summary>Người gửi cũng là người nhận thì không nhắn được: chỉ báo lên điện thoại.</summary>
    private async Task SendAsync(
        NurseAssessmentAlert alert, Guid fromUserId, Guid toUserId, string text, string title, CancellationToken cancellationToken)
    {
        if (fromUserId == toUserId)
        {
            push.Notify(
                toUserId,
                new PushPayload(PushTopics.Chat, title, "Bấm để xem danh sách phiếu nhận định.", "/nhan-dinh-ngoai-tru", $"nurse-assessment-{alert.Id:N}"));
            return;
        }

        await notifier.SendAsync(
            fromUserId,
            toUserId,
            new ChatDraft(NurseAssessmentAlert.MessageIdOf(alert.Id, toUserId), text, null, false, false, ExaminationAlertId: alert.Id),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task SaveAsync(NurseAssessmentAlert alert, DateTimeOffset now, CancellationToken cancellationToken)
    {
        alerts.Add(alert);
        auditLogs.Add(AuditLog.Create(
            now, "NurseAssessment.Alerted", AuditActor.System, nameof(NurseAssessmentAlert), alert.Id.ToString(),
            JsonSerializer.Serialize(new { kind = alert.Kind.ToString(), recipients = alert.Recipients })));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Local(DateTimeOffset value) =>
        value.ToOffset(ConsentFormService.VietnamOffset).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
