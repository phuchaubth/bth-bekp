using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Auditing;
using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>Phần cần dùng của một phiếu, chung cho hai loại phiếu.</summary>
/// <param name="SignedAtUtc">Lúc ký hoàn tất; <c>null</c> khi phiếu không còn ở trạng thái hoàn tất.</param>
/// <param name="RenderAsync">Dựng PDF lúc gửi (phiếu nhận định); <c>null</c> khi dùng PDF đã ký lưu trên máy chủ.</param>
internal sealed record EmrSourceForm(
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

    /// <summary>Người ký hoàn tất phiếu: phiếu tự gửi thì đứng tên người này trên HIS (quyết định 206).</summary>
    public Guid? SignerUserId { get; init; }

    public bool HasPdf => RenderAsync is not null || SignedPdfKey is not null;
}

/// <summary>Người đứng tên và cách gửi, chung cho các phiếu của một lượt gửi.</summary>
/// <param name="AllowExisting">Người gửi đã xác nhận vẫn gửi dù lượt tiếp nhận đó trên HIS có sẵn file cùng loại, cùng vị trí.</param>
/// <param name="Automatic">Phần mềm tự gửi (quyết định 206), không có ai chờ kết quả.</param>
/// <param name="Auto">Việc tự gửi đang chạy: phiếu thuộc diện đó mà HIS lỗi thì ghi là đang chờ, để phần mềm tự gửi lại.</param>
internal sealed record EmrSendOrder(
    EmrTarget Target,
    Guid UserId,
    string UserName,
    string EmployeeId,
    bool AllowExisting = false,
    bool Automatic = false,
    EmrAutoSettings? Auto = null);

/// <summary>Vì sao phiếu chưa lên HIS, để biết phải làm gì tiếp.</summary>
internal enum EmrProblem
{
    None,

    /// <summary>Riêng phiếu này có vấn đề: phải có người xem, không tự gửi lại.</summary>
    Form,

    /// <summary>HIS báo lỗi, chưa rõ do riêng phiếu này hay do cấu hình.</summary>
    Refused,

    /// <summary>Riêng phiếu này chưa tới lúc (HIS chưa có bệnh án nội trú, chưa tra được mã y tế).</summary>
    NotYet,

    /// <summary>HIS không trả lời: phiếu nào cũng không gửi được cho tới khi HIS chạy lại.</summary>
    Unavailable,

    /// <summary>Cấu hình hoặc quyền trên HIS sai: phiếu nào cũng không gửi được cho tới khi có người sửa.</summary>
    Configuration,
}

internal sealed record EmrSendStep(EmrSendItemDto Item, EmrProblem Problem)
{
    /// <summary>Gửi phiếu khác lúc này chắc chắn cũng gặp lỗi như vậy.</summary>
    public bool OthersWillFail => Problem is EmrProblem.Unavailable or EmrProblem.Configuration;

    /// <summary>Gửi phiếu khác lúc này có thể cũng gặp lỗi như vậy.</summary>
    public bool OthersMayFail => OthersWillFail || Problem == EmrProblem.Refused;

    /// <summary>HIS trả lời được, chỉ riêng phiếu này phải có người xem.</summary>
    public bool OnlyThisForm => Problem == EmrProblem.Form && Item.Outcome != EmrSendOutcome.NotReady;

    /// <summary>Lỗi ngay lúc hỏi HIS, chưa tới bước tải tệp hay ghi.</summary>
    public bool Unanswered { get; init; }
}

