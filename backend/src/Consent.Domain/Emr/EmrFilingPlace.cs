using Consent.Domain.Common;

namespace Consent.Domain.Emr;

/// <summary>Loại tài liệu bệnh án được chọn: ID, mã, tên như HIS trả về.</summary>
public sealed record EmrDocumentTypeRef(string Id, string Code, string Name);

/// <summary>Thư mục trên cây bệnh án được chọn: ID, tên, nhóm như HIS trả về.</summary>
/// <param name="Inpatient">Nằm ở cây bệnh án nội trú; <c>false</c> là cây ngoại trú.</param>
public sealed record EmrFolderRef(string Id, string Name, string? GroupName, bool Inpatient);

/// <summary>
/// Nơi lưu PDF của một mẫu phiếu trong bệnh án trên HIS (quyết định 196): loại tài liệu và thư mục của hồ sơ ngoại trú hoặc bệnh án nội trú
/// (quyết định 205). Lưu bản chụp ID, mã, tên như HIS trả về lúc chọn, để gửi phiếu không phải tra lại danh mục. Mỗi mẫu phiếu có tối đa một
/// nơi lưu trên mỗi HIS.
/// </summary>
public sealed class EmrFilingPlace : Entity, IAuditableEntity
{
    public const int TemplateCodeMaxLength = 50;
    public const int IdMaxLength = 50;
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 300;
    public const int GroupNameMaxLength = 50;

    private EmrFilingPlace(Guid id, EmrTarget target, EmrFormKind formKind, string templateCode)
        : base(id)
    {
        Target = target;
        FormKind = formKind;
        TemplateCode = templateCode;
        DocumentTypeId = DocumentTypeCode = DocumentTypeName = FolderId = FolderName = string.Empty;
    }

    public EmrTarget Target { get; private set; }

    public EmrFormKind FormKind { get; private set; }

    /// <summary>Mã mẫu phiếu (mẫu phiếu của bệnh viện, hoặc mã phiếu nhận định).</summary>
    public string TemplateCode { get; private set; }

    /// <summary>ID loại tài liệu bệnh án trên HIS.</summary>
    public string DocumentTypeId { get; private set; }

    /// <summary>Mã loại tài liệu (ghép vào khóa cha của bản đính kèm).</summary>
    public string DocumentTypeCode { get; private set; }

    public string DocumentTypeName { get; private set; }

    /// <summary>ID thư mục trên cây bệnh án của HIS.</summary>
    public string FolderId { get; private set; }

    public string FolderName { get; private set; }

    /// <summary>Nhóm của thư mục (ghép vào khóa cha của bản đính kèm); có thể trống.</summary>
    public string? FolderGroupName { get; private set; }

    /// <summary>Thư mục nằm ở cây bệnh án nội trú: phiếu phải gắn được với bệnh án nội trú của người bệnh thì mới gửi.</summary>
    public bool FolderInpatient { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static EmrFilingPlace Create(
        EmrTarget target,
        EmrFormKind formKind,
        string templateCode,
        EmrDocumentTypeRef documentType,
        EmrFolderRef folder,
        DateTimeOffset nowUtc)
    {
        var place = new EmrFilingPlace(
            Guid.CreateVersion7(), target, formKind, EmrText.Required(templateCode, TemplateCodeMaxLength, "Mã mẫu phiếu"));
        place.Change(documentType, folder, nowUtc);
        return place;
    }

    public void Change(EmrDocumentTypeRef documentType, EmrFolderRef folder, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(documentType);
        ArgumentNullException.ThrowIfNull(folder);
        DocumentTypeId = EmrText.Required(documentType.Id, IdMaxLength, "ID loại tài liệu");
        DocumentTypeCode = EmrText.Required(documentType.Code, CodeMaxLength, "Mã loại tài liệu");
        DocumentTypeName = EmrText.Required(documentType.Name, NameMaxLength, "Tên loại tài liệu");
        FolderId = EmrText.Required(folder.Id, IdMaxLength, "ID thư mục");
        FolderName = EmrText.Required(folder.Name, NameMaxLength, "Tên thư mục");
        FolderGroupName = string.IsNullOrWhiteSpace(folder.GroupName)
            ? null
            : EmrText.Required(folder.GroupName, GroupNameMaxLength, "Nhóm của thư mục");
        FolderInpatient = folder.Inpatient;
        UpdatedAtUtc = nowUtc;
    }
}
