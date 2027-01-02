using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Nhóm của bảng thu nhập tăng thêm (quyết định 81e) do Phòng TCCB lập: tên (dòng tiêu đề nhóm trên trang, ví dụ "Khối lâm sàng",
/// "Nhân viên hợp đồng"), trang TH1 hoặc TH2, thứ tự trên trang, các khoa/phòng mặc định thuộc nhóm (mỗi khoa/phòng tối đa một nhóm).
/// Người có nhóm riêng trong hồ sơ thì theo nhóm riêng.
/// </summary>
public sealed class BonusGroup : Entity, IAuditableEntity
{
    public const int NameMaxLength = 200;
    public const int MaxSortOrder = 9999;
    public const int MaxDepartments = 500;

    private readonly List<BonusGroupDepartment> _departments = [];

    private BonusGroup(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public BonusPage Page { get; private set; }

    /// <summary>Thứ tự trên trang (nhỏ trước).</summary>
    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<BonusGroupDepartment> Departments => _departments;

    public IReadOnlyList<Guid> DepartmentIds => _departments.ConvertAll(d => d.DepartmentId);

    public static BonusGroup Create(string? name, BonusPage page, int sortOrder, IEnumerable<Guid>? departmentIds, DateTimeOffset nowUtc)
    {
        var group = new BonusGroup(Guid.CreateVersion7()) { IsActive = true, CreatedAtUtc = nowUtc };
        group.Set(name, page, sortOrder, departmentIds, nowUtc);
        return group;
    }

    public void Update(string? name, BonusPage page, int sortOrder, bool isActive, IEnumerable<Guid>? departmentIds, DateTimeOffset nowUtc)
    {
        Set(name, page, sortOrder, departmentIds, nowUtc);
        IsActive = isActive;
    }

    private void Set(string? name, BonusPage page, int sortOrder, IEnumerable<Guid>? departmentIds, DateTimeOffset nowUtc)
    {
        var text = name?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new DomainException("Nhập tên nhóm.");
        }

        if (text.Length > NameMaxLength)
        {
            throw new DomainException($"Tên nhóm tối đa {NameMaxLength} ký tự.");
        }

        if (!Enum.IsDefined(page))
        {
            throw new DomainException("Chọn trang TH1 hoặc TH2.");
        }

        if (sortOrder is < 0 or > MaxSortOrder)
        {
            throw new DomainException($"Thứ tự từ 0 đến {MaxSortOrder}.");
        }

        var ids = (departmentIds ?? []).Distinct().ToList();
        if (ids.Contains(Guid.Empty))
        {
            throw new DomainException("Khoa/phòng không hợp lệ.");
        }

        if (ids.Count > MaxDepartments)
        {
            throw new DomainException($"Mỗi nhóm tối đa {MaxDepartments} khoa/phòng.");
        }

        Name = text;
        Page = page;
        SortOrder = sortOrder;
        _departments.RemoveAll(d => !ids.Contains(d.DepartmentId));
        foreach (var id in ids.Where(id => !_departments.Exists(d => d.DepartmentId == id)))
        {
            _departments.Add(new BonusGroupDepartment(Id, id));
        }

        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>Khoa/phòng mặc định thuộc một nhóm thu nhập tăng thêm.</summary>
public sealed class BonusGroupDepartment
{
    internal BonusGroupDepartment(Guid groupId, Guid departmentId)
    {
        GroupId = groupId;
        DepartmentId = departmentId;
    }

    public Guid GroupId { get; private set; }

    public Guid DepartmentId { get; private set; }
}