/// <summary>
/// Gửi một phiếu đã ký lên HIS (quyết định 196, 205), dùng chung cho nút gửi tay và việc tự gửi (quyết định 206): tra lượt tiếp nhận, tải PDF
/// lên dịch vụ lưu tệp, ghi bản đính kèm. Mỗi bản ký chỉ lên HIS một lần: lần gửi được lưu trước khi gọi HIS, lần thử lại hỏi HIS đã có mã
/// đính kèm cũ chưa.
/// </summary>
public sealed class EmrSender(
    ConsentEncounterService encounters,
    IPatientRepository patients,
    IDocumentStore documents,
    IEmrGateway gateway,
    IEmrRepository emr,
    EmrQueueState queue,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    /// <summary>
    /// Tên tệp gửi lên: số tiếp nhận (bệnh án nội trú thì số bệnh án) - mã y tế - số phiếu (phần đầu như quy ước tên tệp của công cụ ghi file
    /// của HIS). Chỉ giữ chữ, số không dấu, dấu chấm, gạch ngang; ký tự khác đổi thành gạch dưới.
    /// </summary>
    public static string FileNameOf(string recordNo, string patientCode, string formNo) =>
        $"{Safe(recordNo)}-{Safe(patientCode)}-{Safe(formNo)}.pdf";

    private static string Safe(string value) =>
        string.Concat(value.Trim().Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_'));

    internal const string InpatientByHand = "Phiếu vào bệnh án nội trú nên phải có người bấm gửi.";

    /// <summary>Phiếu còn thiếu gì nên chưa gửi được; <c>null</c> khi đủ. Thiếu mã y tế thì vẫn gửi được nếu lấy được từ HIS lúc gửi.</summary>
    internal string? MissingFor(EmrFilingPlace? place, bool hasEncounter, bool hasPatientCode, bool hasPdf) =>
        place is null ? "Mẫu phiếu chưa chọn nơi lưu trên HIS (Mẫu phiếu → Nơi lưu trên HIS)."
        : EmrPlaceService.WrongTree(place.FormKind, place.TemplateCode, place.FolderInpatient) is { } tree
            ? $"Mẫu phiếu này phải nằm ở cây {tree}, cần chọn lại nơi lưu (Mẫu phiếu → Nơi lưu trên HIS)."
        : place.FolderInpatient && gateway.InpatientProblem is not null ? "Máy chủ chưa cấu hình ghi vào bệnh án nội trú, báo Phòng CNTT."
        : !hasEncounter ? "Phiếu chưa gắn lượt tiếp nhận."
        : !hasPatientCode && !encounters.CanLookUpHis ? "Hồ sơ người bệnh chưa có mã y tế."
        : !hasPdf ? "Phiếu chưa có PDF đã ký."
        : null;

    /// <summary>
    /// Gửi một phiếu. Bấm gửi tay mà phiếu chưa đủ điều kiện thì chỉ trả lời người bấm; tự gửi thì ghi nhận lý do vào lần gửi, để không hỏi HIS
    /// lại ngay ở lượt sau và để trang Đẩy lên HIS nói được vì sao.
    /// </summary>
    internal async Task<EmrSendStep> SendAsync(EmrSourceForm form, EmrSendOrder order, CancellationToken cancellationToken)
    {
        var key = form.Key;
        EmrSendStep Step(EmrSendOutcome outcome, string message, EmrProblem problem = EmrProblem.None) =>
            new(new EmrSendItemDto(key.Kind, key.FormId, form.FormNo, outcome, message), problem);

        if (form.SignedAtUtc is not { } signedAt)
        {
            return Step(EmrSendOutcome.NotReady, "Chỉ gửi phiếu đã ký hoàn tất (phiếu đã thu hồi hoặc đang mở lại không gửi).");
        }

        var place = await emr.GetPlaceAsync(order.Target, key.Kind, form.TemplateCode, cancellationToken).ConfigureAwait(false);
        var patient = await patients.GetByIdAsync(form.PatientId, cancellationToken).ConfigureAwait(false);
        if (MissingFor(place, !string.IsNullOrWhiteSpace(form.EncounterNo), patient?.PatientCode is not null, form.HasPdf) is { } missing)
        {
            return Step(EmrSendOutcome.NotReady, missing);
        }

        if (order.Automatic && place!.FolderInpatient)
        {
            return Step(EmrSendOutcome.NotReady, InpatientByHand);
        }

        var now = clock.UtcNow;
        var submission = await emr.GetSubmissionAsync(order.Target, key.Kind, key.FormId, signedAt, cancellationToken).ConfigureAwait(false);
        if (submission?.Status == EmrSubmissionStatus.Sent)
        {
            return Step(EmrSendOutcome.AlreadySent, "Đã có trên HIS từ trước.");
        }

        if (submission is not null && submission.IsInProgress(now))
        {
            return Step(EmrSendOutcome.InProgress, "Phiếu đang được gửi.");
        }

        if (order.Automatic && submission?.IsLeftToPeople == true)
        {
            // Hàng tự gửi liệt kê phiếu trước rồi gửi dần: trong lúc đó có người vừa đánh dấu không gửi, hoặc gửi tay mà lỗi phải có người xem.
            return Step(EmrSendOutcome.NotReady, "Phiếu này để người dùng gửi tay.");
        }

        string? notReady = null;
        var problem = EmrProblem.None;
        if (patient!.PatientCode is null)
        {
            var fill = await encounters.FillPatientCodeFromHisAsync(patient.Id, cancellationToken).ConfigureAwait(false);
            patient = await patients.GetByIdAsync(form.PatientId, cancellationToken).ConfigureAwait(false);
            if (patient?.PatientCode is null)
            {
                (notReady, problem) = fill is PatientCodeFill.Unavailable or PatientCodeFill.SaveConflict
                    ? ("Hồ sơ người bệnh chưa có mã y tế và HIS không trả lời khi tra mã.", EmrProblem.NotYet)
                    : ("Hồ sơ người bệnh chưa có mã y tế và không lấy được từ HIS. Hãy kiểm tra hồ sơ người bệnh.", EmrProblem.Form);
            }
        }

        // Khoa làm bệnh án nội trú sau khi người bệnh ký, nên chưa có bệnh án là chuyện hằng ngày: hỏi HIS trước khi ghi nhận lần gửi để phiếu
        // gửi tay vẫn ở mục Chờ gửi, không thành phiếu lỗi.
        EmrRecordResult? record = null;
        if (notReady is null && submission is null && place!.FolderInpatient)
        {
            record = await gateway.FindRecordAsync(
                form.EncounterNo!, patient!.PatientCode!, place.DocumentTypeId, place.FolderId, inpatient: true, cancellationToken)
                .ConfigureAwait(false);
            notReady = NotAdmittedYet(place, record, form.EncounterNo!);
            problem = notReady is null ? EmrProblem.None : EmrProblem.NotYet;
        }

        if (notReady is not null && !order.Automatic)
        {
            return Step(EmrSendOutcome.NotReady, notReady, problem);
        }

        var retry = submission is not null;
        if (submission is null)
        {
            submission = EmrSubmission.Start(
                order.Target, key.Kind, key.FormId, signedAt, order.UserId, order.UserName, order.Automatic, now);
            emr.Add(submission);
        }
        else
        {
            submission.Restart(order.UserId, order.UserName, order.Automatic, now);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            // Lượt gửi khác vừa bắt đầu với phiếu này: bỏ thay đổi chưa lưu để các phiếu sau không lỗi theo.
            unitOfWork.RejectChanges();
            return Step(EmrSendOutcome.InProgress, "Phiếu đang được gửi.");
        }

        // Từ đây làm cho xong phiếu này dù người dùng đóng trang, để không dừng giữa lúc tải tệp và lúc ghi vào HIS. Mỗi lần gọi HIS đều
        // có thời gian chờ riêng nên không treo.
        var retriesItself = order.Auto?.Covers(place, signedAt, now) == true;
        var sending = new Sending(form, submission, place!, form.EncounterNo!, patient?.PatientCode ?? string.Empty, order, retriesItself);
        return notReady is not null
            ? await StopAsync(sending, notReady, problem, EmrSendOutcome.NotReady).ConfigureAwait(false)
            : await SendStartedAsync(sending, record, retry).ConfigureAwait(false);
    }

    /// <summary>Câu báo khi phiếu phải vào bệnh án nội trú mà HIS chưa có bệnh án của lượt tiếp nhận; <c>null</c> khi gửi được.</summary>
    private static string? NotAdmittedYet(EmrFilingPlace place, EmrRecordResult record, string encounterNo) =>
        place.FolderInpatient && record.Status == EmrRecordStatus.Found && (record.InpatientId is null || record.InpatientNo is null)
            ? $"HIS chưa có bệnh án nội trú của lượt tiếp nhận {encounterNo}. Khoa làm bệnh án xong thì gửi lại; đã làm rồi mà vẫn báo thì kiểm tra "
                + "lượt tiếp nhận gắn với phiếu."
            : null;

    /// <param name="found">Lượt tiếp nhận đã tra trước khi bắt đầu gửi; <c>null</c> thì tra ở đây.</param>
    private async Task<EmrSendStep> SendStartedAsync(Sending sending, EmrRecordResult? found, bool retry)
    {
        var (form, submission, place, encounterNo, patientCode, order, _) = sending;
        var inpatient = place.FolderInpatient;
        if (retry)
        {
            // Lần trước có thể đã ghi vào HIS mà chưa kịp ghi nhận ở phần mềm: hỏi HIS theo mã đính kèm cũ.
            var earlier = await gateway.IsAttachedAsync(
                submission.AttachmentId, submission.EncounterNo ?? encounterNo, CancellationToken.None).ConfigureAwait(false);
            switch (earlier.Status)
            {
                case EmrCheckStatus.Attached:
                    return await SentAsync(sending, "Đã có trên HIS từ lần gửi trước.", queueWorks: order.Automatic).ConfigureAwait(false);
                case EmrCheckStatus.Unavailable:
                    return await UnansweredAsync(
                        sending, $"Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa{EmrReason.InBrackets(earlier.Reason)}.", earlier.Fault).ConfigureAwait(false);
            }
        }

        var record = found ?? await gateway.FindRecordAsync(
            encounterNo, patientCode, place.DocumentTypeId, place.FolderId, inpatient, CancellationToken.None).ConfigureAwait(false);
        switch (record.Status)
        {
            case EmrRecordStatus.NotFound:
                return await StopAsync(
                    sending, $"HIS không có lượt tiếp nhận {encounterNo} của mã y tế {patientCode}.", EmrProblem.Form).ConfigureAwait(false);
            case EmrRecordStatus.Ambiguous:
                return await StopAsync(
                    sending,
                    inpatient
                        ? $"HIS có nhiều bệnh án nội trú của lượt tiếp nhận {encounterNo}, cần Phòng CNTT kiểm tra."
                        : $"HIS có nhiều lượt cùng số tiếp nhận {encounterNo}, cần Phòng CNTT kiểm tra.",
                    EmrProblem.Form).ConfigureAwait(false);
            case EmrRecordStatus.Unavailable:
                var looked = inpatient ? "bệnh án nội trú" : "lượt tiếp nhận";
                return await UnansweredAsync(
                    sending, $"Không tra được {looked} trên HIS{EmrReason.InBrackets(record.Reason)}.", record.Fault).ConfigureAwait(false);
        }

        if (NotAdmittedYet(place, record, encounterNo) is { } notYet)
        {
            return await StopAsync(sending, notYet, EmrProblem.NotYet, EmrSendOutcome.NotReady).ConfigureAwait(false);
        }

        // Bệnh án nội trú thì tên tệp và khóa cha theo số bệnh án, như công cụ ghi file của HIS.
        var recordNo = inpatient ? record.InpatientNo! : encounterNo;

        if (order.Automatic && record.ExistingDocuments is null)
        {
            // Không ai nhìn danh sách trước khi gửi, nên phải biết chắc HIS chưa có file này do người khác tải lên bằng tay.
            return await StopAsync(
                sending,
                "Câu tra lượt tiếp nhận trên máy chủ chưa trả cột ExistingDocuments nên phần mềm không tự gửi (gửi tay vẫn được).",
                EmrProblem.Configuration).ConfigureAwait(false);
        }

        if (record.ExistingDocuments > 0 && !order.AllowExisting)
        {
            var own = await CountOwnAsync(submission, place, encounterNo).ConfigureAwait(false);
            if (own.Status == EmrCheckStatus.Unavailable)
            {
                return await UnansweredAsync(
                    sending, $"Không kiểm tra được file cùng loại đã có trên HIS{EmrReason.InBrackets(own.Reason)}.", own.Fault).ConfigureAwait(false);
            }

            if (record.ExistingDocuments > own.Count)
            {
                return await StopAsync(
                    sending,
                    $"HIS đã có {record.ExistingDocuments} file cùng loại ở vị trí {place.FolderName} của lượt tiếp nhận này. Kiểm tra trên HIS, "
                        + "vẫn cần thì gửi lại và xác nhận.",
                    EmrProblem.Form,
                    EmrSendOutcome.NeedsConfirmation).ConfigureAwait(false);
            }
        }

        if (await PreparePdfAsync(form, submission).ConfigureAwait(false) is not { } pdf)
        {
            return await StopAsync(
                sending, "Không đọc được PDF của phiếu hoặc file không khớp mã băm. Hãy báo quản trị hệ thống.", EmrProblem.Form).ConfigureAwait(false);
        }

        var fileName = FileNameOf(recordNo, patientCode, form.FormNo);
        if (!submission.HasUploaded(fileName))
        {
            var upload = await gateway.UploadAsync(fileName, pdf, CancellationToken.None).ConfigureAwait(false);
            switch (upload.Status)
            {
                case EmrUploadStatus.Failed:
                    return await StopAsync(
                        sending,
                        $"Dịch vụ lưu tệp của HIS không nhận tệp này{EmrReason.InBrackets(upload.Reason)}.",
                        ProblemOf(upload.Fault)).ConfigureAwait(false);
                case EmrUploadStatus.Unavailable:
                    return await StopAsync(
                        sending,
                        $"Không gửi được tệp lên dịch vụ lưu tệp của HIS{EmrReason.InBrackets(upload.Reason)}.",
                        ProblemOf(upload.Fault)).ConfigureAwait(false);
            }

            submission.Uploaded(fileName, upload.FilePath!, clock.UtcNow);
        }

        submission.UsePlace(place, encounterNo, order.EmployeeId, order.UserId, order.UserName, order.Automatic, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        // Ghi rồi thì phần mềm không gỡ được: hỏi lại CSDL ngay trước khi ghi, phòng khi phiếu vừa bị thu hồi hoặc mở lại trong lúc gửi.
        if (!await emr.IsSignedVersionAsync(form.Key.Kind, form.Key.FormId, submission.SignedAtUtc, CancellationToken.None).ConfigureAwait(false))
        {
            return await StopAsync(
                sending, "Phiếu vừa được thu hồi hoặc mở lại nên không gửi bản này.", EmrProblem.Form, EmrSendOutcome.NotReady).ConfigureAwait(false);
        }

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
                order.EmployeeId,
                string.Concat(recordNo, place.FolderId, place.FolderGroupName, place.DocumentTypeCode),
                form.FormNo,
                form.TemplateName,
                inpatient ? record.InpatientId : null),
            CancellationToken.None).ConfigureAwait(false);
        return write.Status switch
        {
            EmrWriteStatus.Written => await SentAsync(
                sending,
                inpatient ? $"Đã đẩy lên HIS, bệnh án nội trú số {recordNo}." : "Đã đẩy lên HIS.",
                queueWorks: !inpatient && record.ExistingDocuments is not null).ConfigureAwait(false),
            EmrWriteStatus.Failed => await StopAsync(
                sending,
                $"HIS không ghi được bản đính kèm ({write.Detail ?? "không rõ lý do"}).",
                ProblemOf(write.Fault)).ConfigureAwait(false),
            _ => await StopAsync(
                sending, $"Mất kết nối CSDL HIS lúc ghi bản đính kèm{EmrReason.InBrackets(write.Detail)}.", ProblemOf(write.Fault)).ConfigureAwait(false),
        };
    }

    private static EmrProblem ProblemOf(EmrFault fault) => fault switch
    {
        EmrFault.Configuration => EmrProblem.Configuration,
        EmrFault.Unclear => EmrProblem.Refused,
        _ => EmrProblem.Unavailable,
    };

    /// <summary>
    /// Trong số file cùng loại, cùng vị trí HIS đang có ở lượt này, mấy file do chính phần mềm gửi: phiếu điều dưỡng và phiếu bác sĩ có thể
    /// chung nơi lưu, phiếu ký lại thì bản của lần ký trước còn đó. Không vượt số này thì không có gì phải hỏi lại người gửi.
    /// </summary>
    private async Task<OwnDocuments> CountOwnAsync(EmrSubmission submission, EmrFilingPlace place, string encounterNo)
    {
        var count = 0;
        foreach (var attachmentId in await emr.ListOwnAttachmentIdsAsync(
            submission.Target, encounterNo, place.DocumentTypeId, place.FolderId, CancellationToken.None).ConfigureAwait(false))
        {
            var check = await gateway.IsAttachedAsync(attachmentId, encounterNo, CancellationToken.None).ConfigureAwait(false);
            if (check.Status == EmrCheckStatus.Unavailable)
            {
                return new OwnDocuments(EmrCheckStatus.Unavailable, count, check.Reason, check.Fault);
            }

            count += check.Status == EmrCheckStatus.Attached ? 1 : 0;
        }

        return new OwnDocuments(EmrCheckStatus.Attached, count);
    }

    /// <summary>
    /// Bản PDF sẽ gửi, đã khớp mã băm: lần thử lại dùng đúng bản của lần trước; phiếu người bệnh ký dùng PDF đã ký; phiếu nhận định dựng
    /// PDF rồi lưu lại. <c>null</c> khi không đọc được hoặc không khớp.
    /// </summary>
    private async Task<byte[]?> PreparePdfAsync(EmrSourceForm form, EmrSubmission submission)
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

    internal async Task<byte[]?> ReadPdfAsync(string key, string? sha256, CancellationToken cancellationToken)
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

    /// <summary>
    /// Hỏi HIS về lần ghi chưa rõ kết quả (<see cref="EmrSubmission.IsUnconfirmed"/>) mà không gửi gì thêm: HIS có rồi thì ghi nhận là đã gửi.
    /// Người gọi tự lưu.
    /// </summary>
    internal async Task<EmrCheckResult> ConfirmAsync(EmrSourceForm form, EmrSubmission submission, CancellationToken cancellationToken)
    {
        var check = await gateway.IsAttachedAsync(
            submission.AttachmentId, submission.EncounterNo ?? form.EncounterNo ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (check.Status == EmrCheckStatus.Attached)
        {
            submission.ConfirmOnHis(clock.UtcNow);
            RecordSent(form, submission);
        }

        return check;
    }

    /// <param name="queueWorks">Lần gửi này qua đủ các bước của việc tự gửi, nên hàng tự gửi cũng chạy được, dù ai bấm gửi.</param>
    private async Task<EmrSendStep> SentAsync(Sending sending, string message, bool queueWorks)
    {
        var (form, submission) = (sending.Form, sending.Submission);
        if (queueWorks)
        {
            queue.Resume();
        }
        else
        {
            queue.SentByHand(clock.UtcNow);
        }

        submission.MarkSent(clock.UtcNow);
        RecordSent(form, submission);
        await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return new EmrSendStep(new EmrSendItemDto(form.Key.Kind, form.Key.FormId, form.FormNo, EmrSendOutcome.Sent, message), EmrProblem.None);
    }

    private static void RecordSent(EmrSourceForm form, EmrSubmission submission) =>
        form.Audit(AuditActions.EmrFormSent, new
        {
            number = form.FormNo,
            attachmentId = submission.AttachmentId,
            target = submission.Target.ToString(),
            documentType = submission.DocumentTypeName,
            folder = submission.FolderName,
            inpatient = submission.FolderInpatient,
            automatic = submission.Automatic,
            sender = submission.StartedByName,
        });

    /// <summary>
    /// Phiếu chưa lên HIS lần này. Vấn đề của riêng phiếu, hoặc phiếu không thuộc diện tự gửi, thì chờ người xem; còn lại phần mềm tự gửi lại,
    /// phiếu càng để lâu càng thưa.
    /// </summary>
    private async Task<EmrSendStep> StopAsync(
        Sending sending, string message, EmrProblem problem, EmrSendOutcome outcome = EmrSendOutcome.Failed)
    {
        var now = clock.UtcNow;
        var submission = sending.Submission;
        if (sending.RetriesItself && problem != EmrProblem.Form)
        {
            submission.MarkWaiting(message, now + RetryAfter(now - submission.SignedAtUtc), now);
        }
        else
        {
            submission.MarkFailed(message, now);
        }

        await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        var form = sending.Form;
        return new EmrSendStep(new EmrSendItemDto(form.Key.Kind, form.Key.FormId, form.FormNo, outcome, message), problem);
    }

    /// <summary>Hỏi HIS không được nên chưa gửi gì.</summary>
    private async Task<EmrSendStep> UnansweredAsync(Sending sending, string message, EmrFault fault) =>
        await StopAsync(sending, message, ProblemOf(fault)).ConfigureAwait(false) with { Unanswered = true };

    internal static TimeSpan RetryAfter(TimeSpan age) =>
        age < TimeSpan.FromHours(6) ? TimeSpan.FromMinutes(30)
        : age < TimeSpan.FromHours(24) ? TimeSpan.FromHours(2)
        : TimeSpan.FromHours(6);

    /// <param name="RetriesItself">Phiếu thuộc diện tự gửi đang chạy.</param>
    private sealed record Sending(
        EmrSourceForm Form,
        EmrSubmission Submission,
        EmrFilingPlace Place,
        string EncounterNo,
        string PatientCode,
        EmrSendOrder Order,
        bool RetriesItself);

    private sealed record OwnDocuments(EmrCheckStatus Status, int Count, string? Reason = null, EmrFault Fault = EmrFault.Temporary);
}
