using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Ngày lễ của chấm công do Phòng TCCB khai báo (quyết định 81): ô mặc định của người không trực là ký hiệu nghỉ lễ (L), ký hiệu
/// trực đổi sang biến thể ngày lễ (T2, N2, Đ2, HC1), ngày lễ không phải ngày làm việc (hạn xác nhận công, cấp ngày nghỉ phép).
/// </summary>
public sealed class AttendanceHoliday : Entity, IAuditableEntity
{
    public const int NameMaxLength = 200;

    private AttendanceHoliday(Guid id)
        : base(id)
    {
    }

    public DateOnly Date { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static AttendanceHoliday Create(DateOnly date, string? name, DateTimeOffset nowUtc)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("Nhập tên ngày lễ.");
        }

        if (trimmed.Length > NameMaxLength)
        {
            throw new DomainException($"Tên ngày lễ tối đa {NameMaxLength} ký tự.");
        }

        if (date.Year is < 2000 or > 2100)
        {
            throw new DomainException("Ngày lễ không hợp lệ.");
        }

        return new AttendanceHoliday(Guid.CreateVersion7()) { Date = date, Name = trimmed, CreatedAtUtc = nowUtc };
    }
}
