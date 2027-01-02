using System.Security.Cryptography;
using System.Text;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Kiểm tra điện thoại điểm danh, dùng chung cho điểm danh vào/ra (quyết định 81b) và điểm danh họp (quyết định 85b): điện thoại phải
/// dùng mạng của bệnh viện (các dải mạng ở quyết định 80) và là điện thoại đã đăng ký, đã được Phòng TCCB duyệt của chính người dùng.
/// </summary>
internal static class AttendancePhones
{
    /// <summary>Lỗi khi điện thoại không dùng mạng của bệnh viện, hoặc chưa khai báo dải mạng của bệnh viện; <c>null</c> khi được.</summary>
    public static async Task<Error?> OutsideHospitalAsync(NetworkAccessService network, string outsideMessage, CancellationToken cancellationToken)
    {
        var state = await network.GetStateAsync(cancellationToken).ConfigureAwait(false);
        if (state.Networks.Count == 0)
        {
            return Error.BusinessRule(
                "attendance.punch.no_networks",
                "Phần mềm chưa khai báo dải mạng của bệnh viện (Cấu hình hệ thống, thẻ Truy cập từ ngoài bệnh viện): chưa điểm danh được. "
                + "Báo Phòng CNTT.");
        }

        return InternalNetworks.Contains(state.Networks, network.ClientAddress())
            ? null
            : Error.Forbidden("attendance.punch.outside_network", outsideMessage);
    }

    /// <summary>Điện thoại gửi khóa của điện thoại đã đăng ký, đã duyệt của chính người đang điểm danh.</summary>
    public static async Task<Result<AttendanceDevice>> ApprovedDeviceAsync(
        IAttendancePunchRepository punches, Guid me, string? deviceToken, CancellationToken cancellationToken)
    {
        var token = AttendanceDeviceTokens.Normalize(deviceToken);
        var device = token is null ? null : await punches.FindDeviceAsync(AttendanceDeviceTokens.Hash(token), cancellationToken).ConfigureAwait(false);
        if (device is null || device.UserId != me)
        {
            return Error.BusinessRule(
                "attendance.punch.device_unregistered",
                "Điện thoại này chưa đăng ký điểm danh cho tài khoản của bạn: bấm Đăng ký điện thoại này, chờ Phòng TCCB duyệt.");
        }

        return device.Status switch
        {
            AttendanceDeviceStatus.Approved => device,
            AttendanceDeviceStatus.Pending => Error.BusinessRule(
                "attendance.punch.device_pending", "Điện thoại này đang chờ Phòng TCCB duyệt: chưa điểm danh được."),
            _ => Error.BusinessRule(
                "attendance.punch.device_revoked", "Điện thoại này đã bị gỡ hoặc không được duyệt: đăng ký lại, chờ Phòng TCCB duyệt."),
        };
    }

    /// <summary>Số thứ tự của mã QR đang hiện trong bước (quyết định 94): kế sau mã lớn nhất đã dùng, 0 khi chưa dùng mã nào.</summary>
    public static async Task<int> CurrentSeqAsync(
        IAttendancePunchRepository punches, AttendanceQrKind kind, Guid scopeId, long step, CancellationToken cancellationToken) =>
        AttendanceQrUse.NextSeq(await punches.MaxUsedQrSeqAsync(kind, scopeId, step, cancellationToken).ConfigureAwait(false));

    /// <summary>Mã QR đã được dùng để điểm danh (mã dùng một lần, quyết định 94).</summary>
    public static Error UsedQr(string code, string message) => Error.BusinessRule(code, message);

    /// <summary>So mã xác thực trong mã QR với mã máy chủ tính (không lộ thời gian so sánh).</summary>
    public static bool SameCode(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(given), Encoding.ASCII.GetBytes(expected));
}
