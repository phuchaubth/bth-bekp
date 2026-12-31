using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Patients;
using Consent.Application.Settings;
using Consent.Application.SigningTimes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Patients;
using Consent.Domain.SigningTimes;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

/// <summary>
/// Phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho điều dưỡng (QT-KNGT/BM10, quyết định 137).
/// <list type="bullet">
/// <item>Điều dưỡng (<see cref="Permissions.AssessmentsRecord"/>) lập phiếu sau khi người bệnh đã được tiếp nhận: phải chọn lượt
/// tiếp nhận trên HIS của người bệnh, mỗi lượt một phiếu. Không lấy được lượt tiếp nhận từ HIS thì lập kèm lý do (máy chủ tự tra
/// lại HIS, không tin phía trình duyệt). Bệnh viện tắt việc gắn lượt tiếp nhận thì lập không cần lượt.</item>
/// <item>Phiếu mới điền sẵn các mục ít thay đổi theo phiếu đã hoàn tất lần trước của người bệnh
/// (<see cref="OutpatientAssessmentDefinitions.InheritedKeys"/>) để giảm nhập liệu; các mục còn lại nhận định lại mỗi lần. Câu Có/Không
/// chưa có dữ liệu kế thừa thì chọn sẵn "Không".</item>
/// <item>Điều dưỡng lưu nháp, ký hoàn tất (tài khoản đang đăng nhập, kèm chữ ký mẫu đã lưu hoặc ký tay trên màn hình); hoàn tất
/// thì khóa, cần sửa thì mở lại kèm lý do rồi ký lại. Không có chữ ký người bệnh.</item>
/// <item>Bác sĩ (<see cref="Permissions.AssessmentsRecordDoctor"/>) lập phiếu dành cho bác sĩ trước khi khám (quyết định 165) cùng cách
/// lập, ký, mở lại; mỗi lượt một phiếu bác sĩ. Mức nguy cơ dinh dưỡng điền sẵn theo phiếu điều dưỡng đã ký cùng lượt, bác sĩ xem và sửa
/// được; điều dưỡng chưa ký thì bác sĩ tự chọn. Điều dưỡng không sửa được phiếu bác sĩ và ngược lại.</item>
/// <item>Xem, in (<see cref="Permissions.AssessmentsRead"/>) theo khoa của tài khoản, toàn viện khi có
/// <see cref="Permissions.ScopeAllDepartments"/>. Xem chi tiết, in, lập, ký, mở lại, xóa đều ghi nhật ký.</item>
/// </list>
/// </summary>
public sealed class OutpatientAssessmentService(
    IOutpatientAssessmentRepository assessments,
    IOutpatientAssessmentNumberGenerator numbers,
    IPatientRepository patients,
    IDepartmentRepository departments,
    IUserRepository users,
    ConsentEncounterService encounters,
    EncounterSettingsService encounterSettings,
    SettingsService settings,
    AssessmentSettingsService assessmentSettings,
    IConsentPdfRenderer pdfRenderer,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock,
    ApprovedSigningTimes signingTimes,
    AssessmentPriorSteps priorSteps)
{
    public const int MaxKeywordLength = 100;
    public const int MaxPageSize = 100;

    /// <summary>Khoảng ngày lập dài nhất của một lần lọc danh sách.</summary>
    public const int MaxListDays = 366;

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private static readonly Error NotFound = Error.NotFound("assessments.not_found", "Không tìm thấy phiếu nhận định.");

    private static readonly Error NoRecordPermission = Error.Forbidden(
        "assessments.forbidden", "Tài khoản không có quyền lập phiếu nhận định ban đầu ngoại trú.");

    internal static readonly Error NoReadPermission = Error.Forbidden(
        "assessments.forbidden", "Tài khoản không có quyền xem phiếu nhận định ban đầu ngoại trú.");

    internal bool CanRecord(OutpatientAssessmentKind kind) => currentUser.HasPermission(
        kind == OutpatientAssessmentKind.Doctor ? Permissions.AssessmentsRecordDoctor : Permissions.AssessmentsRecord);

    private bool CanRecordAny => CanRecord(OutpatientAssessmentKind.Nurse) || CanRecord(OutpatientAssessmentKind.Doctor);

    internal bool CanRead => CanRecordAny || currentUser.HasPermission(Permissions.AssessmentsRead);

    internal bool ScopeAll => currentUser.HasPermission(Permissions.ScopeAllDepartments);

    private DateTimeOffset Now => clock.UtcNow;

    private DateOnly Today => DateOnly.FromDateTime(Now.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    public async Task<Result<OutpatientAssessmentContextDto>> GetContextAsync(CancellationToken cancellationToken)
    {
        if (!CanRead)
        {
            return NoReadPermission;
        }

        return new OutpatientAssessmentContextDto(
            CanRecord(OutpatientAssessmentKind.Nurse),
            CanRead,
            await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false),
            CanRecord(OutpatientAssessmentKind.Doctor));
    }

    public async Task<Result<PagedResult<OutpatientAssessmentListItemDto>>> SearchAsync(
        OutpatientAssessmentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CanRead)
        {
            return NoReadPermission;
        }

        var keyword = string.IsNullOrWhiteSpace(query.Keyword) ? null : query.Keyword.Trim();
        if (keyword is { Length: > MaxKeywordLength })
        {
            return Error.ValidationField("keyword", $"Từ khóa tối đa {MaxKeywordLength} ký tự.");
        }

        if (query is { From: { } from, To: { } to } && (to < from || to.DayNumber - from.DayNumber >= MaxListDays))
        {
            return Error.ValidationField("from", $"Khoảng ngày không hợp lệ (từ ngày không sau đến ngày, tối đa {MaxListDays} ngày).");
        }

        IReadOnlyList<Guid>? scope = ScopeAll ? null : currentUser.DepartmentIds;
        if (query.DepartmentId is { } departmentId)
        {
            // Lọc theo một khoa: chỉ trong các khoa được xem.
            scope = scope is null || scope.Contains(departmentId) ? [departmentId] : [];
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var found = await assessments.SearchAsync(
            new OutpatientAssessmentSearch(scope, query.Status, StartOf(query.From), StartOf(query.To?.AddDays(1)), keyword, query.Kind),
            page,
            pageSize,
            cancellationToken).ConfigureAwait(false);
        return new PagedResult<OutpatientAssessmentListItemDto>(
            [.. found.Items.Select(ToListItem)], found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>
    /// Lượt tiếp nhận của người bệnh trong ngày (mặc định hôm nay) để chọn khi lập phiếu; lượt đã có phiếu nhận định cùng loại thì kèm số
    /// phiếu (kèm mã phiếu khi tài khoản xem được phiếu đó).
    /// </summary>
    public async Task<Result<AssessmentEncounterListDto>> ListEncountersAsync(
        Guid patientId, DateOnly? date, OutpatientAssessmentKind kind, CancellationToken cancellationToken)
    {
        if (!CanRecord(kind))
        {
            return NoRecordPermission;
        }

        var day = date ?? Today;
        if (day > Today)
        {
            return Error.ValidationField("date", "Ngày tiếp nhận không sau hôm nay.");
        }

        var patient = await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false);
        if (patient is null)
        {
            return Error.ValidationField("patientId", "Không tìm thấy người bệnh.");
        }

        if (!patient.IsActive)
        {
            return PatientService.Inactive;
        }

        if (!await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false))
        {
            return new AssessmentEncounterListDto(AssessmentEncounterStatus.Disabled, day, [], false, null, await UnattachedStepsAsync(mustAttach: false).ConfigureAwait(false));
        }

        var listed = await encounters.ListForPatientAsync(patientId, day, day, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed.Error!.Code switch
            {
                ConsentEncounterService.UnavailableCode =>
                    new AssessmentEncounterListDto(
                        AssessmentEncounterStatus.Unavailable, day, [], false, listed.Error.Message, await UnattachedStepsAsync(mustAttach: true).ConfigureAwait(false)),
                ConsentEncounterService.NoPatientKeyCode =>
                    new AssessmentEncounterListDto(AssessmentEncounterStatus.NoPatientKey, day, [], false, listed.Error.Message, []),
                _ => listed.Error,
            };
        }

        var existing = await assessments
            .ListByEncountersAsync(patientId, kind, [.. listed.Value.Items.Select(e => e.EncounterNo)], cancellationToken)
            .ConfigureAwait(false);
        var check = await priorSteps
            .LoadAsync(patientId, kind, [.. listed.Value.Items.Select(e => e.EncounterNo)], mustAttach: true, cancellationToken)
            .ConfigureAwait(false);
        var rules = await assessmentSettings.GetAsync(cancellationToken).ConfigureAwait(false);
        List<AssessmentEncounterDto> items =
        [
            .. listed.Value.Items.Select(e =>
            {
                var taken = existing.FirstOrDefault(a => string.Equals(a.EncounterNo, e.EncounterNo, StringComparison.OrdinalIgnoreCase));
                return new AssessmentEncounterDto(
                    e.EncounterNo,
                    e.ReceivedAt,
                    e.Place,
                    e.ReceivedBy,
                    taken is not null && InScope(taken) ? taken.Id : null,
                    taken?.Number,
                    taken?.Status,
                    e.HisPatient,
                    check.For(e.EncounterNo, e.ReceivedAt),
                    IsLate(e.ReceivedAt, rules),
                    IsTooOld(e.ReceivedAt, rules));
            }),
        ];
        return new AssessmentEncounterListDto(AssessmentEncounterStatus.Found, day, items, listed.Value.SuggestedByName, null, []);

        Task<IReadOnlyList<AssessmentPriorStepDto>> UnattachedStepsAsync(bool mustAttach) =>
            PriorStepsAsync(patientId, kind, null, Now, mustAttach, cancellationToken);
    }

    /// <summary>Các bước trước còn thiếu của một lượt (quyết định 179); <paramref name="at"/> là giờ tiếp nhận, không gắn lượt thì là lúc lập.</summary>
    private async Task<IReadOnlyList<AssessmentPriorStepDto>> PriorStepsAsync(
        Guid patientId, OutpatientAssessmentKind kind, string? encounterNo, DateTimeOffset at, bool mustAttach, CancellationToken cancellationToken)
    {
        var check = await priorSteps.LoadAsync(patientId, kind, encounterNo is null ? [] : [encounterNo], mustAttach, cancellationToken).ConfigureAwait(false);
        var nurse = kind == OutpatientAssessmentKind.Doctor && encounterNo is null
            ? await FindNurseFormAsync(patientId, null, at, cancellationToken).ConfigureAwait(false)
            : null;
        return check.For(encounterNo, at, nurse);
    }

    public async Task<Result<OutpatientAssessmentDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var detail = await BuildDetailAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
        AddAudit(AuditActions.OutpatientAssessmentViewed, loaded.Value.Id, new { number = loaded.Value.Number });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return detail;
    }

    public async Task<Result<OutpatientAssessmentDetailDto>> CreateAsync(
        CreateOutpatientAssessmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kind = request.Kind;
        if (!CanRecord(kind) || currentUser.UserId is not { } userId)
        {
            return NoRecordPermission;
        }

        var departmentId = request.DepartmentId ?? currentUser.DepartmentId;
        if (departmentId is null)
        {
            return Error.ValidationField("departmentId", "Vui lòng chọn khoa/phòng lập phiếu.");
        }

        if (!ScopeAll && !currentUser.DepartmentIds.Contains(departmentId.Value))
        {
            return Error.ValidationField("departmentId", "Chỉ lập phiếu nhận định cho khoa/phòng của mình.");
        }

        var department = await departments.GetByIdAsync(departmentId.Value, cancellationToken).ConfigureAwait(false);
        if (department is not { IsActive: true })
        {
            return Error.ValidationField("departmentId", "Khoa/phòng không tồn tại hoặc đã ngừng sử dụng.");
        }

        var patient = await patients.GetByIdAsync(request.PatientId, cancellationToken).ConfigureAwait(false);
        if (patient is null)
        {
            return Error.ValidationField("patientId", "Không tìm thấy người bệnh.");
        }

        if (!patient.IsActive)
        {
            return PatientService.Inactive;
        }

        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return NoRecordPermission;
        }

        var resolved = await ResolveEncounterAsync(patient.Id, request, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return resolved.Error!;
        }

        var (encounter, reason) = resolved.Value;
        if (encounter is not null
            && (await assessments.ListByEncountersAsync(patient.Id, kind, [encounter.Number], cancellationToken).ConfigureAwait(false))
                .FirstOrDefault() is { } existing)
        {
            return Error.Conflict(
                "assessments.encounter_taken",
                $"Lượt tiếp nhận {encounter.Number} đã có phiếu nhận định {existing.Number}; mỗi lượt tiếp nhận chỉ một phiếu của {(kind == OutpatientAssessmentKind.Doctor ? "bác sĩ" : "điều dưỡng")}.") with
            {
                Metadata = new Dictionary<string, object?> { ["assessmentId"] = InScope(existing) ? existing.Id : null },
            };
        }

        var rules = await assessmentSettings.GetAsync(cancellationToken).ConfigureAwait(false);
        if (encounter is not null && IsTooOld(encounter.ReceivedAt, rules))
        {
            return Error.ValidationField(
                "encounterNo", $"Lượt tiếp nhận này đã quá {rules.BackfillDays} ngày nên không lập bù phiếu nhận định được.");
        }

        var late = encounter is not null && IsLate(encounter.ReceivedAt, rules);
        var lateReason = late ? (request.LateReason ?? string.Empty).Trim() : null;
        if (lateReason?.Length is < OutpatientAssessment.ReasonMinLength or > OutpatientAssessment.ReasonMaxLength)
        {
            return Error.ValidationField(
                "lateReason",
                $"Đã quá {rules.LateMinutes} phút kể từ lúc tiếp nhận: ghi lý do lập trễ (từ {OutpatientAssessment.ReasonMinLength} đến {OutpatientAssessment.ReasonMaxLength} ký tự).");
        }

        var now = Now;
        var definitionVersion = OutpatientAssessmentDefinitions.CurrentVersionOf(kind);
        var definition = OutpatientAssessmentDefinitions.Get(definitionVersion, kind);
        var data = new JsonObject();
        var ageGroup = await AgeGroupAsync(patient.DateOfBirth, now, cancellationToken).ConfigureAwait(false);
        ApplyAgeGroup(data, ageGroup);
        OutpatientAssessment? previous = null;
        if (kind == OutpatientAssessmentKind.Doctor)
        {
            DoctorAssessmentDefinition.ApplyDefaults(data);
            var nurseForm = await FindNurseFormAsync(patient.Id, encounter?.Number, now, cancellationToken).ConfigureAwait(false);
            if (nurseForm is not null && SuggestLevel(nurseForm, IsPediatric(ageGroup)) is { } level)
            {
                data[DoctorAssessmentDefinition.LevelKey(IsPediatric(ageGroup))] = level;
            }
        }
        else
        {
            OutpatientAssessmentDefinitions.ApplyNoDefaults(definition, data);
            previous = await assessments.FindLatestCompletedAsync(patient.Id, cancellationToken).ConfigureAwait(false);
        }

        IReadOnlyList<string> inheritedKeys = [];
        if (previous is not null)
        {
            inheritedKeys = OutpatientAssessmentDefinitions.Inherit(
                definition,
                VisibleData(previous),
                DaysSince(previous, now),
                await assessmentSettings.GetInheritanceDaysAsync(cancellationToken).ConfigureAwait(false),
                IsPediatric(ageGroup),
                data);
        }

        var normalized = FormDataEvaluator.Evaluate(definition, data, keepHidden: true).Data;
        var assessment = OutpatientAssessment.Create(
            await numbers.NextAsync(kind, now, cancellationToken).ConfigureAwait(false),
            patient.Id,
            department.Id,
            definitionVersion,
            normalized.ToJsonString(),
            encounter,
            reason,
            inheritedKeys.Count > 0 ? previous!.Id : null,
            userId,
            user.FullName,
            now,
            kind,
            lateReason);
        assessments.Add(assessment);
        AddAudit(
            AuditActions.OutpatientAssessmentCreated,
            assessment.Id,
            new { number = assessment.Number, kind = kind.ToString(), encounter = encounter?.Number, noEncounterReason = reason, late, inheritedFrom = inheritedKeys.Count > 0 ? previous!.Number : null });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await BuildDetailAsync(assessment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OutpatientAssessmentDetailDto>> SaveAsync(
        Guid id, SaveOutpatientAssessmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await LoadForRecordAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var (assessment, userId) = loaded.Value;
        if (assessment.IsCompleted)
        {
            return Completed;
        }

        if (TooLarge(request.Data) is { } tooLarge)
        {
            return tooLarge;
        }

        // Lưu nháp: chuẩn hóa theo nội dung phiếu (bỏ trường lạ), giữ cả trường đang ẩn, chưa bắt buộc đủ.
        var evaluation = FormDataEvaluator.Evaluate(
            Definition(assessment),
            await WithAgeGroupAsync(assessment, request.Data, cancellationToken).ConfigureAwait(false),
            keepHidden: true);
        assessment.UpdateDraft(evaluation.Data.ToJsonString(), userId, Now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await BuildDetailAsync(assessment, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Điều dưỡng (bác sĩ với phiếu của bác sĩ) ký hoàn tất: nội dung phải đầy đủ, hợp lệ; ghi họ tên, chức danh của tài khoản đang đăng nhập, thời điểm và ảnh
    /// chữ ký (chữ ký mẫu đã lưu, hoặc ký tay trên màn hình khi tài khoản chưa có chữ ký mẫu hay chọn ký tay).
    /// </summary>
    public async Task<Result<OutpatientAssessmentDetailDto>> CompleteAsync(
        Guid id, CompleteOutpatientAssessmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await LoadForRecordAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var (assessment, userId) = loaded.Value;
        if (assessment.IsCompleted)
        {
            return Completed;
        }

        if (TooLarge(request.Data) is { } tooLarge)
        {
            return tooLarge;
        }

        var pediatricMonths = await assessmentSettings.GetPediatricMonthsAsync(cancellationToken).ConfigureAwait(false);
        var input = await WithAgeGroupAsync(
            assessment, request.Data ?? FormDataEvaluator.ParseData(assessment.DataJson), cancellationToken).ConfigureAwait(false);
        var evaluation = FormDataEvaluator.Evaluate(Definition(assessment), input);
        if (!evaluation.IsValid)
        {
            return Error.Validation("assessments.incomplete", "Phiếu chưa đủ thông tin để hoàn tất.", evaluation.Errors);
        }

        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false);
        var patient = await patients.GetByIdAsync(assessment.PatientId, cancellationToken).ConfigureAwait(false);
        if (user is null || patient is null)
        {
            return NotFound;
        }

        byte[] signature;
        string source;
        if (request.UseSpecimen)
        {
            if (user.SignatureSpecimenPng is not { } specimen)
            {
                return Error.ValidationField("image", "Tài khoản chưa có chữ ký mẫu. Vui lòng ký vào khung ký.");
            }

            (signature, source) = (specimen, "specimen");
        }
        else
        {
            var drawn = ConsentSigningService.NormalizeSignature(request.Image);
            if (drawn.IsFailure)
            {
                return drawn.Error!;
            }

            (signature, source) = (drawn.Value, "drawn");
        }

        var now = Now;
        var approved = await signingTimes
            .ForSigningAsync(assessment.Id, null, userId, assessment.EarliestSigningAtUtc, now, cancellationToken).ConfigureAwait(false);
        if (approved.IsFailure)
        {
            return approved.Error!;
        }

        var limitStart = SigningLimitStart.Of(assessment.EncounterReceivedAt, assessment.CreatedAtUtc);
        if (await signingTimes.CheckLimitAsync(approved.Value, limitStart, now, cancellationToken).ConfigureAwait(false) is { } overdue)
        {
            return overdue;
        }

        var order = await signingTimes.CheckOrderAsync(approved.Value, request.AcceptOutOfOrder, assessment, cancellationToken).ConfigureAwait(false);
        if (order.IsFailure)
        {
            return order.Error!;
        }

        assessment.Complete(
            evaluation.Data.ToJsonString(),
            JsonSerializer.Serialize(ConsentFormService.ToPatientInfo(patient), TemplateJson.Options),
            pediatricMonths,
            userId,
            user.FullName,
            user.Title,
            signature,
            now,
            approved.Value?.ProposedAtUtc);
        approved.Value?.Use(now);
        AddAudit(
            AuditActions.OutpatientAssessmentCompleted,
            assessment.Id,
            new { number = assessment.Number, signature = source, approvedAtUtc = assessment.ApprovedSigningAtUtc });
        if (order.Value is { } issue)
        {
            AddAudit(AuditActions.SigningOrderAccepted, assessment.Id, new { number = assessment.Number, issue });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await BuildDetailAsync(assessment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OutpatientAssessmentDetailDto>> ReopenAsync(
        Guid id, ReopenOutpatientAssessmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await LoadForRecordAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var (assessment, userId) = loaded.Value;
        if (!assessment.IsCompleted)
        {
            return Error.Conflict("assessments.invalid_status", "Chỉ phiếu đã hoàn tất mới mở lại được.");
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length is < OutpatientAssessment.ReasonMinLength or > OutpatientAssessment.ReasonMaxLength)
        {
            return Error.ValidationField(
                "reason", $"Lý do mở lại từ {OutpatientAssessment.ReasonMinLength} đến {OutpatientAssessment.ReasonMaxLength} ký tự.");
        }

        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return NoRecordPermission;
        }

        var signed = new { by = assessment.CompletedByName, atUtc = assessment.CompletedAtUtc };
        assessment.Reopen(reason, userId, user.FullName, Now);
        AddAudit(
            AuditActions.OutpatientAssessmentReopened,
            assessment.Id,
            new { number = assessment.Number, reason, completedBy = signed.by, completedAtUtc = signed.atUtc });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await BuildDetailAsync(assessment, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa phiếu nháp lập nhầm (ví dụ chọn nhầm lượt tiếp nhận). Phiếu đã từng hoàn tất thì không xóa được.</summary>
    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadForRecordAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error!);
        }

        var assessment = loaded.Value.Assessment;
        if (!CanDelete(assessment))
        {
            return Result.Failure(Error.Conflict("assessments.invalid_status", "Chỉ xóa được phiếu nháp chưa từng hoàn tất."));
        }

        assessments.Remove(assessment);
        AddAudit(AuditActions.OutpatientAssessmentDeleted, assessment.Id, new { number = assessment.Number, encounter = assessment.EncounterNo });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>PDF khổ A4 theo bản giấy; phiếu chưa hoàn tất in kèm dòng "bản xem trước". Mỗi lần in được ghi nhật ký.</summary>
    public async Task<Result<ConsentPdfFile>> PrintAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var assessment = loaded.Value;
        var content = pdfRenderer.Render(await BuildPdfDocumentAsync(assessment, cancellationToken).ConfigureAwait(false));
        AddAudit(AuditActions.OutpatientAssessmentPrinted, assessment.Id, new { number = assessment.Number });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ConsentPdfFile(content, $"{assessment.Number}.pdf");
    }

    internal async Task<ConsentPdfDocument> BuildPdfDocumentAsync(OutpatientAssessment assessment, CancellationToken cancellationToken)
    {
        var definition = Definition(assessment);
        // Chỉ in trường đang hiển thị (giá trị của trường ẩn trong bản nháp không được in).
        var evaluation = FormDataEvaluator.Evaluate(definition, await CurrentDataAsync(assessment, cancellationToken).ConfigureAwait(false));
        var department = await departments.GetByIdAsync(assessment.DepartmentId, cancellationToken).ConfigureAwait(false);
        var at = (assessment.ApprovedSigningAtUtc ?? assessment.CompletedAtUtc ?? assessment.CreatedAtUtc).ToOffset(ConsentFormService.VietnamOffset);
        var confirmation = assessment is { IsCompleted: true, CompletedByName: { } name, CompletedAtUtc: { } completedAt }
            ? new ConsentPdfConfirmation(
                name, assessment.CompletedByTitle, (assessment.ApprovedSigningAtUtc ?? completedAt).ToOffset(ConsentFormService.VietnamOffset), assessment.SignaturePng)
            : null;
        return new ConsentPdfDocument(
            await settings.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false),
            department?.Name ?? string.Empty,
            OutpatientAssessmentDefinitions.CodeOf(assessment.Kind),
            assessment.DefinitionVersion,
            assessment.Number,
            definition,
            evaluation.Data,
            evaluation.Scores,
            await PatientInfoAsync(assessment, cancellationToken).ConfigureAwait(false),
            Representative: null,
            DateOnly.FromDateTime(at.DateTime),
            IsFinal: assessment.IsCompleted,
            HospitalConfirmation: confirmation)
        {
            Logo = await settings.ResolveLogoAsync(cancellationToken).ConfigureAwait(false),
            SignatureFrame = await settings.ResolveSignatureFrameAsync(cancellationToken).ConfigureAwait(false),
            Encounter = assessment.Encounter,
            StaffOnly = true,
            AssessmentKind = assessment.Kind,
            PediatricYears = await PediatricYearsAsync(assessment, cancellationToken).ConfigureAwait(false),
        };
    }

    private static readonly Error Completed = Error.Conflict(
        "assessments.invalid_status", "Phiếu đã hoàn tất, không sửa được. Cần sửa thì mở lại phiếu (ghi lý do).");

    private static TemplateDefinition Definition(OutpatientAssessment assessment) =>
        OutpatientAssessmentDefinitions.Get(assessment.DefinitionVersion, assessment.Kind);

    /// <summary>Câu trả lời đang hiển thị của một phiếu (bỏ trường ẩn), theo đúng phiên bản nội dung của phiếu đó.</summary>
    private static JsonObject VisibleData(OutpatientAssessment assessment) =>
        FormDataEvaluator.Evaluate(Definition(assessment), FormDataEvaluator.ParseData(assessment.DataJson)).Data;

    /// <summary>
    /// Số tháng tuổi tính đến tháng lập phiếu (giờ bệnh viện) và số tháng phân nhóm đang đặt (quyết định 141).
    /// </summary>
    private async Task<AssessmentAgeGroupDto> AgeGroupAsync(DateOnly dateOfBirth, DateTimeOffset createdAtUtc, CancellationToken cancellationToken) =>
        new(
            AssessmentSettingsService.AgeInMonths(
                dateOfBirth, DateOnly.FromDateTime(createdAtUtc.ToOffset(ConsentFormService.VietnamOffset).DateTime)),
            await assessmentSettings.GetPediatricMonthsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Số tuổi ghi trên phiếu: phiếu đã ký theo số tháng lúc ký (trước khi có tham số là mặc định), phiếu nháp theo số đang đặt.</summary>
    private async Task<int> PediatricYearsAsync(OutpatientAssessment assessment, CancellationToken cancellationToken) =>
        AssessmentSettingsService.PediatricYears(assessment.IsCompleted
            ? assessment.PediatricMonths ?? AssessmentSettingsService.DefaultPediatricMonths
            : await assessmentSettings.GetPediatricMonthsAsync(cancellationToken).ConfigureAwait(false));

    private static bool IsPediatric(AssessmentAgeGroupDto group) => group.AgeMonths < group.PediatricMonths;

    private static void ApplyAgeGroup(JsonObject data, AssessmentAgeGroupDto group) =>
        data[OutpatientAssessmentDefinitions.NutritionGroupKey] = IsPediatric(group)
            ? OutpatientAssessmentDefinitions.NutritionPediatric
            : OutpatientAssessmentDefinitions.NutritionAdult;

    /// <summary>Câu trả lời với nhóm người lớn/bệnh nhi do máy chủ xếp: giá trị nhóm gửi từ trình duyệt không được dùng.</summary>
    private async Task<JsonObject> WithAgeGroupAsync(OutpatientAssessment assessment, JsonObject? data, CancellationToken cancellationToken)
    {
        var result = data?.DeepClone().AsObject() ?? [];
        var patient = await PatientInfoAsync(assessment, cancellationToken).ConfigureAwait(false);
        ApplyAgeGroup(result, await AgeGroupAsync(patient.DateOfBirth, assessment.CreatedAtUtc, cancellationToken).ConfigureAwait(false));
        return result;
    }

    /// <summary>Câu trả lời để hiện và in: phiếu nháp xếp nhóm theo tham số đang đặt, phiếu đã hoàn tất giữ nguyên nhóm lúc ký.</summary>
    private async Task<JsonObject> CurrentDataAsync(OutpatientAssessment assessment, CancellationToken cancellationToken)
    {
        var data = FormDataEvaluator.ParseData(assessment.DataJson);
        return assessment.IsCompleted ? data : await WithAgeGroupAsync(assessment, data, cancellationToken).ConfigureAwait(false);
    }

    private static int DaysSince(OutpatientAssessment previous, DateTimeOffset nowUtc) =>
        (int)Math.Floor((nowUtc - (previous.CompletedAtUtc ?? previous.UpdatedAtUtc)).TotalDays);

    private static Error? TooLarge(JsonObject? data) =>
        data is not null && data.ToJsonString().Length > OutpatientAssessment.DataMaxLength
            ? Error.ValidationField("data", "Nội dung phiếu quá dài.")
            : null;

    private bool InScope(OutpatientAssessment assessment) => ScopeAll || currentUser.DepartmentIds.Contains(assessment.DepartmentId);

    private bool CanDelete(OutpatientAssessment assessment) =>
        CanRecord(assessment.Kind) && InScope(assessment) && assessment is { IsCompleted: false, ReopenedAtUtc: null };

    /// <summary>Phiếu trong phạm vi xem của tài khoản; ngoài phạm vi thì báo như không có.</summary>
    internal async Task<Result<OutpatientAssessment>> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanRead)
        {
            return NoReadPermission;
        }

        var assessment = await assessments.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return assessment is not null && InScope(assessment) ? assessment : NotFound;
    }

    private async Task<Result<(OutpatientAssessment Assessment, Guid UserId)>> LoadForRecordAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanRecordAny || currentUser.UserId is not { } userId)
        {
            return NoRecordPermission;
        }

        var loaded = await LoadAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        // Điều dưỡng không sửa, ký phiếu bác sĩ và ngược lại.
        return CanRecord(loaded.Value.Kind) ? (loaded.Value, userId) : NoRecordPermission;
    }

    /// <summary>
    /// Lượt tiếp nhận của phiếu sắp lập. Bệnh viện tắt gắn lượt tiếp nhận: không gắn, không cần lý do. Đang bật: phải chọn một lượt
    /// có trên HIS của đúng người bệnh; không chọn thì phải có lý do, và chỉ được chấp nhận khi máy chủ tra lại mà không lấy được
    /// lượt tiếp nhận từ HIS (HIS tra được thì bắt buộc chọn; người bệnh chưa có lượt tiếp nhận thì chưa lập được phiếu).
    /// </summary>
    private async Task<Result<(ConsentEncounter? Encounter, string? Reason)>> ResolveEncounterAsync(
        Guid patientId, CreateOutpatientAssessmentRequest request, CancellationToken cancellationToken)
    {
        if (!await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false))
        {
            return ((ConsentEncounter?)null, (string?)null);
        }

        var day = request.EncounterDate ?? Today;
        if (day > Today)
        {
            return Error.ValidationField("encounterDate", "Ngày tiếp nhận không sau hôm nay.");
        }

        if (!string.IsNullOrWhiteSpace(request.EncounterNo))
        {
            var resolved = await encounters.ResolveAsync(patientId, request.EncounterNo, day, cancellationToken).ConfigureAwait(false);
            return resolved.IsFailure ? resolved.Error! : (resolved.Value?.Encounter, (string?)null);
        }

        var reason = (request.NoEncounterReason ?? string.Empty).Trim();
        var listed = await encounters.ListForPatientAsync(patientId, day, day, cancellationToken).ConfigureAwait(false);
        if (listed.IsSuccess)
        {
            return Error.ValidationField(
                "encounterNo",
                listed.Value.Items.Count > 0
                    ? "Vui lòng chọn lượt tiếp nhận của người bệnh mà phiếu thuộc về."
                    : "Người bệnh chưa có lượt tiếp nhận trong ngày trên HIS nên chưa lập phiếu nhận định được. Hãy tiếp nhận người bệnh trước.");
        }

        if (listed.Error!.Code != ConsentEncounterService.UnavailableCode)
        {
            return listed.Error;
        }

        return reason.Length is < OutpatientAssessment.ReasonMinLength or > OutpatientAssessment.ReasonMaxLength
            ? Error.ValidationField(
                "noEncounterReason",
                $"Không lấy được lượt tiếp nhận từ HIS. Thử lại sau ít phút, hoặc ghi lý do lập phiếu khi chưa gắn lượt tiếp nhận (từ {OutpatientAssessment.ReasonMinLength} đến {OutpatientAssessment.ReasonMaxLength} ký tự).")
            : ((ConsentEncounter?)null, reason);
    }

    private async Task<ConsentPatientInfo> PatientInfoAsync(OutpatientAssessment assessment, CancellationToken cancellationToken)
    {
        if (assessment.PatientSnapshotJson is { } snapshot
            && JsonSerializer.Deserialize<ConsentPatientInfo>(snapshot, TemplateJson.Options) is { } frozen)
        {
            return frozen;
        }

        var patient = await patients.GetByIdAsync(assessment.PatientId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Phiếu nhận định {assessment.Id} không còn hồ sơ người bệnh.");
        return ConsentFormService.ToPatientInfo(patient);
    }

    private async Task<OutpatientAssessmentDetailDto> BuildDetailAsync(OutpatientAssessment assessment, CancellationToken cancellationToken)
    {
        var definition = Definition(assessment);
        var evaluation = FormDataEvaluator.Evaluate(
            definition, await CurrentDataAsync(assessment, cancellationToken).ConfigureAwait(false), keepHidden: !assessment.IsCompleted);
        var department = await departments.GetByIdAsync(assessment.DepartmentId, cancellationToken).ConfigureAwait(false);
        var canRecord = CanRecord(assessment.Kind) && InScope(assessment);
        var patient = await PatientInfoAsync(assessment, cancellationToken).ConfigureAwait(false);
        var ageGroup = assessment.IsCompleted
            ? null
            : await AgeGroupAsync(patient.DateOfBirth, assessment.CreatedAtUtc, cancellationToken).ConfigureAwait(false);
        var user = canRecord && !assessment.IsCompleted && currentUser.UserId is { } userId
            ? await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
            : null;
        return new OutpatientAssessmentDetailDto(
            assessment.Id,
            assessment.Number,
            assessment.Kind,
            assessment.Status,
            assessment.DefinitionVersion,
            OutpatientAssessmentDefinitions.WithPediatricYears(
                definition, await PediatricYearsAsync(assessment, cancellationToken).ConfigureAwait(false)),
            evaluation.Data,
            evaluation.Scores,
            patient,
            assessment.DepartmentId,
            department?.Name ?? string.Empty,
            assessment.EncounterNo,
            assessment.EncounterReceivedAt,
            assessment.EncounterPlace,
            assessment.EncounterReceivedBy,
            assessment.NoEncounterReason,
            assessment.LateReason,
            await InheritedAsync(assessment, cancellationToken).ConfigureAwait(false),
            ageGroup is null ? null : await NurseFormAsync(assessment, IsPediatric(ageGroup), cancellationToken).ConfigureAwait(false),
            assessment.IsCompleted
                ? []
                : await PriorStepsAsync(
                    assessment.PatientId,
                    assessment.Kind,
                    assessment.EncounterNo,
                    assessment.EncounterReceivedAt ?? assessment.CreatedAtUtc,
                    await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false),
            ageGroup,
            assessment.CreatedByName,
            assessment.CreatedAtUtc,
            assessment.UpdatedAtUtc,
            assessment.CompletedByName,
            assessment.CompletedByTitle,
            assessment.CompletedAtUtc,
            assessment.ApprovedSigningAtUtc,
            assessment.ReopenedByName,
            assessment.ReopenedAtUtc,
            assessment.ReopenReason,
            user?.SignatureSpecimenPng is not null,
            new AssessmentActionsDto(
                CanEdit: canRecord && !assessment.IsCompleted,
                CanComplete: canRecord && !assessment.IsCompleted,
                CanReopen: canRecord && assessment.IsCompleted,
                CanDelete: CanDelete(assessment)));
    }

    /// <summary>Lập lúc này là trễ so với giờ tiếp nhận (quyết định 183).</summary>
    private bool IsLate(DateTimeOffset receivedAt, AssessmentSettingsDto rules) =>
        rules.LateMinutes > 0
        // HIS chỉ trả ngày tiếp nhận thì không tính được số phút.
        && receivedAt.ToOffset(ConsentFormService.VietnamOffset).TimeOfDay != TimeSpan.Zero
        && Now > receivedAt.AddMinutes(rules.LateMinutes);

    /// <summary>Lượt đã quá số ngày được lập bù; 1 ngày là hôm nay và hôm qua.</summary>
    private bool IsTooOld(DateTimeOffset receivedAt, AssessmentSettingsDto rules) =>
        rules.BackfillDays > 0
        && DateOnly.FromDateTime(receivedAt.ToOffset(ConsentFormService.VietnamOffset).DateTime) < Today.AddDays(-rules.BackfillDays);

    /// <summary>
    /// Nhắc điều dưỡng kiểm tra lại các mục đã điền sẵn, khi phiếu còn nháp: phiếu lần trước và các mục lấy từ phiếu đó (tính lại
    /// theo cùng quy tắc lúc lập).
    /// </summary>
    private async Task<AssessmentInheritedDto?> InheritedAsync(OutpatientAssessment assessment, CancellationToken cancellationToken)
    {
        if (assessment.IsCompleted || assessment.InheritedFromId is not { } previousId
            || await assessments.GetAsync(previousId, cancellationToken).ConfigureAwait(false) is not { CompletedAtUtc: { } completedAt } previous)
        {
            return null;
        }

        var patient = await PatientInfoAsync(assessment, cancellationToken).ConfigureAwait(false);
        var keys = OutpatientAssessmentDefinitions.Inherit(
            Definition(assessment),
            VisibleData(previous),
            DaysSince(previous, assessment.CreatedAtUtc),
            await assessmentSettings.GetInheritanceDaysAsync(cancellationToken).ConfigureAwait(false),
            IsPediatric(await AgeGroupAsync(patient.DateOfBirth, assessment.CreatedAtUtc, cancellationToken).ConfigureAwait(false)),
            []);
        return keys.Count == 0 ? null : new AssessmentInheritedDto(previous.Id, previous.Number, completedAt, keys);
    }

    /// <summary>
    /// Phiếu điều dưỡng của cùng lượt tiếp nhận (nháp hoặc đã ký, ở mọi khoa). Phiếu bác sĩ không gắn lượt (HIS lỗi, bệnh viện tắt gắn
    /// lượt) thì lấy phiếu điều dưỡng người bệnh vừa ký trong ngày lập phiếu.
    /// </summary>
    private async Task<OutpatientAssessment?> FindNurseFormAsync(
        Guid patientId, string? encounterNo, DateTimeOffset createdAtUtc, CancellationToken cancellationToken)
    {
        if (encounterNo is not null)
        {
            return (await assessments.ListByEncountersAsync(patientId, OutpatientAssessmentKind.Nurse, [encounterNo], cancellationToken)
                .ConfigureAwait(false)).FirstOrDefault();
        }

        var latest = await assessments.FindLatestCompletedAsync(patientId, cancellationToken).ConfigureAwait(false);
        return latest?.CompletedAtUtc is { } completedAt && DayOf(completedAt) == DayOf(createdAtUtc) ? latest : null;
    }

    private static DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Mức nguy cơ dinh dưỡng theo phiếu điều dưỡng đã ký; <c>null</c> khi chưa ký hoặc phiếu xếp nhóm tuổi khác.</summary>
    private static string? SuggestLevel(OutpatientAssessment nurseForm, bool pediatric)
    {
        if (!nurseForm.IsCompleted)
        {
            return null;
        }

        var evaluation = FormDataEvaluator.Evaluate(Definition(nurseForm), FormDataEvaluator.ParseData(nurseForm.DataJson));
        return DoctorAssessmentDefinition.SuggestLevel(evaluation.Data, evaluation.Scores, pediatric);
    }

    /// <summary>Phiếu điều dưỡng để bác sĩ đối chiếu khi phiếu bác sĩ còn nháp.</summary>
    private async Task<AssessmentNurseFormDto?> NurseFormAsync(
        OutpatientAssessment assessment, bool pediatric, CancellationToken cancellationToken)
    {
        if (assessment.Kind != OutpatientAssessmentKind.Doctor
            || await FindNurseFormAsync(assessment.PatientId, assessment.EncounterNo, assessment.CreatedAtUtc, cancellationToken)
                .ConfigureAwait(false) is not { } nurse)
        {
            return null;
        }

        var level = SuggestLevel(nurse, pediatric);
        var evaluation = level is null
            ? null
            : FormDataEvaluator.Evaluate(Definition(nurse), FormDataEvaluator.ParseData(nurse.DataJson));
        return new AssessmentNurseFormDto(
            InScope(nurse) ? nurse.Id : null,
            nurse.Number,
            nurse.Status,
            nurse.CompletedByName,
            nurse.CompletedAtUtc,
            evaluation is null ? null : DoctorAssessmentDefinition.NurseScore(evaluation.Scores, pediatric),
            evaluation is null || pediatric ? null : evaluation.Data[DoctorAssessmentDefinition.NurseBmiKey]?.ToString(),
            level);
    }

    private static OutpatientAssessmentListItemDto ToListItem(OutpatientAssessmentRow row) =>
        new(
            row.Assessment.Id,
            row.Assessment.Number,
            row.Assessment.Kind,
            row.Assessment.Status,
            row.Assessment.PatientId,
            row.PatientName,
            row.PatientCode,
            row.DateOfBirth,
            row.DepartmentName,
            row.Assessment.EncounterNo,
            row.Assessment.EncounterReceivedAt,
            row.Assessment.CreatedByName,
            row.Assessment.CreatedAtUtc,
            row.Assessment.CompletedByName,
            row.Assessment.CompletedAtUtc);

    private static DateTimeOffset? StartOf(DateOnly? date) =>
        date is { } value ? new DateTimeOffset(value.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset) : null;

    internal void AddAudit(string action, Guid assessmentId, object details)
    {
        // Việc phần mềm tự làm (tự gửi phiếu lên HIS, quyết định 206) không thuộc yêu cầu nào: ghi là hệ thống.
        var actor = requestContext.CorrelationId is null
            ? AuditActor.System
            : new AuditActor(
                currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId);
        auditLogs.Add(AuditLog.Create(
            Now,
            action,
            actor,
            nameof(OutpatientAssessment),
            assessmentId.ToString("D", CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(details, AuditJson)));
    }
}
