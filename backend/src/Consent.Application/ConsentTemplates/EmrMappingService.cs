using Consent.Application.Abstractions;
using Consent.Domain.ConsentTemplates;
using Consent.Shared;

namespace Consent.Application.ConsentTemplates;

/// <summary>Danh mục EMR của HIS để chọn nơi lưu PDF (quyết định 101).</summary>
public sealed record EmrCatalogDto(IReadOnlyList<ExternalEmrDocumentType> DocumentTypes, IReadOnlyList<ExternalEmrFolder> Folders);

/// <summary>Loại tài liệu và nút cây EMR đã chọn cho một mẫu phiếu.</summary>
public sealed record EmrTargetDto(
    string DocumentTypeId,
    string DocumentTypeCode,
    string DocumentTypeName,
    string FolderId,
    string FolderName,
    string? FolderGroupName,
    DateTimeOffset UpdatedAtUtc)
{
    public static EmrTargetDto From(TemplateEmrMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        return new EmrTargetDto(
            mapping.DocumentTypeId,
            mapping.DocumentTypeCode,
            mapping.DocumentTypeName,
            mapping.FolderId,
            mapping.FolderName,
            mapping.FolderGroupName,
            mapping.UpdatedAtUtc);
    }
}

/// <summary>Một mẫu phiếu và nơi lưu PDF trong EMR (<see cref="Target"/> trống: chưa cấu hình, chưa gửi được vào EMR).</summary>
public sealed record TemplateEmrMappingDto(Guid TemplateId, string TemplateCode, string TemplateName, bool TemplateIsActive, EmrTargetDto? Target);

/// <summary>Chọn loại tài liệu và nút cây EMR cho một mẫu phiếu (ID như HIS trả về).</summary>
public sealed record SetTemplateEmrMappingRequest(string? DocumentTypeId, string? FolderId);

