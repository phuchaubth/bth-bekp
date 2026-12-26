using Consent.Domain.ConsentForms;
using Consent.Domain.Exports;
using Consent.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Phiếu đã xuất PDF ra thư mục (quyết định 114): mỗi phiếu một dòng, xóa theo phiếu.</summary>
internal sealed class ConsentFormPdfExportConfiguration : IEntityTypeConfiguration<ConsentFormPdfExport>
{
    public void Configure(EntityTypeBuilder<ConsentFormPdfExport> builder)
    {
        builder.ToTable("ConsentFormPdfExports");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasIndex(x => x.FormId).IsUnique();
        builder.HasOne<ConsentForm>().WithMany().HasForeignKey(x => x.FormId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.LastExportedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.LastPath).HasMaxLength(ConsentFormPdfExport.PathMaxLength).IsRequired();
        builder.HasRowVersion();
    }
}
