using Consent.Application.Abstractions;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Emr;
using Consent.Domain.OutpatientAssessments;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>Danh mục của HIS để chọn nơi lưu PDF.</summary>
/// <param name="InpatientProblem">Vì sao chưa có cây nội trú (máy chủ chưa cấu hình, câu truy vấn lỗi); trống khi đã đọc được.</param>
public sealed record EmrCatalogDto(
    IReadOnlyList<EmrDocumentType> DocumentTypes, IReadOnlyList<EmrFolder> Folders, string? InpatientProblem);

/// <summary>Nơi lưu đã chọn cho một mẫu phiếu.</summary>
/// <param name="FolderInpatient">Vị trí nằm ở cây bệnh án nội trú; <c>false</c> là cây ngoại trú.</param>
public sealed record EmrPlaceDto(
    string DocumentTypeId,
    string DocumentTypeCode,
    string DocumentTypeName,
    string FolderId,
    string FolderName,
    bool FolderInpatient,
    DateTimeOffset UpdatedAtUtc);

/// <summary>Một mẫu phiếu và nơi lưu PDF trên HIS (<see cref="Place"/> trống: chưa chọn, phiếu theo mẫu này chưa gửi được).</summary>
/// <param name="Inpatient">
/// Mẫu chỉ được nằm ở cây nội trú (<c>true</c>), chỉ ở cây ngoại trú (<c>false</c>), hay chọn được cả hai (<c>null</c>).
/// </param>
public sealed record EmrTemplatePlaceDto(
    EmrFormKind Kind, string TemplateCode, string TemplateName, bool IsActive, bool? Inpatient, EmrPlaceDto? Place);

/// <summary>Chọn loại tài liệu và thư mục cho một mẫu phiếu (ID như HIS trả về).</summary>
public sealed record SetEmrPlaceRequest(EmrFormKind Kind, string? TemplateCode, string? DocumentTypeId, string? FolderId);

/// <summary>
/// Nơi lưu PDF trên HIS theo từng mẫu phiếu (quyết định 196, 201, 205): loại tài liệu và vị trí trên cây bệnh án ngoại trú hoặc nội trú, cho
/// mẫu phiếu của bệnh viện và hai phiếu nhận định ban đầu. Như công cụ ghi file của HIS, người chọn phải xác thực với HIS trước rồi mới lấy
/// được danh mục. Lựa chọn được kiểm tra lại với danh mục HIS lúc lưu.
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
        return catalog.Available
            ? new EmrCatalogDto(catalog.DocumentTypes, catalog.Folders, catalog.InpatientProblem)
            : CatalogUnavailable(catalog);
    }

    /// <summary>
    /// Cây bệnh án bắt buộc của mẫu (quyết định 205): giấy cam kết nhập viện nằm trong bệnh án nội trú; phiếu đăng ký khám và hai phiếu nhận
    /// định là hồ sơ ngoại trú; mẫu khác (<c>null</c>) do người quản lý mẫu chọn.
    /// </summary>
    private static bool? RequiredTree(EmrFormKind kind, string templateCode) => (kind, templateCode) switch
    {
        (EmrFormKind.ConsentForm, DefaultConsentTemplates.InpatientAdmissionCode) => true,
        (EmrFormKind.ConsentForm, not DefaultConsentTemplates.OutpatientRegistrationCode) => null,
        _ => false,
    };

    /// <summary>Tên cây mà mẫu phải nằm ở đó khi vị trí đã chọn ở cây kia; <c>null</c> khi vị trí dùng được.</summary>
    internal static string? WrongTree(EmrFormKind kind, string templateCode, bool folderInpatient) =>
        RequiredTree(kind, templateCode) is { } inpatient && inpatient != folderInpatient ? inpatient ? "nội trú" : "ngoại trú" : null;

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
            new(kind, code, name, active, RequiredTree(kind, code), places.TryGetValue((kind, code), out var place) ? ToDto(place) : null);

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
            // Cây nội trú vừa không đọc được thì vị trí nội trú nào cũng như không còn: nói lý do để thử lại, không bắt chọn chỗ khác.
            return catalog.Value.InpatientProblem is { } problem && RequiredTree(request.Kind, template.Code) is not false
                ? Error.ValidationField(
                    "folderId", $"Không thấy vị trí này trên HIS, và chưa lấy được vị trí nội trú ({problem}). Tải lại danh mục rồi thử lại.")
                : FolderNotFound;
        }

        if (WrongTree(request.Kind, template.Code, folder.Inpatient) is { } tree)
        {
            return Error.ValidationField("folderId", $"Mẫu phiếu này phải nằm ở cây {tree}. Chọn một vị trí {tree}.");
        }

        var documentTypeRef = new EmrDocumentTypeRef(documentType.Id, documentType.Code, documentType.Name);
        var folderRef = new EmrFolderRef(folder.Id, folder.Name, folder.GroupName, folder.Inpatient);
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
        return new EmrTemplatePlaceDto(
            request.Kind, template.Code, template.Name, template.IsActive, RequiredTree(request.Kind, template.Code), ToDto(place));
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
        place.DocumentTypeId, place.DocumentTypeCode, place.DocumentTypeName, place.FolderId, place.FolderName, place.FolderInpatient, place.UpdatedAtUtc);
}
