using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Application.Common;
using Consent.Application.SampleRegistrations;
using Consent.Domain.Identity;
using Consent.Shared;
using FluentValidation;

namespace Consent.Application.Users;

/// <summary>
/// Quản trị tài khoản người dùng: tạo, sửa, ngưng sử dụng / sử dụng lại, mở khóa tạm thời, đặt lại mật khẩu, xóa tài khoản
/// đã ngưng sử dụng (quyết định 51). Tài khoản đã xóa không còn trong danh sách và không thao tác được nữa.
/// </summary>
public sealed class UserAdminService(
    IUserRepository users,
    IRoleRepository roles,
    IDepartmentRepository departments,
    ISampleUnitRepository sampleUnits,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IClock clock,
    ICurrentUser currentUser,
    IValidator<CreateUserRequest> createValidator,
    IValidator<UpdateUserRequest> updateValidator,
    IValidator<ResetPasswordRequest> resetPasswordValidator)
{
    private static readonly Error NotFound = Error.NotFound("users.not_found", "Không tìm thấy người dùng.");

    private static readonly Error LastAdministrator = Error.BusinessRule(
        "users.last_administrator", "Hệ thống phải luôn còn ít nhất một quản trị viên đang hoạt động.");

    public Task<PagedResult<UserListItemDto>> SearchAsync(UserQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        return users.SearchAsync(query with { Page = page, PageSize = pageSize }, clock.UtcNow, cancellationToken);
    }

    public async Task<Result<UserDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        return user is null
            ? Result<UserDetailDto>.Failure(NotFound)
            : await ToDetailAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDetailDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await createValidator.ValidateToErrorAsync(request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return Result<UserDetailDto>.Failure(invalid);
        }

        var userName = User.NormalizeUserName(request.UserName);
        if (await users.GetByUserNameAsync(userName, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            // Tên đăng nhập của tài khoản đã xóa không dùng lại được: nhật ký, phiếu cũ không bị nhầm người (quyết định 51).
            return Result<UserDetailDto>.Failure(Error.Conflict(
                "users.username_exists",
                existing.IsDeleted
                    ? $"Tên đăng nhập \"{userName}\" thuộc một tài khoản đã xóa, không dùng lại được. Chọn tên đăng nhập khác."
                    : $"Tên đăng nhập \"{userName}\" đã tồn tại."));
        }

        if (await ValidateReferencesAsync(request, null, cancellationToken).ConfigureAwait(false) is { } referenceError)
        {
            return Result<UserDetailDto>.Failure(referenceError);
        }

        var user = User.Create(userName, request.FullName, clock.UtcNow);
        user.UpdateProfile(request.FullName, request.Email, request.PhoneNumber, request.Title, request.SmartCaUserId);
        user.SetHisCode(request.HisCode);
        user.SetDepartments(request.DepartmentId, request.AdditionalDepartmentIds ?? []);
        user.SetSampleUnit(request.SampleUnitId);
        user.SetRoles(request.RoleIds);
        user.SetPassword(passwordHasher.Hash(request.Password), mustChangePassword: true);
        users.Add(user);

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDetailDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await updateValidator.ValidateToErrorAsync(request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return Result<UserDetailDto>.Failure(invalid);
        }

        var user = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Result<UserDetailDto>.Failure(NotFound);
        }

        if (await ValidateReferencesAsync(request, user.Id, cancellationToken).ConfigureAwait(false) is { } referenceError)
        {
            return Result<UserDetailDto>.Failure(referenceError);
        }

        var removesAdministrator = await IsAdministratorAsync(user.RoleIds, cancellationToken).ConfigureAwait(false)
            && !await IsAdministratorAsync(request.RoleIds, cancellationToken).ConfigureAwait(false);
        if (removesAdministrator && user.IsActive
            && !await HasOtherActiveAdministratorAsync(user.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result<UserDetailDto>.Failure(LastAdministrator);
        }

        user.UpdateProfile(request.FullName, request.Email, request.PhoneNumber, request.Title, request.SmartCaUserId);
        user.SetHisCode(request.HisCode);
        user.SetDepartments(request.DepartmentId, request.AdditionalDepartmentIds ?? []);
        user.SetSampleUnit(request.SampleUnitId);
        user.SetRoles(request.RoleIds);

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDetailAsync(user, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ngưng sử dụng tài khoản: không đăng nhập được và mọi phiên đang mở bị thu hồi.</summary>
    public async Task<Result> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId == id)
        {
            return Result.Failure(Error.BusinessRule("users.cannot_lock_self", "Bạn không thể tự khóa tài khoản của mình."));
        }

        var user = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Result.Failure(NotFound);
        }

        if (!user.IsActive)
        {
            return Result.Success();
        }

        if (await IsAdministratorAsync(user.RoleIds, cancellationToken).ConfigureAwait(false)
            && !await HasOtherActiveAdministratorAsync(user.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Failure(LastAdministrator);
        }

        user.Deactivate();
        await RevokeSessionsAsync(user.Id, RefreshTokenRevocationReasons.UserDeactivated, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Sử dụng lại tài khoản đã ngưng, hoặc mở khóa tạm thời do đăng nhập sai (hay tra cứu sai trên kiosk).</summary>
    public async Task<Result> UnlockAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Result.Failure(NotFound);
        }

        user.Activate();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Đặt lại mật khẩu; người dùng phải đổi mật khẩu ở lần đăng nhập tiếp theo.</summary>
    public async Task<Result> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await resetPasswordValidator.ValidateToErrorAsync(request, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var user = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Result.Failure(NotFound);
        }

        var policyErrors = PasswordPolicy.Validate(request.NewPassword, user.UserName);
        if (policyErrors.Count > 0)
        {
            return Result.Failure(Error.Validation(
                "validation", "Dữ liệu không hợp lệ.", new Dictionary<string, string[]> { ["newPassword"] = [.. policyErrors] }));
        }

        user.SetPassword(passwordHasher.Hash(request.NewPassword), mustChangePassword: true);
        await RevokeSessionsAsync(user.Id, RefreshTokenRevocationReasons.PasswordReset, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// Xóa tài khoản đã ngưng sử dụng (quyết định 51). Không xóa khỏi CSDL: phiếu, báo cáo, nhật ký vẫn giữ tên người làm;
    /// tài khoản không còn trong danh sách, không đăng nhập, không sử dụng lại được.
    /// </summary>
    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var byUserId = currentUser.UserId ?? throw new InvalidOperationException("Chưa xác định người dùng.");
        if (byUserId == id)
        {
            return Result.Failure(Error.BusinessRule("users.cannot_delete_self", "Bạn không thể tự xóa tài khoản của mình."));
        }

        var user = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Result.Failure(NotFound);
        }

        if (user.IsActive)
        {
            return Result.Failure(Error.BusinessRule(
                "users.delete_active",
                "Chỉ xóa được tài khoản đã ngưng sử dụng. Bấm Ngưng sử dụng trước, rồi xóa ở thẻ Ngưng sử dụng."));
        }

        user.Delete(byUserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Tài khoản còn quản lý được: tài khoản đã xóa coi như không tồn tại (quyết định 51).</summary>
    private async Task<User?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) is { IsDeleted: false } user ? user : null;

    private async Task<Error?> ValidateReferencesAsync(IUserProfileRequest request, Guid? userId, CancellationToken cancellationToken)
    {
        if (User.NormalizeHisCode(request.HisCode) is { } hisCode
            && await users.GetByHisCodeAsync(hisCode, cancellationToken).ConfigureAwait(false) is { } owner && owner.Id != userId)
        {
            return Error.ValidationField("hisCode", $"Mã HIS này đã gán cho tài khoản \"{owner.UserName}\".");
        }

        if (request.DepartmentId is { } departmentId)
        {
            var department = await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
            if (department is null || !department.IsActive)
            {
                return Error.ValidationField("departmentId", "Khoa/phòng không tồn tại hoặc đã ngừng sử dụng.");
            }
        }

        // Quyết định 41: khoa/phòng khác (ngoài khoa chính); khoa trùng khoa chính thì bỏ qua.
        var additional = (request.AdditionalDepartmentIds ?? []).Where(id => id != request.DepartmentId).Distinct().ToArray();
        if (additional.Length > 0)
        {
            if (request.DepartmentId is null)
            {
                return Error.ValidationField(
                    "additionalDepartmentIds", "Chọn khoa/phòng chính trước (khoa mặc định khi lập phiếu, báo cáo) rồi mới thêm khoa khác.");
            }

            var active = (await departments.ListAsync(includeInactive: false, cancellationToken).ConfigureAwait(false))
                .Select(d => d.Id).ToHashSet();
            if (!additional.All(active.Contains))
            {
                return Error.ValidationField("additionalDepartmentIds", "Có khoa/phòng không tồn tại hoặc đã ngừng sử dụng.");
            }
        }

        var requestedRoleIds = request.RoleIds.Distinct().ToArray();
        var found = await roles.GetByIdsAsync(requestedRoleIds, cancellationToken).ConfigureAwait(false);
        if (found.Count != requestedRoleIds.Length)
        {
            return Error.ValidationField("roleIds", "Có vai trò không tồn tại.");
        }

        // Quyết định 24: máy kiosk đặt ở nơi công cộng chỉ được làm đúng việc của kiosk, và phiếu lập trên kiosk thuộc khoa
        // của tài khoản kiosk.
        if (found.Any(r => r.IsKiosk))
        {
            if (found.Count > 1)
            {
                return Error.ValidationField("roleIds", "Tài khoản kiosk chỉ có vai trò Kiosk, không gán thêm vai trò khác.");
            }

            if (request.DepartmentId is null)
            {
                return Error.ValidationField(
                    "departmentId", "Tài khoản kiosk phải thuộc một khoa: phiếu người bệnh làm trên kiosk thuộc khoa này.");
            }

            if (additional.Length > 0)
            {
                return Error.ValidationField(
                    "additionalDepartmentIds", "Tài khoản kiosk chỉ thuộc một khoa: phiếu người bệnh làm trên kiosk thuộc khoa này.");
            }
        }

        return await ValidateSampleUnitAsync(request, found, additional.Length > 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Quyết định 118: tài khoản đơn vị gửi mẫu là người ngoài bệnh viện, chỉ có vai trò Đơn vị gửi mẫu CLS, gắn với một đơn vị đang
    /// dùng, không thuộc khoa/phòng nào (không thấy dữ liệu của khoa); tài khoản khác không gắn với đơn vị gửi mẫu.
    /// </summary>
    private async Task<Error?> ValidateSampleUnitAsync(
        IUserProfileRequest request, IReadOnlyCollection<Role> roles, bool hasAdditionalDepartments, CancellationToken cancellationToken)
    {
        if (!roles.Any(r => r.IsSampleUnit))
        {
            return request.SampleUnitId is null
                ? null
                : Error.ValidationField(
                    "sampleUnitId", "Chỉ tài khoản có vai trò Đơn vị gửi mẫu CLS mới gắn với đơn vị gửi mẫu.");
        }

        if (roles.Count > 1)
        {
            return Error.ValidationField(
                "roleIds", "Tài khoản đơn vị gửi mẫu chỉ có vai trò Đơn vị gửi mẫu CLS, không gán thêm vai trò khác.");
        }

        if (request.DepartmentId is not null || hasAdditionalDepartments)
        {
            return Error.ValidationField(
                "departmentId", "Tài khoản đơn vị gửi mẫu là người ngoài bệnh viện, không thuộc khoa/phòng nào. Bỏ chọn khoa/phòng.");
        }

        if (request.SampleUnitId is not { } unitId)
        {
            return Error.ValidationField("sampleUnitId", "Chọn đơn vị gửi mẫu của tài khoản.");
        }

        var unit = await sampleUnits.GetAsync(unitId, cancellationToken).ConfigureAwait(false);
        return unit is { IsActive: true }
            ? null
            : Error.ValidationField("sampleUnitId", "Đơn vị gửi mẫu không tồn tại hoặc đã ngưng dùng.");
    }

    private async Task<bool> IsAdministratorAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken)
    {
        var assigned = await roles.GetByIdsAsync(roleIds, cancellationToken).ConfigureAwait(false);
        return assigned.Any(r => r.IsAdministrator);
    }

    private async Task<bool> HasOtherActiveAdministratorAsync(Guid userId, CancellationToken cancellationToken)
    {
        var administratorRole = (await roles.ListAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(r => r.IsAdministrator);
        return administratorRole is not null
            && await users.CountActiveUsersInRoleAsync(administratorRole.Id, userId, cancellationToken).ConfigureAwait(false) > 0;
    }

    private async Task RevokeSessionsAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        foreach (var token in await refreshTokens.GetActiveByUserAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            token.Revoke(now, reason);
        }
    }

    private async Task<UserDetailDto> ToDetailAsync(User user, CancellationToken cancellationToken)
    {
        var userRoles = await roles.GetByIdsAsync(user.RoleIds, cancellationToken).ConfigureAwait(false);
        var departmentById = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false))
            .ToDictionary(d => d.Id);
        var departmentName = user.DepartmentId is { } departmentId && departmentById.TryGetValue(departmentId, out var primary)
            ? primary.Name
            : null;

        var sampleUnit = user.SampleUnitId is { } sampleUnitId
            ? await sampleUnits.GetAsync(sampleUnitId, cancellationToken).ConfigureAwait(false)
            : null;
        var now = clock.UtcNow;
        return new UserDetailDto(
            user.Id,
            user.UserName,
            user.FullName,
            user.Email,
            user.PhoneNumber,
            user.Title,
            user.DepartmentId,
            departmentName,
            user.SmartCaUserId,
            [.. userRoles.OrderBy(r => r.Name, VietnameseComparer.Instance).Select(r => new RoleRefDto(r.Id, r.Code, r.Name))],
            user.IsActive,
            user.IsLockedOut(now),
            user.LockoutEndUtc,
            user.MustChangePassword,
            user.LastLoginAtUtc,
            user.CreatedAtUtc,
            [.. user.AdditionalDepartmentIds
                .Where(departmentById.ContainsKey)
                .Select(id => new DepartmentRefDto(id, departmentById[id].Name))
                .OrderBy(d => d.Name, VietnameseComparer.Instance)],
            user.SampleUnitId,
            sampleUnit?.Name,
            user.HisCode);
    }
}
