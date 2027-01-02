using Consent.Application.Abstractions;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Meetings;

/// <summary>
/// Danh mục của phân hệ phòng họp (quyết định 85): phòng họp, nhóm mời dự họp đặt sẵn (Phòng HCQT quản lý; mọi nhân viên xem để đặt phòng,
/// mời), tìm nhân viên và vai trò để mời.
/// </summary>
public sealed class MeetingCatalogService(
    IMeetingRepository meetings,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số người tối đa mỗi lần tìm nhân viên để mời.</summary>
    public const int PeopleSearchLimit = 50;

    private bool Manages => currentUser.HasPermission(Permissions.MeetingsManage);

    private bool CanUse => Manages || currentUser.HasPermission(Permissions.MeetingsUse);

    /// <summary>
    /// Xem danh mục đang dùng (phòng, nhóm mời, vai trò) và tìm người: người dùng phòng họp và mọi nhân viên (quyết định 95: thư ký là
    /// nhân viên chưa có quyền dùng phòng họp vẫn sửa được cuộc họp mình làm thư ký).
    /// </summary>
    private bool CanRead => CanUse || currentUser.IsStaff;

    /// <summary>Phòng họp; phòng ngưng sử dụng chỉ Phòng HCQT xem (<paramref name="includeInactive"/>).</summary>
    public async Task<Result<IReadOnlyList<MeetingRoomDto>>> ListRoomsAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        if (!CanRead)
        {
            return MeetingErrors.Forbidden();
        }

        var rooms = await meetings.ListRoomsAsync(includeInactive && Manages, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MeetingRoomDto>>([.. rooms.Select(ToDto)]);
    }

    public async Task<Result<MeetingRoomDto>> CreateRoomAsync(SaveMeetingRoomRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageForbidden();
        }

        if (await ScreenErrorAsync(request.ScreenUserId, null, cancellationToken).ConfigureAwait(false) is { } screenError)
        {
            return screenError;
        }

        MeetingRoom room;
        try
        {
            room = MeetingRoom.Create(request.Name, request.Location, request.Capacity, request.Equipment, request.Note, clock.UtcNow);
            if (!request.IsActive)
            {
                room.Update(request.Name, request.Location, request.Capacity, request.Equipment, request.Note, isActive: false, clock.UtcNow);
            }

            room.SetScreen(request.ScreenUserId, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (await meetings.RoomNameTakenAsync(room.Name, null, cancellationToken).ConfigureAwait(false))
        {
            return Error.ValidationField("name", $"Đã có phòng họp tên {room.Name}.");
        }

        meetings.Add(room);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(room);
    }

    public async Task<Result<MeetingRoomDto>> UpdateRoomAsync(Guid id, SaveMeetingRoomRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageForbidden();
        }

        var room = await meetings.GetRoomAsync(id, cancellationToken).ConfigureAwait(false);
        if (room is null)
        {
            return Error.NotFound("meetings.room_not_found", "Không tìm thấy phòng họp.");
        }

        if (await ScreenErrorAsync(request.ScreenUserId, room.Id, cancellationToken).ConfigureAwait(false) is { } screenError)
        {
            return screenError;
        }

        try
        {
            room.Update(request.Name, request.Location, request.Capacity, request.Equipment, request.Note, request.IsActive, clock.UtcNow);
            room.SetScreen(request.ScreenUserId, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (await meetings.RoomNameTakenAsync(room.Name, room.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.ValidationField("name", $"Đã có phòng họp tên {room.Name}.");
        }

        return await SaveAsync(ToDto(room), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tài khoản màn hình phòng họp (vai trò Màn hình phòng họp) và phòng đang gán, để Phòng HCQT gán cho phòng (quyết định 85b).</summary>
    public async Task<Result<IReadOnlyList<MeetingScreenAccountDto>>> ListScreenAccountsAsync(CancellationToken cancellationToken)
    {
        if (!Manages)
        {
            return ManageForbidden();
        }

        return Result<IReadOnlyList<MeetingScreenAccountDto>>.Success(await meetings.ListScreenAccountsAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Nhóm mời dự họp; nhóm ngưng sử dụng chỉ Phòng HCQT xem (<paramref name="includeInactive"/>).</summary>
    public async Task<Result<IReadOnlyList<MeetingGroupDto>>> ListGroupsAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        if (!CanRead)
        {
            return MeetingErrors.Forbidden();
        }

        var groups = await meetings.ListGroupsAsync(includeInactive && Manages, cancellationToken).ConfigureAwait(false);
        var people = await PeopleAsync(groups.SelectMany(g => g.Members.Select(m => m.UserId)), cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MeetingGroupDto>>([.. groups.Select(g => ToDto(g, people))]);
    }

    public async Task<Result<MeetingGroupDto>> CreateGroupAsync(SaveMeetingGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageForbidden();
        }

        var members = await MembersAsync(request.MemberIds, cancellationToken).ConfigureAwait(false);
        if (members.IsFailure)
        {
            return members.Error!;
        }

        MeetingGroup group;
        try
        {
            group = MeetingGroup.Create(request.Name, request.Note, [.. members.Value.Keys], clock.UtcNow);
            if (!request.IsActive)
            {
                group.Update(request.Name, request.Note, isActive: false, [.. members.Value.Keys], clock.UtcNow);
            }
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (await meetings.GroupNameTakenAsync(group.Name, null, cancellationToken).ConfigureAwait(false))
        {
            return Error.ValidationField("name", $"Đã có nhóm tên {group.Name}.");
        }

        meetings.Add(group);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(group, members.Value);
    }

    public async Task<Result<MeetingGroupDto>> UpdateGroupAsync(Guid id, SaveMeetingGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageForbidden();
        }

        var group = await meetings.GetGroupAsync(id, cancellationToken).ConfigureAwait(false);
        if (group is null)
        {
            return Error.NotFound("meetings.group_not_found", "Không tìm thấy nhóm.");
        }

        var members = await MembersAsync(request.MemberIds, cancellationToken).ConfigureAwait(false);
        if (members.IsFailure)
        {
            return members.Error!;
        }

        try
        {
            group.Update(request.Name, request.Note, request.IsActive, [.. members.Value.Keys], clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        if (await meetings.GroupNameTakenAsync(group.Name, group.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.ValidationField("name", $"Đã có nhóm tên {group.Name}.");
        }

        return await SaveAsync(ToDto(group, members.Value), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tìm nhân viên để mời, chọn chủ trì, thư ký, người dự thay (theo họ tên, tên đăng nhập; theo khoa/phòng chính).</summary>
    public async Task<Result<IReadOnlyList<MeetingPersonDto>>> SearchPeopleAsync(
        string? search, Guid? departmentId, CancellationToken cancellationToken)
    {
        if (!CanRead)
        {
            return MeetingErrors.Forbidden();
        }

        var text = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (text is { Length: > 100 })
        {
            return Error.ValidationField("search", "Chữ tìm tối đa 100 ký tự.");
        }

        var people = await meetings
            .ListPeopleAsync(
                new MeetingPeopleFilter(DepartmentIds: departmentId is { } department ? [department] : null, Text: text, Take: PeopleSearchLimit),
                cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<MeetingPersonDto>>.Success(people);
    }

    /// <summary>Vai trò để mời theo vai trò (vai trò của nhân viên, không gồm vai trò chỉ mang quyền màn hình; quyết định 95).</summary>
    public async Task<Result<IReadOnlyList<MeetingRoleDto>>> ListRolesAsync(CancellationToken cancellationToken)
    {
        if (!CanRead)
        {
            return MeetingErrors.Forbidden();
        }

        return Result<IReadOnlyList<MeetingRoleDto>>.Success(await meetings.ListRolesAsync(cancellationToken).ConfigureAwait(false));
    }

    internal static MeetingRoomDto ToDto(MeetingRoom room) =>
        new(room.Id, room.Name, room.Location, room.Capacity, room.Equipment, room.Note, room.IsActive, room.ScreenUserId);

    /// <summary>Tài khoản màn hình gán cho phòng: phải là tài khoản màn hình phòng họp đang sử dụng, chưa gán cho phòng khác.</summary>
    private async Task<Error?> ScreenErrorAsync(Guid? screenUserId, Guid? roomId, CancellationToken cancellationToken)
    {
        if (screenUserId is not { } id)
        {
            return null;
        }

        var account = (await meetings.ListScreenAccountsAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(a => a.UserId == id);
        if (account is null)
        {
            return Error.ValidationField("screenUserId", "Chọn tài khoản đang sử dụng có vai trò Màn hình phòng họp.");
        }

        return account.RoomId is { } other && other != roomId
            ? Error.ValidationField("screenUserId", $"Tài khoản {account.FullName} đang gán cho {account.RoomName}: bỏ gán ở phòng đó trước.")
            : null;
    }

    private static MeetingGroupDto ToDto(MeetingGroup group, IReadOnlyDictionary<Guid, MeetingPersonDto> people) => new(
        group.Id,
        group.Name,
        group.Note,
        group.IsActive,
        [.. group.Members
            .Select(m => people.GetValueOrDefault(m.UserId))
            .OfType<MeetingPersonDto>()
            .OrderBy(p => p.FullName, StringComparer.CurrentCulture)]);

    private async Task<IReadOnlyDictionary<Guid, MeetingPersonDto>> PeopleAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var distinct = ids.Distinct().ToList();
        if (distinct.Count == 0)
        {
            return new Dictionary<Guid, MeetingPersonDto>();
        }

        var people = await meetings.ListPeopleAsync(new MeetingPeopleFilter(UserIds: distinct), cancellationToken).ConfigureAwait(false);
        return people.ToDictionary(p => p.UserId);
    }

    /// <summary>Thành viên nhóm: chỉ nhân viên dùng được phòng họp.</summary>
    private async Task<Result<IReadOnlyDictionary<Guid, MeetingPersonDto>>> MembersAsync(
        IReadOnlyList<Guid>? memberIds, CancellationToken cancellationToken)
    {
        var ids = (memberIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count > MeetingGroup.MaxMembers)
        {
            return Error.ValidationField("memberIds", $"Thành viên của nhóm tối đa {MeetingGroup.MaxMembers} người.");
        }

        var people = await PeopleAsync(ids, cancellationToken).ConfigureAwait(false);
        if (people.Count != ids.Count)
        {
            return Error.ValidationField("memberIds", "Có người không dùng được phòng họp (tài khoản ngưng sử dụng hoặc chưa có quyền): bỏ người đó khỏi nhóm.");
        }

        return Result<IReadOnlyDictionary<Guid, MeetingPersonDto>>.Success(people);
    }

    private async Task<Result<T>> SaveAsync<T>(T value, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Common.ConflictException)
        {
            return Error.Conflict("meetings.catalog_changed", "Dữ liệu vừa được người khác sửa: tải lại để xem thông tin mới.");
        }

        return value;
    }

    private static Error ManageForbidden() =>
        Error.Forbidden("meetings.manage_forbidden", "Chỉ Phòng HCQT (phòng họp) quản lý danh mục phòng họp, nhóm mời.");
}
