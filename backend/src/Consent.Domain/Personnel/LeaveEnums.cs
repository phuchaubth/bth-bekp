namespace Consent.Domain.Personnel;

/// <summary>
/// Đối tượng làm đơn, quyết định các cấp duyệt đơn nghỉ phép năm (quyết định 78, theo chú thích (*), (**) của mẫu Đơn xin nghỉ phép
/// năm). Phòng Tổ chức cán bộ ghi trong hồ sơ nhân viên; đơn chép lại lúc làm đơn.
/// </summary>
public enum LeaveTrack
{
    /// <summary>Viên chức, người lao động: Ban phụ trách khoa/phòng → Phòng TCCB xác nhận.</summary>
    Staff,

    /// <summary>Điều dưỡng trưởng, kỹ thuật viên trưởng: Ban phụ trách khoa/phòng → Phòng Điều dưỡng → Phòng TCCB xác nhận.</summary>
    HeadNurse,

    /// <summary>Lãnh đạo khoa/phòng: Phòng TCCB xác nhận → Giám đốc duyệt (kèm giấy ủy quyền).</summary>
    DepartmentLeader,

    /// <summary>Ban Giám đốc: Phòng TCCB xác nhận → Giám đốc duyệt.</summary>
    BoardMember,
}

/// <summary>Trạng thái đơn nghỉ phép năm.</summary>
public enum LeaveStatus
{
    /// <summary>Chờ Ban phụ trách khoa/phòng.</summary>
    PendingDepartment,

    /// <summary>Chờ Phòng Điều dưỡng (điều dưỡng trưởng, kỹ thuật viên trưởng).</summary>
    PendingNursing,

    /// <summary>Chờ Phòng Tổ chức cán bộ xác nhận.</summary>
    PendingHr,

    /// <summary>Chờ Giám đốc duyệt.</summary>
    PendingDirector,

    /// <summary>Đã duyệt đủ các cấp: tính vào số ngày phép đã nghỉ.</summary>
    Approved,

    /// <summary>Không được duyệt (kết thúc; khoa/phòng không đồng ý thì người làm đơn còn trình Giám đốc được).</summary>
    Rejected,

    /// <summary>Đã hủy (người làm đơn rút đơn hoặc Phòng TCCB hủy).</summary>
    Cancelled,
}

/// <summary>Các cấp duyệt, theo thứ tự các cột ký của mẫu.</summary>
public enum LeaveStep
{
    /// <summary>Ban phụ trách khoa/phòng: đồng ý hoặc không đồng ý.</summary>
    Department,

    /// <summary>Phòng Điều dưỡng (chỉ đơn của điều dưỡng trưởng, kỹ thuật viên trưởng).</summary>
    Nursing,

    /// <summary>Phòng Tổ chức cán bộ ký xác nhận (đơn trình Giám đốc: tham mưu).</summary>
    Hr,

    /// <summary>Giám đốc phê duyệt.</summary>
    Director,
}

/// <summary>Loại dòng nhật ký của đơn.</summary>
public enum LeaveEntryKind
{
    Submitted,
    Approved,
    Declined,
    Escalated,
    Cancelled,
}

/// <summary>Tên tiếng Việt (giao diện, nhật ký, thông báo lỗi, file Excel).</summary>
public static class LeaveLabels
{
    public static string Track(LeaveTrack track) => track switch
    {
        LeaveTrack.Staff => "Viên chức, người lao động",
        LeaveTrack.HeadNurse => "Điều dưỡng trưởng, kỹ thuật viên trưởng",
        LeaveTrack.DepartmentLeader => "Lãnh đạo khoa/phòng",
        LeaveTrack.BoardMember => "Ban Giám đốc",
        _ => track.ToString(),
    };

    public static string Status(LeaveStatus status) => status switch
    {
        LeaveStatus.PendingDepartment => "Chờ khoa/phòng duyệt",
        LeaveStatus.PendingNursing => "Chờ Phòng Điều dưỡng",
        LeaveStatus.PendingHr => "Chờ Phòng TCCB xác nhận",
        LeaveStatus.PendingDirector => "Chờ Giám đốc duyệt",
        LeaveStatus.Approved => "Đã duyệt",
        LeaveStatus.Rejected => "Không được duyệt",
        LeaveStatus.Cancelled => "Đã hủy",
        _ => status.ToString(),
    };

    public static string Step(LeaveStep step) => step switch
    {
        LeaveStep.Department => "Ban phụ trách khoa/phòng",
        LeaveStep.Nursing => "Phòng Điều dưỡng",
        LeaveStep.Hr => "Phòng Tổ chức cán bộ",
        LeaveStep.Director => "Giám đốc",
        _ => step.ToString(),
    };

    /// <summary>Chữ của quyết định ở từng cấp (nút bấm, nhật ký, ô ký trong file Excel).</summary>
    public static string Decision(LeaveStep step, bool approve) => (step, approve) switch
    {
        (LeaveStep.Hr, true) => "Xác nhận",
        (LeaveStep.Hr, false) => "Không xác nhận",
        (LeaveStep.Director, true) => "Phê duyệt",
        (LeaveStep.Director, false) => "Không phê duyệt",
        (_, true) => "Đồng ý",
        _ => "Không đồng ý",
    };
}
