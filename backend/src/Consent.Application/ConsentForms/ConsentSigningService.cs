using System.Text.Json;
using System.Text.Json.Serialization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentTemplates;
using Consent.Application.SigningTimes;
using Consent.Domain.Auditing;
using Consent.Domain.ConsentForms;
using Consent.Domain.SigningTimes;
using Consent.Shared;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Consent.Application.ConsentForms;

/// <summary>
/// Ký tay trên điện thoại (quyết định 10, 11):
/// <list type="number">
/// <item>Nhân viên mở phiên ký: nhận token phiên ký chỉ dùng được để ký đúng phiếu đó (giao diện đóng phiên đăng nhập của
/// nhân viên trên máy, muốn thoát phải đăng nhập lại).</item>
/// <item>Người bệnh/người đại diện chọn Đồng ý/Từ chối và ký tay; máy chủ kiểm tra và chuẩn hóa ảnh chữ ký.</item>
/// <item>Nếu mẫu có các bước xác nhận trung gian (<c>signatures.steps</c>): nhân viên đúng vai trò của từng bước lần lượt
/// xác nhận bằng tài khoản (mỗi bước một người khác nhau).</item>
/// <item>Nhân viên có vai trò theo cấu hình mẫu xác nhận bằng tài khoản: phiếu hoàn tất, PDF đã ký được lưu (mã hóa) kèm
/// SHA-256.</item>
/// </list>
/// Phiếu hoàn tất chỉ có thể thu hồi (bắt buộc lý do), rồi lập phiếu thay thế.
/// <para>
/// Điểm chỉ thay chữ ký (quyết định 132, khi <see cref="SigningModeFingerprintOptions.Enabled"/>): trong phiên ký nhân viên mở
/// ngay trên máy của mình, người bệnh tự ký có thể đọc và đồng ý câu đồng ý có phiên bản rồi gửi ảnh xám một ngón tay thay
/// ảnh chữ ký (cả bộ chỉ lấy dấu một lần). Người đại diện, và phiên ký mở bằng mã QR trên điện thoại của người bệnh, chỉ ký tay.
/// </para>
/// </summary>
public sealed class ConsentSigningService(
    ConsentFormService formService,
    IConsentFormRepository forms,
    IRoleRepository roles,
    IUserRepository users,
    ITokenService tokens,
    IDocumentStore documents,
    IConsentPdfRenderer pdfRenderer,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IValidator<PatientSignatureRequest> signatureValidator,
    IValidator<RevokeConsentFormRequest> revokeValidator,
    ConsentEncounterService encounters,
    IOptions<SigningModeFingerprintOptions> fingerprintOptions,
    ApprovedSigningTimes signingTimes)
{
    private static readonly Error NotFound = Error.NotFound("consent_forms.not_found", "Không tìm thấy phiếu.");

    /// <summary>Giờ được duyệt không có thì không ghi vào nhật ký.</summary>
    private static readonly JsonSerializerOptions AuditJson = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private static readonly Error BundleNotFound = Error.NotFound("consent_forms.bundle_not_found", "Không tìm thấy bộ phiếu.");

    private static readonly Error FingerprintUnavailable = Error.BusinessRule(
        "consent_forms.fingerprint_disabled", "Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.");

    private static readonly Error FingerprintPatientOnly = Error.BusinessRule(
        "consent_forms.fingerprint_patient_only", "Chỉ người bệnh tự ký mới điểm chỉ được. Người đại diện vui lòng ký tay.");

    private static readonly Error FingerprintConsentOutdated = Error.BusinessRule(
        "consent_forms.fingerprint_consent_outdated", "Nội dung đồng ý đã thay đổi. Vui lòng ký tay.");

    /// <summary>
    /// Yêu cầu đang xử lý được điểm chỉ (quyết định 132): máy chủ đã bật điểm chỉ cho chế độ ký và token là token phiên ký nhân
    /// viên mở trên máy của mình (không phải phiên mở bằng mã QR trên điện thoại của người bệnh).
    /// </summary>
    private bool FingerprintAllowed => fingerprintOptions.Value.Enabled && currentUser.IsSigningOnDevice;

    /// <summary>Mở phiên ký cho người bệnh trên điện thoại (phiên mới thay phiên cũ).</summary>
    public async Task<Result<SigningSessionDto>> StartSigningAsync(Guid id, CancellationToken cancellationToken)
    {
        var form = await formService.LoadInScopeAsync(id, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return NotFound;
        }

        if (!form.CanStartSigning)
        {
            return InvalidStatus(form.Status == ConsentFormStatus.PendingSignature
                ? "Người bệnh đã ký phiếu này."
                : "Chỉ mở phiên ký được cho phiếu đang chờ ký.");
        }

        var userId = currentUser.UserId ?? throw new InvalidOperationException("Chưa xác định người dùng.");
        var sessionId = Guid.NewGuid();
        form.StartSigning(sessionId, clock.UtcNow);
        var token = tokens.CreateSigningToken(
            new SigningTokenClaims(userId, currentUser.UserName ?? string.Empty, [form.Id], sessionId, OnDevice: true));
        formService.AddAudit(AuditActions.ConsentFormSigningStarted, form.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SigningSessionDto(token.Value, token.ExpiresAtUtc, FingerprintConsent([form]));
    }

    /// <summary>
    /// Câu đồng ý lấy dấu vân tay gửi kèm phiên ký vừa mở trên máy của nhân viên (quyết định 132): chỉ khi máy chủ đã bật điểm
    /// chỉ cho chế độ ký và mọi phiếu của phiên do chính người bệnh ký; còn lại rỗng (màn hình ký chỉ có ký tay).
    /// </summary>
    private FingerprintConsentDto? FingerprintConsent(IReadOnlyList<ConsentForm> signable) =>
        fingerprintOptions.Value.Enabled && signable.All(f => f.SignerKind == ConsentSignerKind.Patient)
            ? FingerprintConsentDto.Current
            : null;

    /// <summary>
    /// Kiểm tra điểm chỉ gửi lên (quyết định 132) khi đã biết yêu cầu được điểm chỉ (<see cref="FingerprintAllowed"/>), theo thứ
    /// tự: mọi phiếu được ký do chính người bệnh ký, ngón tay hợp lệ, câu đồng ý đúng phiên bản đang dùng. Ảnh được kiểm tra sau,
    /// ở chỗ kiểm tra ảnh chữ ký.
    /// </summary>
    private static Result<FingerprintMark> CheckFingerprint(FingerprintSignatureRequest fingerprint, IEnumerable<ConsentForm> signing) =>
        signing.Any(f => f.SignerKind != ConsentSignerKind.Patient)
            ? FingerprintPatientOnly
            : FingerprintSigning.Mark(fingerprint.Finger, fingerprint.ConsentVersion, FingerprintConsentOutdated);

    /// <summary>
    /// Người bệnh (hoặc người đại diện đã chọn khi soạn phiếu) ký trong phiên ký đang mở. Chỉ chấp nhận token phiên ký
    /// của đúng phiếu và đúng phiên; mỗi phiên chỉ ký được một lần.
    /// </summary>
    public async Task<Result<PatientSignatureResultDto>> SignAsPatientAsync(
        Guid id, PatientSignatureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Token của bộ phiếu chỉ ký được cả bộ một lần (SignBundleAsPatientAsync), không ký lẻ từng phiếu.
        if (currentUser.SigningFormIds is not [var tokenFormId] || tokenFormId != id
            || currentUser.SigningSessionId is not { } sessionId)
        {
            return Error.Forbidden("consent_forms.signing_session_mismatch", "Phiên ký không dùng cho phiếu này.");
        }

        if (await signatureValidator.ValidateToErrorAsync(request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        // Điểm chỉ (quyết định 132): máy chủ chưa bật, hoặc phiên ký mở bằng mã QR trên điện thoại của người bệnh, thì từ chối.
        if (request.Fingerprint is not null && !FingerprintAllowed)
        {
            return FingerprintUnavailable;
        }

        var form = await forms.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return NotFound;
        }

        if (form.Status != ConsentFormStatus.PendingSignature)
        {
            return InvalidStatus("Phiếu không còn ở trạng thái chờ ký.");
        }

        if (form.PatientSignature is not null)
        {
            return InvalidStatus("Người bệnh đã ký phiếu này.");
        }

        if (form.SigningSessionId != sessionId)
        {
            return InvalidStatus("Phiên ký đã kết thúc hoặc đã được thay bằng phiên khác.");
        }

        FingerprintMark? fingerprint = null;
        if (request.Fingerprint is { } fingerprintRequest)
        {
            var mark = CheckFingerprint(fingerprintRequest, [form]);
            if (mark.IsFailure)
            {
                return mark.Error!;
            }

            fingerprint = mark.Value;
        }

        // Mẫu chỉ ký xác nhận: bỏ qua quyết định gửi lên; mẫu còn lại: bắt buộc chọn Đồng ý/Từ chối.
        var (_, version) = await formService.LoadTemplateAsync(form, cancellationToken).ConfigureAwait(false);
        var definition = ConsentTemplateService.ReadDefinition(version);
        var signatures = definition.Signatures;
        var requiresDecision = signatures?.RequiresDecision ?? true;
        if (requiresDecision && request.Decision is null)
        {
            return Error.ValidationField(
                "decision",
                $"Vui lòng chọn {signatures?.AgreeLabel ?? "Đồng ý"} hoặc {signatures?.RefuseLabel ?? "Từ chối"}.");
        }

        var decision = requiresDecision ? request.Decision : null;

        // Lời xác nhận: chỉ nhận khi mẫu có ô này; mẫu bắt buộc thì phải ghi (bấm câu gợi ý hoặc tự gõ).
        var statement = signatures?.Statement is not null && !string.IsNullOrWhiteSpace(request.Statement)
            ? request.Statement.Trim()
            : null;
        if (signatures?.Statement is { Required: true } required && statement is null)
        {
            var example = required.Suggestions is { Count: > 0 } suggestions ? $", ví dụ: “{suggestions[0]}”" : string.Empty;
            return Error.ValidationField("statement", $"Vui lòng ghi lời xác nhận{example}.");
        }

        var choices = SignerChoicesData(definition, form, request.Choices);
        if (choices.IsFailure)
        {
            return choices.Error!;
        }

        // Ảnh điểm chỉ giữ nguyên điểm ảnh xám (không cắt, không tô màu); ảnh chữ ký tay được cắt sát nét như trước.
        var normalized = fingerprint is null
            ? NormalizeSignature(request.Image)
            : FingerprintImage.Normalize(request.Fingerprint!.Image);
        if (normalized.IsFailure)
        {
            return normalized.Error!;
        }

        var (patient, representative) = await formService.ResolvePeopleAsync(form, cancellationToken).ConfigureAwait(false);
        var signerName = representative?.FullName ?? patient.FullName;
        var now = clock.UtcNow;
        var signature = fingerprint is null
            ? form.SignByPatient(
                sessionId, decision, signerName, normalized.Value, requestContext.UserAgent, currentUser.UserId, now, statement, choices.Value)
            : form.SignByPatient(
                sessionId,
                decision,
                signerName,
                normalized.Value,
                fingerprint,
                requestContext.UserAgent,
                currentUser.UserId,
                now,
                statement,
                choices.Value);
        // Phiếu ký tay giữ nguyên nội dung nhật ký như trước; điểm chỉ ghi thêm ngón tay và phiên bản câu đồng ý (không ghi ảnh).
        object signed = fingerprint is null
            ? new { decision = decision?.ToString(), signer = signature.Role.ToString() }
            : new
            {
                decision = decision?.ToString(),
                signer = signature.Role.ToString(),
                fingerprint = new { finger = fingerprint.Finger.ToString(), consentVersion = fingerprint.ConsentVersion },
            };
        formService.AddAudit(AuditActions.ConsentFormPatientSigned, form.Id, JsonSerializer.Serialize(signed));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new PatientSignatureResultDto(decision, signature.SignedAtUtc);
    }

    /// <summary>
    /// Nội dung phiếu kèm lựa chọn của người ký (câu <c>signerChoice</c> của mẫu, quyết định 105); <c>null</c> khi mẫu không có
    /// câu nào như vậy (giữ nguyên nội dung đã trình ký). Lỗi trả về theo tên trường, kèm tên mẫu khi ký cả bộ.
    /// </summary>
    private static Result<string?> SignerChoicesData(
        TemplateDefinition definition, ConsentForm form, IReadOnlyDictionary<string, string>? choices, string? templateName = null)
    {
        if (!definition.InputBlocks.Any(b => b.SignerChoice))
        {
            return (string?)null;
        }

        var evaluation = FormDataEvaluator.ApplySignerChoices(definition, FormDataEvaluator.ParseData(form.DataJson), choices);
        var signerKeys = definition.InputBlocks.Where(b => b.SignerChoice).Select(b => b.Key!).ToHashSet(StringComparer.Ordinal);
        var problems = evaluation.Errors.Where(e => signerKeys.Contains(e.Key)).ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
        if (problems.Count > 0)
        {
            var label = definition.InputBlocks.First(b => b.Key == problems.Keys.First()).Label;
            var where = templateName is null ? string.Empty : $" (phiếu “{templateName}”)";
            return Error.Validation("consent_forms.signer_choice_required", $"Vui lòng chọn: {label}{where}.", problems);
        }

        return evaluation.Data.ToJsonString();
    }

    /// <summary>
    /// Nhân viên xác nhận bước trung gian đang chờ (<paramref name="request"/> nêu rõ bước để tránh xác nhận nhầm khi hai
    /// người thao tác cùng lúc). Cần đúng vai trò của bước; một tài khoản chỉ xác nhận một bước trên phiếu.
    /// </summary>
    public async Task<Result<ConsentFormDetailDto>> ConfirmStepAsync(
        Guid id, ConfirmStepRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.StepKey))
        {
            return Error.ValidationField("stepKey", "Thiếu bước cần xác nhận.");
        }

        var signaturePng = await StaffSignatureAsync(request.Image, request.UseSpecimen, cancellationToken).ConfigureAwait(false);
        if (signaturePng.IsFailure)
        {
            return signaturePng.Error!;
        }

        var form = await formService.LoadInScopeAsync(id, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return NotFound;
        }

        var confirmed = await ConfirmStepCoreAsync(form, request.StepKey, signaturePng.Value, cancellationToken).ConfigureAwait(false);
        return confirmed.IsFailure
            ? confirmed.Error!
            : await formService.BuildDetailAsync(form, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<ConsentFormStepDto>> ConfirmStepCoreAsync(
        ConsentForm form, string stepKey, StaffSignature signaturePng, CancellationToken cancellationToken)
    {
        if (!form.CanComplete)
        {
            return InvalidStatus(form.Status == ConsentFormStatus.PendingSignature
                ? "Người bệnh chưa ký; các bước xác nhận chỉ thực hiện sau khi người bệnh ký."
                : "Chỉ xác nhận được phiếu đang chờ ký.");
        }

        var (_, version) = await formService.LoadTemplateAsync(form, cancellationToken).ConfigureAwait(false);
        var definition = ConsentTemplateService.ReadDefinition(version);
        var steps = await formService.BuildStepsAsync(form, definition, cancellationToken).ConfigureAwait(false);
        var step = steps.FirstOrDefault(s => s.Key == stepKey);
        if (step is null)
        {
            return Error.ValidationField("stepKey", "Mẫu phiếu không có bước xác nhận này.");
        }

        if (!step.IsNext)
        {
            return InvalidStatus(step.Confirmation is not null
                ? $"Bước \"{step.Label}\" đã được xác nhận."
                : $"Chưa đến lượt bước \"{step.Label}\"; hãy xác nhận các bước trước.");
        }

        if (!currentUser.IsInRole(step.RoleCode))
        {
            return Error.Forbidden(
                "consent_forms.signer_role_required", $"Bước \"{step.Label}\" cần nhân viên có vai trò {step.RoleName} xác nhận.");
        }

        var userId = currentUser.UserId ?? throw new InvalidOperationException("Chưa xác định người dùng.");
        if (form.StepSignatures.Any(s => s.UserId == userId))
        {
            return SameConfirmer;
        }

        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Không tìm thấy tài khoản người xác nhận.");
        var now = clock.UtcNow;
        var approved = await signingTimes
            .ForSigningAsync(form.Id, step.Key, userId, form.EarliestStaffSigningAtUtc, now, cancellationToken).ConfigureAwait(false);
        if (approved.IsFailure)
        {
            return approved.Error!;
        }

        if (await signingTimes.CheckLimitAsync(approved.Value, SigningLimitStart.Of(null, form.CreatedAtUtc), now, cancellationToken).ConfigureAwait(false)
            is { } overdue)
        {
            return overdue;
        }

        form.ConfirmStep(step.Key, userId, user.FullName, user.Title, signaturePng.Png, now, approved.Value?.ProposedAtUtc);
        approved.Value?.Use(now);
        formService.AddAudit(
            AuditActions.ConsentFormStepConfirmed,
            form.Id,
            approved.Value is { } time
                ? JsonSerializer.Serialize(new { step = step.Key, signature = signaturePng.Source, approvedAtUtc = time.ProposedAtUtc })
                : JsonSerializer.Serialize(new { step = step.Key, signature = signaturePng.Source }));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return step;
    }

    /// <summary>
    /// Phía bệnh viện xác nhận bằng tài khoản (người có vai trò theo cấu hình mẫu) sau khi người bệnh đã ký: dựng PDF bản
    /// cuối có ảnh chữ ký, lưu file (mã hóa) kèm SHA-256 và khóa phiếu.
    /// </summary>
    public async Task<Result<ConsentFormDetailDto>> CompleteAsync(
        Guid id, CompleteConsentFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var signaturePng = await StaffSignatureAsync(request.Image, request.UseSpecimen, cancellationToken).ConfigureAwait(false);
        if (signaturePng.IsFailure)
        {
            return signaturePng.Error!;
        }

        var form = await formService.LoadInScopeAsync(id, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return NotFound;
        }

        var completed = await CompleteCoreAsync(
                form,
                signaturePng.Value,
                request.AcceptOutOfOrder,
                token => encounters.ResolveAsync(form.PatientId, request.EncounterNo, request.EncounterDate, token),
                cancellationToken)
            .ConfigureAwait(false);
        if (completed.IsFailure)
        {
            return completed.Error!;
        }

        // Phiếu đã lưu; hồ sơ chưa có mã y tế thì điền mã người bệnh trên HIS của lượt vừa gắn, lưu riêng (quyết định 127).
        await encounters.FillPatientCodeAfterCompletionAsync(form.PatientId, completed.Value, cancellationToken).ConfigureAwait(false);
        return await formService.BuildDetailAsync(form, cancellationToken).ConfigureAwait(false);
    }

    /// <param name="resolveEncounter">
    /// Lượt tiếp nhận gắn vào phiếu (quyết định 25); chỉ gọi sau khi đã kiểm tra người xác nhận đúng vai trò và đủ bước, để
    /// không tra HIS khi không cần.
    /// </param>
    /// <returns>Lượt tiếp nhận đã gắn (null khi bệnh viện tắt gắn lượt tiếp nhận).</returns>
    private async Task<Result<ResolvedEncounter?>> CompleteCoreAsync(
        ConsentForm form,
        StaffSignature signaturePng,
        bool acceptOutOfOrder,
        Func<CancellationToken, Task<Result<ResolvedEncounter?>>> resolveEncounter,
        CancellationToken cancellationToken)
    {
        if (!form.CanComplete)
        {
            return InvalidStatus(form.Status == ConsentFormStatus.PendingSignature
                ? "Người bệnh chưa ký; phía bệnh viện chỉ xác nhận sau khi người bệnh ký."
                : "Chỉ hoàn tất được phiếu đang chờ ký.");
        }

        var (template, version) = await formService.LoadTemplateAsync(form, cancellationToken).ConfigureAwait(false);
        var steps = await formService.BuildStepsAsync(form, ConsentTemplateService.ReadDefinition(version), cancellationToken)
            .ConfigureAwait(false);
        var stepKeys = steps.Select(s => s.Key).ToList();
        if (steps.FirstOrDefault(s => s.Confirmation is null) is { } waiting)
        {
            return InvalidStatus($"Còn bước xác nhận chưa thực hiện: {waiting.Label}.");
        }

        if (!currentUser.IsInRole(template.HospitalSignerRoleCode))
        {
            var allRoles = await roles.ListAsync(cancellationToken).ConfigureAwait(false);
            var roleName = allRoles.FirstOrDefault(r => r.Code == template.HospitalSignerRoleCode)?.Name ?? template.HospitalSignerRoleCode;
            return Error.Forbidden(
                "consent_forms.signer_role_required", $"Phiếu này cần nhân viên có vai trò {roleName} xác nhận.");
        }

        var userId = currentUser.UserId ?? throw new InvalidOperationException("Chưa xác định người dùng.");
        if (form.StepSignatures.Any(s => s.UserId == userId))
        {
            return SameConfirmer;
        }

        var approved = await signingTimes
            .ForSigningAsync(form.Id, null, userId, form.EarliestStaffSigningAtUtc, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (approved.IsFailure)
        {
            return approved.Error!;
        }

        var resolved = await resolveEncounter(cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return resolved.Error!;
        }

        var encounter = resolved.Value?.Encounter;
        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Không tìm thấy tài khoản người xác nhận.");
        var now = clock.UtcNow;
        var limitStart = SigningLimitStart.Of(encounter?.ReceivedAt, form.CreatedAtUtc);
        if (await signingTimes.CheckLimitAsync(approved.Value, limitStart, now, cancellationToken).ConfigureAwait(false) is { } overdue)
        {
            return overdue;
        }

        var order = await signingTimes
            .CheckOrderAsync(approved.Value, acceptOutOfOrder, form, template.Code, encounter?.ReceivedAt, cancellationToken).ConfigureAwait(false);
        if (order.IsFailure)
        {
            return order.Error!;
        }

        var approvedAt = approved.Value?.ProposedAtUtc;
        var confirmation = new ConsentPdfConfirmation(
            user.FullName, user.Title, (approvedAt ?? now).ToOffset(ConsentFormService.VietnamOffset), signaturePng.Png);
        var document = await formService.BuildPdfDocumentAsync(form, confirmation, cancellationToken).ConfigureAwait(false);
        var pdf = pdfRenderer.Render(document with { Encounter = encounter ?? document.Encounter });
        var sha256 = ConsentFormService.Sha256(pdf);
        // Lưu file trước; nếu lưu CSDL thất bại thì chỉ còn một file thừa (không ảnh hưởng dữ liệu).
        var key = await documents.SaveAsync($"{form.FormNo}.pdf", pdf, cancellationToken).ConfigureAwait(false);

        form.Complete(userId, user.FullName, user.Title, signaturePng.Png, key, sha256, pdf.LongLength, now, stepKeys, encounter, approvedAt);
        approved.Value?.Use(now);
        // Lượt chọn từ danh sách gợi ý theo họ tên, năm sinh (quyết định 126) được đánh dấu trong nhật ký để tra soát về sau.
        formService.AddAudit(
            AuditActions.ConsentFormCompleted,
            form.Id,
            resolved.Value is { SuggestedByName: true }
                ? JsonSerializer.Serialize(new { sha256, signature = signaturePng.Source, encounter = encounter?.Number, approvedAtUtc = approvedAt, encounterSuggestedByName = true }, AuditJson)
                : JsonSerializer.Serialize(new { sha256, signature = signaturePng.Source, encounter = encounter?.Number, approvedAtUtc = approvedAt }, AuditJson));
        if (order.Value is { } issue)
        {
            formService.AddAudit(AuditActions.SigningOrderAccepted, form.Id, JsonSerializer.Serialize(new { number = form.FormNo, issue }, AuditJson));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return resolved.Value;
    }

    /// <summary>
    /// Mở một phiên ký cho cả bộ phiếu (quyết định 23): mọi phiếu trong bộ đang chờ người bệnh ký nhận cùng mã phiên; token
    /// phiên ký liệt kê đúng các phiếu đó. Các phiếu phải cùng một người ký (người bệnh, hoặc cùng một người đại diện).
    /// </summary>
    public async Task<Result<BundleSigningSessionDto>> StartBundleSigningAsync(Guid bundleId, CancellationToken cancellationToken)
    {
        var bundle = await formService.LoadBundleInScopeAsync(bundleId, cancellationToken).ConfigureAwait(false);
        if (bundle.Count == 0)
        {
            return BundleNotFound;
        }

        var signable = bundle.Where(f => f.CanStartSigning).ToList();
        if (signable.Count == 0)
        {
            return InvalidStatus("Không có phiếu nào trong bộ đang chờ người bệnh ký; hãy trình ký các phiếu trước.");
        }

        if (ConsentFormService.HasMixedSigners(signable))
        {
            return Error.BusinessRule("consent_forms.bundle_mixed_signers", ConsentFormService.MixedSignersMessage);
        }

        var userId = currentUser.UserId ?? throw new InvalidOperationException("Chưa xác định người dùng.");
        var sessionId = Guid.NewGuid();
        var now = clock.UtcNow;
        foreach (var form in signable)
        {
            form.StartSigning(sessionId, now);
            formService.AddAudit(
                AuditActions.ConsentFormSigningStarted, form.Id, JsonSerializer.Serialize(new { bundle = bundleId, forms = signable.Count }));
        }

        List<Guid> formIds = [.. signable.Select(f => f.Id)];
        var token = tokens.CreateSigningToken(
            new SigningTokenClaims(userId, currentUser.UserName ?? string.Empty, formIds, sessionId, OnDevice: true));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BundleSigningSessionDto(token.Value, token.ExpiresAtUtc, formIds, FingerprintConsent(signable));
    }

    /// <summary>
    /// Người bệnh (hoặc người đại diện) ký một lần cho cả bộ (phương án b): một ảnh chữ ký và một lời xác nhận áp cho mọi
    /// phiếu trong phiên ký; phiếu nào hỏi Đồng ý/Không đồng ý thì có quyết định riêng. Kiểm tra hết rồi mới ghi, mọi phiếu
    /// được ký cùng một thời điểm (in trên PDF là "ký chung một lần").
    /// </summary>
    public async Task<Result<BundlePatientSignatureResultDto>> SignBundleAsPatientAsync(
        BundlePatientSignatureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.SigningFormIds is not { Count: > 0 } formIds || currentUser.SigningSessionId is not { } sessionId)
        {
            return Error.Forbidden("consent_forms.signing_session_mismatch", "Phiên ký không dùng cho bộ phiếu này.");
        }

        if (request.Statement is { Length: > ConsentSignature.StatementMaxLength })
        {
            return Error.ValidationField("statement", $"Lời xác nhận tối đa {ConsentSignature.StatementMaxLength} ký tự.");
        }

        if (request.Decisions?.Values.Any(d => !Enum.IsDefined(d)) == true)
        {
            return Error.ValidationField("decisions", "Quyết định không hợp lệ.");
        }

        // Điểm chỉ một lần cho cả bộ (quyết định 132): không gửi kèm chữ ký tay; máy chủ chưa bật, hoặc phiên ký mở bằng mã QR
        // trên điện thoại của người bệnh, thì từ chối.
        if (request.Fingerprint is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.Image))
            {
                return FingerprintSigning.BothSent;
            }

            if (!FingerprintAllowed)
            {
                return FingerprintUnavailable;
            }
        }

        var loaded = new List<(ConsentForm Form, TemplateSignatures? Signatures, string TemplateName)>(formIds.Count);
        var choiceData = new Dictionary<Guid, string?>();
        foreach (var formId in formIds)
        {
            var form = await forms.GetByIdAsync(formId, cancellationToken).ConfigureAwait(false);
            if (form is null)
            {
                return NotFound;
            }

            if (form.Status != ConsentFormStatus.PendingSignature || form.PatientSignature is not null)
            {
                return InvalidStatus($"Phiếu {form.FormNo} không còn chờ người bệnh ký.");
            }

            if (form.SigningSessionId != sessionId)
            {
                return InvalidStatus("Phiên ký đã kết thúc hoặc đã được thay bằng phiên khác.");
            }

            var (template, version) = await formService.LoadTemplateAsync(form, cancellationToken).ConfigureAwait(false);
            var definition = ConsentTemplateService.ReadDefinition(version);
            var formChoices = request.Choices is not null && request.Choices.TryGetValue(form.Id, out var given) ? given : null;
            var data = SignerChoicesData(definition, form, formChoices, template.Name);
            if (data.IsFailure)
            {
                return data.Error!;
            }

            choiceData[form.Id] = data.Value;
            loaded.Add((form, definition.Signatures, template.Name));
        }

        if (loaded.Select(x => x.Form.BundleId).Distinct().Count() > 1)
        {
            return Error.Forbidden("consent_forms.signing_session_mismatch", "Phiên ký không dùng cho bộ phiếu này.");
        }

        FingerprintMark? fingerprint = null;
        if (request.Fingerprint is { } fingerprintRequest)
        {
            var mark = CheckFingerprint(fingerprintRequest, loaded.Select(x => x.Form));
            if (mark.IsFailure)
            {
                return mark.Error!;
            }

            fingerprint = mark.Value;
        }

        var decisions = new Dictionary<Guid, ConsentDecision?>();
        foreach (var (form, signatures, templateName) in loaded)
        {
            if (signatures?.RequiresDecision ?? true)
            {
                if (request.Decisions?.TryGetValue(form.Id, out var decision) != true)
                {
                    return Error.ValidationField(
                        "decisions",
                        $"Vui lòng chọn {signatures?.AgreeLabel ?? "Đồng ý"} hoặc {signatures?.RefuseLabel ?? "Từ chối"} cho phiếu “{templateName}”.");
                }

                decisions[form.Id] = decision;
            }
            else
            {
                decisions[form.Id] = null;
            }
        }

        // Một lời xác nhận cho cả bộ: bắt buộc nếu có phiếu bắt buộc; chỉ lưu vào phiếu có ô lời xác nhận.
        var statement = string.IsNullOrWhiteSpace(request.Statement) ? null : request.Statement.Trim();
        if (statement is null && loaded.FirstOrDefault(x => x.Signatures?.Statement is { Required: true }).Signatures?.Statement is { } required)
        {
            var example = required.Suggestions is { Count: > 0 } suggestions ? $", ví dụ: “{suggestions[0]}”" : string.Empty;
            return Error.ValidationField("statement", $"Vui lòng ghi lời xác nhận{example}.");
        }

        // Một ảnh cho cả bộ: ảnh điểm chỉ giữ nguyên điểm ảnh xám; ảnh chữ ký tay được cắt sát nét như trước.
        var normalized = fingerprint is null
            ? NormalizeSignature(request.Image)
            : FingerprintImage.Normalize(request.Fingerprint!.Image);
        if (normalized.IsFailure)
        {
            return normalized.Error!;
        }

        var now = clock.UtcNow;
        List<string> formNos = [.. loaded.Select(x => x.Form.FormNo)];
        var signed = new List<BundleSignedFormDto>(loaded.Count);
        foreach (var (form, signatures, _) in loaded)
        {
            var (patient, representative) = await formService.ResolvePeopleAsync(form, cancellationToken).ConfigureAwait(false);
            var decision = decisions[form.Id];
            var signerName = representative?.FullName ?? patient.FullName;
            var formStatement = signatures?.Statement is not null ? statement : null;
            var signature = fingerprint is null
                ? form.SignByPatient(
                    sessionId,
                    decision,
                    signerName,
                    normalized.Value,
                    requestContext.UserAgent,
                    currentUser.UserId,
                    now,
                    formStatement,
                    choiceData[form.Id])
                : form.SignByPatient(
                    sessionId,
                    decision,
                    signerName,
                    normalized.Value,
                    fingerprint,
                    requestContext.UserAgent,
                    currentUser.UserId,
                    now,
                    formStatement,
                    choiceData[form.Id]);
            // Phiếu ký tay giữ nguyên nội dung nhật ký như trước; điểm chỉ ghi thêm ngón tay và phiên bản câu đồng ý (không ghi ảnh).
            object details = fingerprint is null
                ? new { decision = decision?.ToString(), signer = signature.Role.ToString(), bundle = form.BundleId, signedTogether = formNos }
                : new
                {
                    decision = decision?.ToString(),
                    signer = signature.Role.ToString(),
                    bundle = form.BundleId,
                    signedTogether = formNos,
                    fingerprint = new { finger = fingerprint.Finger.ToString(), consentVersion = fingerprint.ConsentVersion },
                };
            formService.AddAudit(AuditActions.ConsentFormPatientSigned, form.Id, JsonSerializer.Serialize(details));
            signed.Add(new BundleSignedFormDto(form.Id, form.FormNo, decision));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BundlePatientSignatureResultDto(now, signed);
    }

    /// <summary>
    /// Nhân viên xác nhận một lần các phiếu trong bộ đang đến lượt mình (bước trung gian đúng vai trò, hoặc xác nhận cuối),
    /// bằng một chữ ký (chữ ký mẫu hoặc vẽ). Mỗi phiếu xử lý và lưu riêng; phiếu không làm được được báo lại kèm lý do.
    /// </summary>
    public async Task<Result<ConfirmBundleResultDto>> ConfirmBundleAsync(
        Guid bundleId, ConfirmBundleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var signaturePng = await StaffSignatureAsync(request.Image, request.UseSpecimen, cancellationToken).ConfigureAwait(false);
        if (signaturePng.IsFailure)
        {
            return signaturePng.Error!;
        }

        var bundle = await formService.LoadBundleInScopeAsync(bundleId, cancellationToken).ConfigureAwait(false);
        if (bundle.Count == 0)
        {
            return BundleNotFound;
        }

        // Xem trước các phiếu sẽ xác nhận bước hay hoàn tất: có phiếu hoàn tất thì lượt tiếp nhận (quyết định 25) được kiểm tra
        // một lần cho cả bộ trước khi ghi gì, chọn sai thì không phiếu nào bị đổi.
        var plan = new List<(ConsentForm Form, string TemplateCode, TemplateDefinition Definition, ConsentFormStepDto? Step, bool Complete)>();
        foreach (var form in bundle.Where(f => f.CanComplete))
        {
            var (template, version) = await formService.LoadTemplateAsync(form, cancellationToken).ConfigureAwait(false);
            var definition = ConsentTemplateService.ReadDefinition(version);
            var steps = await formService.BuildStepsAsync(form, definition, cancellationToken).ConfigureAwait(false);
            var actions = formService.BuildActions(form, template, steps, hasReplacement: false);
            if (actions.CanConfirmStep && steps.FirstOrDefault(s => s.IsNext) is { } step)
            {
                plan.Add((form, template.Code, definition, step, false));
            }
            else if (actions.CanConfirm)
            {
                plan.Add((form, template.Code, definition, null, true));
            }
        }

        Result<ResolvedEncounter?> encounter = (ResolvedEncounter?)null;
        if (plan.Exists(p => p.Complete))
        {
            encounter = await encounters.ResolveAsync(bundle[0].PatientId, request.EncounterNo, request.EncounterDate, cancellationToken)
                .ConfigureAwait(false);
            if (encounter.IsFailure)
            {
                return encounter.Error!;
            }

            if (!request.AcceptOutOfOrder
                && await OutOfOrderInBundleAsync(
                    plan.Where(p => p.Complete).Select(p => (p.Form, p.TemplateCode)), encounter.Value?.Encounter.ReceivedAt, cancellationToken)
                    .ConfigureAwait(false) is { } outOfOrder)
            {
                return outOfOrder;
            }
        }

        var confirmed = new List<BundleConfirmedFormDto>();
        var failed = new List<BundleConfirmFailureDto>();
        foreach (var (form, _, definition, step, complete) in plan)
        {
            if (step is not null)
            {
                var result = await ConfirmStepCoreAsync(form, step.Key, signaturePng.Value, cancellationToken).ConfigureAwait(false);
                Record(form, result.IsSuccess, "step", step.Label, result.Error);
            }
            else if (complete)
            {
                var result = await CompleteCoreAsync(
                        form, signaturePng.Value, request.AcceptOutOfOrder, _ => Task.FromResult(encounter), cancellationToken)
                    .ConfigureAwait(false);
                Record(form, result.IsSuccess, "completed", definition.Signatures?.Hospital ?? "Xác nhận của bệnh viện", result.Error);
            }
        }

        if (confirmed.Count == 0 && failed.Count == 0)
        {
            return Error.BusinessRule("consent_forms.bundle_nothing_to_confirm", "Không có phiếu nào trong bộ đang chờ bạn xác nhận.");
        }

        // Các phiếu hoàn tất đã lưu; hồ sơ chưa có mã y tế thì điền một lần theo lượt vừa gắn, lưu riêng (quyết định 127).
        if (confirmed.Exists(c => c.Action == "completed"))
        {
            await encounters.FillPatientCodeAfterCompletionAsync(bundle[0].PatientId, encounter.Value, cancellationToken).ConfigureAwait(false);
        }

        return new ConfirmBundleResultDto(confirmed, failed);

        void Record(ConsentForm form, bool success, string action, string label, Error? error)
        {
            if (success)
            {
                confirmed.Add(new BundleConfirmedFormDto(form.Id, form.FormNo, action, label));
            }
            else
            {
                failed.Add(new BundleConfirmFailureDto(form.Id, form.FormNo, error?.Message ?? "Không xác nhận được phiếu."));
            }
        }
    }

    /// <summary>
    /// Phiếu đầu tiên trong bộ sai thứ tự thời gian (quyết định 186): hỏi người ký một lần trước khi ghi, để không phiếu nào được ký dở dang.
    /// Phiếu có đề xuất thời gian ký thì để lúc ký từng phiếu xử lý.
    /// </summary>
    private async Task<Error?> OutOfOrderInBundleAsync(
        IEnumerable<(ConsentForm Form, string TemplateCode)> completing, DateTimeOffset? receivedAt, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Chưa xác định người dùng.");
        foreach (var (form, templateCode) in completing)
        {
            var approved = await signingTimes
                .ForSigningAsync(form.Id, null, userId, form.EarliestStaffSigningAtUtc, clock.UtcNow, cancellationToken).ConfigureAwait(false);
            if (approved.IsSuccess
                && (await signingTimes.CheckOrderAsync(approved.Value, false, form, templateCode, receivedAt, cancellationToken).ConfigureAwait(false)).Error
                    is { } error)
            {
                return error;
            }
        }

        return null;
    }

    /// <summary>Thu hồi phiếu đã hoàn tất (bắt buộc lý do). Muốn thay đổi nội dung thì lập phiếu thay thế.</summary>
    public async Task<Result<ConsentFormDetailDto>> RevokeAsync(Guid id, RevokeConsentFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await revokeValidator.ValidateToErrorAsync(request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        var form = await formService.LoadInScopeAsync(id, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return NotFound;
        }

        if (!form.CanRevoke)
        {
            return InvalidStatus("Chỉ thu hồi được phiếu đã hoàn tất.");
        }

        form.Revoke(request.Reason!, clock.UtcNow);
        formService.AddAudit(AuditActions.ConsentFormRevoked, form.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await formService.BuildDetailAsync(form, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Kiểm tra và chuẩn hóa ảnh chữ ký tay (người bệnh hoặc nhân viên): Base64 PNG, không quá lớn, có nét ký đủ dài.
    /// Trả về ảnh PNG xám đã cắt sát nét ký.
    /// </summary>
    /// <summary>Chữ ký của nhân viên xác nhận và nguồn của nó (ghi nhật ký): "specimen" = chữ ký mẫu đã lưu, "drawn" = vẽ khi ký.</summary>
    private sealed record StaffSignature(byte[] Png, string Source);

    /// <summary>
    /// Chữ ký của nhân viên khi xác nhận: chữ ký mẫu đã lưu của tài khoản (không cần vẽ), hoặc ảnh vẽ trong khung ký khi
    /// tài khoản chưa có chữ ký mẫu hoặc người ký chọn ký tay lần này.
    /// </summary>
    private async Task<Result<StaffSignature>> StaffSignatureAsync(string? image, bool useSpecimen, CancellationToken cancellationToken)
    {
        if (useSpecimen)
        {
            var user = currentUser.UserId is { } userId ? await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false) : null;
            return user?.SignatureSpecimenPng is { } specimen
                ? new StaffSignature(specimen, "specimen")
                : Error.ValidationField("image", "Tài khoản chưa có chữ ký mẫu. Vui lòng ký vào khung ký.");
        }

        var drawn = NormalizeSignature(image);
        return drawn.IsFailure ? drawn.Error! : new StaffSignature(drawn.Value, "drawn");
    }

    internal static Result<byte[]> NormalizeSignature(string? image)
    {
        if (string.IsNullOrWhiteSpace(image))
        {
            return Error.ValidationField("image", "Vui lòng ký vào khung ký.");
        }

        if (image.Length > PatientSignatureRequestValidator.MaxImageLength)
        {
            return Error.ValidationField("image", "Ảnh chữ ký quá lớn.");
        }

        var decoded = DecodeImage(image);
        if (decoded is null)
        {
            return Error.ValidationField("image", "Ảnh chữ ký không đúng định dạng PNG.");
        }

        var normalized = SignatureImage.Normalize(decoded);
        if (normalized.IsBlank)
        {
            return Error.BusinessRule("consent_forms.signature_blank", normalized.Error!);
        }

        return normalized.IsValid ? normalized.Png! : Error.ValidationField("image", normalized.Error!);
    }

    /// <summary>Nhận Base64, có hoặc không có tiền tố <c>data:image/png;base64,</c> (ảnh chữ ký và ảnh điểm chỉ).</summary>
    internal static byte[]? DecodeImage(string image)
    {
        const string DataUrlPrefix = "data:image/png;base64,";
        var base64 = image.StartsWith(DataUrlPrefix, StringComparison.Ordinal) ? image[DataUrlPrefix.Length..] : image;
        var buffer = new byte[(base64.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(base64, buffer, out var written) ? buffer[..written] : null;
    }

    private static Error SameConfirmer =>
        Error.BusinessRule(
            "consent_forms.same_confirmer",
            "Tài khoản của bạn đã xác nhận một bước trên phiếu này; mỗi bước cần một người khác xác nhận.");

    private static Error InvalidStatus(string message) => Error.Conflict("consent_forms.invalid_status", message);
}
