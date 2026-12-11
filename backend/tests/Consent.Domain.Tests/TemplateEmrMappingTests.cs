using Consent.Domain.Common;
using Consent.Domain.ConsentTemplates;

namespace Consent.Domain.Tests;

/// <summary>Nơi lưu PDF của mẫu phiếu trong EMR (quyết định 101). Dữ liệu giả lập.</summary>
public sealed class TemplateEmrMappingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_TrimsTheSnapshot_AndAnEmptyGroupBecomesNull()
    {
        var templateId = Guid.NewGuid();

        var mapping = TemplateEmrMapping.Create(
            templateId, new(" 14 ", " DEMO ", " Phiếu mẫu (giả lập) "), new(" 43 ", " Phiếu đồng thuận (giả lập) ", "  "), Now);

        Assert.Equal(
            (templateId, "14", "DEMO", "Phiếu mẫu (giả lập)", "43", "Phiếu đồng thuận (giả lập)", (string?)null, Now),
            (mapping.TemplateId, mapping.DocumentTypeId, mapping.DocumentTypeCode, mapping.DocumentTypeName, mapping.FolderId,
                mapping.FolderName, mapping.FolderGroupName, mapping.UpdatedAtUtc));
    }

    [Fact]
    public void Change_ReplacesTheWholeSnapshot()
    {
        var mapping = TemplateEmrMapping.Create(Guid.NewGuid(), new("14", "DEMO", "Phiếu mẫu"), new("43", "Nút", "PK"), Now);

        mapping.Change(new("7", "PCD", "Phiếu cam đoan"), new("40", "Gốc", null), Now.AddHours(1));

        Assert.Equal(("7", "PCD", "40", (string?)null, Now.AddHours(1)),
            (mapping.DocumentTypeId, mapping.DocumentTypeCode, mapping.FolderId, mapping.FolderGroupName, mapping.UpdatedAtUtc));
    }

    [Theory]
    [InlineData("", "DEMO", "Tên", "43", "Nút", null)]
    [InlineData("14", " ", "Tên", "43", "Nút", null)]
    [InlineData("14", "DEMO", "", "43", "Nút", null)]
    [InlineData("14", "DEMO", "Tên", "", "Nút", null)]
    [InlineData("14", "DEMO", "Tên", "43", " ", null)]
    public void MissingValues_AreRefused(string typeId, string code, string name, string folderId, string folderName, string? group)
    {
        Assert.Throws<DomainException>(() =>
            TemplateEmrMapping.Create(Guid.NewGuid(), new(typeId, code, name), new(folderId, folderName, group), Now));
    }

    [Fact]
    public void TooLongValues_AreRefused_AndATemplateIsRequired()
    {
        var longCode = new string('A', TemplateEmrMapping.CodeMaxLength + 1);
        var longGroup = new string('G', TemplateEmrMapping.GroupNameMaxLength + 1);

        Assert.Throws<DomainException>(() => TemplateEmrMapping.Create(Guid.NewGuid(), new("14", longCode, "Tên"), new("43", "Nút", null), Now));
        Assert.Throws<DomainException>(() => TemplateEmrMapping.Create(Guid.NewGuid(), new("14", "DEMO", "Tên"), new("43", "Nút", longGroup), Now));
        Assert.Throws<DomainException>(() => TemplateEmrMapping.Create(Guid.Empty, new("14", "DEMO", "Tên"), new("43", "Nút", null), Now));
        _ = TemplateEmrMapping.Create(
            Guid.NewGuid(), new("14", new string('A', TemplateEmrMapping.CodeMaxLength), "Tên"), new("43", "Nút", new string('G', TemplateEmrMapping.GroupNameMaxLength)), Now);
    }
}
