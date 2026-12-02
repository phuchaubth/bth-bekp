using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Danh mục ký hiệu chấm công (quyết định 81): mã không trùng, không phân biệt hoa thường, phân biệt dấu (Đ khác D).</summary>
internal sealed class AttendanceSymbolConfiguration : IEntityTypeConfiguration<AttendanceSymbol>
{
    public void Configure(EntityTypeBuilder<AttendanceSymbol> builder)
    {
        builder.ToTable("AttendanceSymbols");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Code).HasMaxLength(AttendanceSymbol.CodeMaxLength).IsRequired()
            .UseCollation(Collations.CaseInsensitiveAccentSensitive);
        builder.HasIndex(s => s.Code).IsUnique();
        builder.Property(s => s.Name).HasMaxLength(AttendanceSymbol.NameMaxLength).IsRequired();
        builder.Property(s => s.Category).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.Family).HasMaxLength(AttendanceSymbol.CodeMaxLength).UseCollation(Collations.CaseInsensitiveAccentSensitive);
        builder.Property(s => s.DayKind).HasConversion<string>().HasMaxLength(20);
        builder.HasRowVersion();
    }
}

/// <summary>Ngày lễ của chấm công do Phòng TCCB khai báo: mỗi ngày một dòng.</summary>
internal sealed class AttendanceHolidayConfiguration : IEntityTypeConfiguration<AttendanceHoliday>
{
    public void Configure(EntityTypeBuilder<AttendanceHoliday> builder)
    {
        builder.ToTable("AttendanceHolidays");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Name).HasMaxLength(AttendanceHoliday.NameMaxLength).IsRequired();
        builder.HasIndex(h => h.Date).IsUnique();
    }
}

/// <summary>
/// Bảng chấm công của khoa trong một kỳ: mỗi khoa mỗi tháng một bảng. Khoa/phòng lưu theo mã (không khóa ngoại tới danh mục khoa, như
/// đơn nghỉ phép); rowversion để người chấm công và Phòng TCCB thao tác cùng lúc không ghi đè nhau.
/// </summary>
internal sealed class AttendanceSheetConfiguration : IEntityTypeConfiguration<AttendanceSheet>
{
    public void Configure(EntityTypeBuilder<AttendanceSheet> builder)
    {
        builder.ToTable("AttendanceSheets");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.SubmittedByName).HasMaxLength(AttendanceSheet.ActorNameMaxLength);
        builder.Property(s => s.ApprovedByName).HasMaxLength(AttendanceSheet.ActorNameMaxLength);
        builder.Property(s => s.ReturnedByName).HasMaxLength(AttendanceSheet.ActorNameMaxLength);
        builder.Property(s => s.ReturnReason).HasMaxLength(AttendanceSheet.ReasonMaxLength);
        builder.Ignore(s => s.IsEditable);
        builder.Ignore(s => s.MemberIds);
        builder.HasIndex(s => new { s.DepartmentId, s.Year, s.Month }).IsUnique();
        builder.HasIndex(s => new { s.Year, s.Month, s.Status });
        builder.HasMany(s => s.Members).WithOne().HasForeignKey(m => m.SheetId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(s => s.Marks).WithOne().HasForeignKey(m => m.SheetId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Marks).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Dòng nhân viên của bảng chấm công.</summary>
internal sealed class AttendanceSheetMemberConfiguration : IEntityTypeConfiguration<AttendanceSheetMember>
{
    public void Configure(EntityTypeBuilder<AttendanceSheetMember> builder)
    {
        builder.ToTable("AttendanceSheetMembers");
        builder.HasKey(m => new { m.SheetId, m.UserId });
        builder.HasIndex(m => m.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Ô nửa ngày người chấm công đã ghi: mỗi người, mỗi ngày, mỗi buổi một dòng trong một bảng.</summary>
internal sealed class AttendanceMarkConfiguration : IEntityTypeConfiguration<AttendanceMark>
{
    public void Configure(EntityTypeBuilder<AttendanceMark> builder)
    {
        builder.ToTable("AttendanceMarks");
        builder.Property(m => m.Half).HasConversion<string>().HasMaxLength(10);
        builder.HasKey(m => new { m.SheetId, m.UserId, m.Date, m.Half });
        builder.Property(m => m.Code).HasMaxLength(AttendanceSymbol.CodeMaxLength).UseCollation(Collations.CaseInsensitiveAccentSensitive);
        builder.HasIndex(m => new { m.UserId, m.Date });
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Nhân viên xác nhận công: mỗi người mỗi ngày một lần.</summary>
internal sealed class AttendanceConfirmationConfiguration : IEntityTypeConfiguration<AttendanceConfirmation>
{
    public void Configure(EntityTypeBuilder<AttendanceConfirmation> builder)
    {
        builder.ToTable("AttendanceConfirmations");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Codes).HasMaxLength(AttendanceConfirmation.CodesMaxLength).IsRequired();
        builder.HasIndex(c => new { c.UserId, c.Date }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Đề nghị sửa công: khoa xem đề nghị chờ duyệt, nhân viên xem đề nghị của mình theo ngày.</summary>
internal sealed class AttendanceCorrectionConfiguration : IEntityTypeConfiguration<AttendanceCorrection>
{
    public void Configure(EntityTypeBuilder<AttendanceCorrection> builder)
    {
        builder.ToTable("AttendanceCorrections");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.RequestedByName).HasMaxLength(AttendanceCorrection.ActorNameMaxLength).IsRequired();
        builder.Property(c => c.Part).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.CurrentCodes).HasMaxLength(AttendanceConfirmation.CodesMaxLength).IsRequired();
        builder.Property(c => c.RequestedCode).HasMaxLength(AttendanceSymbol.CodeMaxLength).IsRequired();
        builder.Property(c => c.Reason).HasMaxLength(AttendanceCorrection.ReasonMaxLength).IsRequired();
        builder.Property(c => c.DecidedByName).HasMaxLength(AttendanceCorrection.ActorNameMaxLength);
        builder.Property(c => c.DecisionNote).HasMaxLength(AttendanceCorrection.ReasonMaxLength);
        builder.Ignore(c => c.Halves);
        builder.HasIndex(c => new { c.DepartmentId, c.Status });
        builder.HasIndex(c => new { c.UserId, c.Date });
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}
