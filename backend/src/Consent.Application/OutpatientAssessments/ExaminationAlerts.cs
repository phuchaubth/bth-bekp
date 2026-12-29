using System.Diagnostics;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Application.Chat;
using Consent.Application.ConsentForms;
using Consent.Application.Notifications;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Notifications;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Lượt đã có phiếu điều dưỡng, chưa có phiếu bác sĩ, chưa báo.</summary>
/// <param name="NurseUserId">Người lập phiếu điều dưỡng: tin nhắn đi từ người này để bác sĩ trả lời được.</param>
public sealed record WaitingExamination(string EncounterNo, Guid PatientId, string? Place, Guid NurseUserId);

public interface IExaminationAlertRepository
{
    /// <summary>Các lượt đang chờ có phiếu điều dưỡng lập từ <paramref name="sinceUtc"/>, mới lập trước.</summary>
    Task<IReadOnlyList<WaitingExamination>> ListWaitingAsync(DateTimeOffset sinceUtc, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<UnmatchedDoctorDto>> ListUnmatchedAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken);

    void Add(ExaminationAlert alert);
}

/// <param name="Waiting">Số lượt đã hỏi.</param>
/// <param name="ElapsedMs">Thời gian chờ HIS trả lời.</param>
/// <param name="Succeeded"><c>false</c>: HIS lỗi, chậm quá hạn hoặc chưa đặt câu truy vấn; lần sau cách xa hơn.</param>
public sealed record ExaminationAlertRun(DateTimeOffset AtUtc, int Waiting, long ElapsedMs, bool Succeeded);

/// <summary>Lần hỏi HIS gần nhất và số lần lỗi liên tiếp, giữ trong bộ nhớ: khởi động lại thì bắt đầu lại.</summary>
public sealed class ExaminationAlertState
{
    private static readonly TimeSpan AfterFirstFailure = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AfterMoreFailures = TimeSpan.FromMinutes(15);
    private int _failures;

    public ExaminationAlertRun? LastRun { get; private set; }

    /// <summary>Tới lúc hỏi HIS chưa; HIS lỗi, chậm thì giãn ra 5 phút, rồi 15 phút.</summary>
    public bool IsDue(DateTimeOffset nowUtc, int pollMinutes)
    {
        var wait = TimeSpan.FromMinutes(pollMinutes);
        var pause = _failures switch { 0 => wait, 1 => AfterFirstFailure, _ => AfterMoreFailures };
        return LastRun is not { } last || nowUtc - last.AtUtc >= (pause > wait ? pause : wait);
    }

    public void Record(ExaminationAlertRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        LastRun = run;
        _failures = run.Succeeded ? 0 : _failures + 1;
    }
}

