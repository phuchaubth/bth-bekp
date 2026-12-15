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
        builder.Property(m => m.AttendanceLockedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.AttendanceReopenNote).HasMaxLength(Meeting.NoteMaxLength);
        builder.Property(m => m.AttendanceReopenedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.StartedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.EndedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.RescheduleNote).HasMaxLength(Meeting.NoteMaxLength);
        builder.Property(m => m.RescheduledByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Ignore(m => m.IsAttendanceLocked);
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

/// <summary>Biên bản cuộc họp (quyết định 85c): mỗi cuộc họp một biên bản; rowversion để thư ký sửa và chủ trì duyệt cùng lúc không ghi đè nhau.</summary>
internal sealed class MeetingMinutesConfiguration : IEntityTypeConfiguration<MeetingMinutes>
{
    public void Configure(EntityTypeBuilder<MeetingMinutes> builder)
    {
        builder.ToTable("MeetingMinutes");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => m.MeetingId).IsUnique();
        builder.Property(m => m.Body).HasMaxLength(MeetingMinutes.BodyMaxLength);
        builder.Property(m => m.Conclusion).HasMaxLength(MeetingMinutes.ConclusionMaxLength);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.WrittenByName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(m => m.SubmittedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.ReturnNote).HasMaxLength(MeetingMinutes.NoteMaxLength);
        builder.Property(m => m.ReturnedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.ApprovedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.SecretarySignedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Property(m => m.ChairSignedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Ignore(m => m.IsApproved);
        builder.Ignore(m => m.IsDigitallySigned);
        builder.HasOne<Meeting>().WithMany().HasForeignKey(m => m.MeetingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasRowVersion();
    }
}

/// <summary>Bản PDF biên bản đã ký số (quyết định 96): một bản mỗi biên bản, xóa theo biên bản.</summary>
internal sealed class MeetingMinutesSignedFileConfiguration : IEntityTypeConfiguration<MeetingMinutesSignedFile>
{
    public void Configure(EntityTypeBuilder<MeetingMinutesSignedFile> builder)
    {
        builder.ToTable("MeetingMinutesSignedFiles");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Content).IsRequired();
        builder.Ignore(f => f.ChairBox);
        builder.HasIndex(f => f.MinutesId).IsUnique();
        builder.HasOne<MeetingMinutes>().WithMany().HasForeignKey(f => f.MinutesId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>File đính kèm: theo cuộc họp, theo việc; nội dung ở kho tài liệu (khóa lưu trữ).</summary>
internal sealed class MeetingFileConfiguration : IEntityTypeConfiguration<MeetingFile>
{
    public void Configure(EntityTypeBuilder<MeetingFile> builder)
    {
        builder.ToTable("MeetingFiles");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.FileName).HasMaxLength(MeetingFileTypes.NameMaxLength).IsRequired();
        builder.Property(f => f.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(f => f.StorageKey).HasMaxLength(MeetingFile.StorageKeyMaxLength).IsRequired();
        builder.Property(f => f.UploadedByName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.HasIndex(f => new { f.MeetingId, f.TaskId });
        builder.HasIndex(f => f.TaskId);
        builder.HasOne<Meeting>().WithMany().HasForeignKey(f => f.MeetingId).OnDelete(DeleteBehavior.Cascade);

        // Việc và file cùng xóa theo cuộc họp: khóa ngoại tới việc không xóa dây chuyền (SQL Server không cho hai đường xóa dây chuyền).
        builder.HasOne<MeetingTask>().WithMany().HasForeignKey(f => f.TaskId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(f => f.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Việc giao sau họp: tìm theo người nhận, theo cuộc họp; lịch sử xóa theo việc; rowversion để người nhận và người giao không ghi đè nhau.</summary>
internal sealed class MeetingTaskConfiguration : IEntityTypeConfiguration<MeetingTask>
{
    public void Configure(EntityTypeBuilder<MeetingTask> builder)
    {
        builder.ToTable("MeetingTasks");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Title).HasMaxLength(MeetingTask.TitleMaxLength).IsRequired();
        builder.Property(t => t.Detail).HasMaxLength(MeetingTask.DetailMaxLength);
        builder.Property(t => t.AssigneeName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.AssignedByName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.Property(t => t.LastNote).HasMaxLength(MeetingTask.NoteMaxLength);
        builder.Property(t => t.ConfirmedByName).HasMaxLength(Meeting.NameMaxLength);
        builder.Ignore(t => t.IsOpen);
        builder.Ignore(t => t.IsClosed);
        builder.Ignore(t => t.IsUnseen);
        builder.HasIndex(t => new { t.AssigneeUserId, t.Status });
        builder.HasIndex(t => new { t.MeetingId, t.DueDate });
        builder.HasOne<Meeting>().WithMany().HasForeignKey(t => t.MeetingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.AssignedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Events).WithOne().HasForeignKey(e => e.TaskId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Events).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasRowVersion();
    }
}

internal sealed class MeetingTaskEventConfiguration : IEntityTypeConfiguration<MeetingTaskEvent>
{
    public void Configure(EntityTypeBuilder<MeetingTaskEvent> builder)
    {
        builder.ToTable("MeetingTaskEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Note).HasMaxLength(MeetingTask.NoteMaxLength);
        builder.Property(e => e.ByName).HasMaxLength(Meeting.NameMaxLength).IsRequired();
        builder.HasIndex(e => new { e.TaskId, e.AtUtc });
    }
}

/// <summary>Lượt tải file theo từng phần (tạm thời): các phần xóa theo lượt tải.</summary>
internal sealed class MeetingUploadConfiguration : IEntityTypeConfiguration<MeetingUpload>
{
    public void Configure(EntityTypeBuilder<MeetingUpload> builder)
    {
        builder.ToTable("MeetingUploads");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.FileName).HasMaxLength(MeetingFileTypes.NameMaxLength).IsRequired();
        builder.HasIndex(u => u.CreatedAtUtc);
        builder.HasOne<Meeting>().WithMany().HasForeignKey(u => u.MeetingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(u => u.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeetingUploadChunkConfiguration : IEntityTypeConfiguration<MeetingUploadChunk>
{
    public void Configure(EntityTypeBuilder<MeetingUploadChunk> builder)
    {
        builder.ToTable("MeetingUploadChunks");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Content).IsRequired();
        builder.HasIndex(c => new { c.UploadId, c.Index }).IsUnique();
        builder.HasOne<MeetingUpload>().WithMany().HasForeignKey(c => c.UploadId).OnDelete(DeleteBehavior.Cascade);
    }
}
