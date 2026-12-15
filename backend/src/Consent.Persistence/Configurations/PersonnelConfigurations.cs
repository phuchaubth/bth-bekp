using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Consent.Domain.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>
/// Hồ sơ nhân viên (quyết định 78): mỗi tài khoản một hồ sơ, mã nhân viên, Mã TCKT (quyết định 81e) không trùng (chỉ mục lọc bỏ hồ sơ
/// chưa có mã); nhóm thu nhập tăng thêm riêng phải là nhóm đang có.
/// </summary>
internal sealed class EmployeeProfileConfiguration : IEntityTypeConfiguration<EmployeeProfile>
{
    public void Configure(EntityTypeBuilder<EmployeeProfile> builder)
    {
        builder.ToTable("EmployeeProfiles");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.EmployeeCode).HasMaxLength(EmployeeProfile.EmployeeCodeMaxLength);
        builder.Property(p => p.Position).HasMaxLength(EmployeeProfile.PositionMaxLength);
        builder.Property(p => p.JobTitle).HasMaxLength(EmployeeProfile.JobTitleMaxLength);
        builder.Property(p => p.LeaveTrack).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.FinanceCode).HasMaxLength(EmployeeProfile.FinanceCodeMaxLength);
        builder.Property(p => p.BonusRate).HasPrecision(3, 2);
        builder.HasIndex(p => p.UserId).IsUnique();
        builder.HasIndex(p => p.EmployeeCode).IsUnique().HasFilter("[EmployeeCode] IS NOT NULL");
        builder.HasIndex(p => p.FinanceCode).IsUnique().HasFilter("[FinanceCode] IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
        // Xóa nhóm (chỉ khi không nhân viên nào đang chọn, quyết định 81e): hồ sơ của tài khoản đã xóa, tài khoản màn hình còn trỏ tới nhóm thì
        // về "theo nhóm của khoa/phòng".
        builder.HasOne<BonusGroup>().WithMany().HasForeignKey(p => p.BonusGroupId).OnDelete(DeleteBehavior.SetNull);
        builder.HasRowVersion();
    }
}

/// <summary>Số phép năm Phòng TCCB chốt: mỗi người mỗi năm một dòng.</summary>
internal sealed class LeaveEntitlementConfiguration : IEntityTypeConfiguration<LeaveEntitlement>
{
    public void Configure(EntityTypeBuilder<LeaveEntitlement> builder)
    {
        builder.ToTable("LeaveEntitlements");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Days).HasPrecision(4, 1);
        builder.Property(e => e.Note).HasMaxLength(LeaveEntitlement.NoteMaxLength);
        builder.HasIndex(e => new { e.UserId, e.Year }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Đơn nghỉ phép năm: khoa/phòng lưu theo lúc làm đơn (không khóa ngoại tới danh mục khoa, như phiếu điều chuyển thiết bị); rowversion
/// để hai người duyệt cùng lúc không ghi đè nhau.
/// </summary>
internal sealed class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    public void Configure(EntityTypeBuilder<LeaveRequest> builder)
    {
        builder.ToTable("LeaveRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Number).HasMaxLength(LeaveRequest.NumberMaxLength).IsRequired();
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.FullName).HasMaxLength(LeaveRequest.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(r => r.Reason).HasMaxLength(LeaveRequest.ReasonMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(r => r.Days).HasPrecision(4, 1);
        builder.Property(r => r.Track).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.RejectedStep).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(r => r.IsPending);
        builder.Ignore(r => r.IsActive);
        builder.Ignore(r => r.CurrentStep);
        builder.Ignore(r => r.CanEscalate);
        builder.Ignore(r => r.Steps);

        // Đơn của một người theo năm (số phép, trùng ngày), danh sách theo trạng thái, theo khoa.
        builder.HasIndex(r => new { r.UserId, r.Year });
        builder.HasIndex(r => new { r.Status, r.FromDate });
        builder.HasIndex(r => new { r.DepartmentId, r.Year });
        builder.HasIndex(r => new { r.Year, r.CreatedAtUtc });
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Entries).WithOne().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Nhật ký của đơn nghỉ phép: chỉ thêm.</summary>
internal sealed class LeaveEntryConfiguration : IEntityTypeConfiguration<LeaveEntry>
{
    public void Configure(EntityTypeBuilder<LeaveEntry> builder)
    {
        builder.ToTable("LeaveRequestEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Step).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Note).HasMaxLength(LeaveRequest.NoteMaxLength);
        builder.Property(e => e.Text).HasMaxLength(LeaveEntry.TextMaxLength).IsRequired();
        builder.Property(e => e.ActorName).HasMaxLength(LeaveRequest.NameMaxLength).IsRequired();
        builder.HasIndex(e => new { e.RequestId, e.AtUtc });
    }
}
