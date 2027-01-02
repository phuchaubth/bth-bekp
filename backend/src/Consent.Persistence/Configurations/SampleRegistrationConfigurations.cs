using Consent.Domain.Identity;
using Consent.Domain.SampleRegistrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Consent.Persistence.Configurations;

/// <summary>Danh mục đơn vị gửi mẫu cận lâm sàng (quyết định 118).</summary>
internal sealed class SampleUnitConfiguration : IEntityTypeConfiguration<SampleUnit>
{
    public void Configure(EntityTypeBuilder<SampleUnit> builder)
    {
        builder.ToTable("SampleUnits");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Code).HasMaxLength(SampleUnit.CodeMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(u => u.Code).IsUnique();
        builder.Property(u => u.Name).HasMaxLength(SampleUnit.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(u => u.Note).HasMaxLength(SampleUnit.NoteMaxLength);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu (quyết định 118). Số căn cước, số thẻ BHYT, số điện thoại lưu dạng bản mã;
/// tìm theo số căn cước, số hộ chiếu qua chỉ mục mù <see cref="PatientConfiguration.CitizenIdHash"/> (không duy nhất: một người có
/// thể được đăng ký nhiều lần, mỗi lần gửi mẫu).
/// </summary>
internal sealed class SampleRegistrationConfiguration : IEntityTypeConfiguration<SampleRegistration>
{
    private const int EncryptedColumnLength = 512;

    public void Configure(EntityTypeBuilder<SampleRegistration> builder)
    {
        builder.ToTable("SampleRegistrations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Number).HasMaxLength(SampleRegistration.NumberMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.FullName).HasMaxLength(SampleRegistration.FullNameMaxLength).IsRequired()
            .UseCollation(Collations.AccentInsensitive);
        builder.Property(r => r.Gender).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Ethnicity).HasMaxLength(SampleRegistration.EthnicityMaxLength).IsRequired();
        builder.Property(r => r.Religion).HasMaxLength(SampleRegistration.ReligionMaxLength).IsRequired();
        builder.Property(r => r.EducationLevel).HasMaxLength(SampleRegistration.EducationLevelMaxLength);
        builder.Property(r => r.Occupation).HasMaxLength(SampleRegistration.OccupationMaxLength);
        builder.Property(r => r.PermanentAddress).HasMaxLength(SampleRegistration.AddressMaxLength).IsRequired();
        builder.Property(r => r.CurrentAddress).HasMaxLength(SampleRegistration.AddressMaxLength);
        builder.Property(r => r.CreatedByName).HasMaxLength(SampleRegistration.ActorNameMaxLength).IsRequired();
        builder.Property(r => r.CancelledByName).HasMaxLength(SampleRegistration.ActorNameMaxLength);
        builder.Property(r => r.CancelReason).HasMaxLength(SampleRegistration.CancelReasonMaxLength);
        builder.Ignore(r => r.IsCancelled);
        builder.Property(r => r.ReceivedByName).HasMaxLength(SampleRegistration.ActorNameMaxLength);
        builder.Ignore(r => r.IsReceived);

        builder.Property<string?>(PatientConfiguration.CitizenIdHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        builder.HasIndex(PatientConfiguration.CitizenIdHash);

        // Danh sách theo đơn vị, mới lập trước; xuất theo khoảng ngày lập.
        builder.HasIndex(r => new { r.SampleUnitId, r.CreatedAtUtc });
        builder.HasIndex(r => r.CreatedAtUtc);
        builder.HasOne<SampleUnit>().WithMany().HasForeignKey(r => r.SampleUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }

    /// <summary>Cột nhạy cảm lưu dạng bản mã (tên cột có hậu tố "Encrypted"), như hồ sơ người bệnh.</summary>
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedStringConverter encrypted) =>
        modelBuilder.Entity<SampleRegistration>(builder =>
        {
            builder.Property(r => r.CitizenId).HasColumnName("CitizenIdEncrypted").HasMaxLength(EncryptedColumnLength).IsUnicode(false)
                .HasConversion((ValueConverter)encrypted);
            builder.Property(r => r.HealthInsuranceNumber).HasColumnName("HealthInsuranceNumberEncrypted")
                .HasMaxLength(EncryptedColumnLength).IsUnicode(false).HasConversion((ValueConverter)encrypted);
            builder.Property(r => r.PhoneNumber).HasColumnName("PhoneNumberEncrypted").HasMaxLength(EncryptedColumnLength)
                .IsUnicode(false).IsRequired().HasConversion((ValueConverter)encrypted);
        });
}
