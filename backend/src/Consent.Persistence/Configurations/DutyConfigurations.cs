using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>
/// Lịch trực tháng (quyết định 81c): mỗi khoa mỗi tháng một lịch, mỗi tên lịch toàn viện mỗi tháng một lịch (khóa không trùng theo
/// tháng). Khoa/phòng lưu theo mã (không khóa ngoại tới danh mục khoa, như bảng chấm công); rowversion để người lập lịch và Phòng KHTH
/// thao tác cùng lúc không ghi đè nhau.
/// </summary>
internal sealed class DutyRosterConfiguration : IEntityTypeConfiguration<DutyRoster>
{
    public void Configure(EntityTypeBuilder<DutyRoster> builder)
    {
        builder.ToTable("DutyRosters");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Title).HasMaxLength(DutyRoster.TitleMaxLength);
        // Không phân biệt hoa thường (tên lịch toàn viện "Trực lãnh đạo" và "trực lãnh đạo" là một), phân biệt dấu.
        builder.Property(r => r.ScopeKey).HasMaxLength(DutyRoster.ScopeKeyMaxLength).IsRequired()
            .UseCollation(Collations.CaseInsensitiveAccentSensitive);
        builder.Property(r => r.SubmittedByName).HasMaxLength(DutyRoster.ActorNameMaxLength);
        builder.Property(r => r.ApprovedByName).HasMaxLength(DutyRoster.ActorNameMaxLength);
        builder.Property(r => r.ReturnedByName).HasMaxLength(DutyRoster.ActorNameMaxLength);
        builder.Property(r => r.ReturnReason).HasMaxLength(DutyRoster.ReasonMaxLength);
        builder.Ignore(r => r.IsEditable);
        builder.Ignore(r => r.MemberIds);
        builder.HasIndex(r => new { r.ScopeKey, r.Year, r.Month }).IsUnique();
        builder.HasIndex(r => new { r.Year, r.Month, r.Status });
        builder.HasMany(r => r.Members).WithOne().HasForeignKey(m => m.RosterId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(r => r.Entries).WithOne().HasForeignKey(e => e.RosterId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Dòng người trên lịch trực.</summary>
internal sealed class DutyRosterMemberConfiguration : IEntityTypeConfiguration<DutyRosterMember>
{
    public void Configure(EntityTypeBuilder<DutyRosterMember> builder)
    {
        builder.ToTable("DutyRosterMembers");
        builder.HasKey(m => new { m.RosterId, m.UserId });
        builder.HasIndex(m => m.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Ô của lịch trực: mỗi người, mỗi ngày một dòng trong một lịch; tìm theo người và ngày để điền bảng chấm công.</summary>
internal sealed class DutyRosterEntryConfiguration : IEntityTypeConfiguration<DutyRosterEntry>
{
    public void Configure(EntityTypeBuilder<DutyRosterEntry> builder)
    {
        builder.ToTable("DutyRosterEntries");
        builder.HasKey(e => new { e.RosterId, e.UserId, e.Date });
        builder.Property(e => e.Code).HasMaxLength(AttendanceSymbol.CodeMaxLength).IsRequired()
            .UseCollation(Collations.CaseInsensitiveAccentSensitive);
        builder.HasIndex(e => new { e.UserId, e.Date });
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Đề nghị đổi trực: tìm theo lịch, theo người đề nghị, người được đề nghị và trạng thái.</summary>
internal sealed class DutySwapRequestConfiguration : IEntityTypeConfiguration<DutySwapRequest>
{
    public void Configure(EntityTypeBuilder<DutySwapRequest> builder)
    {
        builder.ToTable("DutySwapRequests");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.RequesterName).HasMaxLength(DutySwapRequest.ActorNameMaxLength).IsRequired();
        builder.Property(s => s.CounterpartName).HasMaxLength(DutySwapRequest.ActorNameMaxLength).IsRequired();
        builder.Property(s => s.Reason).HasMaxLength(DutySwapRequest.ReasonMaxLength).IsRequired();
        builder.Property(s => s.AnswerNote).HasMaxLength(DutySwapRequest.NoteMaxLength);
        builder.Property(s => s.DecidedByName).HasMaxLength(DutySwapRequest.ActorNameMaxLength);
        builder.Property(s => s.DecisionNote).HasMaxLength(DutySwapRequest.NoteMaxLength);
        builder.Ignore(s => s.IsPending);
        builder.Ignore(s => s.Dates);
        builder.HasIndex(s => new { s.RosterId, s.Status });
        builder.HasIndex(s => new { s.RequesterUserId, s.Status });
        builder.HasIndex(s => new { s.CounterpartUserId, s.Status });
        builder.HasIndex(s => new { s.Status, s.CreatedAtUtc });
        builder.HasOne<DutyRoster>().WithMany().HasForeignKey(s => s.RosterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.RequesterUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.CounterpartUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(s => s.Items).WithOne().HasForeignKey(i => i.SwapId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Một ngày của đề nghị đổi trực, kèm ô của hai người lúc đề nghị.</summary>
internal sealed class DutySwapItemConfiguration : IEntityTypeConfiguration<DutySwapItem>
{
    public void Configure(EntityTypeBuilder<DutySwapItem> builder)
    {
        builder.ToTable("DutySwapItems");
        builder.HasKey(i => new { i.SwapId, i.Date });
        builder.Property(i => i.RequesterCode).HasMaxLength(AttendanceSymbol.CodeMaxLength).UseCollation(Collations.CaseInsensitiveAccentSensitive);
        builder.Property(i => i.CounterpartCode).HasMaxLength(AttendanceSymbol.CodeMaxLength).UseCollation(Collations.CaseInsensitiveAccentSensitive);
    }
}