/// <summary>
/// Báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181). Chỉ hỏi HIS về các lượt đang chờ phiếu bác sĩ, không đọc danh sách ca
/// khám; không còn lượt nào chờ thì không gọi HIS. Mỗi lượt báo một lần, tin không có tên hay mã người bệnh.
/// </summary>
public sealed class ExaminationAlerts(
    ExaminationAlertSettingsService settings,
    ExaminationAlertState state,
    IExaminationAlertRepository alerts,
    IExaminationSource source,
    ChatSettingsService chatSettings,
    IChatRepository chat,
    ChatStaffFinder staff,
    IUserRepository users,
    IRoleRepository roles,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    IClock clock,
    PushNotifier push)
{
    /// <summary>Quá hạn báo lâu hơn thế này thì thôi: vừa bật chức năng giữa buổi không nhắn dồn dập các ca đã qua.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(60);

    /// <summary>Số lượt nhiều nhất hỏi trong một lần chạy.</summary>
    public const int MaxWaiting = 500;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var config = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var local = now.ToOffset(ConsentFormService.VietnamOffset);
        var time = TimeOnly.FromDateTime(local.DateTime);
        if (!config.Enabled || !source.IsAvailable || !state.IsDue(now, config.PollMinutes)
            || time < ExaminationAlertSettingsService.ParseTime(config.Start) || time >= ExaminationAlertSettingsService.ParseTime(config.End)
            || !(await chatSettings.GetAsync(cancellationToken).ConfigureAwait(false)).Enabled)
        {
            return;
        }

        var today = new DateTimeOffset(local.Date, ConsentFormService.VietnamOffset);
        var waiting = await alerts.ListWaitingAsync(today, MaxWaiting, cancellationToken).ConfigureAwait(false);
        if (waiting.Count == 0)
        {
            return;
        }

        var found = new Dictionary<string, ExternalExamination>(StringComparer.Ordinal);
        var watch = Stopwatch.StartNew();
        var succeeded = true;
        foreach (var part in waiting.Select(w => w.EncounterNo).Chunk(IExaminationSource.MaxEncounters))
        {
            if (await source.FindAsync(part, cancellationToken).ConfigureAwait(false) is not { } items)
            {
                succeeded = false;
                break;
            }

            foreach (var item in items)
            {
                found[item.EncounterNo] = item;
            }
        }

        state.Record(new ExaminationAlertRun(now, waiting.Count, watch.ElapsedMilliseconds, succeeded));
        var wait = TimeSpan.FromMinutes(config.WaitMinutes);
        List<Exception> errors = [];
        foreach (var encounter in waiting)
        {
            if (!found.TryGetValue(encounter.EncounterNo, out var examination))
            {
                continue;
            }

            var startedAt = new DateTimeOffset(DateTime.SpecifyKind(examination.StartedAt, DateTimeKind.Unspecified), ConsentFormService.VietnamOffset);
            var late = now - startedAt - wait;
            if (late < TimeSpan.Zero)
            {
                continue;
            }

            try
            {
                await AlertAsync(encounter, examination, startedAt, late > GiveUpAfter, now, cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Một lượt lỗi không được làm các lượt khác không được báo; lần sau làm lại.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                errors.Add(ex);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(errors);
        }
    }

    private async Task AlertAsync(
        WaitingExamination encounter, ExternalExamination examination, DateTimeOffset startedAt, bool tooLate, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var doctor = tooLate ? null : await FindDoctorAsync(examination.DoctorCode, cancellationToken).ConfigureAwait(false);
        var outcome = tooLate ? ExaminationAlertOutcome.TooLate : doctor is null ? ExaminationAlertOutcome.NoDoctor : ExaminationAlertOutcome.Sent;
        var alert = ExaminationAlert.Create(
            encounter.EncounterNo, encounter.PatientId, startedAt, examination.DoctorCode, examination.DoctorName, doctor?.Id, outcome, now);

        // Người lập phiếu điều dưỡng cũng là bác sĩ khám thì không tự nhắn cho mình được: chỉ báo lên điện thoại.
        if (doctor is not null && doctor.Id != encounter.NurseUserId)
        {
            var place = string.IsNullOrWhiteSpace(encounter.Place) ? string.Empty : $", {encounter.Place}";
            var direct = await chat.GetOrCreateDirectAsync(encounter.NurseUserId, doctor.Id, now, cancellationToken).ConfigureAwait(false);
            await chat.AppendAsync(
                direct,
                encounter.NurseUserId,
                new ChatDraft(
                    alert.Id,
                    $"Tin tự động: lượt tiếp nhận {encounter.EncounterNo}{place}, khám lúc {startedAt:HH:mm}, chưa có phiếu nhận định của bác sĩ.",
                    null, true, false, ExaminationAlertId: alert.Id),
                now,
                cancellationToken).ConfigureAwait(false);
        }

        alerts.Add(alert);
        auditLogs.Add(AuditLog.Create(
            now, "Examination.Alerted", AuditActor.System, nameof(ExaminationAlert), alert.Id.ToString(),
            JsonSerializer.Serialize(new { outcome = outcome.ToString() })));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (doctor is not null)
        {
            push.Notify(
                doctor.Id,
                new PushPayload(
                    PushTopics.Chat, "Chưa có phiếu nhận định của bác sĩ", $"Lượt khám lúc {startedAt:HH:mm}. Bấm để xem.", "/?chat=1", $"examination-{alert.Id:N}"));
        }
    }

    private async Task<User?> FindDoctorAsync(string hisCode, CancellationToken cancellationToken)
    {
        if (User.NormalizeHisCode(hisCode) is not { } code || await users.GetByHisCodeAsync(code, cancellationToken).ConfigureAwait(false) is not { } user)
        {
            return null;
        }

        var permissions = PermissionResolver.Resolve(await roles.GetByIdsAsync([.. user.RoleIds], cancellationToken).ConfigureAwait(false));
        return permissions.Contains(Permissions.AssessmentsRecordDoctor)
            && (await staff.ReachableAsync([user.Id], new HashSet<Guid>(), cancellationToken).ConfigureAwait(false)).Count > 0
            ? user
            : null;
    }
}
