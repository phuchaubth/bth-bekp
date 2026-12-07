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
        builder.Property(s => s.FullPeriodBonusRate).HasPrecision(3, 2);
        builder.Ignore(s => s.NotCountedForBonus);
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

/// <summary>Cơ sở của bệnh viện và giờ làm việc (quyết định 81b): tên không trùng.</summary>
internal sealed class AttendanceCampusConfiguration : IEntityTypeConfiguration<AttendanceCampus>
{
    public void Configure(EntityTypeBuilder<AttendanceCampus> builder)
    {
        builder.ToTable("AttendanceCampuses");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(AttendanceCampus.NameMaxLength).IsRequired();
        builder.HasIndex(c => c.Name).IsUnique();
        builder.Ignore(c => c.Hours);
        builder.HasRowVersion();
    }
}

/// <summary>Cài đặt chấm công của khoa/phòng: mỗi khoa/phòng một dòng (khoa/phòng lưu theo mã, như bảng chấm công).</summary>
internal sealed class AttendanceDepartmentRuleConfiguration : IEntityTypeConfiguration<AttendanceDepartmentRule>
{
    public void Configure(EntityTypeBuilder<AttendanceDepartmentRule> builder)
    {
        builder.ToTable("AttendanceDepartmentRules");
        builder.HasKey(r => r.DepartmentId);
        builder.Property(r => r.DepartmentId).ValueGeneratedNever();
        builder.Property(r => r.Saturday).HasConversion<string>().HasMaxLength(10);
        builder.HasOne<AttendanceCampus>().WithMany().HasForeignKey(r => r.CampusId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Người được miễn điểm danh: mỗi người một dòng.</summary>
internal sealed class AttendanceExemptionConfiguration : IEntityTypeConfiguration<AttendanceExemption>
{
    public void Configure(EntityTypeBuilder<AttendanceExemption> builder)
    {
        builder.ToTable("AttendanceExemptions");
        builder.HasKey(e => e.UserId);
        builder.Property(e => e.UserId).ValueGeneratedNever();
        builder.Property(e => e.Note).HasMaxLength(AttendanceExemption.NoteMaxLength);
        builder.Property(e => e.CreatedByName).HasMaxLength(AttendanceDevice.ActorNameMaxLength).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Điện thoại đăng ký điểm danh: tìm theo mã băm khóa (không trùng), theo người và trạng thái.</summary>
internal sealed class AttendanceDeviceConfiguration : IEntityTypeConfiguration<AttendanceDevice>
{
    public void Configure(EntityTypeBuilder<AttendanceDevice> builder)
    {
        builder.ToTable("AttendanceDevices");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Name).HasMaxLength(AttendanceDevice.NameMaxLength).IsRequired();
        builder.Property(d => d.TokenHash).HasMaxLength(AttendanceDevice.HashLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.HasIndex(d => d.TokenHash).IsUnique();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.RegisteredFromAddress).HasMaxLength(AttendanceDevice.AddressMaxLength);
        builder.Property(d => d.DecidedByName).HasMaxLength(AttendanceDevice.ActorNameMaxLength);
        builder.Property(d => d.DecisionNote).HasMaxLength(AttendanceDevice.NoteMaxLength);
        builder.Ignore(d => d.IsApproved);
        builder.Ignore(d => d.IsOpen);
        builder.HasIndex(d => new { d.UserId, d.Status });
        builder.HasIndex(d => new { d.Status, d.RegisteredAtUtc });
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Lượt điểm danh: tìm theo người và ngày (giờ bệnh viện). Khoa đặt màn hình mã QR lưu theo mã.</summary>
internal sealed class AttendancePunchConfiguration : IEntityTypeConfiguration<AttendancePunch>
{
    public void Configure(EntityTypeBuilder<AttendancePunch> builder)
    {
        builder.ToTable("AttendancePunches");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(10);
        builder.Property(p => p.ClientAddress).HasMaxLength(AttendancePunch.AddressMaxLength);
        builder.HasIndex(p => new { p.UserId, p.Date });
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AttendanceDevice>().WithMany().HasForeignKey(p => p.DeviceId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// Mã QR điểm danh đã dùng (quyết định 94): khóa duy nhất (loại, đối tượng, bước, số thứ tự) bảo đảm mỗi mã chỉ ghi nhận một lần điểm
/// danh, kể cả khi hai người quét cùng lúc. Không khóa ngoại tới đối tượng (khoa, cuộc họp, người dự tùy loại mã).
/// </summary>
internal sealed class AttendanceQrUseConfiguration : IEntityTypeConfiguration<AttendanceQrUse>
{
    public void Configure(EntityTypeBuilder<AttendanceQrUse> builder)
    {
        builder.ToTable("AttendanceQrUses");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Kind).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(u => new { u.Kind, u.ScopeId, u.Step, u.Seq }).IsUnique();
    }
}

/// <summary>Giải trình đi trễ, về sớm: mỗi người mỗi ngày mỗi loại một lần; khoa xem giải trình chờ duyệt.</summary>
internal sealed class AttendanceExplanationConfiguration : IEntityTypeConfiguration<AttendanceExplanation>
{
    public void Configure(EntityTypeBuilder<AttendanceExplanation> builder)
    {
        builder.ToTable("AttendanceExplanations");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.RequestedByName).HasMaxLength(AttendanceExplanation.ActorNameMaxLength).IsRequired();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(10);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Reason).HasMaxLength(AttendanceExplanation.ReasonMaxLength).IsRequired();
        builder.Property(e => e.DecidedByName).HasMaxLength(AttendanceExplanation.ActorNameMaxLength);
        builder.Property(e => e.DecisionNote).HasMaxLength(AttendanceExplanation.ReasonMaxLength);
        builder.HasIndex(e => new { e.UserId, e.Date, e.Kind }).IsUnique();
        builder.HasIndex(e => new { e.DepartmentId, e.Status });
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>
/// Đề nghị làm thêm giờ (quyết định 81d): mỗi người một dòng, các người lập cùng lần chung mã đợt; khoa/phòng lưu theo mã (như bảng chấm
/// công). Tìm theo khoa/phòng và ngày, theo người và ngày, theo trạng thái (đề nghị chờ duyệt).
/// </summary>
internal sealed class OvertimeRequestConfiguration : IEntityTypeConfiguration<OvertimeRequest>
{
    public void Configure(EntityTypeBuilder<OvertimeRequest> builder)
    {
        builder.ToTable("OvertimeRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Content).HasMaxLength(OvertimeRequest.ContentMaxLength).IsRequired();
        builder.Property(r => r.Compensation).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.CreatedByName).HasMaxLength(OvertimeRequest.ActorNameMaxLength).IsRequired();
        builder.Property(r => r.DecidedByName).HasMaxLength(OvertimeRequest.ActorNameMaxLength);
        builder.Property(r => r.DecisionNote).HasMaxLength(OvertimeRequest.NoteMaxLength);
        builder.Property(r => r.CancelledByName).HasMaxLength(OvertimeRequest.ActorNameMaxLength);
        builder.Ignore(r => r.IsActive);
        builder.Ignore(r => r.PlannedMinutes);
        builder.HasIndex(r => new { r.DepartmentId, r.Date });
        builder.HasIndex(r => new { r.UserId, r.Date });
        builder.HasIndex(r => new { r.Status, r.Date });
        builder.HasIndex(r => r.BatchId);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}
