using Consent.Domain.Common;

namespace Consent.Domain.Emr;

/// <summary>
/// Liên kết một lần giữa tài khoản phần mềm và nhân viên trên HIS (quyết định 196): nhân viên nhập tài khoản HIS, HIS xác nhận đúng thì
/// chỉ giữ mã nhân viên và họ tên HIS trả về để ghi vào người tạo bản đính kèm. Tên đăng nhập, mật khẩu HIS không lưu.
/// </summary>
public sealed class HisAccountLink : Entity, IAuditableEntity
{
    public const int EmployeeIdMaxLength = 50;
    public const int EmployeeNameMaxLength = 200;

    private HisAccountLink(Guid id, EmrTarget target, Guid userId)
        : base(id)
    {
        Target = target;
        UserId = userId;
        EmployeeId = string.Empty;
    }

    public EmrTarget Target { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Mã nhân viên trên HIS (HIS trả về khi xác thực).</summary>
    public string EmployeeId { get; private set; }

    public string? EmployeeName { get; private set; }

    public DateTimeOffset LinkedAtUtc { get; private set; }

    public static HisAccountLink Create(EmrTarget target, Guid userId, string employeeId, string? employeeName, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu tài khoản cần liên kết.");
        }

        var link = new HisAccountLink(Guid.CreateVersion7(), target, userId);
        link.Change(employeeId, employeeName, nowUtc);
        return link;
    }

    public void Change(string employeeId, string? employeeName, DateTimeOffset nowUtc)
    {
        EmployeeId = EmrText.Required(employeeId, EmployeeIdMaxLength, "Mã nhân viên HIS");
        var name = employeeName?.Trim();
        EmployeeName = string.IsNullOrEmpty(name) ? null : name.Length > EmployeeNameMaxLength ? name[..EmployeeNameMaxLength] : name;
        LinkedAtUtc = nowUtc;
    }
}