/// <summary>
/// Cấu hình nơi lưu PDF phiếu đồng thuận trong EMR theo từng mẫu phiếu (quyết định 101): loại tài liệu và nút cây thư mục
/// (hồ sơ ngoại trú). Lựa chọn được kiểm tra lại với danh mục HIS lúc lưu, và lưu kèm mã, tên để gửi phiếu sau này.
/// </summary>
public sealed class EmrMappingService(
    IEmrCatalogSource catalogSource,
    IConsentTemplateRepository templates,
    ITemplateEmrMappingRepository mappings,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    private static readonly Error TemplateNotFound = Error.NotFound("consent_templates.not_found", "Không tìm thấy mẫu phiếu.");

    private static readonly Error Disabled = Error.BusinessRule(
        "emr.disabled", "Chưa kết nối API thông tin người bệnh: chưa lấy được danh mục EMR của HIS.");

    private static readonly Error NotConfigured = Error.BusinessRule(
        "emr.not_configured",
        "API thông tin người bệnh chưa có câu truy vấn danh mục EMR (PatientInfo__EmrDocumentTypeQuery, PatientInfo__EmrFolderQuery): liên hệ phòng CNTT.");

    // BusinessRule (422) như các lỗi HIS khác: 503 làm giao diện hiện màn hình "Hệ thống đang bảo trì" (quyết định 53).
    private static readonly Error Unavailable = Error.BusinessRule(
        "emr.unavailable", "Không lấy được danh mục EMR từ HIS (API thông tin người bệnh hoặc CSDL bệnh viện không trả lời). Thử lại sau.");

    private static readonly Error DocumentTypeNotFound = Error.BusinessRule(
        "emr.document_type_not_found", "Loại tài liệu đã chọn không còn trong danh mục EMR của HIS. Tải lại danh mục rồi chọn lại.");

    private static readonly Error FolderNotFound = Error.BusinessRule(
        "emr.folder_not_found", "Nút cây đã chọn không còn trong cây thư mục EMR của HIS. Tải lại danh mục rồi chọn lại.");

    /// <summary>Danh mục loại tài liệu và cây thư mục EMR, lấy trực tiếp từ HIS.</summary>
    public async Task<Result<EmrCatalogDto>> GetCatalogAsync(CancellationToken cancellationToken)
    {
        var catalog = await catalogSource.GetAsync(cancellationToken).ConfigureAwait(false);
        return ToError(catalog.Status) is { } error
            ? Result<EmrCatalogDto>.Failure(error)
            : Result<EmrCatalogDto>.Success(new EmrCatalogDto(catalog.DocumentTypes, catalog.Folders));
    }

    /// <summary>Mọi mẫu phiếu (kể cả ngừng dùng) kèm nơi lưu EMR đã cấu hình, xếp theo mã mẫu.</summary>
    public async Task<IReadOnlyList<TemplateEmrMappingDto>> ListAsync(CancellationToken cancellationToken)
    {
        var all = await templates.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false);
        var byTemplate = (await mappings.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.TemplateId);
        return
        [
            .. all.OrderBy(t => t.Code, StringComparer.Ordinal).Select(t => new TemplateEmrMappingDto(
                t.Id,
                t.Code,
                t.Name,
                t.IsActive,
                byTemplate.TryGetValue(t.Id, out var mapping) ? EmrTargetDto.From(mapping) : null)),
        ];
    }

    /// <summary>Chọn loại tài liệu và nút cây cho mẫu phiếu; kiểm tra lại với danh mục HIS hiện tại.</summary>
    public async Task<Result<TemplateEmrMappingDto>> SetAsync(
        Guid templateId, SetTemplateEmrMappingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var documentTypeId = request.DocumentTypeId?.Trim();
        var folderId = request.FolderId?.Trim();
        if (string.IsNullOrEmpty(documentTypeId) || string.IsNullOrEmpty(folderId))
        {
            return Result<TemplateEmrMappingDto>.Failure(Error.Validation(
                "emr.selection_required", "Chọn loại tài liệu và nút cây EMR."));
        }

        var template = await templates.GetByIdAsync(templateId, cancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Result<TemplateEmrMappingDto>.Failure(TemplateNotFound);
        }

        var catalog = await catalogSource.GetAsync(cancellationToken).ConfigureAwait(false);
        if (ToError(catalog.Status) is { } error)
        {
            return Result<TemplateEmrMappingDto>.Failure(error);
        }

        var documentType = catalog.DocumentTypes.FirstOrDefault(d => d.Id == documentTypeId);
        if (documentType is null)
        {
            return Result<TemplateEmrMappingDto>.Failure(DocumentTypeNotFound);
        }

        var folder = catalog.Folders.FirstOrDefault(f => f.Id == folderId);
        if (folder is null)
        {
            return Result<TemplateEmrMappingDto>.Failure(FolderNotFound);
        }

        var documentTypeRef = new EmrDocumentTypeRef(documentType.Id, documentType.Code, documentType.Name);
        var folderRef = new EmrFolderRef(folder.Id, folder.Name, folder.GroupName);
        var mapping = await mappings.GetByTemplateAsync(templateId, cancellationToken).ConfigureAwait(false);
        if (mapping is null)
        {
            mapping = TemplateEmrMapping.Create(templateId, documentTypeRef, folderRef, clock.UtcNow);
            mappings.Add(mapping);
        }
        else
        {
            mapping.Change(documentTypeRef, folderRef, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result<TemplateEmrMappingDto>.Success(
            new TemplateEmrMappingDto(template.Id, template.Code, template.Name, template.IsActive, EmrTargetDto.From(mapping)));
    }

    /// <summary>Bỏ cấu hình EMR của mẫu phiếu (phiếu theo mẫu này không gửi vào EMR). Không cần HIS.</summary>
    public async Task<Result> ClearAsync(Guid templateId, CancellationToken cancellationToken)
    {
        if (await templates.GetByIdAsync(templateId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result.Failure(TemplateNotFound);
        }

        if (await mappings.GetByTemplateAsync(templateId, cancellationToken).ConfigureAwait(false) is { } mapping)
        {
            mappings.Remove(mapping);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    private static Error? ToError(EmrCatalogStatus status) => status switch
    {
        EmrCatalogStatus.Found => null,
        EmrCatalogStatus.NotConfigured => NotConfigured,
        EmrCatalogStatus.Disabled => Disabled,
        _ => Unavailable,
    };
}
