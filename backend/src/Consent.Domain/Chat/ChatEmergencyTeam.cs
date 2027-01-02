using Consent.Domain.Common;

namespace Consent.Domain.Chat;

/// <summary>
/// Nhóm cấp cứu do quản trị lập sẵn (quyết định 152), ví dụ nhóm cấp cứu nội viện. Mọi nhân viên gọi được; mỗi lần gọi mở một cuộc trò
/// chuyện riêng gồm người gọi và người của nhóm lúc đó.
/// </summary>
public sealed class ChatEmergencyTeam : Entity
{
    public const int NameMaxLength = 60;

    /// <summary>Số nhóm tối đa: danh sách phải ngắn để chọn nhanh lúc gấp.</summary>
    public const int MaxTeams = 10;

    private readonly List<ChatEmergencyTeamMember> _members = [];

    private ChatEmergencyTeam(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public IReadOnlyCollection<ChatEmergencyTeamMember> Members => _members;

    public static ChatEmergencyTeam Create(string name, IEnumerable<Guid> memberIds)
    {
        var team = new ChatEmergencyTeam(Guid.CreateVersion7());
        team.Update(name, memberIds);
        return team;
    }

    public void Update(string name, IEnumerable<Guid> memberIds)
    {
        ArgumentNullException.ThrowIfNull(memberIds);
        var value = (name ?? string.Empty).Trim();
        var wanted = memberIds.ToHashSet();
        if (value.Length is 0 or > NameMaxLength || wanted.Count == 0)
        {
            throw new DomainException($"Nhóm cấp cứu cần tên từ 1 đến {NameMaxLength} ký tự và ít nhất một người.");
        }

        Name = value;
        _members.RemoveAll(m => !wanted.Contains(m.UserId));
        _members.AddRange(wanted.Where(id => _members.TrueForAll(m => m.UserId != id)).Select(id => new ChatEmergencyTeamMember(Id, id)));
    }
}

public sealed class ChatEmergencyTeamMember
{
    internal ChatEmergencyTeamMember(Guid teamId, Guid userId)
    {
        TeamId = teamId;
        UserId = userId;
    }

    public Guid TeamId { get; private set; }

    public Guid UserId { get; private set; }
}
