using Consent.Domain.Common;
using Consent.Domain.Exports;

namespace Consent.Domain.Tests;

/// <summary>Phiếu đã xuất PDF ra thư mục (quyết định 114). Dữ liệu giả lập.</summary>
public sealed class ConsentFormPdfExportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid FormId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void Record_IsTheFirstExport_WithTheTrimmedPath()
    {
        var export = ConsentFormPdfExport.Record(FormId, UserId, @"  PDF phiếu\CK-01\TN-0001-BN000125.pdf ", Now);

        Assert.Equal(
            (FormId, Now, Now, UserId, @"PDF phiếu\CK-01\TN-0001-BN000125.pdf", 1),
            (export.FormId, export.FirstExportedAtUtc, export.LastExportedAtUtc, export.LastExportedByUserId, export.LastPath,
                export.ExportCount));
    }

    [Fact]
    public void RecordAgain_UpdatesTheLastExport_CountsIt_AndKeepsTheFirst()
    {
        var export = ConsentFormPdfExport.Record(FormId, UserId, @"PDF phiếu\CK-01\a.pdf", Now);
        var other = Guid.NewGuid();

        export.RecordAgain(other, @"PDF lần 2\CK-01\a (2).pdf", Now.AddDays(1));
        export.RecordAgain(other, @"PDF lần 3\CK-01\a.pdf", Now.AddDays(2));

        Assert.Equal(
            (Now, Now.AddDays(2), other, @"PDF lần 3\CK-01\a.pdf", 3),
            (export.FirstExportedAtUtc, export.LastExportedAtUtc, export.LastExportedByUserId, export.LastPath, export.ExportCount));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("PDF\tphiếu\\a.pdf")]
    public void InvalidPath_IsRefused(string? path)
    {
        Assert.NotNull(ConsentFormPdfExport.ValidatePath(path, out _));
        Assert.Throws<DomainException>(() => ConsentFormPdfExport.Record(FormId, UserId, path!, Now));
        var export = ConsentFormPdfExport.Record(FormId, UserId, "a.pdf", Now);
        Assert.Throws<DomainException>(() => export.RecordAgain(UserId, path!, Now));
        Assert.Equal(("a.pdf", 1), (export.LastPath, export.ExportCount));
    }

    [Fact]
    public void Path_UpToTheMaximumLength_IsAccepted()
    {
        var longest = new string('a', ConsentFormPdfExport.PathMaxLength);

        Assert.Null(ConsentFormPdfExport.ValidatePath(" " + longest + " ", out var normalized));
        Assert.Equal(longest, normalized);
        Assert.NotNull(ConsentFormPdfExport.ValidatePath(longest + "a", out _));
    }

    [Fact]
    public void Record_RequiresFormAndUser()
    {
        Assert.Throws<DomainException>(() => ConsentFormPdfExport.Record(Guid.Empty, UserId, "a.pdf", Now));
        Assert.Throws<DomainException>(() => ConsentFormPdfExport.Record(FormId, Guid.Empty, "a.pdf", Now));
        var export = ConsentFormPdfExport.Record(FormId, UserId, "a.pdf", Now);
        Assert.Throws<DomainException>(() => export.RecordAgain(Guid.Empty, "a.pdf", Now));
    }
}
