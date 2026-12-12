using Consent.Application.Common;
using Consent.Domain.Attendance;
using Consent.Domain.Common;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>Nhóm của bảng thu nhập tăng thêm: tên (dòng tiêu đề nhóm), trang TH1/TH2, thứ tự, khoa/phòng mặc định.</summary>
public sealed partial class BonusService
{
    /// <summary>Các nhóm theo trang, thứ tự, tên; kèm khoa/phòng mặc định và số người chọn nhóm làm nhóm riêng.</summary>
    public async Task<Result<IReadOnlyList<BonusGroupDto>>> ListGroupsAsync(CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return Forbidden();
        }

        var groups = await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var counts = await bonus.CountProfilesByGroupAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<BonusGroupDto>>([.. groups
            .OrderBy(g => g.Page)
            .ThenBy(g => g.SortOrder)
            .ThenBy(g => g.Name, VietnameseComparer.Instance)
            .Select(g => GroupDto(g, names, counts))]);
    }

    public async Task<Result<BonusGroupDto>> CreateGroupAsync(BonusGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var groups = await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        if (GroupRequestError(request, null, groups, names) is { } error)
        {
            return error;
        }

        BonusGroup group;
        try
        {
            group = BonusGroup.Create(request.Name, request.Page, request.SortOrder, request.DepartmentIds, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return GroupError(exception.Message);
        }

        bonus.AddGroup(group);
        return await SaveGroupAsync(group, names, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sửa nhóm. Bảng đã lập giữ tên, trang, thứ tự nhóm lúc lập; lập lại thì theo nhóm mới.</summary>
    public async Task<Result<BonusGroupDto>> UpdateGroupAsync(Guid id, BonusGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var groups = await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false);
        if (groups.FirstOrDefault(g => g.Id == id) is not { } group)
        {
            return NotFoundGroup();
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        if (GroupRequestError(request, id, groups, names) is { } error)
        {
            return error;
        }

        try
        {
            group.Update(request.Name, request.Page, request.SortOrder, request.IsActive, request.DepartmentIds, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return GroupError(exception.Message);
        }

        return await SaveGroupAsync(group, names, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa nhóm không còn ai chọn làm nhóm riêng (bảng đã lập giữ tên nhóm lúc lập).</summary>
    public async Task<Result> DeleteGroupAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Result.Failure(ManageOnly());
        }

        var group = (await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(g => g.Id == id);
        if (group is null)
        {
            return Result.Failure(NotFoundGroup());
        }

        var counts = await bonus.CountProfilesByGroupAsync(cancellationToken).ConfigureAwait(false);
        if (counts.TryGetValue(id, out var people) && people > 0)
        {
            return Result.Failure(Error.BusinessRule(
                "bonus.group.in_use",
                $"{people} người đang có nhóm riêng là nhóm này: đổi nhóm của họ ở thẻ Nhân viên trước khi xóa, hoặc bỏ chọn Đang dùng."));
        }

        bonus.RemoveGroup(group);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Result.Failure(GroupConflict());
        }

        return Result.Success();
    }

    /// <summary>Tên nhóm không trùng; khoa/phòng phải có trong danh mục và chưa thuộc nhóm khác.</summary>
    private static Error? GroupRequestError(
        BonusGroupRequest request, Guid? selfId, IReadOnlyList<BonusGroup> groups, Dictionary<Guid, string> names)
    {
        var name = request.Name?.Trim();
        if (!string.IsNullOrEmpty(name) && groups.Any(g => g.Id != selfId && VietnameseComparer.Instance.Equals(g.Name, name)))
        {
            return Error.ValidationField("name", "Đã có nhóm tên này.");
        }

        foreach (var departmentId in (request.DepartmentIds ?? []).Distinct())
        {
            if (!names.TryGetValue(departmentId, out var departmentName))
            {
                return Error.ValidationField("departmentIds", "Không tìm thấy khoa/phòng đã chọn.");
            }

            if (groups.FirstOrDefault(g => g.Id != selfId && g.DepartmentIds.Contains(departmentId)) is { } other)
            {
                return Error.ValidationField("departmentIds", $"{departmentName} đã thuộc nhóm {other.Name}: bỏ khỏi nhóm đó trước.");
            }
        }

        return null;
    }

    private async Task<Result<BonusGroupDto>> SaveGroupAsync(BonusGroup group, Dictionary<Guid, string> names, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return GroupConflict();
        }

        var counts = await bonus.CountProfilesByGroupAsync(cancellationToken).ConfigureAwait(false);
        return GroupDto(group, names, counts);
    }

    private static BonusGroupDto GroupDto(BonusGroup group, Dictionary<Guid, string> names, IReadOnlyDictionary<Guid, int> counts) => new(
        group.Id,
        group.Name,
        group.Page,
        group.SortOrder,
        group.IsActive,
        [.. group.DepartmentIds
            .Select(id => new BonusGroupDepartmentDto(id, NameOf(names, id)))
            .OrderBy(d => d.DepartmentName, VietnameseComparer.Instance)],
        counts.GetValueOrDefault(group.Id));

    /// <summary>Lỗi kiểm tra của nhóm gắn vào ô tương ứng trên hộp thêm, sửa nhóm.</summary>
    private static Error GroupError(string message) => message switch
    {
        _ when message.StartsWith("Nhập tên nhóm", StringComparison.Ordinal) || message.StartsWith("Tên nhóm", StringComparison.Ordinal)
            => Error.ValidationField("name", message),
        _ when message.StartsWith("Chọn trang", StringComparison.Ordinal) => Error.ValidationField("page", message),
        _ when message.StartsWith("Thứ tự", StringComparison.Ordinal) => Error.ValidationField("sortOrder", message),
        _ => Error.ValidationField("departmentIds", message),
    };

    private static Error GroupConflict() =>
        Error.Conflict("bonus.group.conflict", "Nhóm hoặc khoa/phòng của nhóm vừa được người khác sửa: tải lại rồi làm lại.");

    private static Error NotFoundGroup() => Error.NotFound("bonus.group.not_found", "Không tìm thấy nhóm.");
}
