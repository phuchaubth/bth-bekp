using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Các lần đã nhắc điều dưỡng về phiếu nhận định (quyết định 184); khóa chính tính từ lượt hoặc phiếu nên không trùng.</summary>
internal sealed class NurseAssessmentAlertConfiguration : IEntityTypeConfiguration<NurseAssessmentAlert>
{
    public void Configure(EntityTypeBuilder<NurseAssessmentAlert> builder)
    {
        builder.ToTable("NurseAssessmentAlerts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.EncounterNo).HasMaxLength(ConsentEncounter.NumberMaxLength);
        builder.HasIndex(a => a.EncounterNo).IsUnique().HasFilter("[EncounterNo] IS NOT NULL");
        builder.HasIndex(a => a.AssessmentId).IsUnique().HasFilter("[AssessmentId] IS NOT NULL");
        builder.HasIndex(a => a.CreatedAtUtc);
    }
}
