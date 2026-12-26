namespace Consent.Domain.Attendance;

/// <summary>Hình thức bù giờ làm thêm (quyết định 81d), chọn khi lập đề nghị.</summary>
public enum OvertimeCompensation
{
    /// <summary>Thanh toán: Phòng TCKT tính tiền theo giờ trên bảng tổng hợp làm thêm giờ.</summary>
    Pay,

    /// <summary>Nghỉ bù: khoa/phòng xếp ngày nghỉ bù, ghi ký hiệu nghỉ bù trên bảng chấm công như hiện nay.</summary>
    Rest,
}

/// <summary>Trạng thái đề nghị làm thêm giờ.</summary>
public enum OvertimeStatus
{
    /// <summary>Chờ duyệt.</summary>
    Pending,

    /// <summary>Đã duyệt: giờ làm thêm tính theo điểm danh.</summary>
    Approved,

    /// <summary>Không duyệt (có lý do).</summary>
    Rejected,

    /// <summary>Đã hủy (khoa/phòng hủy khi bảng chấm công còn ở khoa).</summary>
    Cancelled,
}

/// <summary>Ai duyệt đề nghị làm thêm giờ (quyết định 81d).</summary>
public enum OvertimeApprovalLevel
{
    /// <summary>Trưởng khoa/phòng duyệt.</summary>
    Department,

    /// <summary>
    /// Ban Giám đốc duyệt: làm thêm giờ của Trưởng khoa (người có quyền duyệt làm thêm giờ của khoa/phòng đó), hoặc khoa/phòng chưa có
    /// tài khoản Trưởng khoa.
    /// </summary>
    Director,
}

/// <summary>Loại ngày của giờ làm thêm (để Phòng TCKT tính mức thanh toán).</summary>
public enum OvertimeDayKind
{
    /// <summary>Ngày thường: ngày phải làm theo lịch làm việc của khoa/phòng.</summary>
    Workday,

    /// <summary>Ngày nghỉ hằng tuần: Chủ nhật, thứ Bảy khoa/phòng không làm.</summary>
    WeeklyRest,

    /// <summary>Ngày lễ, Tết (Phòng TCCB khai báo).</summary>
    Holiday,
}

/// <summary>Kết quả tính giờ làm thêm của một đề nghị theo điểm danh.</summary>
public enum OvertimeCountState
{
    /// <summary>Có giờ được tính.</summary>
    Counted,

    /// <summary>Không có lượt điểm danh nào trong ngày.</summary>
    NoPunch,

    /// <summary>Không có lượt điểm danh nào sau giờ bắt đầu khoảng duyệt.</summary>
    NoPunchAfterStart,

    /// <summary>Lượt điểm danh đầu tiên sau giờ kết thúc khoảng duyệt (không có mặt trong khoảng duyệt).</summary>
    ArrivedAfterEnd,

    /// <summary>Chỉ có một lượt điểm danh trong khoảng duyệt (không biết giờ vào hay giờ ra).</summary>
    SinglePunch,

    /// <summary>Thời gian có mặt trong khoảng duyệt dưới 15 phút (làm tròn xuống thành 0).</summary>
    UnderRounding,
}

/// <summary>Loại mức cảnh báo làm thêm giờ.</summary>
public enum OvertimeLimitKind
{
    /// <summary>Trong một ngày (ngày thường hoặc ngày nghỉ, lễ).</summary>
    Day,

    /// <summary>Trong kỳ chấm công.</summary>
    Month,

    /// <summary>Trong năm dương lịch.</summary>
    Year,
}
