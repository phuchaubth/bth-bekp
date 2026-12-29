using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Nhắc bác sĩ lập phiếu nhận định (quyết định 181): mỗi lượt tiếp nhận một dòng.</summary>
internal sealed class ExaminationAlertConfiguration : IEntityTypeConfiguration<ExaminationAlert>
{
    public void Configure(EntityTypeBuilder<ExaminationAlert> builder)
    {
        builder.ToTable("ExaminationAlerts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.EncounterNo).HasMaxLength(ConsentEncounter.NumberMaxLength).IsRequired();
        builder.Property(a => a.DoctorCode).HasMaxLength(ExaminationAlert.CodeMaxLength).IsRequired();
        builder.Property(a => a.DoctorName).HasMaxLength(ExaminationAlert.NameMaxLength);
        builder.Property(a => a.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => a.EncounterNo).IsUnique();
        builder.HasIndex(a => a.CreatedAtUtc);
    }
}
