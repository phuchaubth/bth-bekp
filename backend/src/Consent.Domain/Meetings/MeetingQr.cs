using System.Globalization;

namespace Consent.Domain.Meetings;

/// <summary>
/// Mã QR điểm danh họp (quyết định 85b), cùng bước thời gian với mã điểm danh tại khoa (<see cref="Consent.Domain.Attendance.AttendanceQr"/>: đổi mỗi
/// 30 giây, máy chủ còn nhận 2 phút). Mã xác thực do máy chủ tính bằng khóa bí mật, mỗi loại mã có tiền tố riêng:
/// <list type="bullet">
/// <item>Mã của cuộc họp: hiện trên màn hình phòng họp hoặc máy chiếu của thư ký; người dự quét bằng điện thoại đã đăng ký.</item>
/// <item>Mã cá nhân: hiện trên điện thoại của người dự (đã đăng nhập); thư ký quét để điểm danh người đó.</item>
/// </list>
/// Mỗi mã chỉ dùng được một lần (quyết định 94): mã có số thứ tự trong bước, mã đã dùng thì màn hình hiện mã kế tiếp.
/// </summary>
public static class MeetingQr
{
    public static string MeetingPayload(Guid meetingId, long step, int seq) =>
        string.Create(CultureInfo.InvariantCulture, $"meeting-qr:{meetingId:N}:{step}:{seq}");

    public static string PersonPayload(Guid userId, long step, int seq) =>
        string.Create(CultureInfo.InvariantCulture, $"meeting-person:{userId:N}:{step}:{seq}");
}
