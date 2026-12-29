using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.SigningTimes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Đề xuất thời gian ký (quyết định 176): mỗi người có tối đa một đề xuất còn hiệu lực trên một phiếu.</summary>
internal sealed class SigningTimeRequestConfiguration : IEntityTypeConfiguration<SigningTimeRequest>
{
    public void Configure(EntityTypeBuilder<SigningTimeRequest> builder)
    {
        builder.ToTable("SigningTimeRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Subject).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.SubjectNumber).HasMaxLength(SigningTimeRequest.NumberMaxLength).IsRequired();
        builder.Property(r => r.SubjectTitle).HasMaxLength(SigningTimeRequest.TextMaxLength).IsRequired();
        builder.Property(r => r.StepKey).HasMaxLength(SigningTimeRequest.StepKeyMaxLength).IsUnicode(false);
        builder.Property(r => r.StepLabel).HasMaxLength(SigningTimeRequest.TextMaxLength).IsRequired();
        builder.Property(r => r.RequestedByName).HasMaxLength(SigningTimeRequest.TextMaxLength).IsRequired();
        builder.Property(r => r.Reason).HasMaxLength(SigningTimeRequest.ReasonMaxLength).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.DepartmentDecidedByName).HasMaxLength(SigningTimeRequest.TextMaxLength);
        builder.Property(r => r.PlanningDecidedByName).HasMaxLength(SigningTimeRequest.TextMaxLength);
        builder.Property(r => r.DepartmentNote).HasMaxLength(SigningTimeRequest.ReasonMaxLength);
        builder.Property(r => r.PlanningNote).HasMaxLength(SigningTimeRequest.ReasonMaxLength);
        builder.Property(r => r.RejectReason).HasMaxLength(SigningTimeRequest.ReasonMaxLength);
        builder.Ignore(r => r.IsPending);
        builder.Ignore(r => r.IsOpen);

        // SubjectId trỏ tới một trong hai bảng phiếu nên không có khóa ngoại; phiếu nháp bị xóa thì đề xuất vẫn được giữ.
        builder.HasIndex(r => new { r.SubjectId, r.RequestedByUserId }).IsUnique()
            .HasFilter("[Status] IN ('PendingDepartment', 'PendingPlanning', 'Approved')");
        builder.HasIndex(r => r.SubjectId);
        builder.HasIndex(r => new { r.DepartmentId, r.RequestedAtUtc });
        builder.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}
