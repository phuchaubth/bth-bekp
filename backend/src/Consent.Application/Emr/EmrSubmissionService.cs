using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>
/// Gửi PDF phiếu đã ký lên hồ sơ bệnh án điện tử (EMR) của HIS (quyết định 111, bước 101b của quyết định 101), làm theo cách công cụ
/// ghi file của HIS làm: nhân viên chọn khung giờ hoàn tất phiếu, nhập tài khoản HIS một lần cho cả lô (HIS xác thực, trả mã nhân viên
/// ghi vào người tạo bản đính kèm); với từng phiếu: tra lượt tiếp nhận trên HIS theo số tiếp nhận và mã y tế, ký số PDF bằng chứng thư
/// số của người gửi (khi máy chủ bật ký số), tải tệp lên dịch vụ lưu tệp của HIS lấy đường dẫn, rồi ghi bản đính kèm vào đúng loại
/// tài liệu và nút cây EMR đã chọn cho mẫu phiếu. Mỗi phiếu chỉ gửi một lần: trạng thái lưu trước khi gửi, lần gửi lại hỏi HIS đã có
/// mã đính kèm cũ chưa. Hiện chỉ gửi hồ sơ ngoại trú (nội trú làm sau).
/// </summary>
public sealed class EmrSubmissionService(
    ConsentFormService formService,
    IEmrSubmissionRepository submissions,
    ITemplateEmrMappingRepository mappings,
    IConsentTemplateRepository templates,
    IPatientRepository patients,
    IDocumentStore documents,
    IDigitalSigner signer,
    IConsentPdfRenderer pdfRenderer,
    IEmrGateway gateway,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    /// <summary>Số phiếu tối đa mỗi lần gọi gửi (giao diện chia lô để báo tiến độ và không quá thời gian chờ).</summary>
    public const int MaxBatch = 10;

    /// <summary>Số phiếu tối đa trong một khung giờ.</summary>
    public const int MaxItems = 500;

    /// <summary>Khung giờ dài nhất.</summary>
    public static readonly TimeSpan MaxWindow = TimeSpan.FromDays(31);

    private static readonly Error Disabled = Error.BusinessRule(
        "emr.send_disabled", "Máy chủ chưa cấu hình gửi PDF lên EMR của HIS. Liên hệ phòng CNTT.");

    private static readonly Error HisUnavailable = Error.BusinessRule(
        "emr.his_unavailable", "Không xác thực được với HIS. Vui lòng thử lại sau ít phút.");

    private static readonly Error HisRejected = Error.ValidationField("hisPassword", "Sai tài khoản hoặc mật khẩu HIS.");

    private Guid UserId => currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");

    public async Task<Result<EmrQueueDto>> ListAsync(EmrQueueQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = clock.UtcNow;
        var today = new DateTimeOffset(now.ToOffset(ConsentFormService.VietnamOffset).Date, ConsentFormService.VietnamOffset);
        var from = query.From ?? today;
        var to = query.To ?? now;
        if (to <= from)
        {
            return Error.ValidationField("to", "Giờ kết thúc phải sau giờ bắt đầu.");
        }

        if (to - from > MaxWindow)
        {
            return Error.ValidationField("from", $"Khung giờ dài nhất {MaxWindow.TotalDays:0} ngày.");
        }

        var records = await submissions.ListQueueAsync(
            new EmrQueueSearch(
                from.ToUniversalTime(),
                to.ToUniversalTime(),
                currentUser.HasPermission(Permissions.ScopeAllDepartments),
                currentUser.DepartmentIds,
                currentUser.UserId,
                MaxItems + 1),
            cancellationToken).ConfigureAwait(false);
        var items = records.Take(MaxItems).Select(record => ToItem(record, now)).ToList();
        return new EmrQueueDto(gateway.IsEnabled, signer.IsEnabled, from, to, items, records.Count > MaxItems, MaxItems, MaxBatch);
    }

    public async Task<Result<EmrSendResultDto>> SendAsync(SendToEmrRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!gateway.IsEnabled)
        {
            return Disabled;
        }

        if (Validate(request, signer.IsEnabled) is { } invalid)
        {
            return invalid;
        }

        var login = await gateway.LoginAsync(request.HisUsername!.Trim(), request.HisPassword!, cancellationToken).ConfigureAwait(false);
        switch (login.Status)
        {
            case HisLoginStatus.Rejected:
                return HisRejected;
            case HisLoginStatus.Unavailable:
                return HisUnavailable;
        }

        var batch = new Batch(login.EmployeeId!, request.Serial?.Trim(), request.Pin);
        var items = new List<EmrSendItemDto>();
        foreach (var formId in request.FormIds!)
        {
            items.Add(await SendOneAsync(formId, batch, cancellationToken).ConfigureAwait(false));
            if (batch.StoppedReason is not null)
            {
                break;
            }
        }

        return new EmrSendResultDto(login.EmployeeName, items, batch.StoppedReason, batch.StoppedField);
    }

    /// <summary>
    /// Tên tệp gửi lên: số tiếp nhận - mã y tế - số phiếu (phần đầu như quy ước tên tệp của công cụ ghi file của HIS). Chỉ giữ chữ, số
    /// không dấu, dấu chấm, gạch ngang; ký tự khác đổi thành gạch dưới.
    /// </summary>
    public static string FileNameOf(string encounterNo, string patientCode, string formNo) =>
        $"{Safe(encounterNo)}-{Safe(patientCode)}-{Safe(formNo)}.pdf";

    /// <summary>Khóa cha của bản đính kèm: số tiếp nhận + ID nút cây + nhóm của nút + mã loại tài liệu.</summary>
    public static string ParentKeyOf(string encounterNo, TemplateEmrMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        return string.Concat(encounterNo, mapping.FolderId, mapping.FolderGroupName ?? string.Empty, mapping.DocumentTypeCode);
    }

    private static string Safe(string value) =>
        string.Concat(value.Trim().Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_'));

    private static Error? Validate(SendToEmrRequest request, bool digitalSigning)
    {
        var ids = request.FormIds ?? [];
        if (ids.Count == 0 || ids.Count > MaxBatch || ids.Distinct().Count() != ids.Count || ids.Contains(Guid.Empty))
        {
            return Error.ValidationField("formIds", $"Chọn từ 1 đến {MaxBatch} phiếu, không trùng.");
        }

        var username = request.HisUsername?.Trim();
        if (string.IsNullOrEmpty(username) || username.Length > SendToEmrRequest.UsernameMaxLength)
        {
            return Error.ValidationField("hisUsername", "Nhập tài khoản HIS.");
        }

        if (string.IsNullOrEmpty(request.HisPassword) || request.HisPassword.Length > SendToEmrRequest.PasswordMaxLength)
        {
            return Error.ValidationField("hisPassword", "Nhập mật khẩu HIS.");
        }

        if (!digitalSigning)
        {
            return null;
        }

        var serial = request.Serial?.Trim();
        if (string.IsNullOrEmpty(serial) || serial.Length > SendToEmrRequest.SerialMaxLength || !serial.All(char.IsAsciiLetterOrDigit))
        {
            return Error.ValidationField("serial", "Nhập số serial chứng thư số (chữ và số, không dấu cách).");
        }

        return string.IsNullOrEmpty(request.Pin) || request.Pin.Length > SendToEmrRequest.PinMaxLength
            ? Error.ValidationField("pin", "Nhập mã PIN chứng thư số.")
            : null;
    }

    private static EmrQueueItemDto ToItem(EmrQueueRecord record, DateTimeOffset now)
    {
        var (readiness, reason) = Readiness(
            record.DocumentTypeName is not null, record.EncounterNo, record.PatientCode, record.HasSignedPdf);
        var inProgress = record.Status == EmrSubmissionStatus.Sending && record.StartedAtUtc is { } started
            && now - started < EmrSubmission.StaleAfter;
        return new EmrQueueItemDto(
            record.FormId,
            record.FormNo,
            record.PatientName,
            record.PatientCode,
            record.TemplateCode,
            record.TemplateName,
            record.DepartmentName,
            record.CompletedAtUtc,
            record.EncounterNo,
            record.DocumentTypeName,
            record.FolderName,
            readiness,
            reason,
            record.Status,
            inProgress,
            record.SentAtUtc,
            record.SentByName,
            record.Status == EmrSubmissionStatus.Failed ? record.Error : null);
    }

    private static (EmrReadiness Readiness, string? Reason) Readiness(bool hasMapping, string? encounterNo, string? patientCode, bool hasPdf) =>
        !hasMapping ? (EmrReadiness.NoMapping, "Mẫu phiếu chưa chọn nơi lưu EMR (Mẫu phiếu → Lưu trữ EMR).")
        : string.IsNullOrWhiteSpace(encounterNo) ? (EmrReadiness.NoEncounter, "Phiếu chưa gắn lượt tiếp nhận.")
        : string.IsNullOrWhiteSpace(patientCode) ? (EmrReadiness.NoPatientCode, "Hồ sơ người bệnh chưa có mã y tế.")
        : !hasPdf ? (EmrReadiness.NoPdf, "Phiếu chưa có PDF đã ký.")
        : (EmrReadiness.Ready, null);

    private async Task<EmrSendItemDto> SendOneAsync(Guid formId, Batch batch, CancellationToken cancellationToken)
    {
        var form = await formService.LoadInScopeAsync(formId, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return new EmrSendItemDto(formId, null, EmrSendOutcome.NotFound, "Không tìm thấy phiếu.");
        }

        EmrSendItemDto Item(EmrSendOutcome outcome, string message) => new(form.Id, form.FormNo, outcome, message);

        if (form.Status != ConsentFormStatus.Completed)
        {
            return Item(EmrSendOutcome.NotReady, "Chỉ gửi phiếu đã hoàn tất (phiếu đã thu hồi không gửi).");
        }

        var mapping = await mappings.GetByTemplateAsync(form.TemplateId, cancellationToken).ConfigureAwait(false);
        var patient = await patients.GetByIdAsync(form.PatientId, cancellationToken).ConfigureAwait(false);
        var (readiness, reason) = Readiness(mapping is not null, form.EncounterNo, patient?.PatientCode, form.SignedPdfKey is not null);
        if (readiness != EmrReadiness.Ready)
        {
            return Item(EmrSendOutcome.NotReady, reason!);
        }

        var now = clock.UtcNow;
        var submission = await submissions.GetByFormAsync(form.Id, cancellationToken).ConfigureAwait(false);
        if (submission?.Status == EmrSubmissionStatus.Sent)
        {
            return Item(EmrSendOutcome.AlreadySent, "Đã gửi lên EMR trước đó.");
        }

        if (submission is not null && submission.IsInProgress(now))
        {
            return Item(EmrSendOutcome.InProgress, "Phiếu đang được gửi (có người vừa bấm gửi).");
        }

        var retry = submission is not null;
        if (submission is null)
        {
            submission = EmrSubmission.Start(form.Id, UserId, now);
            submissions.Add(submission);
        }
        else
        {
            submission.Restart(UserId, now);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            submissions.Forget(submission);
            return Item(EmrSendOutcome.InProgress, "Phiếu đang được gửi (có người vừa bấm gửi).");
        }

        var encounterNo = form.EncounterNo!;
        var patientCode = patient!.PatientCode!;
        var context = new Sending(form, submission, mapping!, encounterNo, patientCode);
        return await SendStartedAsync(context, retry, batch, cancellationToken).ConfigureAwait(false);
    }

    private async Task<EmrSendItemDto> SendStartedAsync(Sending context, bool retry, Batch batch, CancellationToken cancellationToken)
    {
        var (form, submission, mapping, encounterNo, patientCode) = context;
        if (retry)
        {
            // Lần trước có thể đã ghi vào HIS mà chưa kịp ghi nhận ở phần mềm: hỏi HIS theo mã đính kèm cũ.
            switch (await gateway.IsAttachedAsync(submission.AttachmentId, cancellationToken).ConfigureAwait(false))
            {
                case EmrCheckStatus.Attached:
                    return await SentAsync(context, "Đã có trên EMR từ lần gửi trước.", cancellationToken).ConfigureAwait(false);
                case EmrCheckStatus.Unavailable:
                    return await FailAsync(context, batch.Stop("Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa."), cancellationToken)
                        .ConfigureAwait(false);
            }
        }

        var record = await gateway.FindRecordAsync(encounterNo, patientCode, cancellationToken).ConfigureAwait(false);
        switch (record.Status)
        {
            case EmrRecordStatus.NotFound:
                return await FailAsync(
                    context, $"Không tìm thấy trên HIS lượt tiếp nhận {encounterNo} của mã y tế {patientCode}.", cancellationToken).ConfigureAwait(false);
            case EmrRecordStatus.Ambiguous:
                return await FailAsync(
                    context, $"HIS có nhiều lượt tiếp nhận cùng số {encounterNo}; cần phòng CNTT kiểm tra.", cancellationToken).ConfigureAwait(false);
            case EmrRecordStatus.Unavailable:
                return await FailAsync(context, batch.Stop("Không tra được lượt tiếp nhận trên HIS."), cancellationToken).ConfigureAwait(false);
        }

        byte[] pdf;
        try
        {
            pdf = await documents.ReadAsync(form.SignedPdfKey!, cancellationToken).ConfigureAwait(false);
        }
        catch (DocumentUnavailableException)
        {
            return await FailAsync(context, "Không đọc được PDF đã ký của phiếu.", cancellationToken).ConfigureAwait(false);
        }

        if (!string.Equals(ConsentFormService.Sha256(pdf), form.SignedPdfSha256, StringComparison.Ordinal))
        {
            return await FailAsync(context, "PDF đã ký của phiếu không khớp mã băm (file bị sửa).", cancellationToken).ConfigureAwait(false);
        }

        var fileName = FileNameOf(encounterNo, patientCode, form.FormNo);
        var signed = false;
        if (signer.IsEnabled)
        {
            var result = await signer.SignPdfAsync(
                new DigitalSignRequest(pdf, fileName, batch.Serial!, batch.Pin!, pdfRenderer.EmrSignatureBox), cancellationToken).ConfigureAwait(false);
            switch (result.Status)
            {
                case DigitalSignStatus.Signed:
                    (pdf, signed) = (result.SignedPdf!, true);
                    break;
                case DigitalSignStatus.WrongPin:
                    return await FailAsync(context, batch.Stop("Sai mã PIN chứng thư số.", "pin"), cancellationToken).ConfigureAwait(false);
                case DigitalSignStatus.CertificateInvalid:
                    return await FailAsync(
                        context, batch.Stop("Chứng thư số không dùng được (sai số serial, hết hạn hoặc bị thu hồi).", "serial"), cancellationToken)
                        .ConfigureAwait(false);
                case DigitalSignStatus.Failed:
                    return await FailAsync(context, "Dịch vụ ký số báo lỗi khi ký PDF.", cancellationToken).ConfigureAwait(false);
                default:
                    return await FailAsync(context, batch.Stop("Không kết nối được dịch vụ ký số."), cancellationToken).ConfigureAwait(false);
            }
        }

        var upload = await gateway.UploadAsync(fileName, pdf, cancellationToken).ConfigureAwait(false);
        switch (upload.Status)
        {
            case EmrUploadStatus.Failed:
                return await FailAsync(context, "Dịch vụ lưu tệp của HIS không nhận tệp.", cancellationToken).ConfigureAwait(false);
            case EmrUploadStatus.Unavailable:
                return await FailAsync(context, batch.Stop("Không gửi được tệp lên dịch vụ lưu tệp của HIS."), cancellationToken)
                    .ConfigureAwait(false);
        }

        submission.Uploaded(fileName, upload.FilePath!, ConsentFormService.Sha256(pdf), signed, batch.EmployeeId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var template = await templates.GetByIdAsync(form.TemplateId, cancellationToken).ConfigureAwait(false);
        var attachment = new EmrAttachment(
            submission.AttachmentId,
            mapping.DocumentTypeId,
            mapping.DocumentTypeCode,
            mapping.DocumentTypeName,
            mapping.FolderId,
            mapping.FolderGroupName,
            record.PatientId!,
            record.EncounterId!,
            encounterNo,
            patientCode,
            fileName,
            Path.GetFileNameWithoutExtension(fileName),
            ".pdf",
            upload.FilePath!,
            batch.EmployeeId,
            ParentKeyOf(encounterNo, mapping),
            form.FormNo,
            template?.Name ?? string.Empty);
        var write = await gateway.AttachAsync(attachment, cancellationToken).ConfigureAwait(false);
        return write.Status switch
        {
            EmrWriteStatus.Written => await SentAsync(context, "Đã gửi lên EMR.", cancellationToken).ConfigureAwait(false),
            EmrWriteStatus.Failed => await FailAsync(
                context, batch.Stop($"HIS không ghi được bản đính kèm ({write.Detail ?? "không rõ lý do"})."), cancellationToken).ConfigureAwait(false),
            _ => await FailAsync(context, batch.Stop("Không kết nối được CSDL HIS để ghi bản đính kèm."), cancellationToken).ConfigureAwait(false),
        };
    }

    private async Task<EmrSendItemDto> SentAsync(Sending context, string message, CancellationToken cancellationToken)
    {
        context.Submission.MarkSent(UserId, clock.UtcNow);
        formService.AddAudit(
            AuditActions.ConsentFormSentToEmr,
            context.Form.Id,
            string.Create(CultureInfo.InvariantCulture, $"Mã đính kèm {context.Submission.AttachmentId}"));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new EmrSendItemDto(context.Form.Id, context.Form.FormNo, EmrSendOutcome.Sent, message);
    }

    private async Task<EmrSendItemDto> FailAsync(Sending context, string message, CancellationToken cancellationToken)
    {
        context.Submission.MarkFailed(message, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new EmrSendItemDto(context.Form.Id, context.Form.FormNo, EmrSendOutcome.Failed, message);
    }

    private sealed record Sending(
        ConsentForm Form, EmrSubmission Submission, TemplateEmrMapping Mapping, string EncounterNo, string PatientCode);

    /// <summary>Thông tin chung của lô; lô dừng khi gặp lỗi mà các phiếu sau chắc chắn cũng gặp (HIS, dịch vụ lưu tệp, sai mã PIN).</summary>
    private sealed class Batch(string employeeId, string? serial, string? pin)
    {
        public string EmployeeId { get; } = employeeId;

        public string? Serial { get; } = serial;

        public string? Pin { get; } = pin;

        public string? StoppedReason { get; private set; }

        public string? StoppedField { get; private set; }

        public string Stop(string reason, string? field = null)
        {
            StoppedReason = reason;
            StoppedField = field;
            return reason;
        }
    }
}
