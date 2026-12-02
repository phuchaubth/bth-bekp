using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Meetings;

/// <summary>
/// Nhóm mời dự họp đặt sẵn (quyết định 85), ví dụ Ban Giám đốc, Hội đồng thuốc và điều trị, giao ban trưởng khoa/phòng: Phòng HCQT lập,
/// mọi người tạo cuộc họp chọn nhóm để mời cả nhóm. Mời theo nhóm lấy danh sách thành viên lúc mời; sửa nhóm sau đó không đổi lời mời
/// đã gửi.
/// </summary>
public sealed class MeetingGroup : Entity, IAuditableEntity
{
    public const int NameMaxLength = 100;
    public const int NoteMaxLength = 500;
    public const int MaxMembers = 500;

    private readonly List<MeetingGroupMember> _members = [];

    private MeetingGroup(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? Note { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<MeetingGroupMember> Members => _members;

    public static MeetingGroup Create(string? name, string? note, IReadOnlyCollection<Guid> memberIds, DateTimeOffset nowUtc)
    {
        var group = new MeetingGroup(Guid.CreateVersion7()) { CreatedAtUtc = nowUtc };
        group.Update(name, note, isActive: true, memberIds, nowUtc);
        return group;
    }

    /// <summary>Sửa nhóm: thay toàn bộ danh sách thành viên.</summary>
    public void Update(string? name, string? note, bool isActive, IReadOnlyCollection<Guid> memberIds, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(memberIds);
        var ids = memberIds.Where(id => id != Guid.Empty).Distinct().ToHashSet();
        if (ids.Count == 0)
        {
            throw new DomainException("Chọn thành viên của nhóm.");
        }

        if (ids.Count > MaxMembers)
        {
            throw new DomainException($"Thành viên của nhóm tối đa {MaxMembers} người.");
        }

        Name = PersonnelText.Required(name, NameMaxLength, "Tên nhóm");
        Note = PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú");
        IsActive = isActive;
        _members.RemoveAll(m => !ids.Contains(m.UserId));
        foreach (var id in ids.Where(id => _members.All(m => m.UserId != id)))
        {
            _members.Add(MeetingGroupMember.Create(Id, id));
        }

        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>Một thành viên của nhóm mời dự họp.</summary>
public sealed class MeetingGroupMember : Entity
{
    private MeetingGroupMember(Guid id)
        : base(id)
    {
    }

    public Guid GroupId { get; private set; }

    public Guid UserId { get; private set; }

    internal static MeetingGroupMember Create(Guid groupId, Guid userId) =>
        new(Guid.CreateVersion7()) { GroupId = groupId, UserId = userId };
}
