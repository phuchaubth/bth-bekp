using Consent.Domain.Identity;
using Consent.Domain.Meetings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Consent.Persistence.Configurations;

/// <summary>Phòng họp (quyết định 85): tên không trùng; một tài khoản màn hình chỉ gán cho một phòng (quyết định 85b).</summary>
internal sealed class MeetingRoomConfiguration : IEntityTypeConfiguration<MeetingRoom>
{
    public void Configure(EntityTypeBuilder<MeetingRoom> builder)
    {
        builder.ToTable("MeetingRooms");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(MeetingRoom.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.HasIndex(r => r.Name).IsUnique();
        builder.Property(r => r.Location).HasMaxLength(MeetingRoom.LocationMaxLength);
        builder.Property(r => r.Equipment).HasMaxLength(MeetingRoom.EquipmentMaxLength);
        builder.Property(r => r.Note).HasMaxLength(MeetingRoom.NoteMaxLength);
        builder.HasIndex(r => r.ScreenUserId).IsUnique().HasFilter("[ScreenUserId] IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ScreenUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasRowVersion();
    }
}

/// <summary>Nhóm mời dự họp đặt sẵn: tên không trùng; thành viên xóa theo nhóm.</summary>
internal sealed class MeetingGroupConfiguration : IEntityTypeConfiguration<MeetingGroup>
{
    public void Configure(EntityTypeBuilder<MeetingGroup> builder)
    {
        builder.ToTable("MeetingGroups");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Name).HasMaxLength(MeetingGroup.NameMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.HasIndex(g => g.Name).IsUnique();
        builder.Property(g => g.Note).HasMaxLength(MeetingGroup.NoteMaxLength);
        builder.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(g => g.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

internal sealed class MeetingGroupMemberConfiguration : IEntityTypeConfiguration<MeetingGroupMember>
{
    public void Configure(EntityTypeBuilder<MeetingGroupMember> builder)
    {
        builder.ToTable("MeetingGroupMembers");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => new { m.GroupId, m.UserId }).IsUnique();
        builder.HasIndex(m => m.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// Cuộc họp: khoa/phòng tổ chức lưu theo lúc tạo (không khóa ngoại tới danh mục khoa); rowversion để hai người sửa cùng lúc, hai người đăng
/// ký chỗ cuối của họp mở cùng lúc không ghi đè nhau. Danh sách người xóa theo cuộc họp (cuộc họp không bị xóa, chỉ hủy).
/// </summary>
internal sealed class MeetingConfiguration : IEntityTypeConfiguration<Meeting>
{
    public void Configure(EntityTypeBuilder<Meeting> builder)
    {
        builder.ToTable("Meetings");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Title).HasMaxLength(Meeting.TitleMaxLength).IsRequired().UseCollation(Collations.AccentInsensitive);
        builder.Property(m => m.Content).HasMaxLength(Meeting.ContentMaxLength);
        builder.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Location).HasMaxLength(Meeting.LocationMaxLength);
        builder.Property(m => m.RoomStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.RoomDecidedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.RoomDecisionNote).HasMaxLength(Meeting.NoteMaxLength);
        builder.Property(m => m.OrganizerName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(m => m.ChairName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(m => m.SecretaryName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.CancelReason).HasMaxLength(Meeting.NoteMaxLength);
        builder.Property(m => m.CancelledByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.SeriesRule).HasMaxLength(Meeting.SeriesRuleMaxLength);
        builder.Property(m => m.LateAfterMinutes).HasDefaultValue(Meeting.DefaultLateAfterMinutes);
        builder.Ignore(m => m.IsCancelled);
        builder.Ignore(m => m.AttendingCount);
        builder.Ignore(m => m.HoldsRoom);

        // Phòng trống, lịch phòng; cuộc họp của một người; đặt phòng chờ duyệt; các buổi của cuộc họp định kỳ; họp mở sắp tới.
        builder.HasIndex(m => new { m.RoomId, m.StartsAtUtc });
        builder.HasIndex(m => new { m.OrganizerUserId, m.StartsAtUtc });
        builder.HasIndex(m => new { m.ChairUserId, m.StartsAtUtc });
        builder.HasIndex(m => new { m.SecretaryUserId, m.StartsAtUtc });
        builder.HasIndex(m => new { m.RoomStatus, m.StartsAtUtc });
        builder.HasIndex(m => m.SeriesId);
        builder.HasIndex(m => new { m.Kind, m.StartsAtUtc });
        builder.HasOne<MeetingRoom>().WithMany().HasForeignKey(m => m.RoomId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.OrganizerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.ChairUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.SecretaryUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(m => m.Invitees).WithOne().HasForeignKey(i => i.MeetingId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(m => m.Invitees).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

/// <summary>Người có tên trong cuộc họp: mỗi người một dòng mỗi cuộc họp.</summary>
internal sealed class MeetingInviteeConfiguration : IEntityTypeConfiguration<MeetingInvitee>
{
    public void Configure(EntityTypeBuilder<MeetingInvitee> builder)
    {
        builder.ToTable("MeetingInvitees");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.FullName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(i => i.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.SourceName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(i => i.Response).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.ResponseNote).HasMaxLength(Meeting.NoteMaxLength);
        builder.Property(i => i.SubstituteStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.SubstituteName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(i => i.SubstituteDecidedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(i => i.SubstituteDecisionNote).HasMaxLength(Meeting.NoteMaxLength);
        builder.Property(i => i.Attendance).HasConversion<string>().HasMaxLength(20).HasDefaultValue(MeetingAttendance.NotChecked);
        builder.Property(i => i.CheckInMethod).HasConversion<string>().HasMaxLength(20).HasDefaultValue(MeetingCheckInMethod.None);
        builder.Property(i => i.AttendanceByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(i => i.AttendanceNote).HasMaxLength(Meeting.NoteMaxLength);
        builder.HasIndex(i => new { i.MeetingId, i.UserId }).IsUnique();
        builder.HasIndex(i => i.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
