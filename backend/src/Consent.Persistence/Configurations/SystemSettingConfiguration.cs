using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

internal sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("SystemSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Key).HasMaxLength(SystemSetting.KeyMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(s => s.Key).IsUnique();
        builder.Property(s => s.Value).HasMaxLength(SystemSetting.ValueMaxLength).IsRequired();
        builder.HasRowVersion();
    }
}

internal sealed class RemoteAccessRequestConfiguration : IEntityTypeConfiguration<RemoteAccessRequest>
{
    public void Configure(EntityTypeBuilder<RemoteAccessRequest> builder)
    {
        builder.ToTable("RemoteAccessRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.RequesterName).HasMaxLength(RemoteAccessRequest.NameMaxLength).IsRequired();
        builder.Property(r => r.IpAddress).HasMaxLength(RemoteAccessRequest.IpMaxLength).IsUnicode(false).IsRequired();
        builder.Property(r => r.Reason).HasMaxLength(RemoteAccessRequest.ReasonMaxLength).IsRequired();
        builder.Property(r => r.DecidedByName).HasMaxLength(RemoteAccessRequest.NameMaxLength);
        builder.Property(r => r.DecisionNote).HasMaxLength(RemoteAccessRequest.NoteMaxLength);
        builder.HasIndex(r => new { r.Status, r.ValidUntilUtc });
        builder.HasIndex(r => r.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasRowVersion();
    }
}
