using Consent.Application.Abstractions;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Users;

/// <param name="Avatar">Mã hình vẽ sẵn, ví dụ <c>nam-01</c>; bỏ trống thì trở về chữ viết tắt của tên.</param>
public sealed record SaveAvatarRequest(string? Avatar);

/// <summary>
/// Hình đại diện (quyết định 157): nhân viên chọn một hình vẽ sẵn trong phần mềm. Không nhận, không lưu ảnh nào nên không có ảnh người thật.
/// </summary>
public sealed class AvatarService(IUserRepository users, ICurrentUser currentUser, IUnitOfWork unitOfWork)
{
    private static readonly Error Forbidden = Error.Forbidden("avatars.forbidden", "Chỉ nhân viên dùng được hình đại diện.");

    /// <summary>Mã tài khoản → mã hình; người chưa chọn thì không có trong danh sách.</summary>
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> ListAsync(CancellationToken cancellationToken) =>
        currentUser.IsStaff
            ? Result<IReadOnlyDictionary<Guid, string>>.Success(await users.ListAvatarsAsync(cancellationToken).ConfigureAwait(false))
            : Forbidden;

    public async Task<Result> SaveMineAsync(SaveAvatarRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.IsStaff || currentUser.UserId is not { } me
            || await users.GetByIdAsync(me, cancellationToken).ConfigureAwait(false) is not { } user)
        {
            return Result.Failure(Forbidden);
        }

        if (request.Avatar is not null && !User.IsAvatarCode(request.Avatar))
        {
            return Result.Failure(Error.ValidationField("avatar", "Hình đại diện không có trong danh sách."));
        }

        user.SetAvatar(request.Avatar);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
