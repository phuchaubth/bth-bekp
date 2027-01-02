using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Nhóm của bảng thu nhập tăng thêm (quyết định 81e): tên, trang TH1/TH2, thứ tự, các khoa/phòng mặc định.</summary>
internal sealed class BonusGroupConfiguration : IEntityTypeConfiguration<BonusGroup>
{
    public void Configure(EntityTypeBuilder<BonusGroup> builder)
    {
        builder.ToTable("BonusGroups");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Name).HasMaxLength(BonusGroup.NameMaxLength).IsRequired();
        builder.Property(g => g.Page).HasConversion<string>().HasMaxLength(10);
        builder.Ignore(g => g.DepartmentIds);
        builder.HasMany(g => g.Departments).WithOne().HasForeignKey(d => d.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(g => g.Departments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Khoa/phòng mặc định của nhóm: mỗi khoa/phòng tối đa một nhóm. Khoa/phòng lưu theo mã (không khóa ngoại tới danh mục khoa, như bảng
/// chấm công).
/// </summary>
internal sealed class BonusGroupDepartmentConfiguration : IEntityTypeConfiguration<BonusGroupDepartment>
{
    public void Configure(EntityTypeBuilder<BonusGroupDepartment> builder)
    {
        builder.ToTable("BonusGroupDepartments");
        builder.HasKey(d => new { d.GroupId, d.DepartmentId });
        builder.HasIndex(d => d.DepartmentId).IsUnique();
    }
}

/// <summary>Bảng thu nhập tăng thêm: mỗi tháng một bảng; rowversion để hai người sửa, chốt cùng lúc không ghi đè nhau.</summary>
internal sealed class BonusSheetConfiguration : IEntityTypeConfiguration<BonusSheet>
{
    public void Configure(EntityTypeBuilder<BonusSheet> builder)
    {
        builder.ToTable("BonusSheets");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.CreatedByName).HasMaxLength(BonusSheet.ActorNameMaxLength).IsRequired();
        builder.Property(s => s.BuiltByName).HasMaxLength(BonusSheet.ActorNameMaxLength).IsRequired();
        builder.Property(s => s.LockedByName).HasMaxLength(BonusSheet.ActorNameMaxLength);
        builder.Property(s => s.UnlockedByName).HasMaxLength(BonusSheet.ActorNameMaxLength);
        builder.Property(s => s.UnlockReason).HasMaxLength(IncomeBonus.ReasonMaxLength);
        builder.Ignore(s => s.IsEditable);
        builder.Ignore(s => s.PeriodDays);
        builder.HasIndex(s => new { s.Year, s.Month }).IsUnique();
        builder.HasMany(s => s.Rows).WithOne().HasForeignKey(r => r.SheetId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Rows).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Một người trên bảng thu nhập tăng thêm: mỗi bảng mỗi người một dòng.</summary>
internal sealed class BonusRowConfiguration : IEntityTypeConfiguration<BonusRow>
{
    public void Configure(EntityTypeBuilder<BonusRow> builder)
    {
        builder.ToTable("BonusSheetRows");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.DepartmentName).HasMaxLength(BonusRow.NameMaxLength).IsRequired();
        builder.Property(r => r.FullName).HasMaxLength(BonusRow.NameMaxLength).IsRequired();
        builder.Property(r => r.EmployeeCode).HasMaxLength(Domain.Personnel.EmployeeProfile.EmployeeCodeMaxLength);
        builder.Property(r => r.FinanceCode).HasMaxLength(Domain.Personnel.EmployeeProfile.FinanceCodeMaxLength);
        builder.Property(r => r.GroupName).HasMaxLength(BonusRow.NameMaxLength).IsRequired();
        builder.Property(r => r.Page).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.AutoRate).HasPrecision(3, 2);
        builder.Property(r => r.Rate).HasPrecision(3, 2);
        builder.Property(r => r.RateNote).HasMaxLength(IncomeBonus.ReasonMaxLength);
        builder.Property(r => r.AutoExcludedDays).HasPrecision(4, 1);
        builder.Property(r => r.ExcludedDays).HasPrecision(4, 1);
        builder.Property(r => r.ExcludedReason).HasMaxLength(IncomeBonus.ReasonMaxLength);
        builder.Property(r => r.AutoNote).HasMaxLength(IncomeBonus.NoteMaxLength);
        builder.Property(r => r.Note).HasMaxLength(IncomeBonus.NoteMaxLength);
        builder.Property(r => r.EditedByName).HasMaxLength(BonusSheet.ActorNameMaxLength);
        builder.HasIndex(r => new { r.SheetId, r.UserId }).IsUnique();
        builder.HasIndex(r => r.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
