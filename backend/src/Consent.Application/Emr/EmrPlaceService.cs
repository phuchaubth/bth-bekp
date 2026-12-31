using Consent.Application.Abstractions;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Emr;
using Consent.Domain.OutpatientAssessments;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>Danh mục của HIS để chọn nơi lưu PDF.</summary>
public sealed record EmrCatalogDto(IReadOnlyList<EmrDocumentType> DocumentTypes, IReadOnlyList<EmrFolder> Folders);

/// <summary>Nơi lưu đã chọn cho một mẫu phiếu.</summary>
public sealed record EmrPlaceDto(
    string DocumentTypeId, string DocumentTypeCode, string DocumentTypeName, string FolderId, string FolderName, DateTimeOffset UpdatedAtUtc);

/// <summary>Một mẫu phiếu và nơi lưu PDF trên HIS (<see cref="Place"/> trống: chưa chọn, phiếu theo mẫu này chưa gửi được).</summary>
public sealed record EmrTemplatePlaceDto(EmrFormKind Kind, string TemplateCode, string TemplateName, bool IsActive, EmrPlaceDto? Place);

/// <summary>Chọn loại tài liệu và thư mục cho một mẫu phiếu (ID như HIS trả về).</summary>
public sealed record SetEmrPlaceRequest(EmrFormKind Kind, string? TemplateCode, string? DocumentTypeId, string? FolderId);

