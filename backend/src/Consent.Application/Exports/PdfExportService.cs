using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Emr;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Consent.Domain.Exports;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Exports;

/// <summary>
/// Xuất PDF phiếu đã ký ra một thư mục do người dùng chọn, đặt tên file theo quy tắc cấu hình (quyết định 113, thay cho gửi PDF lên
/// EMR của quyết định 111). Máy chủ chỉ liệt kê phiếu hoàn tất kèm tên file và trả từng PDF đã ký (kiểm tra mã băm, ghi nhật ký mỗi
/// phiếu); trình duyệt ghi file vào thư mục người dùng chọn trên máy của họ, mỗi mẫu phiếu một thư mục con đặt tên theo mã mẫu, không
/// ghi đè file đã có, rồi báo lại để máy chủ ghi nhận phiếu đã xuất (quyết định 114: lọc phiếu chưa xuất, cảnh báo khi xuất lại).
/// Người dùng chỉ xuất được phiếu trong phạm vi khoa của mình như khi xem phiếu. PDF xuất ra được đóng watermark ghi người xuất và
/// thời điểm xuất (quyết định 115); PDF đã ký lưu trên máy chủ giữ nguyên. Phiếu đã gắn lượt tiếp nhận mà hồ sơ người bệnh chưa
/// có mã y tế thì giao diện tự gọi lấy mã người bệnh của lượt đó trên HIS, điền vào hồ sơ để xuất được (quyết định 127).
/// </summary>
public sealed class PdfExportService(
    ConsentFormService formService,
    ConsentEncounterService encounters,
    IPdfExportRepository exports,
    ISystemSettingRepository settings,
    IDocumentStore documents,
    IUserRepository users,
    IPdfWatermarker watermarker,
    IEmrGateway gateway,
    IEmrRepository emr,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    /// <summary>Số phiếu tối đa trong một danh sách.</summary>
    public const int MaxItems = 500;

    /// <summary>Khoảng ngày dài nhất.</summary>
    public const int MaxDays = 31;

    /// <summary>Số phiếu tối đa mỗi lần lấy mã y tế từ HIS (giao diện gửi theo lô nhỏ hơn).</summary>
    public const int MaxPatientCodeForms = 50;

    private static readonly Error NotFound = Error.NotFound("consent_forms.not_found", "Không tìm thấy phiếu.");

    private static readonly Error NotSigned = Error.BusinessRule(
        "pdf_export.not_signed", "Chỉ xuất được phiếu đã hoàn tất có PDF đã ký.");

    private static readonly Error SignedPdfUnavailable = Error.Conflict(
        "consent_forms.signed_pdf_unavailable",
        "Không đọc được PDF đã ký hoặc file không khớp mã băm (có thể đã bị sửa). Hãy báo quản trị hệ thống.");

    private static readonly Error WatermarkFailed = Error.Conflict(
        "pdf_export.watermark_failed", "Không đóng được watermark lên PDF đã ký của phiếu. Hãy báo quản trị hệ thống.");

    public async Task<PdfFileNameRuleDto> GetRuleAsync(CancellationToken cancellationToken)
    {
        var setting = await FindRuleAsync(cancellationToken).ConfigureAwait(false);
        var rule = RuleOf(setting);
        return new PdfFileNameRuleDto(
            rule,
            rule == PdfFileNameRule.Default,
            PdfFileNameRule.Default,
            PdfFileNameRule.Example(rule),
            PdfFileNameRule.Placeholders,
            PdfFileNameRule.MaxLength,
            setting?.UpdatedAtUtc);
    }

    /// <summary>Sửa quy tắc đặt tên (quyền cấu hình hệ thống); có hiệu lực ngay, được ghi nhật ký như mọi cấu hình khác.</summary>
    public async Task<Result<PdfFileNameRuleDto>> UpdateRuleAsync(UpdatePdfFileNameRuleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (PdfFileNameRule.Validate(request.Rule, out var rule) is { } error)
        {
            return Error.ValidationField("rule", error);
        }

        var existing = await FindRuleAsync(cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            settings.Add(SystemSetting.Create(SettingKeys.PdfExportFileNameRule, rule, clock.UtcNow));
        }
        else if (existing.Value != rule)
        {
            existing.Update(rule, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetRuleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phiếu hoàn tất trong khoảng ngày kèm tên file theo quy tắc, hoặc lý do không xuất được.</summary>
    public Task<Result<PdfExportListDto>> ListAsync(PdfExportQuery query, CancellationToken cancellationToken) =>
        ListAsync(query, EmrFormKind.ConsentForm, exports.ListAsync, cancellationToken);

    /// <summary>
    /// Phần chung của mọi loại phiếu xuất được: kiểm tra khoảng ngày, đặt tên file theo quy tắc, giới hạn số phiếu;
    /// <paramref name="read"/> đọc phiếu hoàn tất của loại phiếu đó.
    /// </summary>
    internal async Task<Result<PdfExportListDto>> ListAsync(
        PdfExportQuery query,
        EmrFormKind kind,
        Func<PdfExportSearch, CancellationToken, Task<IReadOnlyList<PdfExportRecord>>> read,
        CancellationToken cancellationToken)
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
            return Error.ValidationField("from", $"Chọn tối đa {MaxDays} ngày mỗi lần xuất.");
        }

        var rule = RuleOf(await FindRuleAsync(cancellationToken).ConfigureAwait(false));
        var records = await read(
            new PdfExportSearch(
                StartOfDayUtc(from),
                StartOfDayUtc(to.AddDays(1)),
                query.TemplateId,
                query.DepartmentId,
                query.Exported,
                currentUser.HasPermission(Permissions.ScopeAllDepartments),
                currentUser.DepartmentIds,
                currentUser.UserId,
                MaxItems + 1),
            cancellationToken).ConfigureAwait(false);
        var canFill = encounters.CanLookUpHis && PdfFileNameRule.UsesPatientCode(rule);
        var shown = records.Take(MaxItems).ToList();
        // Phiếu đã đẩy lên HIS (quyết định 206) thì không cần xuất ra thư mục để CNTT nhập tay nữa.
        var onHis = gateway.Target is { } target
            ? (await emr.ListSubmissionsAsync(target, kind, [.. shown.Select(r => r.FormId)], cancellationToken).ConfigureAwait(false))
                .Where(s => s.IsOnHis)
                .ToDictionary(s => (s.FormId, s.SignedAtUtc), s => s.SentAtUtc)
            : [];
        var items = shown
            .Select(r => ToItem(r, rule, canFill) with { SentToHisAtUtc = onHis.GetValueOrDefault((r.FormId, r.CompletedAtUtc)) })
            .ToList();
        return new PdfExportListDto(rule, from, to, items, records.Count > MaxItems, MaxItems);
    }

    /// <summary>
    /// Lấy mã y tế từ HIS cho hồ sơ người bệnh chưa có mã của các phiếu đã gắn lượt tiếp nhận (quyết định 127). Chỉ phiếu hoàn tất
    /// trong phạm vi người dùng; phiếu khác, phiếu chưa gắn lượt, hồ sơ đã có mã thì bỏ qua. Mỗi người bệnh tra HIS theo mọi lượt
    /// đã gắn vào các phiếu hoàn tất của mình (không chỉ các phiếu gửi lần này), điền được thì lưu ngay (người bệnh sau thấy mã đã
    /// dùng); lưu không được thì báo ở phiếu của người đó, người sau vẫn làm. HIS không phản hồi thì dừng, các phiếu còn lại báo
    /// không lấy được.
    /// </summary>
    public Task<Result<PdfPatientCodeFillDto>> FillPatientCodesAsync(FillPdfPatientCodesRequest request, CancellationToken cancellationToken) =>
        FillPatientCodesAsync(
            request,
            (formIds, token) => exports.ListPatientCodeCandidatesAsync(
                formIds,
                currentUser.HasPermission(Permissions.ScopeAllDepartments),
                currentUser.DepartmentIds,
                currentUser.UserId,
                token),
            cancellationToken);

    /// <summary>Phần chung của mọi loại phiếu; <paramref name="read"/> lọc các phiếu cần lấy mã của loại phiếu đó.</summary>
    internal async Task<Result<PdfPatientCodeFillDto>> FillPatientCodesAsync(
        FillPdfPatientCodesRequest request,
        Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyList<PdfPatientCodeCandidate>>> read,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var formIds = request.FormIds?.Distinct().ToList() ?? [];
        if (formIds.Count is 0 or > MaxPatientCodeForms)
        {
            return Error.ValidationField("formIds", $"Gửi từ 1 đến {MaxPatientCodeForms} phiếu mỗi lần.");
        }

        if (!encounters.CanLookUpHis)
        {
            return Error.BusinessRule(
                "pdf_export.his_disabled", "Chưa kết nối API thông tin người bệnh nên không lấy được mã y tế từ HIS.");
        }

        var candidates = await read(formIds, cancellationToken).ConfigureAwait(false);
        var updated = 0;
        var unavailable = false;
        var problems = new List<PdfPatientCodeProblemDto>();
        foreach (var group in candidates.GroupBy(c => c.PatientId))
        {
            var outcome = unavailable
                ? PatientCodeFill.Unavailable
                : await encounters.FillPatientCodeFromHisAsync(group.Key, cancellationToken).ConfigureAwait(false);
            if (outcome == PatientCodeFill.Filled)
            {
                updated++;
            }
            else if (ProblemOf(outcome) is { } problem)
            {
                unavailable |= outcome == PatientCodeFill.Unavailable;
                problems.AddRange(group.Select(c => new PdfPatientCodeProblemDto(c.FormId, problem)));
            }
        }

        return new PdfPatientCodeFillDto(updated, problems, unavailable);
    }

    /// <summary>
    /// PDF đã ký của một phiếu để ghi vào thư mục, tên file theo quy tắc. Chỉ phiếu hoàn tất trong phạm vi người dùng; file phải khớp
    /// mã băm lưu lúc hoàn tất. File trả về được đóng watermark (họ tên, tên đăng nhập của người xuất, thời điểm xuất) trên mọi trang,
    /// mang mã băm của PDF đã ký trong thông tin file (quyết định 115). Mỗi lần tải được ghi nhật ký kèm tên file.
    /// </summary>
    public async Task<Result<ConsentPdfFile>> GetFileAsync(Guid formId, CancellationToken cancellationToken)
    {
        var form = await formService.LoadInScopeAsync(formId, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return NotFound;
        }

        if (form.Status != ConsentFormStatus.Completed || form.SignedPdfKey is not { } key)
        {
            return NotSigned;
        }

        var record = await exports.GetAsync(form.Id, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return NotFound;
        }

        var named = await FileNameAsync(record, cancellationToken).ConfigureAwait(false);
        if (named.IsFailure)
        {
            return named.Error!;
        }

        byte[] content;
        try
        {
            content = await documents.ReadAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (DocumentUnavailableException)
        {
            return SignedPdfUnavailable;
        }

        if (!string.Equals(ConsentFormService.Sha256(content), form.SignedPdfSha256, StringComparison.Ordinal))
        {
            return SignedPdfUnavailable;
        }

        var stamped = await StampAsync(content, form.SignedPdfSha256!, cancellationToken).ConfigureAwait(false);
        if (stamped.IsFailure)
        {
            return stamped.Error!;
        }

        formService.AddAudit(AuditActions.ConsentFormPdfExported, form.Id, JsonSerializer.Serialize(new { fileName = named.Value }));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ConsentPdfFile(stamped.Value, named.Value);
    }

    /// <summary>Tên file của phiếu theo quy tắc đang dùng, hoặc lỗi kèm lý do không đặt được tên.</summary>
    internal async Task<Result<string>> FileNameAsync(PdfExportRecord record, CancellationToken cancellationToken)
    {
        var rule = RuleOf(await FindRuleAsync(cancellationToken).ConfigureAwait(false));
        var name = PdfFileNameRule.Render(rule, ValuesOf(record));
        return name.FileName is { } fileName ? fileName : Error.BusinessRule("pdf_export.no_file_name", name.Problem!);
    }

    /// <summary>
    /// Đóng watermark ghi người đang đăng nhập, thời điểm xuất và <paramref name="identity"/> (mã nhận dạng PDF của phiếu, 64 chữ số hệ
    /// 16) lên PDF.
    /// </summary>
    internal async Task<Result<byte[]>> StampAsync(byte[] content, string identity, CancellationToken cancellationToken)
    {
        var exporter = currentUser.UserId is { } userId
            ? await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
            : null;
        if (exporter is null)
        {
            return Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
        }

        try
        {
            return watermarker.Apply(content, PdfWatermark.ForExport(exporter.FullName, exporter.UserName, clock.UtcNow, identity));
        }
        catch (PdfWatermarkException)
        {
            return WatermarkFailed;
        }
    }

    /// <summary>
    /// Ghi nhận phiếu đã xuất ra thư mục (quyết định 114). Giao diện gọi sau khi đã ghi file vào thư mục người dùng chọn hoặc thấy
    /// đúng file đó (cùng mã băm) đã có ở đó; tải một file lẻ không gọi. Chỉ phiếu hoàn tất có PDF đã ký, trong phạm vi người dùng.
    /// Xuất lại thì cập nhật lần gần nhất và tăng số lần xuất. Mỗi lần tải PDF đã được ghi nhật ký (<see cref="GetFileAsync"/>) nên
    /// ở đây không ghi thêm.
    /// </summary>
    public async Task<Result> MarkExportedAsync(Guid formId, MarkPdfExportedRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } userId)
        {
            return Result.Failure(Error.Unauthorized("auth.required", "Vui lòng đăng nhập."));
        }

        var form = await formService.LoadInScopeAsync(formId, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return Result.Failure(NotFound);
        }

        if (form.Status != ConsentFormStatus.Completed || form.SignedPdfKey is null)
        {
            return Result.Failure(NotSigned);
        }

        if (ConsentFormPdfExport.ValidatePath(request.Path, out var path) is { } error)
        {
            return Result.Failure(Error.ValidationField("path", error));
        }

        var existing = await exports.GetExportAsync(form.Id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            exports.Add(ConsentFormPdfExport.Record(form.Id, userId, path, clock.UtcNow));
        }
        else
        {
            existing.RecordAgain(userId, path, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Lý do chưa lấy được mã y tế từ HIS, hiện trên dòng của phiếu; null khi không có gì để báo.</summary>
    private static string? ProblemOf(PatientCodeFill outcome) => outcome switch
    {
        PatientCodeFill.NotFound =>
            "Hồ sơ người bệnh chưa có mã y tế; HIS không trả mã người bệnh của lượt tiếp nhận đã gắn (mọi lượt đã gắn với hồ sơ phải tra lại được, theo số CCCD hoặc họ tên và năm sinh trong hồ sơ). Hãy nhập mã y tế trong hồ sơ người bệnh.",
        PatientCodeFill.Conflicting =>
            "Hồ sơ người bệnh chưa có mã y tế; các lượt tiếp nhận đã gắn với hồ sơ (kể cả phiếu ngày khác, khoa khác) mang mã người bệnh khác nhau trên HIS. Hãy kiểm tra rồi nhập mã y tế trong hồ sơ người bệnh.",
        PatientCodeFill.UsedByAnother =>
            "Hồ sơ người bệnh chưa có mã y tế; mã người bệnh trên HIS của lượt tiếp nhận đã thuộc một hồ sơ khác (có thể trùng hồ sơ). Hãy kiểm tra hồ sơ người bệnh.",
        PatientCodeFill.Unavailable =>
            "Hồ sơ người bệnh chưa có mã y tế; chưa lấy được mã từ HIS (HIS không phản hồi). Bấm Tải lại sau ít phút.",
        PatientCodeFill.SaveConflict =>
            "Hồ sơ người bệnh chưa có mã y tế; hồ sơ vừa được cập nhật cùng lúc nên chưa lưu được mã từ HIS. Bấm Tải lại để thử lại.",
        _ => null,
    };

    private static PdfExportItemDto ToItem(PdfExportRecord record, string rule, bool canFillPatientCode)
    {
        var name = record.SignedPdfSha256 is null
            ? new PdfFileName(null, "Phiếu chưa có PDF đã ký.")
            : PdfFileNameRule.Render(rule, ValuesOf(record));
        return new PdfExportItemDto(
            record.FormId,
            record.FormNo,
            record.PatientName,
            record.PatientCode,
            record.TemplateCode,
            record.TemplateName,
            record.DepartmentName,
            record.CompletedAtUtc,
            record.EncounterNo,
            name.FileName,
            name.FileName is null ? null : record.SignedPdfSha256,
            name.Problem,
            PdfFileNameRule.FolderName(record.TemplateCode),
            record.LastExportedAtUtc,
            record.ExportCount,
            record.LastExportedPath,
            record.LastExportedByName,
            canFillPatientCode && record.PatientCode is null && record.EncounterNo is not null && record.SignedPdfSha256 is not null,
            record.LastExportedAtUtc < record.CompletedAtUtc);
    }

    private static PdfFileNameValues ValuesOf(PdfExportRecord record) =>
        new(record.EncounterNo, record.PatientCode, record.FormNo, record.TemplateCode, record.DepartmentCode, record.CompletedAtUtc);

    private static DateTimeOffset StartOfDayUtc(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset).ToUniversalTime();

    /// <summary>Quy tắc đã lưu; chưa lưu hoặc giá trị không hợp lệ (ví dụ bị sửa thẳng trong CSDL) thì dùng quy tắc mặc định.</summary>
    private static string RuleOf(SystemSetting? setting) =>
        setting is not null && PdfFileNameRule.Validate(setting.Value, out var rule) is null ? rule : PdfFileNameRule.Default;

    private async Task<SystemSetting?> FindRuleAsync(CancellationToken cancellationToken) =>
        (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(s => s.Key == SettingKeys.PdfExportFileNameRule);
}
