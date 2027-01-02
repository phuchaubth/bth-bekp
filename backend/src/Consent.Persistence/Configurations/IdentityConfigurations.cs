using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.SampleRegistrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Consent.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.UserName).HasMaxLength(User.UserNameMaxLength).IsRequired();
        builder.HasIndex(u => u.UserName).IsUnique();
        builder.Property(u => u.FullName).HasMaxLength(User.FullNameMaxLength).IsRequired()
            .UseCollation(Collations.AccentInsensitive);
        builder.Property(u => u.Email).HasMaxLength(User.EmailMaxLength);
        builder.Property(u => u.PhoneNumber).HasMaxLength(User.PhoneNumberMaxLength);
        builder.Property(u => u.Title).HasMaxLength(User.TitleMaxLength);
        builder.Property(u => u.SmartCaUserId).HasMaxLength(User.SmartCaUserIdMaxLength);
        builder.Property(u => u.HisCode).HasMaxLength(User.HisCodeMaxLength);
        builder.HasIndex(u => u.HisCode).IsUnique().HasFilter("[HisCode] IS NOT NULL AND [DeletedAtUtc] IS NULL");
        builder.Property(u => u.PasswordHash).HasMaxLength(User.PasswordHashMaxLength).IsRequired();
        builder.Property(u => u.AvatarCode).HasMaxLength(User.AvatarCodeMaxLength).IsUnicode(false);
        builder.Ignore(u => u.IsDeleted);

        builder.HasOne<Department>().WithMany().HasForeignKey(u => u.DepartmentId).OnDelete(DeleteBehavior.Restrict);

        // Quyết định 118: tài khoản đơn vị gửi mẫu gắn với một đơn vị (đơn vị không xóa, chỉ ngưng dùng).
        builder.HasOne<SampleUnit>().WithMany().HasForeignKey(u => u.SampleUnitId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(u => u.Roles).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.Roles).HasField("_roles").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(u => u.RoleIds);

        builder.HasMany(u => u.AdditionalDepartments).WithOne().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.AdditionalDepartments).HasField("_additionalDepartments").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(u => u.AdditionalDepartmentIds);
        builder.Ignore(u => u.DepartmentIds);

        builder.HasRowVersion();
    }

    /// <summary>Ảnh chữ ký mẫu là dữ liệu cá nhân: lưu dạng bản mã (AES-256-GCM).</summary>
    public static void ConfigureEncryption(ModelBuilder modelBuilder, EncryptedBytesConverter encrypted) =>
        modelBuilder.Entity<User>().Property(u => u.SignatureSpecimenPng).HasColumnName("SignatureSpecimenEncrypted").IsUnicode(false)
            .HasConversion((ValueConverter)encrypted)
            .Metadata.SetValueComparer(new ValueComparer<byte[]?>(
                (a, b) => (a == null && b == null) || (a != null && b != null && a.SequenceEqual(b)),
                v => v == null ? 0 : v.Length,
                v => v));
}

/// <summary>Khoa/phòng khác của người dùng (quyết định 41). Khoa đang gán cho người dùng thì không xóa được (chỉ ngừng sử dụng).</summary>
internal sealed class UserDepartmentConfiguration : IEntityTypeConfiguration<UserDepartment>
{
    public void Configure(EntityTypeBuilder<UserDepartment> builder)
    {
        builder.ToTable("UserDepartments");
        builder.HasKey(d => new { d.UserId, d.DepartmentId });
        builder.HasOne<Department>().WithMany().HasForeignKey(d => d.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles");
        builder.HasKey(r => new { r.UserId, r.RoleId });
        builder.HasOne<Role>().WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Code).HasMaxLength(Role.CodeMaxLength).IsRequired();
        builder.HasIndex(r => r.Code).IsUnique();
        builder.Property(r => r.Name).HasMaxLength(Role.NameMaxLength).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(Role.DescriptionMaxLength);

        builder.HasMany(r => r.Permissions).WithOne().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Permissions).HasField("_permissions").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(r => r.PermissionCodes);
        builder.Ignore(r => r.IsAdministrator);

        builder.HasRowVersion();
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions");
        builder.HasKey(p => new { p.RoleId, p.PermissionCode });
        builder.Property(p => p.PermissionCode).HasMaxLength(RolePermission.CodeMaxLength).IsUnicode(false);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.TokenHash).HasMaxLength(RefreshToken.TokenHashLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.FamilyId);
        builder.HasIndex(t => t.UserId);
        builder.Property(t => t.RevokedReason).HasMaxLength(RefreshToken.ReasonMaxLength);
        builder.Property(t => t.CreatedByIp).HasMaxLength(RefreshToken.IpMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(t => t.IsRevoked);
        builder.Ignore(t => t.WasRotated);
    }
}
