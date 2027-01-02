using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Exports;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Auditing;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>
/// Đẩy PDF phiếu đã ký vào bệnh án trên HIS (quyết định 196: nhân viên chọn phiếu rồi bấm gửi), làm theo cách công cụ ghi file của HIS làm. Với từng phiếu: tra lượt tiếp nhận trên HIS theo số tiếp nhận và mã y tế, tải PDF lên dịch vụ lưu tệp của HIS lấy đường dẫn,
/// rồi ghi bản đính kèm vào đúng loại tài liệu và thư mục đã chọn cho mẫu phiếu. Người tạo bản đính kèm là nhân viên HIS đã liên kết với
/// tài khoản người gửi. Mỗi bản ký chỉ gửi một lần: trạng thái lưu trước khi gửi, lần thử lại hỏi HIS đã có mã đính kèm cũ chưa.
/// Mẫu có nơi lưu ở cây nội trú thì ghi vào bệnh án nội trú của lượt tiếp nhận, chỉ khi HIS đã có bệnh án đó (quyết định 205). PDF không
/// đóng watermark, không ký số. Việc phần mềm tự gửi (quyết định 206) ở <see cref="EmrQueueRunner"/>.
/// </summary>
public sealed class EmrFilingService(
    EmrFormAccess access,
    IPdfExportRepository consentRecords,
    IOutpatientAssessmentRepository assessmentRecords,
    IPatientRepository patients,
    IUserRepository users,
    IEmrGateway gateway,
    IEmrRepository emr,
    EmrSettingsService settings,
    HisAccountLinkService accounts,
    EmrSender sender,
    EmrQueueState queue,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    /// <summary>Số phiếu tối đa mỗi lần gọi gửi (giao diện chia lô để báo tiến độ và không quá thời gian chờ).</summary>
    public const int MaxBatch = 10;

    /// <summary>Số phiếu tối đa của mỗi loại trong một danh sách.</summary>
    public const int MaxItems = PdfExportService.MaxItems;

    public const int MaxDays = PdfExportService.MaxDays;

    internal static readonly Error SwitchedOff = Error.BusinessRule(
        "emr.disabled", "Chức năng đẩy PDF lên HIS đang tắt (Cấu hình hệ thống).");

    private static readonly Error NotLinked = Error.BusinessRule(
        "emr.account_not_linked", "Bạn chưa liên kết tài khoản HIS. Liên kết một lần rồi gửi lại.");

    private static readonly Error PdfUnavailable = Error.Conflict(
        "emr.pdf_unavailable", "Không đọc được PDF đã gửi hoặc file không khớp mã băm. Hãy báo quản trị hệ thống.");

    private Guid UserId => currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");

    /// <summary>Khoảng ngày của các bộ lọc: chưa chọn là hôm nay, tối đa <see cref="MaxDays"/> ngày.</summary>
    internal static Result<(DateOnly From, DateOnly To)> DaysOf(DateOnly? from, DateOnly? to, DateTimeOffset nowUtc)
    {
        var today = EmrSettingsService.VietnamDay(nowUtc);
        var (first, last) = (from ?? today, to ?? today);
        return last < first ? Error.ValidationField("to", "Đến ngày phải bằng hoặc sau từ ngày.")
            : last.DayNumber - first.DayNumber + 1 > MaxDays ? Error.ValidationField("from", $"Chọn tối đa {MaxDays} ngày.")
            : (first, last);
    }

    /// <summary>Phiếu đã ký hoàn tất trong khoảng ngày, trong phạm vi khoa của người dùng, kèm trạng thái trên HIS.</summary>
    public async Task<Result<EmrFormListDto>> ListAsync(EmrFormQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var days = DaysOf(query.From, query.To, clock.UtcNow);
        if (days.IsFailure)
        {
            return days.Error!;
        }

        var (from, to) = days.Value;
        var account = await accounts.GetAsync(cancellationToken).ConfigureAwait(false);
        if (gateway.Target is not { } target)
        {
            return new EmrFormListDto(null, false, null, account, from, to, [], false, MaxBatch);
        }

        var scope = access.ScopeOf(target, query.DepartmentId);
        var search = new PdfExportSearch(
            EmrSettingsService.StartOfDayUtc(from), EmrSettingsService.StartOfDayUtc(to.AddDays(1)), TemplateId: null, query.DepartmentId,
            Exported: null, scope.AllDepartments, scope.DepartmentIds, scope.UserId, MaxItems + 1, NotOnHis: query.Unsent ? target : null);
        var consents = scope.Consents ? await consentRecords.ListAsync(search, cancellationToken).ConfigureAwait(false) : [];
        var assessments = scope.Assessments
            ? await assessmentRecords.ListForExportAsync(search, cancellationToken).ConfigureAwait(false)
            : [];

        var places = (await emr.ListPlacesAsync(target, cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => (p.FormKind, p.TemplateCode));
        var auto = await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<EmrFormDto>();
        foreach (var (kind, records) in new[] { (EmrFormKind.ConsentForm, consents), (EmrFormKind.Assessment, assessments) })
        {
            var shown = records.Take(MaxItems).ToList();
            var ids = shown.Select(r => r.FormId).ToList();
            var submissions = (await emr.ListSubmissionsAsync(target, kind, ids, cancellationToken).ConfigureAwait(false)).ToLookup(s => s.FormId);
            var signers = await SignersAsync(target, kind, ids, auto, cancellationToken).ConfigureAwait(false);
            items.AddRange(shown.Select(r => ToItem(
                kind, r, places.GetValueOrDefault((kind, r.TemplateCode)), [.. submissions[r.FormId]], auto, signers.GetValueOrDefault(r.FormId))));
        }

        return new EmrFormListDto(
            target,
            await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false),
            queue.Describe(auto, clock.UtcNow),
            account,
            from,
            to,
            [.. items.OrderBy(i => i.CompletedAtUtc).ThenBy(i => i.FormNo, StringComparer.Ordinal)],
            consents.Count > MaxItems || assessments.Count > MaxItems,
            MaxBatch);
    }

    /// <summary>
    /// Phiếu đang ở đâu trên đường lên HIS, cho trang xem phiếu: ai xem được phiếu thì xem được. Chưa dùng chức năng, mẫu chưa chọn nơi lưu thì
    /// không nói gì, trừ khi phiếu đã có trên HIS.
    /// </summary>
    public async Task<Result<EmrFormStatusDto>> GetStatusAsync(EmrFormKey key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (await access.LoadAsync(key, cancellationToken).ConfigureAwait(false) is not { } form)
        {
            return Error.NotFound("emr.form_not_found", "Không tìm thấy phiếu.");
        }

        if (gateway.Target is not { } target)
        {
            return EmrFormStatusDto.Nothing;
        }

        var submissions = await emr.ListSubmissionsAsync(target, key.Kind, [key.FormId], cancellationToken).ConfigureAwait(false);
        var nothing = EmrFormStatusDto.Nothing with { EarlierVersionOnHis = submissions.Any(s => s.IsOnHis && s.SignedAtUtc != form.SignedAtUtc) };
        if (form.SignedAtUtc is not { } signedAt)
        {
            return nothing;
        }

        var place = await emr.GetPlaceAsync(target, key.Kind, form.TemplateCode, cancellationToken).ConfigureAwait(false);
        var current = submissions.FirstOrDefault(s => s.SignedAtUtc == signedAt);
        var inUse = place is not null && await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false);
        if (!inUse && current?.Status != EmrSubmissionStatus.Sent)
        {
            return nothing;
        }

        var patient = await patients.GetByIdAsync(form.PatientId, cancellationToken).ConfigureAwait(false);
        var auto = await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false);
        var signer = (await SignersAsync(target, key.Kind, [key.FormId], auto, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(key.FormId);
        var where = Locate(current, place, form.EncounterNo, patient?.PatientCode, form.HasPdf, signedAt, auto, signer);
        return nothing with
        {
            State = where.State,
            Note = where.Note,
            PlannedAtUtc = where.PlannedAtUtc,
            SentAtUtc = where.State == EmrFormState.Sent ? current!.SentAtUtc : null,
            SentByName = where.State == EmrFormState.Sent ? current!.StartedByName : null,
            Automatic = where.State == EmrFormState.Sent && current!.Automatic,
            CanLink = where.State == EmrFormState.AwaitingLink && signer!.UserId == UserId,
        };
    }

    /// <summary>Gửi một lô phiếu lên HIS, đứng tên người gửi; lô dừng khi gặp lỗi mà các phiếu sau chắc chắn cũng gặp.</summary>
    public async Task<Result<EmrSendResultDto>> SendAsync(SendEmrFormsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gateway.Target is not { } target)
        {
            return EmrSettingsService.NotConfigured;
        }

        if (!await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false))
        {
            return SwitchedOff;
        }

        var keys = request.Forms ?? [];
        if (BadBatch(keys) is { } error)
        {
            return error;
        }

        if (await emr.GetLinkAsync(target, UserId, cancellationToken).ConfigureAwait(false) is not { } link)
        {
            return NotLinked;
        }

        var person = await users.GetByIdAsync(UserId, cancellationToken).ConfigureAwait(false);
        if (person is null)
        {
            return Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
        }

        var order = new EmrSendOrder(
            target, UserId, person.FullName, link.EmployeeId, request.AllowExisting,
            Auto: await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false));
        var items = new List<EmrSendItemDto>();
        foreach (var key in keys)
        {
            if (await access.LoadAsync(key, cancellationToken).ConfigureAwait(false) is not { } form)
            {
                items.Add(NotFound(key));
                continue;
            }

            var step = await sender.SendAsync(form, order, cancellationToken).ConfigureAwait(false);
            items.Add(step.Item);
            if (step.OthersWillFail)
            {
                return new EmrSendResultDto(items, step.Item.Message);
            }
        }

        return new EmrSendResultDto(items, null);
    }

    /// <summary>
    /// Đánh dấu không gửi một lô phiếu, kèm lý do (HIS đã có file, người bệnh bỏ khám…). Phiếu đã thử ghi mà chưa rõ kết quả thì hỏi HIS trước, để
    /// không đánh dấu nhầm phiếu thật ra đã lên HIS.
    /// </summary>
    public async Task<Result<EmrSendResultDto>> SkipAsync(SkipEmrFormsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gateway.Target is not { } target)
        {
            return EmrSettingsService.NotConfigured;
        }

        if (!await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false))
        {
            return SwitchedOff;
        }

        var keys = request.Forms ?? [];
        if (BadBatch(keys) is { } error)
        {
            return error;
        }

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > SkipEmrFormsRequest.ReasonMaxLength)
        {
            return Error.ValidationField("reason", $"Ghi lý do không gửi, tối đa {SkipEmrFormsRequest.ReasonMaxLength} ký tự.");
        }

        if (await users.GetByIdAsync(UserId, cancellationToken).ConfigureAwait(false) is not { } person)
        {
            return Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
        }

        var items = new List<EmrSendItemDto>();
        foreach (var key in keys)
        {
            if (await access.LoadAsync(key, cancellationToken).ConfigureAwait(false) is not { } form)
            {
                items.Add(NotFound(key));
                continue;
            }

            var (outcome, message) = await SkipAsync(target, form, person, reason, cancellationToken).ConfigureAwait(false);
            items.Add(new EmrSendItemDto(key.Kind, key.FormId, form.FormNo, outcome, message));
            if (outcome == EmrSendOutcome.Failed)
            {
                return new EmrSendResultDto(items, message);
            }
        }

        return new EmrSendResultDto(items, null);
    }

    private async Task<(EmrSendOutcome Outcome, string Message)> SkipAsync(
        EmrTarget target, EmrSourceForm form, User person, string reason, CancellationToken cancellationToken)
    {
        if (form.SignedAtUtc is not { } signedAt)
        {
            return (EmrSendOutcome.NotReady, "Phiếu chưa ký hoàn tất nên phần mềm không gửi, không cần đánh dấu.");
        }

        var now = clock.UtcNow;
        var submission = await emr.GetSubmissionAsync(target, form.Key.Kind, form.Key.FormId, signedAt, cancellationToken).ConfigureAwait(false);
        if (submission?.Status == EmrSubmissionStatus.Sent)
        {
            return (EmrSendOutcome.AlreadySent, "Phiếu đã có trên HIS.");
        }

        if (submission is not null && submission.IsInProgress(now))
        {
            return (EmrSendOutcome.InProgress, "Phiếu đang được gửi.");
        }

        var attached = false;
        if (submission is not null && submission.IsUnconfirmed(now))
        {
            var check = await sender.ConfirmAsync(form, submission, cancellationToken).ConfigureAwait(false);
            if (check.Status == EmrCheckStatus.Unavailable)
            {
                return (EmrSendOutcome.Failed,
                    $"Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa{EmrReason.InBrackets(check.Reason)}, nên chưa đánh dấu.");
            }

            attached = check.Status == EmrCheckStatus.Attached;
        }

        if (!attached)
        {
            if (submission is null)
            {
                emr.Add(EmrSubmission.StartSkipped(target, form.Key.Kind, form.Key.FormId, signedAt, person.Id, person.FullName, reason, now));
            }
            else
            {
                submission.Skip(reason, now);
            }

            form.Audit(AuditActions.EmrFormSkipped, new { number = form.FormNo, reason });
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            unitOfWork.RejectChanges();
            return (EmrSendOutcome.InProgress, "Phiếu đang được gửi.");
        }

        return attached
            ? (EmrSendOutcome.AlreadySent, "Phiếu đã có trên HIS từ lần gửi trước.")
            : (EmrSendOutcome.Skipped, "Đã đánh dấu không gửi.");
    }

    /// <summary>Đúng bản PDF của một lần gửi, để đối chiếu với file trên HIS. Người xem phải xem được phiếu đó.</summary>
    public async Task<Result<ConsentPdfFile>> GetPdfAsync(Guid submissionId, CancellationToken cancellationToken)
    {
        var submission = await emr.GetSubmissionAsync(submissionId, cancellationToken).ConfigureAwait(false);
        if (submission?.PdfKey is not { } key
            || await access.LoadAsync(new EmrFormKey(submission.FormKind, submission.FormId), cancellationToken).ConfigureAwait(false) is not { } form)
        {
            return Error.NotFound("emr.submission_not_found", "Không tìm thấy lần gửi này.");
        }

        if (await sender.ReadPdfAsync(key, submission.PdfSha256, cancellationToken).ConfigureAwait(false) is not { } content)
        {
            return PdfUnavailable;
        }

        form.Audit(AuditActions.EmrPdfViewed, new { number = form.FormNo, attachmentId = submission.AttachmentId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ConsentPdfFile(content, submission.FileName ?? form.FormNo + ".pdf");
    }

    private static Error? BadBatch(IReadOnlyList<EmrFormKey> keys) =>
        keys.Count is 0 or > MaxBatch || keys.Distinct().Count() != keys.Count
            ? Error.ValidationField("forms", $"Chọn từ 1 đến {MaxBatch} phiếu, không trùng.")
            : null;

    private static EmrSendItemDto NotFound(EmrFormKey key) =>
        new(key.Kind, key.FormId, null, EmrSendOutcome.NotFound, "Không tìm thấy phiếu.");

    /// <summary>Người ký chỉ có ý nghĩa khi đang tự gửi.</summary>
    private async Task<Dictionary<Guid, EmrSigner>> SignersAsync(
        EmrTarget target, EmrFormKind kind, IReadOnlyCollection<Guid> formIds, EmrAutoSettings? auto, CancellationToken cancellationToken) =>
        auto is null
            ? []
            : (await emr.ListSignersAsync(target, kind, formIds, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.FormId);

    /// <summary>Phiếu đang ở đâu, vì sao, và bao giờ phần mềm tự gửi.</summary>
    private (EmrFormState State, string? Note, DateTimeOffset? PlannedAtUtc) Locate(
        EmrSubmission? current,
        EmrFilingPlace? place,
        string? encounterNo,
        string? patientCode,
        bool hasPdf,
        DateTimeOffset signedAtUtc,
        EmrAutoSettings? auto,
        EmrSigner? signer)
    {
        var now = clock.UtcNow;
        var missing = sender.MissingFor(place, !string.IsNullOrWhiteSpace(encounterNo), patientCode is not null, hasPdf);
        var sendsItself = auto?.Covers(place, signedAtUtc, now) == true;
        var state = new EmrFormFacts(
            current?.Status, current?.IsInProgress(now) == true, missing is null, sendsItself, signer?.Active == true, signer?.Linked == true).State;
        var note = state switch
        {
            EmrFormState.NotReady => missing,
            EmrFormState.Failed when current!.Error is null => "Lần gửi trước bị gián đoạn. Gửi lại sẽ kiểm tra trên HIS trước.",
            EmrFormState.Failed or EmrFormState.Skipped or EmrFormState.Waiting => current?.Error,
            EmrFormState.AwaitingLink => $"Chờ {signer!.Name} liên kết tài khoản HIS.",
            EmrFormState.Ready when auto is not null && place!.FolderInpatient => EmrSender.InpatientByHand,
            EmrFormState.Ready when sendsItself => "Tài khoản của người ký không còn sử dụng nên phải có người bấm gửi.",
            EmrFormState.Ready when patientCode is null => "Hồ sơ chưa có mã y tế, sẽ lấy từ HIS lúc gửi.",
            _ => null,
        };
        DateTimeOffset? planned = state == EmrFormState.Waiting
            ? new[] { current?.NextAttemptAtUtc ?? signedAtUtc.AddMinutes(auto!.WaitMinutes), queue.Stop?.NextTryAtUtc ?? DateTimeOffset.MinValue }.Max()
            : null;
        return (state, note, planned);
    }

    private EmrFormDto ToItem(
        EmrFormKind kind,
        PdfExportRecord record,
        EmrFilingPlace? place,
        IReadOnlyList<EmrSubmission> submissions,
        EmrAutoSettings? auto,
        EmrSigner? signer)
    {
        var current = submissions.FirstOrDefault(s => s.SignedAtUtc == record.CompletedAtUtc);
        var hasPdf = kind == EmrFormKind.Assessment || record.SignedPdfSha256 is not null;
        var (state, note, planned) = Locate(
            current, place, record.EncounterNo, record.PatientCode, hasPdf, record.CompletedAtUtc, auto, signer);

        // Đổi nơi lưu không chuyển phiếu đã lên HIS: phiếu đã gửi thì ghi chỗ file đang nằm.
        var (documentType, folder, inpatient) = state == EmrFormState.Sent
            ? (current!.DocumentTypeName, current.FolderName, current.FolderInpatient)
            : (place?.DocumentTypeName, place?.FolderName, place?.FolderInpatient);
        return new EmrFormDto(
            kind,
            record.FormId,
            record.FormNo,
            record.PatientName,
            record.PatientCode,
            record.TemplateCode,
            kind == EmrFormKind.Assessment ? OutpatientAssessmentDefinitions.NameOf(record.TemplateCode) : record.TemplateName,
            record.DepartmentName,
            record.CompletedAtUtc,
            record.EncounterNo,
            documentType,
            folder,
            inpatient,
            state,
            note,
            current?.PdfKey is null ? null : current.Id,
            state == EmrFormState.Sent ? current!.AttachmentId : null,
            current?.SentAtUtc,
            state == EmrFormState.Sent ? current!.StartedByName : null,
            submissions.Any(s => s.IsOnHis && s.SignedAtUtc != record.CompletedAtUtc),
            state == EmrFormState.Sent && current!.Automatic,
            planned);
    }
}
