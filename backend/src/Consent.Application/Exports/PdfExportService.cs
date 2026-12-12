using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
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
/// thời điểm xuất (quyết định 115); PDF đã ký lưu trên máy chủ giữ nguyên.
/// </summary>
public sealed class PdfExportService(
    ConsentFormService formService,
    IPdfExportRepository exports,
    ISystemSettingRepository settings,
    IDocumentStore documents,
    IUserRepository users,
    IPdfWatermarker watermarker,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    /// <summary>Số phiếu tối đa trong một danh sách.</summary>
    public const int MaxItems = 500;

    /// <summary>Khoảng ngày dài nhất.</summary>
    public const int MaxDays = 31;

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
    public async Task<Result<PdfExportListDto>> ListAsync(PdfExportQuery query, CancellationToken cancellationToken)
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
        var records = await exports.ListAsync(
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
        var items = records.Take(MaxItems).Select(record => ToItem(record, rule)).ToList();
        return new PdfExportListDto(rule, from, to, items, records.Count > MaxItems, MaxItems);
    }

    /// <summary>
    /// PDF đã ký của một phiếu để ghi vào thư mục, tên file theo quy tắc. Chỉ phiếu hoàn tất trong phạm vi người dùng; file phải khớp
    /// mã băm lưu lúc hoàn tất. File trả về được đóng watermark (họ tên, tên đăng nhập của người xuất, thời điểm xuất) trên mọi trang,
    /// mang mã băm của PDF đã ký trong thông tin file (quyết định 115). Mỗi lần tải được ghi nhật ký kèm tên file.
    /// </summary>
    public async Task<Result<ConsentPdfFile>> GetFileAsync(Guid formId, CancellationToken cancellationToken)
    {
        var exporter = currentUser.UserId is { } userId
            ? await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
            : null;
        if (exporter is null)
        {
            return Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
        }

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

        var rule = RuleOf(await FindRuleAsync(cancellationToken).ConfigureAwait(false));
        var name = PdfFileNameRule.Render(rule, ValuesOf(record));
        if (name.FileName is not { } fileName)
        {
            return Error.BusinessRule("pdf_export.no_file_name", name.Problem!);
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

        byte[] stamped;
        try
        {
            stamped = watermarker.Apply(
                content, PdfWatermark.ForExport(exporter.FullName, exporter.UserName, clock.UtcNow, form.SignedPdfSha256!));
        }
        catch (PdfWatermarkException)
        {
            return WatermarkFailed;
        }

        formService.AddAudit(AuditActions.ConsentFormPdfExported, form.Id, JsonSerializer.Serialize(new { fileName }));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ConsentPdfFile(stamped, fileName);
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

    private static PdfExportItemDto ToItem(PdfExportRecord record, string rule)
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
            record.LastExportedByName);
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
