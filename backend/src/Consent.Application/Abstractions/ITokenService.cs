namespace Consent.Application.Abstractions;

/// <summary>Thông tin đưa vào access token.</summary>
/// <param name="DepartmentId">Khoa/phòng chính.</param>
/// <param name="AdditionalDepartmentIds">Khoa/phòng khác (quyết định 41).</param>
public sealed record AccessTokenClaims(
    Guid UserId,
    string UserName,
    string FullName,
    Guid? DepartmentId,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Permissions,
    bool MustChangePassword,
    IReadOnlyCollection<Guid>? AdditionalDepartmentIds = null);

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Thông tin đưa vào token phiên ký: chỉ dùng để người bệnh ký đúng các phiếu đã mở phiên trên điện thoại (một phiếu,
/// hoặc các phiếu chờ ký của một bộ phiếu), không dùng được cho API khác (đối tượng nhận token riêng).
/// </summary>
/// <param name="OnDevice">
/// Phiên ký nhân viên mở ngay trên máy của mình ("Ký trên điện thoại", quyết định 132): chỉ phiên này mới điểm chỉ được.
/// Phiên ký người bệnh tự mở trên điện thoại riêng bằng mã QR để <c>false</c>.
/// </param>
public sealed record SigningTokenClaims(
    Guid StaffUserId, string StaffUserName, IReadOnlyList<Guid> FormIds, Guid SessionId, bool OnDevice = false);

public interface ITokenService
{
    AccessToken CreateAccessToken(AccessTokenClaims claims);

    /// <summary>Tạo token phiên ký (thời hạn ngắn) cho chế độ ký trên điện thoại.</summary>
    AccessToken CreateSigningToken(SigningTokenClaims claims);

    /// <summary>Sinh refresh token ngẫu nhiên (dạng chuỗi gửi cho client).</summary>
    string GenerateRefreshToken();

    /// <summary>Băm refresh token (SHA-256, hex) để lưu và tra cứu.</summary>
    string HashRefreshToken(string refreshToken);
}
