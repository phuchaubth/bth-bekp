namespace PatientInfo.Api.Tests;

/// <summary>Đọc dòng kết quả của hai câu truy vấn danh mục EMR và kiểm tra cấu hình câu truy vấn (quyết định 101).</summary>
public sealed class EmrCatalogMappingTests
{
    private static Dictionary<string, object?> Row(params (string Column, object? Value)[] cells) =>
        cells.ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void DocumentType_ReadsTheAliasedColumns_AndTrimsText()
    {
        Assert.Equal(
            new EmrDocumentTypeDto("14", "DEMO", "Phiếu mẫu (giả lập)"),
            EmrCatalogRepository.MapDocumentType(Row(("ID", 14), ("code", " DEMO "), ("Name", " Phiếu mẫu (giả lập) "))));
        Assert.Equal(
            new EmrDocumentTypeDto("7", "PCD", "PCD"),
            EmrCatalogRepository.MapDocumentType(Row(("Id", "7"), ("Code", "PCD"), ("Name", "  "))));
    }

    [Theory]
    [InlineData(null, "DEMO")]
    [InlineData(" ", "DEMO")]
    [InlineData("14", null)]
    [InlineData("14", "")]
    public void DocumentType_WithoutAnIdOrACode_IsDropped(string? id, string? code)
    {
        Assert.Null(EmrCatalogRepository.MapDocumentType(Row(("Id", id), ("Code", code), ("Name", "Loại thiếu (giả lập)"))));
    }

    [Fact]
    public void Folder_ReadsTheAliasedColumns()
    {
        Assert.Equal(
            new EmrFolderDto("43", "Hồ sơ ngoại trú (giả lập)", "PK", "40", 2, 5),
            EmrCatalogRepository.MapFolder(Row(
                ("Id", 43), ("Name", " Hồ sơ ngoại trú (giả lập) "), ("GroupName", " PK "), ("ParentId", 40), ("Level", 2), ("SortOrder", "5"))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("43")]
    public void Folder_WithoutAParent_OrPointingAtItself_IsARoot(string? parent)
    {
        var folder = EmrCatalogRepository.MapFolder(Row(("Id", "43"), ("Name", "Gốc (giả lập)"), ("ParentId", parent)));

        Assert.NotNull(folder);
        Assert.Null(folder.ParentId);
    }

    [Fact]
    public void Folder_WithoutAnId_IsDropped_AndMissingTextBecomesEmpty()
    {
        Assert.Null(EmrCatalogRepository.MapFolder(Row(("Id", null), ("Name", "Không ID (giả lập)"))));
        Assert.Equal(
            new EmrFolderDto("50", "50", null, null, null, null),
            EmrCatalogRepository.MapFolder(Row(("Id", 50), ("GroupName", "  "), ("Level", "cấp hai"), ("SortOrder", null))));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("SELECT Ma AS Id, Ma AS Code, Ten AS Name FROM dbo.LoaiTaiLieu", "WITH c AS (SELECT 1 AS Id) SELECT Id FROM c;", true)]
    [InlineData("SELECT 1 AS Id; DELETE dbo.LoaiTaiLieu", null, false)]
    [InlineData(null, "EXEC dbo.LayCay", false)]
    [InlineData("UPDATE dbo.LoaiTaiLieu SET Ten = N''", null, false)]
    public void Queries_MustBeSingleSelects(string? documentTypes, string? folders, bool valid)
    {
        Assert.Equal(
            valid,
            new PatientInfoOptions { EmrDocumentTypeQuery = documentTypes, EmrFolderQuery = folders }.HasValidEmrQueries);
    }
}
