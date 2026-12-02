using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Meetings;

/// <summary>
/// Phòng họp của bệnh viện (quyết định 85), Phòng HCQT quản lý danh mục. Phòng ngưng sử dụng (sửa chữa, đổi công năng) không đặt mới
/// được; các cuộc họp đã đặt vẫn giữ. Không xóa phòng để lịch sử đặt phòng còn nguyên.
/// </summary>
public sealed class MeetingRoom : Entity, IAuditableEntity
{
    public const int NameMaxLength = 100;
    public const int LocationMaxLength = 200;
    public const int EquipmentMaxLength = 500;
    public const int NoteMaxLength = 500;
    public const int MaxCapacity = 2000;

    private MeetingRoom(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Vị trí: cơ sở, tòa nhà, tầng.</summary>
    public string? Location { get; private set; }

    /// <summary>Số chỗ ngồi; <c>null</c> khi chưa ghi.</summary>
    public int? Capacity { get; private set; }

    /// <summary>Thiết bị trong phòng (máy chiếu, TV, loa, thiết bị họp trực tuyến…).</summary>
    public string? Equipment { get; private set; }

    public string? Note { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>
    /// Tài khoản màn hình đặt tại phòng (vai trò Màn hình phòng họp, quyết định 85b): hiện lịch trong ngày của phòng và mã QR điểm danh
    /// của cuộc họp đang diễn ra. Một tài khoản màn hình chỉ gán cho một phòng.
    /// </summary>
    public Guid? ScreenUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static MeetingRoom Create(string? name, string? location, int? capacity, string? equipment, string? note, DateTimeOffset nowUtc)
    {
        var room = new MeetingRoom(Guid.CreateVersion7()) { IsActive = true, CreatedAtUtc = nowUtc };
        room.Update(name, location, capacity, equipment, note, isActive: true, nowUtc);
        return room;
    }

    public void Update(string? name, string? location, int? capacity, string? equipment, string? note, bool isActive, DateTimeOffset nowUtc)
    {
        if (capacity is < 1 or > MaxCapacity)
        {
            throw new DomainException($"Số chỗ ngồi từ 1 đến {MaxCapacity}.");
        }

        Name = PersonnelText.Required(name, NameMaxLength, "Tên phòng họp");
        Location = PersonnelText.Optional(location, LocationMaxLength, "Vị trí");
        Capacity = capacity;
        Equipment = PersonnelText.Optional(equipment, EquipmentMaxLength, "Thiết bị");
        Note = PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú");
        IsActive = isActive;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Gán (hoặc bỏ gán khi <c>null</c>) tài khoản màn hình phòng họp.</summary>
    public void SetScreen(Guid? screenUserId, DateTimeOffset nowUtc)
    {
        if (screenUserId == Guid.Empty)
        {
            throw new DomainException("Tài khoản màn hình không hợp lệ.");
        }

        if (screenUserId != ScreenUserId)
        {
            ScreenUserId = screenUserId;
            UpdatedAtUtc = nowUtc;
        }
    }
}
