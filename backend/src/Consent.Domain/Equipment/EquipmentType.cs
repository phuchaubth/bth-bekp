using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>
/// Loại thiết bị CNTT (quyết định 70), Phòng CNTT khai báo: máy tính để bàn, máy in, thiết bị mạng… Mã loại dùng trong mã tài sản
/// tự sinh. Không xóa: hết dùng thì ngưng sử dụng (tài sản cũ vẫn giữ loại).
/// </summary>
public sealed class EquipmentType : Entity, IAuditableEntity
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;
    public const int MinLifespanYears = 1;
    public const int MaxLifespanYears = 30;
    public const int DefaultLifespanYears = 5;

    private EquipmentType(Guid id)
        : base(id)
    {
    }

    /// <summary>Mã loại (chữ in hoa và số), ví dụ <c>PC</c>, <c>MIN</c>.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Thiết bị có ổ lưu trữ dữ liệu (máy tính, máy chủ, máy in có ổ cứng): khi thanh lý phải ghi nhận tháo ổ cứng trước khi
    /// hoàn tất (QĐ-03 của ứng dụng Quản lý trang thiết bị CNTT).
    /// </summary>
    public bool HasStorage { get; private set; }

    /// <summary>Tuổi thọ dự kiến (năm), để gợi ý thay thế, thanh lý.</summary>
    public int LifespanYears { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static EquipmentType Create(string code, string name, bool hasStorage, int lifespanYears, DateTimeOffset nowUtc)
    {
        var type = new EquipmentType(Guid.CreateVersion7()) { CreatedAtUtc = nowUtc, IsActive = true };
        type.Set(code, name, hasStorage, lifespanYears);
        return type;
    }

    public void Update(string code, string name, bool hasStorage, int lifespanYears, bool isActive)
    {
        Set(code, name, hasStorage, lifespanYears);
        IsActive = isActive;
    }

    private void Set(string code, string name, bool hasStorage, int lifespanYears)
    {
        var normalized = EquipmentText.NormalizeCode(code);
        if (!EquipmentText.IsTypeCode(normalized))
        {
            throw new DomainException($"Mã loại thiết bị: 1 đến {CodeMaxLength} chữ cái không dấu hoặc chữ số.");
        }

        if (lifespanYears is < MinLifespanYears or > MaxLifespanYears)
        {
            throw new DomainException($"Tuổi thọ dự kiến từ {MinLifespanYears} đến {MaxLifespanYears} năm.");
        }

        var nameText = EquipmentText.Required(name, NameMaxLength, "Tên loại thiết bị");
        Code = normalized;
        Name = nameText;
        HasStorage = hasStorage;
        LifespanYears = lifespanYears;
    }
}
