using Consent.Domain.Common;

namespace Consent.Domain.ConsentTemplates;

/// <summary>
/// Nơi lưu PDF của một mẫu phiếu trong hồ sơ bệnh án điện tử (EMR) của HIS (quyết định 101): loại tài liệu và nút cây
/// thư mục EMR (hiện chỉ hồ sơ ngoại trú). Lưu bản chụp ID, mã, tên như HIS trả về lúc chọn, để gửi phiếu không phải tra lại
/// danh mục. Mỗi mẫu phiếu có tối đa một cấu hình.
/// </summary>
public sealed class TemplateEmrMapping : Entity, IAuditableEntity
{
    public const int IdMaxLength = 50;
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 300;
    public const int GroupNameMaxLength = 50;

    private TemplateEmrMapping(Guid id, Guid templateId)
        : base(id)
    {
        TemplateId = templateId;
        DocumentTypeId = DocumentTypeCode = DocumentTypeName = FolderId = FolderName = string.Empty;
    }

    public Guid TemplateId { get; private set; }

    /// <summary>ID loại tài liệu EMR trên HIS.</summary>
    public string DocumentTypeId { get; private set; }

    /// <summary>Mã loại tài liệu EMR (ghép vào mã cha của bản đính kèm).</summary>
    public string DocumentTypeCode { get; private set; }

    public string DocumentTypeName { get; private set; }

    /// <summary>ID nút cây thư mục EMR trên HIS.</summary>
    public string FolderId { get; private set; }

    public string FolderName { get; private set; }

    /// <summary>Nhóm của nút cây (ghép vào mã cha của bản đính kèm); có thể trống.</summary>
    public string? FolderGroupName { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static TemplateEmrMapping Create(
        Guid templateId, EmrDocumentTypeRef documentType, EmrFolderRef folder, DateTimeOffset nowUtc)
    {
        if (templateId == Guid.Empty)
        {
            throw new DomainException("Thiếu mẫu phiếu.");
        }

        var mapping = new TemplateEmrMapping(Guid.CreateVersion7(), templateId);
        mapping.Change(documentType, folder, nowUtc);
        return mapping;
    }

    public void Change(EmrDocumentTypeRef documentType, EmrFolderRef folder, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(documentType);
        ArgumentNullException.ThrowIfNull(folder);
        DocumentTypeId = Text(documentType.Id, IdMaxLength, "ID loại tài liệu EMR");
        DocumentTypeCode = Text(documentType.Code, CodeMaxLength, "Mã loại tài liệu EMR");
        DocumentTypeName = Text(documentType.Name, NameMaxLength, "Tên loại tài liệu EMR");
        FolderId = Text(folder.Id, IdMaxLength, "ID nút cây EMR");
        FolderName = Text(folder.Name, NameMaxLength, "Tên nút cây EMR");
        FolderGroupName = string.IsNullOrWhiteSpace(folder.GroupName)
            ? null
            : Text(folder.GroupName, GroupNameMaxLength, "Nhóm của nút cây EMR");
        UpdatedAtUtc = nowUtc;
    }

    private static string Text(string? value, int maxLength, string label)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new DomainException($"{label} không được trống.");
        }

        return text.Length > maxLength ? throw new DomainException($"{label} tối đa {maxLength} ký tự.") : text;
    }
}

/// <summary>Loại tài liệu EMR được chọn: ID, mã, tên như HIS trả về.</summary>
public sealed record EmrDocumentTypeRef(string Id, string Code, string Name);

/// <summary>Nút cây thư mục EMR được chọn: ID, tên, nhóm như HIS trả về.</summary>
public sealed record EmrFolderRef(string Id, string Name, string? GroupName);
