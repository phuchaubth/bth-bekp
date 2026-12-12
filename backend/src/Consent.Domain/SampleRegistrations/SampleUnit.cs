using System.Text.RegularExpressions;
using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.SampleRegistrations;

/// <summary>
/// Đơn vị gửi mẫu (quyết định 118): phòng khám, cơ sở y tế gửi mẫu cận lâm sàng tới bệnh viện mà người bệnh không tới khám.
/// Tài khoản của nhân viên đơn vị được gắn với một đơn vị (<c>User.SampleUnitId</c>) và chỉ thấy phiếu đăng ký của đơn vị mình.
/// Không xóa đơn vị (phiếu đã lập vẫn ghi đơn vị): ngưng dùng thì tài khoản của đơn vị không lập phiếu mới được.
/// </summary>
public sealed partial class SampleUnit : Entity, IAuditableEntity
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 200;
    public const int NoteMaxLength = 500;

    private SampleUnit(Guid id, DateTimeOffset createdAtUtc)
        : base(id)
    {
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    /// <summary>Mã đơn vị, chữ in hoa, ví dụ <c>DV01</c>: dùng khi lọc, xuất danh sách theo đơn vị.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Ghi chú của bệnh viện (địa chỉ, người liên hệ, hợp đồng…).</summary>
    public string? Note { get; private set; }

    public bool IsActive { get; private set; } = true;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static SampleUnit Create(string? code, string? name, string? note, DateTimeOffset nowUtc)
    {
        var unit = new SampleUnit(Guid.CreateVersion7(), nowUtc);
        unit.Apply(code, name, note);
        return unit;
    }

    public void Update(string? code, string? name, string? note, bool isActive, DateTimeOffset nowUtc)
    {
        Apply(code, name, note);
        IsActive = isActive;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Mã đơn vị đã chuẩn hóa: bỏ khoảng trắng hai đầu, chữ in hoa.</summary>
    public static string NormalizeCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    private void Apply(string? code, string? name, string? note)
    {
        var normalized = NormalizeCode(code);
        if (normalized.Length == 0)
        {
            throw new DomainException("Nhập mã đơn vị.");
        }

        if (!CodeRegex().IsMatch(normalized))
        {
            throw new DomainException(
                $"Mã đơn vị tối đa {CodeMaxLength} ký tự, gồm chữ không dấu, chữ số, dấu chấm, gạch ngang hoặc gạch dưới, bắt đầu bằng chữ hoặc số.");
        }

        Code = normalized;
        Name = PersonnelText.Required(name, NameMaxLength, "Tên đơn vị");
        Note = PersonnelText.Multiline(note, NoteMaxLength, "Ghi chú");
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{0,19}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();
}
