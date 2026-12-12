using Consent.Domain.Identity;
using Consent.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

internal sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("PushSubscriptions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Endpoint).HasMaxLength(PushSubscription.EndpointMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(s => s.Endpoint).IsUnique();
        builder.Property(s => s.P256dh).HasMaxLength(PushSubscription.KeyMaxLength).IsUnicode(false).IsRequired();
        builder.Property(s => s.Auth).HasMaxLength(PushSubscription.KeyMaxLength).IsUnicode(false).IsRequired();
        builder.Property(s => s.DeviceName).HasMaxLength(PushSubscription.DeviceNameMaxLength).IsRequired();
        builder.Property(s => s.Topics).HasConversion<int>();
        builder.HasIndex(s => s.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
