namespace Consent.Domain.Attendance;

/// <summary>Cách điểm danh (quyết định 81b).</summary>
public enum AttendancePunchMethod
{
    /// <summary>Quét mã QR trên màn hình điểm danh đặt tại khoa.</summary>
    Qr,

    /// <summary>Bấm nút điểm danh trên điện thoại đã đăng ký.</summary>
    Phone,
}

/// <summary>Điện thoại nhân viên đăng ký để điểm danh: chờ Phòng TCCB duyệt, đã duyệt, không duyệt, đã gỡ.</summary>
public enum AttendanceDeviceStatus
{
    Pending,

    Approved,

    Rejected,

    Revoked,
}

/// <summary>Khoa/phòng làm thứ Bảy: không làm, làm buổi sáng, làm cả ngày (giờ như ngày thường của cơ sở).</summary>
public enum AttendanceSaturday
{
    None,

    Morning,

    FullDay,
}

/// <summary>Loại giải trình: đi trễ, về sớm.</summary>
public enum AttendanceExplanationKind
{
    Late,

    Early,
}

public enum AttendanceExplanationStatus
{
    Pending,

    Accepted,

    Rejected,
}

/// <summary>Tình trạng điểm danh của một ngày làm việc.</summary>
public enum AttendancePunchDayStatus
{
    /// <summary>
    /// Không cần điểm danh: không phải ngày làm việc của người này (Chủ nhật, thứ Bảy khoa không làm, ngày lễ), người được miễn điểm
    /// danh, hoặc ngày trước ngày bắt đầu tính công theo điểm danh.
    /// </summary>
    NotRequired,

    /// <summary>Ngày chưa đến.</summary>
    Upcoming,

    /// <summary>Hôm nay, chưa xong: chưa điểm danh hoặc mới điểm danh vào.</summary>
    InProgress,

    /// <summary>Ngày đã qua mà không điểm danh.</summary>
    NoPunch,

    /// <summary>Chỉ có một lần điểm danh trong ngày (quên điểm danh ra): chưa tính công.</summary>
    MissingOut,

    /// <summary>Chỉ có một lần điểm danh trong ngày (quên điểm danh vào): chưa tính công.</summary>
    MissingIn,

    /// <summary>Có giờ vào và giờ ra.</summary>
    Complete,
}

/// <summary>Loại mã QR điểm danh dùng một lần (quyết định 94).</summary>
public enum AttendanceQrKind
{
    /// <summary>Mã trên màn hình điểm danh đặt tại khoa (điểm danh đi làm).</summary>
    Station,

    /// <summary>Mã của cuộc họp trên màn hình phòng họp hoặc máy chiếu.</summary>
    Meeting,

    /// <summary>Mã cá nhân trên điện thoại người dự họp (thư ký quét).</summary>
    MeetingPerson,
}
