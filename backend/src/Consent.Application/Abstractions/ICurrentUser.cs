namespace Consent.Application.Abstractions;

/// <summary>Người dùng đang thực hiện yêu cầu (đọc từ access token).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid? UserId { get; }

    string? UserName { get; }

    /// <summary>Khoa/phòng chính: khoa mặc định khi lập phiếu, lập báo cáo điều dưỡng.</summary>
    Guid? DepartmentId { get; }

    /// <summary>
    /// Mọi khoa/phòng của người dùng (khoa chính và các khoa khác, quyết định 41): người dùng thấy dữ liệu của các khoa này.
    /// Rỗng khi không có khoa chính.
    /// </summary>
    IReadOnlyList<Guid> DepartmentIds { get; }

    bool HasPermission(string permission);

    /// <summary>
    /// Nhân viên: có ít nhất một quyền không phải quyền màn hình (kiosk, màn hình theo dõi, màn hình điểm danh, màn hình phòng họp).
    /// Nhân viên có tên trong cuộc họp xem, trả lời, điểm danh được dù vai trò chưa có quyền dùng phòng họp (quyết định 95).
    /// </summary>
    bool IsStaff { get; }

    /// <summary>Người dùng có vai trò (theo mã vai trò, ví dụ <c>NURSE</c>).</summary>
    bool IsInRole(string roleCode);

    /// <summary>
    /// Các phiếu được phép ký khi yêu cầu dùng token phiên ký (chế độ ký trên điện thoại): một phiếu, hoặc các phiếu của
    /// một bộ phiếu; rỗng với token thường.
    /// </summary>
    IReadOnlyList<Guid> SigningFormIds { get; }

    /// <summary>Mã phiên ký trong token phiên ký.</summary>
    Guid? SigningSessionId { get; }

    /// <summary>
    /// Token phiên ký của phiên nhân viên mở ngay trên máy của mình (quyết định 132): chỉ phiên này mới điểm chỉ được. Phiên ký
    /// mở bằng mã QR trên điện thoại của người bệnh, token thường và token phiên ký cấp trước quyết định này là <c>false</c>.
    /// </summary>
    bool IsSigningOnDevice { get; }
}
