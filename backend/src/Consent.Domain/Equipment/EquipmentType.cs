using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>
/// Loại thiết bị (quyết định 70), phòng quản lý thiết bị khai báo: máy tính để bàn, máy in, máy thở, monitor theo dõi, điều hòa…
/// Mỗi loại thuộc một nhóm CNTT, y tế (quyết định 74) hoặc HCQT (quyết định 76). Mã loại dùng trong mã tài sản tự sinh. Không xóa:
/// hết dùng thì ngưng sử dụng (tài sản cũ vẫn giữ loại).
/// </summary>
public sealed class EquipmentType : Entity, IAuditableEntity
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;
    public const int MinLifespanYears = 1;
    public const int MaxLifespanYears = 30;
    public const int DefaultLifespanYears = 5;

    /// <summary>Câu báo khi nhóm không hợp lệ (dùng chung cho kiểm tra ở tầng nghiệp vụ).</summary>
    public const string GroupRequiredMessage = "Chọn nhóm thiết bị CNTT, y tế hoặc HCQT.";

    private EquipmentType(Guid id)
        : base(id)
    {
    }

    /// <summary>Mã loại (chữ in hoa và số), ví dụ <c>PC</c>, <c>MIN</c>.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Nhóm CNTT, y tế (quyết định 74) hoặc HCQT (quyết định 76); loại có từ trước là CNTT.</summary>
    public EquipmentGroup Group { get; private set; }

    /// <summary>
    /// Thiết bị có ổ lưu trữ dữ liệu (máy tính, máy chủ, máy in có ổ cứng, máy siêu âm lưu ảnh): khi thanh lý phải ghi nhận tháo ổ
    /// cứng trước khi hoàn tất (QĐ-03 của ứng dụng Quản lý trang thiết bị CNTT).
    /// </summary>
    public bool HasStorage { get; private set; }

    /// <summary>Tuổi thọ dự kiến (năm), để gợi ý thay thế, thanh lý.</summary>
    public int LifespanYears { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static EquipmentType Create(
        string code, string name, bool hasStorage, int lifespanYears, DateTimeOffset nowUtc, EquipmentGroup group = EquipmentGroup.It)
    {
        var type = new EquipmentType(Guid.CreateVersion7()) { CreatedAtUtc = nowUtc, IsActive = true };
        type.Set(code, name, group, hasStorage, lifespanYears);
        return type;
    }

    /// <summary>Sửa loại; đổi nhóm thì mọi tài sản của loại chuyển theo nhóm mới.</summary>
    public void Update(string code, string name, EquipmentGroup group, bool hasStorage, int lifespanYears, bool isActive)
    {
        Set(code, name, group, hasStorage, lifespanYears);
        IsActive = isActive;
    }

    public static string GroupLabel(EquipmentGroup group) => group switch
    {
        EquipmentGroup.It => "CNTT",
        EquipmentGroup.Medical => "Y tế",
        EquipmentGroup.Facility => "HCQT",
        _ => group.ToString(),
    };

    private void Set(string code, string name, EquipmentGroup group, bool hasStorage, int lifespanYears)
    {
        var normalized = EquipmentText.NormalizeCode(code);
        if (!EquipmentText.IsTypeCode(normalized))
        {
            throw new DomainException($"Mã loại thiết bị: 1 đến {CodeMaxLength} chữ cái không dấu hoặc chữ số.");
        }

        if (!Enum.IsDefined(group))
        {
            throw new DomainException(GroupRequiredMessage);
        }

        if (lifespanYears is < MinLifespanYears or > MaxLifespanYears)
        {
            throw new DomainException($"Tuổi thọ dự kiến từ {MinLifespanYears} đến {MaxLifespanYears} năm.");
        }

        var nameText = EquipmentText.Required(name, NameMaxLength, "Tên loại thiết bị");
        Code = normalized;
        Name = nameText;
        Group = group;
        HasStorage = hasStorage;
        LifespanYears = lifespanYears;
    }
}
