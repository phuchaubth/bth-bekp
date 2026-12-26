using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Ngày nghỉ lễ của lịch tính hạn sửa chữa (QĐ-04): không tính giờ hành chính ngày này.</summary>
public sealed class EquipmentHoliday : IAuditableEntity
{
    public const int NameMaxLength = 100;

    private EquipmentHoliday()
    {
    }

    public DateOnly Date { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public static EquipmentHoliday Create(DateOnly date, string? name) =>
        new() { Date = date, Name = EquipmentText.Required(name, NameMaxLength, "Tên ngày nghỉ") };
}

/// <summary>
/// Khoa trọng yếu (cấp cứu, hồi sức, phòng mổ…): hạn xử lý phiếu sửa chữa nhân hệ số rút ngắn và (khi bật) tính 24/7 (QĐ-04).
/// </summary>
public sealed class EquipmentCriticalDepartment : IAuditableEntity
{
    private EquipmentCriticalDepartment()
    {
    }

    public Guid DepartmentId { get; private set; }

    public static EquipmentCriticalDepartment Create(Guid departmentId) =>
        departmentId == Guid.Empty
            ? throw new DomainException("Chọn khoa.")
            : new EquipmentCriticalDepartment { DepartmentId = departmentId };
}
