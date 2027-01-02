using System.Globalization;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Notifications;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Settings;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Notifications;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;
using Consent.Shared;

namespace Consent.Application.SigningTimes;

/// <summary>
/// Đề xuất thời gian ký (quyết định 176): nhân viên có quyền <see cref="Permissions.SigningTimePropose"/> đang đến lượt ký một phiếu đề xuất giờ ký kèm lý do; Trưởng khoa của khoa/phòng trên
/// phiếu (<see cref="Permissions.SigningTimeApproveDepartment"/>) rồi Phòng KHTH (<see cref="Permissions.SigningTimeApprovePlanning"/>)
/// duyệt; sau đó người đề xuất ký thì phiếu ghi giờ được duyệt (<see cref="ApprovedSigningTimes"/>). Người duyệt chỉ thấy số phiếu, loại
/// phiếu, không thấy thông tin người bệnh. Đề xuất, duyệt, không duyệt, rút đều ghi nhật ký.
/// </summary>
public sealed class SigningTimeService(
    ISigningTimeRepository requests,
    ConsentFormService consentForms,
    IConsentFormRepository forms,
    OutpatientAssessmentService assessmentService,
    IOutpatientAssessmentRepository assessments,
    IDepartmentRepository departments,
    IUserRepository users,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock,
    PushNotifier push,
    SigningTimeSettingsService settings,
    EncounterSettingsService encounterSettings,
    ISigningTimeChat chat,
    SigningOrderRules order)
{
    public const string PagePath = "/duyet-thoi-gian-ky";

    private const int MaxListed = 200;

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private static readonly Error NotFound = Error.NotFound("signing_times.not_found", "Không tìm thấy đề xuất thời gian ký.");

    private static readonly Error SubjectNotFound = Error.NotFound("signing_times.subject_not_found", "Không tìm thấy phiếu.");

    private static readonly Error NotYourTurn = Error.Conflict(
        "signing_times.not_your_turn", "Phiếu không chờ bạn ký nên chưa đề xuất được thời gian ký.");

    private static readonly Error NoApprovePermission = Error.Forbidden(
        "signing_times.forbidden", "Tài khoản không có quyền duyệt thời gian ký.");

    private static readonly Error NoProposePermission = Error.Forbidden(
        "signing_times.propose_forbidden", "Tài khoản không có quyền đề xuất thời gian ký.");

    private bool Proposes => currentUser.HasPermission(Permissions.SigningTimePropose);

    private bool ApprovesDepartment => currentUser.HasPermission(Permissions.SigningTimeApproveDepartment);

    private bool ApprovesPlanning => currentUser.HasPermission(Permissions.SigningTimeApprovePlanning);

    /// <summary>Danh sách của người duyệt: Phòng KHTH thấy mọi khoa/phòng, Trưởng khoa thấy khoa/phòng của mình.</summary>
    public async Task<Result<IReadOnlyList<SigningTimeDto>>> ListAsync(bool pending, CancellationToken cancellationToken)
    {
        if (!ApprovesDepartment && !ApprovesPlanning)
        {
            return NoApprovePermission;
        }

        var items = await requests
            .ListAsync(ApprovesPlanning ? null : currentUser.DepartmentIds, pending, MaxListed, cancellationToken)
            .ConfigureAwait(false);
        return Result.Success(await ToDtosAsync(items, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<SubjectSigningTimesDto>> GetForSubjectAsync(
        SigningTimeSubject subject, Guid subjectId, CancellationToken cancellationToken)
    {
        var located = await LocateAsync(subject, subjectId, cancellationToken).ConfigureAwait(false);
        if (located.IsFailure)
        {
            return located.Error!;
        }

        var items = await requests.ListBySubjectAsync(subjectId, cancellationToken).ConfigureAwait(false);
        var open = items.FirstOrDefault(r => r.IsOpen && r.RequestedByUserId == currentUser.UserId);
        if (located.Value is { } target && open?.StepKey != target.StepKey)
        {
            // Đề xuất cho bước người khác đã ký thay không còn liên quan đến lượt ký này.
            open = null;
        }

        var dtos = await ToDtosAsync(items, cancellationToken).ConfigureAwait(false);
        var limits = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var issue = await OrderIssueAsync(located.Value, cancellationToken).ConfigureAwait(false);
        return new SubjectSigningTimesDto(
            Proposes && located.Value is not null && open is null,
            located.Value is { } waiting ? EarliestProposal(waiting.EarliestAtUtc, limits.BackdateMinutes) : null,
            open is null ? null : dtos.First(d => d.Id == open.Id),
            dtos,
            limits.BackdateMinutes,
            located.Value is { } due && limits.LimitMinutes > 0 ? ToLimit(due, limits.LimitMinutes, open) : null,
            issue?.Text,
            issue?.Blocks == true);
    }

    public async Task<Result<SigningTimeDto>> CreateAsync(CreateSigningTimeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Proposes)
        {
            return NoProposePermission;
        }

        var located = await LocateAsync(request.Subject, request.SubjectId, cancellationToken).ConfigureAwait(false);
        if (located.IsFailure)
        {
            return located.Error!;
        }

        if (located.Value is not { } target || currentUser.UserId is not { } userId)
        {
            return NotYourTurn;
        }

        if (InvalidReason(request.Reason) is { } invalidReason)
        {
            return invalidReason;
        }

        if (SigningTimeRequest.ValidateTime(request.ProposedAt, target.EarliestAtUtc, clock.UtcNow) is { } invalidTime)
        {
            return Error.ValidationField("proposedAt", invalidTime);
        }

        var backdate = (await settings.GetAsync(cancellationToken).ConfigureAwait(false)).BackdateMinutes;
        if (SigningTimeRequest.ToMinute(request.ProposedAt) < EarliestProposal(target.EarliestAtUtc, backdate))
        {
            return Error.ValidationField("proposedAt", $"Thời gian ký chỉ được lùi tối đa {backdate} phút so với hiện tại.");
        }

        if (await requests.FindOpenAsync(target.SubjectId, userId, cancellationToken).ConfigureAwait(false) is { } open)
        {
            if (open.StepKey == target.StepKey)
            {
                return Error.Conflict("signing_times.already_open", "Bạn đã có đề xuất trên phiếu này. Rút đề xuất cũ rồi đề xuất lại.");
            }

            // Đề xuất cho bước mà người khác đã ký thay: không còn dùng được.
            open.Close(clock.UtcNow);
            AddAudit(AuditActions.SigningTimeClosed, open, new { number = open.SubjectNumber, cause = "subject_changed" });
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return NotYourTurn;
        }

        var created = SigningTimeRequest.Create(target, request.ProposedAt, request.Reason, userId, user.FullName, clock.UtcNow);
        requests.Add(created);
        AddAudit(AuditActions.SigningTimeRequested, created, new
        {
            number = created.SubjectNumber, step = created.StepLabel, proposedAtUtc = created.ProposedAtUtc, reason = created.Reason,
        });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        // Người đã nhận tin Trao đổi nội bộ thì điện thoại báo theo tin đó, không báo hai lần (quyết định 182).
        var told = await chat.NotifyApproversAsync(created, cancellationToken).ConfigureAwait(false);
        await push.NotifyAsync(
            [Permissions.SigningTimeApproveDepartment],
            r => r.DepartmentIds.Contains(created.DepartmentId) && !told.Contains(r.Id),
            WaitingPayload(created),
            cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(created, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Duyệt hoặc không duyệt bước đang chờ. Phiếu không còn chờ người đề xuất ký thì đề xuất được đóng lại.</summary>
    public async Task<Result<SigningTimeDto>> DecideAsync(Guid id, DecideSigningTimeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await requests.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (item is null || !Sees(item))
        {
            return ApprovesDepartment || ApprovesPlanning ? NotFound : NoApprovePermission;
        }

        if (!item.IsPending)
        {
            return Error.Conflict("signing_times.not_pending", "Đề xuất không còn chờ duyệt. Vui lòng tải lại.");
        }

        if (item.RequestedByUserId == currentUser.UserId)
        {
            return Error.Forbidden("signing_times.own_request", "Không tự duyệt đề xuất của mình.");
        }

        if (item.DepartmentDecidedByUserId == currentUser.UserId)
        {
            return Error.Forbidden("signing_times.same_approver", "Bạn đã duyệt bước Trưởng khoa; bước Phòng KHTH cần một người khác.");
        }

        if (!CanDecide(item))
        {
            return Error.Forbidden("signing_times.forbidden", item.Status == SigningTimeStatus.PendingDepartment
                ? "Đề xuất đang chờ Trưởng khoa của khoa/phòng trên phiếu duyệt."
                : "Đề xuất đang chờ Phòng KHTH duyệt.");
        }

        if (!request.Approve && InvalidReason(request.Reason) is { } invalidReason)
        {
            return invalidReason;
        }

        if (request.Approve && request.Reason?.Trim().Length > SigningTimeRequest.ReasonMaxLength)
        {
            return Error.ValidationField("reason", $"Ý kiến tối đa {SigningTimeRequest.ReasonMaxLength} ký tự.");
        }

        var user = currentUser.UserId is { } userId ? await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false) : null;
        if (user is null)
        {
            return NoApprovePermission;
        }

        if (request.Approve && !await StillWaitingAsync(item, cancellationToken).ConfigureAwait(false))
        {
            item.Close(clock.UtcNow);
            AddAudit(AuditActions.SigningTimeClosed, item, new { number = item.SubjectNumber, cause = "subject_changed" });
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Error.Conflict("signing_times.subject_changed", "Phiếu đã ký, đã hủy hoặc đã thay đổi nên đề xuất này được đóng lại.");
        }

        var step = item.Status == SigningTimeStatus.PendingDepartment ? "department" : "planning";
        if (request.Approve)
        {
            item.Approve(request.Reason, user.Id, user.FullName, clock.UtcNow);
        }
        else
        {
            item.Reject(request.Reason, user.Id, user.FullName, clock.UtcNow);
        }

        AddAudit(
            request.Approve ? AuditActions.SigningTimeApproved : AuditActions.SigningTimeRejected,
            item,
            new { number = item.SubjectNumber, step, proposedAtUtc = item.ProposedAtUtc, reason = item.RejectReason, note = step == "department" ? item.DepartmentNote : item.PlanningNote });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (item.Status == SigningTimeStatus.PendingPlanning)
        {
            var told = await chat.NotifyApproversAsync(item, cancellationToken).ConfigureAwait(false);
            await push.NotifyAsync(
                [Permissions.SigningTimeApprovePlanning],
                r => r.Id != item.RequestedByUserId && !told.Contains(r.Id),
                WaitingPayload(item),
                cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            push.Notify(item.RequestedByUserId, new PushPayload(
                PushTopics.Work,
                item.Status == SigningTimeStatus.Approved ? "Thời gian ký đã được duyệt" : "Thời gian ký không được duyệt",
                $"Phiếu {item.SubjectNumber}. Mở phần mềm để xem.",
                SubjectPath(item),
                $"signing-time-{item.Id}"));
        }

        return await ToDtoAsync(item, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người đề xuất rút đề xuất chưa dùng, sau đó ký được theo giờ hiện tại hoặc đề xuất lại.</summary>
    public async Task<Result<SigningTimeDto>> WithdrawAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await requests.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (item is null || item.RequestedByUserId != currentUser.UserId)
        {
            return NotFound;
        }

        if (!item.IsOpen)
        {
            return Error.Conflict("signing_times.not_pending", "Đề xuất đã kết thúc. Vui lòng tải lại.");
        }

        item.Close(clock.UtcNow);
        AddAudit(AuditActions.SigningTimeClosed, item, new { number = item.SubjectNumber, cause = "withdrawn" });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(item, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phần đang chờ người đăng nhập ký trên phiếu; <c>null</c> khi xem được phiếu nhưng chưa đến lượt.</summary>
    private async Task<Result<SigningTimeTarget?>> LocateAsync(
        SigningTimeSubject subject, Guid subjectId, CancellationToken cancellationToken)
    {
        if (subject == SigningTimeSubject.Assessment)
        {
            var loaded = await assessmentService.LoadAsync(subjectId, cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailure)
            {
                return loaded.Error!;
            }

            var assessment = loaded.Value;
            var doctor = assessment.Kind == OutpatientAssessmentKind.Doctor;
            return assessment.IsCompleted || !assessmentService.CanRecord(assessment.Kind)
                ? (SigningTimeTarget?)null
                : new SigningTimeTarget(
                    subject,
                    assessment.Id,
                    assessment.Number,
                    $"Phiếu nhận định ban đầu ngoại trú ({(doctor ? "bác sĩ" : "điều dưỡng")})",
                    null,
                    doctor ? "Bác sĩ thực hiện" : "Điều dưỡng thực hiện",
                    assessment.DepartmentId,
                    assessment.EarliestSigningAtUtc,
                    SigningLimitStart.Of(assessment.EncounterReceivedAt, assessment.CreatedAtUtc),
                    true);
        }

        // Token ký của người bệnh chỉ để ký phiếu; xem, đề xuất thời gian ký cần quyền xem phiếu như trang phiếu.
        if (subject != SigningTimeSubject.ConsentForm || !currentUser.HasPermission(Permissions.ConsentsRead)
            || await consentForms.LoadInScopeAsync(subjectId, cancellationToken).ConfigureAwait(false) is not { } form)
        {
            return SubjectNotFound;
        }

        var (template, version) = await consentForms.LoadTemplateAsync(form, cancellationToken).ConfigureAwait(false);
        var definition = ConsentTemplateService.ReadDefinition(version);
        var steps = await consentForms.BuildStepsAsync(form, definition, cancellationToken).ConfigureAwait(false);
        var actions = consentForms.BuildActions(form, template, steps, hasReplacement: false);
        var next = actions.CanConfirmStep ? steps.FirstOrDefault(s => s.IsNext) : null;
        return next is null && !actions.CanConfirm
            ? (SigningTimeTarget?)null
            : new SigningTimeTarget(
                subject,
                form.Id,
                form.FormNo,
                template.Name,
                next?.Key,
                next?.Label ?? definition.Signatures?.Hospital ?? "Xác nhận của bệnh viện",
                form.DepartmentId,
                form.EarliestStaffSigningAtUtc,
                SigningLimitStart.Of(null, form.CreatedAtUtc),
                next is not null || !await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Giờ sớm nhất đề xuất được: mốc của phiếu, và không lùi quá số phút quản trị đặt (0 là không giới hạn).</summary>
    private DateTimeOffset EarliestProposal(DateTimeOffset earliestAtUtc, int backdateMinutes)
    {
        var earliest = SigningTimeRequest.ToMinute(earliestAtUtc);
        var backdated = SigningTimeRequest.ToMinute(clock.UtcNow.AddMinutes(-backdateMinutes));
        return backdateMinutes > 0 && backdated > earliest ? backdated : earliest;
    }

    private SigningLimitDto ToLimit(SigningTimeTarget target, int minutes, SigningTimeRequest? open)
    {
        var overdue = ApprovedSigningTimes.IsOverdue(target.LimitStart, minutes, clock.UtcNow);
        return new SigningLimitDto(
            minutes,
            target.LimitStart.AtUtc,
            target.LimitStart.FromEncounter,
            target.LimitStart.AtUtc.AddMinutes(minutes),
            overdue,
            overdue && target.LimitStartIsFinal && open?.Status != SigningTimeStatus.Approved);
    }

    /// <summary>Phiếu nhận định ký lúc này là sai thứ tự thời gian (quyết định 185), kể cả khi đã được duyệt. Phiếu đăng ký thì lúc chọn lượt tiếp nhận để ký mới biết.</summary>
    private async Task<SigningOrderIssue?> OrderIssueAsync(SigningTimeTarget? target, CancellationToken cancellationToken) =>
        target is { Subject: SigningTimeSubject.Assessment }
        && await assessments.GetAsync(target.SubjectId, cancellationToken).ConfigureAwait(false) is { } assessment
            ? await order.AssessmentAsync(assessment, cancellationToken).ConfigureAwait(false)
            : null;

    private async Task<bool> StillWaitingAsync(SigningTimeRequest item, CancellationToken cancellationToken)
    {
        if (item.Subject == SigningTimeSubject.Assessment)
        {
            var assessment = await assessments.GetAsync(item.SubjectId, cancellationToken).ConfigureAwait(false);
            return assessment is { IsCompleted: false } && InTime(assessment.EarliestSigningAtUtc);
        }

        var form = await forms.GetByIdAsync(item.SubjectId, cancellationToken).ConfigureAwait(false);
        return form is { CanComplete: true }
            && (item.StepKey is null || form.StepSignatures.All(s => s.StepKey != item.StepKey))
            && InTime(form.EarliestStaffSigningAtUtc);

        bool InTime(DateTimeOffset earliest) => SigningTimeRequest.ValidateTime(item.ProposedAtUtc, earliest, clock.UtcNow) is null;
    }

    private bool Sees(SigningTimeRequest item) =>
        ApprovesPlanning || (ApprovesDepartment && currentUser.DepartmentIds.Contains(item.DepartmentId));

    private bool CanDecide(SigningTimeRequest item) =>
        item.RequestedByUserId != currentUser.UserId
        && item.DepartmentDecidedByUserId != currentUser.UserId
        && item.Status switch
        {
            SigningTimeStatus.PendingDepartment => ApprovesDepartment && currentUser.DepartmentIds.Contains(item.DepartmentId),
            SigningTimeStatus.PendingPlanning => ApprovesPlanning,
            _ => false,
        };

    private static Error? InvalidReason(string? reason) =>
        (reason ?? string.Empty).Trim().Length is < SigningTimeRequest.ReasonMinLength or > SigningTimeRequest.ReasonMaxLength
            ? Error.ValidationField(
                "reason", $"Lý do từ {SigningTimeRequest.ReasonMinLength} đến {SigningTimeRequest.ReasonMaxLength} ký tự.")
            : null;

    private static PushPayload WaitingPayload(SigningTimeRequest item) => new(
        PushTopics.Work, "Thời gian ký chờ duyệt", $"{item.RequestedByName} đề xuất, phiếu {item.SubjectNumber}.", PagePath, $"signing-time-{item.Id}");

    private static string SubjectPath(SigningTimeRequest item) =>
        item.Subject == SigningTimeSubject.Assessment ? $"/nhan-dinh-ngoai-tru/{item.SubjectId}" : $"/phieu-dong-thuan/{item.SubjectId}";

    private async Task<SigningTimeDto> ToDtoAsync(SigningTimeRequest item, CancellationToken cancellationToken) =>
        (await ToDtosAsync([item], cancellationToken).ConfigureAwait(false))[0];

    private async Task<IReadOnlyList<SigningTimeDto>> ToDtosAsync(
        IReadOnlyList<SigningTimeRequest> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var names = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        return [.. items.Select(r => new SigningTimeDto(
            r.Id,
            r.Subject,
            r.SubjectId,
            r.SubjectNumber,
            r.SubjectTitle,
            r.StepLabel,
            names.GetValueOrDefault(r.DepartmentId, string.Empty),
            r.RequestedByName,
            r.RequestedAtUtc,
            r.ProposedAtUtc,
            r.EarliestAtUtc,
            r.Reason,
            r.Status,
            r.DepartmentDecidedByName,
            r.DepartmentDecidedAtUtc,
            r.DepartmentNote,
            r.PlanningDecidedByName,
            r.PlanningDecidedAtUtc,
            r.PlanningNote,
            r.RejectReason,
            r.UsedAtUtc,
            CanDecide(r),
            r.IsOpen && r.RequestedByUserId == currentUser.UserId))];
    }

    private void AddAudit(string action, SigningTimeRequest item, object detail) =>
        auditLogs.Add(AuditLog.Create(
            clock.UtcNow,
            action,
            new AuditActor(
                currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId),
            nameof(SigningTimeRequest),
            item.Id.ToString("D", CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(detail, AuditJson)));
}
