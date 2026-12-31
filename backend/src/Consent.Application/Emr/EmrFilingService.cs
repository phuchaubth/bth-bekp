using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Exports;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>
/// Đẩy PDF phiếu đã ký vào bệnh án trên HIS (quyết định 196, đợt 1: nhân viên chọn phiếu rồi bấm gửi), làm theo cách công cụ ghi file của
/// HIS làm. Với từng phiếu: tra lượt tiếp nhận trên HIS theo số tiếp nhận và mã y tế, tải PDF lên dịch vụ lưu tệp của HIS lấy đường dẫn,
/// rồi ghi bản đính kèm vào đúng loại tài liệu và thư mục đã chọn cho mẫu phiếu. Người tạo bản đính kèm là nhân viên HIS đã liên kết với
/// tài khoản người gửi. Mỗi bản ký chỉ gửi một lần: trạng thái lưu trước khi gửi, lần thử lại hỏi HIS đã có mã đính kèm cũ chưa.
/// Mẫu có nơi lưu ở cây nội trú thì ghi vào bệnh án nội trú của lượt tiếp nhận, chỉ khi HIS đã có bệnh án đó (quyết định 205). PDF không
/// đóng watermark, không ký số.
/// </summary>
public sealed class EmrFilingService(
    ConsentFormService formService,
    ConsentEncounterService encounters,
    OutpatientAssessmentService assessmentService,
    IPdfExportRepository consentRecords,
    IOutpatientAssessmentRepository assessmentRecords,
    IPatientRepository patients,
    IUserRepository users,
    IConsentTemplateRepository templates,
    IDocumentStore documents,
    IConsentPdfRenderer pdfRenderer,
    IEmrGateway gateway,
    IEmrRepository emr,
    EmrSettingsService settings,
    HisAccountLinkService accounts,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    /// <summary>Số phiếu tối đa mỗi lần gọi gửi (giao diện chia lô để báo tiến độ và không quá thời gian chờ).</summary>
    public const int MaxBatch = 10;

    /// <summary>Số phiếu tối đa của mỗi loại trong một danh sách.</summary>
    public const int MaxItems = PdfExportService.MaxItems;

    public const int MaxDays = PdfExportService.MaxDays;

    private static readonly Error SwitchedOff = Error.BusinessRule(
        "emr.disabled", "Chức năng đẩy PDF lên HIS đang tắt (Cấu hình hệ thống).");

    private static readonly Error NotLinked = Error.BusinessRule(
        "emr.account_not_linked", "Bạn chưa liên kết tài khoản HIS. Liên kết một lần rồi gửi lại.");

    private static readonly Error PdfUnavailable = Error.Conflict(
        "emr.pdf_unavailable", "Không đọc được PDF đã gửi hoặc file không khớp mã băm. Hãy báo quản trị hệ thống.");

    private Guid UserId => currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");

    private bool CanReadConsents => currentUser.HasPermission(Permissions.ConsentsRead);

    private bool ScopeAll => currentUser.HasPermission(Permissions.ScopeAllDepartments);

    /// <summary>Phiếu đã ký hoàn tất trong khoảng ngày, trong phạm vi khoa của người dùng, kèm trạng thái trên HIS.</summary>
    public async Task<Result<EmrFormListDto>> ListAsync(EmrFormQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var today = DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);
        var from = query.From ?? today;
        var to = query.To ?? today;
        if (to < from)
        {
            return Error.ValidationField("to", "Đến ngày phải bằng hoặc sau từ ngày.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            return Error.ValidationField("from", $"Chọn tối đa {MaxDays} ngày.");
        }

        var account = await accounts.GetAsync(cancellationToken).ConfigureAwait(false);
        if (gateway.Target is not { } target)
        {
            return new EmrFormListDto(null, false, account, from, to, [], false, MaxBatch);
        }

        var search = new PdfExportSearch(
            StartOfDayUtc(from), StartOfDayUtc(to.AddDays(1)), TemplateId: null, query.DepartmentId, Exported: null,
            ScopeAll, currentUser.DepartmentIds, currentUser.UserId, MaxItems + 1);
        var consents = CanReadConsents ? await consentRecords.ListAsync(search, cancellationToken).ConfigureAwait(false) : [];
        var assessments = assessmentService.CanRead
            ? await assessmentRecords.ListForExportAsync(search, cancellationToken).ConfigureAwait(false)
            : [];

        var places = (await emr.ListPlacesAsync(target, cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => (p.FormKind, p.TemplateCode));
        var items = new List<EmrFormDto>();
        foreach (var (kind, records) in new[] { (EmrFormKind.ConsentForm, consents), (EmrFormKind.Assessment, assessments) })
        {
            var shown = records.Take(MaxItems).ToList();
            var submissions = (await emr.ListSubmissionsAsync(target, kind, [.. shown.Select(r => r.FormId)], cancellationToken).ConfigureAwait(false))
                .ToLookup(s => s.FormId);
            items.AddRange(shown.Select(r => ToItem(
                kind, r, places.GetValueOrDefault((kind, r.TemplateCode)), [.. submissions[r.FormId]])));
        }

        return new EmrFormListDto(
            target,
            await settings.IsActiveAsync(cancellationToken).ConfigureAwait(false),
            account,
            from,
            to,
            [.. items.OrderBy(i => i.CompletedAtUtc).ThenBy(i => i.FormNo, StringComparer.Ordinal)],
            consents.Count > MaxItems || assessments.Count > MaxItems,
            MaxBatch);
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
        if (keys.Count is 0 or > MaxBatch || keys.Distinct().Count() != keys.Count)
        {
            return Error.ValidationField("forms", $"Chọn từ 1 đến {MaxBatch} phiếu, không trùng.");
        }

        if (await emr.GetLinkAsync(target, UserId, cancellationToken).ConfigureAwait(false) is not { } link)
        {
            return NotLinked;
        }

        var sender = await users.GetByIdAsync(UserId, cancellationToken).ConfigureAwait(false);
        if (sender is null)
        {
            return Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
        }

        var batch = new Batch(target, link.EmployeeId, sender.FullName, request.AllowExisting);
        var items = new List<EmrSendItemDto>();
        foreach (var key in keys)
        {
            items.Add(await SendOneAsync(key, batch, cancellationToken).ConfigureAwait(false));
            if (batch.StoppedReason is not null)
            {
                break;
            }
        }

        return new EmrSendResultDto(items, batch.StoppedReason);
    }

    /// <summary>Đúng bản PDF của một lần gửi, để đối chiếu với file trên HIS. Người xem phải xem được phiếu đó.</summary>
    public async Task<Result<ConsentPdfFile>> GetPdfAsync(Guid submissionId, CancellationToken cancellationToken)
    {
        var submission = await emr.GetSubmissionAsync(submissionId, cancellationToken).ConfigureAwait(false);
        if (submission?.PdfKey is not { } key
            || await LoadAsync(new EmrFormKey(submission.FormKind, submission.FormId), cancellationToken).ConfigureAwait(false) is not { } form)
        {
            return Error.NotFound("emr.submission_not_found", "Không tìm thấy lần gửi này.");
        }

        if (await ReadPdfAsync(key, submission.PdfSha256, cancellationToken).ConfigureAwait(false) is not { } content)
        {
            return PdfUnavailable;
        }

        form.Audit(AuditActions.EmrPdfViewed, new { number = form.FormNo, attachmentId = submission.AttachmentId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ConsentPdfFile(content, submission.FileName ?? form.FormNo + ".pdf");
    }

    /// <summary>
    /// Tên tệp gửi lên: số tiếp nhận (bệnh án nội trú thì số bệnh án) - mã y tế - số phiếu (phần đầu như quy ước tên tệp của công cụ ghi file
    /// của HIS). Chỉ giữ chữ, số không dấu, dấu chấm, gạch ngang; ký tự khác đổi thành gạch dưới.
    /// </summary>
    public static string FileNameOf(string recordNo, string patientCode, string formNo) =>
        $"{Safe(recordNo)}-{Safe(patientCode)}-{Safe(formNo)}.pdf";

    private static string Safe(string value) =>
        string.Concat(value.Trim().Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_'));

    private EmrFormDto ToItem(EmrFormKind kind, PdfExportRecord record, EmrFilingPlace? place, IReadOnlyList<EmrSubmission> submissions)
    {
        var current = submissions.FirstOrDefault(s => s.SignedAtUtc == record.CompletedAtUtc);
        var hasPdf = kind == EmrFormKind.Assessment || record.SignedPdfSha256 is not null;
        var missing = MissingFor(place, record.EncounterNo, record.PatientCode, hasPdf);
        var (state, note) = current switch
        {
            { Status: EmrSubmissionStatus.Sent } => (EmrFormState.Sent, (string?)null),
            not null when current.IsInProgress(clock.UtcNow) => (EmrFormState.Sending, null),
            _ when missing is not null => (EmrFormState.NotReady, missing),
            { Status: EmrSubmissionStatus.Failed } => (EmrFormState.Failed, current.Error),
            not null => (EmrFormState.Failed, "Lần gửi trước bị gián đoạn. Gửi lại sẽ kiểm tra trên HIS trước."),
            _ => (EmrFormState.Ready, record.PatientCode is null ? "Hồ sơ chưa có mã y tế, sẽ lấy từ HIS lúc gửi." : null),
        };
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
            submissions.Any(s => s.Status == EmrSubmissionStatus.Sent && s.SignedAtUtc != record.CompletedAtUtc));
    }

    /// <summary>Phiếu còn thiếu gì nên chưa gửi được; <c>null</c> khi đủ. Thiếu mã y tế thì vẫn gửi được nếu lấy được từ HIS lúc gửi.</summary>
    private string? MissingFor(EmrFilingPlace? place, string? encounterNo, string? patientCode, bool hasPdf) =>
        place is null ? "Mẫu phiếu chưa chọn nơi lưu trên HIS (Mẫu phiếu → Nơi lưu trên HIS)."
        : EmrPlaceService.WrongTree(place.FormKind, place.TemplateCode, place.FolderInpatient) is { } tree
            ? $"Mẫu phiếu này phải nằm ở cây {tree}, cần chọn lại nơi lưu (Mẫu phiếu → Nơi lưu trên HIS)."
        : place.FolderInpatient && gateway.InpatientProblem is not null ? "Máy chủ chưa cấu hình ghi vào bệnh án nội trú, báo Phòng CNTT."
        : string.IsNullOrWhiteSpace(encounterNo) ? "Phiếu chưa gắn lượt tiếp nhận."
        : string.IsNullOrWhiteSpace(patientCode) && !encounters.CanLookUpHis ? "Hồ sơ người bệnh chưa có mã y tế."
        : !hasPdf ? "Phiếu chưa có PDF đã ký."
        : null;

    private async Task<SourceForm?> LoadAsync(EmrFormKey key, CancellationToken cancellationToken)
    {
        if (key.Kind == EmrFormKind.Assessment)
        {
            if (!assessmentService.CanRead)
            {
                return null;
            }

            var loaded = await assessmentService.LoadAsync(key.FormId, cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailure)
            {
                return null;
            }

            var assessment = loaded.Value;
            var code = OutpatientAssessmentDefinitions.CodeOf(assessment.Kind);
            return new SourceForm(
                key,
                assessment.Number,
                assessment.PatientId,
                code,
                OutpatientAssessmentDefinitions.NameOf(code),
                assessment.EncounterNo,
                assessment.IsCompleted ? assessment.CompletedAtUtc : null,
                // PDF phiếu nhận định không lưu trên máy chủ: dựng lúc gửi rồi lưu lại đúng bản đã gửi.
                async token => pdfRenderer.Render(await assessmentService.BuildPdfDocumentAsync(assessment, token).ConfigureAwait(false)),
                (action, details) => assessmentService.AddAudit(action, assessment.Id, details));
        }

        var form = CanReadConsents ? await formService.LoadInScopeAsync(key.FormId, cancellationToken).ConfigureAwait(false) : null;
        if (form is null)
        {
            return null;
        }

        var template = await templates.GetByIdAsync(form.TemplateId, cancellationToken).ConfigureAwait(false);
        return new SourceForm(
            key,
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
        };
    }

    private async Task<EmrSendItemDto> SendOneAsync(EmrFormKey key, Batch batch, CancellationToken cancellationToken)
    {
        if (await LoadAsync(key, cancellationToken).ConfigureAwait(false) is not { } form)
        {
            return new EmrSendItemDto(key.Kind, key.FormId, null, EmrSendOutcome.NotFound, "Không tìm thấy phiếu.");
        }

        EmrSendItemDto Item(EmrSendOutcome outcome, string message) => new(key.Kind, key.FormId, form.FormNo, outcome, message);

        if (form.SignedAtUtc is not { } signedAt)
        {
            return Item(EmrSendOutcome.NotReady, "Chỉ gửi phiếu đã ký hoàn tất (phiếu đã thu hồi hoặc đang mở lại không gửi).");
        }

        var place = await emr.GetPlaceAsync(batch.Target, key.Kind, form.TemplateCode, cancellationToken).ConfigureAwait(false);
        var patient = await patients.GetByIdAsync(form.PatientId, cancellationToken).ConfigureAwait(false);
        if (MissingFor(place, form.EncounterNo, patient?.PatientCode, form.RenderAsync is not null || form.SignedPdfKey is not null)
            is { } missing)
        {
            return Item(EmrSendOutcome.NotReady, missing);
        }

        if (patient!.PatientCode is null)
        {
            var fill = await encounters.FillPatientCodeFromHisAsync(patient.Id, cancellationToken).ConfigureAwait(false);
            patient = await patients.GetByIdAsync(form.PatientId, cancellationToken).ConfigureAwait(false);
            if (patient?.PatientCode is null)
            {
                return Item(EmrSendOutcome.NotReady, fill == PatientCodeFill.Unavailable
                    ? "Hồ sơ người bệnh chưa có mã y tế và HIS không trả lời khi tra mã."
                    : "Hồ sơ người bệnh chưa có mã y tế và không lấy được từ HIS. Hãy kiểm tra hồ sơ người bệnh.");
            }
        }

        var now = clock.UtcNow;
        var submission = await emr.GetSubmissionAsync(batch.Target, key.Kind, key.FormId, signedAt, cancellationToken).ConfigureAwait(false);
        if (submission?.Status == EmrSubmissionStatus.Sent)
        {
            return Item(EmrSendOutcome.AlreadySent, "Đã có trên HIS từ trước.");
        }

        if (submission is not null && submission.IsInProgress(now))
        {
            return Item(EmrSendOutcome.InProgress, "Phiếu đang được gửi (có người vừa bấm gửi).");
        }

        // Khoa làm bệnh án nội trú sau khi người bệnh ký, nên chưa có bệnh án là chuyện hằng ngày: hỏi HIS trước khi ghi nhận lần gửi để phiếu
        // vẫn ở mục Chưa gửi, không thành phiếu lỗi.
        EmrRecordResult? record = null;
        if (submission is null && place!.FolderInpatient)
        {
            record = await gateway.FindRecordAsync(
                form.EncounterNo!, patient.PatientCode, place.DocumentTypeId, inpatient: true, cancellationToken).ConfigureAwait(false);
            if (NotAdmittedYet(place, record, form.EncounterNo!) is { } notYet)
            {
                return Item(EmrSendOutcome.NotReady, notYet);
            }
        }

        var retry = submission is not null;
        if (submission is null)
        {
            submission = EmrSubmission.Start(batch.Target, key.Kind, key.FormId, signedAt, UserId, batch.SenderName, now);
            emr.Add(submission);
        }
        else
        {
            submission.Restart(UserId, batch.SenderName, now);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            // Người khác vừa bắt đầu gửi phiếu này: bỏ thay đổi chưa lưu để các phiếu sau trong lô không lỗi theo.
            unitOfWork.RejectChanges();
            return Item(EmrSendOutcome.InProgress, "Phiếu đang được gửi (có người vừa bấm gửi).");
        }

        // Từ đây làm cho xong phiếu này dù người dùng đóng trang, để không dừng giữa lúc tải tệp và lúc ghi vào HIS. Mỗi lần gọi HIS đều
        // có thời gian chờ riêng nên không treo.
        return await SendStartedAsync(
            new Sending(form, submission, place!, form.EncounterNo!, patient.PatientCode), record, retry, batch).ConfigureAwait(false);
    }

    /// <summary>Câu báo khi phiếu phải vào bệnh án nội trú mà HIS chưa có bệnh án của lượt tiếp nhận; <c>null</c> khi gửi được.</summary>
    private static string? NotAdmittedYet(EmrFilingPlace place, EmrRecordResult record, string encounterNo) =>
        place.FolderInpatient && record.Status == EmrRecordStatus.Found && (record.InpatientId is null || record.InpatientNo is null)
            ? $"HIS chưa có bệnh án nội trú của lượt tiếp nhận {encounterNo}. Khoa làm bệnh án xong thì gửi lại; đã làm rồi mà vẫn báo thì kiểm tra "
                + "lượt tiếp nhận gắn với phiếu."
            : null;

    /// <param name="found">Lượt tiếp nhận đã tra trước khi bắt đầu gửi; <c>null</c> thì tra ở đây.</param>
    private async Task<EmrSendItemDto> SendStartedAsync(Sending sending, EmrRecordResult? found, bool retry, Batch batch)
    {
        var (form, submission, place, encounterNo, patientCode) = sending;
        var inpatient = place.FolderInpatient;
        if (retry)
        {
            // Lần trước có thể đã ghi vào HIS mà chưa kịp ghi nhận ở phần mềm: hỏi HIS theo mã đính kèm cũ.
            var earlier = await gateway.IsAttachedAsync(submission.AttachmentId, CancellationToken.None).ConfigureAwait(false);
            switch (earlier.Status)
            {
                case EmrCheckStatus.Attached:
                    return await SentAsync(sending, "Đã có trên HIS từ lần gửi trước.").ConfigureAwait(false);
                case EmrCheckStatus.Unavailable:
                    return await FailAsync(sending, batch.Stop($"Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa{EmrReason.InBrackets(earlier.Reason)}.")).ConfigureAwait(false);
            }
        }

        var record = found ?? await gateway.FindRecordAsync(
            encounterNo, patientCode, place.DocumentTypeId, inpatient, CancellationToken.None).ConfigureAwait(false);
        switch (record.Status)
        {
            case EmrRecordStatus.NotFound:
                return await FailAsync(sending, $"HIS không có lượt tiếp nhận {encounterNo} của mã y tế {patientCode}.").ConfigureAwait(false);
            case EmrRecordStatus.Ambiguous:
                return await FailAsync(
                    sending,
                    inpatient
                        ? $"HIS có nhiều bệnh án nội trú của lượt tiếp nhận {encounterNo}, cần Phòng CNTT kiểm tra."
                        : $"HIS có nhiều lượt cùng số tiếp nhận {encounterNo}, cần Phòng CNTT kiểm tra.").ConfigureAwait(false);
            case EmrRecordStatus.Unavailable:
                var looked = inpatient ? "bệnh án nội trú" : "lượt tiếp nhận";
                return await FailAsync(sending, batch.Stop($"Không tra được {looked} trên HIS{EmrReason.InBrackets(record.Reason)}.")).ConfigureAwait(false);
        }

        if (NotAdmittedYet(place, record, encounterNo) is { } notYet)
        {
            return await FailAsync(sending, notYet, EmrSendOutcome.NotReady).ConfigureAwait(false);
        }

        // Bệnh án nội trú thì tên tệp và khóa cha theo số bệnh án, như công cụ ghi file của HIS.
        var recordNo = inpatient ? record.InpatientNo! : encounterNo;

        if (record.ExistingDocuments > 0 && !batch.AllowExisting)
        {
            return await FailAsync(
                sending,
                $"HIS đã có {record.ExistingDocuments} file cùng loại ở lượt tiếp nhận này. Kiểm tra trên HIS, vẫn cần thì gửi lại và xác nhận.",
                EmrSendOutcome.NeedsConfirmation).ConfigureAwait(false);
        }

        if (await PreparePdfAsync(form, submission).ConfigureAwait(false) is not { } pdf)
        {
            return await FailAsync(sending, "Không đọc được PDF của phiếu hoặc file không khớp mã băm. Hãy báo quản trị hệ thống.").ConfigureAwait(false);
        }

        var fileName = FileNameOf(recordNo, patientCode, form.FormNo);
        if (!submission.HasUploaded(fileName))
        {
            var upload = await gateway.UploadAsync(fileName, pdf, CancellationToken.None).ConfigureAwait(false);
            switch (upload.Status)
            {
                case EmrUploadStatus.Failed:
                    return await FailAsync(sending, $"Dịch vụ lưu tệp của HIS không nhận tệp này{EmrReason.InBrackets(upload.Reason)}.").ConfigureAwait(false);
                case EmrUploadStatus.Unavailable:
                    return await FailAsync(sending, batch.Stop($"Không gửi được tệp lên dịch vụ lưu tệp của HIS{EmrReason.InBrackets(upload.Reason)}.")).ConfigureAwait(false);
            }

            submission.Uploaded(fileName, upload.FilePath!, clock.UtcNow);
        }

        submission.UsePlace(place, batch.EmployeeId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        var write = await gateway.AttachAsync(
            new EmrAttachment(
                submission.AttachmentId,
                place.DocumentTypeId,
                place.DocumentTypeCode,
                place.DocumentTypeName,
                place.FolderId,
                place.FolderGroupName,
                record.PatientId!,
                record.EncounterId!,
                encounterNo,
                patientCode,
                fileName,
                Path.GetFileNameWithoutExtension(fileName),
                ".pdf",
                submission.FilePath!,
                batch.EmployeeId,
                string.Concat(recordNo, place.FolderId, place.FolderGroupName, place.DocumentTypeCode),
                form.FormNo,
                form.TemplateName,
                inpatient ? record.InpatientId : null),
            CancellationToken.None).ConfigureAwait(false);
        return write.Status switch
        {
            EmrWriteStatus.Written => await SentAsync(
                sending, inpatient ? $"Đã đẩy lên HIS, bệnh án nội trú số {recordNo}." : "Đã đẩy lên HIS.").ConfigureAwait(false),
            EmrWriteStatus.Failed => await FailAsync(
                sending, batch.Stop($"HIS không ghi được bản đính kèm ({write.Detail ?? "không rõ lý do"}).")).ConfigureAwait(false),
            _ => await FailAsync(sending, batch.Stop($"Mất kết nối CSDL HIS lúc ghi bản đính kèm{EmrReason.InBrackets(write.Detail)}.")).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// Bản PDF sẽ gửi, đã khớp mã băm: lần thử lại dùng đúng bản của lần trước; phiếu người bệnh ký dùng PDF đã ký; phiếu nhận định dựng
    /// PDF rồi lưu lại. <c>null</c> khi không đọc được hoặc không khớp.
    /// </summary>
    private async Task<byte[]?> PreparePdfAsync(SourceForm form, EmrSubmission submission)
    {
        if (submission.PdfKey is { } sentKey)
        {
            return await ReadPdfAsync(sentKey, submission.PdfSha256, CancellationToken.None).ConfigureAwait(false);
        }

        if (form.RenderAsync is { } render)
        {
            var content = await render(CancellationToken.None).ConfigureAwait(false);
            var key = await documents.SaveAsync(form.FormNo + "-HIS.pdf", content, CancellationToken.None).ConfigureAwait(false);
            submission.UsePdf(key, ConsentFormService.Sha256(content), clock.UtcNow);
            return content;
        }

        var signed = await ReadPdfAsync(form.SignedPdfKey!, form.SignedPdfSha256, CancellationToken.None).ConfigureAwait(false);
        if (signed is not null)
        {
            submission.UsePdf(form.SignedPdfKey!, form.SignedPdfSha256!, clock.UtcNow);
        }

        return signed;
    }

    private async Task<byte[]?> ReadPdfAsync(string key, string? sha256, CancellationToken cancellationToken)
    {
        try
        {
            var content = await documents.ReadAsync(key, cancellationToken).ConfigureAwait(false);
            return string.Equals(ConsentFormService.Sha256(content), sha256, StringComparison.Ordinal) ? content : null;
        }
        catch (DocumentUnavailableException)
        {
            return null;
        }
    }

    private async Task<EmrSendItemDto> SentAsync(Sending sending, string message)
    {
        var (form, submission) = (sending.Form, sending.Submission);
        submission.MarkSent(clock.UtcNow);
        form.Audit(AuditActions.EmrFormSent, new
        {
            number = form.FormNo,
            attachmentId = submission.AttachmentId,
            target = submission.Target.ToString(),
            documentType = submission.DocumentTypeName,
            folder = submission.FolderName,
            inpatient = submission.FolderInpatient,
        });
        await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return new EmrSendItemDto(form.Key.Kind, form.Key.FormId, form.FormNo, EmrSendOutcome.Sent, message);
    }

    private async Task<EmrSendItemDto> FailAsync(Sending sending, string message, EmrSendOutcome outcome = EmrSendOutcome.Failed)
    {
        sending.Submission.MarkFailed(message, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return new EmrSendItemDto(sending.Form.Key.Kind, sending.Form.Key.FormId, sending.Form.FormNo, outcome, message);
    }

    private static DateTimeOffset StartOfDayUtc(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset).ToUniversalTime();

    /// <summary>Phần cần dùng của một phiếu, chung cho hai loại phiếu.</summary>
    /// <param name="SignedAtUtc">Lúc ký hoàn tất; <c>null</c> khi phiếu không còn ở trạng thái hoàn tất.</param>
    /// <param name="RenderAsync">Dựng PDF lúc gửi (phiếu nhận định); <c>null</c> khi dùng PDF đã ký lưu trên máy chủ.</param>
    private sealed record SourceForm(
        EmrFormKey Key,
        string FormNo,
        Guid PatientId,
        string TemplateCode,
        string TemplateName,
        string? EncounterNo,
        DateTimeOffset? SignedAtUtc,
        Func<CancellationToken, Task<byte[]>>? RenderAsync,
        Action<string, object> Audit)
    {
        public string? SignedPdfKey { get; init; }

        public string? SignedPdfSha256 { get; init; }
    }

    private sealed record Sending(SourceForm Form, EmrSubmission Submission, EmrFilingPlace Place, string EncounterNo, string PatientCode);

    /// <summary>Thông tin chung của lô.</summary>
    private sealed class Batch(EmrTarget target, string employeeId, string senderName, bool allowExisting)
    {
        public EmrTarget Target { get; } = target;

        public string EmployeeId { get; } = employeeId;

        public string SenderName { get; } = senderName;

        public bool AllowExisting { get; } = allowExisting;

        public string? StoppedReason { get; private set; }

        public string Stop(string reason)
        {
            StoppedReason = reason;
            return reason;
        }
    }
}