/// <summary>
/// Nơi lưu PDF trên HIS theo từng mẫu phiếu (quyết định 196, 201): loại tài liệu và vị trí trên cây bệnh án của hồ sơ ngoại trú, cho mẫu
/// phiếu của bệnh viện và hai phiếu nhận định ban đầu. Như công cụ ghi file của HIS, người chọn phải xác thực với HIS trước rồi mới lấy được
/// danh mục. Lựa chọn được kiểm tra lại với danh mục HIS lúc lưu.
/// </summary>
public sealed class EmrPlaceService(
    IEmrGateway gateway,
    IConsentTemplateRepository templates,
    IEmrRepository emr,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    private static readonly Error TemplateNotFound = Error.NotFound("consent_templates.not_found", "Không tìm thấy mẫu phiếu.");

    private static readonly Error NotLinked = Error.BusinessRule(
        "emr.account_not_linked", "Bạn chưa xác thực với HIS. Liên kết tài khoản HIS của bạn rồi lấy lại danh mục.");

    // BusinessRule (422) như các lỗi HIS khác: 503 làm giao diện hiện màn hình "Hệ thống đang bảo trì" (quyết định 53).
    private static Error CatalogUnavailable(EmrCatalog catalog) => Error.BusinessRule(
        "emr.unavailable",
        $"Không lấy được danh mục từ HIS{EmrReason.InBrackets(catalog.Reason)}. Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.");

    private static readonly Error DocumentTypeNotFound = Error.ValidationField(
        "documentTypeId", "Loại tài liệu này không còn trong danh mục của HIS. Tải lại danh mục rồi chọn lại.");

    private static readonly Error FolderNotFound = Error.ValidationField(
        "folderId", "Vị trí này không còn trên cây bệnh án của HIS. Tải lại danh mục rồi chọn lại.");

    public async Task<Result<EmrCatalogDto>> GetCatalogAsync(CancellationToken cancellationToken)
    {
        if (gateway.Target is not { } target)
        {
            return EmrSettingsService.NotConfigured;
        }

        var userId = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        if (await emr.GetLinkAsync(target, userId, cancellationToken).ConfigureAwait(false) is null)
        {
            return NotLinked;
        }

        var catalog = await gateway.GetCatalogAsync(cancellationToken).ConfigureAwait(false);
        return catalog.Available ? new EmrCatalogDto(catalog.DocumentTypes, catalog.Folders) : CatalogUnavailable(catalog);
    }

    /// <summary>Hai phiếu nhận định rồi tới mọi mẫu phiếu của bệnh viện (kể cả ngừng dùng), kèm nơi lưu đã chọn.</summary>
    public async Task<Result<IReadOnlyList<EmrTemplatePlaceDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (gateway.Target is not { } target)
        {
            return EmrSettingsService.NotConfigured;
        }

        var places = (await emr.ListPlacesAsync(target, cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => (p.FormKind, p.TemplateCode));
        EmrTemplatePlaceDto Row(EmrFormKind kind, string code, string name, bool active) =>
            new(kind, code, name, active, places.TryGetValue((kind, code), out var place) ? ToDto(place) : null);

        var all = await templates.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<EmrTemplatePlaceDto>>.Success(
        [
            .. all.OrderByDescending(t => t.IsActive).ThenBy(t => t.Code, StringComparer.Ordinal)
                .Select(t => Row(EmrFormKind.ConsentForm, t.Code, t.Name, t.IsActive)),
            .. Enum.GetValues<OutpatientAssessmentKind>()
                .Select(OutpatientAssessmentDefinitions.CodeOf)
                .Select(code => Row(EmrFormKind.Assessment, code, OutpatientAssessmentDefinitions.NameOf(code), active: true)),
        ]);
    }

    public async Task<Result<EmrTemplatePlaceDto>> SetAsync(SetEmrPlaceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gateway.Target is not { } target)
        {
            return EmrSettingsService.NotConfigured;
        }

        var documentTypeId = request.DocumentTypeId?.Trim();
        var folderId = request.FolderId?.Trim();
        if (string.IsNullOrEmpty(documentTypeId))
        {
            return Error.ValidationField("documentTypeId", "Chọn loại tài liệu.");
        }

        if (string.IsNullOrEmpty(folderId))
        {
            return Error.ValidationField("folderId", "Chọn vị trí trên cây bệnh án.");
        }

        if (await FindTemplateAsync(request.Kind, request.TemplateCode, cancellationToken).ConfigureAwait(false) is not { } template)
        {
            return TemplateNotFound;
        }

        var catalog = await GetCatalogAsync(cancellationToken).ConfigureAwait(false);
        if (!catalog.IsSuccess)
        {
            return catalog.Error!;
        }

        if (catalog.Value.DocumentTypes.FirstOrDefault(d => d.Id == documentTypeId) is not { } documentType)
        {
            return DocumentTypeNotFound;
        }

        if (catalog.Value.Folders.FirstOrDefault(f => f.Id == folderId) is not { } folder)
        {
            return FolderNotFound;
        }

        var documentTypeRef = new EmrDocumentTypeRef(documentType.Id, documentType.Code, documentType.Name);
        var folderRef = new EmrFolderRef(folder.Id, folder.Name, folder.GroupName);
        var place = await emr.GetPlaceAsync(target, request.Kind, template.Code, cancellationToken).ConfigureAwait(false);
        if (place is null)
        {
            place = EmrFilingPlace.Create(target, request.Kind, template.Code, documentTypeRef, folderRef, clock.UtcNow);
            emr.Add(place);
        }
        else
        {
            place.Change(documentTypeRef, folderRef, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new EmrTemplatePlaceDto(request.Kind, template.Code, template.Name, template.IsActive, ToDto(place));
    }

    /// <summary>Bỏ nơi lưu của mẫu phiếu: phiếu theo mẫu này không gửi được nữa. Bản đã có trên HIS giữ nguyên.</summary>
    public async Task<Result> ClearAsync(EmrFormKind kind, string templateCode, CancellationToken cancellationToken)
    {
        if (gateway.Target is not { } target)
        {
            return Result.Failure(EmrSettingsService.NotConfigured);
        }

        if (await emr.GetPlaceAsync(target, kind, templateCode?.Trim() ?? string.Empty, cancellationToken).ConfigureAwait(false) is { } place)
        {
            emr.Remove(place);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    private async Task<(string Code, string Name, bool IsActive)?> FindTemplateAsync(
        EmrFormKind kind, string? templateCode, CancellationToken cancellationToken)
    {
        var code = templateCode?.Trim();
        if (kind == EmrFormKind.Assessment)
        {
            return code is OutpatientAssessmentDefinitions.Code or OutpatientAssessmentDefinitions.DoctorCode
                ? (code, OutpatientAssessmentDefinitions.NameOf(code), true)
                : null;
        }

        var template = (await templates.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(t => t.Code == code);
        return template is null ? null : (template.Code, template.Name, template.IsActive);
    }

    private static EmrPlaceDto ToDto(EmrFilingPlace place) => new(
        place.DocumentTypeId, place.DocumentTypeCode, place.DocumentTypeName, place.FolderId, place.FolderName, place.UpdatedAtUtc);
}
