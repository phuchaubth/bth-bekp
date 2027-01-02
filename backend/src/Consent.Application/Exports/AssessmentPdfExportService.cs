using System.Globalization;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Auditing;
using Consent.Domain.Emr;
using Consent.Domain.Exports;
using Consent.Shared;

namespace Consent.Application.Exports;

/// <summary>
/// Xuất PDF phiếu nhận định ban đầu ngoại trú ra thư mục, như phiếu đồng thuận (quyết định 142): cùng quy tắc đặt tên file, thư mục con
/// theo mã mẫu, watermark người xuất, lấy mã y tế từ HIS và ghi nhận phiếu đã xuất. Cần quyền xuất dữ liệu (API kiểm tra) và quyền xem
/// phiếu nhận định; phạm vi khoa như khi xem phiếu.
/// <para>
/// PDF của phiếu nhận định không lưu trên máy chủ mà dựng lại mỗi lần, nên file được nhận ra bằng mã của lần ký
/// (<see cref="IdentityOf"/>) thay cho mã băm của PDF đã ký. Phiếu mở lại rồi ký lại có mã khác và được coi là chưa xuất.
/// </para>
/// </summary>
public sealed class AssessmentPdfExportService(
    PdfExportService common,
    OutpatientAssessmentService service,
    IOutpatientAssessmentRepository assessments,
    IConsentPdfRenderer pdfRenderer,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    private static readonly Error NotCompleted = Error.BusinessRule("pdf_export.not_signed", "Chỉ xuất được phiếu đã hoàn tất.");

    /// <summary>Phiếu hoàn tất trong khoảng ngày kèm tên file theo quy tắc, hoặc lý do không xuất được.</summary>
    public async Task<Result<PdfExportListDto>> ListAsync(PdfExportQuery query, CancellationToken cancellationToken)
    {
        if (!service.CanRead)
        {
            return OutpatientAssessmentService.NoReadPermission;
        }

        return await common.ListAsync(
            query,
            EmrFormKind.Assessment,
            async (search, token) =>
                [.. (await assessments.ListForExportAsync(search, token).ConfigureAwait(false)).Select(WithTemplate)],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lấy mã y tế từ HIS cho hồ sơ chưa có mã của các phiếu đã gắn lượt tiếp nhận (như quyết định 127).</summary>
    public async Task<Result<PdfPatientCodeFillDto>> FillPatientCodesAsync(
        FillPdfPatientCodesRequest request, CancellationToken cancellationToken)
    {
        if (!service.CanRead)
        {
            return OutpatientAssessmentService.NoReadPermission;
        }

        return await common.FillPatientCodesAsync(
            request,
            (ids, token) => assessments.ListPatientCodeCandidatesAsync(ids, service.ScopeAll ? null : currentUser.DepartmentIds, token),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>PDF của một phiếu hoàn tất, có watermark người xuất, tên file theo quy tắc. Mỗi lần tải được ghi nhật ký.</summary>
    public async Task<Result<ConsentPdfFile>> GetFileAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await service.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var assessment = loaded.Value;
        if (!assessment.IsCompleted
            || await assessments.GetForExportAsync(id, cancellationToken).ConfigureAwait(false) is not { } record)
        {
            return NotCompleted;
        }

        record = WithTemplate(record);
        var named = await common.FileNameAsync(record, cancellationToken).ConfigureAwait(false);
        if (named.IsFailure)
        {
            return named.Error!;
        }

        var content = pdfRenderer.Render(await service.BuildPdfDocumentAsync(assessment, cancellationToken).ConfigureAwait(false));
        var stamped = await common.StampAsync(content, record.SignedPdfSha256!, cancellationToken).ConfigureAwait(false);
        if (stamped.IsFailure)
        {
            return stamped.Error!;
        }

        service.AddAudit(
            AuditActions.OutpatientAssessmentPdfExported, assessment.Id, new { number = assessment.Number, fileName = named.Value });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ConsentPdfFile(stamped.Value, named.Value);
    }

    /// <summary>Ghi nhận phiếu đã xuất ra thư mục, sau khi giao diện đã ghi file (như quyết định 114).</summary>
    public async Task<Result> MarkExportedAsync(Guid id, MarkPdfExportedRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await service.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error!);
        }

        if (currentUser.UserId is not { } userId)
        {
            return Result.Failure(Error.Unauthorized("auth.required", "Vui lòng đăng nhập."));
        }

        if (!loaded.Value.IsCompleted)
        {
            return Result.Failure(NotCompleted);
        }

        if (ConsentFormPdfExport.ValidatePath(request.Path, out var path) is { } error)
        {
            return Result.Failure(Error.ValidationField("path", error));
        }

        loaded.Value.RecordPdfExport(userId, path, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// Mã nhận dạng PDF của một lần ký, dạng SHA-256 như phiếu đồng thuận: phiếu đã ký không đổi nội dung cho tới khi mở lại và ký lại
    /// vào thời điểm khác.
    /// </summary>
    internal static string IdentityOf(Guid id, DateTimeOffset completedAtUtc) =>
        ConsentFormService.Sha256(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"OutpatientAssessment:{id:D}:{completedAtUtc.UtcTicks}")));

    private static PdfExportRecord WithTemplate(PdfExportRecord record) => record with
    {
        TemplateName = OutpatientAssessmentDefinitions.NameOf(record.TemplateCode),
        SignedPdfSha256 = IdentityOf(record.FormId, record.CompletedAtUtc),
    };
}
